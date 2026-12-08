"""Publish a launcher release into the signed feed.

Writes the content-addressed download, OldMuLauncher.exe for manual downloads and, last, the signed
launcher-release.json. Launchers since 1.1.0 read it at every start and install a newer release by themselves.
"""

import argparse
import base64
import hashlib
import json
import os
import struct
import subprocess
import tempfile
from pathlib import Path

RELEASE_FILE = "launcher-release.json"


def file_version(data):
    """The file version of the executable's own version resource, which the launcher compares with the announced one.

    The resource is looked up through the PE resource directory: the single-file bundle behind the executable holds
    the version resources of the .NET libraries too."""
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    if data[pe:pe + 4] != b"PE\0\0":
        raise ValueError("The launcher is not a Windows executable")
    sections, optional_size = struct.unpack_from("<H12xH", data, pe + 6)
    optional = pe + 24
    directories = optional + (112 if struct.unpack_from("<H", data, optional)[0] == 0x20B else 96)
    resources_rva = struct.unpack_from("<I", data, directories + 2 * 8)[0]
    table = [struct.unpack_from("<8xIIII", data, optional + optional_size + 40 * index) for index in range(sections)]

    def offset(rva):
        for _, address, raw_size, raw_offset in table:
            if address <= rva < address + raw_size:
                return rva - address + raw_offset
        raise ValueError("The launcher has a broken resource directory")

    root = offset(resources_rva)

    def entries(directory):
        named, ids = struct.unpack_from("<HH", data, directory + 12)
        return [struct.unpack_from("<II", data, directory + 16 + 8 * index) for index in range(named + ids)]

    def child(entry):
        return root + (entry[1] & 0x7FFFFFFF)

    versions = [entry for entry in entries(root) if entry[0] == 16]  # RT_VERSION
    if not versions:
        raise ValueError("The launcher has no version resource")
    language = entries(child(entries(child(versions[0]))[0]))[0]
    data_rva, size = struct.unpack_from("<II", data, child(language))
    start = offset(data_rva)
    marker = data.find(b"\xbd\x04\xef\xfe", start, start + size)
    if marker < 0:
        raise ValueError("The launcher has a broken version resource")
    most, least = struct.unpack_from("<II", data, marker + 8)
    return (most >> 16, most & 0xFFFF, least >> 16)


def parse_version(text):
    parts = text.split(".")
    if len(parts) != 3 or not all(part.isdigit() for part in parts):
        raise ValueError(f"Version must look like 1.2.3: {text}")
    return tuple(int(part) for part in parts)


def publish(launcher, version, directory, key):
    data = launcher.read_bytes()
    wanted = parse_version(version)
    actual = file_version(data)
    if actual != wanted:
        raise ValueError(f"{launcher} is version {'.'.join(map(str, actual))}, not {version}")

    release = directory / RELEASE_FILE
    if release.exists():
        current = json.loads(base64.b64decode(json.loads(release.read_bytes())["Payload"]))["Version"]
        if parse_version(current) >= wanted:
            raise ValueError(f"The feed already has launcher {current}; publish a higher version")

    digest = hashlib.sha256(data).hexdigest()
    blob = directory / (digest + ".bin")
    if not blob.exists():
        replace(blob, data)
    replace(directory / "OldMuLauncher.exe", data)

    payload = json.dumps({"Sha256": digest, "Version": version}, sort_keys=True).encode()
    signature = subprocess.run(["openssl", "dgst", "-sha256", "-sign", str(key)],
                               input=payload, capture_output=True, check=True).stdout
    envelope = {"Payload": base64.b64encode(payload).decode(), "Signature": base64.b64encode(signature).decode()}
    replace(release, json.dumps(envelope).encode())
    print(f"Published launcher {version} ({digest})")


def replace(path, data):
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as output:
        output.write(data)
    os.chmod(output.name, 0o644)
    os.replace(output.name, path)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("launcher", type=Path, help="the published OldMuLauncher.exe")
    parser.add_argument("version", help="its version, as in OldMuLauncher.csproj, e.g. 1.1.0")
    parser.add_argument("directory", type=Path, help="the feed directory, e.g. updates")
    parser.add_argument("key", type=Path, help="the private signing key, e.g. update-signing.pem")
    args = parser.parse_args()
    publish(args.launcher, args.version, args.directory, args.key)

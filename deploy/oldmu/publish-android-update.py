"""Publish an Android app release into the signed feed.

Writes the content-addressed downloads, OldMu.apk for manual downloads and, last, the signed android-release.json.
The app reads it at every start: it offers a higher versionCode to Android's installer, and downloads the game data
archive (--data) on its first start. The client patches of manifest.json reach the app as they reach the desktop
launcher; only the Android-only files come with a new APK.
"""

import argparse
import base64
import hashlib
import json
import os
import struct
import subprocess
import tempfile
import zipfile
from pathlib import Path

RELEASE_FILE = "android-release.json"
VERSION_CODE = 0x0101021B
VERSION_NAME = 0x0101021C


def manifest_version(apk):
    """The versionCode and versionName of the APK's binary AndroidManifest.xml, which the app checks too."""
    with zipfile.ZipFile(apk) as archive:
        data = archive.read("AndroidManifest.xml")
    strings, resources = [], []
    offset = struct.unpack_from("<H", data, 2)[0]
    while offset < len(data):
        kind, header, size = struct.unpack_from("<HHI", data, offset)
        if kind == 0x0001:
            strings = string_pool(data, offset)
        elif kind == 0x0180:
            resources = list(struct.unpack_from(f"<{(size - header) // 4}I", data, offset + header))
        elif kind == 0x0102:
            start, attribute_size, count = struct.unpack_from("<HHH", data, offset + 24)
            name = strings[struct.unpack_from("<I", data, offset + 20)[0]]
            if name == "manifest":
                found = {}
                for index in range(count):
                    attribute = offset + 16 + start + index * attribute_size
                    name_index, raw, _, kind_byte, value = struct.unpack_from("<4xIIHxBI", data, attribute)
                    resource = resources[name_index] if name_index < len(resources) else None
                    if resource == VERSION_CODE:
                        found["code"] = value
                    elif resource == VERSION_NAME:
                        found["name"] = strings[raw] if raw != 0xFFFFFFFF else strings[value]
                return found.get("code"), found.get("name")
        offset += size
    raise ValueError("The APK has no manifest element")


def string_pool(data, offset):
    count, _, flags, strings_start = struct.unpack_from("<IIII", data, offset + 8)
    utf8 = flags & 0x100
    result = []
    for index in range(count):
        position = offset + strings_start + struct.unpack_from("<I", data, offset + 28 + 4 * index)[0]
        if utf8:
            position += 2 if data[position] & 0x80 else 1
            length = data[position]
            if length & 0x80:
                length = ((length & 0x7F) << 8) | data[position + 1]
                position += 1
            result.append(data[position + 1:position + 1 + length].decode("utf-8"))
        else:
            length = struct.unpack_from("<H", data, position)[0]
            if length & 0x8000:
                length = ((length & 0x7FFF) << 16) | struct.unpack_from("<H", data, position + 2)[0]
                position += 2
            result.append(data[position + 2:position + 2 + 2 * length].decode("utf-16-le"))
    return result


def publish(apk, directory, key, data_archive):
    code, name = manifest_version(apk)
    if not code or not name:
        raise ValueError(f"{apk} has no versionCode/versionName")

    release_path = directory / RELEASE_FILE
    previous = {}
    if release_path.exists():
        previous = json.loads(base64.b64decode(json.loads(release_path.read_bytes())["Payload"]))
        if previous["VersionCode"] >= code:
            raise ValueError(f"The feed already has versionCode {previous['VersionCode']} ({previous['Version']}); "
                             f"raise versionCode above it in android/app/build.gradle")

    release = {"Version": name, "VersionCode": code}
    release["Apk"] = store(directory, apk)
    replace(directory / "OldMu.apk", apk.read_bytes())

    if data_archive is not None:
        with zipfile.ZipFile(data_archive) as archive:
            names = archive.namelist()
            if not any(entry.startswith("Data/") for entry in names):
                raise ValueError(f"{data_archive} has no Data/ folder")
            release["DataSize"] = sum(entry.file_size for entry in archive.infolist())
        release["Data"] = store(directory, data_archive)
    elif "Data" in previous:
        release["Data"], release["DataSize"] = previous["Data"], previous["DataSize"]
    else:
        raise ValueError("The feed has no game data archive yet; give one with --data")

    payload = json.dumps(release, sort_keys=True).encode()
    signature = subprocess.run(["openssl", "dgst", "-sha256", "-sign", str(key)],
                               input=payload, capture_output=True, check=True).stdout
    envelope = {"Payload": base64.b64encode(payload).decode(), "Signature": base64.b64encode(signature).decode()}
    replace(release_path, json.dumps(envelope).encode())
    print(f"Published Android app {name} (versionCode {code})")


def store(directory, path):
    """Stores the file as its content-addressed download, reading it in pieces: the data archive is large."""
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1 << 20), b""):
            digest.update(block)
    hash_ = digest.hexdigest()
    blob = directory / (hash_ + ".bin")
    if not blob.exists():
        with tempfile.NamedTemporaryFile(dir=directory, delete=False) as output, path.open("rb") as source:
            for block in iter(lambda: source.read(1 << 20), b""):
                output.write(block)
        os.chmod(output.name, 0o644)
        os.replace(output.name, blob)
    return hash_


def replace(path, data):
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as output:
        output.write(data)
    os.chmod(output.name, 0o644)
    os.replace(output.name, path)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("apk", type=Path, help="the release APK, signed with the Android release key")
    parser.add_argument("directory", type=Path, help="the feed directory, e.g. updates")
    parser.add_argument("key", type=Path, help="the private signing key, e.g. update-signing.pem")
    parser.add_argument("--data", type=Path, help="the game data archive (android/bundle-data.py's game-data.zip)")
    args = parser.parse_args()
    publish(args.apk, args.directory, args.key, args.data)

"""Build an isolated test host from the local duel harness and OldMU release."""
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
BASE = ROOT / "output/duel-sim/v20"
HOME = ROOT / "output/watcher-simulator"
DLL = "MUnique.OpenMU.Tests.dll"


def prepare(patch=None):
    release = ROOT / "bin/Release"
    for name in ("GameLogic", "Persistence.Initialization"):
        if not (release / f"MUnique.OpenMU.{name}.dll").is_file():
            raise RuntimeError("Build OldMU Release first")
    HOME.mkdir(parents=True, exist_ok=True)
    for folder in ("src", "helpers", "runtime"):
        shutil.copytree(BASE / folder, HOME / folder, dirs_exist_ok=True)
    for path in (HOME / "runtime").glob("MUnique.OpenMU.*.dll"):
        if path.name != DLL and (release / path.name).exists():
            shutil.copy2(release / path.name, path)
    if patch:
        for path in patch.glob("MUnique.OpenMU.*.dll"):
            if path.name != DLL and (HOME / "runtime" / path.name).exists():
                shutil.copy2(path, HOME / "runtime" / path.name)
    for name in ("client.csv", "policy.K.expert.json"):
        shutil.copy2(BASE / name, HOME / name)
    project = (BASE / "v20.csproj").read_text().replace("runtimeD", "runtime")
    (HOME / "lab.csproj").write_text(project)
    arena = HOME / "src/Arena.cs"
    code = arena.read_text(encoding="utf-8-sig")
    marker = "fighter.Buffs.Add(entry);"
    assert code.count(marker) == 1
    code = code.replace(marker, 'if (Env("WATCHER_BUFFS", 1) == 1) { fighter.Buffs.Add(entry); }')
    marker = "var specs = CreateSpecs();"
    assert code.count(marker) == 1
    code = code.replace(marker, marker + """
        System.IO.File.WriteAllText(Environment.GetEnvironmentVariable("DUEL_OUT") + ".module",
            typeof(MUnique.OpenMU.GameLogic.PvP.PvpClassBalancePlugIn).Module.ModuleVersionId.ToString("N")[..12]);""")
    arena.write_text(code, encoding="utf-8")
    subprocess.run(["dotnet", "build", "lab.csproj", "-c", "Release", "-p:NuGetAudit=false"], cwd=HOME, check=True)
    shutil.copy2(HOME / "build" / DLL, HOME / "runtime" / DLL)


if __name__ == "__main__":
    prepare(Path(sys.argv[1]).resolve(strict=True) if len(sys.argv) == 2 else None)

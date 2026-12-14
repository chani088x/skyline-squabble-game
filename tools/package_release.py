"""Makes the zip that is handed out: the shipping build folder, as it is, under one top folder.

Usage:  python tools/package_release.py [--build]

  --build   build the shipping player first (Unity batch mode); without it the folder
            that is already there is packed.

The version comes from the project's player settings, so the zip is named after what was built.
Folders Unity marks as not for shipping are left out. Nothing is uploaded anywhere.
"""
import hashlib
import pathlib
import re
import subprocess
import sys
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
BUILD = ROOT / "Builds" / "ThirdPerson"
OUT = ROOT / "Builds" / "Release"
UNITY = pathlib.Path("C:/Program Files/Unity/Hub/Editor/6000.3.20f1/Editor/Unity.exe")
BUILD_METHOD = "SkylineSquabble.EditorTools.ProjectBuilder.RebuildAndBuildRelease"
NOT_SHIPPED = ("_BurstDebugInformation_DoNotShip", "_BackUpThisFolder_ButDontShipItWithYourGame")
REQUIRED = ("SkylineSquabble3P.exe", "UnityPlayer.dll", "README.txt", "THIRD-PARTY-NOTICES.md")


def version():
    text = (ROOT / "ProjectSettings" / "ProjectSettings.asset").read_text(encoding="utf-8")
    found = re.search(r"^\s*bundleVersion:\s*(\S+)\s*$", text, re.MULTILINE)
    if not found:
        raise SystemExit("could not read bundleVersion from ProjectSettings.asset")
    return found.group(1)


def build():
    log = ROOT / "Logs" / "build-release.log"
    log.parent.mkdir(exist_ok=True)
    command = [str(UNITY), "-batchmode", "-quit", "-projectPath", str(ROOT), "-executeMethod", BUILD_METHOD, "-logFile", str(log)]
    code = subprocess.run(command, cwd=ROOT).returncode
    if code != 0 or "Build Finished, Result: Success." not in log.read_text(encoding="utf-8", errors="replace"):
        raise SystemExit(f"the build failed (exit code {code}); see {log}")


def main():
    if "--build" in sys.argv[1:]:
        build()

    missing = [name for name in REQUIRED if not (BUILD / name).is_file()]
    if missing:
        raise SystemExit("the build folder is incomplete, missing: " + ", ".join(missing))

    name = f"SkylineSquabble-{version()}-win64"
    OUT.mkdir(parents=True, exist_ok=True)
    target = OUT / (name + ".zip")
    files = sorted(
        path for path in BUILD.rglob("*")
        if path.is_file() and not any(part.endswith(NOT_SHIPPED) for part in path.relative_to(BUILD).parts)
    )
    with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
        for path in files:
            archive.write(path, (pathlib.PurePosixPath(name) / path.relative_to(BUILD).as_posix()).as_posix())

    digest = hashlib.sha256(target.read_bytes()).hexdigest()
    (OUT / (name + ".sha256")).write_text(f"{digest}  {target.name}\n", encoding="utf-8")
    size = sum(path.stat().st_size for path in files) / (1024 * 1024)
    print(f"{target.relative_to(ROOT).as_posix()}: {len(files)} files, {size:.1f} MB unpacked, {target.stat().st_size / (1024 * 1024):.1f} MB zipped")
    print(f"sha256 {digest}")


if __name__ == "__main__":
    main()

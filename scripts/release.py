"""Build the Guide Cat release artifacts.

Builds everything a GitHub release needs into release/ (the same layout as Darkvision and Say the
Spire 2):
  release/changes-latest.md   the release notes (copied from changes-latest.md at the repo root; also
                              embedded in loadstone-release.json)
  release/assets/             every uploadable asset:
  GuideCat.zip            - the mod payload the installer downloads and extracts. One folder, game/,
                            laid out as it lands in the game's folder:
                              winhttp.dll, doorstop_config.ini, .doorstop_version, dotnet/,
                              BepInEx/core/        the mod loader (BepInEx 6 for IL2CPP games)
                              BepInEx/plugins/GuideCat/   the mod: GuideCat.dll, Module/, assets/,
                                                          loadstar.dll, prism.dll, the notices
  GuideCatInstaller.exe   - the standalone installer: Loadstone (external/loadstone) built with the
                            single-mod profile installer/loadstone-profile.json baked in
  loadstone-release.json  - the release manifest Loadstone installs from: the install steps frozen
                            from loadstone-packages/guide-cat.json, the zip's SHA-256, and the
                            installer's hash + Loadstone version (so installers update themselves)

usage: python scripts/release.py, then publish with the command it prints:
  gh release create vX.Y.Z --title "Guide Cat X.Y.Z" --notes-file release/changes-latest.md release/assets/*
(the tag is Plugin.Version in host/Main.cs; Loadstone compares release tags by semver).

  python scripts/release.py --no-installer   only the zip and loadstone-release.json (no installer
                                             block): quick, for testing the install steps with
                                             loadstone install --local-release

The mod loader is not on GitHub: BepInEx 6 for IL2CPP games is published only as "bleeding edge"
builds on builds.bepinex.dev. The build this mod is developed against is pinned below by URL and
SHA-256, downloaded once into .release-cache/ (not in git) and shipped inside the zip, so players
get a loader known to work with this game.

The installer build needs Visual Studio (C++ workload), CMake and Rust; the first build also compiles
a static wxWidgets once (cached under %LOCALAPPDATA%/loadstone).

The build runs at below-normal priority with cargo capped at CARGO_BUILD_JOBS=2 (unless already
set): the dev machine's CPU has crashed under sustained all-core compiles.
"""

import hashlib
import os
import re
import shutil
import subprocess
import sys
import urllib.request
import zipfile

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
RELEASE = os.path.join(REPO, "release")
ASSETS = os.path.join(RELEASE, "assets")
STAGE = os.path.join(RELEASE, "stage")
NOTES = os.path.join(REPO, "changes-latest.md")
CACHE = os.path.join(REPO, ".release-cache")
LOADSTONE = os.path.join(REPO, "external", "loadstone")
LOADSTAR = os.path.join(REPO, "external", "loadstar")

ZIP_NAME = "GuideCat.zip"
INSTALLER_NAME = "GuideCatInstaller"

# The mod loader, pinned. To move to a newer build: change all three, run the release, and test a
# clean install (the game must reach "Guide Cat loaded").
BEPINEX_FILE = "BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip"
BEPINEX_URL = "https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip"
BEPINEX_SHA256 = "5b63d7d0e92a2448ccd13b738ff95ff1cc1026c6d718555d4df8e6c824953ac4"
# What ships from it. Left out: changelog.txt, and the empty plugins/ and patchers/ folders.
BEPINEX_KEEP = ("winhttp.dll", "doorstop_config.ini", ".doorstop_version", "dotnet/", "BepInEx/core/")


def run(args, cwd=None):
    print(">", " ".join(args), flush=True)
    subprocess.check_call(args, cwd=cwd or REPO)


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def version():
    with open(os.path.join(REPO, "host", "Main.cs"), encoding="utf-8-sig") as f:
        m = re.search(r'const string Version\s*=\s*"([^"]+)"', f.read())
    if not m:
        raise SystemExit("Plugin.Version not found in host/Main.cs.")
    return m.group(1)


def bepinex_zip():
    path = os.path.join(CACHE, BEPINEX_FILE)
    if not os.path.isfile(path):
        os.makedirs(CACHE, exist_ok=True)
        print("> downloading", BEPINEX_URL, flush=True)
        part = path + ".part"
        with urllib.request.urlopen(BEPINEX_URL) as r, open(part, "wb") as f:
            shutil.copyfileobj(r, f)
        os.replace(part, path)
    got = sha256(path)
    if got != BEPINEX_SHA256:
        raise SystemExit("%s has SHA-256 %s, expected %s. Delete it to download again; if the hash "
                         "still differs, the build on the server is not the one pinned here."
                         % (path, got, BEPINEX_SHA256))
    return path


def natives():
    """loadstar.dll (built from the submodule) and prism.dll (the release the submodule pins)."""
    loadstar = os.path.join(LOADSTAR, "target", "release", "loadstar.dll")
    if not os.path.isfile(loadstar):
        run(["cargo", "build", "--release", "-p", "loadstar-ffi"], cwd=LOADSTAR)
    prism = os.path.join(REPO, "vendor", "prism.dll")
    if not os.path.isfile(prism):
        run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
             os.path.join(LOADSTAR, "tools", "fetch-prism.ps1"), "-Dest", os.path.join(REPO, "vendor")])
    return loadstar, prism


def stage_payload():
    game = os.path.join(STAGE, "game")
    plugin = os.path.join(game, "BepInEx", "plugins", "GuideCat")
    os.makedirs(os.path.join(plugin, "Module"))

    # The mod loader.
    with zipfile.ZipFile(bepinex_zip()) as z:
        for info in z.infolist():
            name = info.filename.replace("\\", "/")
            if info.is_dir() or not any(name == k or (k.endswith("/") and name.startswith(k)) for k in BEPINEX_KEEP):
                continue
            dest = os.path.join(game, *name.split("/"))
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            with z.open(info) as src, open(dest, "wb") as out:
                shutil.copyfileobj(src, out)
    for must in ("winhttp.dll", "doorstop_config.ini", os.path.join("dotnet", "coreclr.dll"),
                 os.path.join("BepInEx", "core", "BepInEx.Unity.IL2CPP.dll")):
        if not os.path.isfile(os.path.join(game, must)):
            raise SystemExit("The BepInEx archive has no %s." % must)

    # The mod: the Release host (no dev server) and module, the locale files, the natives.
    shutil.copy2(os.path.join(REPO, "host", "bin", "Release", "GuideCat.dll"), plugin)
    # The module is byte-loaded by the host from Module\. A payload without it starts the host with
    # nothing to load: the mod would be silent.
    shutil.copy2(os.path.join(REPO, "module", "bin", "Release", "GuideCat.Module.dll"),
                 os.path.join(plugin, "Module"))
    shutil.copytree(os.path.join(REPO, "assets"), os.path.join(plugin, "assets"))
    for native in natives():
        shutil.copy2(native, plugin)
    shutil.copy2(os.path.join(REPO, "THIRD-PARTY-NOTICES.md"), plugin)
    license_file = os.path.join(REPO, "LICENSE")
    if os.path.isfile(license_file):
        shutil.copy2(license_file, os.path.join(plugin, "LICENSE.txt"))

    # Nothing from the dev build may ship.
    for root, _dirs, files in os.walk(plugin):
        for f in files:
            if f == "devserver.enable" or f.startswith("Microsoft.CodeAnalysis") or f.endswith(".pdb"):
                raise SystemExit("Dev-only file in the payload: " + os.path.join(root, f))


def make_zip():
    out = os.path.join(ASSETS, ZIP_NAME)
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for root, _dirs, files in os.walk(STAGE):
            for f in sorted(files):
                full = os.path.join(root, f)
                z.write(full, os.path.relpath(full, STAGE).replace("\\", "/"))
    return out


def be_gentle():
    # Below-normal priority (child processes inherit it) and two cargo jobs: see the docstring.
    if os.name == "nt":
        import ctypes
        BELOW_NORMAL_PRIORITY_CLASS = 0x4000
        k32 = ctypes.windll.kernel32
        k32.SetPriorityClass(k32.GetCurrentProcess(), BELOW_NORMAL_PRIORITY_CLASS)
    os.environ.setdefault("CARGO_BUILD_JOBS", "2")


def main():
    with_installer = "--no-installer" not in sys.argv[1:]
    if not os.path.isfile(NOTES):
        raise SystemExit("changes-latest.md not found at the repo root - write this release's notes first.")
    be_gentle()
    if os.path.isdir(RELEASE):
        shutil.rmtree(RELEASE)
    os.makedirs(ASSETS)
    shutil.copy2(NOTES, RELEASE)

    # Building the module builds the host it references. Release configuration deploys nothing into
    # the game, so this is safe with the game running.
    run(["dotnet", "build", "-c", "Release", os.path.join("module", "GuideCat.Module.csproj")])
    stage_payload()
    zip_path = make_zip()
    shutil.rmtree(STAGE)

    if not os.path.isfile(os.path.join(LOADSTONE, "Cargo.toml")):
        run(["git", "submodule", "update", "--init", "external/loadstone"])

    installer = os.path.join(ASSETS, INSTALLER_NAME + ".exe")
    if with_installer:
        # The branded installer: Loadstone's own Windows build (static wxWidgets + static C runtime,
        # so no Visual C++ Redistributable needed) with our single-mod profile embedded.
        run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
             os.path.join(LOADSTONE, "scripts", "build_windows_app.ps1"),
             "-ProfilePath", os.path.join(REPO, "installer", "loadstone-profile.json"),
             "-Name", INSTALLER_NAME, "-Out", ASSETS])

    ver = version()
    # The release manifest: validates loadstone-packages/guide-cat.json and hashes the artifacts.
    run(["cargo", "build", "--release", "-p", "loadstone-cli"], cwd=LOADSTONE)
    package = [os.path.join(LOADSTONE, "target", "release", "loadstone.exe"), "package",
               "--manifest", os.path.join(REPO, "loadstone-packages", "guide-cat.json"),
               "--version", "v" + ver,
               "--artifact", zip_path,
               "--notes-file", os.path.join(RELEASE, "changes-latest.md"),
               "--out", os.path.join(ASSETS, "loadstone-release.json")]
    if with_installer:
        package += ["--installer", installer]
    run(package)

    print("\nDone. Release folder: release/ (notes: changes-latest.md, assets: assets/)")
    if with_installer:
        print('Publish with: gh release create v%s --title "Guide Cat %s" '
              "--notes-file release/changes-latest.md release/assets/*" % (ver, ver))
    else:
        print("Built without the installer: for testing only, not for publishing.")


if __name__ == "__main__":
    main()

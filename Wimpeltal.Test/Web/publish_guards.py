"""Guards of Publish-Web.ps1 on a fake publish folder (2.3.77, repair R1-Web item 6).

    py -X utf8 publish_guards.py <published wwwroot>

<published wwwroot> is the wwwroot of any `dotnet publish` of Wimpeltal.Web
(the script takes it through the hidden -TestPrebuilt instead of building).
Every run goes to a fresh folder under %TEMP% through the hidden -PublishRoot;
the real publish\\ folder is never named, read or written. No test gate runs
(-SkipTests or no -Aot), so this takes a few minutes, not an hour.

Checks:
  lesser    publish\\web holds a release: a plain run is refused before the
            build, publish\\web unchanged, no .stage left;
  force     the same with -Force replaces it; build.json says release false,
            tested false;
  nonrel    publish\\web holds no release: a plain run replaces it;
  oldrel    a package without build.json but with lite\\ counts as release;
  stage     a failure after the stage was made leaves no .stage folder;
  gate      a red test gate leaves no .stage folder in publish\\; the stage is
            kept for review under %TEMP% and its path is printed;
  previous  removing the previous folder fails: warning, the zip is still
            written (-Aot -SkipTests with the prebuilt package as lite\\;
            set WIMPELTAL_ESBUILD to an esbuild.exe if it is not on PATH).
"""
import json
import re
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "Publish-Web.ps1"


def run(root, *args):
    command = ["pwsh", "-NoProfile", "-NonInteractive", "-File", str(SCRIPT), "-PublishRoot", str(root),
               "-TestPrebuilt", PREBUILT, "-Dotnet", DOTNET, *args]
    done = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=900)
    # Warnings carry terminal colour codes.
    return done.returncode, re.sub(r"\x1b\[[0-9;]*m", "", done.stdout + done.stderr)


def fake_web(root, build=None, lite=False):
    web = root / "web"
    web.mkdir(parents=True)
    (web / "marker.txt").write_text("old package")
    if build is not None:
        (web / "build.json").write_text(json.dumps(build))
    if lite:
        (web / "lite" / "_framework").mkdir(parents=True)
    return web


def stages(root):
    # A .stage.previous left after a failed removal is reported by its own check.
    return sorted(p.name for p in root.iterdir() if p.name.endswith(".stage"))


def case(name, build, args, expect_ok, lite=False, check=None):
    root = Path(tempfile.mkdtemp(prefix="wimpeltal-pubguard-"))
    try:
        web = fake_web(root, build, lite)
        code, out = run(root, *args)
        replaced = not (web / "marker.txt").exists()
        assert (code == 0) == expect_ok, (name, code, out[-2500:])
        assert stages(root) == [], (name, "stage left behind", stages(root))
        if check:
            check(root, web, replaced, out)
        print(name, "ok:", "exit", code, "| publish\\web", "replaced" if replaced else "unchanged", flush=True)
        return out
    finally:
        shutil.rmtree(root, ignore_errors=True)


def unchanged(root, web, replaced, out):
    assert not replaced


def replaced_by_lesser(root, web, replaced, out):
    assert replaced
    info = json.loads((web / "build.json").read_text(encoding="utf-8-sig"))
    assert info["release"] is False and info["tested"] is False, info


def gate_kept(root, web, replaced, out):
    assert not replaced
    line = next(l for l in out.splitlines() if "Stage zur Ansicht:" in l)
    review = Path(line.split("Stage zur Ansicht:", 1)[1].strip())
    assert review.is_dir() and (review / "index.html").exists(), review
    assert not str(review).startswith(str(root)), review
    shutil.rmtree(review.parent, ignore_errors=True)


def zip_written(root, web, replaced, out):
    assert replaced and "vorherige Paket konnte nicht entfernt werden" in out, out[-1500:]
    zips = [p.name for p in root.glob("Wimpeltal-Web-*.zip")]
    assert len(zips) == 1 and (root / (zips[0] + ".sha256")).exists(), zips
    leftovers = [p.name for p in root.iterdir() if p.name.endswith(".previous")]
    assert len(leftovers) == 1, leftovers  # named in the warning, removed by hand


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("publish_guards.py <published wwwroot>")
    PREBUILT = str(Path(sys.argv[1]).resolve())
    DOTNET = os.environ.get("WIMPELTAL_DOTNET") or str(Path(os.environ["LOCALAPPDATA"]) / "Siedler-SDK" / "9.0.321" / "dotnet.exe")
    # A release run needs esbuild, Node.js and FFmpeg (WEB.md); the path of an
    # esbuild.exe already on this machine, no download.
    ESBUILD = os.environ.get("WIMPELTAL_ESBUILD", "esbuild")
    release = {"version": "0.0.0", "release": True, "tested": True}
    only = [c for c in os.environ.get("WIMPELTAL_GUARD_CASES", "").split(",") if c]
    cases = {
        "lesser": lambda: case("lesser", release, [], False, check=unchanged),
        "force": lambda: case("force", release, ["-Force"], True, check=replaced_by_lesser),
        "nonrel": lambda: case("nonrel", {"release": False}, [], True, check=replaced_by_lesser),
        "oldrel": lambda: case("oldrel", None, [], False, lite=True, check=unchanged),
        "stage": lambda: case("stage", {"release": False}, ["-TestFault", "AfterStage"], False, check=unchanged),
        "gate": lambda: case("gate", {"release": False}, ["-Test", "-TestFault", "Gate"], False, check=gate_kept),
        "previous": lambda: case("previous", {"release": False},
                                 ["-Aot", "-SkipTests", "-Esbuild", ESBUILD, "-TestFault", "RemovePrevious"], True,
                                 check=zip_written),
    }
    for key in only or cases:
        cases[key]()
    print("publish guards passed", flush=True)

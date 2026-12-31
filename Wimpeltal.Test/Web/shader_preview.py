"""Try the working tree's shaders on a copy of a built package, without a build.

py shader_preview.py <built package folder> <new folder>

Copies the package and replaces the two WebGL shaders in its wimpeltal.js by the
ones in Wimpeltal.Web/wwwroot/wimpeltal.js. The copy is for measuring and
looking only (minutes instead of a build with gate); it is never a release:
its content no longer matches build.json and it has no test receipt.
"""
import re
import shutil
import sys
from pathlib import Path

if len(sys.argv) != 3:
    sys.exit(__doc__)
package, target = Path(sys.argv[1]), Path(sys.argv[2])
if target.exists():
    sys.exit(f"{target} exists already")
source = (Path(__file__).resolve().parents[2] / "Wimpeltal.Web" / "wwwroot" / "wimpeltal.js").read_text(encoding="utf8")
shader = re.compile(r"`#version 300 es.*?`", re.S)
new = shader.findall(source)
shutil.copytree(package, target)
bundle = target / "wimpeltal.js"
text = bundle.read_text(encoding="utf8")
old = shader.findall(text)
if len(new) != 2 or len(old) != 2:
    sys.exit("expected exactly two shaders in the source and in the package")
for before, after in zip(old, new):
    text = text.replace(before, after.replace("\r\n", "\n"))
bundle.write_text(text, encoding="utf8", newline="")
for suffix in (".br", ".gz"):
    Path(str(bundle) + suffix).unlink(missing_ok=True)
print(f"shaders of the working tree are in {target} (not a release)")

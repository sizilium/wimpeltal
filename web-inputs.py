"""Fingerprints for the local web compiler cache and a prepared release."""
import hashlib
import json
import os
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parent


def source_files(root):
    for path in root.iterdir():
        if path.is_file() and (path.suffix.lower() in {".ps1", ".props", ".targets", ".py", ".sln", ".config"}
                               or path.name.lower() in {"global.json", "license", "nuget.config"}):
            yield path
        if path.is_dir() and (path.name.startswith("Wimpeltal") or path.name == "Hosting"):
            for base, dirs, files in os.walk(path, onerror=raise_error):
                dirs[:] = [d for d in dirs if d not in {"bin", "obj", "__pycache__", "TestResults", ".vs", ".git", "node_modules"}]
                for file in files:
                    if not file.endswith((".pyc", ".pyo")):
                        yield Path(base, file)


def raise_error(error):
    raise error


def fingerprints(root):
    # The side builds contribute only _framework. The main SDK publish also
    # supplies the static assets. A patch is injected later by Publish-Web.
    source, main, runtime = (hashlib.sha256() for _ in range(3))
    for file in sorted(source_files(root)):
        name = file.relative_to(root).as_posix()
        data = file.read_bytes()
        prefix = name.encode() + b"\0"
        entry = prefix + hashlib.sha256(data).digest()
        source.update(entry)
        if not name.startswith(("Wimpeltal.Web/", "Wimpeltal.Core/")) and not (
                "/" not in name and (file.suffix.lower() in {".props", ".targets", ".config"}
                                     or name in {"global.json", "LICENSE", "web-inputs.py", "Publish-Web.ps1"})):
            continue
        if name == "Directory.Build.props":
            data = re.sub(rb"<WimpeltalVersionPatch>[0-9]+</WimpeltalVersionPatch>", b"", data)
            entry = prefix + hashlib.sha256(data).digest()
        main.update(entry)
        if not name.startswith("Wimpeltal.Web/wwwroot/"):
            runtime.update(entry)
    return dict(source=source.hexdigest(), main=main.hexdigest(), runtime=runtime.hexdigest())


if __name__ == "__main__":
    print(json.dumps(fingerprints(ROOT)))


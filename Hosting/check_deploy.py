"""Read-only post-deploy checks. Never submit credentials or touch profiles."""
from argparse import ArgumentParser
from urllib.parse import urlsplit
from urllib.request import Request, build_opener, HTTPRedirectHandler
import json


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def check(base, version, providers):
    url = urlsplit(base)
    if (url.scheme != "https" and not (url.scheme == "http" and url.hostname in {"localhost", "127.0.0.1"})) or url.query or url.fragment or url.username or not base.endswith("/"):
        raise SystemExit("Use an HTTPS game URL ending with /")
    client = build_opener(NoRedirect)

    def read(path, seek=False):
        headers = {"Cache-Control": "no-cache"}
        if seek:
            headers["Range"] = "bytes=0-15"
        with client.open(Request(base + path, headers=headers), timeout=20) as result:
            if seek:
                if result.status != 206 or not result.headers.get("Content-Range", "").startswith("bytes 0-15/") or len(result.read(17)) != 16:
                    raise SystemExit("Check byte ranges for " + path)
                return
            return json.loads(result.read(65536))

    build = read("build.json")
    if not build.get("release") or build.get("version") != version:
        raise SystemExit("Release version mismatch")
    print(version, build["contentSha256"])
    with client.open(Request(base + "privacy.html", headers={"Cache-Control": "no-cache"}), timeout=20) as notice:
        page = notice.read(262144).decode("utf-8")
        if notice.headers.get_content_type() != "text/html" or not all(
            f'<main lang="{lang}"' in page and f'id="multi-{lang}"' in page and f'id="friends-{lang}"' in page and f'id="mpsave-{lang}"' in page
            for lang in ("de", "en", "fr", "it", "es", "nl", "pt", "pl", "tr", "sv", "zh", "hi", "ar")
        ):
            raise SystemExit("Check privacy.html and its translations")
    for song in ("kornwind", "weiden", "zunft", "burgwacht", "wirtshaus"):
        read("audio/" + song + ".mp3", True)
    service = read("save-sync?providers")
    if (service.get("multiplayer") != 1 or service.get("multiSeats") != 4 or service.get("coopSeats") != 8
            or service.get("playerSettings") != 1 or service.get("maxRuleset", 0) < 57
            or service.get("friends") != 1 or service.get("directChat") != 1 or service.get("multiSaves") != 1):
        raise SystemExit("Update the profile service including rooms.py and friends.py")
    active = service["available"]
    if not isinstance(active, list) or set(providers) - set(active):
        raise SystemExit("Missing provider configuration")
    print("Audio ranges OK. Multiplayer, co-op, server saves, friends and direct chat advertised. Providers:", ", ".join(active) or "code only")


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("base")
    parser.add_argument("version")
    parser.add_argument("providers", nargs="*")
    args = parser.parse_args()
    check(args.base, args.version, args.providers)

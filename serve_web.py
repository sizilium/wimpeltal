"""Local preview of publish/web, including media seeking in Chrome and Firefox."""

import re
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path


class Handler(SimpleHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def handle(self):
        # Browsers cancel outstanding HTTP streams when seeking or switching tracks.
        try:
            super().handle()
        except (ConnectionResetError, ConnectionAbortedError, BrokenPipeError):
            self.close_connection = True

    def log_request(self, code="-", size="-"):
        if not self.path.startswith("/save-sync"):
            super().log_request(code, size)

    def do_GET(self):
        if self.path == "/save-sync?providers" and not getattr(self.server,"sync_db",None):
            payload=b'{"available":[]}'
            self.send_response(200)
            self.send_header("Content-Type","application/json")
            self.send_header("Content-Length",str(len(payload)))
            self.end_headers()
            return self.wfile.write(payload)
        if self.path.startswith("/save-sync?"):
            return self.do_POST()
        return super().do_GET()

    def do_POST(self):
        from Hosting.save_sync import Service
        self.close_connection = True
        if self.path.partition("?")[0] != "/save-sync" or not getattr(self.server, "sync_db", None):
            return self.send_error(404)
        host = self.headers.get("Host")
        if host not in (f"localhost:{self.server.server_port}", f"127.0.0.1:{self.server.server_port}"):
            return self.send_error(403)
        service = Service(self.server.sync_db, "http://" + host)
        def respond(status, headers):
            self.send_response(int(status.split()[0]))
            for key, val in headers:
                self.send_header(key, val)
            self.send_header("Connection", "close")
            self.end_headers()
        self.connection.settimeout(15)
        env = {"REQUEST_METHOD":self.command,"QUERY_STRING":self.path.partition("?")[2], "HTTP_ORIGIN":self.headers.get("Origin"),
               "CONTENT_TYPE":self.headers.get("Content-Type"), "CONTENT_LENGTH":self.headers.get("Content-Length"),
               "HTTP_AUTHORIZATION":self.headers.get("Authorization",""),
               "REMOTE_ADDR":self.client_address[0], "wsgi.input":self.rfile}
        for chunk in service(env, respond):
            self.wfile.write(chunk)

    def send_head(self):
        # SimpleHTTPRequestHandler serves no byte ranges. Media players need
        # them to resume music and seek through the opening film.
        self.remaining = None
        path = Path(self.translate_path(self.path))
        media = {".mp3": "audio/mpeg", ".mp4": "video/mp4"}.get(path.suffix.lower())
        if not media or not path.is_file():
            return super().send_head()
        size = path.stat().st_size
        match = re.fullmatch(r"bytes=(\d{0,20})-(\d{0,20})", self.headers.get("Range", ""))
        first, last = 0, size - 1
        partial_response = match and any(match.groups()) and "If-Range" not in self.headers
        if partial_response:
            start, end = match.groups()
            first = int(start) if start else max(0, size - int(end))
            if start and end:
                last = min(last, int(end))
            if first > last:
                self.send_response(416)
                self.send_header("Content-Range", f"bytes */{size}")
                self.send_header("Content-Length", "0")
                self.end_headers()
                return None
        self.remaining = last - first + 1
        self.send_response(206 if partial_response else 200)
        self.send_header("Content-Type", media)
        self.send_header("Accept-Ranges", "bytes")
        if partial_response:
            self.send_header("Content-Range", f"bytes {first}-{last}/{size}")
        self.send_header("Content-Length", str(self.remaining))
        self.end_headers()
        source = path.open("rb")
        source.seek(first)
        return source

    def copyfile(self, source, outputfile):
        if self.remaining is None:
            return super().copyfile(source, outputfile)
        while self.remaining:
            block = source.read(min(65536, self.remaining))
            if not block:
                break
            outputfile.write(block)
            self.remaining -= len(block)


class Server(ThreadingHTTPServer):
    request_queue_size = 64


def preview(directory, port=0):
    return Server(("127.0.0.1", port), partial(Handler, directory=str(directory)))


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=8080)
    parser.add_argument("--database", type=Path, default=Path.home() / ".wimpeltal-preview" / "saves.sqlite3",
                        help="Separate local database for previews running different multiplayer services")
    parser.add_argument("--directory", type=Path, default=Path(__file__).resolve().parent / "publish" / "web")
    args = parser.parse_args()
    root = args.directory.resolve()
    if not (root / "build.json").is_file() or not (root / "index.html").is_file():
        parser.error("Expected a published Wimpeltal web package.")
    with preview(root, args.port) as server:
        server.sync_db = args.database.resolve()
        if server.sync_db.is_relative_to(root):
            parser.error("The database must be outside the web package.")
        server.serve_forever()

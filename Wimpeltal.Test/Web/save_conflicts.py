"""Use two isolated tabs on the same temporary origin to verify IndexedDB commits."""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness


def check(browser, root):
    context = browser.new_context(has_touch=True, viewport={"width": 390, "height": 844})
    origin = "http://127.0.0.1:8123/"
    context.route(origin, lambda r: r.fulfill(body="<title>Test</title>", content_type="text/html"))
    context.route(origin + "storage.js", lambda r: r.fulfill(path=root / "storage.js", content_type="text/javascript"))
    watch = harness.Guard(context)
    a, b = context.new_page(), context.new_page()
    for tab in (a, b):
        tab.goto(origin)
    a.evaluate("""async () => {
        await new Promise((resolve, reject) => {
            const request = indexedDB.open("siedler", 1);
            request.onupgradeneeded = () => request.result.createObjectStore("saves");
            request.onerror = () => reject(request.error);
            request.onsuccess = () => {
                const tx = request.result.transaction("saves", "readwrite");
                tx.objectStore("saves").add(new Uint8Array([1]), "Old.save");
                tx.onabort = () => reject(tx.error);
                tx.oncomplete = () => { request.result.close(); resolve(); };
            };
        });
    }""")
    for tab in (a, b):
        tab.evaluate("""async () => {
            const {commitSave, readSaves, withSaves} = await import("./storage.js");
            const legacy = new Set();
            const files = await readSaves(bytes => bytes, legacy);
            window.write = async (key, byte) => {
                const next = new Uint8Array([byte]);
                const ok = await commitSave(key, next, files[key] ?? new Uint8Array(), legacy);
                if (ok) files[key] = next;
                return ok;
            };
            window.read = async (key, db) => {
                let bytes;
                await withSaves("readonly", s => {
                    s.get(key).onsuccess = e => { bytes = e.target.result; };
                }, db);
                return bytes?.[0];
            };
            window.remove = key => withSaves("readwrite", s => s.delete(key));
        }""")
    assert a.evaluate("write('Old.save',2)")
    assert not b.evaluate("write('Old.save',3)")
    assert b.evaluate("read('Old.save','siedler')") == 1
    assert b.evaluate("read('Old.save')") == 2
    assert a.evaluate("write('Old.save',4)")
    assert a.evaluate("""async () => {
        const proto = IDBObjectStore.prototype, put = proto.put;
        proto.put = function(...args) {
            const request = put.apply(this, args);
            request.onsuccess = () => this.transaction.abort();
            return request;
        };
        try { await write('Old.save',99); return false; }
        catch { return (await read('Old.save')) === 4; }
        finally { proto.put = put; }
    }""")
    assert a.evaluate("write('Old.save',5)")
    assert a.evaluate("write('New.save',5)")
    assert not b.evaluate("write('New.save',6)")
    assert b.evaluate("read('New.save')") == 5
    assert b.evaluate("""async () => {
        const {commitSave} = await import("./storage.js");
        const update = v => commitSave("New.save", new Uint8Array([v]), new Uint8Array([5]), new Set());
        return (await Promise.all([update(7), update(8)])).filter(Boolean).length === 1;
    }""")
    assert not a.evaluate("write('New.save',9)")
    assert a.evaluate("read('New.save')") in (7, 8)
    b.evaluate("remove('Old.save')")
    assert not a.evaluate("write('Old.save',10)")
    assert a.evaluate("read('Old.save')") is None
    watch.check()
    context.close()


if __name__ == "__main__":
    directory = Path(sys.argv[1] if len(sys.argv) > 1 else "Wimpeltal.Web/wwwroot")
    if not (directory / "storage.js").is_file():
        harness.fail_usage(f"{directory} has no storage.js (pass a package or Wimpeltal.Web/wwwroot)")
    names = harness.browsers(sys.argv[2:], supported=("chrome", "firefox", "webkit"))
    with sync_playwright() as pw:
        for name in names:
            with harness.browser(pw, name, swiftshader=False) as engine:
                check(engine, directory)
            print(name, "cross-tab saves, legacy import, concurrent overwrite and deletion passed")

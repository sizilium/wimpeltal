// Run with node Wimpeltal.Test/Web/home_icon.mjs
// "Add to Home Screen": iOS takes the picture from <link rel="apple-touch-icon">
// (180 x 180, without transparency: iOS paints transparent pixels black) and,
// without one, a screenshot of the page. Android and desktop read the PNG icons
// of the web manifest. This test holds the declarations and the files together.
import { readFileSync, existsSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { dirname, join } from "node:path";

const root = join(dirname(fileURLToPath(import.meta.url)), "..", "..");
const www = join(root, "Wimpeltal.Web", "wwwroot");
let checks = 0;
const problems = [];
const check = (ok, message) => { checks++; if (!ok) problems.push(message); };

function png(name) {
    const path = join(www, name);
    if (!existsSync(path)) return null;
    const b = readFileSync(path);
    if (b.length < 33 || b.readUInt32BE(0) !== 0x89504e47 || b.toString("latin1", 12, 16) !== "IHDR") return null;
    return { width: b.readUInt32BE(16), height: b.readUInt32BE(20), colorType: b[25], bytes: b.length };
}

const html = readFileSync(join(www, "index.html"), "utf8");
const link = rel => new RegExp(`<link rel="${rel}"[^>]*href="([^"]+)"`).exec(html)?.[1];

const touch = link("apple-touch-icon");
check(touch === "icon-180.png", `index.html: <link rel="apple-touch-icon" href="icon-180.png"> expected, found ${touch}`);
const touchPng = touch && png(touch);
check(!!touchPng, `apple-touch-icon ${touch} is missing or not a PNG`);
check(touchPng?.width === 180 && touchPng?.height === 180, `apple-touch-icon must be 180 x 180, is ${touchPng?.width} x ${touchPng?.height}`);
check(touchPng?.colorType === 2, `apple-touch-icon must be RGB without alpha (colour type 2), is ${touchPng?.colorType}`);
check(/<meta name="apple-mobile-web-app-title" content="Wimpeltal">/.test(html), "index.html: apple-mobile-web-app-title Wimpeltal expected");

const fav = link("icon");
const favPng = fav && !fav.startsWith("data:") && png(fav);
check(!!favPng, `index.html: <link rel="icon"> must name a PNG of the package, found ${fav}`);
check(favPng && favPng.bytes <= 12000, `the tab icon loads with every start and must stay small, is ${favPng?.bytes} bytes`);

const manifest = JSON.parse(readFileSync(join(www, "wimpeltal.webmanifest"), "utf8"));
const icons = manifest.icons ?? [];
for (const icon of icons) {
    const file = png(icon.src);
    check(icon.type === "image/png" && !!file, `manifest icon ${icon.src}: PNG file expected`);
    check(file && icon.sizes === `${file.width}x${file.height}`, `manifest icon ${icon.src}: sizes ${icon.sizes}, file is ${file?.width}x${file?.height}`);
    check(file?.colorType === 2, `manifest icon ${icon.src} must be RGB without alpha`);
}
const has = (sizes, purpose) => icons.some(i => i.sizes === sizes && (i.purpose ?? "any") === purpose);
check(has("192x192", "any"), "manifest: icon 192x192 expected");
check(has("512x512", "any"), "manifest: icon 512x512 expected");
check(has("512x512", "maskable"), "manifest: maskable icon 512x512 expected");

// A release package without the icons must not be built.
const publish = readFileSync(join(root, "Publish-Web.ps1"), "utf8");
const required = /\$requiredAssets = ([^\n]+(?:\n\s+'[^\n]+)*)/.exec(publish)?.[1] ?? "";
for (const name of [touch, fav, ...icons.map(i => i.src)].filter(Boolean))
    check(required.includes(`'${name}'`), `Publish-Web.ps1: $requiredAssets lacks ${name}`);

// The tutorial and construction panel use the same proportions as the world.
const world = readFileSync(join(root,"Wimpeltal.Web","WebAssets.World.cs"),"utf8");
const mask = readFileSync(join(root,"Wimpeltal.Core","Render","RenderBuilding.cs"),"utf8");
const castle = /0xb2 => \((\d+), (\d+)\)/.exec(world);
const preview = readFileSync(join(www,"construction.js"),"utf8");
const maskHeight = Number(/BuildMaskHeight = (\d+)/.exec(mask)?.[1] ?? 100);
check(castle && +castle[2] > 100 && +castle[2] <= maskHeight, "Tall castle must fit in construction mask");
check(castle && preview.includes(`ctx.drawImage(image,...crop,0,0,${castle[1]},${castle[2]})`), "Tutorial proportions differ from main castle");

if (problems.length) { console.error(problems.join("\n")); process.exit(1); }
console.log(`home_icon: ${checks} checks passed`);

// G7 (2.3.77): sheet slots and cell numbers are written in several places
// that cannot share code. sheet-grid.js is the source for the web client;
// this test reads the other places as text and fails when they disagree:
//
// - Publish-Web.ps1: the half-size menu list ($menus) and the compact sizes
//   that must keep cell edges on whole pixels;
// - WebAssets.Painting.cs: the [sheet, cell] of the guard hut, watchtower and
//   fortress (knights.js shows the same art through postArt), and every
//   literal Paint(..., sheet, cell) in Wimpeltal.Web/*.cs must name a used
//   slot and a cell inside its grid;
// - Resource.cs: goods cells are Resource.Type values (hub icons, the hand
//   tools 15 to 23 in wimpeltal.js and prepare-crops.mjs).
//
//   node Wimpeltal.Test/Web/sheet_numbers.mjs [repository root]
//
// Exit code 0 passed, 1 lists the disagreements.
import { readFileSync, readdirSync } from "node:fs";
import { join, dirname } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const root = process.argv[2] ?? join(here, "..", "..");
const web = join(root, "Wimpeltal.Web");
const { sheetNames, sheetGrid, menuSheets, postArt, hubIcons } =
    await import(pathToFileURL(join(web, "wwwroot", "sheet-grid.js")).href);
const read = path => readFileSync(path, "utf8");
const problems = [];
let checks = 0;
function expect(ok, message) {
    checks++;
    if (!ok) problems.push(message);
}
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
const cellsOf = slot => { const [columns, rows] = sheetGrid(slot); return columns * rows; };

// Resource.Type values in declaration order (Fish = 0, no gaps until GroupFood).
const resource = read(join(root, "Wimpeltal.Core", "Resource.cs"));
const enumBody = /enum Type\b[^{]*\{([\s\S]*?)\}/.exec(resource)?.[1] ?? "";
const types = {};
let next = null;
for (const raw of enumBody.split(/[,\n]/)) {
    const entry = raw.replace(/\/\/.*$/, "").trim();
    const match = /^([A-Za-z]+)(?:\s*=\s*(-?\d+))?$/.exec(entry);
    if (!match) continue;
    if (match[2] !== undefined) next = Number(match[2]);
    else if (next === null) continue; // aliases such as MinValue = None
    types[match[1]] = next++;
}
expect(types.Fish === 0 && types.Shield > 0, "Resource.Type could not be read: " + JSON.stringify(types));

// 1. Menu sheets: wimpeltal.js loads these with the menu variant, the package
// script scales exactly these names to half size.
const publish = read(join(root, "Publish-Web.ps1"));
const menus = /\$menus\s*=\s*((?:'[^']+'\s*,?\s*)+)/.exec(publish)?.[1].match(/'([^']+)'/g)?.map(s => s.slice(1, -1)) ?? [];
expect(same([...menus].sort(), menuSheets.map(slot => sheetNames[slot]).sort()),
    `Publish-Web.ps1 $menus ${JSON.stringify(menus)} != sheet-grid.js menuSheets ${JSON.stringify(menuSheets.map(s => sheetNames[s]))}`);
for (const slot of menuSheets) expect(typeof sheetNames[slot] === "string", `menuSheets names the retired slot ${slot}`);

// 2. Compact sizes that the package script fixes for grid sheets: every cell
// edge must fall on a whole pixel of the compact variant.
const sizeRules = [...publish.matchAll(/\$file\s+-(like|eq|in)\s+((?:'[^']+'\s*,?\s*)+)\)\s*\{\s*'(\d+):(\d+)'\s*\}/g)];
expect(sizeRules.length >= 4, "compact size rules not found in Publish-Web.ps1");
for (const [, op, list, width, height] of sizeRules) {
    const names = list.match(/'([^']+)'/g).map(s => s.slice(1, -1));
    const slots = sheetNames.map((name, slot) => [name, slot]).filter(([name]) =>
        name && names.some(pattern => op === "like" ? new RegExp("^" + pattern.replace(/\./g, "\\.").replace(/\*/g, ".*") + "$").test(name) : name === pattern));
    for (const [name, slot] of slots) {
        const [columns, rows] = sheetGrid(slot);
        expect(Number(width) % columns === 0 && Number(height) % rows === 0,
            `${name}: compact ${width}x${height} does not divide into its ${columns}x${rows} grid`);
    }
}
// prepare-crops.mjs scales the cleaned goods sheet to its own compact size.
const crops = read(join(web, "prepare-crops.mjs"));
const goodsSize = /scale=(\d+):(\d+):flags=lanczos","-frames:v","1","-c:v","libwebp",\s*"-lossless","1",join\(root,"compact",name\)/.exec(crops);
expect(!!goodsSize, "goods compact size not found in prepare-crops.mjs");
if (goodsSize) {
    const [columns, rows] = sheetGrid(sheetNames.indexOf("goods.webp"));
    expect(goodsSize[1] % columns === 0 && goodsSize[2] % rows === 0, `goods compact ${goodsSize[1]}x${goodsSize[2]} not on the ${columns}x${rows} grid`);
}

// 3. Garrison posts: knights.js (postArt) and the C# building painting.
const painting = read(join(web, "WebAssets.Painting.cs"));
const client = read(join(web, "wwwroot", "wimpeltal.js"));
const tavernSheet = sheetNames.indexOf("buildings-tavern.webp");
expect(tavernSheet === 21 && same(sheetGrid(tavernSheet), [3,1]), "brewery / inn / beer sheet must have one row");
for (const [i, name] of ["Brewery", "Tavern"].entries()) {
    expect(painting.includes(`CustomSprites.${name}Index => (${tavernSheet}, ${i})`), `${name} world art missing`);
    expect(read(join(web,"wwwroot","construction.js")).includes(`${name}: [${tavernSheet},${i},`), `${name} preview must match its facade`);
}
expect(read(join(web,"WebAssets.Interface.cs")).includes(`Paint(art, ${tavernSheet}, 2,`), "beer must use the tankard cell");
const painted = {};
for (const match of painting.matchAll(/0x([0-9a-f]{2})\s*=>\s*\((\d+),\s*(\d+)\)/g))
    painted[parseInt(match[1], 16)] = [Number(match[2]), Number(match[3])];
for (const [kind, id] of [[0, 0xab], [1, 0x9e], [2, 0x98]])
    expect(same(postArt[kind], painted[id]),
        `post kind ${kind}: knights.js postArt ${JSON.stringify(postArt[kind])} != WebAssets.Painting.cs 0x${id.toString(16)} ${JSON.stringify(painted[id])}`);
expect(Object.keys(painted).length >= 20, "building painting table not found in WebAssets.Painting.cs");
// The warehouse icon of the menus is the painted stock (0xc0).
expect(same([0, hubIcons[0]?.[0]?.[1]], painted[0xc0]), `warehouse icon ${JSON.stringify(hubIcons[0])} != stock painting ${JSON.stringify(painted[0xc0])}`);

// 4. Literal Paint(..., sheet, cell) calls in the web assets name a used slot
// and a cell inside its grid (slot 13 paints scaffolds by building id).
for (const file of readdirSync(web).filter(name => name.endsWith(".cs"))) {
    const source = read(join(web, file));
    for (const match of source.matchAll(/\bPaint\(\s*\w+\s*,\s*(\d+)\s*,\s*(\d+)\s*[,)]/g)) {
        const slot = Number(match[1]), cell = Number(match[2]);
        const where = `${file}:${source.slice(0, match.index).split("\n").length}`;
        expect(typeof sheetNames[slot] === "string", `${where}: sheet ${slot} is not a sheet slot`);
        if (typeof sheetNames[slot] === "string")
            expect(cell < cellsOf(slot), `${where}: cell ${cell} outside the ${sheetGrid(slot)} grid of ${sheetNames[slot]}`);
    }
    for (const match of painting.matchAll(/=>\s*\((\d+),\s*(\d+)\)/g)) {
        if (file !== "WebAssets.Painting.cs") break;
        const slot = Number(match[1]), cell = Number(match[2]);
        // A generated one-cell sheet, also used for the construction menu.
        if (slot === 23 && cell === 0) {
            expect(!sheetNames[23] && client.includes("worldSheets[23] = merchantSheet()") &&
                read(join(web,"wwwroot","construction.js")).includes("Merchant: [23,0,"),
                "the merchant must use its generated world sheet in both menus");
            continue;
        }
        // So is the workshop of the bowyer.
        if (slot === 24 && cell === 0) {
            expect(!sheetNames[24] && client.includes("worldSheets[24] = await bowyerSheet(workshop.image)") &&
                client.includes('decodeArt("bowyer.webp")'), "the bowyer must use the painted workshop and the two generated goods");
            continue;
        }
        // The vacant house is derived at runtime from the occupied one.
        if (slot === 0 && cell === 9 && match.input.slice(match.index-15, match.index).endsWith("ResidenceIndex ")) {
            expect(client.includes("sheet === 0 && cell === 9") && client.includes("if (vacant) cell = 6;")
                && cellsOf(0) > 6, "vacant house must use the occupied cottage");
            continue;
        }
        expect(typeof sheetNames[slot] === "string" && cell < cellsOf(slot),
            `WebAssets.Painting.cs: (${slot}, ${cell}) is not a cell of a sheet`);
    }
}

// 5. Goods cells are Resource.Type values.
const goods = sheetNames.indexOf("goods.webp");
expect(goods >= 0 && cellsOf(goods) === types.Sword + 1, `goods sheet has ${cellsOf(goods)} cells, Sword is ${types.Sword}`);
expect(same(hubIcons[goods], [["food", types.Bread], ["sword", types.Sword]]),
    `hub icons on the goods sheet ${JSON.stringify(hubIcons[goods])} != Bread/Sword ${types.Bread}/${types.Sword}`);
const hand = `cell >= ${types.Shovel} && cell <= ${types.Pincer}`;

expect(client.includes(`sheet === ${goods} && source?.handTools && ${hand}`) && client.includes(`source.handTools[cell-${types.Shovel}]`),
    `wimpeltal.js: hand tools are not the goods cells Shovel..Pincer (${hand})`);
expect(crops.includes(`i >= ${types.Shovel} && i <= ${types.Pincer}`) && crops.includes(`(i-${types.Shovel})*54`),
    `prepare-crops.mjs: hand tools are not Shovel..Pincer (${types.Shovel}..${types.Pincer})`);
expect(crops.includes(`if (slot === ${goods} && !prefix)`) && crops.includes(`slot === ${goods} ? packGoods`),
    `prepare-crops.mjs: the goods sheet is not slot ${goods}`);

if (problems.length) {
    console.log(problems.join("\n"));
    console.log(`sheet_numbers: ${problems.length} of ${checks} checks failed`);
    process.exit(1);
}
console.log(`sheet_numbers: ${checks} checks passed`);

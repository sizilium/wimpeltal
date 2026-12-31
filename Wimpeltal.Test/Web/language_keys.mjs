// A8: every English caption the web client passes to browserText() must
// have a translation for it, fr, es and nl in language.js. de and en are
// the arguments themselves. Check all remaining languages in locales.js and
// the independent co-op trade table in trade.js, including placeholders.
//
//   node Wimpeltal.Test/Web/language_keys.mjs [wwwroot]
//
// Covered: direct calls t("de","en"), text("de","en"), browserText("de","en")
// in every module, plus the tables that are passed to these functions:
// tutorial chapters and jobs, construction explanations and labels, HUD
// variants and the production rows. Captions joined by " · " or " → " are
// checked part by part, as translate() does. Exit code 1 lists the gaps.
//
// Since 2.3.77 also calls that carry all six languages themselves,
// local/t/text/browserText("de","en","it","fr","es","nl"): no argument may be
// empty, and a phrase (text with a space) must differ between de and en
// (a copy left untranslated). Arguments may span several lines and may be
// joined with +. A call with only string arguments but neither two nor six of
// them is reported too (a lost or extra language).
import { readFileSync, readdirSync } from "node:fs";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const root = process.argv[2] ?? join(here, "..", "..", "Wimpeltal.Web", "wwwroot");
const str = String.raw`"((?:[^"\\]|\\.)*)"`;
const unquote = s => JSON.parse('"' + s + '"');

const language = readFileSync(join(root, "language.js"), "utf8");
const table = new Map();
const problems = [];
const extraCodes = ["pt","pl","tr","sv","zh","hi","ar"];
const codes = ["de","en","it","fr","es","nl",...extraCodes];
const locales = readFileSync(join(root, "locales.js"), "utf8");
const trade = readFileSync(join(root, "trade.js"), "utf8");
const params = s => (s.match(/\{\w+\}/g) ?? []).sort().join(",");
function checkOrder(file, list, expected) {
    if (!list || JSON.parse(list).join(",") !== expected.join(","))
        problems.push(file + ": unexpected translation columns");
}
checkOrder("locales.js", locales.match(/const extraLanguages = (\[.*\]);/)?.[1], extraCodes);
checkOrder("trade.js", trade.match(/const languages = (\[.*\]);/)?.[1], codes);
for (const code of codes) {
    const sizes = language.match(new RegExp("^\\s*" + code + ": (\\[.*\\]),?$", "m"))?.[1];
    if (!sizes || JSON.parse(sizes).length !== 5) problems.push("language.js: missing map sizes for " + code);
}
const rows = trade.match(/const messages = \{([\s\S]*?)\n\};/)?.[1].trim().split("\n") ?? [];
if (!rows.length) problems.push("trade.js: missing captions");
for (const row of rows) {
    const values = JSON.parse(row.slice(row.indexOf(":") + 1).trim().replace(/,$/,""));
    if (values.length !== codes.length || values.some(s => !s.trim() || params(values[1]) !== params(s)))
        problems.push("trade.js: incomplete translations for " + values[1]);
}
const extra = new Map();
for (const line of locales.split("\n")) {
    if (!line.trim().startsWith('["')) continue;
    const [key, values] = JSON.parse(line.trim().replace(/,$/,""));
    if (extra.has(key)) problems.push('locales.js: duplicate "' + key + '"');
    if (values.length !== extraCodes.length || values.some(s => !s.trim() || params(key) !== params(s)))
        problems.push('locales.js: incomplete translation or placeholder mismatch for "' + key + '"');
    extra.set(key, values);
}
for (const match of language.matchAll(new RegExp(String.raw`^\s*\[${str},\s*\[\s*${str}\s*,\s*${str}\s*,\s*${str}\s*,\s*${str}\s*\]\s*\]`, "gm"))) {
    const [english, ...rest] = match.slice(1).map(unquote);
    if (table.has(english)) continue;
    table.set(english, rest);
    if (rest.some(text => !text.trim() || params(text) !== params(english))) problems.push(`language.js: missing text or placeholder for "${english}"`);
}
// Rows that do not match the strict four-column shape above.
for (const match of language.matchAll(new RegExp(String.raw`^\s*\[${str},\s*\[`, "gm"))) {
    const english = unquote(match[1]);
    if (!table.has(english)) problems.push(`language.js: row "${english}" does not have exactly four translations`);
}

function known(english) {
    if (table.has(english)) return true;
    for (const separator of [" → ", " · "])
        if (english.includes(separator)) return english.split(separator).every(known);
    return false;
}

const used = new Map();
function use(english, where) {
    if (!english || !/[A-Za-z]/.test(english) || english.startsWith("{")) return;
    if (!used.has(english)) used.set(english, where);
}

for (const file of readdirSync(root).filter(name => name.endsWith(".js")).sort()) {
    const source = readFileSync(join(root, file), "utf8");
    const line = index => file + ":" + (source.slice(0, index).split("\n").length);
    for (const match of source.matchAll(new RegExp(String.raw`\b(?:t|text|browserText)\(\s*${str}\s*,\s*${str}\s*\)`, "g")))
        use(unquote(match[2]), line(match.index));
    for (const match of source.matchAll(/\b(?:t|text|browserText)\(\s*'((?:[^'\\]|\\.)*)'\s*,\s*'((?:[^'\\]|\\.)*)'\s*\)/g))
        use(match[2], line(match.index));
    const tables = {
        // Key:["de","en","de text","en text",sheet,cell]
        "tutorial.js": [new RegExp(String.raw`\w+:\[${str},${str},${str},${str},\d+,\d+\]`, "g"), [1, 3]],
        // ["de","en","plan",n,"de goals","en goals"]
        "tutorial.js ": [new RegExp(String.raw`\[${str},${str},${str},\d+,${str},${str}\]`, "g"), [1, 4]],
        // Key:["de","en"]
        "construction.js": [new RegExp(String.raw`\w+:\[${str},${str}\]`, "g"), [1]],
        // Code:["icon","de","en"]
        "hud.js": [new RegExp(String.raw`\w+:\[${str},${str},${str}\]`, "g"), [2]],
        // [n, "de", "en"]
        "wimpeltal.js": [new RegExp(String.raw`\[\d+,\s*${str},\s*${str}\]`, "g"), [1]]
    };
    for (const [name, [pattern, columns]] of Object.entries(tables)) {
        if (name.trim() !== file) continue;
        for (const match of source.matchAll(pattern))
            for (const column of columns) use(unquote(match[column + 1]), line(match.index));
    }
}

// Calls scanned argument by argument (strings in "", '' or `` without ${}).
function literal(source, at) {
    const quote = source[at];
    if (!`"'\``.includes(quote)) return null;
    let i = at + 1, value = "";
    while (i < source.length && source[i] !== quote) {
        if (source[i] === "\\") { value += source.slice(i, i + 2); i += 2; continue; }
        if (quote === "`" && source[i] === "$" && source[i + 1] === "{") return null;
        if (source[i] === "\n" && quote !== "`") return null;
        value += source[i++];
    }
    if (i >= source.length) return null;
    let parsed;
    try { parsed = quote === '"' ? unquote(value) : unquote(value.replace(/\\(['`])/g, "$1").replace(/"/g, '\\"')); }
    catch { parsed = value; }
    return { value: parsed, end: i + 1 };
}
const skip = (source, i) => { while (/\s/.test(source[i] ?? "")) i++; return i; };
function stringArguments(source, open) {
    const args = [];
    let i = skip(source, open + 1);
    if (source[i] === ")") return args;
    for (;;) {
        let part = literal(source, i);
        if (!part) return null;
        let value = part.value;
        i = skip(source, part.end);
        while (source[i] === "+") {
            const next = literal(source, skip(source, i + 1));
            if (!next) return null;
            value += next.value;
            i = skip(source, next.end);
        }
        args.push(value);
        if (source[i] === ",") { i = skip(source, i + 1); if (source[i] === ")") return args; continue; }
        return source[i] === ")" ? args : null;
    }
}
let sixCalls = 0;
const sameWords = new Map();
for (const file of readdirSync(root).filter(name => name.endsWith(".js")).sort()) {
    const source = readFileSync(join(root, file), "utf8");
    const line = index => file + ":" + (source.slice(0, index).split("\n").length);
    for (const match of source.matchAll(/(?<![\w.$])(local|localText|t|text|browserText)\(/g)) {
        if (/function\s*$/.test(source.slice(Math.max(0, match.index - 12), match.index))) continue;
        const args = stringArguments(source, match.index + match[0].length - 1);
        if (!args || args.length < 2) continue;
        const where = line(match.index);
        if (args.length === 2) { use(args[1], where); continue; }
        if (args.length !== 6) { problems.push(`${where}: ${match[1]}() with ${args.length} languages instead of 2 or 6: "${args[0].slice(0, 50)}"`); continue; }
        sixCalls++;
        if (args[1] && !extra.has(args[1])) problems.push(where + ': missing extra translation for "' + args[1] + '"');
        const names = ["de", "en", "it", "fr", "es", "nl"];
        args.forEach((value, i) => { if (!value.trim()) problems.push(`${where}: ${match[1]}() has an empty ${names[i]} text ("${args[0].slice(0, 50)}")`); });
        if (args[0].trim() && args[0] === args[1]) {
            if (/\s/.test(args[0].trim())) problems.push(`${where}: ${match[1]}() has the same de and en text "${args[0].slice(0, 60)}"`);
            else sameWords.set(args[0], where);
        }
    }
}

// localText(...row) spreads the six legacy languages in these menus.
for (const name of ["friends-ui.js", "multiplayer-ui.js", "player-marks.js"]) {
    const src = readFileSync(join(root,name),"utf8");
    const pattern = new RegExp(String.raw`^\s*\w+:\s*\[\s*${str}\s*,\s*${str}\s*,\s*${str}\s*,\s*${str}\s*,\s*${str}\s*,\s*${str}\s*\]`, "gm");
    for (const match of src.matchAll(pattern)) {
        const english = unquote(match[2]);
        if (!extra.has(english)) problems.push(name + ": missing translations for " + english);
    }
}
for (const match of readFileSync(join(root, "index.html"),"utf8").matchAll(/data-(?:label-|description-)?en="([^"]+)"/g))
    use(match[1], "index.html");

for (const key of table.keys()) if (!extra.has(key)) problems.push('locales.js: missing caption "' + key + '"');
const missing = [...used].filter(([english]) => !known(english));
for (const [english, where] of missing) problems.push(`${where}: no translation for "${english}"`);
for (const problem of problems) console.log(problem);
if (sameWords.size) console.log(`same single word in de and en (allowed): ${[...sameWords].map(([w, at]) => `${w} (${at})`).join(", ")}`);
console.log(`${codes.length} languages, ${extra.size} extra rows, ${rows.length} trade rows, ${used.size} captions checked, ${sixCalls} six-language calls, ${table.size} table rows, ${problems.length} problems`);
process.exit(problems.length ? 1 : 0);

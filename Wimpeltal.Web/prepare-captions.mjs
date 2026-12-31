// Keep the checked-in, auditable caption tables intact. Only the staged
// web package needs a separate file for each language.
import {readFileSync, writeFileSync} from "node:fs";
import {join} from "node:path";

const root = process.argv[2];
const read = file => readFileSync(join(root, file), "utf8");
const language = read("language.js"), locales = read("locales.js");
const extra = JSON.parse(locales.match(/const extraLanguages = (\[.*\]);/)[1]);
const first = JSON.parse(language.match(/const languages = (\[.*), \.\.\.extraLanguages\];/)[1] + "]");

function split(source, name, codes) {
    const table = source.match(new RegExp("const " + name + " = new Map\\(\\[([\\s\\S]*?)\\n\\]\\);"));
    if (!table) throw new Error("Missing table " + name);
    const rows = table[1].split("\n").map(line => line.trim())
        .filter(line => line && !line.startsWith("//")).map(line => JSON.parse(line.replace(/,$/, "")));
    if (!rows.length || rows.some(([key, values]) => !key || values.length !== codes.length))
        throw new Error("Incomplete table " + name);
    codes.forEach((code, index) => {
        const values = rows.map(([key, row]) => [key, row[index]]);
        writeFileSync(join(root, "captions-" + code + ".json"), JSON.stringify(values));
    });
    return source.replace(table[0], "const " + name + " = new Map();");
}

writeFileSync(join(root, "language.js"), split(language, "translations", first)
    .replace("const splitCaptions = false;", "const splitCaptions = true;"));
writeFileSync(join(root, "locales.js"), split(locales, "labels", extra));

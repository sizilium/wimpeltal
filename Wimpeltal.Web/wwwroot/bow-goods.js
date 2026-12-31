import { goodIcon, sprite, stockRow } from "./construction.js";
import { goods } from "./distribution.js";

// Product IDs on the bowyer sheet differ from the stock menu's goods IDs.
export function bowName(t, product) {
    return product === 1 ? t("Bogen","Bow") : t("Pfeilbündel","Arrow bundle");
}

export function bowItem(sheets,t,kind,count,repeatIcons=false) {
    const item = document.createElement("span");
    item.className = "bow-item";
    const product = kind === 1 || kind === 2;
    const name = product ? bowName(t,kind) : t(...goods[kind]);
    item.title = name;
    item.setAttribute("role","img");
    item.setAttribute("aria-label",count + " " + name);
    for (let i=0; i<(repeatIcons ? count : 1); ++i)
        item.append(product ? sprite(sheets,24,kind) : goodIcon(sheets,kind));
    if (!repeatIcons) item.append(String(count));
    return item;
}

export function bowCosts(sheets,t) {
    const section = document.createElement("section");
    section.className = "bow-output";
    for (const kind of [1,2]) {
        const row = document.createElement("div");
        row.className = "bow-formula";
        const inputs = document.createElement("span");
        inputs.append(bowItem(sheets,t,6,1,true));
        if (kind === 1) inputs.append("+",bowItem(sheets,t,11,1,true));
        row.append(inputs,"→",bowItem(sheets,t,kind,kind === 1 ? 1 : 3,true));
        section.append(row);
    }
    return section;
}

// Rows of the common store, for the bow maker and the archer posts.
export function bowStock(sheets,t,amounts) {
    return amounts.map(([kind,amount]) => kind === 1 || kind === 2
        ? stockRow(sheets,kind,bowName(t,kind),amount,null,(all,product) => sprite(all,24,product))
        : stockRow(sheets,kind,t(...goods[kind]),amount));
}

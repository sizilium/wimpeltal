// Keep retired slots stable for the renderer and diagnostics.
export const sheetNames = ["buildings-civic.webp", "buildings-frontier.webp", "buildings-trades.webp", null,
        null, "menu-icons.webp", "forest-stone.webp", "menu-emblems.webp", null,
        "goods.webp", "settlement-markers.webp", "workers-directions.webp", "player-portraits.webp", null, "professions-alternate.webp", "professions.webp", "main-castle.webp", "windmill.webp", "watch-hut.webp",
        "workers-turn.webp","birch.webp","buildings-tavern.webp","monuments.webp"];

// Slot and cell numbers used by name in other modules. WebAssets.Painting.cs,
// Publish-Web.ps1 and prepare-crops.mjs repeat some of them; the test
// Wimpeltal.Test/Web/sheet_numbers.mjs fails when they disagree.
// Sheets that load the half-size menu variant (Publish-Web.ps1 $menus).
export const menuSheets = [5, 7, 12, 14, 15];
// [sheet, cell] of the guard hut, watchtower and fortress, indexed by the
// post kind of DistributionValues (WebAssets.Painting.cs 0xab, 0x9e, 0x98).
export const postArt = [[18, 0], [0, 2], [0, 1]];
// CSS icons cut from the original sheets, as [class, cell] per sheet.
// Goods cells are Resource.Type values (bread, plank, sword).
export const hubIcons = {
    0: [["warehouse", 5]],
    5: [["chart", 4], ["gear", 5], ["play", 6], ["book", 7], ["flag", 8]],
    7: [["shield", 4], ["save", 0]],
    9: [["food", 5], ["sword", 24]], 12: [["people", 14]]
};

export function sheetGrid(index) {
    if (index === 22) return [6, 9];
    if (index === 21) return [3, 1];
    const columns = index === 19 ? 4 : index >= 16 ? 1 : index === 9 || index === 14 || index === 15 ? 5 : index === 12 ? 4 : 3;
    return [columns, index === 19 ? 3 : columns];
}

// The release builder supplies a whole RGBA sheet. The browser fallback
// reads one cell at a time to bound its temporary memory.
export function cropGrid(sheet, columns, rows, compact, read) {
    const width = Math.floor(sheet.width / columns), height = Math.floor(sheet.height / rows);
    const cells = [];
    for (let cell = 0; cell < columns * rows; cell++) {
        const originX = cell % columns * width, originY = Math.floor(cell / columns) * height;
        const margin = columns === 1 ? 0 : compact && width <= 125 ? 2 : 4;
        const {pixels, stride, offset} = read(originX, originY, width, height);
        let left = width, right = -1, top = height, bottom = -1;
        for (let y = margin; y < height - margin; y++) {
            for (let x = margin; x < width - margin; x++) {
                if (pixels[offset + (y * stride + x) * 4 + 3] < 128) continue;
                left = Math.min(left, x);
                right = Math.max(right, x);
                top = Math.min(top, y);
                bottom = Math.max(bottom, y);
            }
        }
        cells.push(right >= 0 ? [originX + left, originY + top, right - left + 1, bottom - top + 1] : null);
    }
    return cells;
}

export function removePaper(pixels, width, height) {
    const queue = new Int32Array(width * height);
    let end = 0;
    function visit(index) {
        const offset = index * 4;
        if (pixels[offset + 3] === 0 ||
            Math.min(pixels[offset], pixels[offset + 1], pixels[offset + 2]) < 232)
            return;
        pixels[offset + 3] = 0;
        queue[end++] = index;
    }
    for (let x = 0; x < width; x++) {
        visit(x);
        visit((height - 1) * width + x);
    }
    for (let y = 0; y < height; y++) {
        visit(y * width);
        visit(y * width + width - 1);
    }
    for (let start = 0; start < end; start++) {
        const index = queue[start];
        if (index % width !== 0) visit(index - 1);
        if ((index + 1) % width !== 0) visit(index + 1);
        if (index >= width) visit(index - width);
        if (index < width * (height - 1)) visit(index + width);
    }
    // Remove the white matte only along the flood-filled outer contour.
    for (let i = 0; i < pixels.length; i += 4) {
        if (!pixels[i+3] || (pixels[i-1] && pixels[i+7] && pixels[i-width*4+3] && pixels[i+width*4+3])) continue;
        const white = Math.min(pixels[i], pixels[i+1], pixels[i+2]);
        const alpha = Math.min(1, (245 - white) / 132);
        if (alpha >= 1 || alpha <= 0) continue;
        for (let c = i; c < i + 3; c++) pixels[c] = 255 - (255 - pixels[c]) / alpha;
        pixels[i+3] *= alpha;
    }
}

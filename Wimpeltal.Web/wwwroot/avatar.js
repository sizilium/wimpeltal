import { localText } from "./locales.js";
import { avatarIndex, chooseAvatar, portraits } from "./profile-sync.js";
import { sprite } from "./construction.js";
import { sheetNames } from "./sheet-grid.js";
import { browserText as t } from "./language.js";

// Keep the cosmetic choice separate from PlayerFace, which controls AI ownership.
// These faces are outside the AI roster. Keep their original colours even
// after a statistics panel sets the team tint on the profession sheets.
const human = 11; // PlayerFace.You minus one in the web roster and report
let online = [];
export function setMultiplayerPlayers(players) { online = players; }
export function multiplayerName(face) {
    const seat = face - human;
    const player = online[seat];
    if (player) return player.name || localText("Spieler","Player","Giocatore","Joueur","Jugador","Speler") + " " + (seat+1);
}
export function portraitByIndex(sheets, index) {
    return sprite(sheets, ...(portraits[index] ?? portraits[0]), -1);
}
export function playerPortrait(sheets, face) {
    const player = online[face - human];
    if (player) return portraitByIndex(sheets, player.avatar);
    return face === human ? sprite(sheets, ...portraits[avatarIndex()], -1) : sprite(sheets, 12, face);
}

// The profile shows a face far larger than a list does. Weak devices keep only
// half-size sheets in memory, so fetch the painted sheet for this one picture.
export function largePortrait(sheets, face) {
    const icon = playerPortrait(sheets, face);
    const player = online[face - human];
    const [sheet, cell] = player ? portraits[player.avatar] ?? portraits[0] : face === human ? portraits[avatarIndex()] : [12, face];
    const small = sheets[sheet], crop = small?.cells[cell];
    if (!crop) return icon;
    const name = sheetNames[sheet];
    const version = JSON.parse(document.getElementById("full-art")?.textContent || "{}")[name];
    const full = new Image();
    full.src = new URL(name + "?art=" + (version ?? "25"), document.baseURI);
    full.decode().then(() => {
        const k = full.naturalWidth / (small.image.naturalWidth || small.image.width);
        if (!(k >= 1)) return;
        const size = 512, scale = size * .97 / Math.max(crop[2], crop[3]);
        const w = crop[2] * scale, h = crop[3] * scale;
        icon.width = icon.height = size;
        const c = icon.getContext("2d");
        c.imageSmoothingQuality = "high";
        c.drawImage(full, ...crop.map(v => v * k), (size - w) / 2, (size - h) / 2, w, h);
    }).catch(() => {}); // Offline the small picture stays.
    return icon;
}

export function avatarPicker(sheets) {
    let selected = avatarIndex();
    const group = document.createElement("div");
    group.className = "avatar-picker";
    const title = document.createElement("strong");
    title.textContent = t("Dein Avatar", "Your avatar");
    const choices = document.createElement("div");
    choices.setAttribute("role", "group");
    choices.setAttribute("aria-label", title.textContent);
    group.append(title, choices);
    for (const [index, portrait] of portraits.entries()) {
        const option = document.createElement("button");
        option.type = "button";
        const label = index % 6 < 3 ? t("Männlicher Avatar", "Male avatar") : t("Weiblicher Avatar", "Female avatar");
        option.setAttribute("aria-label", label + " " + (Math.floor(index / 6) * 3 + index % 3 + 1));
        option.setAttribute("aria-pressed", String(index === selected));
        option.append(sprite(sheets, ...portrait, -1));
        option.onclick = () => {
            if (selected === index) return chooseAvatar(index);
            choices.children[selected].setAttribute("aria-pressed", "false");
            selected = index;
            option.setAttribute("aria-pressed", "true");
            chooseAvatar(index);
        };
        choices.append(option);
    }
    return group;
}

import { browserText } from "./language.js";

export function backButton(onBack) {
    const back = document.createElement("button");
    back.type = "button";
    back.className = "menu-back";
    back.textContent = "‹";
    back.title = browserText("Zurück", "Back");
    back.setAttribute("aria-label", back.title);
    back.onclick = onBack;
    return back;
}

// Only expose routes the engine accepts from the current panel.
const parents = {
    people:"ShowStatMenu",
    report:"ShowStatMenu",
    rations:"ShowSettlerMenu", transport:"ShowSettlerMenu",
    directions:"ShowCastleResources", save:"BackToGame", options:"BackToGame", quit:"BackToGame"
};
export function installBack(panel, menu, invoke) {
    const action = parents[menu];
    const header = panel?.querySelector(":scope > header");
    if (!action || !header) return;
    header.querySelector(".menu-back")?.remove();
    header.prepend(backButton(()=>{
        if (panel.closest("[inert]") || panel.querySelector("[aria-busy=true]") || panel.matches("[aria-busy=true]")) return;
        const cancel = panel.querySelector("aside:not([hidden]) :is(#slot-cancel,.slot-keep)");
        if (cancel) cancel.click();
        else invoke("ChooseGameMenu",action);
    }));
}

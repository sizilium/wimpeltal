import { localText } from "./locales.js";
import { sheetNames, sheetGrid, cropGrid, removePaper, menuSheets, hubIcons } from "./sheet-grid.js";
import { recoverySlot } from "./recovery.js";
import { restoreCampaign, unlockedMissions, missionLabel, opensAt } from "./campaign.js";
export { unlockedMissions };
export function rememberMission(lastMission) { chooseSettings({lastMission}); }
import { chooseSettings, profileSettings, avatarIndex, portraits } from "./profile-sync.js";
import { profileKey, readPreference, readSaves, commitSave, requestPersistence } from "./storage.js";
import { pennant, depotRack } from "./pennant.js";
export function pennantPixels(w, h, team, phase, depot) { return bgra(pennant(w,h,team,phase,depot)); }
export function depotPixels(w, h, stones) { return bgra(depotRack(w,h,stones)); }
import { skiff } from "./skiff.js";
export function skiffPixels(view, frame, width, height, seatX, seatY) {
    return bgra(skiff(view, frame, width, height, seatX, seatY));
}
export { cargoPixels } from "./cargo.js";
import { landscapePixels as drawLandscape } from "./landscape.js";
import { clearBed } from "./work-Sawmill.js";
import { roundPaddock } from "./work-PigFarm.js";
import { cottage, vacantHouse } from "./work-Residence.js";
export function landscapePixels(id, width, height) {
    return drawLandscape(id, width, height, worldSheets[6], worldSheets[20]);
}
import { captureGate } from "./work-TrainingArena.js";
import { prepareHearths } from "./workshops.js";
export { workshopPixels } from "./workshops.js";
export { markerPixels } from "./markers.js";
export { controlPixels } from "./controls.js";
import { installHud } from "./hud.js";
import { browserText, mapSizeName, localize, chooseLanguage, languagePreference, withLanguage } from "./language.js";
export { languagePreference } from "./language.js";
// The release number of the package ("dev" in a plain developer run).
export const releaseVersion = () => document.querySelector("script[data-version]")?.dataset.version ?? "";
import { installAdvisor } from "./advisor.js";
export { advisorState, advisorPoint, bridgeQuestion } from "./advisor.js";
import { installTutorial } from "./tutorial.js";
export { renderTutorial, tutorialPoint } from "./tutorial.js";
export { renderHud, renderDeposits, reportSurvey } from "./hud.js";
import { updateLandscape } from "./ambience.js";
import { updateSurf } from "./surf-sound.js";
import { knightWardrobe, guardKitPixels, wardrobeRows } from "./knight-kit.js";
export function guardKit(view,rank) { return bgra(guardKitPixels(view,rank)); }
import { surveyOutfit } from "./geologist.js";
export function surveyPixels(direction, walking) { return bgra(surveyOutfit(direction, walking)); }
import { drawForesterPortrait, foresterOutfit } from "./forester.js";
import { tradeOutfit } from "./trade-outfit.js";
export function tradePixels(trade, direction) { return bgra(tradeOutfit(trade, direction)); }
export function foresterPixels(direction, woman) {
    const layer = foresterOutfit(direction, woman);
    return bgra(layer.getContext("2d").getImageData(0,0,layer.width,layer.height).data);
}
import { createSquirrel } from "./squirrel.js";
import { createNap } from "./miner-nap.js";
import { createCaravans } from "./caravans.js";
import { createSiegeArt, paintFracture } from "./siege-art.js";
import { siegeMaterials } from "./siege-machine.js";
import { retainSiegePeople } from "./siege-people.js";
import { playSiege } from "./siege-sound.js";
import { portraitsReady } from "./bow-portraits.js";
import { createArchery } from "./archery.js";
import { createBridges, createBridgeCursor } from "./bridges.js";
import { playArrow } from "./arrow-sound.js";
function drawEffect(id, count, clipBottom, bytes) {
    draw(id, count, clipBottom, 0, bytes);
}
export const drawSquirrel = createSquirrel(texture, drawEffect);
import { createBirds } from "./birds.js";
export const drawBirds = createBirds(texture, drawEffect);
import { createVillage } from "./village.js";
export const drawVillage = createVillage(texture, drawEffect);
import { installOverview } from "./minimap.js";
export { mapOverview, mapCamera, mapBlink, mapAdvice, mapSiege } from "./minimap.js";
import { goods, prepareDistribution, prepareStocks } from "./distribution.js";
export { stockCounts } from "./distribution.js";
import { drawMill } from "./mill.js";
import { drawScaffold, landmarkScaffold } from "./scaffolds.js";
import { constructionPlan as sitePlan } from "./building-stages.js";
import { landmarkMotion } from "./landmarks.js";
export function constructionPlan(id, width, height, scaffold) {
    return sitePlan(id, width, height, scaffold, worldSheets[17], budget.quality===0, worldSheets[0]);
}
import { merchantSheet } from "./merchant.js";
import { bowyerSheet, createBowyers } from "./bowyer.js";
import { retainWorkerArt } from "./bow-portraits.js";
import { keepSettlers } from "./painted-settler.js";
export function millPixels(width, height, phase) {
    return bgra(drawMill(worldSheets[17], width, height, phase));
}
import { prepareKnights } from "./knights.js";
import { prepareSite } from "./site.js";
import { prepareWorkplace, buildingInfo, wagonSite } from "./workplace.js";
import { showGuide, guideTitle } from "./production-guide.js";
import { installScreenMode, expanded, setExpanded, homeScreenApp, appAtRest } from "./screen-mode.js";
import { installPhoneTip } from "./iphone-guide.js";
import { keepPageScale, keepScreenOn } from "./screen-guard.js";
import { backButton, installBack } from "./menu-back.js";
import { multiplayerName, playerPortrait } from "./avatar.js";
import { prepareOptions, syncGraphicsIndicator } from "./options.js";
import { menuValley } from "./menu-valley.js";
let refreshValley;
import { installMultiplayer } from "./multiplayer.js";
import { announceMultiplayer, cancelQueuedMultiplayer } from "./multiplayer-ui.js";
let multiplayer;
import { initSync, syncNow, syncSaved, credential, finishSignIn } from "./save-sync.js";
import { syncTime, prepareSaves, saveFailure, noteSaved, noteSaveError, clearSaveError, offerCleanup } from "./saves.js";
export { workforceCounts } from "./construction.js";
import { updateReport } from "./report.js";
import { fillResult } from "./result.js";
import { victorySound } from "./victory.js";
import { installChronicle, prepareReport, readProfiles, renderRival } from "./rivals.js";
export function realmReport(names, values) {
    updateReport(gameMenus.querySelector("[data-hub=report] .report-chart"), worldSheets, browserText, names, values);
}
import { installSiege, siegeName, siegePicture } from "./siege-ui.js";
export { siegePins, openSiegeLetter } from "./siege-ui.js";
import { installShips, seaIcon } from "./ship-ui.js";
import { installFleet } from "./fleet.js";
export { shipPins } from "./ship-ui.js";
import { buildingIcons, goodIcon, knightImage, types, sprite, menuGlyph, focusWithoutHint, installHints, prepareConstruction, prepareWorkforce } from "./construction.js";
import { installGameInput } from "./browser-input.js";
import { hasKeyboardHints, revealMenuSection } from "./touch-ui.js";
const canvas = document.querySelector("#game");
const status = document.querySelector("#loading");
// Every call from JS into the game passes this safety net. Other modules
// receive these two functions, so the rule covers all entry points.
// A WebAssembly trap, a runtime exit or a failed frame stops the game with
// a message. A managed exception in an entry that may change the game
// (input, menus, saving, loading, results ...) stops it as well: the engine
// state may be half updated, so no checkpoint may be written over the last
// good one, and a reload resumes from that one. Only a single managed
// exception in an entry that just reads (READ_ONLY_ENTRIES) leaves the engine
// running: the player sees a short note and the cause is reported once. A
// second one within a minute also stops the game.
let engineDepth = 0, engineStopped = false, lastSlip = -Infinity;
const fatalEngineText = /RuntimeError|unreachable|out of bounds|ExitStatus|Aborted\(|runtime (?:has )?(?:already )?exited|out of memory|OutOfMemory/i;
// Entries whose C# side only reads (checked in 2.3.77 against the bodies in
// Wimpeltal.Web/*.cs; SurveyAt, despite its name, orders a survey).
// RecoverySnapshot serialises without changing the game; FullscreenChanged
// only sets a display flag. Add an entry here only after reading its body.
const READ_ONLY_ENTRIES = new Set(["AdvisorHints", "SelectedMonument", "ConstructionChoices", "TooltipKey", "ResultInfo", "RealmReplay", "RealmReportValues",
    "RivalProfiles", "Chronicle", "SetupPlayers", "SetupCharacters", "MissionCatalog", "MissionInfo", "DistributionValues",
    "SaveNames", "SaveDetails", "CurrentSaveNames", "CanDeleteSave", "EditingText", "RecoverySnapshot",
    "FullscreenChanged"]);
function engineFailure(error, entry) {
    if (error && typeof error === "object") {
        if (error.wimpeltalReported) return error;
        try { error.wimpeltalReported = true; } catch {}
    } else error = Object.assign(new Error(String(error)), {wimpeltalReported: true});
    if (engineStopped) return error;
    const text = String(error.name ?? "") + " " + String(error.message ?? "");
    const fatal = fatalEngineText.test(text) || /texture allocation failed/.test(text) || !READ_ONLY_ENTRIES.has(entry) ||
        performance.now() - lastSlip < 60000 || !running;
    if (!fatal) {
        lastSlip = performance.now();
        window.wimpeltalDiagnostics?.report(error, "engine");
        console.error(entry, error);
        actionFailedNote();
        return error;
    }
    fail(error);
    return error;
}
function callEngine(entry, args) {
    if (engineStopped) throw Object.assign(new Error("Game stopped"), {wimpeltalReported: true});
    engineDepth++;
    if (entry !== "Frame" && entry !== "AdvisorSites" && entry !== "AdvisorProgress" &&
        entry !== "AdvisorHints" && entry !== "SiegeAdvice") still?.wake();
    try { return DotNet.invokeMethod("Wimpeltal.Web", entry, ...args); }
    catch (error) { throw engineFailure(error, entry); }
    finally { engineDepth--; }
}
const invoker = (entry, ...args) => callEngine(entry, args);
const invoke = (entry, ...args) => {
    if (engineStopped) return Promise.reject(Object.assign(new Error("Game stopped"), {wimpeltalReported: true}));
    let pending;
    still?.wake();
    try { pending = DotNet.invokeMethodAsync("Wimpeltal.Web", entry, ...args); }
    catch (error) { return Promise.reject(engineFailure(error, entry)); }
    return pending.catch(error => { throw engineFailure(error, entry); });
};
function actionFailedNote() {
    const label = document.querySelector("#save-status");
    if (!label || lastSaveSucceeded === null) return;
    clearSaveStatus();
    label.classList.add("error");
    label.textContent = browserText("Diese Aktion ist fehlgeschlagen. Die Partie läuft weiter.",
        "This action failed. Your game continues.");
    saveTimer = setTimeout(clearSaveStatus, 6500);
}
// Failures outside a call into the game, e.g. from runtime timers. Only a
// WebAssembly trap or a runtime exit stops the game; other script errors don't.
function runtimeFailure(event) {
    const reason = event.reason ?? event.error ?? event.message;
    if (!running || engineStopped || reason?.wimpeltalReported) return;
    if (/RuntimeError|ExitStatus|Aborted\(|runtime (?:has )?(?:already )?exited|mono_background_exec/i.test(
        String(reason?.name ?? "") + " " + String(reason?.message ?? reason))) fail(reason);
}
// Store the game for play without network, once the menu stands.
window.addEventListener("wimpeltal-ready", () => startOffline(compactOnly), { once: true });
window.addEventListener("wimpeltal-ready", () => {
    window.addEventListener("error", runtimeFailure);
    window.addEventListener("unhandledrejection", runtimeFailure);
}, { once: true });

let profileOpen = false, signInNotice;
const frontMenu = document.querySelector("#front-menu");
const recovery = recoverySlot(invoker, available => {
    frontMenu.querySelector("[data-menu=resume]").hidden = !available;
    frontMenu.querySelector("[data-menu=new]").classList.toggle("primary", !available);
}, () => recoveryWarning(false), () => syncNow(false), credential);
const stage = document.querySelector("#stage");
installScreenMode();
installPhoneTip(frontMenu);
const setupClose = document.querySelector("#setup-close");
const gameMenus = document.querySelector("#game-menus");
const residentBatches = new Map();
let createBatch;
let still, gl, streamBatch, groundBatch, groundPan, resolution, atlasSize, running = false, logicalWidth, logicalHeight, menuVisible;
const textures = new Map();
import { createMeadow, meadowTints } from "./meadow.js";
import { createMassif, rockMix } from "./massif.js";
import { startOffline } from "./offline.js";
import { RenderBudget, rasterSize } from "./render-budget.js";
import { StillPicture, stillInterval } from "./still-picture.js";
import { createSplendour } from "./splendour.js";
import { createBlaze } from "./blaze.js";
import { createSea } from "./sea.js";
import { createShips } from "./ship.js";
import { seaPlots } from "./sea-records.js";
let budget, raster, bufferLimit, textureLimit, reducedUniform, crispWorkers;
let atlasTarget, pageInfo, maxPages;
// The high level draws the world through splendour.js. It asks for nothing
// until a map is shown at that level on a device that is not weak.
let basicProgram, groundAtlas;
const splendour = createSplendour({
    get gl() { return gl; }, get canvas() { return canvas; }, get budget() { return budget; },
    get raster() { return raster; }, get width() { return logicalWidth; }, get height() { return logicalHeight; },
    get limit() { return Math.min(textureLimit, bufferLimit); }, get menuVisible() { return menuVisible; },
    get flatAtlas() { return atlasTarget === gl.TEXTURE_2D; }, get program() { return basicProgram; },
    get stream() { return streamBatch; }, get ground() { return groundBatch; },
    get groundAtlas() { return textures.get(groundAtlas); },
    async painting() { return (await decodeArt("terrain-materials.webp")).image; }
});
// Burning buildings in depth, only at that same level.
const blaze = createBlaze({
    get gl() { return gl; }, get budget() { return budget; }, get menuVisible() { return menuVisible; },
    get width() { return logicalWidth; }, get height() { return logicalHeight; },
    get flatAtlas() { return atlasTarget === gl.TEXTURE_2D; }, get program() { return basicProgram; },
    get stream() { return streamBatch; }, atlas(id) { return textures.get(id); }, bindAtlas,
    batch() { return createBatch(); },
    draw(id, count, words) { draw(id, count, logicalHeight, 0, words); },
    glow(count) { splendour.glow(count); }
});
// The sea of an island world, on every level.
const coast = {
    get gl() { return gl; }, get budget() { return budget; }, get width() { return logicalWidth; }, get height() { return logicalHeight; },
    sound(event, gain, pan) { if (effectsEnabled && volume && !document.hidden) playSiege(audio, volumeNode, playing, event, gain, pan, pan, false); },
    get level() { return budget.weak ? 0 : budget.quality; }, get forest() { return worldSheets[6]; },
    async art(path) { return (await decodeArt(path)).image; },
    restore() {
        gl.useProgram(basicProgram);
        gl.activeTexture(gl.TEXTURE0);
        gl.bindVertexArray(streamBatch.vao);
        gl.bindBuffer(gl.ARRAY_BUFFER, streamBatch.buffer);
    }
};
const sea = createSea(coast);
export const ships = createShips(coast);
// When the sea was last drawn. An ordinary world after it must not count as one.
let seaSeen = -1e6;
export function seaMap(columns, rows, level, tiles) { sea.map(columns, rows, level, tiles.slice()); }
export function drawSea(...view) { seaSeen = performance.now(); sea.draw(...view); ships.look0(...view); }
export function shipRecords(bytes) { const f = new Float32Array(bytes.slice().buffer); ships.records(f); sea.keepFree(seaPlots(f)); }
export function drawShips(late) { if (late) ships.drawLate(); else { splendour.flush(); ships.draw(); } }
export const scenery = splendour.scenery;
export function sceneryPlants(bytes) { splendour.plants(new Float32Array(bytes.slice().buffer)); }

const vertex = `#version 300 es
precision highp float;
layout(location=0) in vec4 rect;
layout(location=1) in vec4 source;
layout(location=2) in vec4 encodedDetails;
layout(location=3) in vec4 tint;
uniform vec2 resolution;
uniform vec2 groundPan;
uniform vec2 atlasSize;
out vec2 texUv;
out vec2 maskUv;
out float terrainLight;
flat out vec2 canopy;
flat out vec2 portal;
flat out vec4 bounds;
flat out vec4 color;
flat out float mode;
flat out vec4 maskBox;
out vec4 breach;
const vec2 corners[4] = vec2[4](vec2(0,0), vec2(1,0), vec2(0,1), vec2(1,1));
// 0 slabs, .5 fissures, 1 scree. Whole waves over the 1024 x 1280 units after
// which the view plane repeats.
float rockKind(vec2 world) {
    vec2 w = world * 6.2831853 / vec2(1024., 1280.);
    return .47 + .25 * sin(3. * w.x + 4. * w.y + 1.) + .23 * sin(-2. * w.x + 5. * w.y + 2.6) +
        .20 * sin(5. * w.x - 3. * w.y) + .14 * sin(6. * w.x + 7. * w.y + 4.);
}
void main() {
    // Extra vertices in the building shadow pass collapse for loose materials.
    vec2 corner = corners[min(gl_VertexID, 3)];
    vec4 details = encodedDetails;
    if (details.y < -65536.) {
        // Keep both sides on the same atlas rectangle, including repaired or
        // burning facades. Only the side wall recedes from the front plane.
        float edge = floor(-details.y / 65536.);
        details.y = -details.y - edge * 65536.;
        bool side = details.x < 0.;
        details.x = abs(details.x);
        float split = edge / mod(details.x, 256.);
        if (side) details.z -= corner.x * .00013;
        corner.x = side ? mix(split, 1., corner.x) : corner.x * split;
    }
    breach = vec4(0.);
    if (details.w >= 64.) {
        float work = floor(details.x / 65536.);
        details.x -= work * 65536.;
        vec2 origin = floor(details.xy / 256.);
        details.xy -= origin * 256.;
        vec2 local = corner * details.xy - origin + vec2(64.);
        breach = vec4((local + vec2(48.,110.)) / vec2(96.,128.), floor(details.w / 64.), work*.01);
        details.w -= breach.z * 64.;
    }
    terrainLight = 1.0;
    portal = source.zw;
    maskBox = vec4(0);
    bool siteShadow = details.w >= 20.0 && details.w < 22.;
    if (details.w == 10.0 || siteShadow) {
        // Project each layer from its shared foot anchor into the ground
        // plane. The height axis runs down and right, away from the sun.
        vec2 extent = abs(details.xy);
        float cut = siteShadow ? 0. : source.z;
        vec2 local = mix(vec2(-2.0, cut - 3.0), extent + vec2(2.0, 3.0), corner);
        float base = tint.x;
        if (tint.w > 0.0) {
            // One continuous strip with a shared edge at the corner of the
            // facade. Project the side wall from its own sloping footprint.
            int column = gl_VertexID / 2;
            local.x = column == 0 ? -2.0 : column == 1 ? extent.x * .74 : extent.x + 2.0;
            local.y = gl_VertexID % 2 == 0 ? cut - 3.0 : extent.y + 3.0;
            if (column == 2) base -= tint.w * (1.0 + 2.0 / (.26 * extent.x));
        }
        float height = base - local.y;
        vec2 projected = vec2(local.x, base) + height * vec2(.43, .235);
        vec2 pos = (rect.xy + vec2(.49) + projected * rect.zw / extent) / resolution;
        gl_Position = vec4(pos.x * 2.0 - 1.0, 1.0 - pos.y * 2.0, 1.0 - 2.0 * details.z, 1.0);
        mode = 10.0;
        maskUv = vec2(height, local.y / extent.y);
        canopy = sign(details.xy) * tint.y / atlasSize;
        texUv = source.xy / atlasSize + local * canopy;
        vec2 end = source.xy + details.xy * tint.y;
        bounds = vec4(min(source.x, end.x), source.y + cut * tint.y,
                      max(source.x, end.x), end.y) / atlasSize.xyxy;
        color = vec4(source.w, tint.z, tint.w, 0.0);
        if (siteShadow) {
            color.x = 0.;
            color.w = fract(details.w);
            maskBox = vec4(source.zw, extent * (details.w >= 21. ? .5 : 1.)) / atlasSize.xyxy;
        }
        return;
    }
    bool knight = source.z <= -1.0 && (details.w == 0.0 || details.w == 4.0);
    // Extend the body quad above the original helmet for crests. Shadow,
    // foot anchor and equipment still use the same underlying pose.
    if (knight && source.z <= -6.) corner += (corner-.5) * 18. / abs(details.xy);
    else if (knight && corner.y == 0.) corner.y = -(5. + tint.y) / details.y;
    bool pathQuad = details.w >= 8.0 && details.w < 9.0;
    bool doorway = pathQuad && tint.z == 128.0;
    // Only bent paths need space beyond the normal texture rectangle.
    if (pathQuad && !doorway && any(notEqual(tint.xy, vec2(0.0)))) {
        if (tint.x > 256.0) corner += (corner - .5) * (tint.y < 0. ? .30 : .16);
        else corner.x += (corner.x - .5) * 1.2;
    }
    vec2 screenCorner = corner;
    // Rotate detached equipment and limbs about their centres in screen pixels.
    if (source.w == -201. && details.w == 0.) {
        float a = source.z - 7., c = cos(a), s = sin(a);
        screenCorner = .5 + mat2(c,s,-s,c) * ((corner - .5) * rect.zw) / rect.zw;
    }
    // A smoke column leans from its fixed chimney rim.
    if (source.w == -200. && (details.w == 0. || details.w == 4.))
        screenCorner.x += (source.z - 1.) * (1. - corner.y) * .62;
    // Lean a running civilian from the shared pivot of body, head and load.
    if (source.w == -202.)
        screenCorner.x -= (source.z - 1.) * corner.y * rect.w / rect.z;
    // Rotate in the sail plane before projecting the plane into the scene.
    if (source.w == -203.) {
        float s = sin(source.z), c = cos(source.z);
        screenCorner = .5 + mat2(c,s,-s,c) * (corner - .5);
    }
    if (doorway) {
        // Map the road mask from its original axis to the exact threshold and
        // flag. Keep the lateral distance in world units even on steep grades.
        vec2 axis = vec2(16., tint.w);
        vec2 link = axis - tint.xy;
        // The 32x41 source already encodes the expanded 40x45 map rectangle.
        vec2 roadSpan = vec2(40.,45.);
        vec2 local = corner * roadSpan - vec2(4.);
        float along = dot(local, axis) / dot(axis, axis);
        float across = dot(local, normalize(vec2(-axis.y, axis.x)));
        screenCorner = (vec2(4.) + tint.xy + along * link +
            across * normalize(vec2(-link.y, link.x))) / roadSpan;
    }
    vec2 p = (rect.xy + groundPan + vec2(0.49) + rect.zw * screenCorner) / resolution;
    gl_Position = vec4(p.x * 2.0 - 1.0, 1.0 - p.y * 2.0, 1.0 - 2.0 * details.z, 1);
    if (details.w >= 18. && details.w < 20.) {
        // Construction uses one plan in map units at all three art densities.
        mode = 8.;
        color = vec4(tint.rrr, tint.a);
        terrainLight = fract(details.w);
        float planScale = details.w >= 19. ? .5 : 1.;
        maskUv = (source.zw + corner * details.xy * planScale) / atlasSize;
        texUv = (source.xy + corner * details.xy * tint.y) / atlasSize;
        bounds = vec4(source.xy, source.xy + details.xy * tint.y) / atlasSize.xyxy;
        canopy = .5 * planScale / atlasSize;
        maskBox = vec4(source.zw, source.zw + details.xy * planScale) / atlasSize.xyxy;
        return;
    }
    if (details.w == 11.0 || floor(details.w) == 12.0 || details.w >= 22.) {
        mode = floor(details.w);
        color = tint;
        maskUv = corner * details.xy;
        texUv = corner;
        canopy = details.xy;
        // Door coordinates stay in world units. Only the texture rectangle
        // scales with the slot, exactly as it does when the door is shut.
        bounds = vec4(source.xy, source.xy + details.xy * (fract(details.w) * 8.)) / atlasSize.xyxy;
        if (details.w >= 22.) {
            mode = 12.;
            maskBox = vec4(floor(details.w)-22.,source.w,1.,0.);
            portal.y = tint.z * .5;
        }
        return;
    }
    if (details.w == 9.0 || details.w == 14.0 || details.w == 15.0) {
        // Extrapolate the light plane to the quad corners. Within the mask
        // interpolation then matches both adjacent faces along every edge.
        // A face whose top or left edge runs exactly through a pixel centre
        // can lose that pixel: the rasteriser moves corners onto its own fine
        // grid, and if the edge lands just past the centre nothing is drawn,
        // while the face above ends there by its mask. The result was a thin
        // black line across flat ground at some zoom levels (measured: the
        // upper face .004 of a texel past its last row, no fragment of the
        // lower face). So reach a sixteenth of a pixel past these two edges,
        // about thirty times the measured error. Where a centre lies inside
        // that band, the lower face draws its first row over the last row of
        // the upper one: a boundary moved by less than the reach. The ground
        // lies .49 of a pixel off the grid, so with one to four whole display
        // pixels per pixel and a whole zoom level no centre is in the band.
        vec2 reach = (1. - corner) * .0625;
        gl_Position.xy += vec2(-reach.x, reach.y) * 2. / resolution;
        bool land = details.w == 9.0;
        // Land carries the surfaces around it where water has its tile size.
        vec2 codes = details.xy;
        if (land) details.xy = vec2(32., 41.);
        vec2 local = details.xy * (corner - reach / rect.zw);
        terrainLight = tint.x + dot(tint.yz, local);
        // Mask in logical atlas units; the fragment shader scales by the
        // real texture size, so both atlas densities address the same place.
        // 2.3.79 sampled by screen position in logical pixels instead and
        // read the wrong place at double density: faces drawn as rectangles.
        // The thin black lines it aimed at are closed by the reach above.
        maskUv = (source.zw + local) / atlasSize;
        maskBox = vec4(source.zw, source.zw + details.xy) / atlasSize.xyxy;
        if (land) {
            // Place in the triangle: shares of apex, left and right corner.
            // Like the light they are extrapolated to the corners of the quad.
            mode = 5.;
            texUv = source.xy + local;
            vec3 rows = vec3(mod(tint.w, 64.), mod(floor(tint.w / 64.), 64.), floor(tint.w / 4096.));
            vec2 drop = rows.yz - rows.x;
            float across = (local.x - 16.) / 16.;
            float left = (local.y - rows.x - across * drop.y) / (drop.x + drop.y);
            breach.xy = vec2(1. - 2. * left - across, left);
            // Which rock lies where, see rockTone. A slow wave, read at the
            // three corners, so neighbours agree along their edge.
            vec3 kinds = vec3(rockKind(source.xy + vec2(16., rows.x)), rockKind(source.xy + vec2(0., rows.y)),
                rockKind(source.xy + vec2(32., rows.z)));
            breach.z = dot(kinds, vec3(breach.xy, left + across));
            // Most faces lie among their own kind and need no mixing.
            uint corners = uint(codes.x), edges = uint(codes.y), own = edges >> 12 & 7u;
            uint other = 4095u & ~(7u << 3u * own);
            bool alone = (corners & (other | other << 12)) == 0u && (edges & other) == 0u;
            portal = vec2(float(own), alone ? 1. : 0.);
            canopy = codes;
            bounds = color = vec4(0);
            return;
        }
        float density = details.w == 15.0 ? 2.0 : 1.0;
        mode = 1.;
        texUv = (source.xy + local * density) / atlasSize;
        color = vec4(1.0);
        canopy = vec2(0);
        bounds = vec4(source.xy, source.xy + details.xy * density) / atlasSize.xyxy;
        return;
    }
    // Styles 16/17 are full-resolution scaffolds on a compact atlas.
    // Strip their scale flag before interpreting the independent build mask.
    bool fullFrame = details.w >= 16.0;
    float sourceScale = fullFrame ? 4.0 : details.w >= 4.0 ? 2.0 : 1.0;
    texUv = (source.xy + details.xy * corner * sourceScale) / atlasSize;
    vec2 end = source.xy + details.xy * sourceScale;
    bounds = vec4(min(source.xy, end), max(source.xy, end)) / atlasSize.xyxy;
    color = doorway ? vec4(0.) : tint;
    // Roads carry high-density coverage and texture. Terrain and buildings
    // use independent masks at the regular atlas density.
    mode = !fullFrame && details.w >= 8.0 ? 4.0 : mod(details.w, 4.0);
    maskUv = mode == 3.0 ? corner : (source.zw + details.xy * corner * (mode == 4.0 ? 2.0 : 1.0)) / atlasSize;
    canopy = mode == 3.0 ? vec2(source.z / details.x, details.x * sourceScale / atlasSize.x) : vec2(0);
    if (mode == 4.0) canopy = fract(vec2(7.0, 23.0) * details.w);
    if (mode == 2. && source.z < 0.) maskUv = corner;
    if (knight) {
        mode = 6.;
        vec2 pose = vec2(details.x < 0. ? 1.-corner.x : corner.x, corner.y) * abs(details.xy);
        maskUv = pose + tint.xy;
        canopy = vec2(tint.y, floor(source.w / 16.) - 4.);
        float row = floor(-source.z) + 40. * fract(-source.z);
        portal = vec2(mod(source.w, 16.), row - 1.);
        color = vec4(vec3(tint.z), tint.w);
        if (source.z <= -6.) {
            float c = cos(source.w), s = sin(source.w);
            maskUv = mat2(c,-s,s,c) * maskUv + vec2(13.,14.);
            canopy = vec2(tint.z,0.);
            portal = vec2(0.,row-6.);
            color.rgb = vec3(1.);
            mode = 7.;
        }
    }
}`;

const fragment = `#version 300 es
precision highp float;
#ifdef ARRAY_ATLAS
uniform highp sampler2DArray atlas;
// Physical dimensions in texels, followed by the interior of one page.
// A zero interior marks a single, unpadded layer.
uniform vec4 pageInfo;
int pageColumns() { return (int(pageInfo.x) + int(pageInfo.z) - 1) / int(pageInfo.z); }
vec2 atlasExtent() { return pageInfo.xy; }
vec3 atlasAddress(vec2 uv) {
    if (pageInfo.z == 0.) return vec3(uv, 0.);
    vec2 p = clamp(uv * pageInfo.xy, vec2(.5), pageInfo.xy - .5);
    vec2 tile = floor(p / pageInfo.zw);
    float layer = tile.y * float(pageColumns()) + tile.x;
    return vec3((p - tile * pageInfo.zw + 1.) / (pageInfo.zw + 2.), layer);
}
vec4 atlasSample(vec2 uv) { return texture(atlas, atlasAddress(uv)); }
vec4 atlasFetch(ivec2 cell) {
    if (pageInfo.z == 0.) return texelFetch(atlas, ivec3(cell,0), 0);
    ivec2 span = ivec2(pageInfo.zw), tile = cell / span;
    return texelFetch(atlas, ivec3(cell - tile * span + 1, tile.y * pageColumns() + tile.x), 0);
}
#else
uniform sampler2D atlas;
vec2 atlasExtent() { return vec2(textureSize(atlas, 0)); }
vec4 atlasSample(vec2 uv) { return texture(atlas, uv); }
vec4 atlasFetch(ivec2 cell) { return texelFetch(atlas, cell, 0); }
#endif
uniform sampler2D meadow;
uniform sampler2D wardrobe;
uniform sampler2D meadowTint;
uniform sampler2D massif;
uniform bool reduced;
uniform bool workerDetail;
in vec2 texUv;
in vec2 maskUv;
in float terrainLight;
flat in vec2 canopy;
flat in vec2 portal;
flat in vec4 bounds;
flat in vec4 color;
flat in float mode;
flat in vec4 maskBox;
in vec4 breach;
uniform highp sampler2DArray fractures;
out vec4 pixel;
${landmarkMotion}
// The mask of a ground face. The face reaches a little past its top and
// left edge (vertex shader); there it reads its first row or column.
vec4 groundMask() {
    vec2 size = atlasExtent();
    ivec2 cell = ivec2(maskUv * size);
    if (maskBox.z != 0.) cell = max(cell, ivec2(maskBox.xy * size + .5));
    return atlasFetch(cell);
}
// Whether a ground face draws this point. The masks are made at double
// density; an atlas with one texel per pixel (weak devices) holds them
// reduced, four fine texels averaged, so face edges come out at a quarter,
// a half or three quarters. Two half covering faces let the black canvas
// show through: fine dashed lines along every edge of sand, rock and snow
// (2.3.80 on an iPad). Every fine texel belongs to at least one face, so
// every reduced texel has a face with a quarter or more: owning from a
// quarter on leaves no point open. Neighbours may both draw a texel; the
// later one wins, so on weak devices an edge moves by up to three quarters
// of a pixel and is drawn hard instead of blended. At double density the
// masks are 0 or 1 and nothing changes.
bool groundOwns() {
    return groundMask().a > .2;
}
${rockMix}
// Shares of meadow, sand, rock and snow at this point of a land face. A
// quadratic patch over its three corners (mean of the faces around them) and
// three edges (mean of the two faces): the same value from both sides of an
// edge, its own surface in the middle, and no corner of a triangle left.
vec4 around(uint code) {
    vec4 n = vec4(code & 7u, code >> 3 & 7u, code >> 6 & 7u, code >> 9 & 7u);
    return n / max(1., n.x + n.y + n.z + n.w);
}
vec4 only(uint kind) { return vec4(equal(uvec4(kind & 7u), uvec4(0u, 1u, 2u, 3u))); }
vec4 landShares() {
    uint corners = uint(canopy.x), edges = uint(canopy.y);
    vec4 own = only(edges >> 12);
    vec3 b = vec3(breach.xy, 1. - breach.x - breach.y);
    vec4 land = max(vec4(0.), b.x * b.x * around(corners) + b.y * b.y * around(corners >> 12) + b.z * b.z * around(edges) +
        b.x * b.y * (own + only(edges >> 15)) + b.x * b.z * (own + only(edges >> 18)) + b.y * b.z * (own + only(edges >> 21)));
    // A lone face stays visible as a rounded patch; any other would grow teeth.
    uint mine = edges >> 12 & 7u;
    bool lone = (edges >> 15 & 7u) != mine && (edges >> 18 & 7u) != mine && (edges >> 21 & 7u) != mine;
    return lone ? mix(land, own, clamp(8. * b.x * b.y * b.z, 0., .3)) : land;
}
// The atlas layout is fixed at startup, even if shadows are enabled later.
vec2 sectionUv(vec2 origin, vec2 extent, vec2 local, float layoutCode) {
    return origin + (layoutCode < .5 ? local + vec2(extent.x, 0.) : vec2(0., extent.y) + 2. * local);
}
// Open roof trusses and unfinished masonry can project past the final
// outline. Layout 72 (native) and 144 (double) carry their own silhouette.
bool freeStanding(float code) {
    return (code > .25 && code < .32) || (code > .54 && code < .60);
}
float coverage(vec2 uv, vec2 halfTexel) {
    // Soft samples must never pick up an adjacent sprite or the unbuilt
    // part of a structure.
    if (any(lessThan(uv, bounds.xy)) || any(greaterThan(uv, bounds.zw))) return 0.0;
    float cover = atlasSample(clamp(uv, bounds.xy + halfTexel, bounds.zw - halfTexel)).a;
    if (color.w > 0.) {
        vec2 local = (uv - bounds.xy) / (bounds.zw - bounds.xy);
        vec2 point = clamp(local * maskBox.zw, halfTexel, maskBox.zw - halfTexel);
        vec3 stepAt = atlasSample(maskBox.xy + point).rgb;
        if (stepAt.g > color.w) return 0.;
        if (stepAt.r > color.w && stepAt.b > .2)
            cover = (freeStanding(stepAt.b) ? 1. : cover) * atlasSample(sectionUv(maskBox.xy, maskBox.zw, point, stepAt.b)).a;
    }
    return cover;
}
float emberHash(vec2 p) {
    vec3 a = fract(p.xyx * vec3(.1031, .11369, .13787));
    a += dot(a, a.yzx + 19.19);
    return fract((a.x + a.y) * a.z);
}
float turbulence(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(emberHash(i), emberHash(i + vec2(1,0)), f.x),
               mix(emberHash(i + vec2(0,1)), emberHash(i + vec2(1)), f.x), f.y);
}
vec4 fire(vec2 uv, float phase, float time, float seed) {
    // Advection drives the tongues, translucent plume and rising cinders.
    float y = 1.0 - uv.y;
    float life = (.24 + .76 * smoothstep(.0,.12,phase)) * (1.0 - smoothstep(.58,.99,phase));
    float x = uv.x - .5 - y * (.075 + .048*sin(time*2.4+seed+y*7.));
    vec2 q = vec2(x*8. + seed, y*3. - time*2.65);
    float n = turbulence(q);
    float f = n*.57 + turbulence(q*2.1 + vec2(n,time*.76))*.30 + turbulence(q*4.4)*.13;
    float heat = .78 + (f-.48)*1.27 - y/max(.12,life) - x*x*3.7 - .55*abs(x);
    float body = smoothstep(-.13,.14,heat);
    vec3 flame = mix(vec3(.85,.12,.018),vec3(1.,.52,.038),smoothstep(-.02,.34,heat));
    flame = mix(flame,vec3(1.,.94,.51),smoothstep(.32,.8,heat));
    float smoke = smoothstep(.2,.53,y) * (1.-smoothstep(.55,1.,y)) *
        smoothstep(.17,.71,f - x*x*2.) * .48;
    vec2 cell = vec2(x*18.,y*7.-time*2.3);
    float spark = step(.85,emberHash(floor(cell)+seed)) *
        (1.-smoothstep(.035,.13,length(fract(cell)-.5))) * (1.-y);
    float a = max(spark,body*(.49+.39*f));
    vec3 glow = mix(flame,vec3(1.,.74,.2),spark);
    float rim = smoothstep(0.,.085,y)*(1.-smoothstep(.87,1.,y))*
        smoothstep(0.,.09,min(uv.x,1.-uv.x))*(1.-smoothstep(.83,1.,phase));
    return vec4(glow*a + vec3(.23,.18,.16)*smoke*(1.-a), a + smoke*(1.-a))*rim;
}
vec4 cracked(vec4 wall) {
    if (breach.z > 0. && wall.a > .004) {
        vec4 cut = textureLod(fractures,vec3(breach.xy,breach.z-1.),0.);
        // Both inputs are premultiplied. Only recolour existing material.
        cut *= 1.-smoothstep(.1,1.,breach.w);
        wall.rgb = wall.rgb*(1.-cut.a) + cut.rgb*wall.a;
    }
    return wall;
}
void main() {
    if (mode == 11.0) {
        if (reduced) {
            // Two cheap travelling waves break up the tips. Use burn time so
            // the fire freezes on pause, without noise lookups or particles.
            float h = 1. - texUv.y;
            float t = color.y + color.z * .37;
            float life = (.31 + .69 * smoothstep(.0,.12,color.x)) *
                (1. - smoothstep(.56,.99,color.x));
            float drift = abs(fract(t * .87 - h * .8) - .5) - .25;
            float x = texUv.x - .5 - h * (.055 + .31 * drift);
            vec2 wave = abs(fract(vec2(4.3,7.8)*x + vec2(.7,-1.1)*h +
                vec2(-.81,1.37)*t) - .5);
            wave *= wave * (3. - 4. * wave);
            float heat = .97 - 3.8*x*x - h / max(.15,life) -
                (.24 + .7*h) * dot(wave,vec2(.76,.49));
            float a = smoothstep(-.13,.15,heat) * smoothstep(.0,.12,h) *
                (1. - smoothstep(.41,.5,abs(texUv.x-.5))) * (.55 + .29*life) *
                (1. - smoothstep(.82,1.,color.x));
            vec3 glow = mix(vec3(.94,.14,.02),vec3(1.,.85,.27),smoothstep(-.02,.71,heat));
            pixel = vec4(glow*a,a);
        } else pixel = fire(texUv, color.x, color.y, color.z);
        if (pixel.a < .004) discard;
        return;
    }
    if (mode == 12.0) {
        // Swing the actual painted leaf inward. In an open pen, the ground
        // beyond the low gate stays sunlit rather than becoming a dark arch.
        vec2 halfTexel = .5 / atlasExtent();
        vec2 uv = mix(bounds.xy, bounds.zw, texUv);
        vec2 p = maskUv - color.xy;
        float radius = abs(color.z)*.5;
        bool pen = color.z < 0.;
        vec4 facade = atlasSample(clamp(uv,bounds.xy+halfTexel,bounds.zw-halfTexel));
        if (maskBox.z == 1.) {
            facade = landmark(maskBox.x, maskBox.y, texUv * 384., facade);
            if (color.w == 0.) {
                if (facade.a < .004) discard;
                pixel = cracked(facade);
                return;
            }
        }
        float height = abs(portal.x), arch = max(.01,portal.y);
        float head = max(0.,-p.y-height+arch)/arch;
        float halfWidth = radius * sqrt(max(0.,1.-head*head));
        float edge = max(max(abs(p.x)-halfWidth,-p.y-height),p.y);
        float aa = clamp(fwidth(edge)*.65,.12,.52);
        float coverage = (1.-smoothstep(-aa,aa,edge))*facade.a;
        if (coverage > 0.) {
            bool singleLeaf = portal.x < 0.;
            float progress = smoothstep(0.,1.,color.w);
            float projected = max(.095,cos(1.47*progress));
            float hinge = singleLeaf ? -radius : (p.x < 0. ? -radius : radius);
            float span = singleLeaf ? radius*2. : radius;
            float reach = abs(p.x-hinge)/projected;
            float originalX = hinge - sign(hinge)*min(span,reach);
            float depth = min(1.,reach/span)*progress;
            vec2 delta = vec2(originalX-p.x,(p.y + height*.48)*.135*depth);
            vec2 source = uv + delta/canopy * (bounds.zw-bounds.xy);
            vec4 wood = atlasSample(clamp(source,bounds.xy+halfTexel,bounds.zw-halfTexel));
            wood.rgb *= 1.-depth*.47;
            // Project the painted leaf inwards, keeping the original masonry
            // and threshold. The recess picks up their light and grain.
            float leafEdge = max(reach-span, abs(originalX)-halfWidth);
            float leaf = 1.-smoothstep(-aa,aa,leafEdge);
            float floorLight = smoothstep(-min(height*.32,3.8),.1,p.y);
            float reveal = 1.-smoothstep(.03,.24,1.-abs(p.x)/radius);
            // Use the adjacent jambs for the inner reveal, never the painted
            // knocker or crossbars of the closed door. Light falls inward.
            vec2 jamb = uv + vec2((sign(p.x)*(radius+.55)-p.x)/canopy.x,0.)*(bounds.zw-bounds.xy);
            vec3 stone = atlasSample(clamp(jamb,bounds.xy+halfTexel,bounds.zw-halfTexel)).rgb;
            vec3 interior = vec3(.082,.044,.029) + stone*.26*reveal;
            float glow = exp(-length(vec2(p.x/radius+.4,p.y/height+.48))*4.);
            interior += vec3(.21,.088,.023)*glow;
            float joint = smoothstep(.03,.12,abs(fract((p.x+.5)*.57/(1.+p.y*.055))-.5));
            interior += vec3(.34,.19,.09)*floorLight*(.67+.33*joint)*(1.-reveal*.52);
            if (pen) interior = mix(vec3(.39,.24,.115),vec3(.67,.44,.22),floorLight)+facade.rgb*.14;
            vec4 door = mix(vec4(interior,facade.a),wood,leaf);
            pixel = mix(facade,door,coverage*smoothstep(0.,.08,progress));
        } else pixel = facade;
        pixel = cracked(pixel);
        if (pixel.a < .004) discard;
        return;
    }
    if (mode == 10.0) {
        float height = max(0.0, maskUv.x);
        float bend = max(0.0, 1.0 - 1.25 * maskUv.y);
        vec2 centre = texUv - vec2(color.x * bend * bend * canopy.x, 0.0);
        vec2 edge = .5 / atlasExtent();
        // Increase penumbra away from the base. Compensate for the shear
        // and foreshortening of the projected sprite when sampling.
        float radius = .28 + min(height * .022, .86);
        vec2 u = canopy * vec2(.80, .28) * radius;
        vec2 v = canopy * vec2(.46, 1.36) * radius;
        float cover = .32 * coverage(centre, edge) +
            .17 * (coverage(centre + u, edge) + coverage(centre - u, edge)
                 + coverage(centre + v, edge) + coverage(centre - v, edge));
        if (cover < .025) discard;
        float contact = 1.0 - smoothstep(0.0, 6.5, height);
        float alpha = cover * color.y * (color.z > 0.0 ? .32 + .18 * contact : .22 + .16 * contact);
        pixel = vec4(vec3(.057, .098, .132) * alpha, alpha);
        return;
    }
    if (mode == 5.0) {
        // The repeat stays in world units at both texture densities.
        vec2 uv = texUv / vec2(512.0, 320.0);
        vec2 dx = dFdx(uv), dy = dFdy(uv);
        if (!groundOwns()) discard;
        bool alone = portal.y > .5;
        // Shares of meadow, sand, rock and snow.
        vec4 land = alone ? only(uint(portal.x)) : landShares();
        vec4 tint = reduced ? vec4(.5) : textureLod(meadowTint, uv * .5, 0.0);
        vec3 grass = vec3(0.);
        if (land.x > .01) {
            grass = textureGrad(meadow, uv, dx * .8, dy * .8).rgb;
            // Preserve flower and clover highlights in the drier golden patches.
            if (!reduced) grass *= mix(tint.rgb * 2., vec3(1.0), smoothstep(.61, .91, max(grass.r, grass.b)));
            if (alone) {
                pixel = vec4(grass * terrainLight, 1.);
                return;
            }
        }
        vec4 stone = textureGrad(massif, uv, dx * .8, dy * .8);
        float tone = rockTone(stone.rgb, breach.z + .5 * (tint.a - .5));
        vec3 rock = rockPaint(tone), snow = snowPaint(stone.a);
        vec3 sand = mix(vec3(.66, .485, .265), vec3(.93, .735, .455), smoothstep(.2, .8, stone.a));
        vec4 w = land;
        if (!alone) {
            // The higher grain wins: turf creeps into joints, stones stick out
            // of the grass. The border follows the drawing, not the triangles.
            vec4 height = vec4(.30 + .9 * (grass.g - .5), .25 + .8 * (stone.a - .5), .28 + 1.1 * (tone - .5), .32 + .9 * (stone.a - .5));
            // A slow bend hides the even steps of the rows.
            vec2 turn = uv * 6.2831853;
            float bend = reduced ? .17 * (sin(9. * turn.x + 2. * sin(7. * turn.y)) + sin(13. * turn.y - 6. * turn.x))
                : 1.1 * (tint.a - .5);
            height += bend * vec4(1., .5, 0., -1.);
            vec4 score = mix(vec4(-9.), land + .45 * height, step(.012, land));
            w = max(vec4(0.), score - max(max(score.x, score.y), max(score.z, score.w)) + .12);
            w /= w.x + w.y + w.z + w.w;
        }
        float hill = w.z + w.w;
        // Slopes that turn away from the sun fall off much deeper than in the
        // meadow, ridges catch more of it.
        float form = terrainLight < 1. ? pow(terrainLight, 2.1) : 1. + (terrainLight - 1.) * mix(1.35, .45, w.w);
        form = max(form, .26 + .2 * form);
        // Cool in the shade, a little warmer in the light.
        vec3 alpine = form * mix(vec3(.92, .98, 1.10), vec3(1.02, 1., .97), smoothstep(.5, 1.05, form));
        // The foot of the mountain and the lip of the snow lie in shade.
        float foot = land.z + land.w;
        alpine *= 1. - .24 * (1. - smoothstep(.45, .85, foot));
        alpine *= 1. - .22 * w.z * smoothstep(.10, .45, land.w);
        vec3 light = mix(vec3(terrainLight * (1. - .20 * smoothstep(.12, .5, foot))), alpine, hill);
        vec3 paint = grass * w.x + sand * w.y + rock * w.z + snow * w.w;
        // Bare earth where the turf thins out.
        paint *= mix(vec3(1.), vec3(.86, .78, .66), 2. * w.x * (1. - w.x));
        pixel = vec4(paint * light, 1.);
        return;
    }
    if (mode == 2.0) {
        vec3 paint = color.rgb;
        if (portal.x == -.75) {
            vec2 p = abs(maskUv * 2. - 1.);
            float star = p.x + p.y * .83 + 4.8 * p.x * p.y;
            float glow = max(0., 1. - length(p));
            float alpha = color.a * max(.68 * glow * glow, 1. - smoothstep(.49, .85, star));
            if (alpha < .01) discard;
            paint = mix(vec3(1.,.51,.045), vec3(1.,1.,.84), 1. - smoothstep(.16,.76,star));
            pixel = vec4(paint * alpha, alpha);
            return;
        }
        if (portal.x == -.5) {
            vec2 p = maskUv * 2. - 1.;
            float d = abs(p.x) + abs(p.y);
            if (d > 1.) discard;
            paint *= d > .81 ? vec3(.24,.12,.04) : d < .40 ? vec3(.06,.68,.32)
                : p.x+p.y < 0. ? vec3(1.,.97,.61) : vec3(1.,.68,.12);
        }
        pixel = vec4(paint * color.a, color.a);
        return;
    }
    vec2 footprint = fwidth(texUv);
    vec2 sampleUv = texUv;
    vec2 coverageUv = maskUv;
    vec4 modulation = color;
    if (mode == 3.0) {
        // The bottom fifth stays rooted. Curvature increases towards the
        // crown. Clip against the tree's own box before sampling the atlas.
        float height = max(0.0, 1.0 - 1.25 * maskUv.y);
        float offset = canopy.x * height * height;
        float localX = maskUv.x - offset;
        if (localX < 0.0 || localX >= 1.0) discard;
        sampleUv.x -= offset * canopy.y;
    }
    // Clamp mirrored sprites and swaying crowns to their own texel centres.
    vec2 size = atlasExtent();
    vec2 edge = 0.5 / size;
    vec2 lo = bounds.xy + edge, hi = bounds.zw - edge;
    if (mode == 4.0) {
        // Roads use the tint slot for their two endpoint shifts, bow and
        // projected height. Invert RoadCurve.At before sampling the mask.
        modulation = vec4(1.0);
        vec2 extent = bounds.zw - bounds.xy;
        vec2 local = (texUv - bounds.xy) / extent;
        if (color.x > 256.0) {
            // Invert RoadCurve.Offset along the projected segment. The paired
            // masks overlap at the same rounded join, including on slopes.
            float reach = color.y < 0. ? .5 : .32;
            vec2 ex = (mod(abs(color.xy),256.) - 128.) / 16.;
            vec2 ey = (floor(abs(color.xy) / 256.) - 128.) / 16.;
            vec2 span = vec2(40.,45.);
            vec2 origin = vec2(color.z < 0. ? 20. : 4., 4. + max(0.,-color.w));
            vec2 p = local * span - origin;
            vec2 axis = color.zw / dot(color.zw,color.zw);
            float t = dot(p,axis);
            vec2 inset = t < .5 ? vec2(ex.x,ey.x) : vec2(ex.y,ey.y);
            float k = dot(inset,axis) * (t < .5 ? 1. : -1.);
            // Solve the quadratic for the nearer end, including the straight
            // middle and rounded end caps. This form stays stable when k=0.
            float d = clamp(reach - min(t,1.-t),0.,reach-k);
            float weight = 2.*d / (reach + sqrt(max(0.,reach*reach - 4.*k*d)));
            vec2 shift = inset * weight * weight;
            local -= shift / span;
            if (any(lessThan(local,vec2(0.))) || any(greaterThan(local,vec2(1.)))) discard;
            coverageUv -= shift / span * extent;
        } else if (any(notEqual(color.xy, vec2(0.0)))) {
            // The padded path quad measures 40 by 45 map units. Both the
            // horizontal left cap and first diagonal cap start at 4.
            float t = color.w == 0.0
                ? (local.x * 40.0 - 4.0 - color.x) / (32.0 + color.y - color.x)
                : (local.y * 45.0 - 4.0) / abs(color.w);
            t = clamp(t, 0.0, 1.0);
            float dx = (mix(color.x, color.y, t) + 4.0 * color.z * t * (1.0 - t)) / 40.0;
            local.x -= dx;
            // Preserve the width measured perpendicular to the bent path.
            // A horizontal shear alone would pinch the gravel near each flag.
            if (color.w != 0.0 && t > 0.0 && t < 1.0) {
                float run = sign(color.w) * 16.0;
                float tangent = run + color.y - color.x + 4.0 * color.z * (1.0 - 2.0 * t);
                float ratio = length(vec2(run, color.w)) / length(vec2(tangent, color.w));
                float center = (12.0 + (t - .5) * run) / 40.0;
                float adjust = (local.x - center) * (ratio - 1.0);
                local.x += adjust;
                dx -= adjust;
            }
            if (local.x < 0.0 || local.x > 1.0) discard;
            coverageUv.x -= dx * extent.x;
        }
        coverageUv += clamp(local * extent, edge, extent - edge) - local * extent;
        sampleUv = bounds.xy + extent * fract(local + canopy);
    }
    vec4 texel;
    // A bounded box filter when several source texels share one display pixel.
    // Mipmaps over the whole atlas would mix unrelated neighbouring sprites.
    if (!reduced && mode != 1.0 && any(greaterThan(footprint * size, vec2(1.6)))) {
        vec2 d = footprint * (workerDetail ? 0.20 : 0.25);
        vec2 e = vec2(d.x, -d.y);
        texel = 0.25 * (atlasSample(clamp(sampleUv - d, lo, hi)) +
                        atlasSample(clamp(sampleUv + d, lo, hi)) +
                        atlasSample(clamp(sampleUv - e, lo, hi)) +
                        atlasSample(clamp(sampleUv + e, lo, hi)));
    } else {
        // Narrow the bilinear transition only when enlarging small figures.
        // Retain subpixel motion and a single texture read on the eco path.
        if (workerDetail) {
            vec2 f = fract(sampleUv * size - .5);
            sampleUv += (smoothstep(0., 1., f) - f) * clamp(1. - footprint * size, 0., .65) / size;
        }
        texel = atlasSample(clamp(sampleUv, lo, hi));
    }
    // Terrain triangles use complementary coverage masks (groundOwns); other
    // sprites in this mode multiply by their mask.
    if (mode == 1.0) {
        if (maskBox.z != 0.) {
            if (!groundOwns()) discard;
        } else texel *= groundMask();
        texel.rgb *= terrainLight;
    }
    if (mode == 4.0) texel *= atlasSample(coverageUv);
    if (mode == 8.) {
        // Red and green record when the exterior and its hidden inner wall
        // reach this point. Lit ends of courses give the wall a top surface.
        vec2 point = clamp(maskUv, maskBox.xy + canopy, maskBox.zw - canopy);
        vec3 plan = atlasSample(point).rgb;
        float age = terrainLight - min(plan.r, plan.g);
        float outer = terrainLight - plan.r;
        float feather = clamp(.45 * fwidth(age), .001, .012);
        float join = clamp(.45 * fwidth(outer), .001, .012);
        if (age < -feather) discard;
        if (plan.b > .2 && outer < join) {
            vec2 section = sectionUv(maskBox.xy, maskBox.zw-maskBox.xy, point-maskBox.xy, plan.b);
            vec4 inner = atlasSample(section) * (freeStanding(plan.b) ? 1. : texel.a);
            if (plan.b > .86 && plan.b < .95) {
                // In the keep one ray crosses the rear wall, the near roof
                // frame and finally tiles. Its spare sky stores the rafters.
                vec2 p = (point-maskBox.xy) / (2.*canopy);
                if (p.y > 55. && terrainLight < .40 && p.y < 103.) {
                    float rim = (1.-smoothstep(.002,.011,age)) * smoothstep(.06,.095,terrainLight);
                    inner.rgb = mix(inner.rgb,vec3(.92,.8,.60)*inner.a,.66*rim);
                }
                if (p.x > 37. && p.x < 56. && p.y > 32. && p.y < 59. && terrainLight > .62) {
                    vec4 ribs = atlasSample(section - vec2(37.,32.)*4.*canopy);
                    float seated = smoothstep(.634,.644,terrainLight - .004*(57.-p.y));
                    inner = inner*(1.-ribs.a*seated) + ribs*(seated*texel.a);
                }
            }
            if (plan.b > .63 && plan.b < .85) {
                // Looking into a hollow watchtower. Both lips of the
                // octagon travel up with the current course of stone.
                float across = age / max(.001,plan.r-plan.g);
                float well = smoothstep(.08,.18,across) * (1.-smoothstep(.72,.86,across));
                inner.rgb *= 1. - .67 * well;
            }
            texel = mix(inner, texel, smoothstep(-join, join, outer));
        }
        // Highlight the advancing edge only. A complete door or fitting
        // installed at one instant should never flash across its whole area.
        float cap = min(abs(outer), age);
        float edge = smoothstep(.0012,.003,abs(outer) < age ? join : feather);
        texel.rgb = mix(texel.rgb, vec3(1.,.865,.63)*texel.a, .46 * edge * (1.-smoothstep(.002,.016,cap)));
        texel *= smoothstep(-feather, feather, age);
    }
    if (mode == 6.0 || mode == 7.0) {
        if (any(lessThan(texUv, bounds.xy)) || any(greaterThan(texUv, bounds.zw))) texel = vec4(0.);
        // Inverse of Art.Lean. The collar follows the shoulders as the head dips.
        float lean = canopy.y, drop = abs(lean)*.5;
        float row = maskUv.y <= 4.+drop ? maskUv.y-drop : 4.+(maskUv.y-4.-drop)*14./(14.-drop);
        float col = maskUv.x-lean*clamp((18.-row)/14.,0.,1.);
        vec2 kit = vec2(col-5.,row+5.) / vec2(16.,18.);
        if (all(greaterThanEqual(kit,vec2(0.))) && all(lessThan(kit,vec2(1.)))) {
            vec4 armour = textureLod(wardrobe, (portal+kit)/vec2(12.,${wardrobeRows}.),0.);
            if (mod(portal.y,5.) == 0. && row < 12.) {
                // Replace silver sleeves by soft leather on the novice.
                float grey = 1.-smoothstep(.09,.22,(max(max(texel.r,texel.g),texel.b)-min(min(texel.r,texel.g),texel.b))/max(.01,texel.a));
                texel.rgb *= mix(vec3(1.),vec3(.83,.49,.26),grey);
            }
            texel = armour + texel*(1.-armour.a);
        }
    }
    // Buffed tools keep their moving silhouette. Pick out the cool, nearly
    // neutral steel pixels and give the edge a warm brass bevel.
    if (mode == 0. && portal.x == -.5 && texel.a > .4) {
        vec3 metal = texel.rgb / texel.a;
        float shine = smoothstep(.25,.54,metal.b) *
            (1.-smoothstep(.065,.19,max(abs(metal.g-metal.r),abs(metal.b-metal.g))));
        texel.rgb = mix(texel.rgb, vec3(1.,.60+.36*metal.g,.18+.52*metal.b)*texel.a,shine);
    }
    // High detail only. Stir the painted dust on the small fragment quads,
    // never over the whole scene. The base painting remains at lower levels.
    if (mode == 0. && portal.y == -204.) {
        float phase = portal.x - 1.;
        vec2 q = (texUv - bounds.xy) / (bounds.zw - bounds.xy);
        vec2 wind = vec2(-2.4, 1.7) * phase;
        float cloud = turbulence(q * 5. + wind);
        float chips = turbulence(q * 22. + wind * 3. + cloud);
        texel *= .46 + .47 * cloud + .38 * chips;
        texel.rgb *= .84 + .29 * (1. - q.y) + .14 * cloud;
    }
    pixel = cracked(texel) * vec4(modulation.rgb * modulation.a, modulation.a);
    if (pixel.a < 0.004) discard;
}`;

function graphicsBudget(maxTexture) {
    // Phones and tablets by operating system (index.html). A PC with a touch
    // screen keeps the desktop budget; AGENTS.md: no global reduction.
    const mobile = window.wimpeltalDevice ? window.wimpeltalDevice.mobile :
        matchMedia("(pointer: coarse)").matches && !matchMedia("(any-pointer: fine)").matches ||
        (navigator.maxTouchPoints > 1 && /Macintosh|iPad/.test(navigator.userAgent));
    const lowBoot = document.documentElement.dataset.lowBoot === "true";
    const result = new RenderBudget(mobile, lowBoot ? 2 : navigator.deviceMemory, navigator.hardwareConcurrency, maxTexture);
    if (profileSettings().graphics) result.choose(profileSettings().graphics);
    else if (profileKey("x") !== "x") result.choose("auto");
    return result;
}

function openGl() {
    if (graphicsFailed) throw new Error("WebGL 2 context lost");
    if (gl) return;
    window.wimpeltalDiagnostics?.trace("WebGL2 request");
    gl = canvas.getContext("webgl2", { alpha: true, antialias: false, depth: true,
        powerPreference: budget.mobile ? "low-power" : "default" });
    if (!gl) {
        const message = browserText("WebGL 2 ist in diesem Browser nicht verfügbar.", "WebGL 2 is unavailable in this browser.");
        window.wimpeltalDiagnostics?.fail(null, "no-webgl2");
        fail(message);
        throw new Error(message);
    }
    textureLimit = gl.getParameter(gl.MAX_TEXTURE_SIZE);
    bufferLimit = gl.getParameter(gl.MAX_RENDERBUFFER_SIZE);
    budget = graphicsBudget(textureLimit);
    still = new StillPicture(gl, resumeFrames);
    window.wimpeltalDiagnostics?.trace("WebGL2 max=" + textureLimit + " quality=" + budget.quality);
}

let fractureTexture, fractureScale;
export function prepareFracture(slot,kind,landmark,stage,x,y,r) {
    gl.activeTexture(gl.TEXTURE4);
    if (!fractureScale) {
        fractureScale = budget.quality === 0 ? 1 : budget.mobile ? 1.5 : 2;
        gl.texImage3D(gl.TEXTURE_2D_ARRAY,0,gl.RGBA8,96*fractureScale,128*fractureScale,78,
            0,gl.RGBA,gl.UNSIGNED_BYTE,null);
    }
    const sheet=document.createElement("canvas");
    sheet.width=96*fractureScale;sheet.height=128*fractureScale;
    const c=sheet.getContext("2d");
    c.scale(fractureScale,fractureScale); c.translate(48,110);
    paintFracture(c,kind,landmark,stage,x,y,r);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,true);
    gl.texSubImage3D(gl.TEXTURE_2D_ARRAY,0,0,0,slot-1,sheet.width,sheet.height,1,gl.RGBA,gl.UNSIGNED_BYTE,sheet);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,false);
    gl.activeTexture(gl.TEXTURE0);
    sheet.width=sheet.height=0;
}

function initGl() {
    if (atlasTarget) return;
    openGl();
    // Keep the original 2D shader on drivers that can fit our largest
    // native atlas. Small GPUs use a single array sampler for every pass.
    const arrays = textureLimit < 4096;
    atlasTarget = arrays ? gl.TEXTURE_2D_ARRAY : gl.TEXTURE_2D;
    maxPages = arrays ? gl.getParameter(gl.MAX_ARRAY_TEXTURE_LAYERS) : 0;
    const program = gl.createProgram();
    const pixels = arrays ? fragment.replace("#version 300 es", "#version 300 es\n#define ARRAY_ATLAS") : fragment;
    for (const [type, code] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, pixels]]) {
        const shader = gl.createShader(type);
        gl.shaderSource(shader, code);
        gl.compileShader(shader);
        if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(shader));
        gl.attachShader(program, shader);
        gl.deleteShader(shader);
    }
    gl.linkProgram(program);
    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(program));
    gl.useProgram(program);
    basicProgram = program;
    reducedUniform = gl.getUniformLocation(program, "reduced");
    crispWorkers = gl.getUniformLocation(program, "workerDetail");
    applyQuality();
    gl.activeTexture(gl.TEXTURE1);
    gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
    const meadow = createMeadow(budget.weak && budget.quality === 0 ? 2 : 4);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, meadow);
    meadow.width = meadow.height = 0;
    gl.generateMipmap(gl.TEXTURE_2D);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
    gl.uniform1i(gl.getUniformLocation(program, "meadow"), 1);
    createMassif(gl, 5, budget.weak && budget.quality === 0 ? 2 : 4);
    gl.useProgram(program);
    gl.uniform1i(gl.getUniformLocation(program, "massif"), 5);
    const tints = meadowTints();
    gl.activeTexture(gl.TEXTURE2);
    gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, tints.width, tints.height,
        0, gl.RGBA, gl.UNSIGNED_BYTE, tints.pixels);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
    gl.uniform1i(gl.getUniformLocation(program, "meadowTint"), 2);
    gl.activeTexture(gl.TEXTURE3);
    gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
    // The separate armour canvas is a single texture, even with paged atlases.
    const gear = knightWardrobe(Math.min(budget.weak ? 2 : 4, Math.floor(textureLimit / (wardrobeRows * 18))));
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, gear);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
    gear.width = gear.height = 0;
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
    gl.uniform1i(gl.getUniformLocation(program, "wardrobe"), 3);
    gl.activeTexture(gl.TEXTURE4);
    fractureTexture=gl.createTexture();fractureScale=0;
    gl.bindTexture(gl.TEXTURE_2D_ARRAY,fractureTexture);
    gl.texImage3D(gl.TEXTURE_2D_ARRAY,0,gl.RGBA8,1,1,1,0,gl.RGBA,gl.UNSIGNED_BYTE,null);
    gl.texParameteri(gl.TEXTURE_2D_ARRAY,gl.TEXTURE_MIN_FILTER,gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D_ARRAY,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D_ARRAY,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
    gl.uniform1i(gl.getUniformLocation(program,"fractures"),4);
    gl.activeTexture(gl.TEXTURE0);
    resolution = gl.getUniformLocation(program, "resolution");
    groundPan = gl.getUniformLocation(program, "groundPan");
    atlasSize = gl.getUniformLocation(program, "atlasSize");
    pageInfo = arrays ? gl.getUniformLocation(program, "pageInfo") : null;
    function batch() {
        const vao = gl.createVertexArray(), buffer = gl.createBuffer();
        gl.bindVertexArray(vao);
        gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
        for (let i = 0; i < 4; ++i) {
            gl.enableVertexAttribArray(i);
            gl.vertexAttribPointer(i, 4, gl.FLOAT, false, 64, 16 * i);
            gl.vertexAttribDivisor(i, 1);
        }
        return { vao, buffer };
    }
    residentBatches.clear();
    createBatch = batch;
    groundBatch = batch();
    streamBatch = batch();
    gl.enable(gl.DEPTH_TEST);
    gl.depthFunc(gl.LEQUAL);
    gl.enable(gl.BLEND);
    gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
    gl.clearColor(0, 0, 0, 1);
}

export function buildingDetail() { return budget.mobile ? budget.quality : 2; }

export function atlasLimit() {
    // The eco density ceiling is below the WebGL 2 minimum texture size.
    // No context or shader compilation is needed to choose the worker layout.
    if (budget.weak && budget.quality === 0)
        return 1536;
    initGl();
    // A large hardware texture limit doesn't imply enough shared memory
    // for an 8192² RGBA atlas on tablets without a deviceMemory hint.
    // This is the threshold for doubling the atlas density, not a hard
    // texture size limit. Upload weak profiles at their native slot size.
    return budget.weak || budget.mobile && (budget.quality < 2 || !navigator.deviceMemory) ? Math.min(textureLimit, 4096) : textureLimit;
}

// Guard asynchronous startup against losing the context during a decode or
// an IndexedDB prompt. A lost context invalidates all preceding uploads.
// The atlases are built once from images and transient WebAssembly buffers
// that are released before the menu, so webglcontextrestored cannot rebuild
// them in this page. A game in progress is saved to the resume slot first,
// while the engine state is intact, and the player reloads to continue.
let graphicsFailed = false;
function stopGraphics() {
    if (graphicsFailed) return;
    graphicsFailed = true;
    window.wimpeltalDiagnostics?.fail(null, "contextlost");
    if (window.wimpeltalRetryGraphics?.()) return;
    // Only outside a running engine call: a frame interrupted by the loss
    // may have left a half updated state, so keep the last checkpoint then.
    const saved = menuVisible === false && running && engineDepth === 0 && recovery.flush();
    fail(saved ? browserText("Grafikkontext unterbrochen. Lade die Seite neu und wähle im Hauptmenü „Fortsetzen“.",
            "Graphics rendering was interrupted. Reload the page and choose Resume game in the main menu.")
        : browserText("Grafikkontext unterbrochen. Bitte die Seite neu laden, um weiterzuspielen.",
            "Graphics rendering was interrupted. Reload the page to continue playing."));
}

function allocationFailed(detail) {
    return new Error("WebGL 2 texture allocation failed" + detail);
}

// Upload the intersections of this borrowed strip with the array layers.
// Each internal edge carries one neighbour texel for bilinear filtering.
// No second copy of the sheet or of an entire page is needed.
function uploadPages(width, height, firstRow, rows, rgba, tileWidth, tileHeight) {
    const columns = Math.ceil(width / tileWidth), bands = Math.ceil(height / tileHeight);
    const target = gl.TEXTURE_2D_ARRAY;
    if (!firstRow)
        gl.texStorage3D(target, 1, gl.RGBA8, tileWidth + 2, tileHeight + 2, columns * bands);
    gl.pixelStorei(gl.UNPACK_ROW_LENGTH, width);
    try {
        for (let band = 0; band < bands; ++band) {
            const y = band * tileHeight - 1;
            const top = Math.max(firstRow, y), end = Math.min(firstRow + rows, y + tileHeight + 2);
            if (top >= end) continue;
            for (let col = 0; col < columns; ++col) {
                const x = col * tileWidth - 1, left = Math.max(0, x);
                const right = Math.min(width, x + tileWidth + 2);
                gl.texSubImage3D(target, 0, left - x, top - y, band * columns + col,
                    right - left, end - top, 1, gl.RGBA, gl.UNSIGNED_BYTE, rgba,
                    4 * ((top - firstRow) * width + left));
            }
        }
    } finally {
        gl.pixelStorei(gl.UNPACK_ROW_LENGTH, 0);
    }
}

function bindAtlas(id) {
    const sheet = textures.get(id);
    gl.bindTexture(atlasTarget, sheet.handle);
    gl.uniform2f(atlasSize, sheet.width, sheet.height);
    if (pageInfo) gl.uniform4f(pageInfo, sheet.pixelsX, sheet.pixelsY, sheet.tileWidth, sheet.tileHeight);
}

export function texture(id, width, height, pixelDensity, rgba, firstRow = 0) {
    initGl();
    if (graphicsFailed || gl.isContextLost()) {
        stopGraphics();
        throw new Error("WebGL 2 context lost during upload");
    }
    if (!firstRow) {
        window.wimpeltalBootProgress?.();
        window.wimpeltalDiagnostics?.atlas(width, height, pixelDensity);
    }
    let tileWidth = 0, tileHeight = 0;
    if (width > textureLimit || height > textureLimit) {
        const cols = Math.ceil(width / (textureLimit - 2)), bands = Math.ceil(height / (textureLimit - 2));
        if (cols * bands > maxPages)
            throw new Error(browserText("Die Grafikkarte unterstützt zu kleine Texturen.", "The graphics device cannot fit the game textures.") +
                " " + width + "×" + height + " / " + textureLimit);
        tileWidth = Math.ceil(width / cols);
        tileHeight = Math.ceil(height / bands);
    }
    // Managed atlases arrive in horizontal strips. Reuse the draw buffer
    // for premultiplication without modifying the borrowed .NET pixels.
    if (!ArrayBuffer.isView(rgba)) rgba = stageBytes(rgba).subarray(0, rgba.length);
    const handle = textures.get(id)?.handle ?? gl.createTexture();
    if (!handle) throw allocationFailed("");
    gl.bindTexture(atlasTarget, handle);
    // Convert colour keys before interpolation. Premultiplication avoids dark
    // outlines when a translucent texel borders an empty atlas cell.
    for (let i = 0; i < rgba.length; i += 4) {
        if (rgba[i] === 255 && rgba[i + 1] === 0 && rgba[i + 2] === 255) rgba[i + 3] = 0;
        const alpha = rgba[i + 3];
        if (alpha === 255) continue;
        if (alpha === 0) {
            rgba[i] = rgba[i + 1] = rgba[i + 2] = 0;
            continue;
        }
        for (let c = i; c < i + 3; c++) rgba[c] = Math.round(rgba[c] * alpha / 255);
    }
    const rows = rgba.length / (4 * width);
    if (tileWidth) {
        uploadPages(width, height, firstRow, rows, rgba, tileWidth, tileHeight);
        if (firstRow) return;
    } else if (atlasTarget === gl.TEXTURE_2D_ARRAY) {
        // Small atlases (including the mutable minimap) need no border.
        if (!firstRow) gl.texImage3D(atlasTarget, 0, gl.RGBA8, width, height, 1, 0,
            gl.RGBA, gl.UNSIGNED_BYTE, rows === height ? rgba : null);
        if (rows !== height)
            gl.texSubImage3D(atlasTarget, 0, 0, firstRow, 0, width, rows, 1, gl.RGBA, gl.UNSIGNED_BYTE, rgba);
        if (firstRow) return;
    } else if (rows === height) {
        gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, width, height, 0, gl.RGBA, gl.UNSIGNED_BYTE, rgba);
    } else {
        if (!firstRow) gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, width, height, 0, gl.RGBA, gl.UNSIGNED_BYTE, null);
        gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, firstRow, width, rows, gl.RGBA, gl.UNSIGNED_BYTE, rgba);
        if (firstRow) return;
    }
    gl.texParameteri(atlasTarget, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
    gl.texParameteri(atlasTarget, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    gl.texParameteri(atlasTarget, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(atlasTarget, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    // Check new allocations only. Never force a GPU sync on minimap updates.
    if (!textures.has(id)) {
        const error = gl.getError();
        if (error !== gl.NO_ERROR) {
            if (error === gl.CONTEXT_LOST_WEBGL || gl.isContextLost()) stopGraphics();
            gl.deleteTexture(handle);
            if (graphicsFailed) throw new Error("WebGL 2 context lost during upload");
            throw allocationFailed(" (" + error + ")");
        }
    }
    textures.set(id, { handle, width: width / pixelDensity, height: height / pixelDensity,
        pixelsX: width, pixelsY: height, tileWidth, tileHeight });
}

export function font() {
    const sheet = document.createElement("canvas");
    sheet.width = sheet.height = 512;
    const context = sheet.getContext("2d");
    context.fillStyle = "#fff3d5";
    context.textBaseline = "alphabetic";
    context.font = "650 24px system-ui, sans-serif";
    for (let code = 32; code < 256; code++) {
        context.fillText("ĄĆĘŁŃŚŹŻĞİŞąćęłńśźżğış"[code-128] ?? String.fromCharCode(code), (code % 16) * 32 + 1, Math.floor(code / 16) * 32 + 24, 22);
    }
    return bgra(context.getImageData(0, 0, 512, 512).data);
}

export function smallFont(shadow) {
    const glyphs = "ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÜ0123456789.-:?%()/ÀÁÂÈÉÊËÌÍÎÏÒÓÔÙÚÛÑÇ¿!',ÃÕÅĄĆĘŁŃŚŹŻĞİŞ";
    const sheet = document.createElement("canvas");
    sheet.width = 32 * glyphs.length;
    sheet.height = 32;
    const context = sheet.getContext("2d");
    context.scale(2, 2);
    context.fillStyle = shadow ? "#15231d" : "#fff0d3";
    context.font = "650 16px 'Segoe UI', system-ui, sans-serif";
    context.textBaseline = "alphabetic";
    for (let index = 0; index < glyphs.length; index++) {
        context.fillText(glyphs[index], index * 16 + (shadow ? 2 : 1), shadow ? 15 : 14, 14);
    }
    return bgra(context.getImageData(0, 0, sheet.width, sheet.height).data);
}

function bgra(pixels) {
    for (let i = 0; i < pixels.length; i += 4) {
        const red = pixels[i];
        pixels[i] = pixels[i + 2];
        pixels[i + 2] = red;
    }
    return new Uint8Array(pixels.buffer);
}

const materials = [];

async function decodeImage(image) {
    let timeout;
    try {
        await Promise.race([image.decode(), new Promise((_, reject) => {
            timeout = setTimeout(() => {
                reject(new DOMException("Image download or decode timed out", "TimeoutError"));
                image.removeAttribute("src");
            }, 60000);
        })]);
    } finally {
        clearTimeout(timeout);
    }
}

let fullArt, compactOnly = false;
async function decodeArt(path, hash) {
    const image = new Image();
    if (hash) {
        image.src = new URL("compact/" + path + "?v=" + hash, document.baseURI);
        try { await decodeImage(image); return { image, compact: true }; }
        catch (error) {
            // A missing compact file may indicate a partial deployment. A
            // hung decoder should not be handed an even larger image.
            if (error?.name === "TimeoutError") throw error;
            window.wimpeltalBootProgress?.();
        }
    }
    // Publish-Web.ps1 lists a content hash per full-size sheet ("full-art"), so a
    // changed image gets a new address. A plain developer run has no manifest and
    // keeps the hand-counted numbers.
    fullArt ??= JSON.parse(document.getElementById("full-art")?.textContent || "{}");
    const suffix = fullArt[path] ? "?art=" + fullArt[path] :
        path === "terrain-materials.webp" ? "" : path === "main-castle.webp" ? "?art=38" :
        path === "goods.webp" && preparedCrops[path] ? "?art=75" : "?art=25";
    const url = new URL(path + suffix, document.baseURI);
    image.src = url;
    try {
        await decodeImage(image);
        return { image, compact: false };
    } catch (error) {
        if (error?.name === "TimeoutError" || bootFailed()) throw error;
        // Safari sometimes rejects decode() after the network load has
        // completed. Use a fresh element and its load event for one retry.
        window.wimpeltalDiagnostics?.trace("retry " + path);
        window.wimpeltalBootProgress?.();
        const retry = new Image();
        url.searchParams.set("retry", "1");
        await new Promise((resolve, reject) => {
            const timer = setTimeout(() => {
                retry.removeAttribute("src");
                reject(new DOMException("Image load timed out", "TimeoutError"));
            }, 15000);
            retry.onload = retry.onerror = () => {
                clearTimeout(timer);
                if (retry.naturalWidth && retry.naturalHeight) resolve();
                else reject(new DOMException("Image unavailable", "EncodingError"));
            };
            retry.src = url;
        });
        return { image: retry, compact: false };
    }
}

async function prepareMaterials(compact) {
    const { image, compact: small } = await decodeArt("terrain-materials.webp", compact["terrain-materials.webp"]);
    window.wimpeltalDiagnostics?.image("terrain-materials.webp", small, image.naturalWidth, image.naturalHeight);
    const tile = document.createElement("canvas");
    // Preserve the grain of stone, sand and snow at the same density
    // as plants and landmarks. Meadow detail has its own world-space texture.
    tile.width = 128;
    tile.height = 164;
    const context = tile.getContext("2d", { willReadFrequently: true });
    const w = image.naturalWidth / 2, h = image.naturalHeight / 2, pad = w * 5 / 627;
    for (let index = 0; index < 4; index++) {
        context.drawImage(image, (index % 2) * w + pad, Math.floor(index / 2) * h + pad,
            w - 2*pad, h - 2*pad, 0, 0, tile.width, tile.height);
        materials.push(bgra(context.getImageData(0, 0, tile.width, tile.height).data));
    }
    tile.width = tile.height = 0;
}

export function material(index) {
    return materials[index] ?? new Uint8Array();
}

const worldSheets = [];
export const drawNaps = createNap(texture, drawEffect, worldSheets);
export const drawArchery = createArchery(texture, drawEffect, worldSheets, () => performance.now() - seaSeen < 1000);
export const drawArrows = drawArchery.arrows;
export const drawBridges = createBridges(texture, drawEffect);
export const bridgeCursor = createBridgeCursor(canvas, placeMarker, browserText, (from, direction, to, remove) => {
    resumeAudio();
    canvas.focus({preventScroll:true});
    eventInvoker("BridgeAction", from, direction, to, remove);
}, isMapPointVisible);
export const drawCaravans = createCaravans(texture, drawEffect, worldSheets);
// Stream only the changed, small, articulated paintings. Canvas pixels are
// already premultiplied. Avoid a CPU readback and a new allocation per tick.
function updateSiegeTexture(id, image, density) {
    const w=image.width, h=image.height, entry=textures.get(id);
    if(!entry || entry.pixelsX!==w || entry.pixelsY!==h)
        texture(id,w,h,density,new Uint8Array(w*h*4));
    gl.bindTexture(atlasTarget,textures.get(id).handle);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,true);
    try {
        if(atlasTarget===gl.TEXTURE_2D_ARRAY)
            gl.texSubImage3D(atlasTarget,0,0,0,0,w,h,1,gl.RGBA,gl.UNSIGNED_BYTE,image);
        else gl.texSubImage2D(atlasTarget,0,0,0,gl.RGBA,gl.UNSIGNED_BYTE,image);
    } finally {
        gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,false);
    }
}
export const drawSiegeArt = createSiegeArt(updateSiegeTexture, drawEffect, (...args)=>{
    if(effectsEnabled && volume && !document.hidden) playSiege(audio,volumeNode,playing,...args);
});
export const drawBowyers = createBowyers(texture, drawEffect);
const spriteCanvas = document.createElement("canvas");
const spriteContext = spriteCanvas.getContext("2d", { willReadFrequently: true });

// Coordinates on the 1254px sheets. Eaves, roof peaks and long log beds extend
// beyond a regular grid. Crop each silhouette before packing the GPU atlas.
const spriteBounds = {
    "buildings-civic.webp": [
        [32,0,388,417], [425,60,828,421], [950,0,1130,417],
        [6,424,406,799], [416,450,826,802], [835,432,1254,792],
        [33,802,380,1254], [429,808,814,1246], [910,792,1172,1254]
    ],
    "buildings-trades.webp": [
        [0,7,398,371], [400,47,850,376], [864,9,1254,321],
        [0,403,357,808], [358,501,890,747], [899,392,1254,805],
        null, [421,831,827,1240], [845,811,1254,1243]
    ],
    "buildings-frontier.webp": [
        [0,0,413,397], [415,60,811,358], [813,0,1254,377],
        [0,441,402,784], [407,397,812,815], [814,385,1254,813],
        [0,821,408,1254], [410,822,826,1254], [830,819,1254,1254]
    ]
};

const preparedCrops = JSON.parse(document.getElementById("art-crops")?.textContent || "{}");

// The arena spans 400 x 375 source pixels and 70 x 49 world units.
// Lift the gable and arch intact. Extend only the piers and oak planks,
// leaving the stairs, lower fittings and threshold on the entrance path.
function raiseArenaGate(ctx, image, [left, top]) {
    ctx.save();
    ctx.translate(left,top);
    const lift = 65;
    function copy(x,y,w,h,destY,height) {
        ctx.drawImage(image,left+x,top+y,w,h,x,destY,w,height);
    }
    // Repeat the dressed blocks below the arch. The opening spans x=128..178.
    for (const [x,w] of [[97,31],[178,33]]) {
        for (let y=235; y<300; y+=13) copy(x,301,w,13,y,13);
    }
    copy(128,300,50,8,235,66);
    copy(128,288,50,12,292,12);
    // Continue the right pier over the former projecting capstone.
    for (const y of [239,252]) copy(208,301,4,13,y,13);
    ctx.translate(0,-lift);
    ctx.clip(new Path2D("M97 301V243L101 228L115 230L116 242L154 222L163 224L192 247L194 241L217 242L216 255L212 259V301Z"));
    copy(96,220,122,81,220,81);
    ctx.restore();
}

async function loadWorldSheet(path, index, hash, progress) {
    const { image, compact } = await decodeArt(path, hash);
    window.wimpeltalDiagnostics?.image(path, compact, image.naturalWidth, image.naturalHeight);
    progress(1);
    const bounds = spriteBounds[path];
    if (!bounds) return paintWorldSheet(path, index, image, compact, progress);
    // A decoded plate is already usable. Keep it until all optional paint
    // operations finish, so a failed Safari canvas never blocks startup.
    const scratch = [];
    try {
        return paintWorldSheet(path, index, image, compact, progress, scratch);
    } catch (error) {
        const kind = ["InvalidStateError","IndexSizeError","QuotaExceededError","TypeError","RangeError","SecurityError"]
            .includes(error?.name) ? error.name : "other";
        window.wimpeltalDiagnostics?.trace("raw plate " + path + " " + kind);
        const scale = image.naturalWidth / 1254;
        return {image, cells: buildingCells(bounds, scale)};
    } finally {
        for (const canvas of scratch) canvas.width = canvas.height = 0;
    }
}

function buildingCells(bounds, scale) {
    return bounds.map(box => box && [box[0]*scale, box[1]*scale,
        (box[2]-box[0])*scale, (box[3]-box[1])*scale]);
}

// Match the stone recesses to the three lower sentries in WebAssets.Guards.
// Keep the oak door at human scale even on the tower.
function paintTowerFront(context, [left, top, right, bottom]) {
    context.save();
    context.translate(left,top);
    context.scale((right-left)/39,(bottom-top)/84);
    for (const [x,y,width,slope] of [[18,45.25,2.45,0],[26.25,53.25,2.15,-.22],[11.55,52.25,1.55,.22]]) {
        context.save();
        context.translate(x,y);
        context.transform(1,slope,0,1,0,0);
        const opening = new Path2D("M-1 0V-2.2Q-1 -3.7 0 -4.3Q1 -3.7 1 -2.2V0Z");
        context.scale(width, slope < 0 ? 1.58 : slope > 0 ? 1.25 : 1);
        context.strokeStyle = slope < 0 ? "#866753" : "#c9ac8b";
        context.lineWidth = .86;
        context.stroke(opening);
        context.fillStyle = "#38261e";
        context.fill(opening);
        context.fillStyle = "#604535";
        context.fillRect(-1.35,.2,2.7,.42);
        context.fillStyle = slope < 0 ? "#ab8e76" : "#dcc3a2";
        context.fillRect(-1.35,-.12,2.7,.38);
        context.restore();
    }
    context.translate(.51 * 39,84 - 1.5);
    const arch = new Path2D("M-4.8 0V-10.6A4.8 4.8 0 0 1 4.8 -10.6V0Z");
    context.lineWidth = 3.6;
    context.strokeStyle = "#573923";
    context.stroke(arch);
    const stone = context.createLinearGradient(-6,-12,6,-9);
    stone.addColorStop(0,"#eed5ac");
    stone.addColorStop(.48,"#c59666");
    stone.addColorStop(1,"#84634e");
    context.strokeStyle = stone;
    context.lineWidth = 2.8;
    context.stroke(arch);
    for (const side of [-1,1]) {
        for (let row=0;row<5;row++) {
            const x = side < 0 ? -6.3 : 4.65, y = -2.1*row;
            context.fillStyle = "#513624ab";
            context.fillRect(x,y-.2,1.65,.2);
            context.fillStyle = "#ffe5b980";
            context.fillRect(x,y,1.65,.14);
        }
    }
    context.fillStyle = "#4f382e";
    context.fillRect(-6.45,-.2,12.9,1.15);
    context.fillStyle = stone;
    context.fillRect(-6.3,-.09,12.6,.65);
    context.fillStyle = "#ffe4b7";
    context.fillRect(-6.3,-.09,12.6,.17);
    for (let j=0;j<=8;j++) {
        const a = j*Math.PI/8;
        context.beginPath();
        context.moveTo(4.85*Math.cos(a), -10.6-4.85*Math.sin(a));
        context.lineTo(6.25*Math.cos(a), -10.6-6.25*Math.sin(a));
        context.strokeStyle = "#785235";
        context.lineWidth = .24;
        context.stroke();
    }
    context.clip(arch);
    const oak = context.createLinearGradient(-5,-4,5,-12);
    oak.addColorStop(0,"#60311b");
    oak.addColorStop(.55,"#995226");
    oak.addColorStop(1,"#321f19");
    context.fillStyle = oak;
    context.fillRect(-5,-16,10,17);
    for (let j=-4;j<=4;j++) {
        context.fillStyle = "#321912";
        context.fillRect(j*1.23,-16,.17,17);
        context.fillStyle = "#f6b6608c";
        context.fillRect(j*1.23+.17,-14,.11,14);
    }
    for (const y of [-9.5,-2.7]) {
        context.fillStyle = "#37251b";
        context.fillRect(-5,y,10,.96);
        for (const x of [-4,-2,2,4]) {
            context.fillStyle = "#cdac73";
            context.fillRect(x,y+.18,.38,.38);
        }
    }
    context.strokeStyle = "#e2a744";
    context.lineWidth = .25;
    context.beginPath();
    context.arc(1.4,-6,.66,0,Math.PI*2);
    context.stroke();
    context.restore();
}

// The gallery is roofed. Close the alpha holes behind the timber
// braces, otherwise grass or snow shines through around the guards.
function repairWatchHut(context, sheet) {
    context.save();
    context.scale(sheet.width / 1402, sheet.height / 1122);
    context.globalCompositeOperation = "destination-over";
    const shade = context.createLinearGradient(0, 443, 0, 610);
    shade.addColorStop(0, "#1b1010");
    shade.addColorStop(1, "#573322");
    context.fillStyle = shade;
    context.fill(new Path2D("M251 474 L1080 432 L1166 439 L1166 592 L937 670 L251 620Z"));
    context.restore();
    // Preserve the crop and finial but remove the red stock pennant.
    // An occupied post gets an animated flag in the owner's colour.
    context.clearRect(sheet.width * .516, 0, sheet.width * .18, sheet.height * .111);
}

function paintWorldSheet(path, index, image, compact, progress, scratch) {
    const [columns, rows] = sheetGrid(index);
    if (index === 22) {
        // Facade and scaffold share anchors. Keep the transparent margins.
        const side = image.naturalWidth / columns;
        return {image, cells:Array.from({length:columns*rows}, (_,i) =>
            [i%columns*side, Math.floor(i/columns)*side, side, side])};
    }
    const paper = index === 9;
    const layout = preparedCrops[(compact ? "compact/" : "") + path];
    const cellsReady = layout && layout.width === image.naturalWidth && layout.height === image.naturalHeight &&
        layout.cells.length === columns * rows;
    if (cellsReady && path !== "watch-hut.webp")
        return { image, cells: layout.cells, handTools:layout.handTools };
    // Only the cottage needs a separate, full-size source while repainting.
    // Scale the other building sheets directly into their final canvas.
    const restorePlate = compact && spriteBounds[path];
    // No repaint on this plate. Use the decoded WebP directly for both
    // the atlas and the menus, without an upscale and a second canvas.
    if (restorePlate && path === "buildings-frontier.webp")
        return {image, cells:buildingCells(spriteBounds[path], image.naturalWidth / 1254)};
    const sourceSize = image.naturalWidth;
    // The gate, paddock and tower overlays use coordinates on the original
    // plate. Restore those coordinates only on the affected building sheets.
    if (restorePlate && path === "buildings-civic.webp") {
        const plate = document.createElement("canvas");
        scratch.push(plate);
        plate.width = plate.height = 1254;
        plate.getContext("2d").drawImage(image, 0, 0, plate.width, plate.height);
        image = plate;
    }
    const sheet = document.createElement("canvas");
    if (restorePlate) scratch.push(sheet);
    sheet.width = restorePlate ? 1254 : image.width;
    sheet.height = restorePlate ? 1254 : image.height;
    const context = sheet.getContext("2d", { willReadFrequently: true });
    context.drawImage(image, 0, 0, sheet.width, sheet.height);
    if (paper && !layout) {
        const raw = context.getImageData(0, 0, sheet.width, sheet.height);
        removePaper(raw.data, sheet.width, sheet.height);
        context.putImageData(raw, 0, 0);
    }
    const bounds = spriteBounds[path]?.slice();
    if (path === "buildings-trades.webp" && sheet.width === 1254 && sheet.height === 1254) {
        progress(4);
        roundPaddock(context, bounds[1]);
        progress(5);
        prepareHearths(sheet, bounds);
        clearBed(context, bounds[4]);
    }
    if (path === "watch-hut.webp") {
        repairWatchHut(context, sheet);
        // Neither repair changes the silhouette bounds. Keep the painted
        // canvas but avoid reading another six MiB back from Safari.
        if (cellsReady) return { image: sheet, cells: layout.cells };
    }
    if (path === "buildings-civic.webp" && sheet.width === 1254 && sheet.height === 1254) {
        raiseArenaGate(context, image, bounds[3]);
        captureGate(sheet, bounds[3]);
        bounds[6] = cottage(context, image, bounds[6]);
        if (restorePlate) image.width = image.height = 0;
        paintTowerFront(context, bounds[2]);
    }
    if (bounds && sheet.width === 1254 && sheet.height === 1254) {
        // Repainting uses the artist's original coordinates. Retain only
        // the compact pixels afterwards, including for menu previews.
        const scale = sourceSize / 1254;
        const cells = buildingCells(bounds, scale);
        if (!restorePlate) return { image: sheet, cells };
        progress(6);
        const small = document.createElement("canvas");
        scratch.push(small);
        small.width = small.height = sourceSize;
        small.getContext("2d").drawImage(sheet, 0, 0, sourceSize, sourceSize);
        progress(7);
        const icons = buildingIcons(small, cells, worldSheets.iconSize);
        scratch.pop(); // Ownership passes to the atlas until ready().
        return { image: small, cells, icons };
    }
    const cells = cropGrid(sheet, columns, rows, compact, (x,y,w,h) => ({
        pixels: context.getImageData(x,y,w,h).data, stride: w, offset: 0
    }));
    if (paper || path === "watch-hut.webp") return { image: sheet, cells };
    // Release scratch backing stores explicitly on mobile Safari.
    sheet.width = sheet.height = 0;
    return { image, cells };
}

export function hasTurnArt() { return !!worldSheets[19] && !(budget.weak && budget.quality === 0); }

async function prepareWorldArt() {
    // Avoid keeping a WebGL drawing buffer, shaders and textures alive
    // alongside Safari's image decoders. Recheck the GPU limit at first use.
    budget = graphicsBudget(Infinity);
    const lite = document.documentElement.dataset.lite === "true";
    // Android can report abundant RAM despite an older GPU. Query the
    // actual game context once, before picking images or painting poses.
    // Leave shaders and textures until the first upload on small devices.
    if (window.wimpeltalDevice?.android) openGl();
    else if (!lite && !budget.mobile && !budget.weak) initGl();
    const constrained = lite || budget.weak || budget.mobile && !navigator.deviceMemory;
    const compact = JSON.parse(document.getElementById("compact-art")?.textContent || "{}");
    compactOnly = document.documentElement.hasAttribute("data-offline-compact") ||
        budget.quality === 0 || budget.mobile && budget.quality === 1 ||
        constrained && budget.preference === "auto";
    const variants = compactOnly ? compact : {};
    const menus = budget.quality < 2 ? compact : variants;
    function progress(index, stage) {
        window.wimpeltalDiagnostics?.art(index, budget.quality, lite, stage);
    }
    async function terrain() {
        progress(21, 0);
        await prepareMaterials(variants);
        progress(21, 3);
    }
    worldSheets.iconSize = [96, 144, 192][budget.quality];
    async function load(name, index) {
        if (!name) return; // Retired atlas slot.
        // Use the six-direction turn sequence on a low-memory boot. Skip
        // synthesizing six extra angles for all teams, jobs and carried goods.
        if (budget.weak && budget.quality === 0 && index === 19) return;
        // Diagnostic slot 21 belongs to terrain. Reuse retired slot 3 for the tavern sheet.
        const mark = stage => progress(index === 21 ? 3 : index === 22 ? 4 : index, stage);
        window.wimpeltalBootProgress?.();
        window.wimpeltalDiagnostics?.trace("load " + name);
        mark(0);
        const menu = menuSheets.includes(index);
        worldSheets[index] = await loadWorldSheet(name, index, (menu ? menus : variants)[name], mark);
        mark(2);
        if (index === 5 || index === 7)
            document.documentElement.style.setProperty(index === 5 ? "--menu-icons" : "--menu-emblems",
                'url("' + worldSheets[index].image.src + '")');
        // The painted decorative roof streamer is replaced by the live
        // garrison pennant. Leave the roof peak and mast socket intact.
        if (index === 18) {
            const cell = worldSheets[index].cells[0];
            const top = Math.round(cell[3] * .11);
            cell[1] += top;
            cell[3] -= top;
        }
        // Use the original sheet directly for CSS icons. Repainting and
        // encoding the crops here would bring back the startup readbacks.
        const {image, cells} = worldSheets[index];
        for (const [label, cell] of hubIcons[index] || []) {
            const [x,y,w,h] = cells[cell];
            // Fit the visible artwork, not the transparent grid cell. Keep
            // the button and label in place even for very wide icons.
            const size = Math.max(w, h);
            const fit = `${w/size} ${h/size}`;
            const left = 100 * x / Math.max(1, image.naturalWidth - w);
            const top = 100 * y / Math.max(1, image.naturalHeight - h);
            const background = `url("${image.src}") ${left}% ${top}% / ${100*image.naturalWidth/w}% ${100*image.naturalHeight/h}% no-repeat`;
            // Save slots can be created long after the menu sheets load.
            if (label === "save") {
                document.documentElement.style.setProperty("--save-icon",background);
                document.documentElement.style.setProperty("--save-fit",fit);
                continue;
            }
            for (const node of document.querySelectorAll(`i.hub-art.${label}, i.glyph.${label}`)) {
                node.style.scale = fit;
                if (image.src) {
                    node.style.background = background;
                } else {
                    const icon = document.createElement("canvas");
                    icon.width = icon.height = Math.min(128, worldSheets.iconSize);
                    icon.style.width = icon.style.height = "100%";
                    icon.getContext("2d").drawImage(image,x,y,w,h,0,0,icon.width,icon.height);
                    node.style.background = "none";
                    node.replaceChildren(icon);
                }
            }
        }
        mark(3);
    }
    // Avoid decoding all sheets and allocating their scan canvases at once.
    // Wait for in-flight requests, but stop allocating on the first failure.
    const parallel = constrained ? 1 : budget.mobile ? 2 : 6;
    async function group(indices) {
        const queue = indices.filter(i => !worldSheets[i]);
        for (let i = 0; i < queue.length; i += parallel)
            await Promise.all(queue.slice(i, i + parallel).map(id => load(sheetNames[id], id)));
    }
    document.querySelector("#version").textContent = await invoke("PrepareMenu");
    window.wimpeltalDiagnostics?.mark("art");
    await group([...new Set([5,7,12,portraits[avatarIndex()][0]])]);
    if (bootFailed()) return;
    window.wimpeltalIntro.then(async intro => {
        if (!bootFailed() && !engineStopped && !location.hash.startsWith("#wimpeltal-sso=")) {
            stage.parentElement.classList.add("menu-active");
            stage.classList.add("preparing-world");
            announceMultiplayer();
            showFrontMenu();
            performance.mark("wimpeltal-menu");
        }
        // The menu dissolves in while the film is still audible.
        beginMenuAudio(await intro?.audioReady);
    }).catch(fail);
    // Mission cards also show goods, unlocks and landmarks. Keep the rest
    // of the world out of their critical path.
    const [workshop] = await Promise.all([decodeArt("bowyer.webp"), group([0,9,10,18,21,22])]);
    worldSheets[24] = await bowyerSheet(workshop.image);
    worldSheets[26] = {image:(await decodeArt("art/sea-houses.webp")).image, cells:[0,1,2].map(i => [336*i,0,336,336])};
    cardsReady(true);
    let next = 0, failure;
    async function drain() {
        while (!failure && !bootFailed() && next < sheetNames.length) {
            const index = next++;
            if (worldSheets[index]) continue;
            try { await load(sheetNames[index], index); }
            catch (error) {
                // A birch is a cosmetic broadleaf variant. In parallel boots
                // the forest may still be loading, so resolve it after drain.
                if (index === 20) window.wimpeltalDiagnostics?.trace("birch.webp fallback forest");
                else failure ??= error;
            }
        }
    }
    if (constrained) await terrain();
    const queue = Array.from({length: parallel}, drain);
    queue.push(decodeArt("bow-galleries.webp").then(sheet => { worldSheets[25] = sheet; }));
    if (!constrained) queue.push(terrain());
    await Promise.all(queue);
    if (failure) throw failure;
    worldSheets[23] = merchantSheet();
    await Promise.race([portraitsReady,new Promise(resolve=>setTimeout(resolve,3000))]);
    if (!worldSheets[20] && worldSheets[6]) {
        const forest = worldSheets[6];
        worldSheets[20] = {image: forest.image, cells: [forest.cells[0]]};
    }
}

export function fishFrame(size, angle) {
    const source = worldSheets[9];
    if (!source?.cells[0]) return new Uint8Array();
    spriteCanvas.width = spriteCanvas.height = size;
    spriteContext.imageSmoothingQuality = "high";
    spriteContext.translate(size / 2, size / 2);
    spriteContext.rotate(angle);
    const length = size * .75;
    spriteContext.drawImage(source.image, ...source.cells[0], -length * .41, -length * .35, length * .82, length * .70);
    return bgra(spriteContext.getImageData(0, 0, size, size).data);
}

export function paintedSprite(sheet, cell, width, height, mirror) {
    if (sheet === 13) return bgra(drawScaffold(cell, width, height, worldSheets[0]));
    const vacant = sheet === 0 && cell === 9;
    if (vacant) cell = 6;
    const source = worldSheets[sheet];
    const crop = sheet === 9 && source?.handTools && cell >= 15 && cell <= 23
        ? source.handTools[cell-15] : source?.cells[cell];
    if (!crop) return new Uint8Array();
    // Reassigning even an unchanged canvas dimension reallocates its backing
    // store on WebKit. Reset the transform left by mirrors and fish frames.
    if (spriteCanvas.width !== width) spriteCanvas.width = width;
    if (spriteCanvas.height !== height) spriteCanvas.height = height;
    spriteContext.setTransform(1, 0, 0, 1, 0, 0);
    spriteContext.clearRect(0, 0, width, height);
    spriteContext.imageSmoothingQuality = "high";
    if (mirror) spriteContext.setTransform(-1, 0, 0, 1, width, 0);
    if ((sheet === 14 || sheet === 15) && cell === 7)
        drawForesterPortrait(spriteContext,worldSheets,sheet,0,0,width,height);
    else if (sheet === 22 && cell >= 26)
        landmarkScaffold(spriteContext, source.image, crop, cell, width, height);
    else spriteContext.drawImage(source.image, ...crop, 0, 0, width, height);
    if (vacant) vacantHouse(spriteContext, 0, 0, width, height);
    return bgra(spriteContext.getImageData(0, 0, width, height).data);
}

const legend = document.querySelector("#mission-legend");
let returnToFront = false, pickerSession = 0;
const setupPicker = document.getElementById("touch-setup");
import { installSetup, missionToOpen, missionLessons } from "./touch-setup.js";
let cardsReady, worldReady, preview = 0;
const cardsLoaded = new Promise(resolve => { cardsReady = resolve; });
const worldLoaded = new Promise(resolve => { worldReady = resolve; });
window.addEventListener("wimpeltal-boot-error", () => {
    cardsReady(false);
    worldReady(false);
    setupPicker.hidden = frontMenu.hidden = true;
    stage.classList.remove("preparing-world","showing-front","setup-dialog");
}, {once:true});

async function waitFor(button, pending) {
    button.setAttribute("aria-busy","true");
    try { return await pending; }
    finally { button.removeAttribute("aria-busy"); }
}

const renderSetup = installSetup(setupPicker, (entry,...args) => {
    const result = invoker(entry,...args);
    if (preview && entry === "SelectMission" && result) displayDraft(args[0]);
    return result;
}, worldSheets);

function displayDraft(selection) {
    preview = selection;
    updatePicker(true,true,false,selection,invoker("MissionInfo",1).missions,budget.weak ? 4 : 6);
}

function changeSelection(action) {
    if (preview) displayDraft(invoker("PrepareSetup",action,budget.weak ? 4 : 6));
    else invoker("ChooseMenu",action);
}
let lastSelection, lastMapLimit, campaignLength = 0;
// Refresh the open picker on its next frame without resetting its selected tab.
window.addEventListener("wimpeltal-profile-updated",()=>{ lastMapLimit = null; });
const startButton = document.getElementById("touch-start");
function updatePicker(menu, mission, options, selection, missionCount, mapLimit) {
    campaignLength = missionCount;
    const visible = mission && selection !== 0 && !options;
    stage.classList.toggle("setup-dialog", menu && (visible || !gameMenus.hidden));
    if (setupPicker.hidden === visible) setupPicker.hidden = !visible;
    if (!visible) lastSelection = null;
    else if (lastSelection !== selection || lastMapLimit !== mapLimit) {
        lastMapLimit = mapLimit;
        if (lastSelection == null && frontMenu.hidden) setupClose.focus({preventScroll:true});
        renderSetup(selection, lastSelection == null);
        lastSelection = selection;
        startButton.disabled = opensAt(selection) > unlockedMissions();
        startButton.textContent = startButton.disabled
            ? "🔒 " + browserText("Zuerst Mission {n} gewinnen","Win mission {n} first").replace("{n}",missionLabel(opensAt(selection)-1))
            : browserText("Spiel starten","Start game");
        const output = document.getElementById("setup-value");
        const label = selection > 0 ? browserText("Missionen","Missions") : browserText("Kartengrösse","Map size");
        const value = selection > 0 ? missionLabel(selection) + " / " + missionLabel(missionCount) : mapSizeName(-selection);
        const title = document.createElement("span");
        title.textContent = label + " · ";
        output.replaceChildren(title,value);
        output.dataset.short = selection > 0 ? "# " : browserText("Grösse","Size") + " · ";
        output.title = label + " · " + value;
        output.setAttribute("aria-label",output.title);
        document.getElementById("setup-less").disabled = selection === 1 || selection === -3;
        document.getElementById("setup-more").disabled = selection === missionCount || selection <= -mapLimit;
        if (frontMenu.hidden && gameMenus.hidden && document.activeElement === document.body)
            document.getElementById("setup-value").focus({preventScroll:true});
    }
}

export function beginFrame(menu, mission, options, selection, missionCount, mapLimit) {
    if (!preview) updatePicker(menu,mission,options,selection,missionCount,mapLimit);
    if (legend.hidden === mission) legend.hidden = !mission;
    if (menu !== menuVisible) {
        clearSaveStatus();
        if (menu && menuVisible === false) {
            if (multiplayer?.active) queueMicrotask(multiplayer.finish);
            else {
                recovery.finish();
                queueMicrotask(()=>syncNow());
            }
            queueMicrotask(showFrontMenu);
        } else if (!menu && !multiplayer?.active) recovery.begin();
        menuVisible = menu;
        if (!menu) queueMicrotask(orchardSound);
        window.wimpeltalDiagnostics?.mark(menu ? "menu" : "game");
        stage.parentElement.classList.toggle("menu-active", menu);
        canvas.classList.toggle("main-menu", menu);
        refreshValley?.();
        if (!menu && gameMenus.hidden && frontMenu.hidden) canvas.focus({preventScroll:true});
        resizeRaster();
        gl.clearColor(0, 0, 0, menu ? 0 : 1);
    }
    blaze.begin();
    splendour.begin();
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
}

let dismissLetter;
let letterMarker;
export function markLetter(x, y, width) {
    if (!letterMarker) {
        // Pick the reading position once per letter. Only the marker follows the camera.
        document.querySelector("#letter").classList.toggle("above-event", y > logicalHeight / 2 + 10);
        letterMarker = document.createElement("div");
        letterMarker.className = "letter-marker";
        letterMarker.setAttribute("aria-hidden", "true");
        stage.insertBefore(letterMarker, document.querySelector("#survey-hint"));
    }
    const scale = placeMarker(letterMarker, x, y, "-50%");
    const size = Math.max(36, Math.round(width * scale)) + "px";
    if (letterMarker.style.width !== size) letterMarker.style.width = size;
}

function letterProfile(slot) {
    const profiles = readProfiles(invoker);
    const sender = profiles?.rivals.find(r => r.slot === slot && !r.human);
    if (!sender) return;
    const panel = document.createElement("dialog");
    panel.className = "game-menu letter-profile";
    panel.setAttribute("aria-label", sender.name);
    const header = document.createElement("header");
    const close = document.createElement("button");
    close.className = "hub-close";
    close.textContent = "×";
    close.setAttribute("aria-label", browserText("Schliessen","Close"));
    const leave = () => panel.close();
    close.onclick = leave;
    header.append(backButton(leave), close);
    const detail = document.createElement("section");
    detail.className = "realm-profile";
    renderRival(detail, worldSheets, sender, profiles.victory);
    panel.append(header, detail);
    stage.append(panel);
    panel.showModal();
    return panel;
}

export function showLetter(message, kind, portrait = -1, color = "", name = "", cargo = [], senderSlot = -1) {
    letterMarker?.remove();
    letterMarker = null;
    dismissLetter?.();
    dismissLetter = undefined;
    const letter = document.querySelector("#letter");
    letter.onclick = event => {
        if (letterMarker && !event.target.closest("button")) invoker("HudAction","locate-letter");
    };
    letter.classList.remove("above-event");
    letter.classList.toggle("emergency", kind === "EmergencyActive" || kind === "MissionReminder");
    letter.classList.toggle("mission-reminder", kind === "MissionReminder");
    letter.hidden = !message;
    if (!message) return;
    multiplayer?.readLetter();
    const resource = {FoundGold:13, FoundCoal:12, FoundIron:10, FoundStone:9, EmergencyActive:7, EmergencyNeutral:7}[kind];
    let picture = resource ? sprite(worldSheets,9,resource) : sprite(worldSheets,7,
        ["UnderAttack","UnderSiege","TribockUnderAttack","LoseFight","WinFight","KnightOccupied"].includes(kind) ? 4 : 0);
    const rival = kind === "RivalLetter";
    let profile;
    if (portrait >= 0 && (rival || kind === "LoseFight" || kind === "WinFight")) {
        const clickable = rival && senderSlot >= 0;
        const medal = document.createElement(clickable ? "button" : "span");
        medal.className = "letter-winner";
        medal.style.setProperty("--team", color);
        if (clickable) {
            medal.setAttribute("aria-haspopup", "dialog");
            medal.onclick = event => {
                if (profile) return;
                profile = letterProfile(senderSlot);
                if (!profile) return;
                hold();
                profile.onclose = () => {
                    profile.remove();
                    profile = null;
                    (event.detail ? canvas : medal).focus({preventScroll:true});
                    hold();
                };
            };
        } else medal.setAttribute("role", "img");
        medal.setAttribute("aria-label", rival ? name : multiplayerName(portrait) || name);
        medal.title = medal.getAttribute("aria-label");
        medal.append(playerPortrait(worldSheets, portrait));
        if (!rival) medal.append(picture);
        picture = medal;
    }
    const body = document.createElement("p");
    if (rival) {
        const sender = document.createElement("strong");
        sender.textContent = name;
        body.append(sender, document.createElement("br"), message);
    } else if ((kind === "EmergencyActive" || kind === "MissionReminder") && message.includes("\n")) {
        const title = document.createElement("strong");
        const split = message.indexOf("\n");
        title.textContent = message.slice(0,split);
        body.append(title,message.slice(split + 1));
    } else body.textContent = message;
    const lesson = kind === "MissionLesson";
    letter.classList.toggle("mission-lesson", lesson);
    if (lesson) {
        const title = document.createElement("strong");
        title.textContent = message;
        const text = document.createElement("div");
        text.className = "lesson-text";
        text.append(title,missionLessons(cargo[0],worldSheets,!!cargo[1]));
        letter.replaceChildren(text);
    }
    if (kind === "ShipLost") picture = seaIcon("lost");
    if (kind === "ShipLaunched") picture = sprite(worldSheets,26,2);
    if (kind === "ShipEquipped") picture = seaIcon("found");
    if (kind === "NewHarbour") picture = sprite(worldSheets,...types.Harbour.slice(0,2));
    if (kind === "TradeArrival" || kind === "TradeLost" || kind === "SeaGift") {
        picture = kind === "SeaGift" ? sprite(worldSheets,26,2) : sprite(worldSheets,...types.Merchant.slice(0,2));
        const items = document.createElement("span");
        items.className = "letter-goods";
        const counts = new Map();
        for (const id of cargo) counts.set(id,(counts.get(id) || 0) + 1);
        for (const [id,count] of counts) {
            const item = document.createElement("span");
            item.title = browserText(...goods[id]);
            item.setAttribute("role","img");
            item.setAttribute("aria-label",count + " " + item.title);
            item.append(goodIcon(worldSheets,id),String(count));
            items.append(item);
        }
        body.append(items);
    }
    const close = document.createElement("button");
    close.textContent = "×";
    // The name says what it does; the Tab shortcut only where a keyboard exists (A9).
    close.setAttribute("aria-label", browserText("Schliessen","Close"));
    close.title = close.getAttribute("aria-label") + (hasKeyboardHints() ? " · Tab" : "");
    close.onclick = () => { invoker("HudAction","read"); canvas.focus({preventScroll:true}); };
    if (lesson) letter.append(close);
    else letter.replaceChildren(picture,body,close);
    letter.scrollTop = 0;
    // An explanation stays until it is closed.
    if (lesson) return;

    // Read in real time even when the simulation is paused or accelerated.
    const words = message.trim().split(/\s+/u).length;
    const readingTime = Math.max(kind.startsWith("Trade") || kind === "SeaGift" ? 5000 : 3600, 1300 + Math.max(words * 320, message.length * 48));
    const fade = letter.animate([{opacity:1},{opacity:0}], {
        delay:readingTime, duration:matchMedia("(prefers-reduced-motion: reduce)").matches ? 0 : 360, fill:"forwards"
    });
    const listeners = new AbortController();
    const options = {signal:listeners.signal};
    const hold = () => {
        if (profile || document.hidden || letter.matches(":focus-within") ||
            (matchMedia("(hover:hover)").matches && letter.matches(":hover"))) {
            fade.pause();
            fade.currentTime = Math.min(fade.currentTime ?? 0, readingTime - 1200);
        } else if (fade.playState === "paused") fade.play();
    };
    for (const name of ["pointerenter","pointerleave","focusin","focusout"])
        letter.addEventListener(name, hold, options);
    document.addEventListener("visibilitychange",hold,options);
    dismissLetter = () => {
        listeners.abort();
        if (profile) {
            profile.onclose = null;
            profile.remove();
        }
        fade.onfinish = null;
        fade.cancel();
    };
    fade.onfinish = () => {
        if (!listeners.signal.aborted && fade.playState === "finished") invoker("HudAction","read");
    };
    hold();
}

function visibleMenuControls() {
    return [...gameMenus.querySelectorAll(".game-menu:not([hidden]) :is(button:enabled, input:enabled, select:enabled, details > summary, [data-knight], .bow-roster [data-tip], .tavern-guests [data-tip])")]
        .filter(control => {
            // Chromium can report layout boxes for controls inside closed details.
            const container = control.matches("summary") ? control.parentElement : control;
            return !control.closest("[inert]") && !container.parentElement.closest("details:not([open])") &&
                control.getClientRects().length > 0;
        });
}

// Decision dialogs (demolition, end of game) take exactly one choice. The
// engine may act synchronously (a new game starts) while the dialog is still
// on screen; disabled buttons never receive the second tap a browser queued
// behind the first. The buttons come back only if the engine refused the
// choice, or as a safety net if the dialog is still open a second later.
function takeChoice(dialog) {
    if (dialog.dataset.choice === "taken") return false;
    dialog.dataset.choice = "taken";
    for (const button of dialog.querySelectorAll("footer button")) button.disabled = true;
    clearTimeout(dialog.choiceTimer);
    dialog.choiceTimer = setTimeout(() => {
        if (dialog.isConnected && !dialog.hidden && !gameMenus.hidden) releaseChoice(dialog);
    }, 1000);
    return true;
}
function releaseChoice(dialog, focus) {
    clearTimeout(dialog.choiceTimer);
    delete dialog.dataset.choice;
    for (const button of dialog.querySelectorAll("footer button")) button.disabled = false;
    if (focus?.isConnected && document.activeElement === document.body) focus.focus({preventScroll:true});
}

// Demolition question and end-of-game result: one decision dialog.
function showDecision(menu, demolitionType, flagEffect) {
    const end = menu === "result";
    const dialog = gameMenus.querySelector("[data-hub=" + menu + "]") ?? document.createElement("section");
    dialog.className = "game-menu decision";
    dialog.dataset.hub = menu;
    // A rebuilt dialog offers its choices again.
    clearTimeout(dialog.choiceTimer);
    delete dialog.dataset.choice;
    dialog.setAttribute("role","alertdialog");
    const [winner, player, tutorial] = end ? invoker("DistributionValues", menu) : [];
    const t = localText;
    const heading = document.createElement("h2");
    const question = {
        Remove: ["Gebäude und Fahne entfernen?", "Remove building and flag?", "Rimuovere edificio e bandiera?", "Retirer le bâtiment et le drapeau ?", "¿Quitar el edificio y la bandera?", "Gebouw en vlag verwijderen?"]
    }[flagEffect === "Merge" ? "Remove" : flagEffect];
    heading.textContent = !end ? question ? t(...question) : t("Gebäude abreissen?", "Demolish building?", "Demolire l’edificio?", "Démolir le bâtiment ?", "¿Demoler el edificio?", "Gebouw slopen?")
        : tutorial ? t("Tutorial abgeschlossen","Tutorial complete","Tutorial completato","Tutoriel terminé","Tutorial completado","Uitleg voltooid")
        : winner === player ? t("Sieg","Victory","Vittoria","Victoire","Victoria","Overwinning")
        : t("Niederlage","Defeat","Sconfitta","Défaite","Derrota","Nederlaag");
    dialog.setAttribute("aria-label",heading.textContent);
    const footer = document.createElement("footer");
    const add = (caption, action) => {
        const b = document.createElement("button");
        b.dataset.action = action;
        b.textContent = caption;
        footer.append(b);
    };
    if (!end) add(browserText("Abbrechen","Cancel"), "CloseBox");
    add(end ? browserText("Hauptmenü","Main menu") : browserText("Abreissen","Demolish"), end ? "QuitConfirm" : "Demolish");
    const subject = !end && buildingInfo(demolitionType);
    if (subject) {
        const [sheet, cell, de, en] = subject;
        const name = document.createElement("strong");
        name.textContent = browserText(de, en);
        dialog.replaceChildren(sprite(worldSheets,sheet,cell), name, heading, footer);
    } else if (end) {
        // Result page (result.js): facts, record and the next step.
        dialog.classList.toggle("result-page", true);
        // The resume session of the game that just ended. Only this one
        // may be finished from this page, never the next game's.
        const ending = recovery.current;
        fillResult(dialog, heading, sprite(worldSheets,7,4), {invoker, sheets: worldSheets, campaignLength, playVictory, weak: budget.weak,
            restart: choice => {
                if (dialog.getAttribute("aria-busy") === "true") return;
                // One choice per page: the engine starts the next game
                // synchronously while this dialog is still on screen, so a
                // queued second tap must find every button disabled.
                if (!takeChoice(dialog)) return;
                let taken = false;
                try {
                    taken = !!invoker("ResultChoice", choice);
                    // Like "Main menu" then "Start": the resume slot of the
                    // finished game goes, the new game gets its own.
                    if (taken && choice !== "continue") {
                        recovery.finish(ending);
                        recovery.begin();
                    }
                } finally { if (!taken) releaseChoice(dialog); }
            }});
    } else if (demolitionType === wagonSite) {
        const name = document.createElement("strong"), picture = siegePicture();
        name.textContent = siegeName();
        picture.classList.add("decision-siege");
        dialog.replaceChildren(picture, name, heading, footer);
    } else dialog.replaceChildren(sprite(worldSheets,5,2), heading, footer);
    gameMenus.append(dialog);
}

// Show the panel of `menu` (none: close) and move the focus into it.
let hubOrigin;
function revealGameMenu(menu) {
    const hadFocus = gameMenus.contains(document.activeElement);
    canvas.inert = Boolean(menu) || !frontMenu.hidden;
    gameMenus.hidden = !menu;
    stage.classList.toggle("dialog-open", !!menu);
    for (const panel of gameMenus.children) panel.hidden = panel.dataset.hub !== menu;
    queueMicrotask(() => {
        if (!frontMenu.hidden) return;
        if (!menu) {
            hubOrigin = null;
            if (returnToFront) {
                returnToFront = false;
                showFrontMenu();
                return;
            }
            if (hadFocus || document.activeElement === document.body) canvas.focus({preventScroll: true});
            return;
        }
        const controls = visibleMenuControls();
        if (controls.includes(document.activeElement)) return;
        if (menu === "statistics" && controls.includes(hubOrigin)) {
            focusWithoutHint(hubOrigin);
            return;
        }
        // On touch a text field waits for the finger: its focus calls for the soft keyboard.
        const field = matchMedia("(pointer:coarse)").matches ? "input[type=range],input[type=checkbox],input[type=radio]" : "input";
        const target = controls.find(el => el.matches(".hub-cards button, " + field + ", [aria-pressed=true], .build-grid button, footer button"));
        (target || controls[0])?.focus({preventScroll: true});
    });
}

export function showGameMenu(menu, team, demolitionType, flagEffect) {
    worldSheets[14].team = worldSheets[15].team = team;
    prepareSaves(menu, gameMenus, browserText, invoker, invoke, () => { returnToFront = false; }, () => saveFailure(browserText, protectedSlot));
    if (menu === "demolish" || menu === "result") {
        showDecision(menu, demolitionType, flagEffect);
    }
    if (menu === "statistics") installChronicle(gameMenus, worldSheets, invoker);
    prepareWorkplace(menu, gameMenus, worldSheets, browserText, invoker);
    if (menu === "workplace" && gameMenus.querySelector("[data-hub=workplace] .trade"))
        drawCaravans.prepare(budget.quality === 0);
    prepareOptions(menu, gameMenus, browserText, invoker, fullscreen, menuVisible, budget, applyQuality, profileOpen ? worldSheets : null, signInNotice, multiplayer?.profileFriends);
    if (menu==="options") signInNotice=undefined;
    if (menu === "quit") {
        gameMenus.querySelector("[data-hub=quit] [role=alert]").hidden = true;
        gameMenus.querySelector("[data-hub=quit] .slot-cleanup")?.remove();
    }
    if (menu === "local-stocks") prepareStocks(gameMenus, worldSheets, browserText, invoker);
    prepareSite(menu, gameMenus, worldSheets, browserText, invoker);
    if (menu === "people") prepareWorkforce(menu, gameMenus, worldSheets, browserText);
    if (menu === "construction") prepareConstruction(gameMenus, worldSheets, browserText, invoker);
    if (menu === "knights") watchDrum();
    prepareKnights(menu, gameMenus, browserText, invoker, worldSheets, watchDrum);
    prepareDistribution(menu, gameMenus, worldSheets, browserText, invoker);
    if (demolitionType && ["workplace", "defenders", "local-stocks", "flag"].includes(menu)) {
        const panel = gameMenus.querySelector('[data-hub="' + menu + '"]');
        const request = document.createElement("button");
        request.dataset.action = "RequestDemolition";
        request.append(sprite(worldSheets,7,6), browserText("Abreissen","Demolish"));
        panel.append(request);
    }
    if (menu && menu !== "options" && !menuVisible) installBack(gameMenus.querySelector('[data-hub="'+menu+'"]'), menu, invoker);
    prepareReport(menu,gameMenus,worldSheets,invoker);
    revealGameMenu(menu);
}

export function drawSmoke(id, count, bytes) {
    // Keep depth testing against the world, but do not occlude anything
    // with translucent flames, fading walls or smoke.
    gl.depthMask(false);
    try {
        if (blaze.draw(id, count, bytes)) return;
        draw(id, count, logicalHeight, 0, bytes);
        splendour.glow(count);
    }
    finally { gl.depthMask(true); }
}

export function drawShadows(id, count, layer, buildings, bytes) {
    // All casters share a ground depth between roads and sprites. A strict
    // comparison prevents overlapping parts from multiplying their darkness.
    gl.depthFunc(gl.LESS);
    const soft = splendour.castStart();
    try { draw(id, count, logicalHeight, -layer, bytes, buildings ? 6 : 4); }
    finally { gl.depthFunc(gl.LEQUAL); }
    if (soft) splendour.castEnd(bytes.length > 128 * 1024 ? streamBatch.vao : residentBatches.get(-layer).vao,
        count, buildings ? 2 : layer === 16 ? 1 : 0);
}

// A managed MemoryView is valid only during this call. Reuse one staging
// array for all layers, and send typed JS batches directly to WebGL.
let upload = new Uint8Array(0), uploadWords;
function stageBytes(bytes) {
    const length = bytes.length;
    if (upload.length < length) {
        upload = new Uint8Array(2 ** Math.ceil(Math.log2(length)));
        uploadWords = new Uint32Array(upload.buffer);
    }
    bytes.copyTo(upload);
    return upload;
}
function updateBatch(bytes, usage) {
    if (ArrayBuffer.isView(bytes)) {
        gl.bufferData(gl.ARRAY_BUFFER, bytes, usage);
    } else {
        gl.bufferData(gl.ARRAY_BUFFER, stageBytes(bytes), usage, 0, bytes.length);
    }
}
export function uploadGround(bytes) {
    gl.bindBuffer(gl.ARRAY_BUFFER, groundBatch.buffer);
    updateBatch(bytes, gl.STATIC_DRAW);
    gl.bindBuffer(gl.ARRAY_BUFFER, streamBatch.buffer);
    splendour.groundChanged();
}
export function drawGround(id, count, panX, panY) {
    bindAtlas(groundAtlas = id);
    if (splendour.ground(count, panX, panY)) return;
    gl.uniform2f(groundPan, panX, panY);
    gl.bindVertexArray(groundBatch.vao);
    gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, count);
    gl.uniform2f(groundPan, 0, 0);
    gl.bindVertexArray(streamBatch.vao);
}
// One bounded slot per layer and pass. Compare the entire instance stream
// (including fractional coordinates, colour and animation frames) bit for bit.
// No references to borrowed WASM memory survive the call.
function bindInstances(layer, bytes) {
    if (!layer || !bytes.length || bytes.length > 128 * 1024) {
        updateBatch(bytes, gl.STREAM_DRAW);
        return false;
    }
    let batch = residentBatches.get(layer);
    if (!batch) {
        batch = createBatch();
        residentBatches.set(layer, batch);
    } else {
        gl.bindVertexArray(batch.vao);
    }
    const data = stageBytes(bytes);
    const words = uploadWords, length = bytes.length / 4;
    if (batch.length === length) {
        let i = 0;
        while (i < length && words[i] === batch.previous[i]) ++i;
        if (i === length) return true;
    }
    if (!batch.previous || batch.previous.length < length)
        batch.previous = new Uint32Array(2 ** Math.ceil(Math.log2(length)));
    batch.previous.set(words.subarray(0,length));
    batch.length = length;
    gl.bindBuffer(gl.ARRAY_BUFFER, batch.buffer);
    gl.bufferData(gl.ARRAY_BUFFER, data, gl.DYNAMIC_DRAW, 0, bytes.length);
    gl.bindBuffer(gl.ARRAY_BUFFER, streamBatch.buffer);
    return true;
}
export function draw(id, count, clipBottom, layer, bytes, vertices = 4) {
    if (layer === 2 && splendour.banks()) return; // Layer.Waves
    if (layer >= 0) splendour.flush();
    if (layer >= 64) splendour.finish(); // Layer.Builds and the interface
    bindAtlas(id);
    const figures = layer === 16 && budget.quality < 2; // Layer.Serfs
    if (figures) gl.uniform1i(crispWorkers, 1);
    const resident = bindInstances(layer, bytes);
    if (clipBottom < logicalHeight && raster) {
        gl.enable(gl.SCISSOR_TEST);
        const clip = Math.max(0, Math.round(clipBottom * raster.fullHeight / logicalHeight) - raster.top);
        gl.scissor(0, canvas.height - clip, canvas.width, clip);
    }
    gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, vertices, count);
    if (figures) gl.uniform1i(crispWorkers, 0);
    if (resident) gl.bindVertexArray(streamBatch.vao);
    if (clipBottom < logicalHeight) gl.disable(gl.SCISSOR_TEST);
}

function installProfileOptions() {
    const keys = ["music","sfx","sfxVolume","messages","fastBuilding",null,"pathwayScrolling","invertScrolling","musicVolume"];
    const temporaryLanguage = new URL(location.href).searchParams.has("lang");
    let enterFullscreen = false;
    // Old local-only preferences belong to the original profile. A new
    // profile on a shared computer must not inherit the previous player's.
    const initial = profileSettings();
    if (profileKey("x")==="x") {
        const legacy = {};
        try {
            for (const [setting,key] of Object.entries({music:"music",sfx:"sound",graphics:"graphics",language:"language",
                musicVolume:"musicVolume",sfxVolume:"effectsVolume"})) {
                if (setting in initial) continue;
                const value = readPreference(key);
                if (value == null) continue;
                legacy[setting] = setting.endsWith("Volume") ? Math.round(Number(value)*100) :
                    setting==="music" || setting==="sfx" ? value==="on" : value;
            }
        } catch {}
        chooseSettings(legacy);
    }
    function restore() {
        const data = profileSettings();
        if (data.graphics && data.graphics !== budget.preference) {
            budget.choose(data.graphics);
            applyQuality();
        }
        const requested = !temporaryLanguage && data.language;
        withLanguage(requested || languagePreference(), () => {
            const language = requested ? chooseLanguage(requested) : languagePreference();
            invoker("ApplyProfileOptions",keys.map(k=>k && k in data ? Number(data[k]) : -1),language);
        });
        enterFullscreen = data.fullscreen === true && !expanded();
        if (data.fullscreen === false && expanded()) void setExpanded(false);
    }
    restore();
    window.addEventListener("wimpeltal-settings-updated",restore);
    // Native fullscreen requires a real gesture. Never take it on a timer.
    frontMenu.addEventListener("click",event=>{
        if (enterFullscreen && event.isTrusted && event.target.closest("[data-menu=new],[data-menu=resume],[data-menu=tutorial],[data-menu=missions],#mp-open")) {
            enterFullscreen = false;
            void setExpanded(true);
        }
    },true);
    document.addEventListener("wimpeltal-screen",()=>{
        enterFullscreen = false;
        chooseSettings({fullscreen:expanded()});
    });
}
export function fullscreen(enabled) {
    void setExpanded(enabled);
}

function worldScale(box) {
    const fit = getComputedStyle(canvas).objectFit === "cover"
        ? Math.max : Math.min;
    return fit(box.width / logicalWidth, box.height / logicalHeight);
}

const mapOverlays = "#game-hud, .hud-playback, #minimap, #mail-dock, #letter, #mp-dock";

// One layout read per territory check, never one interop call per tile.
// Exclude the return button itself so it cannot sustain its own visibility.
export function mapOccluders() {
    const box = canvas.getBoundingClientRect(), scale = worldScale(box);
    if (!scale) return [];
    const x = px => (px - box.left - box.width / 2) / scale + logicalWidth / 2;
    const y = py => (py - box.top - box.height / 2) / scale + logicalHeight / 2;
    const rectangles = [];
    // Desktop fullscreen also uses object-fit:cover, but keeps a full-size
    // framebuffer. Exclude its hidden rows or columns just like the phone crop.
    if (x(box.left) > 0) rectangles.push(0,0,x(box.left),logicalHeight,x(box.right),0,logicalWidth,logicalHeight);
    if (y(box.top) > 0) rectangles.push(0,0,logicalWidth,y(box.top),0,y(box.bottom),logicalWidth,logicalHeight);
    for (const node of document.querySelectorAll(mapOverlays)) {
        if (node.hidden) continue;
        const r = node.getBoundingClientRect();
        if (r.width && r.height) rectangles.push(x(r.left), y(r.top), x(r.right), y(r.bottom));
    }
    return rectangles;
}

// The phone shows only the centre crop of the logical map. Test the
// event against that crop and the actual HUD, including the open minimap.
export function isMapPointVisible(x, y) {
    const box = canvas.getBoundingClientRect();
    const scale = worldScale(box);
    const px = box.left + box.width / 2 + (x - logicalWidth / 2) * scale;
    const py = box.top + box.height / 2 + (y - logicalHeight / 2) * scale;
    if (px < box.left || px >= box.right || py < box.top || py >= box.bottom ||
        px < 0 || px >= innerWidth || py < 0 || py >= innerHeight) return false;
    return !Array.from(document.querySelectorAll(mapOverlays + ", #castle-return")).some(node => {
        if (node.hidden) return false;
        const r = node.getBoundingClientRect();
        return px >= r.left && px < r.right && py >= r.top && py < r.bottom;
    });
}

function applyQuality() {
    refreshValley?.();
    worldSheets.iconSize = [96, 144, 192][budget.quality];
    syncGraphicsIndicator(budget);
    splendour.dispose();
    gl.uniform1i(reducedUniform, +(budget.quality === 0));
    resizeRaster();
}

let markerView;
function resizeRaster() {
    if (!logicalWidth || canvas.hidden) return;
    still?.wake();
    const box = canvas.getBoundingClientRect();
    const cssScale = worldScale(box);
    markerView = {box,scale:cssScale};
    stage.style.setProperty("--ui-unit", (cssScale * logicalWidth / 960) + "px");
    if (!box.width || !box.height) return;
    raster = rasterSize(logicalWidth, logicalHeight, box, cssScale, devicePixelRatio,
        bufferLimit / logicalWidth, budget.mobile, budget.quality, getComputedStyle(canvas).objectFit === "cover");
    if (canvas.width !== raster.width) canvas.width = raster.width;
    if (canvas.height !== raster.height) canvas.height = raster.height;
    gl.viewport(-raster.left, -raster.top, raster.fullWidth, raster.fullHeight);
}

export function finishWorkerArt() {
    retainWorkerArt(worldSheets);
    keepSettlers(worldSheets);
    retainSiegePeople(worldSheets);
    siegeMaterials(worldSheets[9]);
    // Body poses are baked and watch posts reuse the retained standing figures.
    for (const index of [11, 19]) {
        worldSheets[index]?.image.removeAttribute?.("src");
        worldSheets[index] = null;
    }
    spriteCanvas.width = spriteCanvas.height = 0;
    window.wimpeltalDiagnostics?.mark("textures");
}

export function ready(width, height, version) {
    // Even an entirely cached game can finish before the mill.
    window.wimpeltalIntro.then(() => finishStartup(width, height, version)).catch(fail);
}

function finishStartup(width, height, version) {
    if (graphicsFailed || gl.isContextLost()) return stopGraphics();
    if (bootFailed()) return;
    upload = new Uint8Array(0);
    uploadWords = undefined;
    spriteCanvas.width = spriteCanvas.height = 0;
    // The world and scaffold atlases now own the full building paintings.
    for (const sheet of worldSheets.slice(0,3)) {
        if (sheet?.icons) sheet.image.width = sheet.image.height = 0;
    }
    logicalWidth = width;
    logicalHeight = height;
    canvas.hidden = false;
    resizeRaster();
    gl.uniform2f(resolution, width, height);
    document.querySelector("#version").textContent = version;
    running = true;
    try { renderFrame(); }
    catch { return; }
    if (running && !graphicsFailed && !gl.isContextLost()) {
        const early = stage.classList.contains("preparing-world");
        if (preview) {
            if (!invoker("AdoptSetup")) throw new Error("Cannot restore game selection");
            preview = 0;
            canvas.inert = false;
            scheduleFrame();
        } else if (!early) showFrontMenu();
        document.querySelector("#setup").hidden = true;
        stage.classList.remove("preparing-world");
        performance.mark("wimpeltal-world");
        worldReady(true);
        window.wimpeltalDiagnostics?.trace("ready");
        window.dispatchEvent(new Event("wimpeltal-ready"));
        wakeMenuAudio();
        installProfileOptions();
        refreshValley = menuValley(stage,()=>running && menuVisible && budget.quality>0 && !appAtRest());
        multiplayer = installMultiplayer({
            sheets:worldSheets,invoke:invoker,version,notifyChat,
            limitedDevice:()=>budget.weak || budget.mobile && navigator.hardwareConcurrency <= 4,
            profile:()=>frontMenu.querySelector("[data-menu=profile]").click(),
            enter() {
                setupPicker.hidden = true;
                returnToFront = false;
                showCanvas();
            },
            exit() {
                revealGameMenu(null);
                renderFrame();
                showFrontMenu();
            }
        });
        initSync((name,bytes,time)=>{
            if (time !== undefined) syncTime(name,bytes ? time : 0);
            legacySlots.delete(name);
            if (bytes) startupSlots[name]=bytes;
            try {
                if (!invoker("RefreshSyncedSave",name,!bytes)) return false;
                existingSaves=invoker("SaveNames").length>0;
                gameMenus.querySelector(".save-slots:not([hidden])")?.refreshSlots?.();
            } finally { delete startupSlots[name]; }
        }, ()=>menuVisible && !engineStopped && !appAtRest() &&
            !gameMenus.querySelector(".save-slots:not([hidden]) .slot-confirm:not([hidden])"), legacySlots, recovery);
        if (location.hash.startsWith("#wimpeltal-sso=")) {
            frontMenu.setAttribute("aria-busy","true");
            finishSignIn().then(result=>{
                frontMenu.removeAttribute("aria-busy");
                if (!frontMenu.hidden) {
                    signInNotice = result;
                    frontMenu.querySelector("[data-menu=profile]").click();
                }
            }).catch(()=>frontMenu.removeAttribute("aria-busy"));
        }
    } else if (running) stopGraphics();
}

let frameScheduled = false, frameTimer = 0;
function scheduleFrame() {
    if (running && frontMenu.hidden && !document.hidden && !frameScheduled) {
        frameScheduled = true;
        if (still.asleep) frameTimer = setTimeout(nextFrame, stillInterval);
        else nextFrame();
    }
}
function nextFrame() {
    frameTimer = 0;
    requestAnimationFrame(frame);
}
// The still picture may have changed: look now, not a moment later.
function resumeFrames() {
    if (!frameTimer) return;
    clearTimeout(frameTimer);
    nextFrame();
}

function renderFrame() {
    const paused = invoker("Frame", budget.quality, budget.weak, raster?.cropX ?? 0, raster?.cropY ?? 0);
    splendour.finish();
    return paused;
}

function suspendAudio() {
    orchardSound();
    music.pause();
    if (audio && audio.state !== "closed") audio.suspend().catch(() => {});
}

document.addEventListener("visibilitychange", () => {
    if (document.hidden) suspendAudio();
    else if (menuVisible === false && audioConnected) resumeAudio();
    else wakeMenuAudio();
    budget?.reset();
    still?.wake();
    scheduleFrame();
});

keepPageScale();
keepScreenOn(() => running && frontMenu.hidden ||
    !!document.getElementById("mp-lobby")?.getClientRects().length);

function frame(now) {
    frameScheduled = false;
    if (!running || !frontMenu.hidden || document.hidden) return;
    if (multiplayer?.active) multiplayer.pump(now);
    else recovery.tick(now);
    if (multiplayer?.loading) {
        // The map is covered. Spend the whole frame on the replay.
        budget.reset();
        return scheduleFrame();
    }
    if (budget.due(now, menuVisible)) {
        const quality = budget.quality;
        budget.observe(now, !menuVisible && !still.paused);
        if (quality !== budget.quality) applyQuality();
        const diagnostics = window.wimpeltalDiagnostics;
        const started = performance.now();
        still.begin();
        try { still.end(now, renderFrame() && !multiplayer?.active); }
        catch (error) {
            // callEngine has stopped the game. Never leave a half drawn
            // loop running, even if a failure escaped the classification.
            if (running) fail(error);
            return;
        }
        const cost = performance.now() - started;
        splendour.spent(cost);
        const fast = !menuVisible && document.querySelector('[data-hud="fast"]')?.getAttribute("aria-pressed") === "true";
        budget.frameCost(now, cost, fast);
        diagnostics?.frame(now, cost, budget.quality, fast);
    }
    scheduleFrame();
}

function refreshPortrait() {
    frontMenu.querySelector("[data-menu=profile] i").replaceChildren(playerPortrait(worldSheets,11));
}
window.addEventListener("wimpeltal-profile-updated",()=>{ if (!frontMenu.hidden && running) refreshPortrait(); });
function showCanvas() {
    resumeAudio();
    frontMenu.hidden = true;
    orchardSound();
    stage.classList.remove("showing-front");
    canvas.inert = false;
    canvas.focus({preventScroll:true});
    resizeRaster();
    scheduleFrame();
}
function showFrontMenu() {
    pickerSession++;
    if (preview) {
        invoker("PrepareSetup","close",0);
        preview = 0;
        lastSelection = null;
        stage.classList.remove("setup-dialog");
        setupPicker.hidden = true;
    }
    profileOpen = false;
    refreshPortrait();
    frontMenu.hidden = false;
    canvas.inert = true;
    stage.classList.add("showing-front");
    wakeMenuAudio();
    focusWithoutHint(frontMenu.querySelector("button:not([hidden])"));
}

export function fail(message) {
    // An upload can fail synchronously before the browser dispatches contextlost.
    if (!graphicsFailed && gl?.isContextLost()) return stopGraphics();
    if (bootFailed()) return;
    engineStopped = true;
    // Open panels (knights, post, site, workplace) refresh from timers;
    // stop them as closing the menu does, so none calls the stopped engine.
    prepareKnights(null);
    prepareSite(null);
    prepareWorkplace(null);
    recovery.halt();
    window.dispatchEvent(new Event("wimpeltal-boot-error"));
    running = false;
    refreshValley?.();
    window.wimpeltalDiagnostics?.fail(message, "engine");
    if (typeof message !== "string") message = String(message?.message ?? message);
    if (/texture allocation failed/.test(message) && window.wimpeltalRetryGraphics?.()) return;
    suspendAudio();
    frontMenu.hidden = true;
    gameMenus.hidden = true;
    stage.classList.remove("showing-front");
    const setup = document.querySelector("#setup");
    setup.classList.add("failed");
    setup.hidden = false;
    console.error(message);
    document.getElementById("save-read-error").hidden = true;
    const warning = document.querySelector("#startup-error");
    warning.hidden = false;
    status.hidden = true;
    if (menuVisible === false) {
        warning.querySelector("[role=alert]").textContent = browserText(
            "Die Partie wurde durch einen Fehler unterbrochen.", "An error interrupted the game.");
        if (window.wimpeltalDiagnostics) document.getElementById("boot-log").hidden = false;
    }
    if (/texture allocation failed/.test(message))
        warning.querySelector("[role=alert]").textContent = menuVisible === false ? browserText(
            "Der Grafikspeicher ist voll. Lade die Seite neu. Im Hauptmenü setzt „Fortsetzen“ beim letzten automatischen Spielstand fort.",
            "The graphics memory is full. Reload the page. In the main menu, Resume game continues from the last automatic save.")
            : browserText("Der Grafikspeicher ist voll. Lade die Seite neu.",
            "The graphics memory is full. Reload the page.");
    else if (/WebGL 2|Grafikkontext|Graphics rendering/.test(message))
        warning.querySelector("[role=alert]").textContent = message;
    else if (menuVisible === false) warning.querySelector("[role=alert]").textContent += " " + browserText(
        "Lade die Seite neu. Im Hauptmenü setzt „Fortsetzen“ beim letzten automatischen Spielstand fort.",
        "Reload the page. In the main menu, Resume game continues from the last automatic save.");
}

function bootFailed() {
    return document.getElementById("setup").classList.contains("failed");
}

// Main menu after saving: the quit dialog's save button.
function installQuitSave() {
    const quit = gameMenus.querySelector("[data-hub=quit]");
    document.querySelector("#save-leave").onclick = async () => {
        if (quit.hasAttribute("aria-busy")) return;
        const warning = quit.querySelector("[role=alert]");
        warning.hidden = true;
        quit.setAttribute("aria-busy","true");
        try { warning.hidden = await invoke("SaveBeforeLeaving"); }
        catch { warning.hidden = false; }
        finally {
            quit.removeAttribute("aria-busy");
            if (!warning.hidden) warning.textContent = saveFailure(browserText, protectedSlot);
            offerCleanup(quit, warning.hidden ? null : invoker);
        }
    };
}

// The production guide tile of the settlement menu.
function installGuideLink() {
    const guide = gameMenus.querySelector("[data-hub=statistics] .guide-link");
    const labelGuide = () => { guide.querySelector("span").textContent = guide.title = guideTitle(); };
    labelGuide();
    document.addEventListener("wimpeltal-language", labelGuide);
    guide.onclick = () => {
        guide.focus({preventScroll:true});
        const realm = invoker("RivalProfiles");
        showGuide(worldSheets, null, realm?.mission, false, !!realm?.sea);
    };
}

// Clicks and keys in the game menus, including Tab and Escape.
function installGameMenuInput() {
    gameMenus.addEventListener("click", event => {
        // Wait for lazy contents (e.g. the chronicle). Restoring open
        // sections during a menu refresh must not move the player's view.
        const section = event.target.closest("details > summary")?.parentElement;
        if (section && !section.open) {
            section.addEventListener("toggle", () => {
                if (section.open && section.isConnected) revealMenuSection(section);
            }, {once:true});
        }
        if (gameMenus.querySelector('[aria-busy=true]')) return;
        const button = event.target.closest("button[data-action]");
        if (button) {
            if (button.closest("[data-hub=statistics] .hub-cards")) hubOrigin = button;
            if (multiplayer?.active && button.dataset.action==="ShowSave") {
                invoker("ChooseGameMenu","CloseBox");
                multiplayer.save();
                return;
            }
            if (multiplayer?.active && button.dataset.action==="QuitConfirm" && button.closest("[data-hub=result]")) {
                // A defeated player can keep watching while the other realms play on.
                if (button.closest('[data-result="watch"]')) multiplayer.quit();
                else multiplayer.finish();
                return;
            }
            if (multiplayer?.active && ["ShowQuit","QuitConfirm"].includes(button.dataset.action)) {
                invoker("ChooseGameMenu","CloseBox");
                multiplayer.quit();
                return;
            }
            // Demolition and end-of-game dialogs: one choice per dialog.
            const decision = button.closest(".game-menu.decision");
            if (decision && !takeChoice(decision)) return;
            let taken = false;
            try { taken = !!invoker("ChooseGameMenu", button.dataset.action); }
            finally { if (decision && !taken) releaseChoice(decision, button); }
        }
        else if (event.target === gameMenus) invoker("ChooseGameMenu", "CloseBox");
    });
    // Handle the active dialog before the canvas can start a held-Tab
    // shortcut. Roster edits and live refreshes may have moved focus to body.
    document.addEventListener("keydown", event => {
        if (event.key !== "Tab" || event.shiftKey || event.altKey || event.ctrlKey ||
            event.metaKey || event.isComposing || event.defaultPrevented) return;
        if (document.querySelector("#direct-overlay[open]")) return;
        const profile = document.querySelector(".letter-profile[open]");
        if (profile) {
            event.preventDefault();
            event.stopPropagation();
            if (!event.repeat) profile.close();
            return;
        }
        const guideClose = document.querySelector("#production-guide header button");
        const setupOpen = !setupPicker.hidden && frontMenu.hidden;
        const letterClose = gameMenus.hidden && !setupOpen && document.querySelector("#letter:not([hidden]) button:last-child");
        if (!guideClose && !letterClose && gameMenus.hidden && !setupOpen) return;
        event.preventDefault();
        event.stopPropagation();
        if (event.repeat) return;
        if (guideClose) return guideClose.click();
        if (letterClose) {
            // Use the engine shortcut so a second Tab can still return to
            // the camera position from before this message.
            canvas.focus({preventScroll:true});
            invoker("Keyboard", 0, 0, 1);
            return invoker("Keyboard", 0, 0, 3);
        }
        if (gameMenus.hidden) return showFrontMenu();
        if (gameMenus.querySelector("[aria-busy=true]")) return;
        const cancel = gameMenus.querySelector(".game-menu:not([hidden]) aside:not([hidden]) #slot-cancel");
        if (cancel) return cancel.click();
        invoker("ChooseGameMenu", "CloseBox");
    }, true);
    // A click on plain text in a dialog moves the focus to body, outside the
    // handler below. Escape must still close the dialog.
    document.addEventListener("keydown", event => {
        if (event.key !== "Escape" || event.defaultPrevented || event.repeat || gameMenus.hidden ||
            document.activeElement !== document.body || document.querySelector("#production-guide") ||
            document.querySelector("#mp-overlay:not([hidden]), #direct-overlay[open]") || gameMenus.querySelector("[aria-busy=true]")) return;
        event.preventDefault();
        const cancel = gameMenus.querySelector(".game-menu:not([hidden]) aside:not([hidden]) #slot-cancel");
        if (cancel) return cancel.click();
        invoker("ChooseGameMenu", "CloseBox");
    });
    gameMenus.addEventListener("keydown", event => {
        if (gameMenus.querySelector('[aria-busy=true]')) { event.preventDefault(); return; }
        if (event.key === "Tab" && event.shiftKey && !event.ctrlKey && !event.altKey && !event.metaKey) {
            const buttons = visibleMenuControls();
            if (!buttons.length) { event.preventDefault(); return; }
            const first = buttons[0], last = buttons[buttons.length - 1];
            if (event.target === first) {
                event.preventDefault();
                last.focus();
            }
        }
        if (event.key === "Escape") {
            event.preventDefault();
            invoker("ChooseGameMenu", "CloseBox");
        }
    });
}

// Buttons of the main menu.
// Keep the public, multilingual page as the single source. Build only
// text and links in the dialog, without importing document styles or IDs.
function showPrivacy(view, source) {
    const doc = new DOMParser().parseFromString(source,"text/html");
    const languages = document.createElement("nav");
    languages.setAttribute("aria-label",doc.querySelector("nav").getAttribute("aria-label"));
    const body = document.createElement("article");
    function copyLink(a) {
        const link = document.createElement("a");
        const href = a.getAttribute("href");
        if (/^(https:\/\/|mailto:)/i.test(href)) link.href = href;
        link.target = "_blank";
        link.rel = "noopener noreferrer";
        link.textContent = a.textContent;
        return link;
    }
    function select(lang) {
        const main = doc.getElementById(lang) || doc.getElementById("de");
        body.lang = main.lang;
        body.dir = main.lang === "ar" ? "rtl" : "ltr";
        body.replaceChildren();
        for (const block of main.children) {
            const line = document.createElement(block.matches("h1,h2") ? "h3" : "p");
            for (const node of block.childNodes)
                line.append(node.nodeName === "A" ? copyLink(node) : node.textContent);
            body.append(line);
        }
        for (const button of languages.children)
            button.setAttribute("aria-pressed",String(button.lang === body.lang));
        view.scrollTop = 0;
    }
    for (const a of doc.querySelectorAll("nav a[lang]")) {
        const button = document.createElement("button");
        button.lang = a.lang;
        button.textContent = a.textContent;
        button.onclick = () => select(a.lang);
        languages.append(button);
    }
    const links = document.createElement("div");
    links.append(...Array.from(doc.querySelectorAll("footer a"),copyLink));
    view.replaceChildren(languages,body,links);
    select(view.lang);
}

import { newsTitle, showNews } from "./release-notes.js";

function installFrontMenu() {
    const newsLink = frontMenu.querySelector("#news-link");
    const labelNews = () => { newsLink.textContent = newsTitle(); };
    labelNews();
    document.addEventListener("wimpeltal-language",labelNews);
    for (const link of frontMenu.querySelectorAll(".legal-links a"))
        link.addEventListener("click", openNotice);

    function openNotice(event) {
        const link = event.currentTarget;
        if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        event.preventDefault();
        const panel = document.createElement("dialog");
        const privacy = link.id === "privacy-link";
        const news = link === newsLink;
        panel.id = news ? "news-panel" : privacy ? "privacy-panel" : "license-panel";
        panel.className = "game-menu legal-panel";
        panel.setAttribute("aria-labelledby", panel.id + "-title");
        const header = document.createElement("header");
        const title = document.createElement("h2");
        title.id = panel.id + "-title";
        title.textContent = privacy || news ? link.textContent : "GPLv3";
        const close = document.createElement("button");
        close.className = "hub-close";
        close.textContent = "×";
        close.setAttribute("aria-label", browserText("Schliessen", "Close"));
        function restore() {
            panel.remove();
            frontMenu.classList.remove("reading-notice");
            link.focus({preventScroll:true});
        }
        const leave = () => panel.close ? panel.close() : restore();
        close.onclick = leave;
        header.append(backButton(leave), title, close);
        const text = document.createElement(news || privacy ? "div" : "pre");
        text.className = "legal-copy";
        text.tabIndex = 0;
        text.lang = privacy || news ? document.documentElement.lang : "en";
        panel.append(header, text);
        stage.append(panel);
        panel.onclose = restore;
        frontMenu.classList.add("reading-notice");
        if (panel.showModal) panel.showModal();
        else {
            panel.setAttribute("open", "");
            panel.onkeydown = event => { if (event.key === "Escape") leave(); };
            header.firstChild.focus();
        }

        if (news) {
            showNews(text);
            return;
        }
        async function loadNotice() {
            text.textContent = "…";
            try {
                const response = await fetch(link.href);
                if (!response.ok) throw new Error();
                const source = await response.text();
                if (privacy) showPrivacy(text,source);
                else text.textContent = source;
            } catch {
                const retry = document.createElement("button");
                retry.textContent = browserText("Erneut versuchen", "Try again");
                retry.onclick = loadNotice;
                text.replaceChildren(retry);
            }
        }
        loadNotice();
    }

    const quitNote = frontMenu.querySelector("#quit-note");
    const backToMenu = quitNote.querySelector("button");
    if (homeScreenApp) {
        quitNote.querySelector("#quit-tab").hidden = true;
        quitNote.querySelector("#quit-app").hidden = false;
        backToMenu.setAttribute("aria-describedby","quit-app");
    }
    const modes = frontMenu.querySelector("nav");
    function returnFromQuit() {
        quitNote.hidden = true;
        modes.hidden = false;
        frontMenu.querySelector("[data-menu=profile]").hidden=false;
        modes.querySelector("[data-menu=quit]").focus();
        if (homeScreenApp) {
            refreshValley?.();
            resumeAudio();
        }
    }
    backToMenu.onclick = returnFromQuit;
    quitNote.onkeydown = event => {
        if (event.key === "Escape") returnFromQuit();
    };
    frontMenu.addEventListener("click", async event => {
        const button = event.target.closest("button[data-menu]");
        if (!button || button.hidden || frontMenu.hasAttribute("aria-busy")) return;
        if (button.dataset.menu === "quit") {
            // Keep close() in the tap handler. Some hosts ignore it or throw.
            try { window.close(); } catch {}
            modes.hidden = true;
            frontMenu.querySelector("[data-menu=profile]").hidden=true;
            quitNote.hidden = false;
            backToMenu.focus();
            if (homeScreenApp) {
                cancelQueuedMultiplayer();
                suspendAudio();
                refreshValley?.();
            }
            return;
        }
        window.wimpeltalDiagnostics?.menu(button.dataset.menu);
        if (button.dataset.menu === "missions") {
            // Refresh victories committed by another tab.
            frontMenu.setAttribute("aria-busy", "true");
            try { await restoreCampaign({}); }
            catch { window.wimpeltalDiagnostics?.trace("campaign read failed"); }
            finally { frontMenu.removeAttribute("aria-busy"); }
        }
        if (!running) {
            const mode = button.dataset.menu;
            if (mode !== "new") {
                frontMenu.setAttribute("aria-busy","true");
                try {
                    if (!await waitFor(button, mode === "missions" ? cardsLoaded : worldLoaded)) return;
                } finally { frontMenu.removeAttribute("aria-busy"); }
            }
            if (!running) {
                frontMenu.hidden = true;
                stage.classList.remove("showing-front");
                const selection = invoker("PrepareSetup",mode,budget.weak ? 4 : 6);
                const target = mode === "missions" && missionToOpen(invoker);
                displayDraft(target && invoker("SelectMission",target) ? target : selection);
                return;
            }
        }
        if (button.dataset.menu === "resume") {
            frontMenu.setAttribute("aria-busy", "true");
            resumeAudio();
            let resumed = false;
            try {
                if (credential() && navigator.onLine)
                    await Promise.race([syncNow(false),new Promise(resolve=>setTimeout(resolve,3000))]);
                resumed = await recovery.resume();
            }
            catch { /* Keep the main menu and the saved bytes available. */ }
            finally { frontMenu.removeAttribute("aria-busy"); }
            if (!resumed) {
                recoveryWarning(true);
                return;
            }
        } else {
            profileOpen = button.dataset.menu === "profile";
            if (!invoker("ChooseMenu", profileOpen ? "options" : button.dataset.menu)) return;
        }
        if (button.dataset.menu === "missions") {
            // Prefer the active profile’s last played mission.
            const target = missionToOpen(invoker);
            if (target) invoker("SelectMission", target);
        }
        lastSelection = null;
        // Never briefly expose the roster left behind by the previous dialog.
        setupPicker.hidden = true;
        returnToFront = ["options","load","profile"].includes(button.dataset.menu);
        showCanvas();
    });
}

// New game and missions: stepper, start, close and Escape.
function installSetupControls() {
    document.getElementById("setup-less").onclick = () => changeSelection("decrease");
    document.getElementById("setup-more").onclick = () => changeSelection("increase");
    document.addEventListener("wimpeltal-language", () => {
        lastSelection = null;
        setupClose.title = browserText("Schliessen · Esc","Close · Esc");
    });
    startButton.addEventListener("click", async () => {
        if (startButton.hasAttribute("aria-busy")) return;
        resumeAudio();
        if (preview) {
            const selection = lastSelection;
            const session = pickerSession;
            if (!await waitFor(startButton,worldLoaded) || !frontMenu.hidden ||
                session !== pickerSession || selection !== lastSelection || startButton.disabled) return;
        }
        const launch = () => {
            window.wimpeltalDiagnostics?.menu("start");
            invoker("ChooseMenu", "start");
            canvas.focus({preventScroll:true});
        };
        if (existingSaves) launch();
        else showGuide(worldSheets, launch, lastSelection, false, Number(lastSelection) === 1301);
    });
    setupClose.addEventListener("click", showFrontMenu);
    setupClose.title = browserText("Schliessen · Esc","Close · Esc");
    // Roster changes replace controls and a stepper at its limit loses focus.
    // Escape still belongs to the active setup, even when focus fell to body.
    document.addEventListener("keydown", event => {
        if (event.defaultPrevented || setupPicker.hidden || !frontMenu.hidden || !gameMenus.hidden) return;
        if (event.key === "Escape") {
            event.preventDefault();
            showFrontMenu();
        }
    });
}

export function start() {
    if (bootFailed()) return;
    window.wimpeltalDiagnostics?.mark("art");
    setupInput(installHints(canvas, stage, point, invoker, browserText));
    installTutorial(stage, canvas, worldSheets, placeMarker);
    installAdvisor(stage, eventInvoker, placeMarker, () => effectsEnabled && volume > 0 && audio?.state === "running" ? {audio, volumeNode, hushMusic} : null,
        type => type === "StoneMine" ? sprite(worldSheets,14,19) :
            goodIcon(worldSheets, {Lumberjack:6, Stonecutter:9, Fisher:0, Farm:3}[type]));
    installOverview(browserText, invoker);
    installQuitSave();
    installGuideLink();
    installGameMenuInput();
    installFrontMenu();
    installSetupControls();
    new ResizeObserver(resizeRaster).observe(canvas);
    void prepareWorldArt()
        .then(() => {
            if (bootFailed()) return;
            if (graphicsFailed || gl?.isContextLost()) return stopGraphics();
            window.wimpeltalDiagnostics?.mark("sprites");
            return invoke("StartGame");
        }).catch(error => { if (!graphicsFailed && !bootFailed()) fail(error); });
}

const surveyMarkers = new Map();
const groundTracks = Symbol("snow and sand tracks");
export function drawGroundTracks(count, bytes) {
    if (!textures.has(groundTracks)) {
        const strip = document.createElement("canvas"), density = 8;
        strip.width = 36 * 4 * density;
        strip.height = 4 * density;
        const pen = strip.getContext("2d");
        pen.scale(density, density);
        for (let i = 0; i < 12; i++) {
            pen.save();
            pen.translate(4 * i + 2, 2);
            pen.scale(1, .72);
            pen.rotate(i * Math.PI / 3);
            // Rounded toe, separated heel and a raised sunlit lip.
            for (const [x, radius] of [[.5, .85], [-.87, .42]]) {
                for (const [y, paint] of i < 6 ? [[.24, "#f5fdff"], [0, "#526985"]]
                    : [[.31, "#ffe199"], [0, "#835023"]]) {
                    pen.beginPath();
                    pen.ellipse(x, y, radius, .63, 0, 0, Math.PI * 2);
                    pen.fillStyle = paint;
                    pen.fill();
                }
            }
            pen.restore();
        }
        // Narrow wheel ruts with a sunlit lip and a softer compressed centre.
        // Each oval overlaps the next, including along a rolling bend.
        for (let i = 0; i < 24; i++) {
            pen.save();
            pen.translate(4 * (12 + i) + 2, 2);
            pen.scale(1, .625);
            pen.rotate(i * Math.PI / 24);
            for (const [y, radius, paint] of [[.34,.86,"#ffe196b0"],[0,.81,"#a36834bb"],[-.18,.47,"#794323bf"]]) {
                pen.beginPath();
                pen.ellipse(0, y, 1.65, radius, 0, 0, Math.PI * 2);
                pen.fillStyle = paint;
                pen.fill();
            }
            pen.restore();
        }
        texture(groundTracks, strip.width, strip.height, density, pen.getImageData(0,0,strip.width,strip.height).data);
    }
    gl.depthMask(false);
    try { drawEffect(groundTracks, count, logicalHeight, bytes); }
    finally { gl.depthMask(true); }
}

const surveyTexture = Symbol("survey pins");
const surveySymbols = {waiting:"…", paused:"Ⅱ", sampling:"⚒", walking:"⌖"};
const surveyBatch = new Float32Array(16);
export function drawSurveyMarkers() {
    if (stage.classList.contains("tracing-road")) return;
    if (!textures.has(surveyTexture)) {
        const strip = document.createElement("canvas"), density = 4;
        strip.width = 40 * density * Object.keys(surveySymbols).length;
        strip.height = 40 * density;
        const pen = strip.getContext("2d");
        pen.scale(density,density);
        pen.font = "bold 18px system-ui, sans-serif";
        pen.textAlign = "center";
        pen.textBaseline = "middle";
        for (const [state,symbol] of Object.entries(surveySymbols)) {
            pen.fillStyle = pen.strokeStyle = "#ffd36f";
            pen.fill(new Path2D("M15 33 L20 39 L25 33Z"));
            pen.beginPath();
            pen.arc(20,20,14,0,2*Math.PI);
            pen.fillStyle = state === "sampling" ? "#295944" : "#163831ed";
            pen.fill();
            pen.lineWidth = 2;
            pen.stroke();
            pen.fillStyle = "#ffde8d";
            pen.fillText(symbol,20,20);
            pen.translate(40,0);
        }
        texture(surveyTexture,strip.width,strip.height,density,pen.getImageData(0,0,strip.width,strip.height).data);
    }
    // Draw above the scenery without writing depth. Workers keep their
    // normal depth test and therefore appear in front of their search pins.
    gl.depthMask(false);
    try {
        for (const pin of surveyMarkers.values()) {
            if (pin.hidden) continue;
            const size = 40 / pin.scale;
            surveyBatch.set([pin.x - size/2 - .49, pin.y - size/2 - .49, size, size,
                pin.cell * 40, 0, 0, 0, 40, 40, 1, 0, 1, 1, 1, 1]);
            drawEffect(surveyTexture, 1, logicalHeight, surveyBatch);
        }
    } finally { gl.depthMask(true); }
}
export function surveyMarker(id, x, y, state, zoom) {
    let pin = surveyMarkers.get(id);
    if (!state) {
        pin?.remove();
        surveyMarkers.delete(id);
        return;
    }
    if (!pin) {
        pin = document.createElement("button");
        pin.className = "survey-marker";
        pin.dataset.worker = id;
        stage.insertBefore(pin, document.getElementById("survey-hint"));
        surveyMarkers.set(id, pin);
    }
    const cancel = browserText("Bodensuche abbrechen", "Cancel survey");
    if (pin.title !== cancel) {
        pin.title = cancel;
        pin.setAttribute("aria-label", cancel);
    }
    if (pin.dataset.state !== state) {
        pin.dataset.state = state;
        pin.cell = Object.keys(surveySymbols).indexOf(state);
    }
    // Leave the top of the pin accessible even when a tall figure stands
    // over its base at maximum zoom. Use the same centre for hit and paint.
    pin.x = x;
    pin.y = y - 18 * zoom;
    pin.scale = placeMarker(pin, pin.x, pin.y, "-50%");
}
function placeMarker(pin, x, y, offset) {
    // Movement changes world coordinates. Resizing, fullscreen and graphics
    // changes replace markerView. Neither requires measuring the canvas per pin.
    const advisor = pin.classList.contains("advisor-arrow");
    const view = markerView;
    if (advisor && view && !pin.hidden && pin.lastView === view && pin.lastX === x &&
        pin.lastY === y && pin.lastMenu === menuVisible) return view.scale;
    const box = view ? view.box : canvas.getBoundingClientRect();
    const scale = view ? view.scale : worldScale(box);
    const left = (box.width - logicalWidth * scale) / 2 + x * scale;
    const top = (box.height - logicalHeight * scale) / 2 + y * scale;
    if (advisor) {
        pin.lastView = view;
        pin.lastX = x;
        pin.lastY = y;
        pin.lastMenu = menuVisible;
        const edge = x !== -10000 && !menuVisible &&
            (left < 15 || left > box.width - 15 || top < 42 || top > box.height - 8);
        pin.classList.toggle("edge",edge);
        if (edge) {
            const cx = box.width / 2, cy = box.height / 2, dx = left - cx, dy = top - cy;
            // Above the bar of a chosen ship or trebuchet, never on one of its buttons.
            const orders = dy > 0 && stage.querySelector(".siege-orders:not([hidden])")?.offsetHeight + 12 || 0;
            const distance = Math.min((cx - 30) / Math.abs(dx), (cy - Math.min(112 + orders, cy * .7)) / Math.abs(dy));
            pin.hidden = false;
            pin.style.setProperty("--aim", Math.atan2(-dx,dy) + "rad");
            pin.style.transform = "translate(" + (cx + distance * dx) + "px," +
                (cy + distance * dy) + "px) translate(-50%,-50%)";
            return scale;
        }
    }
    pin.hidden = left < 0 || left > box.width || top < 0 || top > box.height || !!menuVisible;
    pin.style.transform = "translate(" + left + "px," + top + "px) translate(-50%," + offset + ")";
    return scale;
}
function point(event) {
    const box = canvas.getBoundingClientRect();
    const scale = worldScale(box);
    return [Math.round((event.clientX - box.left - (box.width - logicalWidth * scale) / 2) / scale),
            Math.round((event.clientY - box.top - (box.height - logicalHeight * scale) / 2) / scale)];
}

// Pointer, key, blur and resize handlers keep firing after the game stopped
// (a failed start or a fatal engine failure). They have nothing to tell the
// engine then; an exception from them would only be an uncaught page error
// ("Game stopped") on top of the one message the player already sees.
const eventInvoker = (entry, ...args) => engineStopped ? undefined : callEngine(entry, args);
const input = (type, point = [0, 0], dx = 0, dy = 0, button = 0) =>
    eventInvoker("Input", type, point[0], point[1], dx, dy, button);

function setupInput(showRank) {
    installHud(canvas, worldSheets, eventInvoker, resumeAudio);
    installSiege(stage,eventInvoker,placeMarker,n=>goodIcon(worldSheets,n),()=>knightImage(worldSheets,1),()=>menuGlyph("trash"));
    installShips(stage,eventInvoker,placeMarker,n=>n===28?sprite(worldSheets,24,1):goodIcon(worldSheets,n),()=>sprite(worldSheets,15,0),()=>knightImage(worldSheets,1),n=>browserText(...goods[n]));
    installFleet(stage,eventInvoker);
    function focusTools() {
        const hud = document.querySelector("#game-hud:not([hidden]) button:not(:disabled):not([hidden])");
        if (hud) { hud.focus(); return; }
        setupClose.focus({preventScroll:true});
    }
    installGameInput(canvas, point, input, eventInvoker, resumeAudio, () => fullscreen(!expanded()), focusTools, showRank);
    document.addEventListener("wimpeltal-screen", () => {
        resizeRaster();
        invoker("FullscreenChanged", expanded());
        if (expanded() && gameMenus.hidden && frontMenu.hidden && setupPicker.hidden)
            canvas.focus({preventScroll: true});
    });
    canvas.addEventListener("webglcontextlost", event => {
        event.preventDefault();
        stopGraphics();
    });
}

// Publish a snapshot only after both databases and recovery have succeeded.
// Transfer raw bytes one slot at a time instead of retaining base64, JSON and
// the decoded collection together in the WebAssembly heap.
let startupSlots = Object.create(null);
export function takeSave(name) {
    const bytes = startupSlots[name];
    delete startupSlots[name];
    return bytes;
}

let existingSaves = false;
const legacySlots = new Set();
export async function getSaves(format) {
    window.wimpeltalBootProgress?.();
    window.wimpeltalDiagnostics?.mark("storage");
    for (;;) {
        try {
            legacySlots.clear();
            const slots = await readSaves(bytes => bytes, legacySlots);
            const names = Object.keys(slots);
            // A blocked progress store must not hide playable save slots.
            try { await restoreCampaign(slots); }
            catch { window.wimpeltalDiagnostics?.trace("campaign read failed"); }
            await recovery.init(format);
            if (bootFailed()) throw new Error("Startup stopped");
            startupSlots = slots;
            existingSaves = names.length > 0;
            return JSON.stringify(names);
        } catch (error) {
            if (bootFailed()) throw error;
            console.warn("IndexedDB", error);
            const warning = document.querySelector("#save-read-error");
            const retry = document.querySelector("#retry-saves");
            status.hidden = true;
            warning.hidden = false;
            retry.focus();
            const skip = await new Promise(resolve => {
                retry.onclick = () => resolve(false);
                document.querySelector("#skip-saves").onclick = () => resolve(true);
            });
            warning.hidden = true;
            status.hidden = false;
            window.wimpeltalBootProgress?.();
            if (skip) return "[]";
        }
    }
}

export function storeSave(name, bytes, expected) {
    // saves.js keeps the date of each committed slot and the cause of a
    // failed commit (storage full, blocked, other).
    const stamp=Date.now();
    return commitSave(name, bytes, expected, legacySlots, stamp).then(saved => {
        if (saved) {
            noteSaved(name, invoker, stamp);
            const confirmation=saveConfirmation=syncSaved(name,bytes);
            confirmation.then(confirmed=>{
                if (confirmed && saveConfirmation===confirmation && lastSaveSucceeded===true) {
                    saveLabel.textContent=browserText("Spielstand lokal und in der Cloud gespeichert", "Game saved locally and in the cloud");
                    clearTimeout(saveTimer);
                    saveTimer=setTimeout(clearSaveStatus,3500);
                }
            });
        }
        return saved;
    }, error => {
        noteSaveError(error);
        throw error;
    });
}

export function applyLanguage(preference, language) {
    localize(language);
    if (lastSaveSucceeded === true) clearSaveStatus();
    else if (lastSaveSucceeded !== undefined) renderSaveStatus(lastSaveSucceeded);
}

let lastSaveSucceeded, saveTimer, saveConfirmation, protectedSlot = false;
const saveLabel = document.querySelector("#save-status");
function recoveryWarning(loading) {
    if (lastSaveSucceeded === null) return;
    clearSaveStatus();
    saveLabel.classList.add("error");
    saveLabel.textContent = loading
        ? browserText("Spiel konnte nicht fortgesetzt werden.", "Could not resume this game.")
        : browserText("Autosave nicht verfügbar. Bitte manuell speichern.", "Autosave unavailable. Save manually.");
    saveTimer = setTimeout(clearSaveStatus, 6500);
}
function clearSaveStatus() {
    saveConfirmation = undefined;
    clearTimeout(saveTimer);
    saveLabel.textContent = "";
    saveLabel.classList.remove("error");
    lastSaveSucceeded = undefined;
    protectedSlot = false;
}
export function saveStarted() {
    saveConfirmation = undefined;
    clearSaveError();
    clearTimeout(saveTimer);
    lastSaveSucceeded = null;
    protectedSlot = false;
    renderSaveStatus(null);
}
export function saveStatus(saved, blocked) {
    // Ignore late transaction results after leaving the game.
    if (lastSaveSucceeded !== null) return;
    protectedSlot = blocked;
    lastSaveSucceeded = saved;
    renderSaveStatus(saved);
    if (saved) {
        saveTimer = setTimeout(clearSaveStatus, 3500);
        requestPersistence();
    }
}
function renderSaveStatus(saved) {
    saveLabel.classList.toggle("error", saved === false);
    saveLabel.textContent = saved === null ? browserText("Speichern …", "Saving …") : saved
        ? browserText("Spielstand lokal gespeichert", "Game saved locally")
        : saveFailure(browserText, protectedSlot);
}

let audio, volumeNode, volume = 1, effectGain = 1;
const buildingLoops = new Map();
const samples = new Map(), sampleData = new Map(), playing = new Set();
const music = new Audio();
// The band of the inn has its own track, so the score plays on beneath it.
const inn = new Audio();
inn.loop = true;
let musicNode, innNode, innStop, musicVolume = .4;
let isMusicEnabled = false, isMusicPaused = false, audioConnected = false;
// A single streamed track keeps the mobile audio session and the volume
// control alive across scene changes. Nothing is fetched while music is off.
const songs = ["talwind", "muehlbach", "marktsonntag", "abendrot", "kornwind", "weiden", "zunft"];
let song = 0, siege = false, tavern = 0, playingSong = "", returnTime = 0, transition;
music.addEventListener("ended", () => {
    if (playingSong !== songs[song]) return;
    song = (song + 1) % songs.length;
    returnTime = 0;
    updateMusic();
});

// The score steps back to half while the advisor speaks. "ended" also follows stop().
const advisorClips = new Set();
let fanfare = false;
function hushMusic(clip, slow = true) {
    // Shared by the tutorial and Jost. Only a started voice clip slows play,
    // and of Jost's only one that calls for something at once.
    if (slow) eventInvoker("AdvisorSpeaking");
    advisorClips.add(clip);
    levelForSpeech();
    clip.addEventListener("ended", () => {
        advisorClips.delete(clip);
        levelForSpeech();
    }, {once:true});
}
function levelForSpeech() {
    // A change of track and the end of the fanfare fade to scoreLevel themselves.
    if (musicNode && !transition && !fanfare) fadeScore(scoreLevel(), advisorClips.size ? .25 : .7);
    updateInn();
}

function playVictory() {
    if (!audio) return;
    return victorySound(audio, kind => {
        const effects = effectsEnabled ? volume : 0;
        return kind === "shells" ? .55 * effects : .8 * Math.max(effects, isMusicEnabled ? musicVolume : 0);
    },
    () => { fanfare = true; if (isMusicEnabled) fadeScore(.16 * musicVolume, .12); },
    () => { fanfare = false; if (isMusicEnabled && !isMusicPaused) fadeScore(scoreLevel(), .35); });
}

// The inn's band belongs to the place, not to the background score: with the
// music switched off it plays at the level of the sound effects.
function innLevel() {
    if (!tavern || siege) return 0;
    return tavern * (isMusicEnabled && musicVolume ? musicVolume : effectsEnabled ? .5 * volume : 0) * speechLevel();
}
function speechLevel() { return advisorClips.size && effectsEnabled && volume ? .5 : 1; }
// Near the inn the score only steps back a little.
function scoreLevel() { return musicVolume * (tavern && !siege ? 1 - .4 * tavern : 1) * speechLevel(); }
function updateInn() {
    const level = innLevel(), here = audioSceneActive() && audioConnected && !isMusicPaused;
    if (innNode) innNode.gain.setTargetAtTime(level, audio.currentTime, .15);
    if (here && level > 0) {
        clearTimeout(innStop);
        innStop = null;
        if (!inn.src) inn.src = new URL("audio/wirtshaus.mp3", document.baseURI);
        if (inn.paused) inn.play().catch(() => {}); // The next tap tries again.
    } else if (!here) inn.pause();
    else if (!inn.paused && !innStop) innStop = setTimeout(() => {
        innStop = null;
        inn.pause();
    }, 700);
}
function levelScore() {
    updateInn();
    if (!musicNode) return;
    musicNode.gain.cancelScheduledValues(audio.currentTime);
    musicNode.gain.setValueAtTime(scoreLevel(), audio.currentTime);
}

function fadeScore(to, duration) {
    const gain = musicNode.gain, now = audio.currentTime;
    gain.cancelScheduledValues(now);
    gain.setValueAtTime(gain.value, now);
    gain.linearRampToValueAtTime(to, now + duration);
}

export function siegeMusic(active) {
    if (siege === active) return;
    siege = active;
    updateInn();
    transitionScore();
}

// How loud the band is here: 0 to 1, by distance from the middle and by zoom.
export function tavernMusic(gain) {
    tavern = gain;
    updateInn();
    if (siege || transition || fanfare || !musicNode) return;
    musicNode.gain.cancelScheduledValues(audio.currentTime);
    musicNode.gain.setTargetAtTime(scoreLevel(), audio.currentTime, .3);
}

function transitionScore() {
    clearTimeout(transition);
    transition = null;
    if (music.paused || isMusicPaused) {
        // Cancelling a pending transition must also cancel its fade to zero.
        levelScore();
        updateMusic();
        return;
    }
    fadeScore(0, .36);
    transition = setTimeout(() => {
        transition = null;
        updateMusic();
        fadeScore(scoreLevel(), .65);
    }, 380);
}

function updateMusic() {
    updateInn();
    if (!audioSceneActive() || !isMusicEnabled || isMusicPaused || !audioConnected) {
        music.pause();
        return;
    }
    if (transition) return;
    const local = siege;
    const next = siege ? "burgwacht" : songs[song];
    if (next !== playingSong) {
        if (local && playingSong === songs[song]) returnTime = music.currentTime;
        playingSong = next;
        music.loop = local;
        music.src = new URL("audio/" + next + ".mp3", document.baseURI);
        if (!local && returnTime > 0) {
            music.currentTime = returnTime;
            returnTime = 0;
        }
    }
    if (music.paused) music.play().catch(() => {});
}

export function musicEnabled(enabled) {
    isMusicEnabled = enabled;
    if (!transition) levelScore();
    updateMusic();
}
export function pauseMusic(paused) { isMusicPaused = paused; updateMusic(); }
let effectsEnabled = true;
export function togglePreference(name, fallback) {
    const enabled = readToggle(name, fallback);
    if (name === "sound") effectsEnabled = enabled;
    return enabled;
}
function readToggle(name, fallback) {
    try {
        const stored = profileSettings()[name==="music" ? "music" : "sfx"];
        if (stored !== undefined) return stored;
        if (profileKey("x") !== "x") return fallback;
        const value = readPreference(name);
        return value === "on" || (value !== "off" && fallback);
    } catch { return fallback; }
}
export function rememberToggle(name, enabled) {
    if (name === "sound") {
        effectsEnabled = enabled;
        wakeMenuAudio();
        if (tavern && !transition) { levelScore(); updateMusic(); }
    }
    try { localStorage.setItem(profileKey("wimpeltal." + name), enabled ? "on" : "off"); } catch {}
    // The keyboard shortcuts end here too. The profile's value wins at start.
    chooseSettings({[name==="music" ? "music" : "sfx"]:enabled});
}
export function volumePreference(preference, fallback) {
    try {
        const stored = profileSettings()[preference==="musicVolume" ? "musicVolume" : "sfxVolume"];
        if (stored !== undefined) return stored/100;
        if (profileKey("x") !== "x") return fallback;
        // Older versions used the same slider for both channels.
        for (const key of [preference, "volume"]) {
            const saved = readPreference(key);
            const value = Number(saved);
            if (saved?.trim() && value >= 0 && value <= 1) return value;
        }
    } catch {}
    return fallback;
}

// The orchard belongs to the title picture only. Never mix it into the movie or world.
let orchard, orchardBuffer, orchardLoad, drumLoad, lastCall = -Infinity;
let introFinished = false;
function beginMenuAudio(context) {
    if (bootFailed() || engineStopped) {
        context?.close().catch(() => {});
        return;
    }
    // The title can be interactive long before BrowserAudio is created.
    // Read its preferences without writing defaults into the profile.
    if (!running) {
        effectsEnabled = readToggle("sound", true);
        isMusicEnabled = readToggle("music", true);
        volume = volumePreference("effectsVolume", 1);
        musicVolume = volumePreference("musicVolume", .4);
    }
    introFinished = true;
    if (!isMusicEnabled && (!effectsEnabled || !volume)) {
        context?.close().catch(() => {});
        return;
    }
    audio = context;
    if (document.hidden || appAtRest()) suspendAudio();
    else wakeMenuAudio();
}
const audioSceneActive = () => introFinished && !engineStopped && !document.hidden && !appAtRest() &&
    (running || stage.classList.contains("preparing-world"));
// The front buttons hide while browsing settings, profiles and game setup.
// The menu scene itself lasts until beginFrame switches to the game.
const canHearMenu = () => audioSceneActive() && menuVisible !== false && effectsEnabled && volume > 0;
function menuSample(name) {
    return fetch("audio/" + name + ".mp3").then(response => {
        if (!response.ok) throw new Error("Missing " + name);
        return response.arrayBuffer();
    }).then(bytes => audio.decodeAudioData(bytes));
}
function orchardSound() {
    if (!canHearMenu() || audio?.state !== "running") {
        if (orchard) {
            const {source,gain} = orchard;
            gain.gain.setTargetAtTime(0,audio.currentTime,.065);
            source.stop(audio.currentTime+.32);
            orchard = null;
        }
        return;
    }
    if (orchard || orchardLoad) return;
    if (!orchardBuffer) {
        orchardLoad = menuSample("obstgarten").then(buffer => {
            orchardBuffer = buffer;
            orchardLoad = null;
            orchardSound();
        }).catch(() => { orchardLoad = null; });
        return;
    }
    const source = audio.createBufferSource(), gain = audio.createGain();
    source.buffer = orchardBuffer;
    source.loop = true;
    source.connect(gain).connect(volumeNode);
    source.onended = () => { source.disconnect(); gain.disconnect(); };
    gain.gain.value = 0;
    gain.gain.setTargetAtTime(.68, audio.currentTime, .35);
    source.start();
    orchard = {source,gain};
}
function wakeMenuAudio() {
    if (!audioSceneActive() || menuVisible === false) return;
    // Browsers can allow the AudioContext but still block the media element.
    const score = isMusicEnabled && !isMusicPaused;
    if ((score || canHearMenu()) && (!audioConnected || audio.state !== "running" || score && music.paused))
        resumeAudio();
    else orchardSound();
}
for (const type of ["pointerdown","pointerup","touchend","keydown"])
    window.addEventListener(type,wakeMenuAudio,{passive:true,capture:true});
function watchDrum(play = false) {
    if (!effectsEnabled || !volume || document.hidden || !audio) return;
    drumLoad ??= menuSample("wachtausch").catch(() => { drumLoad = null; });
    if (!play || performance.now() - lastCall < 1100) return;
    const start = lastCall = performance.now();
    drumLoad.then(buffer => {
        if (!buffer || document.hidden || !effectsEnabled || !volume || audio.state !== "running" ||
            performance.now()-start > 800 || menuVisible) return;
        const source = audio.createBufferSource(), gain = audio.createGain();
        gain.gain.value = .58;
        source.buffer = buffer;
        source.connect(gain).connect(volumeNode);
        source.onended = () => { source.disconnect(); gain.disconnect(); };
        source.start();
    });
}

let audioUnavailable = false;
function resumeAudio() {
    if (!audioSceneActive() || audioUnavailable) return;
    if (!audioConnected) {
        const Context = window.AudioContext || window.webkitAudioContext;
        if (!Context) return;
        try {
            audio ??= new Context();
            audio.addEventListener("statechange",orchardSound);
            volumeNode = audio.createGain();
            volumeNode.gain.value = volume * effectGain;
            volumeNode.connect(audio.destination);
            // Mobile browsers can leave HTMLMediaElement.volume fixed at 1.
            // Only the band of the inn depends on distance and zoom (innLevel).
            innNode = audio.createGain();
            innNode.gain.value = 0;
            innNode.connect(audio.destination);
            audio.createMediaElementSource(inn).connect(innNode);
            musicNode = audio.createGain();
            musicNode.gain.value = scoreLevel();
            musicNode.connect(audio.destination);
            audio.createMediaElementSource(music).connect(musicNode);
        } catch (error) {
            // Audio is optional. Never interrupt the menu gesture that starts play.
            audioUnavailable = true;
            audio?.close?.()?.catch(() => {});
            audio = volumeNode = musicNode = innNode = null;
            console.warn("Audio unavailable", error);
            return;
        }
    }
    if (!audioConnected && effectsEnabled) prepareFoley();
    audioConnected = true;
    if (audio.state === "suspended" || audio.state === "interrupted") audio.resume().catch(() => {});
    orchardSound();
    updateMusic();
}

export function soundGain(gain) {
    effectGain = gain;
    if (volumeNode) volumeNode.gain.value = volume * effectGain;
}

export function audioVolume(preference, value) {
    try { localStorage.setItem(profileKey("wimpeltal." + preference), String(value)); } catch {}
    if (preference === "musicVolume") {
        musicVolume = value;
        levelScore();
    } else {
        volume = value;
        wakeMenuAudio();
        if (volumeNode) volumeNode.gain.value = volume * effectGain;
        if (tavern || advisorClips.size) levelScore();
    }
    if (tavern) updateMusic();
}

export function landscapeSound(air, leaves, water, pan, sand = 0, rain = 0, sea = 0, surf = 0, side = 0) {
    updateLandscape(audio, volumeNode, air, leaves, water, pan, sand,
        effectsEnabled && volume && !document.hidden && !menuVisible ? rain : 0);
    // Without wind the game is paused or silent.
    updateSurf(audio, volumeNode, air > 0, sea, surf, side);
}

export function registerFieldSound(id, rate, pcm) {
    sampleData.set(id, {rate, pcm: new Float32Array(pcm.slice().buffer)});
}

export function registerSound(id, rate, pcm) { sampleData.set(id, { rate, pcm }); }

function getSample(id) {
    if (!samples.has(id)) {
        const { rate, pcm } = sampleData.get(id);
        const buffer = audio.createBuffer(1, pcm.length, rate);
        const channel = buffer.getChannelData(0);
        if (pcm instanceof Float32Array) channel.set(pcm);
        else for (let i = 0; i < pcm.length; ++i) channel[i] = (pcm[i] < 128 ? pcm[i] : pcm[i] - 256) / 128;
        samples.set(id, buffer);
        sampleData.delete(id);
    }
    return samples.get(id);
}

function notifyChat() {
    if (!effectsEnabled || !volume || document.hidden || audio?.state !== "running" || !volumeNode) return;
    // A short rising fifth, routed through the existing effects volume.
    const now = audio.currentTime;
    for (const [frequency, delay, peak] of [[587.33, 0, .09], [880, .075, .065]]) {
        const tone = audio.createOscillator();
        const level = audio.createGain();
        const start = now + delay;
        tone.frequency.value = frequency;
        level.gain.setValueAtTime(0, start);
        level.gain.linearRampToValueAtTime(peak, start + .007);
        level.gain.exponentialRampToValueAtTime(.0001, start + .21);
        tone.connect(level).connect(volumeNode);
        playing.add(tone);
        tone.onended = () => { playing.delete(tone); tone.disconnect(); level.disconnect(); };
        tone.start(start);
        tone.stop(start + .22);
    }
}

export function arrowSound(stage, fire, gain, from, to, fast) {
    if (effectsEnabled && volume && !document.hidden)
        playArrow(audio, volumeNode, playing, stage, fire, gain, from, to, fast);
}

// Eight dry clips in one small buffer. Discard late loads rather than playing
// a delayed swing or an impact after the camera has already moved away.
let foley, loadingFoley;
function prepareFoley() {
    if (loadingFoley || !audio) return;
    loadingFoley = fetch("duel-craft.wav").then(r => r.arrayBuffer())
        .then(bytes => audio.decodeAudioData(bytes)).then(buffer => { foley = buffer; })
        .catch(() => { loadingFoley = null; });
}
const lastFoley = new Map();
export function playFoley(slot, gain, rate) {
    if (!effectsEnabled || !volume || document.hidden || !audio || audio.state !== "running" || playing.size >= 20) return;
    if (!foley) { prepareFoley(); return; }
    const now = audio.currentTime;
    if (now - (lastFoley.get(slot) ?? -1) < (slot >= 4 ? .38 : .095)) return;
    lastFoley.set(slot,now);
    const source = audio.createBufferSource(), level = audio.createGain();
    source.buffer = foley;
    source.playbackRate.value = rate * (.96 + Math.random()*.08);
    level.gain.value = gain;
    source.connect(level).connect(volumeNode);
    playing.add(source);
    source.onended = () => { playing.delete(source); source.disconnect(); level.disconnect(); };
    source.start(0,slot*.8,.79);
}

export function sound(id, gain) {
    // Reserve one voice over the battle noise for CastleFanfare and CastleDrums.
    const signal = id === 121 || id === 122;
    if (!audio || audio.state !== "running" || playing.size >= (signal ? 21 : 20)
        || (signal && document.hidden)) return;
    const source = audio.createBufferSource();
    const level = audio.createGain();
    level.gain.value = gain;
    source.buffer = getSample(id);
    source.playbackRate.value = signal ? 1 : .965 + Math.random() * .07;
    source.connect(level).connect(volumeNode);
    playing.add(source);
    source.onended = () => { playing.delete(source); source.disconnect(); level.disconnect(); };
    source.start();
}

export function buildingLoop(id, gain) {
    let loop = buildingLoops.get(id);
    if (gain <= 0) {
        if (loop) {
            loop.level.gain.setTargetAtTime(0, audio.currentTime, .012);
            loop.source.stop(audio.currentTime + .08);
            buildingLoops.delete(id);
        }
        return;
    }
    if (!audio || audio.state !== "running") return;
    if (!loop) {
        const source = audio.createBufferSource();
        const level = audio.createGain();
        level.gain.value = 0;
        source.buffer = getSample(id);
        source.loop = true;
        source.connect(level).connect(volumeNode);
        source.onended = () => { source.disconnect(); level.disconnect(); };
        source.start();
        loop = { source, level };
        buildingLoops.set(id, loop);
    }
    if (gain !== loop.gain) {
        loop.level.gain.setTargetAtTime(gain, audio.currentTime, .06);
        loop.gain = gain;
    }
}

export function stopSounds() {
    for (const source of playing) source.stop();
    playing.clear();
    for (const loop of buildingLoops.values()) loop.source.stop();
    buildingLoops.clear();
}

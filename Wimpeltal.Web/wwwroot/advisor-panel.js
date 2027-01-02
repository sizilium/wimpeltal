import { localText } from "./locales.js";

// Text only, not recorded yet. Publish-Web.ps1 has the same list.
const silent = new Set(["megaJam","tribockGoods","tribockTrees",
    "seaHarbour","seaCoast","seaSite","seaYard","seaOrder","seaWaitBoards","seaWaitSteel","seaLaunch","seaFirst","seaVoyage","seaVoyageShip","seaVoyageStone","seaBump","seaBeyond","seaFull","seaEmpty","seaQueue","seaAlly","seaStranded","seaLand","seaTribock"]);

// Loaded on the first useful suggestion only. Never queue narration behind another clip.
export function createAdvisor({stage,offerAdvice,adviceAvailable,invoke,placeMarker,sound,resourceIcon,rememberWelcome,acted,showShip}, lang, lines) {
    const card = document.createElement("aside"), arrow = document.createElement("button");
    card.id = "advisor";
    card.lang = lang;
    card.hidden = arrow.hidden = true;
    card.innerHTML = `<button data-advisor="show"><img alt="" src="advisor.webp">
            <b aria-hidden="true"><svg viewBox="0 0 24 24" width="22" height="22" fill="currentColor">
                <path fill-rule="evenodd" d="M12 1a8.5 8.5 0 0 0-8.5 8.5C3.5 15 12 23 12 23s8.5-8 8.5-13.5A8.5 8.5 0 0 0 12 1ZM12 6a3.5 3.5 0 1 0 0 7 3.5 3.5 0 1 0 0-7Z"/>
            </svg></b></button>
        <div><strong></strong><span role="status"></span></div>
        <button data-advisor="close">×</button>`;
    arrow.className = "advisor-arrow";
    arrow.id = "advisor-arrow";
    arrow.type = "button";
    arrow.setAttribute("aria-label",lines.show);
    const finish = arrow.cloneNode(false);
    finish.id = "advisor-destination";
    for (const pin of [arrow,finish]) pin.onclick = () => {
        if (tracked && !entered && invoke("CenterAdvice",pin === finish))
            expires = Math.max(expires,deadline(arrowSeconds));
    };
    const avatar = card.querySelector("button");
    const caption = card.querySelector("span");
    const name = ({ar:"يوست",zh:"约斯特",hi:"योस्ट"})[lang] ?? "Jost";
    card.querySelector("strong").textContent = name;
    const closeButton = card.querySelector("[data-advisor=close]");
    closeButton.title = lines.close;
    closeButton.setAttribute("aria-label",lines.close);
    const deadline = seconds => Date.now() + seconds*1000;
    const arrowSeconds = 13;
    let coveredAt = null;
    let hint, expires, linger, nextLine, source, request, tracked, target, step, listener, entered, advance;
    const note = document.createElement("div");
    note.className = "jost-note";
    note.innerHTML = '<img alt="" width="40" height="40"><span role="status"></span><button type="button">×</button>';
    note.querySelector("img").src = avatar.querySelector("img").src;
    note.querySelector("button").setAttribute("aria-label",lines.close);
    note.querySelector("button").onclick = () => close();
    function stop() {
        request?.abort();
        request = null;
        source?.stop();
        source = null;
        card.classList.remove("speaking");
    }
    function dismiss() {
        // Keep the site available after Jost disappears.
        if (tracked && !entered && !step) {
            stop();
            card.hidden = true;
            linger = true;
            expires = deadline(arrowSeconds);
        } else close();
    }
    function close(clear = true) {
        clearBuild();
        highlight(null);
        coveredAt = null;
        linger = false;
        nextLine = null;
        stop();
        listener?.abort();
        listener = null;
        target?.classList.remove("lesson-target","jost-target");
        note.remove();
        step = target = hint = null;
        card.hidden = arrow.hidden = finish.hidden = true;
        if (clear && tracked) invoke("ClearAdvice");
        tracked = entered = false;
    }
    function continueSpeech() {
        if (nextLine) {
            const key = nextLine;
            nextLine = null;
            speak(key);
        }
    }
    async function speak(key) {
        if (silent.has(key)) return;
        // Fast menu navigation can overtake a spoken instruction. Finish the
        // sentence, then read the current step, skipping any obsolete ones.
        if (source || request) { nextLine = key; return; }
        const guided = ["military","guard","swapFront","swapBorder","swapInland"].includes(key);
        if (guided && !adviceAvailable(key)) return;
        const output = sound();
        if (!output) return;
        const {audio,volumeNode,hushMusic} = output;
        const controller = request = new AbortController();
        const timeout = setTimeout(() => controller.abort(), 9000);
        try {
            const response = await fetch("./audio/advisor/"+lang+"/"+key+".mp3",{signal:controller.signal});
            if (!response.ok) return;
            const buffer = await audio.decodeAudioData(await response.arrayBuffer());
            if (controller.signal.aborted || !sound() || document.hidden) return;
            // The spoken-only steps can be shared by several tours. Count
            // them only when the current instruction actually starts.
            const play = () => {
                if (request !== controller || controller.signal.aborted || !sound() || document.hidden) return false;
                // A raid can start while the voice file is still loading.
                if (invoke("AdvisorUnderAttack")) return false;
                startClip(key, audio, volumeNode, buffer, hushMusic);
                return true;
            };
            if (guided) {
                await offerAdvice(key, () => step === key && play());
            } else play();
        } catch { /* The caption remains available if audio is blocked or interrupted. */ }
        finally {
            clearTimeout(timeout);
            if (request === controller) {
                request = null;
                if (!source) {
                    if (key === "welcome") expires = deadline(8);
                    continueSpeech();
                }
            }
        }
    }
    function startClip(key, audio, volumeNode, buffer, hushMusic) {
        const clip = source = audio.createBufferSource();
        clip.buffer = buffer;
        clip.connect(volumeNode);
        if (step === "watch") advance = deadline(buffer.duration + 1);
        clip.onended = () => {
            if (clip === source) {
                source = null;
                if (key === "welcome") {
                    rememberWelcome();
                    close();
                    return;
                }
                card.classList.remove("speaking");
                continueSpeech();
            }
        };
        expires = Math.max(expires, deadline(buffer.duration+7));
        card.classList.add("speaking");
        clip.start();
        hushMusic(clip, hint?.priority >= 95);
    }
    function present(key) {
        card.dataset.key = key;
        caption.textContent = hint.caption || lines[key];
        card.hidden = false;
        avatar.removeAttribute("title");
        avatar.setAttribute("aria-label",hint.story ? name : name+" · "+lines.show);
        card.classList.toggle("story",!!hint.story);
        expires = deadline(Math.max(19, caption.textContent.length / 9 + 6));
        if (hint.markerOnly) {
            expires = deadline(15);
            avatar.title = lines[key];
            avatar.setAttribute("aria-label", lines[key]);
        } else if (!hint.caption) speak(key);
    }
    function point(x,y,end) {
        if (tracked && !entered) placeMarker(end ? finish : arrow,x,y,"-100%");
    }
    function aimAtThumb() {
        if (!target?.querySelector("input[type=range]")) return;
        const slider = target.querySelector("input");
        const box = slider.getBoundingClientRect(), row = target.getBoundingClientRect();
        const fraction = (slider.valueAsNumber - slider.min) / (slider.max - slider.min);
        const ratio = getComputedStyle(slider).direction === "rtl" ? 1 - fraction : fraction;
        target.style.setProperty("--thumb-x", box.left - row.left + 9 + ratio * (box.width - 18) + "px");
        target.style.setProperty("--thumb-y", box.top - row.top + box.height / 2 + "px");
    }
    function reveal() {
        if (target?.closest("#game-menus")) {
            target.scrollIntoView({block:"nearest",inline:"nearest"});
            if (note.isConnected) {
                note.scrollIntoView({block:"nearest",inline:"nearest"});
            }
            aimAtThumb();
        }
    }
    function guide(button, key) {
        if (!button || button.disabled || button.closest("[hidden],[inert]")) return finishGuide();
        if (button === target && step === key) return aimAtThumb();
        target?.classList.remove("lesson-target","jost-target");
        target = button;
        target.classList.add("lesson-target","jost-target");
        step = key;
        expires = deadline(key === "reserve" ? 21 : 48);
        note.remove();
        nextLine = null;
        reveal();
        if (key === "watch" || key === "reserve") {
            advance = deadline(Math.max(9,lines[key].length / 11));
            offerAdvice(key, () => {
                if (target !== button || step !== key || !button.getClientRects().length) return false;
                note.querySelector("span").textContent = lines[key];
                button.after(note);
                reveal();
                speak(key);
                return true;
            });
        } else if (!hint.caption && hint.key !== "feedMine") speak(key);
    }
    let highlighted;
    let buildGrid, resizeBuild;
    function clearBuild() {
        if (!buildGrid) return;
        resizeBuild.disconnect();
        buildGrid.querySelector(".jost-target")?.classList.remove("lesson-target", "jost-target");
        delete buildGrid.dataset.advice;
        buildGrid = resizeBuild = null;
    }
    // The engine has matched this exact site and its current build order.
    // A new grid is created on each opening, but changing tabs keeps it.
    function buildMenu(grid, key) {
        if (!tracked || !hint || step || linger && coveredAt == null && Date.now() >= expires) return;
        clearBuild();
        buildGrid = grid;
        grid.dataset.advice = key;
        resizeBuild = new ResizeObserver(() => {
            if (grid === buildGrid && grid.clientHeight)
                grid.querySelector(".jost-target")?.scrollIntoView({block:"nearest",inline:"nearest"});
        });
        resizeBuild.observe(grid);
    }
    function highlight(control) {
        if (highlighted === control) return;
        highlighted?.classList.remove("jost-control");
        highlighted = control;
        if (control) {
            control.classList.add("jost-control");
            control.scrollIntoView({block:"nearest"});
        }
    }
    function update(now) {
        if (!hint) return;
        const menu = document.querySelector("#game-menus:not([hidden])");
        const overlay = document.querySelector("dialog[open], #letter:not([hidden])");
        const covered = menu || overlay;
        if (tracked && !step) {
            const progress = invoke("AdvisorProgress");
            const selector = {prioritize:".site-priority", pauseMine:".mine-toggle", megaJam:".mine-toggle", resumeMine:".mine-toggle",
                tribockTrapped:"[data-action=RequestDemolition]", cancelHouse:"[data-action=RequestDemolition]", cancelExtra:"[data-action=RequestDemolition]"}[hint.key];
            highlight(progress === 2 && selector ? menu?.querySelector('[data-hub="workplace"]:not([hidden]) ' + selector) : null);
            if (progress === 1) {
                acted();
                finishGuide();
                if (linger) return close();
                card.hidden = true;
                return;
            }
        }
        if (buildGrid && (!menu || !buildGrid.isConnected || buildGrid.closest("[hidden]"))) clearBuild();
        // Only count time in which the player can see this tip or its guided
        // menu. A visit to another building must not cancel the tour or speech.
        const military = step && menu?.querySelector('[data-hub="knights"]:not([hidden])');
        const guidedMenu = hint.key === "missionGoals"
            ? menu?.querySelector('[data-hub="statistics"]:not([hidden])')
            : hint.key === "feedMine"
            ? step && menu?.querySelector(':is([data-hub="rations"],[data-hub="statistics"]):not([hidden])')
            : military;
        if ((overlay || menu && !guidedMenu && !note.getClientRects().length) && (tracked || hint.story)) {
            coveredAt ??= now;
            card.hidden = true;
            return;
        }
        if (coveredAt != null) {
            const hiddenTime = now - coveredAt;
            expires += hiddenTime;
            if (step === "watch") advance += hiddenTime;
            coveredAt = null;
        }
        if (linger) {
            if (now >= expires) close();
            return;
        }
        if (now >= expires) {
            if (!source && !request) return hint.visited ? close() : dismiss();
            if (!tracked && !hint.story) return;
        }
        if (!step) {
            // Menus, road building and other touches never cut off a sentence.
            if (hint.key === "stagger") {
                if (!menu || !note.getClientRects().length) {
                    note.remove();
                    card.hidden = !!covered;
                }
            } else card.hidden = !!covered;
            return;
        }
        card.hidden = !!covered;
        if (hint.key === "missionGoals") {
            if (guidedMenu) return guide(guidedMenu.querySelector("[data-action=ShowPlayerStatistics]"),"report");
            return guide(document.querySelector('[data-hud="stats"]'),"stats");
        }
        if (hint.key === "feedMine") {
            if (!menu) {
                if (entered) finishGuide();
                return;
            }
            entered = true;
            arrow.hidden = true;
            const rations = menu.querySelector('[data-hub="rations"]:not([hidden])');
            if (rations) {
                const row = rations.querySelectorAll(".priority-controls label")[hint.zone];
                if (!row || row.querySelector("input").valueAsNumber > 0) return finishGuide();
                return guide(row,"ration");
            }
            const food = menu.querySelector('[data-hub="statistics"]:not([hidden]) [data-action=ShowFoodDistribution]');
            return food ? guide(food,"food") : finishGuide();
        }
        if (!military) {
            if (entered) finishGuide();
            return;
        }
        entered = true;
        arrow.hidden = true;
        const guard = military.querySelector('[data-page="guard"]');
        if (guard?.getAttribute("aria-pressed") !== "true") return guide(guard,"guard");
        if (hint.key === "garrison") {
            const rows = military.querySelectorAll(".garrison .post-settings label");
            const second = step === "reserve" || step === "watch" && now >= advance;
            return guide(rows[second ? 1 : 0], second ? "reserve" : "watch");
        }
        const swap = military.querySelector('.knight-swap [data-zone="'+hint.zone+'"]');
        if (swap?.disabled) {
            finishGuide();
            const follow = hint = {key:"stagger",story:true};
            expires = deadline(8);
            offerAdvice("stagger", () => {
                if (hint !== follow || !swap.getClientRects().length) return false;
                present("stagger");
                card.hidden = true;
                note.querySelector("span").textContent = lines.stagger;
                swap.parentNode.after(note);
                note.scrollIntoView({block:"nearest"});
                return true;
            }).then(shown => { if (!shown && hint === follow) close(); });
            return;
        }
        guide(swap,["swapInland","swapBorder","swapFront"][hint.zone]);
    }
    function finishGuide() {
        coveredAt = null;
        clearBuild();
        listener?.abort();
        listener = null;
        target?.classList.remove("lesson-target","jost-target");
        step = target = nextLine = null;
        note.remove();
        if (tracked) invoke("ClearAdvice");
        tracked = entered = false;
        arrow.hidden = finish.hidden = true;
        expires = Date.now();
    }
    avatar.onclick = () => {
        if (!hint || hint.key === "welcome") return;
        card.classList.remove("marker-only");
        card.classList.add("actions");
        if (hint.story || step) return;
        const {key,position,zone,subject} = hint;
        if (!invoke("VisitAdvice",key,position,zone,subject,hint.end)) return finishGuide();
        if (subject && key.startsWith("sea")) showShip(subject);
        tracked = true;
        card.classList.add("compact");
        // The place is in view now. The arrow has done its work.
        expires = deadline(arrowSeconds);
        hint.visited = true;
        if (!["rotate","garrison","feedMine"].includes(key)) return;
        if (key === "feedMine") guide(document.querySelector('[data-hud="stats"]'),"stats");
        else guide(document.querySelector('[data-hud="military"]'),"military");
        listener = new AbortController();
        const options = {signal:listener.signal};
        stage.addEventListener("input",aimAtThumb,options);
        window.addEventListener("resize",()=>requestAnimationFrame(reveal),options);

        stage.addEventListener("click",()=>requestAnimationFrame(()=>update(Date.now())),options);
    };
    closeButton.onclick = () => {
        // The mark stays at the place for a moment, but a sign at the edge of the screen has to go.
        arrow.classList.add("closed");
        dismiss();
    };
    function show(item) {
        if (!item.caption && !lines[item.key]) return false;
        if (!card.isConnected) {
            stage.querySelector("#advisor")?.remove();
            stage.querySelector("#advisor-arrow")?.remove();
            stage.insertBefore(card, stage.querySelector("#game-menus"));
            stage.querySelector("#advisor-destination")?.remove();
            stage.insertBefore(arrow, card);
            stage.insertBefore(finish, card);
        }
        hint = item;
        arrow.classList.remove("closed");
        tracked = !item.story;
        card.classList.remove("actions","compact");
        card.classList.toggle("marker-only", !!item.markerOnly);
        avatar.disabled = item.key === "welcome";
        finish.replaceChildren();
        const resource = item.key === "expand" && item.resource >= 0;
        finish.classList.toggle("resource",resource);
        if (resource) finish.append(resourceIcon(item.resourceType));
        if (item.lineKey === "expandStone") item.caption = localText(
            "Baue dort eine Wachhütte, um an die Felsen heranzukommen.",
            "Build a guard hut there to reach the rocks.",
            "Costruisci lì un corpo di guardia per raggiungere le rocce.",
            "Construis un poste de garde là-bas pour atteindre les rochers.",
            "Construye allí un puesto de guardia para llegar a las rocas.",
            "Bouw daar een wachthuis om bij de rotsen te komen.");
        present(item.lineKey ?? item.key);
        if (item.key === "missionGoals") {
            guide(document.querySelector('[data-hud="stats"]'),"stats");
            if (!step) { close(); return false; }
        }
        return true;
    }
    return {lang, show, close, active:key=>!!hint && (!key || hint.key === key), point, update, buildMenu};
}

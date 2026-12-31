import { backButton } from "./menu-back.js";
import { browserText } from "./language.js";
import { portraitByIndex } from "./avatar.js";
import { friendName, friendPortrait, text } from "./friends-ui.js";

// A conversation belongs to a profile pair. It never uses the room, the map
// renderer or the replay queue. Keep the dialog above the existing panel so
// its search, selection, scroll position and any running match stay intact.
export function directChat({sheets,notifyChat,refresh,request}) {
    const dialog = document.createElement("dialog");
    dialog.id = "direct-overlay";
    dialog.setAttribute("aria-labelledby","direct-title");
    dialog.innerHTML = `
        <section class="game-menu" id="direct-panel">
            <header><span class="direct-face" hidden></span><h2 id="direct-title" dir="auto"></h2>
                <button class="hub-close" type="button" id="direct-close">×</button></header>
            <div id="direct-list" hidden></div>
            <div id="direct-log" role="log" aria-live="polite" tabindex="0"></div>
            <small role="status"></small>
            <form><input id="direct-input" required dir="auto" maxlength="240" autocomplete="off" enterkeyhint="send">
                <button id="direct-send" type="submit" disabled></button></form>
        </section>`;
    document.getElementById("stage").append(dialog);
    const get = selector=>dialog.querySelector(selector);
    const title = get("h2"), face = get(".direct-face"), close = get("#direct-close");
    const log = get("#direct-log"), list = get("#direct-list"), status = get("small");
    const form = get("form"), input = get("input"), send = get("#direct-send");
    const back = backButton(goBack);
    back.id = "direct-back";
    get("header").prepend(back);

    const menu = document.createElement("button"), alert = document.createElement("button");
    menu.id = "direct-open";
    menu.innerHTML = '<svg aria-hidden="true" width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"><path d="M5 4h14a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2h-8l-6 4v-4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2Z"/><path d="M7 10.8h2m2 0h2m2 0h2"/></svg>';
    alert.id = "direct-alert";
    for (const control of [menu,alert]) {
        control.type = "button";
        control.hidden = true;
        control.setAttribute("aria-haspopup","dialog");
    }
    document.getElementById("menu-clock").after(menu);
    document.querySelector("#mail-dock [data-hud=game]").before(alert);
    let people = [], current, caller, disposed = false, previous, timer;
    const drafts = new Map();

    function fit() {
        if (!dialog.open) return;
        const viewport = window.visualViewport;
        if (!viewport) return;
        const bottom = atEnd();
        const full = Math.max(innerHeight,document.documentElement.clientHeight);
        const keyboard = full - viewport.height * viewport.scale > 80;
        // Leave the iOS accessory bar clear even when Safari pans after focus.
        // Some tablets report no keyboard at all until the first pan.
        const typing = document.activeElement === input && matchMedia("(pointer:coarse)").matches;
        const height = keyboard ? viewport.height - Math.min(80,viewport.height/4) :
            typing ? Math.min(viewport.height,Math.max(156,full*.48)) : viewport.height;
        dialog.classList.toggle("compact",height < 320);
        dialog.style.top = (viewport.height >= full-1 ? 0 : viewport.offsetTop) + "px";
        dialog.style.height = height + "px";
        if (bottom) log.scrollTop = log.scrollHeight;
    }
    function show() {
        close.setAttribute("aria-label",browserText("Schliessen","Close"));
        back.title = browserText("Zurück","Back");
        back.setAttribute("aria-label",back.title);
        if (!dialog.open) dialog.showModal();
        fit();
    }
    function leave() {
        clearTimeout(timer);
        current = null;
        log.replaceChildren();
        status.textContent = "";
        input.value = "";
    }
    function dismiss() {
        leave();
        dialog.close();
        // An unread-count change may have replaced the original button.
        const target = caller?.isConnected && !caller.hidden ? caller :
            caller?.id === "direct-alert" ? document.querySelector("#mail-dock [data-hud=game]") :
            [...document.querySelectorAll(".friend-chat")].find(b=>b.friendId===caller?.friendId && b.getClientRects().length);
        target?.focus({preventScroll:true});
        caller = null;
    }
    function goBack() {
        if (!current || caller?.classList.contains("friend-chat")) return dismiss();
        const id = current.id;
        showFriends();
        [...list.children].find(button=>button.friendId===id)?.focus();
    }
    function drawList() {
        const selected = document.activeElement?.friendId;
        const rows = people.map(person=>{
            const button = friendPortrait(sheets,person,p=>open(p));
            const name = document.createElement("bdi");
            name.textContent = friendName(person);
            button.append(name);
            return button;
        });
        list.replaceChildren(...rows);
        if (selected) rows.find(b=>b.friendId===selected)?.focus({preventScroll:true});
    }
    function showFriends() {
        leave();
        face.hidden = back.hidden = log.hidden = form.hidden = true;
        title.textContent = text("friends");
        list.hidden = false;
        drawList();
        show();
        list.firstChild?.focus({preventScroll:true});
        refresh();
    }
    menu.onclick = () => { caller = menu; showFriends(); };
    alert.onclick = event => {
        event.stopPropagation();
        const peer = people.find(p=>p.unread);
        if (peer) open(peer,alert);
    };
    close.onclick = dismiss;
    dialog.onclick = event=>{ if (event.target === dialog) dismiss(); };
    dialog.oncancel = event=>{ event.preventDefault(); goBack(); };
    dialog.onkeydown = dialog.onkeyup = event=>event.stopPropagation();

    function header(person) {
        title.textContent = friendName(person);
        face.replaceChildren(portraitByIndex(sheets,person.avatar));
        presence(person.online);
    }
    function presence(online) {
        face.dataset.online = !!online;
        face.title = text(online ? "online" : "away");
        face.setAttribute("aria-label",face.title);
    }
    function open(person,origin) {
        if (disposed || !people.some(p=>p.id === person.id)) return;
        if (origin) caller = origin;
        leave();
        current = {id:person.id,read:0,last:0,version:0};
        list.hidden = true;
        face.hidden = back.hidden = log.hidden = form.hidden = false;
        header(person);
        input.placeholder = text("message");
        input.setAttribute("aria-label",input.placeholder);
        input.value = drafts.get(person.id)?.text || "";
        send.textContent = text("send");
        syncSend();
        show();
        (matchMedia("(pointer:coarse)").matches ? back : input).focus({preventScroll:true});
        poll();
    }
    const atEnd = ()=>log.scrollHeight-log.scrollTop-log.clientHeight < 16;
    function draw(data,chat) {
        presence(data.online);
        chat.cursor = data.cursor;
        if (!data.messages) return markRead();
        const first = data.messages[0]?.id || 0, last = data.messages.at(-1)?.id || 0;
        const changed = last !== chat.last || first !== chat.first;
        const replaced = !changed && data.messages.some((m,i)=>log.children[i]?.textContent !== m.text ||
            log.children[i]?.classList.contains("mp-own") !== m.mine);
        if (changed || replaced) {
            if (replaced || last < chat.last) chat.read = 0;
            const follow = atEnd();
            const fragment = document.createDocumentFragment();
            for (const message of data.messages) {
                const bubble = document.createElement("p");
                if (message.mine) bubble.className = "mp-own";
                const body = document.createElement("bdi");
                body.textContent = message.text;
                bubble.append(body);
                fragment.append(bubble);
            }
            chat.first = first;
            chat.last = last;
            chat.incoming = data.messages.findLast(m=>!m.mine)?.id || 0;
            log.replaceChildren(fragment);
            if (follow || data.messages.at(-1)?.mine) log.scrollTop = log.scrollHeight;
        }
        markRead();
    }
    async function markRead() {
        const chat = current;
        if (!chat || chat.reading || !chat.incoming || chat.read >= chat.incoming || document.hidden || !atEnd()) return;
        chat.reading = true;
        const through = chat.incoming;
        try {
            await request("read",{id:chat.id,through});
            chat.read = through;
            if (!disposed) refresh();
        } catch { /* Retry only while the conversation is visible. */ }
        finally { chat.reading = false; }
    }
    log.onscroll = markRead;
    function syncSend() {
        const busy = current?.sending;
        send.disabled = !!busy || !input.value.trim();
        if (busy) send.setAttribute("aria-busy","true");
        else send.removeAttribute("aria-busy");
    }
    input.oninput = () => {
        if (!current) return;
        if (input.value) drafts.set(current.id,{text:input.value});
        else drafts.delete(current.id);
        status.textContent = "";
        syncSend();
    };
    function failure(error) {
        if (["missing","conflict","auth"].includes(error.message)) {
            dismiss();
            refresh();
            return;
        }
        status.textContent = text(error.message === "limited" ? "limited" : error.message === "invalid" ? "plain" : "offline");
    }
    async function poll() {
        clearTimeout(timer);
        const chat = current;
        if (!chat || document.hidden || chat.sending || chat.polling) return;
        chat.polling = true;
        const version = chat.version;
        try {
            const data = await request("messages",{id:chat.id,cursor:chat.cursor || ""});
            if (current !== chat || chat.version !== version) return;
            if (status.textContent === text("offline")) status.textContent = "";
            draw(data,chat);
        } catch (error) {
            if (current === chat && chat.version === version) failure(error);
        } finally {
            chat.polling = false;
            if (current === chat && !chat.sending) timer = setTimeout(poll,2000);
        }
    }
    form.onsubmit = async event=>{
        event.preventDefault();
        const chat = current, value = input.value.trim();
        if (!chat || !value || chat.sending) return;
        if (/\[\s*map\b/i.test(value)) { status.textContent = text("plain"); return; }
        clearTimeout(timer);
        chat.version++;
        chat.sending = true;
        syncSend();
        status.textContent = "";
        const draft = drafts.get(chat.id) || {text:input.value};
        draft.nonce ??= Array.from(crypto.getRandomValues(new Uint8Array(16)),b=>b.toString(16).padStart(2,"0")).join("");
        drafts.set(chat.id,draft);
        try {
            const data = await request("message",{id:chat.id,text:value,nonce:draft.nonce});
            if (drafts.get(chat.id) === draft) {
                drafts.delete(chat.id);
                if (current?.id === chat.id) input.value = "";
            }
            if (current === chat) draw(data,chat);
        } catch (error) {
            if (current === chat) failure(error);
        } finally {
            if (current === chat) {
                chat.sending = false;
                syncSend();
                timer = setTimeout(poll,1600);
            }
        }
    };

    function update(friends) {
        const unread = friends.find(p=>p.unread);
        if (previous && friends.some(p=>p.id!==current?.id && p.unread > (previous.get(p.id) || 0))) notifyChat?.();
        previous = new Map(friends.map(p=>[p.id,p.unread]));
        for (const id of drafts.keys()) if (!previous.has(id)) drafts.delete(id);
        people = friends;
        menu.hidden = !people.length;
        menu.title = text("friends");
        menu.setAttribute("aria-label",menu.title);
        alert.hidden = !unread;
        if (unread) {
            alert.replaceChildren(portraitByIndex(sheets,unread.avatar));
            alert.dataset.unread = people.reduce((n,p)=>n+p.unread,0);
            alert.title = text("chat")+" · "+friendName(unread);
            alert.setAttribute("aria-label",alert.title);
        }
        if (!dialog.open) return;
        const person = people.find(p=>p.id===current?.id);
        if (!people.length || current && !person) dismiss();
        else if (person) header(person);
        else drawList();
    }
    function visible() { if (!document.hidden) poll(); }
    const listeners = new AbortController();
    const options = {signal:listeners.signal};
    document.addEventListener("visibilitychange",visible,options);
    input.onfocus = input.onblur = ()=>requestAnimationFrame(fit);
    window.visualViewport?.addEventListener("resize",fit,options);
    window.visualViewport?.addEventListener("scroll",fit,options);
    function dispose() {
        disposed = true;
        listeners.abort();
        if (dialog.open) dismiss();
        dialog.remove();
        menu.remove();
        alert.remove();
        drafts.clear();
    }
    return {open,update,dispose};
}


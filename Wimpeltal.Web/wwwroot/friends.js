import { credential, syncNow } from "./save-sync.js";
import { friendsUI } from "./friends-ui.js";
import { directChat } from "./direct-chat.js";
import { appAtRest } from "./screen-mode.js";

// A single controller owns the profile and waiting-room views. No identifiers,
// names, searches or invitations are stored in browser storage.
export function installFriends({sheets, navigate, call, notifyChat}) {
    const badge = document.querySelector("#front-menu [data-menu=profile]");
    let direct, account, last = "", revision = 0, loading, expire;
    function publish(data) {
        const count = data.incoming.length + data.invites.length +
            (direct ? data.friends.reduce((sum,p)=>sum+(p.unread || 0),0) : 0);
        if (count) badge.dataset.requests = count;
        else delete badge.dataset.requests;
        const {friends,incoming,outgoing,invites,sent} = data;
        const snapshot = {friends,incoming,outgoing,invites,sent};
        clearTimeout(expire);
        // No green dots left behind if this device loses its connection.
        if (direct && friends.some(p=>p.online)) expire = setTimeout(()=>publish({
            ...snapshot,friends:friends.map(p=>({...p,online:false}))
        }),35000);
        const key = JSON.stringify(snapshot);
        if (key === last) return;
        last = key;
        direct?.update(friends);
        document.dispatchEvent(new CustomEvent("wimpeltal-friends",{detail:snapshot}));
    }
    async function request(action, value) {
        const key = account;
        if (!key || key !== credential()) throw Error("auth");
        if (action === "cancel") action = "decline";
        if (action === "list" && loading) return loading;
        // An invite sent directly from the profile can coincide with the
        // initial list fetch in the newly opened waiting room.
        if (action === "invite" && loading) await loading.catch(()=>{});
        const read = action === "list" || action === "search";
        if (!read) loading = null;
        const current = read ? revision : ++revision;
        const task = (async()=>{
            if (action === "request")
                await Promise.race([syncNow(), new Promise(resolve=>setTimeout(resolve,1500))]);
            const args = action === "list" ? (direct ? {presence:true} : {}) :
                action === "search" ? {query:value} : {id:value};
            const data = await call(key,action,args,"friends");
            if (key !== account || current !== revision) throw Error("conflict");
            if (action !== "search") publish(data);
            return data;
        })();
        if (action === "list") loading = task;
        try { return await task; }
        catch (error) {
            // A newly mounted panel may still be empty even if the next
            // successful response equals the last one published elsewhere.
            if (action === "list" && key === account && current === revision) last = "";
            throw error;
        }
        finally { if (loading === task) loading = null; }
    }
    function view(lobby) {
        if (!account) return document.createDocumentFragment();
        const key = account;
        const perform = (action,value)=>{
            if (key !== account) throw Error("auth");
            return request(action,value);
        };
        return friendsUI({sheets,lobby,request:perform,chat:direct?.open,
            async invite(id) {
                if (lobby === true) return perform("invite",id);
                return navigate(key,"host",{},()=>perform("invite",id));
            },
            async join(id) {
                const data = await perform("join",id);
                if (!data.code) throw Error("missing");
                return navigate(key,"join",{code:data.code});
            }
        });
    }
    function refresh() {
        if (!account || document.hidden || appAtRest()) return;
        if (direct || ["#front-menu",".game-profile","#mp-lobby"].some(s=>document.querySelector(s)?.getClientRects().length))
            request("list").catch(()=>{});
    }
    function connect(available,withChat) {
        const next = available && credential();
        const active = !!next && withChat;
        if (account === next && !!direct === active) return;
        clearTimeout(expire);
        direct?.dispose();
        account = next;
        direct = active ? directChat({sheets,notifyChat,refresh,
            request:(action,args)=>call(next,action,args,"friends")}) : null;
        revision++;
        last = "";
        loading = null;
        delete badge.dataset.requests;
        const host = document.querySelector("#profile-friends");
        if (host) host.replaceChildren(view(false));
        refresh();
    }
    setInterval(refresh,10000);
    document.addEventListener("visibilitychange",refresh);
    window.addEventListener("online",refresh);
    // The guests of a loaded match need not be friends.
    return {connect,view,refresh,invite:id=>request("invite",id)};
}

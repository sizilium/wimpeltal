// The service snapshots its own ordered command log. No solo save, recovery
// slot, chat or device credential is ever sent as part of the snapshot.
export function onlineSaves({request, current, run, credential, id}) {
    let pending;

    async function store(name) {
        const {owner,room} = current();
        if (!owner || room?.phase !== "playing" || room.seat !== 0) throw Error("auth");
        // Pin one confirmed tick for every retry, including a lost HTTP reply.
        const args = {room:room.room,name,id:id(),tick:room.tick};
        const deadline = performance.now() + 60000;
        let delay = 500;
        while (current().owner === owner && current().room?.room === args.room) {
            try {
                const data = await request(owner,"save",args);
                if (!data.saves.some(s=>s.id===args.id)) throw Error("missing");
                return true;
            } catch (error) {
                if (["missing","auth","capacity","invalid","version","busy","conflict"].includes(error.message))
                    throw error;
                if (performance.now()+delay >= deadline) throw Error("offline");
                await new Promise(resolve=>setTimeout(resolve,delay));
                delay = Math.min(delay*2,4000);
            }
        }
        throw Error("missing");
    }

    return {
        async saves() {
            return (await request(credential(),"saves",{})).saves;
        },
        save(name) {
            const source = current().room.room;
            if (pending?.source !== source) {
                const job = {source};
                job.done = store(name).finally(()=>{ if (pending === job) pending = null; });
                pending = job;
            }
            return pending.done;
        },
        get saving() { return !!pending && pending.source === current().room?.room; },
        load:slot=>run("load",{id:slot}),
        async remove(slot) {
            const data = await request(credential(),"delete",{id:slot});
            return !data.saves.some(s=>s.id===slot);
        }
    };
}

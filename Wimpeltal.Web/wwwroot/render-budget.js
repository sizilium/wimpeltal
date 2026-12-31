// A phone in portrait sees only the centre of the same 960 x 640 world.
// Keep the projection and input coordinates, allocate only visible pixels.
// `mobile` picks the density steps (device class); `cover` says whether the
// canvas box crops the logical map (object-fit: cover, the phone layout).
// Only the visible crop is rendered, and the minimap frame follows it, on any
// device: a touch PC in a phone-sized window crops like a phone.
export function rasterSize(width, height, box, scale, dpr, limit, mobile, quality, cover = mobile) {
    const density = Math.min(limit, (mobile ? [1, 1.5, 2] : [1, 2, 4])[quality], Math.max(1, scale * dpr));
    const fullWidth = Math.round(width * density), fullHeight = Math.round(height * density);
    const trim = (size, visible) => cover && scale > 0
        ? Math.max(0, Math.floor((size - visible / scale) * density / 2)) : 0;
    const left = trim(width, box.width), top = trim(height, box.height);
    return {
        width: fullWidth - 2 * left, height: fullHeight - 2 * top,
        fullWidth, fullHeight, left, top,
        cropX: Math.floor(left / density), cropY: Math.floor(top / density)
    };
}

export class RenderBudget {
    constructor(mobile, memory, cores, maxTexture) {
        this.mobile = mobile;
        // A privacy-limited core count alone says little: Firefox with
        // fingerprint protection reports two cores and no browser but
        // Chromium reports RAM. Without a RAM hint, start balanced and let
        // the sustained frame times decide, on phones and on PCs.
        const known = memory > 0;
        this.weak = maxTexture <= 4096 || memory <= 2 || known && cores <= 2 || mobile && memory <= 4;
        this.uncertain = !mobile && !this.weak && !known && !(cores > 2);
        this.automatic = this.weak ? 0 : this.uncertain || mobile && !(memory >= 8 && cores >= 8) ? 1 : 2;
        this.preference = "auto";
        try {
            const saved = localStorage.getItem("wimpeltal.graphics");
            if (["low","medium","high"].includes(saved)) this.preference = saved;
        } catch {}
        this.reset();
    }

    get quality() {
        return this.preference === "auto" ? this.automatic : ["low", "medium", "high"].indexOf(this.preference);
    }

    choose(value) {
        if (["auto", "low", "medium", "high"].includes(value)) this.preference = value;
        this.reset();
    }

    reset() {
        this.next = 0;
        this.last = 0;
        this.since = 0;
        this.frames = 0;
        this.slowWindows = 0;
        this.boostReliefUntil = 0;
    }

    // Only thin out rendering under sustained load. The game loop measures
    // elapsed time independently and multiplayer still pumps every callback.
    frameCost(now, ms, fast) {
        if (!fast) this.boostReliefUntil = 0;
        else if ((this.weak || this.quality === 0) && ms > 30)
            this.boostReliefUntil = now + 1000;
    }

    due(now, menu) {
        if (!this.mobile && !this.weak && this.quality > 0) return true;
        // The device limit still applies if a weak laptop selects high detail.
        const limited = this.weak || (this.mobile && !this.quality);
        const interval = 1000 / (menu || now < this.boostReliefUntil ? 15 : limited ? 20 : 30);
        // Preserve the fractional phase on 60/90/120 Hz displays. Skip
        // missed deadlines after stalls instead of drawing catch-up frames.
        // Allow small timestamp jitter around a refresh boundary without
        // drifting the deadlines or increasing the average frame rate.
        if (now + 2 < this.next) return false;
        if (!this.next || now - this.next >= interval) this.next = now;
        this.next += interval;
        return true;
    }

    // Unknown or optimistic device hints: step down for this session only
    // after two sustained slow periods. Ignore loading and hidden tabs.
    observe(now, playing) {
        if (!(this.mobile || this.uncertain) || this.weak || this.preference !== "auto") return;
        const gap = now - this.last;
        this.last = now;
        if (!playing || !this.since || gap > 3500) {
            this.since = playing ? now : 0;
            this.frames = this.slowWindows = 0;
            return;
        }
        this.frames++;
        const elapsed = now - this.since;
        if (elapsed < 2500) return;
        this.slowWindows = this.frames * 1000 < 23 * elapsed ? this.slowWindows + 1 : 0;
        if (this.slowWindows >= 2) {
            this.automatic = Math.max(0, this.automatic - 1);
            this.weak = this.automatic === 0;
            this.slowWindows = 0;
        }
        this.since = now;
        this.frames = 0;
    }
}

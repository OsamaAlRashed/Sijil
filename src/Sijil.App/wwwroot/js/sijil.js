// Small helpers the Razor components call through JS interop.
window.sijil = {
    // Largest font size (px) at which the element's text fits its box without scrolling.
    fitText(element, min, max) {
        if (!element) return 0;
        let lo = min, hi = max;
        element.style.fontSize = hi + "px";
        if (element.scrollHeight <= element.clientHeight + 1) return hi;
        for (let i = 0; i < 14; i++) {
            const mid = (lo + hi) / 2;
            element.style.fontSize = mid + "px";
            if (element.scrollHeight <= element.clientHeight + 1) lo = mid; else hi = mid;
        }
        element.style.fontSize = lo + "px";
        return lo;
    },

    // Fits every [data-fit] box inside root to one shared size (facing pages match, like print).
    // Same search as fitText, but a size only passes if it fits in every box.
    fitPages(root, min, max) {
        if (!root) return 0;
        const boxes = [...root.querySelectorAll("[data-fit]")];
        if (boxes.length === 0) return 0;
        const fits = size => {
            boxes.forEach(b => b.style.fontSize = size + "px");
            return boxes.every(b => b.scrollHeight <= b.clientHeight + 1);
        };
        if (fits(max)) return max;
        let lo = min, hi = max;
        for (let i = 0; i < 14; i++) {
            const mid = (lo + hi) / 2;
            if (fits(mid)) lo = mid; else hi = mid;
        }
        fits(lo);
        return lo;
    },

    // Two facing pages when the screen is wide and landscape (tablet, laptop, phone turned sideways with room).
    isWide: () => window.innerWidth >= 820 && window.innerWidth > window.innerHeight * 1.15,

    // Horizontal swipes on the element call back OnSwipe(+1 | -1); refits on resize call OnResize().
    // +1 is a swipe to the right: in a mushaf the next page lies to the left, so that turns forward.
    watchPage(element, dotnet) {
        if (!element) return;
        let x = 0, y = 0, t = 0;
        element.addEventListener("touchstart", e => {
            const p = e.changedTouches[0]; x = p.clientX; y = p.clientY; t = Date.now();
        }, { passive: true });
        element.addEventListener("touchend", e => {
            const p = e.changedTouches[0];
            const dx = p.clientX - x, dy = p.clientY - y;
            if (Math.abs(dx) > 60 && Math.abs(dx) > Math.abs(dy) * 1.5 && Date.now() - t < 800)
                dotnet.invokeMethodAsync("OnSwipe", dx > 0 ? 1 : -1);
        }, { passive: true });
        let pending;
        const onResize = () => { clearTimeout(pending); pending = setTimeout(() => dotnet.invokeMethodAsync("OnResize"), 120); };
        window.addEventListener("resize", onResize);
        element._sijilCleanup = () => window.removeEventListener("resize", onResize);
    },

    unwatchPage(element) {
        if (element && element._sijilCleanup) element._sijilCleanup();
    },

    // "light", "dark", or "" to follow the system. Kept in localStorage so the next start paints the right theme at once.
    setTheme(theme) {
        if (theme) document.documentElement.dataset.theme = theme; else delete document.documentElement.dataset.theme;
        try { localStorage.setItem("sijil.theme", theme || ""); } catch { /* storage can be unavailable */ }
    },

    // Focus a text box with the caret at the end, so the keyboard opens ready to type after what's there.
    focusEnd(id) {
        const el = document.getElementById(id);
        if (!el) return;
        el.focus();
        const end = el.value.length;
        try { el.setSelectionRange(end, end); } catch { }
    },

    // One player for recitation. Calls back OnAudioEnded / OnAudioError on the component that started it.
    audio: {
        el: null, owner: null,
        play(url, owner) {
            if (!this.el) {
                this.el = new Audio();
                this.el.preload = "auto";
                this.el.addEventListener("ended", () => this.owner && this.owner.invokeMethodAsync("OnAudioEnded"));
                this.el.addEventListener("error", () => this.owner && this.owner.invokeMethodAsync("OnAudioError"));
            }
            this.owner = owner;
            this.el.src = url;
            return this.el.play().then(() => true).catch(() => false);
        },
        pause() { if (this.el) this.el.pause(); },
        resume() { return this.el ? this.el.play().then(() => true).catch(() => false) : false; },
        stop() { if (this.el) { this.el.pause(); this.el.removeAttribute("src"); this.el.load(); } this.owner = null; },
        preload(url) { const a = new Audio(); a.preload = "auto"; a.src = url; }
    },

    /** Pictures for notes: pasted, picked, or read from the clipboard; always shrunk before they reach .NET. */
    images: {
        maxSide: 1600,
        quality: 0.82,

        /** Any image (Blob or data URL) → { type, data } as a JPEG (PNG if it has transparency and is small). */
        async shrink(source) {
            const url = typeof source === "string" ? source : URL.createObjectURL(source);
            try {
                const img = await new Promise((ok, fail) => { const i = new Image(); i.onload = () => ok(i); i.onerror = fail; i.src = url; });
                const scale = Math.min(1, this.maxSide / Math.max(img.naturalWidth, img.naturalHeight));
                const canvas = document.createElement("canvas");
                canvas.width = Math.max(1, Math.round(img.naturalWidth * scale));
                canvas.height = Math.max(1, Math.round(img.naturalHeight * scale));
                const ctx = canvas.getContext("2d");
                ctx.fillStyle = "#fff";
                ctx.fillRect(0, 0, canvas.width, canvas.height);
                ctx.drawImage(img, 0, 0, canvas.width, canvas.height);
                const dataUrl = canvas.toDataURL("image/jpeg", this.quality);
                return { type: "image/jpeg", data: dataUrl.substring(dataUrl.indexOf(",") + 1) };
            } finally {
                if (typeof source !== "string") URL.revokeObjectURL(url);
            }
        },

        /** Same as shrink, as "type,base64" (a plain string crosses to .NET without any JSON). */
        async shrinkText(source) { const r = await this.shrink(source); return r.type + "," + r.data; },

        async send(dotnet, blob) {
            try { const r = await this.shrink(blob); await dotnet.invokeMethodAsync("AddImage", r.type, r.data); }
            catch { await dotnet.invokeMethodAsync("ImageFailed"); }
        },

        /** Pasting into the note (keyboard paste, long-press paste) picks up pictures; text pastes as usual. */
        watch(element, dotnet) {
            element._sijilPaste = e => {
                const files = [...(e.clipboardData?.items ?? [])].filter(i => i.kind === "file" && i.type.startsWith("image/")).map(i => i.getAsFile());
                if (files.length === 0) return;
                e.preventDefault();
                files.forEach(f => this.send(dotnet, f));
            };
            element.addEventListener("paste", element._sijilPaste);
        },

        unwatch(element) {
            if (element?._sijilPaste) element.removeEventListener("paste", element._sijilPaste);
        },

        /** Opens the gallery / file picker. */
        pick(dotnet) {
            const input = document.createElement("input");
            input.type = "file";
            input.accept = "image/*";
            input.multiple = true;
            input.onchange = () => [...input.files].forEach(f => this.send(dotnet, f));
            input.click();
        },

        /** The web clipboard (desktop): true if it held a picture. */
        async fromClipboard(dotnet) {
            try {
                if (!navigator.clipboard?.read) return false;
                let found = false;
                for (const item of await navigator.clipboard.read()) {
                    const type = item.types.find(t => t.startsWith("image/"));
                    if (type) { found = true; await this.send(dotnet, await item.getType(type)); }
                }
                return found;
            } catch { return false; }
        }
    },

    keepAwake: async on => {
        try {
            if (on && "wakeLock" in navigator) window._sijilLock = await navigator.wakeLock.request("screen");
            else if (window._sijilLock) { await window._sijilLock.release(); window._sijilLock = null; }
        } catch { /* not supported or denied: the screen just follows the system timeout */ }
    }
};

// Paint the saved theme before Blazor starts, so there's no flash of the wrong one.
try { const t = localStorage.getItem("sijil.theme"); if (t) document.documentElement.dataset.theme = t; } catch { }

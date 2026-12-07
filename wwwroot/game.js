import { playEffects, playRevoltSound, playTaxSound } from "./battle-audio.js";

const saveKey = `blackwake:campaign:atlantic:${new URL(".", import.meta.url).pathname}`;

function campaignKey(captainId) {
    if (!captainId) throw new Error("Sign in to load a campaign.");
    return saveKey + "supabase:" + captainId;
}

export function load(captainId) {
    return localStorage.getItem(campaignKey(captainId));
}

export function save(json, captainId) {
    localStorage.setItem(campaignKey(captainId), json);
}

export function crewDeparture(walkPlank) {
    playEffects([walkPlank ? "plank" : "honor"]);
}

export function taxCollected(revolt) {
    if (revolt) void playRevoltSound();
    else void playTaxSound();
}

export function showPortShop(dialog, dotnet) {
    dialog.addEventListener("close", () => void dotnet.invokeMethodAsync("OnDialogClosed"), { once: true });
    dialog.showModal();
}

export function steering(arena, dotnet) {
    const keys = new Set();
    const directions = { ArrowUp: -1, w: -1, ArrowDown: 1, s: 1 };
    const listeners = new AbortController();
    const options = { signal: listeners.signal };
    let direction = 0;

    function sendDirection() {
        const next = Math.sign([...keys].reduce((sum, key) => sum + directions[key], 0));
        if (next === direction) return;
        direction = next;
        void dotnet.invokeMethodAsync("SetDirection", direction);
    }

    window.addEventListener("keydown", event => {
        const key = event.key.length === 1 ? event.key.toLowerCase() : event.key;
        if (event.altKey || event.ctrlKey || event.metaKey ||
            event.target instanceof HTMLInputElement) return;
        if (!Object.hasOwn(directions, key)) return;
        event.preventDefault();
        keys.add(key);
        sendDirection();
    }, options);
    window.addEventListener("keyup", event => {
        keys.delete(event.key.length === 1 ? event.key.toLowerCase() : event.key);
        sendDirection();
    }, options);
    window.addEventListener("blur", () => {
        keys.clear();
        sendDirection();
    }, options);
    arena.addEventListener("pointerdown", event => {
        const transform = arena.getScreenCTM();
        if (!transform) return;
        const point = new DOMPoint(event.clientX, event.clientY).matrixTransform(transform.inverse());
        void dotnet.invokeMethodAsync("Steer", point.y);
    }, options);

    return { playEffects, dispose: () => listeners.abort() };
}

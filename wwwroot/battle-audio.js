const settingsKey = `blackwake:effects:v1:${new URL(".", import.meta.url).pathname}`;
const sounds = new Map();
const samples = new Map();
const decoding = new Map();
const mixLevels = {
    cannon: .61, splash: .64, explosion: .92, honor: .68, plank: .76,
    lightning: .82, poison: .74, kraken: .78, barrels: .82, skeletons: .53, coins: .92
};
let context;
let resume;
let master;
let volume = 60;
let muted = false;

function applyVolume() {
    master?.gain.setTargetAtTime(muted ? 0 : volume / 100, context.currentTime, .02);
}

function prepareSamples() {
    if (samples.size) return;
    for (const name of Object.keys(mixLevels)) {
        const data = fetch(new URL(`audio/effects/${name}.wav`, import.meta.url))
            .then(response => response.ok ? response.arrayBuffer() : null)
            .catch(() => null);
        samples.set(name, data);
    }
}

function unlock(event) {
    if (!event.isTrusted) return;
    const Audio = window.AudioContext || window.webkitAudioContext;
    if (!Audio) return;
    if (!context) {
        context = new Audio();
        master = context.createGain();
        master.gain.value = muted ? 0 : volume / 100;
        master.connect(context.destination);
        for (const [name, data] of samples) {
            const decoded = data.then(bytes => bytes ? context.decodeAudioData(bytes) : null)
                .then(buffer => { if (buffer) sounds.set(name, buffer); })
                .catch(() => {});
            decoding.set(name, decoded);
        }
    }
    if (context.state !== "running" && context.state !== "closed") resume = context.resume().catch(() => {});
}

export async function playTaxSound() {
    if (!context || muted || !volume) return;
    await Promise.all([resume, decoding.get("coins")]);
    playEffects(["coins"]);
}

export function mount(settings) {
    const slider = settings.querySelector("[data-effect-volume]");
    const button = settings.querySelector("[data-effect-mute]");
    const listeners = new AbortController();
    const options = { signal: listeners.signal };
    try {
        const saved = JSON.parse(localStorage.getItem(settingsKey));
        if (Number.isFinite(saved?.volume)) volume = Math.max(0, Math.min(100, saved.volume));
        muted = saved?.muted === true;
    } catch { /* Audio settings stay available when storage is disabled. */ }

    function updateButton() {
        button.textContent = muted ? "Unmute effects" : "Mute effects";
        button.setAttribute("aria-pressed", String(muted));
    }

    function save() {
        try {
            localStorage.setItem(settingsKey, JSON.stringify({ volume, muted }));
        } catch { /* Keep the settings for the current session. */ }
    }

    slider.value = volume;
    updateButton();
    applyVolume();
    prepareSamples();
    slider.addEventListener("input", () => {
        volume = Number(slider.value);
        applyVolume();
    }, options);
    slider.addEventListener("change", save, options);
    button.addEventListener("click", () => {
        muted = !muted;
        updateButton();
        applyVolume();
        save();
    }, options);
    document.addEventListener("click", unlock, { ...options, capture: true });
    document.addEventListener("keydown", unlock, options);
    return { dispose: () => listeners.abort() };
}

export function playEffects(events) {
    if (muted || !volume || context?.state !== "running") return;
    const counts = new Map();
    for (const name of events) counts.set(name, (counts.get(name) ?? 0) + 1);
    for (const [name, count] of counts) {
        const buffer = sounds.get(name);
        if (!buffer) continue;
        const voice = context.createBufferSource();
        const level = context.createGain();
        voice.buffer = buffer;
        voice.playbackRate.value = name === "explosion" ? 1 : .92 + Math.random() * .16;
        level.gain.value = Math.min(1, mixLevels[name] * Math.sqrt(count));
        voice.connect(level).connect(master);
        voice.addEventListener("ended", () => level.disconnect(), { once: true });
        voice.start();
    }
}

import { playlist } from "./playlist.js";

const preferencesKey = `blackwake:music:v1:${new URL("../", import.meta.url).pathname}`;

export function mount(player) {
    const audio = player.querySelector("audio");
    const title = player.querySelector("[data-track]");
    const volume = player.querySelector("[data-music-volume]");
    const mute = player.querySelector("[data-mute]");
    const skip = player.querySelector("[data-skip]");
    const start = player.querySelector("[data-start]");
    const listeners = new AbortController();
    const options = { signal: listeners.signal };
    let preferences = {};
    try {
        preferences = JSON.parse(localStorage.getItem(preferencesKey)) ?? {};
    } catch { /* Music also works when browser storage is unavailable. */ }

    let index = 0;
    let failedTracks = 0;
    let playAttempt = 0;
    let started = false;
    let context;
    let gain;
    audio.volume = .5;
    const supportsVolume = audio.volume === .5;

    volume.value = Number.isFinite(preferences.volume) ? preferences.volume : 35;
    audio.muted = preferences.muted === true;

    function applyVolume() {
        const level = Number(volume.value) / 100;
        if (gain) gain.gain.value = level;
        else audio.volume = level;
    }

    function updateMuteButton() {
        mute.setAttribute("aria-pressed", String(audio.muted));
        mute.textContent = audio.muted ? "Unmute" : "Mute";
    }

    function savePreferences() {
        try {
            localStorage.setItem(preferencesKey, JSON.stringify({ volume: Number(volume.value), muted: audio.muted }));
        } catch { /* Keep the current settings for this session. */ }
    }

    function loadTrack() {
        const track = playlist[index];
        title.textContent = track.title;
        title.title = track.title;
        audio.src = new URL(track.file, import.meta.url).href;
    }

    function play(fromGesture = false) {
        if (!supportsVolume && fromGesture && !context && window.AudioContext) {
            context = new AudioContext();
            gain = context.createGain();
            context.createMediaElementSource(audio).connect(gain).connect(context.destination);
            applyVolume();
        }
        if (fromGesture && context?.state === "suspended") void context.resume().catch(() => {});
        const attempt = ++playAttempt;
        void audio.play().then(() => {
            if (attempt !== playAttempt) return;
            start.hidden = true;
            started = true;
        }).catch(error => {
            if (attempt === playAttempt && error.name === "NotAllowedError") start.hidden = false;
        });
    }

    function advance(fromGesture = false) {
        if (playlist.length === 1 && !audio.error) audio.currentTime = 0;
        else {
            index = (index + 1) % playlist.length;
            loadTrack();
        }
        play(fromGesture);
    }

    applyVolume();
    updateMuteButton();
    if (!playlist.length) {
        title.textContent = "No tracks in the queue";
        volume.disabled = mute.disabled = skip.disabled = true;
        start.hidden = true;
        return { dispose() {} };
    }

    volume.addEventListener("input", applyVolume, options);
    volume.addEventListener("change", savePreferences, options);
    mute.addEventListener("click", () => {
        audio.muted = !audio.muted;
        updateMuteButton();
        savePreferences();
        if ((!started || (!supportsVolume && !context)) && !audio.error) play(true);
    }, options);
    skip.addEventListener("click", () => {
        failedTracks = 0;
        advance(true);
    }, options);
    start.addEventListener("click", () => {
        if (audio.error) {
            failedTracks = 0;
            start.textContent = "Start music";
            loadTrack();
        }
        play(true);
    }, options);

    function startOnInteraction(event) {
        if ((started && (supportsVolume || context)) || audio.error || !event.isTrusted ||
            event.target.closest?.("[data-start], [data-mute], [data-skip]")) return;
        if (event.type === "keydown" && (event.altKey || event.ctrlKey || event.metaKey ||
            !["Enter", " ", "ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown"].includes(event.key))) return;
        play(true);
    }

    document.addEventListener("click", startOnInteraction, { ...options, capture: true });
    document.addEventListener("keydown", startOnInteraction, { ...options, capture: true });
    audio.addEventListener("ended", () => advance(), options);
    audio.addEventListener("playing", () => { failedTracks = 0; }, options);
    audio.addEventListener("error", () => {
        if (++failedTracks < playlist.length) advance();
        else {
            title.textContent = "Music unavailable";
            start.textContent = "Retry music";
            start.hidden = false;
        }
    }, options);
    loadTrack();
    play();

    return {
        dispose() {
            listeners.abort();
            ++playAttempt;
            audio.pause();
            if (context) void context.close();
        }
    };
}

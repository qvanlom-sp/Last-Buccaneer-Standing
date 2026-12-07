const sessionKey = `blackwake:supabase-captain:${new URL(".", import.meta.url).pathname}`;
let configuration;
let session = null;
let lastScore = null;
let latestScore;
let write = Promise.resolve("");

async function service() {
    configuration ??= fetch(new URL("leaderboard-config.json", import.meta.url), {
        cache: "no-cache", signal: AbortSignal.timeout(5500)
    })
        .then(response => response.ok ? response.json() : null)
        .then(config => {
            if (!config?.projectUrl || !/^sb_publishable_[A-Za-z0-9_-]+$/.test(config.publishableKey)) return null;
            const url = new URL(config.projectUrl);
            if (url.protocol !== "https:" || url.pathname !== "/" || url.search || url.hash || url.username || url.password)
                return null;
            return { base: `${url.origin}/rest/v1/rpc`, key: config.publishableKey };
        }).catch(() => null);
    return configuration;
}

async function request(operation, body, keepalive = false) {
    const config = await service();
    if (!config) throw new Error("The account service is unavailable. Try again shortly.");
    let response;
    try {
        response = await fetch(`${config.base}/buccaneer_${operation}`, {
            method: body === undefined ? "GET" : "POST",
            headers: { apikey: config.key, ...(body === undefined ? {} : { "Content-Type": "application/json" }) },
            body: body === undefined ? undefined : JSON.stringify(body),
            cache: "no-store", credentials: "omit", redirect: "error", keepalive, signal: AbortSignal.timeout(5500)
        });
    } catch {
        throw new Error("The leaderboard service could not be reached. Try again shortly.");
    }
    if (response.status === 404) throw new Error("The leaderboard database has not been set up yet.");
    if (response.status === 429) throw new Error("Too many requests. Try again later.");
    if (!response.ok) throw new Error("The leaderboard service is temporarily unavailable.");
    return response;
}

export async function restoreAccount() {
    let saved = session;
    try { saved ??= JSON.parse(sessionStorage.getItem(sessionKey)); } catch { /* Continue with the in-memory session. */ }
    if (!saved) return ["", "", ""];
    if (typeof saved.token !== "string" || !/^[a-f0-9]{64}$/.test(saved.token)) {
        clearSession();
        return ["", "", "Your session ended. Sign in again to continue."];
    }
    try {
        const response = await request("session", { p_token: saved.token });
        const account = await response.json();
        if (!account?.captainId) {
            clearSession();
            return ["", "", "Your session ended. Sign in again to continue."];
        }
        if (session !== saved) session = { ...account, token: saved.token, expiresAt: saved.expiresAt };
        return [account.username, account.captainId, ""];
    } catch (error) { return ["", "", error.message]; }
}

export async function authenticate(username, passkey) {
    try {
        const response = await request("auth", { p_username: username, p_passkey: passkey });
        const account = await response.json();
        if (account.status === 401) return ["", "", "The username or passkey is incorrect."];
        if (account.status === 429) return ["", "", "Too many attempts. Try again later."];
        if (account.status === 400) return ["", "", "Enter a username of 1–64 characters and a four-digit passkey."];
        if (account.status !== 200) return ["", "", "The leaderboard service is temporarily unavailable."];
        session = { username: account.username, captainId: account.captainId, token: account.token, expiresAt: account.expiresAt };
        lastScore = null;
        try { sessionStorage.setItem(sessionKey, JSON.stringify(session)); } catch { /* Keep an in-memory session. */ }
        return [session.username, session.captainId, ""];
    } catch (error) { return ["", "", error.message]; }
}

export function signOut() {
    let token = session?.token;
    try { token ??= JSON.parse(sessionStorage.getItem(sessionKey))?.token; } catch { /* No saved session to revoke. */ }
    clearSession();
    if (token) void write.then(() => request("logout", { p_token: token })).catch(() => {});
}

function clearSession() {
    session = null;
    lastScore = null;
    try { sessionStorage.removeItem(sessionKey); } catch { /* Session memory is already cleared. */ }
}

export function publishScore(completion, day, netWorth, finished, runId) {
    const current = session;
    if (!current) return Promise.resolve("");
    const score = { completion, day, netWorth, finished, runId };
    latestScore = score;
    const signature = JSON.stringify(score);
    write = write.then(async () => {
        if (session !== current || signature === lastScore || (!finished && latestScore !== score)) return "";
        if (Date.parse(current.expiresAt) <= Date.now()) return "Sign in again to sync this captain’s score.";
        try {
            const response = await request("submit_score", {
                p_token: current.token, p_completion: completion, p_day: day, p_net_worth: netWorth,
                p_finished: finished, p_run_id: runId
            }, true);
            const status = await response.json();
            if (status === 401) return "Sign in again to sync this captain’s score.";
            if (status !== 204) return "Your score could not sync. Try again from the leaderboard.";
            if (session === current) lastScore = signature;
            return "";
        } catch (error) { return error.message; }
    });
    return write;
}

export function queueScore(completion, day, netWorth, finished, runId) {
    void publishScore(completion, day, netWorth, finished, runId);
}

export async function getLeaderboard() {
    try {
        const response = await request("leaderboard");
        return [await response.text(), ""];
    } catch (error) { return ["", error.message]; }
}

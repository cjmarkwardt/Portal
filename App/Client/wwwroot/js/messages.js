// What only the browser can do for messages: sending files straight from disk, and push.

// A larger file goes in parts this size, which is small enough for what stands in front of the portal.
const partSize = 8 * 1024 * 1024;

// No answer at all, or one from what stands in front while the portal is away.
const isPassing = status => status === 502 || status === 503 || status === 504 || (status >= 520 && status <= 524);

const wait = milliseconds => new Promise(done => setTimeout(done, milliseconds));

async function post(query, body) {
    const response = await fetch(`/api/messages/files?${query}`, {
        method: "POST",
        headers: { "X-Portal": "1", "Content-Type": "application/octet-stream" },
        body,
    });
    return { response, answer: await response.json().catch(() => null) };
}

// Tried again for some minutes, so that a send that breaks off goes on from the last part that arrived.
async function postPart(query, body) {
    for (let pause = 1000, waited = 0; ; waited += pause, pause = Math.min(pause * 2, 15000)) {
        try {
            const sent = await post(query, body);
            if (!isPassing(sent.response.status) || waited >= 300000) {
                return sent;
            }
        } catch (error) {
            if (waited >= 300000) {
                throw error;
            }
        }
        await wait(pause);
    }
}

async function sendParts(query, file) {
    const id = [...crypto.getRandomValues(new Uint8Array(16))].map(byte => byte.toString(16).padStart(2, "0")).join("");
    for (let offset = 0, setbacks = 0; ;) {
        const sent = await postPart(`${query}&upload=${id}&offset=${offset}&size=${file.size}`, file.slice(offset, offset + partSize));
        const received = sent.answer?.received;
        if (!sent.response.ok || received === undefined) {
            return sent;
        }
        if (received <= offset && ++setbacks > 10) {
            throw new Error("The file keeps being lost.");
        }
        offset = Math.min(received, file.size);
    }
}

export async function upload(input, to, limit) {
    const chosen = [...(input.files ?? [])];
    input.value = "";
    const files = [];
    let error = null;
    for (const file of chosen.slice(0, 10)) {
        if (limit > 0 && file.size > limit) {
            error = `${file.name} is too large.`;
            continue;
        }
        try {
            const query = `to=${encodeURIComponent(to)}&name=${encodeURIComponent(file.name)}`;
            const { response, answer } = file.size > partSize ? await sendParts(query, file) : await post(query, file);
            if (response.ok && answer) {
                files.push(answer);
            } else {
                error = answer?.error ?? `${file.name} was not taken.`;
            }
        } catch {
            error = `${file.name} did not arrive.`;
        }
    }
    return { files, error };
}

export function toEnd(element) {
    element.scrollTop = element.scrollHeight;
}

const toBytes = text => Uint8Array.from(atob(text.replace(/-/g, "+").replace(/_/g, "/")), letter => letter.charCodeAt(0));

const toText = buffer => buffer
    ? btoa(String.fromCharCode(...new Uint8Array(buffer))).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "")
    : "";

const described = subscription => ({
    endpoint: subscription.endpoint,
    p256dh: toText(subscription.getKey("p256dh")),
    auth: toText(subscription.getKey("auth")),
});

export function canPush() {
    return "serviceWorker" in navigator && "PushManager" in window && "Notification" in window;
}

async function current() {
    const registration = canPush() ? await navigator.serviceWorker.getRegistration("/") : null;
    return await registration?.pushManager.getSubscription() ?? null;
}

export async function subscription() {
    const found = await current();
    return found ? described(found) : null;
}

// Null when the user says no.
export async function subscribe(key) {
    if (await Notification.requestPermission() !== "granted") {
        return null;
    }
    await navigator.serviceWorker.register("/push.js");
    const registration = await navigator.serviceWorker.ready;
    let found = await registration.pushManager.getSubscription();
    // One made with another key, such as after the data was restored, would get nothing.
    if (found && toText(found.options.applicationServerKey) !== key) {
        await found.unsubscribe();
        found = null;
    }
    found ??= await registration.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: toBytes(key) });
    return described(found);
}

export async function unsubscribe() {
    await (await current())?.unsubscribe();
}

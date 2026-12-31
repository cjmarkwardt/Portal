// What only the browser can do for messages: sending files straight from disk, and push.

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
            const response = await fetch(`/api/messages/files?to=${encodeURIComponent(to)}&name=${encodeURIComponent(file.name)}`, {
                method: "POST",
                headers: { "X-Portal": "1", "Content-Type": "application/octet-stream" },
                body: file,
            });
            const answer = await response.json().catch(() => null);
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

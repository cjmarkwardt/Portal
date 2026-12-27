let recording = null;

export async function record() {
    discard();
    const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
    const recorder = new MediaRecorder(stream);
    const chunks = [];
    recorder.ondataavailable = event => chunks.push(event.data);
    const stopped = new Promise(resolve => recorder.onstop = resolve);
    recorder.start();
    recording = { stream, recorder, chunks, stopped };
}

export function discard() {
    if (recording) {
        if (recording.recorder.state !== "inactive") {
            recording.recorder.stop();
        }
        recording.stream.getTracks().forEach(track => track.stop());
        recording = null;
    }
}

export async function stop() {
    const current = recording;
    if (!current) {
        throw new Error("Nothing is being recorded.");
    }
    current.recorder.stop();
    await current.stopped;
    discard();
    const data = await new Blob(current.chunks, { type: current.recorder.mimeType }).arrayBuffer();
    const context = new AudioContext();
    try {
        const decoded = await context.decodeAudioData(data);
        const offline = new OfflineAudioContext(1, Math.max(1, Math.ceil(decoded.duration * 16000)), 16000);
        const source = offline.createBufferSource();
        source.buffer = decoded;
        source.connect(offline.destination);
        source.start();
        const rendered = await offline.startRendering();
        return wave(rendered.getChannelData(0));
    } finally {
        await context.close();
    }
}

function wave(samples) {
    const bytes = new Uint8Array(44 + samples.length * 2);
    const view = new DataView(bytes.buffer);
    const text = (at, value) => [...value].forEach((character, index) => bytes[at + index] = character.charCodeAt(0));
    text(0, "RIFF");
    view.setUint32(4, 36 + samples.length * 2, true);
    text(8, "WAVE");
    text(12, "fmt ");
    view.setUint32(16, 16, true);
    view.setUint16(20, 1, true);
    view.setUint16(22, 1, true);
    view.setUint32(24, 16000, true);
    view.setUint32(28, 32000, true);
    view.setUint16(32, 2, true);
    view.setUint16(34, 16, true);
    text(36, "data");
    view.setUint32(40, samples.length * 2, true);
    samples.forEach((sample, index) => view.setInt16(44 + index * 2, Math.max(-1, Math.min(1, sample)) * 32767, true));
    return bytes;
}

async function worker() {
    if (!("serviceWorker" in navigator) || !("PushManager" in window)) {
        throw new Error("This browser cannot receive notifications. On an iPhone, add the site to the home screen first.");
    }
    await navigator.serviceWorker.register("service-worker.js");
    return navigator.serviceWorker.ready;
}

function encode(buffer) {
    return btoa(String.fromCharCode(...new Uint8Array(buffer))).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

function describe(subscription) {
    return { endpoint: subscription.endpoint, p256dh: encode(subscription.getKey("p256dh")), auth: encode(subscription.getKey("auth")) };
}

export async function subscription() {
    if (!("serviceWorker" in navigator)) {
        return null;
    }
    const registration = await navigator.serviceWorker.getRegistration();
    const current = await registration?.pushManager?.getSubscription();
    return current ? describe(current) : null;
}

export async function subscribe(key) {
    if (await Notification.requestPermission() !== "granted") {
        throw new Error("The browser does not allow notifications from this site.");
    }
    const registration = await worker();
    const bytes = Uint8Array.from(atob(key.replace(/-/g, "+").replace(/_/g, "/")), character => character.charCodeAt(0));
    let current = await registration.pushManager.getSubscription();
    current ??= await registration.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: bytes });
    return describe(current);
}

export async function unsubscribe() {
    const registration = await navigator.serviceWorker?.getRegistration();
    const current = await registration?.pushManager?.getSubscription();
    if (!current) {
        return null;
    }
    await current.unsubscribe();
    return current.endpoint;
}

export async function copy(text) {
    await navigator.clipboard.writeText(text);
}

export function show(id) {
    document.getElementById(id)?.scrollIntoView({ block: "nearest", behavior: "smooth" });
}

export function holdKeys(panel) {
    // A file dialog opened from a form: Enter in it must not send the form, and the arrows choose instead of scroll.
    panel.addEventListener("keydown", event => {
        const target = event.target;
        const entering = event.key === "Enter" && target.tagName === "INPUT";
        const moving = target.classList.contains("browse-list") && ["ArrowUp", "ArrowDown", "Home", "End"].includes(event.key);
        if (entering || moving) {
            event.preventDefault();
        }
    });
}

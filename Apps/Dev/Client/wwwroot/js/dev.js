// Enter sends what a chat's box holds, and Shift+Enter starts a new line.
export function submitOnEnter(form) {
    form.querySelector("textarea").addEventListener("keydown", event => {
        if (event.key === "Enter" && !event.shiftKey && !event.isComposing) {
            event.preventDefault();
            form.requestSubmit();
        }
    });
}

// Kept until the browser closes.
export function assume(name, value) {
    const kept = value ? `${name}=${encodeURIComponent(value)}` : `${name}=; max-age=0`;
    document.cookie = `${kept}; path=/; samesite=lax`;
}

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

export function watch(query, target) {
    const media = window.matchMedia(query);
    const tell = () => target.invokeMethodAsync("Matched", media.matches);
    media.addEventListener("change", tell);
    tell();
    return { stop: () => media.removeEventListener("change", tell) };
}

export function follow(element, fromEnd) {
    if (!element) {
        return;
    }
    const isAtEnd = () => element.scrollHeight - element.scrollTop - element.clientHeight < 40;
    let atEnd = fromEnd || isAtEnd();
    const end = () => {
        if (atEnd) {
            element.scrollTop = element.scrollHeight;
        }
    };
    element.addEventListener("scroll", () => atEnd = isAtEnd());
    new MutationObserver(end).observe(element, { childList: true, subtree: true, characterData: true });
    new ResizeObserver(end).observe(element);
    end();
}

// A menu opens above what opened it, or below where there is more room. A narrow window shows it as a sheet instead.
export function float(menu) {
    if (!menu?.isConnected || matchMedia("(max-width:47.99rem)").matches) {
        return;
    }
    const anchor = menu.parentElement.getBoundingClientRect();
    const above = anchor.top - 12;
    const below = window.innerHeight - anchor.bottom - 12;
    const up = above >= below;
    menu.style.position = "fixed";
    // An arrow ends its row of buttons, so its menu ends where it does; other menus start where their button does.
    const start = menu.closest(".split-button") ? anchor.right - menu.offsetWidth : anchor.left;
    menu.style.left = `${Math.max(8, Math.min(start, window.innerWidth - menu.offsetWidth - 8))}px`;
    menu.style.right = "auto";
    menu.style.top = up ? "auto" : `${anchor.bottom + 4}px`;
    menu.style.bottom = up ? `${window.innerHeight - anchor.top + 4}px` : "auto";
    menu.style.maxHeight = `${up ? above : below}px`;
}

export function toEnd(element) {
    if (element) {
        element.scrollTop = element.scrollHeight;
    }
}

// A separator sits in the pane to its right. Widths are kept as shares, so that they hold at any window size,
// apart for two panes and for three.
export function resizable(element) {
    if (!element || element.dataset.resizable) {
        return;
    }
    element.dataset.resizable = "true";
    const names = { "files-pane": "files", "talk-pane": "talk", "work-pane": "work" };
    const key = count => `dev.panes.${count}`;
    const panes = () => [...element.querySelectorAll(".pane:not([hidden])")];
    // A collapsed pane takes no part in resizing, though its width is one of the ones kept.
    const open = () => panes().filter(pane => !pane.classList.contains("collapsed"));
    const name = (pane, count) => `--${names[[...pane.classList].find(type => type in names)]}-${count}`;

    for (const count of [2, 3]) {
        try {
            const kept = JSON.parse(localStorage.getItem(key(count)) ?? "{}");
            for (const [property, share] of Object.entries(kept)) {
                element.style.setProperty(property, share);
            }
        } catch {
            localStorage.removeItem(key(count));
        }
    }

    // Returns what moves the separator by a distance from where it is now.
    const grab = separator => {
        const count = panes().length;
        const all = open();
        const at = all.indexOf(separator.parentElement);
        const widths = all.map(pane => pane.getBoundingClientRect().width);
        const least = 224;
        return distance => {
            const next = [...widths];
            const both = widths[at - 1] + widths[at];
            if (at < 1 || both < 2 * least) {
                return;
            }
            next[at - 1] = Math.min(both - least, Math.max(least, widths[at - 1] + distance));
            next[at] = both - next[at - 1];
            all.forEach((pane, index) => element.style.setProperty(name(pane, count), `${Math.round(next[index])}fr`));
            // The others are given a width of the same measure, so that they are not slivers once expanded.
            const mean = Math.round(next.reduce((sum, width) => sum + width, 0) / next.length);
            panes().filter(pane => !all.includes(pane) && !element.style.getPropertyValue(name(pane, count)))
                .forEach(pane => element.style.setProperty(name(pane, count), `${mean}fr`));
        };
    };

    const keep = () => {
        const all = panes();
        const shares = all.map(pane => [name(pane, all.length), element.style.getPropertyValue(name(pane, all.length))]);
        localStorage.setItem(key(all.length), JSON.stringify(Object.fromEntries(shares.filter(([, share]) => share))));
    };

    const reset = () => {
        const all = panes();
        all.forEach(pane => element.style.removeProperty(name(pane, all.length)));
        localStorage.removeItem(key(all.length));
    };

    element.addEventListener("pointerdown", event => {
        const separator = event.target.closest(".resizer");
        if (!separator || event.button !== 0) {
            return;
        }
        event.preventDefault();
        separator.setPointerCapture(event.pointerId);
        const move = grab(separator);
        const from = event.clientX;
        let moved = false;
        const drag = next => {
            moved = true;
            move(next.clientX - from);
        };
        const drop = () => {
            separator.removeEventListener("pointermove", drag);
            separator.removeEventListener("lostpointercapture", drop);
            if (moved) {
                keep();
            }
        };
        separator.addEventListener("pointermove", drag);
        separator.addEventListener("lostpointercapture", drop);
    });

    element.addEventListener("dblclick", event => {
        if (event.target.closest(".resizer")) {
            reset();
        }
    });

    element.addEventListener("keydown", event => {
        const separator = event.target.closest(".resizer");
        const step = { ArrowLeft: -32, ArrowRight: 32 }[event.key];
        if (separator && step) {
            event.preventDefault();
            grab(separator)(step);
            keep();
        }
    });
}

// A runner is for Linux and Windows computers; phones and Macs are not asked.
export function platform() {
    const agent = navigator.userAgent;
    if (/Android|iPhone|iPad|iPod|Macintosh|CrOS/.test(agent)) {
        return "other";
    }

    return /Windows/.test(agent) ? "windows" : /Linux/.test(agent) ? "linux" : "other";
}

// Browsers name the permission differently, and those without it do not ask at all.
export function isVisible() {
    return document.visibilityState === "visible";
}

export async function isLoopbackBlocked() {
    for (const name of ["loopback-network", "local-network-access"]) {
        try {
            return (await navigator.permissions.query({ name })).state === "denied";
        } catch {
        }
    }

    return false;
}

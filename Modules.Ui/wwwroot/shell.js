// The open dialogs and where the keyboard was before each, the innermost last.
const dialogs = [];

export function enterDialog(panel) {
    dialogs.push({ panel, before: document.activeElement });
    // On a touch screen the first field would bring up the keyboard over the dialog.
    const field = matchMedia("(pointer: coarse)").matches ? null : panel.querySelector(".dialog-body :is(input, textarea, select):not(:disabled, [type=checkbox], [type=file])");
    (field ?? panel).focus();
}

export function leaveDialog() {
    const last = dialogs.pop()?.before;
    if (last?.isConnected) {
        last.focus();
    }
}

// A focused element that is disabled or removed leaves the keyboard on the page, where Escape would miss the dialog.
document.addEventListener("keydown", event => {
    if (event.key === "Escape" && event.target === document.body) {
        dialogs.at(-1)?.panel.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true }));
    }
});

// The account menu opens under the button that asked for it, which sits wherever the page's first row does.
document.addEventListener("click", event => {
    const button = event.target.closest?.("button.me[popovertarget]");
    const menu = button && document.getElementById(button.getAttribute("popovertarget"));
    if (menu) {
        const at = button.getBoundingClientRect();
        const top = Math.max(at.bottom + 4, 0);
        menu.style.top = `${top}px`;
        menu.style.right = `${Math.max(document.documentElement.clientWidth - at.right, 8)}px`;
        menu.style.maxHeight = `calc(100dvh - ${top + 8}px)`;
    }
});

// A menu that opened over the page closes once something in it is followed.
document.addEventListener("click", event => {
    const opened = event.target.closest?.("[popover] a")?.closest("[popover]");
    if (opened?.matches(".person-card")) {
        close();
    } else {
        opened?.hidePopover();
    }
});

// Who is looking, or null where there is no portal to ask.
export async function me() {
    try {
        const response = await fetch("/_portal/me", { cache: "no-store", headers: { Accept: "application/json" } });
        return response.ok && response.headers.get("content-type")?.includes("json") ? await response.json() : null;
    } catch {
        return null;
    }
}

// People are asked for together, and remembered for a little while, as a page often names the same ones many times.
const people = new Map();
const watchers = new Set();
let asked = [];

async function ask() {
    const batch = asked.splice(0, 100);
    if (asked.length > 0) {
        setTimeout(ask);
    }

    let found = [];
    try {
        const response = await fetch(`/_portal/people?ids=${batch.map(one => encodeURIComponent(one.id)).join(",")}`, { cache: "no-store" });
        if (response.ok && response.headers.get("content-type")?.includes("json")) {
            found = await response.json();
        }
    } catch {
        // Shown by the name the page has, and asked again next time.
    }

    for (const one of batch) {
        const data = found.find(person => person.id === one.id) ?? null;
        if (!data) {
            people.delete(one.id);
        }
        one.answer(data);
    }
}

export function person(id) {
    const known = people.get(id);
    if (known && Date.now() - known.at < 30000) {
        return known.data;
    }

    const data = new Promise(answer => {
        if (asked.push({ id, answer }) === 1) {
            setTimeout(ask);
        }
    });
    people.set(id, { at: Date.now(), data });
    return data;
}

export function watch(component) {
    watchers.add(component);
}

export function unwatch(component) {
    watchers.delete(component);
}

// Gives or removes the checkmark; answers why not, or null once done.
export async function verify(id, verified, name) {
    let response;
    try {
        response = await fetch(`/_portal/people/${encodeURIComponent(id)}/verify`, {
            method: "POST",
            headers: { "Content-Type": "application/json", "X-Portal": "1" },
            body: JSON.stringify({ verified, name }),
        });
    } catch {
        return "The portal did not answer.";
    }

    const answer = await response.json().catch(() => null);
    people.delete(id);
    if (response.ok && answer) {
        people.set(id, { at: Date.now(), data: Promise.resolve(answer) });
    }
    for (const component of watchers) {
        component.invokeMethodAsync("Changed", id).catch(() => watchers.delete(component));
    }
    return response.ok ? null : answer?.error ?? "That did not work.";
}

// A card about a person opens over the page on hover or tap. A tap keeps it open until something else is pressed.
let shown = null;
let pinned = false;
let timer = 0;

function close() {
    clearTimeout(timer);
    shown?.querySelector(":scope > .person-card")?.hidePopover();
    shown = null;
    pinned = false;
}

function open(owner) {
    const card = owner.querySelector(":scope > .person-card");
    if (!card) {
        return;
    }
    if (shown !== owner) {
        close();
        shown = owner;
        card.showPopover();
    }

    const at = owner.getBoundingClientRect();
    const width = document.documentElement.clientWidth;
    const below = at.bottom + 4;
    const fits = below + card.offsetHeight <= innerHeight || at.top < card.offsetHeight + 8;
    card.style.top = `${fits ? below : at.top - card.offsetHeight - 4}px`;
    card.style.left = `${Math.max(8, Math.min(at.left, width - card.offsetWidth - 8))}px`;
}

// Before anything else hears of it, so that a row the name sits in is not opened by it.
window.addEventListener("click", event => {
    const name = event.target.closest?.(".person-name");
    if (!name) {
        return;
    }

    event.preventDefault();
    event.stopPropagation();
    const owner = name.closest(".person");
    clearTimeout(timer);
    if (shown === owner && pinned) {
        close();
    } else {
        open(owner);
        pinned = shown === owner;
    }
}, true);

window.addEventListener("pointerdown", event => {
    if (shown && !shown.contains(event.target)) {
        close();
    }
}, true);

window.addEventListener("keydown", event => {
    if (event.key === "Escape" && shown) {
        event.stopPropagation();
        close();
    }
}, true);

window.addEventListener("scroll", event => {
    if (shown && !(event.target instanceof Node && shown.contains(event.target))) {
        close();
    }
}, true);

document.addEventListener("pointerover", event => {
    const owner = event.pointerType === "mouse" && event.target.closest?.(".person");
    if (owner && !owner.contains(event.relatedTarget)) {
        clearTimeout(timer);
        if (shown !== owner && !pinned) {
            timer = setTimeout(() => open(owner), 350);
        }
    }
});

document.addEventListener("pointerout", event => {
    const owner = event.pointerType === "mouse" && event.target.closest?.(".person");
    if (owner && !owner.contains(event.relatedTarget)) {
        clearTimeout(timer);
        if (shown === owner && !pinned) {
            timer = setTimeout(close, 250);
        }
    }
});

// What the page shows is said at once when it changes, and again every little while it is in sight, along with which
// counts are read anew.
const frames = new Set();
const tab = Math.random().toString(36).slice(2);
let onScreen = [];
let answers = [];
let saying = 0;

async function say() {
    const waiting = answers;
    answers = [];
    let done = false;
    try {
        const things = document.visibilityState === "visible" ? onScreen : [];
        const response = await fetch("/_portal/screen", {
            method: "POST",
            headers: { "Content-Type": "application/json", "X-Portal": "1" },
            body: JSON.stringify({ tab, things }),
            keepalive: true,
        });
        done = response.ok;
    } catch {
        // Said again shortly.
    }

    waiting.forEach(answer => answer(done));
}

// Changes that come together are said together.
export function look(things) {
    onScreen = things;
    clearTimeout(saying);
    saying = setTimeout(say, 100);
    return new Promise(answer => answers.push(answer));
}

export function attend(component) {
    frames.add(component);
}

export function leave(component) {
    frames.delete(component);
}

async function tick() {
    if (onScreen.length > 0) {
        await say();
    }

    if (document.visibilityState === "visible") {
        for (const component of frames) {
            component.invokeMethodAsync("Tick").catch(() => frames.delete(component));
        }
    }
}

setInterval(tick, 20000);
document.addEventListener("visibilitychange", tick);

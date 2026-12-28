// Whether the sidebar is open is kept in a cookie of the domain that the portal and its modules are subdomains of,
// so that it holds from one of them to the next.
const name = "portal-sidebar";

export function isOpen() {
    return document.cookie.split("; ").includes(`${name}=open`);
}

export function setOpen(open) {
    const labels = location.hostname.split(".");
    const shared = labels.length > 2 && !/^\d+$/.test(labels[labels.length - 1]) ? `; domain=${labels.slice(1).join(".")}` : "";
    document.cookie = `${name}=${open ? "open" : "closed"}; path=/; max-age=31536000; samesite=lax${shared}`;
}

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

// A menu that opened over the page closes once something in it is followed.
document.addEventListener("click", event => event.target.closest?.("[popover] a")?.closest("[popover]").hidePopover());

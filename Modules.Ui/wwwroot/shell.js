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

// Where the keyboard was before each open dialog, the innermost last.
const before = [];

export function enterDialog(panel) {
    before.push(document.activeElement);
    // On a touch screen the first field would bring up the keyboard over the dialog.
    const field = matchMedia("(pointer: coarse)").matches ? null : panel.querySelector(".dialog-body :is(input, textarea, select):not(:disabled, [type=checkbox], [type=file])");
    (field ?? panel).focus();
}

export function leaveDialog() {
    const last = before.pop();
    if (last?.isConnected) {
        last.focus();
    }
}

// A menu that opened over the page closes once something in it is followed.
document.addEventListener("click", event => event.target.closest?.("[popover] a")?.closest("[popover]").hidePopover());

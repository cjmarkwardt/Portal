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
document.addEventListener("click", event => event.target.closest?.("[popover] a")?.closest("[popover]").hidePopover());

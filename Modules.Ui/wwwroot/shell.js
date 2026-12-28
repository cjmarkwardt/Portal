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

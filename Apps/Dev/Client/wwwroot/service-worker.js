// Only push messages: nothing is cached, so the site is always the server's.
self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", event => event.waitUntil(self.clients.claim()));

self.addEventListener("push", event => {
    let message = {};
    try {
        message = event.data.json();
    } catch {
        message = { title: "Dev" };
    }
    event.waitUntil(self.registration.showNotification(message.title || "Dev", {
        body: message.text || "",
        icon: "icon-192.png",
        data: message.url || "",
    }));
});

self.addEventListener("notificationclick", event => {
    event.notification.close();
    const url = new URL(event.notification.data || "", self.registration.scope).href;
    event.waitUntil((async () => {
        const windows = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
        for (const window of windows) {
            if (window.url.startsWith(self.registration.scope) && "navigate" in window) {
                await window.navigate(url);
                return window.focus();
            }
        }
        return self.clients.openWindow(url);
    })());
});

// Shows the notices of new messages, also while no page is open.

self.addEventListener("push", event => {
    let message = {};
    try {
        message = event.data.json();
    } catch {
        // Shown bare, since a browser asks that every push shows something.
    }
    event.waitUntil(self.registration.showNotification(message.title ?? "Portal", { body: message.body, data: message.url, tag: message.url }));
});

self.addEventListener("notificationclick", event => {
    event.notification.close();
    const address = new URL(event.notification.data ?? "/messages", self.location.origin);
    if (address.origin === self.location.origin) {
        event.waitUntil(self.clients.openWindow(address.href));
    }
});

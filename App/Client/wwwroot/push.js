// Shows notices and new messages, also while no page is open. A browser allows one of these for each address.

self.addEventListener("install", () => self.skipWaiting());

self.addEventListener("push", event => {
    let message = {};
    try {
        message = event.data.json();
    } catch {
        // Shown bare, since a browser asks that every push shows something.
    }
    // One with the tag of an earlier one takes its place without sounding again.
    event.waitUntil(self.registration.showNotification(message.title || "Portal", {
        body: message.body ?? "",
        tag: message.tag ?? undefined,
        data: { url: message.url ?? "", id: message.id ?? null },
    }));
});

self.addEventListener("notificationclick", event => {
    event.notification.close();
    const { url, id } = event.notification.data ?? {};
    const work = [self.clients.openWindow(new URL(url || "/", self.location.origin).href)];
    if (id) {
        work.push(fetch(`/_portal/notices/${id}/read`, { method: "POST", headers: { "X-Portal": "1" } }));
    }
    event.waitUntil(Promise.allSettled(work));
});

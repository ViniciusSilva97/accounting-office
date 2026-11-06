"use strict";
// No caching of responses: authenticated HTML, files and tokens stay on the server.
self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", event => event.waitUntil(self.clients.claim()));
self.addEventListener("fetch", event => {
    if (event.request.mode !== "navigate") return;
    event.respondWith(fetch(event.request).catch(() => new Response(
        '<!doctype html><html lang="pt-BR"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Sem conexão</title><main><h1>Você está sem conexão</h1><p>Conecte-se para acessar o Empreende Conecta. Seus documentos não ficam disponíveis offline.</p><a href="/">Tentar novamente</a></main></html>',
        { status: 503, headers: { "Content-Type": "text/html; charset=utf-8", "Cache-Control": "no-store" } }
    )));
});
self.addEventListener("push", event => {
    // Deliberately ignore free-form payloads: never display conversation text on a lock screen.
    event.waitUntil(self.registration.showNotification("EmpreendeConecta", {
        body: "Há uma atualização no sistema.", tag: "conecta-update",
        icon: "/icons/app-192.png", badge: "/icons/app-192.png"
    }));
});
self.addEventListener("notificationclick", event => {
    event.notification.close();
    event.waitUntil(clients.openWindow("/"));
});

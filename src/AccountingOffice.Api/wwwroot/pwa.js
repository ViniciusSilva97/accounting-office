"use strict";
(() => {
    const registrationTask = "serviceWorker" in navigator && window.isSecureContext
        ? navigator.serviceWorker.register("/sw.js").then(() => navigator.serviceWorker.ready).catch(() => null)
        : Promise.resolve(null);
    function registration() {
        return new Promise((resolve, reject) => {
            const timeout = setTimeout(() => reject(new Error("Não foi possível preparar o aplicativo. Atualize a página e tente novamente.")), 10000);
            registrationTask.then(value => {
                clearTimeout(timeout);
                if (value) resolve(value);
                else reject(new Error("Não foi possível preparar o aplicativo neste navegador."));
            });
        });
    }
    let installPrompt;
    const button = document.querySelector("#install-app");
    const help = document.querySelector("#install-help");
    if (!window.isSecureContext && help) help.textContent = "Para instalar, abra o sistema em HTTPS. No computador de desenvolvimento, use localhost.";
    if (matchMedia("(display-mode: standalone)").matches || navigator.standalone) {
        if (help) help.textContent = "Aplicativo instalado neste dispositivo.";
    }
    window.addEventListener("beforeinstallprompt", event => {
        event.preventDefault();
        installPrompt = event;
        if (button) button.hidden = false;
    });
    button?.addEventListener("click", async () => {
        if (!installPrompt) return;
        await installPrompt.prompt();
        await installPrompt.userChoice;
        installPrompt = null;
        button.hidden = true;
    });
    window.addEventListener("appinstalled", () => {
        if (button) button.hidden = true;
        if (help) help.textContent = "Aplicativo instalado.";
    });
    const enable = document.querySelector("#push-enable");
    const disable = document.querySelector("#push-disable");
    const feedback = document.querySelector("#push-feedback");
    if (!enable) return;
    if (!window.isSecureContext || !("PushManager" in window) || !("Notification" in window)) {
        feedback.textContent = "Notificações externas não estão disponíveis neste navegador. No iPhone, abra o aplicativo instalado na tela inicial.";
        return;
    }
    let configuration;
    const token = () => document.querySelector('#push-token input[name="__RequestVerificationToken"]').value;
    const send = async (path, data) => {
        const response = await fetch(path, { method: "POST", credentials: "same-origin",
            headers: { "Content-Type": "application/json", RequestVerificationToken: token() }, body: JSON.stringify(data) });
        if (!response.ok) throw new Error("Não foi possível atualizar as notificações. Entre novamente e tente outra vez.");
    };
    const bytes = key => Uint8Array.from(atob(key.replace(/-/g, "+").replace(/_/g, "/") + "=".repeat((4 - key.length % 4) % 4)), c => c.charCodeAt(0));
    enable.addEventListener("click", async () => {
        enable.disabled = true;
        try {
            if (await Notification.requestPermission() !== "granted") throw new Error("Permissão não concedida. Você pode alterá-la nas configurações do navegador.");
            const worker = await registration();
            const subscription = await worker.pushManager.getSubscription()
                || await worker.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: bytes(configuration.publicKey) });
            const json = subscription.toJSON();
            await send("/api/live/push", { endpoint: json.endpoint, p256dh: json.keys.p256dh, auth: json.keys.auth });
            disable.hidden = false;
            feedback.textContent = "Notificações ativadas por 30 dias. Use este botão para renovar. O som externo é controlado pelo dispositivo.";
        } catch (error) { feedback.textContent = error.message; }
        finally { enable.disabled = false; }
    });
    disable.addEventListener("click", async () => {
        disable.disabled = true;
        try {
            const subscription = await (await registration()).pushManager.getSubscription();
            if (subscription) {
                await send("/api/live/push/remove", { endpoint: subscription.endpoint, p256dh: "", auth: "" });
                await subscription.unsubscribe();
            }
            disable.hidden = true;
            feedback.textContent = "Notificações externas desativadas neste navegador.";
        } catch (error) { feedback.textContent = error.message; }
        finally { disable.disabled = false; }
    });
    fetch("/api/live/push", { cache: "no-store" }).then(r => r.ok ? r.json() : null).then(async config => {
        configuration = config;
        if (!config?.enabled) { feedback.textContent = "Notificações com o app fechado dependem da configuração do servidor."; return; }
        enable.hidden = false;
        const subscription = await (await registration()).pushManager.getSubscription();
        disable.hidden = !subscription;
    }).catch(() => { feedback.textContent = "Notificações externas indisponíveis no momento."; });
})();

"use strict";
(() => {
    const tools = document.querySelector("#live-tools");
    if (!tools || !window.signalR) return;
    const user = tools.dataset.user;
    const portal = tools.dataset.portal === "true";
    const room = document.querySelector("[data-appointment-room]");
    const status = document.querySelector("#live-status");
    const count = document.querySelector("#live-count span");
    const messageCounts = document.querySelectorAll("#live-message-count span, #workspace-mobile-message-count");
    const enabled = document.querySelector("#sound-enabled");
    const tone = document.querySelector("#sound-tone");
    const volume = document.querySelector("#sound-volume");
    const feedback = document.querySelector("#sound-feedback");
    const key = "conecta.sound." + user;
    const storage = {
        get(k) { try { return localStorage.getItem(k); } catch { return null; } },
        set(k, v) { try { localStorage.setItem(k, v); } catch { /* private mode */ } }
    };
    let preference;
    try { preference = JSON.parse(storage.get(key) || "{}"); } catch { preference = {}; }
    enabled.checked = preference.enabled === true;
    tone.value = ["1", "2", "3"].includes(preference.tone) ? preference.tone : "1";
    volume.value = Number.isFinite(preference.volume) ? Math.max(0, Math.min(100, preference.volume)) : 40;
    const player = new Audio();
    player.preload = "none";
    function save() { storage.set(key, JSON.stringify({ enabled: enabled.checked, tone: tone.value, volume: Number(volume.value) })); }
    async function play() {
        player.pause();
        player.src = "/sounds/tone-" + tone.value + ".mp3";
        player.volume = Number(volume.value) / 100;
        try { await player.play(); feedback.textContent = ""; }
        catch { feedback.textContent = "Toque em Ouvir toque para liberar o áudio neste navegador."; }
    }
    enabled.addEventListener("change", () => { save(); if (enabled.checked) void play(); });
    tone.addEventListener("change", save);
    volume.addEventListener("change", save);
    document.querySelector("#sound-preview").addEventListener("click", play);
    async function notify(at) {
        if (!enabled.checked || !at) return;
        const attempt = async () => {
            const last = Number(storage.get(key + ".last") || 0);
            if (storage.get(key + ".event") === at || Date.now() - last < 5000) return;
            storage.set(key + ".event", at);
            storage.set(key + ".last", String(Date.now()));
            await play();
        };
        if (navigator.locks) await navigator.locks.request(key, { ifAvailable: true }, lock => lock && attempt());
        else if (document.hasFocus()) await attempt();
    }
    let refreshRunning = false, refreshAgain = false, sending = false, stopped = false;
    let roomTimer;
    const drafts = new Map();
    const pending = new Map();
    function newRequestId() {
        if (typeof window.crypto?.randomUUID === "function") return window.crypto.randomUUID();
        // LAN HTTP does not expose randomUUID; getRandomValues remains available.
        // Keep UUID v4 entropy and the same persisted receipt contract on the server.
        if (typeof window.crypto?.getRandomValues !== "function")
            throw new Error("Este navegador não consegue preparar o envio. Atualize o navegador e tente novamente.");
        const bytes = window.crypto.getRandomValues(new Uint8Array(16));
        bytes[6] = (bytes[6] & 0x0f) | 0x40;
        bytes[8] = (bytes[8] & 0x3f) | 0x80;
        const hex = Array.from(bytes, value => value.toString(16).padStart(2, "0")).join("");
        return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
    }

    function updateSupport(doc) {
        const current = document.querySelector("#live-support");
        const next = doc.querySelector("#live-support");
        if (!current || !next) return;
        current.querySelectorAll("textarea[id]").forEach(field => {
            if (field.value) drafts.set(field.id, field.value); else drafts.delete(field.id);
        });
        const activeId = document.activeElement?.id;
        const selection = document.activeElement?.selectionStart;
        const scroll = new Map([...current.querySelectorAll("[data-conversation]")].map(card => {
            const thread = card.querySelector(".support-thread");
            return [card.dataset.conversation, thread ? { top: thread.scrollTop, bottom: thread.scrollHeight - thread.scrollTop - thread.clientHeight < 40 } : null];
        }));
        current.replaceChildren(...next.childNodes);
        if (room) {
            const chatLink = document.querySelector('a[href="#room-chat-title"]');
            if (chatLink) chatLink.hidden = !current.querySelector("#room-chat-title");
        }
        if (current.hasAttribute("data-portal-inbox")) {
            current.dataset.selectedConversation = next.dataset.selectedConversation || "";
        }
        current.querySelectorAll("[data-conversation]").forEach(card => {
            const id = "support-message-" + card.dataset.conversation;
            const draft = drafts.get(id);
            if (draft) {
                let field = document.getElementById(id);
                if (!field) {
                    const note = document.createElement("p");
                    note.textContent = "Atendimento encerrado. Seu rascunho foi preservado abaixo.";
                    field = document.createElement("textarea");
                    field.id = id; field.readOnly = true; field.setAttribute("aria-label", "Rascunho preservado");
                    card.append(note, field);
                }
                field.value = draft;
            }
            const thread = card.querySelector(".support-thread");
            const saved = scroll.get(card.dataset.conversation);
            if (thread && saved) thread.scrollTop = saved.bottom ? thread.scrollHeight : saved.top;
        });
        const active = activeId && document.getElementById(activeId);
        if (active) { active.focus({ preventScroll: true }); if (selection != null) active.setSelectionRange(selection, selection); }
    }
    function endSession() {
        stopped = true;
        clearTimeout(roomTimer);
        void connection.stop();
        drafts.clear();
        // Remove stale private content after revocation; login decides the new destination.
        window.location.replace("/account/login");
    }
    function closeRoom() {
        window.dispatchEvent(new CustomEvent("appointment-room-closed"));
        stopped = true;
        clearTimeout(roomTimer);
        drafts.clear(); pending.clear();
        void connection.stop();
        const note = document.createElement("p");
        note.textContent = "Esta sala não está disponível. Acompanhe a situação do atendimento na agenda.";
        const link = document.createElement("a");
        link.href = document.querySelector("#room-back-to-agenda")?.getAttribute("href")
            ?? (portal ? "/portal/appointments" : "/appointments");
        link.textContent = "Voltar à agenda";
        room.replaceChildren(note, link);
        const stage = document.querySelector("#appointment-video");
        if (stage) stage.hidden = true;
        document.querySelector("[data-room-heading]")?.remove();
        status.textContent = "Sala indisponível.";
    }
    async function fetchPage() {
        const conversationId = document.querySelector("[data-portal-inbox]")?.dataset.selectedConversation;
        const query = new URLSearchParams();
        if (conversationId) query.set("conversationId", conversationId);
        if (room?.dataset.agendaPeriod) query.set("periodo", room.dataset.agendaPeriod);
        const path = query.size ? location.pathname + "?" + query : location.pathname;
        const response = await fetch(path, { cache: "no-store", credentials: "same-origin" });
        if (room && [403, 404].includes(response.status)) { closeRoom(); return null; }
        const destination = new URL(response.url);
        if (portal && location.pathname === "/portal/support" && destination.pathname === "/portal") {
            window.location.replace(destination.href);
            return null;
        }
        if ([401, 403].includes(response.status) || destination.pathname.startsWith("/account/")) {
            endSession(); return null;
        }
        if (!response.ok) throw new Error("Atualização indisponível.");
        return new DOMParser().parseFromString(await response.text(), "text/html");
    }
    async function refresh() {
        if (stopped || (!document.querySelector("#live-support") && !["/dashboard", "/portal"].includes(location.pathname))) return;
        if (refreshRunning || sending) { refreshAgain = true; return; }
        refreshRunning = true;
        try {
            const doc = await fetchPage();
            if (!doc) return;
            if (sending) { refreshAgain = true; return; }
            if (document.querySelector("#live-support")) updateSupport(doc);
            else if (["/dashboard", "/portal"].includes(location.pathname)) {
                const main = document.querySelector("main"), next = doc.querySelector("main");
                if (main && next) main.replaceChildren(...next.childNodes);
            }
        } catch { status.textContent = "Não foi possível atualizar. Tentando novamente…"; refreshAgain = true; }
        finally {
            refreshRunning = false;
            if (refreshAgain && !stopped) { refreshAgain = false; setTimeout(refresh, 3000); }
        }
    }
    document.addEventListener("submit", async event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || !document.querySelector("#live-support")
            || !form.action.includes("handler=Message")) return;
        event.preventDefault();
        if (sending) return;
        sending = true;
        const field = form.querySelector("textarea");
        const sentText = field.value;
        const data = new FormData(form);
        const buttons = [...form.querySelectorAll("button")];
        buttons.forEach(b => b.disabled = true);
        status.textContent = "Enviando…";
        try {
            const previous = pending.get(field.id);
            const requestId = previous?.text === sentText ? previous.id : newRequestId();
            pending.set(field.id, { text: sentText, id: requestId });
            const response = await fetch("/api/live/message", {
                method: "POST", credentials: "same-origin",
                headers: { "Content-Type": "application/json", "RequestVerificationToken": data.get("__RequestVerificationToken") },
                body: JSON.stringify({ requestId, clientId: data.get("id") || null,
                    conversationId: data.get("conversationId"), message: sentText,
                    appointmentId: room ? room.dataset.appointmentRoom : null })
            });
            if (portal && response.status === 403) {
                status.textContent = "O envio está indisponível. Atualizando o atendimento…";
                return;
            }
            if (room && [403, 404].includes(response.status)) { closeRoom(); return; }
            if ([401, 403].includes(response.status)) { endSession(); return; }
            if (!response.ok) {
                const problem = await response.json().catch(() => null);
                throw new Error(problem?.detail || "Envio não confirmado. Confira o histórico antes de tentar novamente.");
            }
            pending.delete(field.id);
            if (field.value === sentText) { field.value = ""; drafts.delete(field.id); }
            status.textContent = "Mensagem salva.";
        } catch (error) {
            status.textContent = error.message || "Envio não confirmado. Confira o histórico.";
        } finally {
            sending = false;
            buttons.forEach(b => b.disabled = false);
            void refresh();
        }
    });
    document.addEventListener("submit", async event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute("data-read-messages")) return;
        event.preventDefault();
        if (sending) return;
        sending = true;
        const data = new FormData(form);
        const buttons = [...form.querySelectorAll("button")];
        buttons.forEach(button => button.disabled = true);
        status.textContent = "Registrando leitura…";
        try {
            const response = await fetch(form.action, { method: "POST", body: data, credentials: "same-origin" });
            if (response.status === 401 || (response.url && new URL(response.url).pathname.startsWith("/account/"))) {
                endSession(); return;
            }
            if (!response.ok) throw new Error("Não foi possível registrar a leitura. Atualize a conversa e tente novamente.");
            const doc = new DOMParser().parseFromString(await response.text(), "text/html");
            if (!doc.querySelector("#live-support") || doc.querySelector(".validation-summary-errors"))
                throw new Error("Leitura não confirmada. Atualize a conversa e tente novamente.");
            updateSupport(doc);
            status.textContent = "Mensagens marcadas como lidas nesta conta.";
        } catch (error) { status.textContent = error.message; }
        finally {
            sending = false;
            buttons.forEach(button => button.disabled = false);
            void refresh();
        }
    });
    const clientId = room?.dataset.client || location.pathname.match(/^\/clients\/([a-f0-9-]+)\/support$/i)?.[1] || null;
    const connection = new signalR.HubConnectionBuilder().withUrl("/api/live/hub")
        .withAutomaticReconnect([0, 2000, 5000, 10000]).build();
    let subscription, baseline = true, lastAlert = null, retry;
    async function authorized() {
        const url = "/api/live/state" + (clientId ? "?clientId=" + encodeURIComponent(clientId) : "");
        const response = await fetch(url, { cache: "no-store" });
        if ([401, 403, 404].includes(response.status)) { endSession(); return false; }
        if (!response.ok) throw new Error("Conexão indisponível.");
        return true;
    }
    function watch() {
        baseline = true; lastAlert = null;
        subscription?.dispose();
        subscription = connection.stream("Watch", clientId).subscribe({
            next(state) {
                const first = baseline;
                baseline = false;
                count.textContent = state.unread;
                for (const messageCount of messageCounts) {
                    messageCount.textContent = state.unreadMessages ?? 0;
                }
                status.textContent = "Conectado · atualização automática";
                if (!first && state.alertAt && (!lastAlert || state.alertAt > lastAlert)) void notify(state.alertAt);
                lastAlert = state.alertAt;
                void refresh();
            },
            error() { void connection.stop(); },
            complete() { if (!stopped) void connection.stop(); }
        });
    }
    async function start() {
        clearTimeout(retry);
        if (stopped) return;
        try { if (!await authorized()) return; await connection.start(); watch(); }
        catch { status.textContent = "Sem conexão. Tentando novamente…"; retry = setTimeout(start, 10000); }
    }
    connection.onreconnecting(() => { status.textContent = "Reconectando…"; baseline = true; });
    connection.onreconnected(watch);
    connection.onclose(() => { if (!stopped) { baseline = true; retry = setTimeout(start, 3000); } });
    document.addEventListener("submit", event => {
        if (event.target.action?.includes("/account/logout")) {
            stopped = true; clearTimeout(retry); void connection.stop();
        }
    });
    window.addEventListener("storage", event => {
        if (event.key === key) {
            try {
                const p = JSON.parse(event.newValue || "{}");
                enabled.checked = p.enabled === true;
                if (["1", "2", "3"].includes(p.tone)) tone.value = p.tone;
                if (Number.isFinite(p.volume)) volume.value = Math.max(0, Math.min(100, p.volume));
            } catch { /* ignore malformed preference */ }
        }
    });
    window.addEventListener("pageshow", event => { if (event.persisted) location.reload(); });
    window.addEventListener("pagehide", () => { stopped = true; clearTimeout(retry); clearTimeout(roomTimer); void connection.stop(); });
    // Reception changes and time expiry do not change the general chat revision.
    // Revalidate the room even during a quiet conversation, preserving drafts on refresh.
    async function refreshRoom() {
        if (stopped) return;
        if (!document.hidden) await refresh();
        if (!stopped) roomTimer = setTimeout(refreshRoom, 3000);
    }
    if (room) {
        roomTimer = setTimeout(refreshRoom, 3000);
        document.addEventListener("visibilitychange", () => { if (!document.hidden) void refresh(); });
    }
    void start();
})();



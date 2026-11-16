"use strict";
(() => {
    // Reusable compositor. Source camera/microphone tracks belong to the call and are NEVER stopped here.
    window.createAppointmentRecordingMixer = async sources => {
        if (sources.length < 2 || sources.length > 4) throw Error("Confira os participantes conectados.");
        const canvas = document.createElement("canvas"); canvas.width = 960; canvas.height = 540;
        const graphics = canvas.getContext("2d");
        const audio = new AudioContext(), output = audio.createMediaStreamDestination(), nodes = [];
        let paint, video, disposed = false;
        const dispose = () => {
            if (disposed) return; disposed = true; clearInterval(paint);
            nodes.forEach(node => node.disconnect());
            video?.getTracks().forEach(track => track.stop()); output.stream.getTracks().forEach(track => track.stop());
            void audio.close().catch(() => {});
        };
        try {
            let resumeTimer;
            try { await Promise.race([audio.resume(), new Promise((_, reject) => { resumeTimer = setTimeout(() => reject(Error("Autorize o áudio do navegador antes de gravar.")), 5000); })]); }
            finally { clearTimeout(resumeTimer); }
            for (const source of sources) {
                const track = source.stream.getAudioTracks()[0];
                if (!track || track.readyState === "ended") throw Error("Áudio de um participante indisponível.");
                const input = audio.createMediaStreamSource(new MediaStream([track])), gain = audio.createGain();
                gain.gain.value = 1 / Math.sqrt(sources.length); input.connect(gain).connect(output); nodes.push(input, gain);
            }
            const draw = () => {
                graphics.fillStyle = "#152329"; graphics.fillRect(0, 0, canvas.width, canvas.height);
                const columns = 2, rows = sources.length > 2 ? 2 : 1, width = canvas.width / columns, height = canvas.height / rows;
                sources.forEach((source, i) => {
                    const x = (i % columns) * width, y = Math.floor(i / columns) * height;
                    const v = source.video;
                    if (v.readyState >= 2 && v.videoWidth > 0) {
                        const scale = Math.min(width / v.videoWidth, (height - 28) / v.videoHeight);
                        const w = v.videoWidth * scale, h = v.videoHeight * scale;
                        graphics.drawImage(v, x + (width - w) / 2, y + (height - 28 - h) / 2, w, h);
                    }
                    graphics.fillStyle = "#102017"; graphics.fillRect(x, y + height - 28, width, 28);
                    graphics.fillStyle = "#fff"; graphics.font = "16px sans-serif";
                    graphics.fillText(String(source.name).slice(0, 100), x + 8, y + height - 8, width - 16);
                });
            };
            draw(); paint = setInterval(draw, 80); video = canvas.captureStream(12);
            const stream = new MediaStream([...video.getVideoTracks(), ...output.stream.getAudioTracks()]);
            return { stream, dispose };
        } catch (error) { dispose(); throw error; }
    };

    const root = document.querySelector("#appointment-recording");
    if (!root) return;
    const status = root.querySelector("#recording-status"), start = root.querySelector("#recording-start"), stop = root.querySelector("#recording-stop");
    const base = "/api/video/recordings", mime = "video/webm;codecs=vp8,opus";
    const token = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value || "";
    let active, starting = false, pollTimer, retired = false, allowAction = false, generation = 0, startingAbort;
    const encode = value => new TextEncoder().encode(value);
    const hash = async value => [...new Uint8Array(await crypto.subtle.digest("SHA-256", value))].map(b => b.toString(16).padStart(2, "0")).join("");
    const request = async (path, body, extra = {}) => {
        const sentAt = performance.now();
        const response = await fetch(base + path, { method: "POST", credentials: "same-origin", cache: "no-store",
            headers: { RequestVerificationToken: token(), "Content-Type": "application/json", ...extra.headers },
            body: body === undefined ? undefined : JSON.stringify(body), ...extra });
        if (!response.ok) {
            const error = await response.json().catch(() => ({}));
            throw Error(error.detail || error.title || "O envio da gravação foi interrompido.");
        }
        if (response.status === 204) return null;
        const value = await response.json();
        return { ...value, _elapsedMs: Math.max(0, performance.now() - sentAt) };
    };
    function buttons() { if (start) { start.disabled = starting || !!active; stop.hidden = !active; stop.disabled = !!active?.stopping; } }
    function dispose(state) { clearTimeout(state.beat); clearTimeout(state.end); clearInterval(state.watchdog); state.mixer?.dispose(); }
    function interrupt(message = "Gravação interrompida. A chamada e o chat continuam disponíveis.") {
        const state = active; active = null; ++generation;
        if (state) {
            state.aborted = true; clearTimeout(state.closing); state.abort.abort();
            if (state.recorder?.state !== "inactive") { try { state.recorder.stop(); } catch { /* already stopped */ } }
            dispose(state);
            void request(`/${state.id}/interrupt`, undefined, { keepalive: true }).catch(() => {});
        }
        status.textContent = message; buttons();
    }
    async function beat(state) {
        if (active !== state || state.stopping) return;
        try {
            const lease = await request(`/${state.id}/heartbeat`, undefined, { signal: state.abort.signal });
            state.lease = performance.now() + Math.max(0, Math.min(10000, Date.parse(lease.leaseUntil) - Date.parse(lease.serverNow || new Date().toISOString())) - (lease._elapsedMs || 0));
            if (active === state) state.beat = setTimeout(() => void beat(state), 2000);
        } catch { if (active === state) interrupt(); }
    }
    async function upload(state, blob) {
        for (let offset = 0; offset < blob.size; offset += 1048576) {
            if (state.aborted) return;
            const piece = blob.slice(offset, offset + 1048576), sequence = state.chunks;
            const digest = await hash(await piece.arrayBuffer());
            for (let attempt = 0;; attempt++) {
                try {
                    await request(`/${state.id}/chunks/${sequence}`, undefined, { signal: state.abort.signal,
                        body: piece, headers: { RequestVerificationToken: token(), "Content-Type": "application/octet-stream", "X-Chunk-SHA256": digest } });
                    break;
                } catch (error) {
                    if (attempt >= 2 || state.aborted) throw error;
                    await new Promise(resolve => setTimeout(resolve, [150, 450][attempt]));
                }
            }
            state.manifest += `${sequence}:${piece.size}:${digest}\n`; state.chunks++; state.bytes += piece.size;
        }
    }
    function data(state, blob) {
        if (state.aborted || !blob.size) return;
        state.queued += blob.size;
        if (state.queued > 8388608) { interrupt("O envio ficou lento demais. A gravação foi interrompida para limitar o uso de memória."); return; }
        state.queue = state.queue.then(() => upload(state, blob)).catch(() => {
            if (active === state) interrupt();
        }).finally(() => { state.queued -= blob.size; });
    }
    async function finish() {
        const state = active;
        if (!state) return;
        if (state.stopping) return state.finishing;
        state.stopping = true; clearTimeout(state.beat); clearTimeout(state.end); buttons();
        status.textContent = "Parando a captura e concluindo o envio privado…";
        state.closing = setTimeout(() => { if (active === state) interrupt("O prazo de envio terminou. A gravação foi interrompida, sem publicação."); }, 25000);
        state.finishing = (async () => {
            try {
                await request(`/${state.id}/seal`, undefined, { signal: state.abort.signal });
                // dataavailable (including the last blob) precedes stop. Await both before sending the manifest.
                const stopped = new Promise((resolve, reject) => {
                    state.recorder.addEventListener("stop", resolve, { once: true });
                    state.recorder.addEventListener("error", reject, { once: true });
                });
                state.recorder.stop(); await stopped; dispose(state); await state.queue;
                if (state.aborted || active !== state) return;
                await request(`/${state.id}/complete`, { chunks: state.chunks, bytes: state.bytes, manifestHash: await hash(encode(state.manifest)) }, { signal: state.abort.signal });
                if (active !== state) return;
                clearTimeout(state.closing); active = null; ++generation; status.textContent = "Envio privado concluído. Arquivo aguardando validação; reprodução e download ainda indisponíveis."; buttons();
            } catch { if (active === state) interrupt(); }
        })();
        return state.finishing;
    }
    async function enter() {
        if (active || starting) return;
        const sources = window.AppointmentVideoCapture?.snapshot();
        if (!sources) { status.textContent = "Entre na chamada e aguarde todos os participantes conectarem antes de gravar."; return; }
        starting = true; buttons(); const epoch = ++generation;
        const startup = new AbortController(); startingAbort = startup;
        const startupTimer = setTimeout(() => startup.abort(), 10000);
        let allocation, mixer;
        try {
            const response = await fetch(`${base}/status/${root.dataset.appointment}`, { credentials: "same-origin", cache: "no-store", signal: startup.signal });
            if (!response.ok) throw Error("Não foi possível conferir as confirmações.");
            const current = await response.json();
            if (!current.consent.isCurrent || current.consent.state !== "Confirmed") throw Error("Abra Preparação da gravação e aguarde a confirmação individual de todos.");
            allocation = await request("/start", { appointmentId: root.dataset.appointment, operationId: crypto.randomUUID(),
                consentId: current.consent.requestId, connectionId: sources.connectionId }, { signal: startup.signal });
            allocation._leaseDeadline = performance.now() + Math.max(0, Math.min(10000, Date.parse(allocation.leaseUntil) - Date.parse(allocation.serverNow || new Date().toISOString())) - (allocation._elapsedMs || 0));
            allocation._endsDeadline = performance.now() + Date.parse(allocation.endsAt) - Date.parse(allocation.serverNow || new Date().toISOString()) - (allocation._elapsedMs || 0);
            if (retired || epoch !== generation || startup.signal.aborted || sources.key !== window.AppointmentVideoCapture?.snapshot()?.key) throw Error("A chamada mudou antes da gravação começar.");
            mixer = await window.createAppointmentRecordingMixer(sources.sources);
            if (performance.now() >= allocation._leaseDeadline) throw Error("A autorização expirou durante a preparação. Tente novamente.");
            if (retired || epoch !== generation || startup.signal.aborted || sources.key !== window.AppointmentVideoCapture?.snapshot()?.key) throw Error("A chamada mudou antes da gravação começar.");
            const state = { id: allocation.id, mixer, abort: new AbortController(), queue: Promise.resolve(), chunks: 0, bytes: 0,
                queued: 0, manifest: "", aborted: false, lease: allocation._leaseDeadline };
            state.recorder = new MediaRecorder(mixer.stream, { mimeType: mime, videoBitsPerSecond: 500000, audioBitsPerSecond: 64000 });
            active = state;
            state.recorder.ondataavailable = event => data(state, event.data);
            state.recorder.onerror = () => { if (active === state) interrupt(); };
            state.recorder.start(1000); status.textContent = "Gravando áudio, vídeo e tela compartilhada. Mantenha esta aba aberta até concluir o envio.";
            state.beat = setTimeout(() => void beat(state), 2000);
            state.watchdog = setInterval(() => { if (active === state && !state.stopping && performance.now() >= state.lease) interrupt(); }, 1000);
            state.end = setTimeout(() => void finish(), Math.max(0, allocation._endsDeadline - performance.now() - 5000));
        } catch (error) {
            mixer?.dispose();
            if (allocation) void request(`/${allocation.id}/interrupt`).catch(() => {});
            status.textContent = error.name === "AbortError" ? "Não foi possível confirmar o início. Aguarde e tente novamente." : (error.message || "Não foi possível iniciar a gravação.");
        } finally { clearTimeout(startupTimer); startingAbort = null; starting = false; buttons(); }
    }
    start?.addEventListener("click", () => void enter()); stop?.addEventListener("click", () => void finish());
    async function poll() {
        if (retired) return;
        if (active?.stopping) { pollTimer = setTimeout(() => void poll(), 2000); return; }
        const epoch = generation;
        try {
            const response = await fetch(`${base}/status/${root.dataset.appointment}`, { credentials: "same-origin", cache: "no-store" });
            if (epoch !== generation || active?.stopping) return;
            if (!response.ok) { if (active) interrupt(); return; }
            const current = await response.json(), capture = current.capture;
            if (epoch !== generation || active?.stopping) return;
            if (active && (performance.now() >= active.lease || capture?.id !== active.id || capture.state === "Interrupted" || !current.consent.isCurrent)) interrupt();
            else if (!active && !starting && capture) {
                status.textContent = capture.state === "Capturing" ? "Gravação em andamento na aba do responsável. Áudio, vídeo e tela podem ser registrados."
                    : capture.state === "Closing" ? "O responsável está concluindo o envio privado da gravação."
                    : capture.state === "AwaitingValidation" ? "Envio privado concluído. Arquivo aguardando validação, sem reprodução ou download."
                    : "A gravação foi interrompida e não foi publicada como concluída.";
            }
        } catch { if (active && !active.stopping && epoch === generation) interrupt(); }
        finally { if (!retired) pollTimer = setTimeout(() => void poll(), 2000); }
    }
    // Finish/leave waits for the final block. Browser termination cannot wait and is marked interrupted by the lease worker.
    document.addEventListener("submit", event => {
        if (!active || allowAction || !event.target.action?.includes("handler=Finish")) return;
        event.preventDefault(); event.stopImmediatePropagation(); const form = event.target, submitter = event.submitter;
        void finish().finally(() => { allowAction = true; form.requestSubmit(submitter || undefined); allowAction = false; });
    }, true);
    document.querySelector("#video-leave")?.addEventListener("click", event => {
        if (!active || allowAction) return;
        event.preventDefault(); event.stopImmediatePropagation(); const button = event.currentTarget;
        void finish().finally(() => { allowAction = true; button.click(); allowAction = false; });
    }, true);
    window.addEventListener("appointment-video-roster-changed", () => { if (active && !active.stopping) interrupt("A composição da chamada mudou. A gravação foi interrompida; o atendimento continua."); });
    window.addEventListener("appointment-video-stopped", () => { if (active && !active.stopping) interrupt(); });
    window.addEventListener("pagehide", () => { retired = true; startingAbort?.abort(); clearTimeout(pollTimer); if (active) interrupt(); });
    const supported = window.isSecureContext && window.MediaRecorder?.isTypeSupported(mime) && window.AudioContext && window.crypto?.subtle
        && !/Android|iPhone|iPad/i.test(navigator.userAgent);
    if (start && !supported) { start.disabled = true; status.textContent = "Para gravar, use Chrome ou Edge no computador com HTTPS. A chamada continua disponível."; }
    void poll();
})();

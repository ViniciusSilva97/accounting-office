"use strict";
(() => {
    const root = document.querySelector("#appointment-video");
    const join = root?.querySelector("#video-join");
    if (!join) return;
    const status = root.querySelector("#video-status");
    const audioOnly = root.querySelector("#video-audio-only");
    const microphone = root.querySelector("#video-microphone");
    const camera = root.querySelector("#video-camera");
    const share = root.querySelector("#video-share");
    const leave = root.querySelector("#video-leave");
    const play = root.querySelector("#video-play");
    const localVideo = root.querySelector("#video-local");
    const remoteVideo = root.querySelector("#video-remote");
    const streams = root.querySelector(".video-streams");
    const peers = new Map(), known = new Set(), details = new Map(), departed = new Set();
    let generation = 0, phase = "idle", connection, localStream, displayStream, session, heartbeat, sharing = false;
    let earlySignals = [], nextView = 0;
    const stopTracks = stream => stream?.getTracks().forEach(track => track.stop());
    const current = state => peers.get(state.peerId) === state;

    function controls(active) {
        join.hidden = active; join.disabled = phase === "joining";
        audioOnly.disabled = active || phase === "joining";
        microphone.hidden = leave.hidden = !active;
        camera.hidden = !active || !localStream?.getVideoTracks().length;
        share.hidden = !active || !navigator.mediaDevices?.getDisplayMedia;
        share.disabled = sharing || (!peers.size && !displayStream);
        streams.hidden = !active;
    }
    function updateStatus() {
        const count = [...peers.values()].filter(item => item.pc.connectionState === "connected").length;
        status.textContent = count ? `Chamada conectada com ${count} participante(s).`
            : peers.size ? "Conectando aos participantes…" : "Aguardando os participantes…";
        controls(phase === "active");
    }
    function caption(state) {
        const peer = details.get(state.peerId);
        state.figure.querySelector("figcaption").textContent = peer
            ? `${peer.name} · ${peer.isPortal ? "Empresa" : "Escritório"}` : "Participante";
    }
    function view(peerId) {
        const video = remoteVideo.dataset.videoPeer ? document.createElement("video") : remoteVideo;
        let figure = video.closest("figure");
        if (!figure) {
            figure = document.createElement("figure");
            if (video.parentNode) video.before(figure); else streams.append(figure);
            figure.append(video);
        }
        if (!figure.querySelector("figcaption")) figure.append(document.createElement("figcaption"));
        if (video !== remoteVideo) video.id = `video-remote-${++nextView}`;
        video.autoplay = true; video.playsInline = true; video.dataset.videoPeer = peerId;
        return { video, figure };
    }
    function closePeer(peerId) {
        const state = peers.get(peerId);
        peers.delete(peerId);
        if (!state) return;
        state.pc.ontrack = state.pc.onicecandidate = state.pc.onnegotiationneeded = state.pc.onconnectionstatechange = null;
        state.pc.close(); state.video.srcObject = null;
        if (state.video === remoteVideo) {
            delete remoteVideo.dataset.videoPeer;
            state.figure.querySelector("figcaption").textContent = "Aguardando participante";
        } else state.figure.remove();
    }
    async function stopCall(message = "Você saiu da chamada. A conversa continua disponível.") {
        window.dispatchEvent(new CustomEvent("appointment-video-stopped"));
        ++generation; phase = "idle"; clearTimeout(heartbeat);
        const previous = connection; connection = null; session = null;
        for (const id of [...peers.keys()]) closePeer(id);
        stopTracks(displayStream); displayStream = null;
        stopTracks(localStream); localStream = null; localVideo.srcObject = null;
        earlySignals = []; known.clear(); details.clear(); departed.clear(); sharing = false;
        camera.disabled = false; share.textContent = "Compartilhar tela"; play.hidden = true;
        controls(false); status.textContent = message;
        if (previous) {
            void previous.invoke("Leave").catch(() => {});
            try { await previous.stop(); } catch { /* media is already stopped */ }
        }
    }
    async function sendSignal(state, signal) {
        if (!current(state) || phase !== "active" || !connection) return;
        await connection.invoke("Signal", state.peerId, signal);
    }
    function reportFailure() { void stopCall("A chamada foi interrompida. Tente entrar novamente ou continue pelo chat."); }
    function peerFailure(state) {
        if (!current(state)) return;
        known.delete(state.peerId); details.delete(state.peerId); closePeer(state.peerId); updateStatus();
        status.textContent = "A conexão com um participante foi interrompida. Saia e entre na chamada para reconectar. O chat continua disponível.";
    }
    function connectPeer(peerId) {
        if (!session || !known.has(peerId) || peerId === session.connectionId || peers.has(peerId) || peers.size >= (session.groupEnabled ? 3 : 1)) return;
        const pc = new RTCPeerConnection({ iceServers: session.media.iceServers, iceTransportPolicy: session.media.iceTransportPolicy });
        const state = { pc, peerId, polite: session.groupEnabled ? session.connectionId > peerId : session.polite,
            creating: false, answering: false, ignoring: false, collided: false, candidates: [], videoSender: null,
            receiving: Promise.resolve(), pending: 0, ...view(peerId) };
        peers.set(peerId, state); caption(state);
        pc.onicecandidate = event => {
            if (event.candidate) void sendSignal(state, { kind: "ice", data: JSON.stringify(event.candidate.toJSON()) })
                .catch(() => peerFailure(state));
        };
        pc.onnegotiationneeded = async () => {
            // One deterministic initiator starts each pair. Both sides may renegotiate
            // after the first exchange, using perfect negotiation for later collisions.
            if (state.polite && !pc.remoteDescription) return;
            try {
                state.creating = true; await pc.setLocalDescription();
                await sendSignal(state, { kind: pc.localDescription.type, data: pc.localDescription.sdp });
            } catch { peerFailure(state); }
            finally { state.creating = false; }
        };
        pc.ontrack = event => {
            if (!current(state)) return;
            // Audio-only screen sharing and joining during a screen share can use distinct
            // source streams. Keep both tracks playing in this participant's single tile.
            state.video.srcObject ||= new MediaStream();
            if (!state.video.srcObject.getTracks().includes(event.track)) state.video.srcObject.addTrack(event.track);
            void state.video.play().catch(() => { if (current(state)) play.hidden = false; });
        };
        pc.onconnectionstatechange = () => {
            if (!current(state)) return;
            if (pc.connectionState === "failed") peerFailure(state);
            else if (pc.connectionState === "disconnected") status.textContent = "A conexão com um participante está instável. O chat continua disponível.";
            else updateStatus();
        };
        localStream.getTracks().forEach(track => {
            if (track.kind === "video" && displayStream) return;
            const sender = pc.addTrack(track, localStream);
            if (track.kind === "video") state.videoSender = sender;
        });
        if (displayStream) state.videoSender = pc.addTrack(displayStream.getVideoTracks()[0], displayStream);
        updateStatus();
    }
    async function addCandidate(state, candidate) {
        // Glare can produce candidates for both the rolled-back offer and the accepted answer.
        // Keep early answer candidates, but discard candidates from a different ICE generation.
        const ufrag = candidate.usernameFragment;
        if (ufrag && !state.pc.remoteDescription.sdp.split(/\r?\n/).includes(`a=ice-ufrag:${ufrag}`)) return;
        try { await state.pc.addIceCandidate(candidate); }
        catch (error) { if (!state.collided || error.name !== "OperationError") throw error; }
    }
    async function receive(state, signal) {
        if (!current(state)) return;
        const { pc } = state;
        if (signal.kind === "ice") {
            const candidate = JSON.parse(signal.data);
            if (!pc.remoteDescription || state.ignoring) { if (state.candidates.length < 100) state.candidates.push(candidate); }
            else await addCandidate(state, candidate);
            return;
        }
        const collision = signal.kind === "offer" && (state.creating || (pc.signalingState !== "stable" && !state.answering));
        state.collided ||= collision;
        state.ignoring = collision && !state.polite;
        if (state.ignoring) return;
        state.answering = signal.kind === "answer";
        try { await pc.setRemoteDescription({ type: signal.kind, sdp: signal.data }); }
        finally { state.answering = false; }
        if (!current(state)) return;
        for (const candidate of state.candidates.splice(0)) await addCandidate(state, candidate);
        if (signal.kind === "offer") {
            await pc.setLocalDescription();
            await sendSignal(state, { kind: pc.localDescription.type, data: pc.localDescription.sdp });
        }
    }
    function enqueueSignal(envelope, epoch) {
        if (epoch !== generation) return;
        if (!session) { if (earlySignals.length < 100) earlySignals.push(envelope); return; }
        const state = peers.get(envelope.from);
        // Signals cannot introduce peers or recreate a connection after departure.
        if (!state || state.pending >= 100) return;
        state.pending++;
        state.receiving = state.receiving.then(() => { if (epoch === generation) return receive(state, envelope.signal); })
            .catch(() => { if (epoch === generation) peerFailure(state); }).finally(() => state.pending--);
    }
    async function verify(epoch) {
        if (epoch !== generation || !connection) return;
        try { await connection.invoke("Heartbeat"); }
        catch { if (epoch === generation) reportFailure(); return; }
        if (epoch === generation) heartbeat = setTimeout(() => void verify(epoch), 5000);
    }
    async function enter() {
        if (phase !== "idle") return;
        const epoch = ++generation; phase = "joining"; controls(false);
        status.textContent = "Preparando câmera e microfone…";
        try {
            const captured = await navigator.mediaDevices.getUserMedia({ audio: true, video: !audioOnly.checked });
            if (epoch !== generation) { stopTracks(captured); return; }
            localStream = captured; localVideo.srcObject = captured;
            microphone.textContent = "Silenciar microfone"; microphone.setAttribute("aria-pressed", "false");
            camera.textContent = "Desligar câmera"; camera.setAttribute("aria-pressed", "false");
            const transport = new signalR.HubConnectionBuilder().withUrl("/api/video/hub").build(); connection = transport;
            transport.on("ReceiveSignal", envelope => enqueueSignal(envelope, epoch));
            transport.on("PeerDetails", peer => {
                if (epoch !== generation || departed.has(peer.connectionId) || (details.size >= 3 && !details.has(peer.connectionId))) return;
                details.set(peer.connectionId, peer);
                const state = peers.get(peer.connectionId); if (state) caption(state);
            });
            transport.on("PeerJoined", peerId => {
                if (epoch !== generation || known.size >= 3) return;
                window.dispatchEvent(new CustomEvent("appointment-video-roster-changed"));
                departed.delete(peerId); known.add(peerId); connectPeer(peerId);
            });
            transport.on("PeerLeft", peerId => {
                if (epoch !== generation) return;
                window.dispatchEvent(new CustomEvent("appointment-video-roster-changed"));
                if (!session && departed.size < 64) departed.add(peerId);
                known.delete(peerId); details.delete(peerId); closePeer(peerId);
                if (session) updateStatus();
            });
            transport.on("Closed", () => { if (epoch === generation) void stopCall("Seu acesso à chamada foi encerrado. Acompanhe o atendimento na agenda."); });
            transport.onclose(() => { if (epoch === generation) reportFailure(); });
            await transport.start();
            if (epoch !== generation) { await transport.stop(); return; }
            const admitted = await transport.invoke("JoinSession", root.dataset.videoAppointment);
            if (epoch !== generation) { await transport.stop(); return; }
            session = admitted; phase = "active";
            const snapshot = session.participants || (session.peerId ? [{ connectionId: session.peerId }] : []);
            for (const peer of snapshot) {
                if (departed.has(peer.connectionId) || known.size >= 3) continue;
                known.add(peer.connectionId); if (peer.name) details.set(peer.connectionId, peer);
            }
            for (const id of known) connectPeer(id);
            departed.clear(); updateStatus();
            for (const envelope of earlySignals.splice(0)) enqueueSignal(envelope, epoch);
            heartbeat = setTimeout(() => void verify(epoch), 5000);
        } catch (error) {
            if (epoch !== generation) return;
            let message = "Não foi possível entrar na chamada. Tente novamente ou continue pelo chat.";
            if (error.name === "NotAllowedError") message = "Autorize o microfone e, se desejar vídeo, a câmera nas permissões do navegador.";
            else if (error.name === "NotFoundError") message = "Dispositivo não encontrado. Confira o microfone ou tente entrar apenas com áudio.";
            else if (error.message?.includes("outra aba ou dispositivo")) message = "Você já está nesta chamada em outra aba ou dispositivo. Saia da chamada anterior.";
            await stopCall(message);
        }
    }
    window.AppointmentVideoCapture = {
        snapshot() {
            if (phase !== "active" || !session || !localStream || !peers.size
                || [...peers.values()].some(p => p.pc.connectionState !== "connected" || !p.video.srcObject?.getAudioTracks().length)) return null;
            return { connectionId: session.connectionId,
                key: [session.connectionId, ...peers.keys()].sort().join("|"),
                sources: [{ name: "Responsável", video: localVideo, stream: localStream }, ...[...peers.values()].map(p =>
                    ({ name: details.get(p.peerId)?.name || "Participante", video: p.video, stream: p.video.srcObject }))] };
        }
    };
    join.addEventListener("click", () => void enter());
    leave.addEventListener("click", () => void stopCall());
    microphone.addEventListener("click", () => {
        const tracks = localStream?.getAudioTracks() || [], enabled = !tracks[0]?.enabled;
        tracks.forEach(track => track.enabled = enabled);
        microphone.textContent = enabled ? "Silenciar microfone" : "Ativar microfone";
        microphone.setAttribute("aria-pressed", String(!enabled));
    });
    camera.addEventListener("click", () => {
        const tracks = localStream?.getVideoTracks() || [], enabled = !tracks[0]?.enabled;
        tracks.forEach(track => track.enabled = enabled);
        camera.textContent = enabled ? "Desligar câmera" : "Ativar câmera";
        camera.setAttribute("aria-pressed", String(!enabled));
    });
    async function replaceVideo(state, track, stream) {
        if (!current(state)) return;
        if (state.videoSender) await state.videoSender.replaceTrack(track);
        else if (track) state.videoSender = state.pc.addTrack(track, stream);
    }
    async function stopSharing() {
        const screen = displayStream; displayStream = null; stopTracks(screen);
        const epoch = generation, track = localStream?.getVideoTracks()[0] || null;
        await Promise.all([...peers.values()].map(state => replaceVideo(state, track, localStream).catch(() => peerFailure(state))));
        if (epoch !== generation) return;
        localVideo.srcObject = localStream || null;
        camera.disabled = false; share.textContent = "Compartilhar tela"; controls(phase === "active");
    }
    share.addEventListener("click", async () => {
        if (sharing || phase !== "active") return;
        const epoch = generation; sharing = true; controls(true);
        let screen; const swapped = [];
        try {
            if (displayStream) { await stopSharing(); return; }
            if (!peers.size) return;
            screen = await navigator.mediaDevices.getDisplayMedia({ video: true, audio: false });
            if (epoch !== generation) { stopTracks(screen); return; }
            const track = screen.getVideoTracks()[0]; displayStream = screen;
            for (const state of [...peers.values()]) {
                if (epoch !== generation) break;
                try { await replaceVideo(state, track, screen); swapped.push(state); }
                catch (error) { if (current(state)) throw error; }
            }
            if (epoch !== generation) { stopTracks(screen); return; }
            track.onended = () => { if (displayStream === screen) void stopSharing(); };
            localVideo.srcObject = screen; camera.disabled = true; share.textContent = "Parar compartilhamento";
        } catch (error) {
            stopTracks(screen); if (displayStream === screen) displayStream = null;
            if (epoch !== generation) return;
            await Promise.all(swapped.map(state => replaceVideo(state, localStream?.getVideoTracks()[0] || null, localStream).catch(() => peerFailure(state))));
            if (epoch !== generation) return;
            if (error.name !== "NotAllowedError") status.textContent = "Não foi possível compartilhar a tela. A chamada continua.";
        } finally { if (epoch === generation) { sharing = false; controls(phase === "active"); } }
    });
    play.addEventListener("click", () => {
        void Promise.all([...peers.values()].map(state => state.video.play()))
            .then(() => { play.hidden = true; }).catch(() => { status.textContent = "Confira as permissões de áudio deste navegador."; });
    });
    window.addEventListener("appointment-room-closed", () => { void stopCall("Atendimento indisponível."); root.hidden = true; });
    window.addEventListener("pagehide", () => { void stopCall(); });
    document.addEventListener("submit", event => { if (event.target.action?.includes("handler=Finish")) void stopCall(); });
    if (!window.isSecureContext || !navigator.mediaDevices?.getUserMedia || !window.RTCPeerConnection || !window.signalR) {
        join.disabled = true;
        status.textContent = "Abra a sala por HTTPS em um navegador compatível para usar a chamada. O chat continua disponível.";
    }
})();

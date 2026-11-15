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
    let generation = 0, phase = "idle", connection, localStream, displayStream, session, rtc, heartbeat;
    let earlyPeer, earlySignals = [], receiving = Promise.resolve();
    const stopTracks = stream => stream?.getTracks().forEach(track => track.stop());

    function controls(active) {
        join.hidden = active; join.disabled = phase === "joining";
        audioOnly.disabled = active || phase === "joining";
        microphone.hidden = leave.hidden = !active;
        camera.hidden = !active || !localStream?.getVideoTracks().length;
        share.hidden = !active || !navigator.mediaDevices?.getDisplayMedia;
        share.disabled = !rtc;
        streams.hidden = !active;
    }
    function closePeer() {
        const previous = rtc;
        rtc = null;
        if (previous) {
            previous.pc.ontrack = previous.pc.onicecandidate = previous.pc.onnegotiationneeded = previous.pc.onconnectionstatechange = null;
            previous.pc.close();
        }
        stopTracks(displayStream); displayStream = null;
        localVideo.srcObject = localStream || null;
        remoteVideo.srcObject = null;
        camera.disabled = false; share.textContent = "Compartilhar tela"; play.hidden = true;
    }
    async function stopCall(message = "Você saiu da chamada. A conversa continua disponível.") {
        ++generation; phase = "idle";
        clearTimeout(heartbeat);
        const previous = connection; connection = null; session = null;
        closePeer(); stopTracks(localStream); localStream = null;
        localVideo.srcObject = null;
        earlySignals = []; earlyPeer = null; receiving = Promise.resolve();
        controls(false); status.textContent = message;
        if (previous) {
            void previous.invoke("Leave").catch(() => {});
            try { await previous.stop(); } catch { /* media is already stopped */ }
        }
    }
    async function sendSignal(state, signal) {
        if (rtc !== state || phase !== "active" || !connection) return;
        await connection.invoke("Signal", state.peerId, signal);
    }
    function reportFailure() { void stopCall("A chamada foi interrompida. Tente entrar novamente ou continue pelo chat."); }

    function connectPeer(peerId) {
        if (!session || rtc?.peerId === peerId) return;
        closePeer();
        const pc = new RTCPeerConnection({ iceServers: session.media.iceServers, iceTransportPolicy: session.media.iceTransportPolicy });
        const state = { pc, peerId, creating: false, answering: false, ignoring: false, candidates: [], videoSender: null };
        rtc = state;
        pc.onicecandidate = event => {
            if (event.candidate) void sendSignal(state, { kind: "ice", data: JSON.stringify(event.candidate.toJSON()) })
                .catch(() => { if (rtc === state) reportFailure(); });
        };
        pc.onnegotiationneeded = async () => {
            try {
                state.creating = true;
                await pc.setLocalDescription();
                await sendSignal(state, { kind: pc.localDescription.type, data: pc.localDescription.sdp });
            } catch { if (rtc === state) reportFailure(); }
            finally { state.creating = false; }
        };
        pc.ontrack = event => {
            if (rtc !== state) return;
            if (event.streams[0]) remoteVideo.srcObject = event.streams[0];
            else {
                remoteVideo.srcObject ||= new MediaStream();
                remoteVideo.srcObject.addTrack(event.track);
            }
            void remoteVideo.play().catch(() => { play.hidden = false; });
        };
        pc.onconnectionstatechange = () => {
            if (rtc !== state) return;
            if (pc.connectionState === "connected") status.textContent = "Chamada conectada.";
            else if (pc.connectionState === "disconnected") status.textContent = "A conexão da chamada está instável. O chat continua disponível.";
            else if (pc.connectionState === "failed") reportFailure();
        };
        localStream.getTracks().forEach(track => {
            const sender = pc.addTrack(track, localStream);
            if (track.kind === "video") state.videoSender = sender;
        });
        share.disabled = false;
        status.textContent = "Conectando ao outro participante…";
    }

    async function receive(envelope) {
        if (!session) { if (earlySignals.length < 100) earlySignals.push(envelope); return; }
        if (!rtc) connectPeer(envelope.from);
        const state = rtc;
        if (!state || state.peerId !== envelope.from) return;
        try {
            const { pc } = state, signal = envelope.signal;
            if (signal.kind === "ice") {
                if (state.ignoring) return;
                const candidate = JSON.parse(signal.data);
                if (!pc.remoteDescription) {
                    if (state.candidates.length < 100) state.candidates.push(candidate);
                } else await pc.addIceCandidate(candidate);
                return;
            }
            const collision = signal.kind === "offer" && (state.creating || (pc.signalingState !== "stable" && !state.answering));
            state.ignoring = collision && !session.polite;
            if (state.ignoring) { state.candidates = []; return; }
            state.answering = signal.kind === "answer";
            try { await pc.setRemoteDescription({ type: signal.kind, sdp: signal.data }); }
            finally { state.answering = false; }
            if (rtc !== state) return;
            for (const candidate of state.candidates.splice(0)) await pc.addIceCandidate(candidate);
            if (signal.kind === "offer") {
                await pc.setLocalDescription();
                await sendSignal(state, { kind: pc.localDescription.type, data: pc.localDescription.sdp });
            }
        } catch (error) {
            // Late failures from a departed peer must not tear down the waiting/replacement call.
            if (rtc === state) throw error;
        }
    }
    function enqueueSignal(envelope, epoch) {
        receiving = receiving.then(() => { if (epoch === generation) return receive(envelope); })
            .catch(() => { if (epoch === generation) reportFailure(); });
    }
    async function verify(epoch) {
        if (epoch !== generation || !connection) return;
        try { await connection.invoke("Heartbeat"); }
        catch { if (epoch === generation) reportFailure(); return; }
        if (epoch === generation) heartbeat = setTimeout(() => void verify(epoch), 5000);
    }

    async function enter() {
        if (phase !== "idle") return;
        const epoch = ++generation;
        phase = "joining"; controls(false);
        status.textContent = "Preparando câmera e microfone…";
        try {
            const captured = await navigator.mediaDevices.getUserMedia({ audio: true, video: !audioOnly.checked });
            if (epoch !== generation) { stopTracks(captured); return; }
            localStream = captured; localVideo.srcObject = captured;
            microphone.textContent = "Silenciar microfone"; microphone.setAttribute("aria-pressed", "false");
            camera.textContent = "Desligar câmera"; camera.setAttribute("aria-pressed", "false");
            const transport = new signalR.HubConnectionBuilder().withUrl("/api/video/hub").build();
            connection = transport;
            transport.on("ReceiveSignal", envelope => enqueueSignal(envelope, epoch));
            transport.on("PeerJoined", peerId => {
                if (epoch !== generation) return;
                if (!session) earlyPeer = peerId; else connectPeer(peerId);
            });
            transport.on("PeerLeft", peerId => {
                if (epoch !== generation || rtc?.peerId !== peerId) return;
                closePeer(); share.disabled = true;
                status.textContent = "O outro participante saiu. Aguardando sua entrada…";
            });
            transport.on("Closed", () => { if (epoch === generation) void stopCall("Seu acesso à chamada foi encerrado. Acompanhe o atendimento na agenda."); });
            transport.onclose(() => { if (epoch === generation) reportFailure(); });
            await transport.start();
            if (epoch !== generation) { await transport.stop(); return; }
            const admitted = await transport.invoke("Join", root.dataset.videoAppointment);
            if (epoch !== generation) { await transport.stop(); return; }
            session = admitted; phase = "active"; controls(true);
            status.textContent = "Aguardando o outro participante…";
            if (earlyPeer || session.peerId) connectPeer(earlyPeer || session.peerId);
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
    join.addEventListener("click", () => void enter());
    leave.addEventListener("click", () => void stopCall());
    microphone.addEventListener("click", () => {
        const tracks = localStream?.getAudioTracks() || [];
        const enabled = !tracks[0]?.enabled;
        tracks.forEach(track => track.enabled = enabled);
        microphone.textContent = enabled ? "Silenciar microfone" : "Ativar microfone";
        microphone.setAttribute("aria-pressed", String(!enabled));
    });
    camera.addEventListener("click", () => {
        const tracks = localStream?.getVideoTracks() || [];
        const enabled = !tracks[0]?.enabled;
        tracks.forEach(track => track.enabled = enabled);
        camera.textContent = enabled ? "Desligar câmera" : "Ativar câmera";
        camera.setAttribute("aria-pressed", String(!enabled));
    });
    async function stopSharing() {
        const screen = displayStream; displayStream = null;
        stopTracks(screen);
        const track = localStream?.getVideoTracks()[0] || null;
        const sender = rtc?.videoSender;
        if (sender) await sender.replaceTrack(track);
        localVideo.srcObject = localStream || null;
        camera.disabled = false; share.textContent = "Compartilhar tela";
    }
    share.addEventListener("click", async () => {
        if (displayStream) { try { await stopSharing(); } catch { reportFailure(); } return; }
        const state = rtc, epoch = generation;
        if (!state) return;
        let screen;
        try {
            screen = await navigator.mediaDevices.getDisplayMedia({ video: true, audio: false });
            if (epoch !== generation || rtc !== state) { stopTracks(screen); return; }
            const track = screen.getVideoTracks()[0];
            const sender = state.videoSender;
            displayStream = screen;
            if (sender) await sender.replaceTrack(track); else state.videoSender = state.pc.addTrack(track, screen);
            track.onended = () => { void stopSharing().catch(reportFailure); };
            localVideo.srcObject = screen; camera.disabled = true; share.textContent = "Parar compartilhamento";
        } catch (error) {
            stopTracks(screen);
            if (displayStream === screen) displayStream = null;
            if (error.name !== "NotAllowedError") status.textContent = "Não foi possível compartilhar a tela. A chamada continua.";
        }
    });
    play.addEventListener("click", () => { void remoteVideo.play().then(() => { play.hidden = true; }).catch(() => { status.textContent = "Confira as permissões de áudio deste navegador."; }); });
    window.addEventListener("appointment-room-closed", () => {
        void stopCall("Atendimento indisponível.");
        root.hidden = true;
    });
    window.addEventListener("pagehide", () => { void stopCall(); });
    document.addEventListener("submit", event => { if (event.target.action?.includes("handler=Finish")) void stopCall(); });
    if (!window.isSecureContext || !navigator.mediaDevices?.getUserMedia || !window.RTCPeerConnection || !window.signalR) {
        join.disabled = true;
        status.textContent = "Abra a sala por HTTPS em um navegador compatível para usar a chamada. O chat continua disponível.";
    }
})();

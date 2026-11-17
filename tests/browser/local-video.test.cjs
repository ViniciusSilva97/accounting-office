const { test } = require('node:test');
const assert = require('node:assert/strict');
const http = require('node:http');
const { readFileSync } = require('node:fs');
const { chromium } = require('playwright');

const recording = readFileSync(__dirname + '/../../src/AccountingOffice.Api/wwwroot/appointment-recording.js');
const script = readFileSync(`${__dirname}/../../src/AccountingOffice.Api/wwwroot/appointment-video.js`);
const fixture = `<!doctype html><html lang="pt-BR"><meta charset="utf-8"><title>Teste local de mídia</title>
<section id="appointment-video" data-video-appointment="local-test"><p id="video-status"></p>
<div class="video-streams" hidden><video id="video-local" autoplay muted playsinline></video><video id="video-remote" autoplay playsinline></video></div>
<input id="video-audio-only" type="checkbox"><button id="video-join">Entrar</button><button id="video-microphone" hidden>Microfone</button>
<button id="video-camera" hidden>Câmera</button><button id="video-share" hidden>Tela</button><button id="video-play" hidden>Áudio</button>
<button id="video-leave" hidden>Sair</button></section><div id="live-support"></div><script src="/appointment-video.js"></script><script src="/appointment-recording.js"></script></html>`;

for (const groupEnabled of [false, true]) test(`localhost carries actual WebRTC audio/video across ${groupEnabled ? 4 : 2} isolated sessions and releases devices on leave/revocation`, { timeout: 90000 }, async () => {
    const server = http.createServer((request, response) => {
        if (request.url === '/') { response.setHeader('Content-Type', 'text/html; charset=utf-8'); response.end(fixture); }
        else if (request.url === '/appointment-recording.js') { response.setHeader('Content-Type', 'application/javascript'); response.end(recording); }
        else if (request.url === '/appointment-video.js') { response.setHeader('Content-Type', 'application/javascript'); response.end(script); }
        else { response.statusCode = 404; response.end(); }
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    const origin = `http://localhost:${server.address().port}`;
    let browser;
    try {
        browser = await chromium.launch({ headless: true,
            ...(process.env.CHROME_BIN ? { executablePath: process.env.CHROME_BIN } : { channel: 'chrome' }),
            args: ['--use-fake-device-for-media-stream', '--use-fake-ui-for-media-stream', '--autoplay-policy=no-user-gesture-required', '--mute-audio'] });
        const peers = new Map(), signals = [];
        async function deliver(peer, event, data) {
            if (peer && !peer.page.isClosed()) await peer.page.evaluate(({ event, data }) => window.__videoEvents[event]?.(data), { event, data });
        }
        async function participant(role) {
            const context = await browser.newContext({ permissions: ['camera', 'microphone'] });
            const page = await context.newPage();
            const record = { role, page, active: false, id: null, count: 0 }; peers.set(role, record);
            await page.exposeBinding('videoInvoke', async (_, name, args) => {
                const others = [...peers.values()].filter(item => item !== record && item.active);
                const description = peer => ({ connectionId: peer.id, name: peer.role, isPortal: peer.role.includes('portal') });
                if (name === 'JoinSession') {
                    record.active = true; record.id = `${role}-${++record.count}`;
                    for (const other of others) { await deliver(other, 'PeerDetails', description(record)); await deliver(other, 'PeerJoined', record.id); }
                    return { connectionId: record.id, peerId: others[0]?.id ?? null, polite: role === 'portal', groupEnabled, participants: others.map(description),
                        media: { iceServers: [], iceTransportPolicy: 'all', expiresAt: new Date(Date.now() + 60000).toISOString() } };
                }
                if (name === 'Signal') {
                    signals.push({ from: record.id, to: args[0], kind: args[1].kind });
                    const receiver = [...peers.values()].find(item => item.active && item.id === args[0]);
                    if (!record.active || !receiver) throw Error('Participant has left');
                    await deliver(receiver, 'ReceiveSignal', { from: record.id, signal: args[1] });
                }
                if (name === 'Heartbeat' && !record.active) throw Error('Revoked');
                if (name === 'Leave' && record.active) {
                    record.active = false; for (const other of others) await deliver(other, 'PeerLeft', record.id);
                }
            });
            await page.addInitScript(() => {
                window.__pcs = []; window.__captures = [];
                const NativePeer = window.RTCPeerConnection;
                window.RTCPeerConnection = class extends NativePeer { constructor(config) { super(config); window.__pcs.push(this); } };
                const capture = navigator.mediaDevices.getUserMedia.bind(navigator.mediaDevices);
                navigator.mediaDevices.getUserMedia = async constraints => { const stream = await capture(constraints); window.__captures.push(stream); return stream; };
                // Synthetic native video substitutes for OS display selection in this harness.
                navigator.mediaDevices.getDisplayMedia = () => navigator.mediaDevices.getUserMedia({ audio: false, video: true });
                window.signalR = { HubConnectionBuilder: class {
                    withUrl(url) { if (url !== '/api/video/hub') throw Error('Wrong signaling route'); return this; }
                    build() {
                        const events = {}; window.__videoEvents = events;
                        return { on: (name, fn) => events[name] = fn, onclose: fn => events.close = fn,
                            start: async () => {}, stop: async () => events.close?.(), invoke: (name, ...args) => window.videoInvoke(name, args) };
                    }
                } };
            });
            await page.goto(origin);
            assert.equal(await page.evaluate(() => window.isSecureContext), true);
            return record;
        }
        const office = await participant('office'); const portal = await participant('portal');
        const all = [office, portal];
        if (groupEnabled) all.push(await participant('office-guest'), await participant('portal-guest'));
        for (const peer of all) assert.equal(await peer.page.evaluate(() => window.__captures.length), 0);
        if (groupEnabled) await Promise.all(all.map(peer => peer.page.locator('#video-join').click()));
        else for (const peer of all) await peer.page.locator('#video-join').click();
        async function connected(peer, expected = all.length - 1, expectedVideo = expected) {
            const deadline = Date.now() + 15000;
            let observed;
            do {
                observed = await peer.page.evaluate(async () => {
                    const pcs = window.__pcs.filter(pc => pc.connectionState !== 'closed');
                    const received = await Promise.all(pcs.map(async pc => {
                        const stats = [...(await pc.getStats()).values()].filter(item => item.type === 'inbound-rtp');
                        return { state: pc.connectionState, signaling: pc.signalingState, local: pc.localDescription?.type, remote: pc.remoteDescription?.type, audio: stats.some(item => item.kind === 'audio' && item.bytesReceived > 0),
                            video: stats.some(item => item.kind === 'video' && item.framesDecoded > 0), servers: pc.getConfiguration().iceServers.length };
                    }));
                    return { received, captures: window.__captures.length, status: document.querySelector('#video-status').textContent };
                });
                if (observed.received.length === expected && observed.received.every(item => item.state === 'connected' && item.audio) && observed.received.filter(item => item.video).length >= expectedVideo) return observed;
                await new Promise(resolve => setTimeout(resolve, 100));
            } while (Date.now() < deadline);
            assert.fail(`${peer.role} did not receive media: ${JSON.stringify(observed)} signals=${JSON.stringify(signals)}`);
        }
        const media = await Promise.all(all.map(peer => connected(peer)));
        assert.ok(media.every(item => item.received.every(pair => pair.servers === 0)));
        assert.ok(media.every(item => item.captures === 1));
        if (groupEnabled) {
            await office.page.bringToFront();
            const result = await office.page.evaluate(async () => {
                const snapshot = window.AppointmentVideoCapture.snapshot();
                const mixer = await window.createAppointmentRecordingMixer(snapshot.sources);
                const recorder = new MediaRecorder(mixer.stream, { mimeType: 'video/webm;codecs=vp8,opus' });
                const chunks = []; recorder.ondataavailable = event => { if (event.data.size) chunks.push(event.data); };
                recorder.start(200);
                // Wait for observable recorder output, with a deadline, instead of assuming
                // a loaded CI runner produces frames within one second.
                const deadline = performance.now() + 10000;
                while (chunks.reduce((sum, chunk) => sum + chunk.size, 0) <= 1000 && performance.now() < deadline)
                    await new Promise(resolve => setTimeout(resolve, 100));
                await new Promise(resolve => { recorder.onstop = resolve; recorder.stop(); }); mixer.dispose();
                const file = new Blob(chunks);
                return { sources: snapshot.sources.length, bytes: file.size, magic: [...new Uint8Array(await file.slice(0, 4).arrayBuffer())],
                    live: snapshot.sources.every(source => source.stream.getAudioTracks().every(track => track.readyState === 'live')) };
            });
            assert.equal(result.sources, 4); assert.equal(result.live, true); assert.ok(result.bytes > 1000, `insufficient recorder output: ${JSON.stringify(result)}`);
            assert.deepEqual(result.magic, [0x1a, 0x45, 0xdf, 0xa3]);
        }
        await office.page.locator('#video-microphone').click();
        assert.equal(await office.page.evaluate(() => window.__captures[0].getAudioTracks()[0].enabled), false);
        await office.page.locator('#video-microphone').click();
        await office.page.locator('#video-leave').click();
        await office.page.waitForFunction(() => window.__captures.every(stream => stream.getTracks().every(track => track.readyState === 'ended')));
        if (!groupEnabled) await portal.page.waitForFunction(() => document.querySelector('#video-status').textContent.includes('Aguardando'));
        else await Promise.all(all.slice(1).map(peer => connected(peer, 2)));
        assert.equal(await portal.page.evaluate(() => window.__captures[0].getAudioTracks()[0].readyState), 'live');
        if (groupEnabled) await office.page.locator('#video-audio-only').check();
        await office.page.locator('#video-join').click();
        await Promise.all(all.map(peer => connected(peer, all.length - 1, groupEnabled && peer !== office ? 2 : all.length - 1)));
        if (groupEnabled) {
            await office.page.locator('#video-share').click();
            await Promise.all(all.map(peer => connected(peer)));
            // The newly added screen track must not replace playback of the audio-only stream.
            for (const peer of all.slice(1)) assert.equal(await peer.page.evaluate(() =>
                [...document.querySelectorAll('video[data-video-peer]')].every(video => video.srcObject?.getAudioTracks().length === 1)), true);
            await office.page.locator('#video-share').click();
        }
        for (const peer of all) { peer.active = false; await deliver(peer, 'Closed'); }
        for (const peer of all) await peer.page.waitForFunction(() => window.__captures.every(stream => stream.getTracks().every(track => track.readyState === 'ended')));
    } finally {
        await browser?.close();
        await new Promise(resolve => server.close(resolve));
    }
});

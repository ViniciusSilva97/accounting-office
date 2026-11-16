const { test } = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { JSDOM } = require('jsdom');
const source = readFileSync(`${__dirname}/../../src/AccountingOffice.Api/wwwroot/appointment-video.js`, 'utf8');
const flush = () => new Promise(resolve => setImmediate(resolve));
const html = `<section id="appointment-video" data-video-appointment="appointment-1">
<p id="video-status"></p><div class="video-streams" hidden><video id="video-local"></video><video id="video-remote"></video></div>
<input id="video-audio-only" type="checkbox"><button id="video-join">Entrar</button><button id="video-microphone" hidden></button>
<button id="video-camera" hidden></button><button id="video-share" hidden></button><button id="video-play" hidden></button><button id="video-leave" hidden></button></section>`;
function track(kind) { return { kind, enabled: true, stopped: false, stop() { this.stopped = true; } }; }
function stream(tracks) { return { getTracks: () => tracks, getVideoTracks: () => tracks.filter(t => t.kind === 'video'), getAudioTracks: () => tracks.filter(t => t.kind === 'audio'), addTrack: item => tracks.push(item) }; }
function fixture({ secure = true, mediaError = null, pendingMedia = false, peer = 'peer-2', polite = true, participants = null, groupEnabled = false } = {}) {
    const dom = new JSDOM(html, { url: 'https://office.example/appointments/appointment-1/room', runScripts: 'outside-only', pretendToBeVisual: true });
    const w = dom.window, events = {}, timers = [], invocations = [], pcs = [], captures = [], screens = [];
    let resolveMedia, failReplace = false, stopCount = 0, deniedHeartbeat = false;
    Object.defineProperty(w, 'isSecureContext', { value: secure });
    w.setTimeout = fn => { timers.push(fn); return timers.length; }; w.clearTimeout = () => {};
    w.HTMLMediaElement.prototype.play = async function() {};
    Object.defineProperty(w.navigator, 'mediaDevices', { value: {
        getUserMedia: async constraints => {
            const captured = stream([track('audio'), ...(constraints.video ? [track('video')] : [])]);
            captures.push({ constraints, stream: captured });
            if (mediaError) throw Object.assign(new Error('permission'), { name: mediaError });
            if (pendingMedia) return new Promise(resolve => resolveMedia = () => resolve(captured));
            return captured;
        },
        getDisplayMedia: async () => { const captured = stream([track('video')]); screens.push(captured); return captured; }
    } });
    w.MediaStream = class { constructor() { return stream([]); } };
    w.RTCPeerConnection = class {
        constructor(configuration) { this.configuration = configuration; this.senders = []; this.signalingState = 'stable'; this.connectionState = 'new'; this.candidates = []; pcs.push(this); }
        addTrack(track) { const sender = { track, replaceTrack: async next => { if (failReplace) throw Error('replace'); sender.track = next; } }; this.senders.push(sender); return sender; }
        getSenders() { return this.senders; }
        async setLocalDescription() { const type = this.signalingState === 'have-remote-offer' ? 'answer' : 'offer'; this.localDescription = { type, sdp: 'v=0\nlocal-sdp' }; this.signalingState = type === 'offer' ? 'have-local-offer' : 'stable'; }
        async setRemoteDescription(description) { this.remoteDescription = description; this.signalingState = description.type === 'offer' ? 'have-remote-offer' : 'stable'; }
        async addIceCandidate(candidate) { this.candidates.push(candidate); }
        close() { this.closed = true; }
    };
    const connection = {
        on: (name, fn) => events[name] = fn, onclose: fn => events.close = fn,
        start: async () => {}, stop: async () => { stopCount++; events.close?.(); },
        invoke: async (name, ...args) => {
            invocations.push({ name, args });
            if (name === 'JoinSession') return { connectionId: 'self-1', peerId: peer, polite, participants, groupEnabled, media: { iceServers: [{ urls: ['turn:relay.example:3478'], username: 'expiry:nonce', credential: 'temporary' }], iceTransportPolicy: 'relay' } };
            if (name === 'Heartbeat' && deniedHeartbeat) throw Error('revoked');
        }
    };
    w.signalR = { HubConnectionBuilder: class { withUrl(url) { assert.equal(url, '/api/video/hub'); return this; } build() { return connection; } } };
    w.eval(source);
    const click = id => w.document.getElementById(id).click();
    return { w, dom, events, timers, invocations, pcs, captures, screens, click, resolveMedia: () => resolveMedia(),
        failReplace: () => failReplace = true, denyHeartbeat: () => deniedHeartbeat = true, stopCount: () => stopCount };
}

test('camera is opt-in and leaving stops every captured track without ending the room', async () => {
    const f = fixture(); await flush(); assert.equal(f.captures.length, 0);
    f.click('video-join'); await flush();
    assert.equal(f.captures.length, 1); assert.equal(f.invocations[0].name, 'JoinSession');
    assert.equal(f.pcs[0].configuration.iceTransportPolicy, 'relay');
    f.click('video-microphone'); f.click('video-camera');
    assert.equal(f.captures[0].stream.getAudioTracks()[0].enabled, false);
    assert.equal(f.captures[0].stream.getVideoTracks()[0].enabled, false);
    f.click('video-leave'); await flush();
    assert.ok(f.captures[0].stream.getTracks().every(t => t.stopped)); assert.equal(f.pcs[0].closed, true);
    assert.equal(f.w.document.querySelector('#video-join').hidden, false);
    assert.match(f.w.document.querySelector('#video-status').textContent, /conversa continua/);
    assert.equal(f.w.document.querySelector('#appointment-video').hidden, false);
    f.dom.window.close();
});

test('audio-only calls can share and stop a screen repeatedly without accumulating senders', async () => {
    const f = fixture(); f.w.document.querySelector('#video-audio-only').checked = true;
    f.click('video-join'); await flush(); assert.equal(f.captures[0].constraints.video, false);
    const pc = f.pcs[0];
    f.click('video-share'); await flush(); assert.equal(pc.senders.length, 2);
    f.click('video-share'); await flush(); assert.equal(f.screens[0].getTracks()[0].stopped, true);
    f.click('video-share'); await flush(); assert.equal(pc.senders.length, 2);
    f.events.Closed(); await flush();
    assert.ok(f.screens.every(s => s.getTracks().every(t => t.stopped)));
    assert.ok(f.captures[0].stream.getTracks().every(t => t.stopped));
    f.dom.window.close();
});

test('failed screen replacement releases the display capture and keeps the microphone', async () => {
    const f = fixture(); f.click('video-join'); await flush(); f.failReplace();
    f.click('video-share'); await flush();
    assert.equal(f.screens[0].getTracks()[0].stopped, true);
    assert.equal(f.captures[0].stream.getAudioTracks()[0].stopped, false);
    f.click('video-leave'); await flush(); f.dom.window.close();
});

test('server revocation, failed heartbeat and transport loss stop local media', async () => {
    for (const reason of ['closed', 'heartbeat', 'transport', 'room']) {
        const f = fixture(); f.click('video-join'); await flush();
        if (reason === 'closed') f.events.Closed();
        if (reason === 'transport') f.events.close();
        if (reason === 'room') f.w.dispatchEvent(new f.w.CustomEvent('appointment-room-closed'));
        if (reason === 'heartbeat') { f.denyHeartbeat(); await f.timers[0](); }
        await flush(); assert.ok(f.captures[0].stream.getTracks().every(t => t.stopped), reason);
        assert.equal(f.w.document.querySelector('#video-local').srcObject, null);
        if (reason === 'room') assert.equal(f.w.document.querySelector('#appointment-video').hidden, true);
        f.dom.window.close();
    }
});

test('navigation while browser permission is pending releases a late media stream', async () => {
    const f = fixture({ pendingMedia: true }); f.click('video-join'); await flush();
    f.w.dispatchEvent(new f.w.Event('pagehide')); f.resolveMedia(); await flush();
    assert.ok(f.captures[0].stream.getTracks().every(t => t.stopped)); assert.equal(f.invocations.length, 0);
    f.dom.window.close();
});

test('ICE arriving before the description is queued and the polite peer answers an incoming offer', async () => {
    const f = fixture(); f.click('video-join'); await flush();
    f.events.ReceiveSignal({ from: 'peer-2', signal: { kind: 'ice', data: JSON.stringify({ candidate: 'candidate:example' }) } }); await flush();
    assert.equal(f.pcs[0].candidates.length, 0);
    f.events.ReceiveSignal({ from: 'peer-2', signal: { kind: 'offer', data: 'v=0\nremote-offer' } }); await flush();
    assert.equal(f.pcs[0].candidates.length, 1);
    assert.equal(f.pcs[0].remoteDescription.type, 'offer');
    assert.ok(f.invocations.some(i => i.name === 'Signal' && i.args[1].kind === 'answer'));
    f.click('video-leave'); await flush(); f.dom.window.close();
});

test('simultaneous offers are ignored by the impolite peer, including their ICE candidates', async () => {
    const f = fixture({ polite: false }); f.click('video-join'); await flush();
    await f.pcs[0].onnegotiationneeded();
    f.events.ReceiveSignal({ from: 'peer-2', signal: { kind: 'offer', data: 'v=0\ncolliding-offer' } });
    f.events.ReceiveSignal({ from: 'peer-2', signal: { kind: 'ice', data: JSON.stringify({ candidate: 'ignored', usernameFragment: 'ignored-offer' }) } }); await flush();
    assert.equal(f.pcs[0].remoteDescription, undefined); assert.equal(f.pcs[0].candidates.length, 0);
    f.events.ReceiveSignal({ from: 'peer-2', signal: { kind: 'answer', data: 'v=0\nanswer' } }); await flush();
    assert.equal(f.pcs[0].remoteDescription.type, 'answer');
    f.click('video-leave'); await flush(); f.dom.window.close();
});

test('a departed peer clears playback and a rejoining participant gets a fresh connection', async () => {
    const f = fixture(); f.click('video-join'); await flush();
    const remote = stream([track('audio')]); f.pcs[0].ontrack({ streams: [remote], track: remote.getTracks()[0] }); await flush();
    assert.equal(f.w.document.querySelector('#video-remote').srcObject.getAudioTracks()[0], remote.getAudioTracks()[0]);
    f.events.PeerLeft('peer-2'); await flush(); assert.equal(f.pcs[0].closed, true);
    assert.equal(f.w.document.querySelector('#video-remote').srcObject, null);
    assert.equal(f.captures[0].stream.getTracks()[0].stopped, false);
    f.events.PeerJoined('peer-3'); await flush(); assert.equal(f.pcs.length, 2);
    f.events.ReceiveSignal({ from: 'peer-2', signal: { kind: 'offer', data: 'old-peer' } }); await flush();
    assert.equal(f.pcs[1].remoteDescription, undefined);
    f.click('video-leave'); await flush(); f.dom.window.close();
});

test('a late negotiation failure from a departed peer does not stop the participant waiting in the room', async () => {
    const f = fixture(); f.click('video-join'); await flush();
    let rejectRemote;
    f.pcs[0].setRemoteDescription = () => new Promise((resolve, reject) => rejectRemote = reject);
    f.events.ReceiveSignal({ from: 'peer-2', signal: { kind: 'offer', data: 'v=0\npending' } }); await flush();
    f.events.PeerLeft('peer-2'); rejectRemote(Error('old peer closed')); await flush();
    assert.equal(f.captures[0].stream.getTracks()[0].stopped, false);
    assert.match(f.w.document.querySelector('#video-status').textContent, /Aguardando/);
    f.click('video-leave'); await flush(); f.dom.window.close();
});

test('permission denial and insecure origins keep chat usable without starting a transport', async () => {
    const insecure = fixture({ secure: false }); insecure.click('video-join'); await flush();
    assert.equal(insecure.captures.length, 0); assert.equal(insecure.invocations.length, 0); insecure.dom.window.close();
    const denied = fixture({ mediaError: 'NotAllowedError' }); denied.click('video-join'); await flush();
    assert.equal(denied.invocations.length, 0);
    assert.match(denied.w.document.querySelector('#video-status').textContent, /Autorize/);
    assert.equal(denied.w.document.querySelector('#video-join').disabled, false); denied.dom.window.close();
});

test('group negotiation uses independent queues, collision roles and safe participant captions', async () => {
    const participants = ['a', 'z', 'm'].map(connectionId => ({ connectionId, name: '<img onerror=bad()>', isPortal: true }));
    const f = fixture({ groupEnabled: true, participants }); f.click('video-join'); await flush();
    assert.equal(f.pcs.length, 3); assert.equal(f.captures.length, 1);
    assert.equal(f.w.document.querySelectorAll('.video-streams img').length, 0);
    assert.match(f.w.document.querySelector('.video-streams figcaption').textContent, /<img onerror=bad\(\)>/);
    // self-1 is polite toward a/m, impolite toward z, irrespective of the participants' portal roles.
    for (const pc of f.pcs) { pc.remoteDescription = { type: 'answer', sdp: 'established' }; await pc.onnegotiationneeded(); }
    for (const from of ['a', 'z', 'm']) f.events.ReceiveSignal({ from, signal: { kind: 'offer', data: 'colliding' } });
    await flush();
    assert.equal(f.pcs[0].remoteDescription.type, 'offer'); assert.equal(f.pcs[1].remoteDescription.sdp, 'established');
    assert.equal(f.pcs[2].remoteDescription.type, 'offer');
    let resolveRemote;
    f.pcs[0].setRemoteDescription = () => new Promise(resolve => resolveRemote = resolve);
    f.events.ReceiveSignal({ from: 'a', signal: { kind: 'offer', data: 'pending' } }); await flush();
    f.events.ReceiveSignal({ from: 'z', signal: { kind: 'answer', data: 'independent' } }); await flush();
    assert.equal(f.pcs[1].remoteDescription.sdp, 'independent');
    f.events.PeerLeft('a'); resolveRemote(); await flush();
    assert.equal(f.pcs[1].closed, undefined); assert.equal(f.captures[0].stream.getAudioTracks()[0].stopped, false);
    f.events.ReceiveSignal({ from: 'a', signal: { kind: 'offer', data: 'late' } }); await flush();
    assert.equal(f.pcs.length, 3);
    f.click('video-leave'); await flush(); f.dom.window.close();
});

test('screen capture fans out, survives one departure and is reused for a new group participant', async () => {
    const f = fixture({ groupEnabled: true, participants: ['a', 'b', 'c'].map(connectionId => ({ connectionId })) });
    f.click('video-join'); await flush(); f.click('video-share'); await flush();
    const screen = f.screens[0].getVideoTracks()[0];
    assert.ok(f.pcs.every(pc => pc.senders.find(sender => sender.track === screen)));
    f.events.PeerLeft('b'); await flush();
    assert.equal(screen.stopped, false); assert.equal(f.pcs[0].closed, undefined);
    f.events.PeerDetails({ connectionId: 'd', name: 'Novo convidado', isPortal: false });
    f.events.PeerJoined('d'); await flush();
    assert.equal(f.pcs.length, 4); assert.equal(f.captures.length, 1);
    assert.ok(f.pcs[3].senders.find(sender => sender.track === screen));
    f.click('video-share'); await flush(); assert.equal(screen.stopped, true);
    const camera = f.captures[0].stream.getVideoTracks()[0];
    for (const index of [0, 2, 3]) assert.ok(f.pcs[index].senders.find(sender => sender.track === camera));
    f.events.Closed(); await flush();
    assert.ok(f.pcs.every(pc => pc.closed)); assert.ok(f.captures[0].stream.getTracks().every(track => track.stopped));
    f.dom.window.close();
});

test('a failed pair preserves the other group media and cannot be resurrected by a late signal', async () => {
    const f = fixture({ groupEnabled: true, participants: ['a', 'b'].map(connectionId => ({ connectionId })) });
    f.click('video-join'); await flush();
    f.pcs[0].connectionState = 'failed'; f.pcs[0].onconnectionstatechange(); await flush();
    assert.equal(f.pcs[0].closed, true); assert.equal(f.pcs[1].closed, undefined);
    f.events.ReceiveSignal({ from: 'a', signal: { kind: 'offer', data: 'late' } }); await flush(); assert.equal(f.pcs.length, 2);
    f.click('video-leave'); await flush(); f.dom.window.close();
});

test('glare preserves ICE for an answer arriving after candidates and rejects the rolled-back generation', async () => {
    const f = fixture({ polite: false }); f.click('video-join'); await flush();
    await f.pcs[0].onnegotiationneeded();
    f.events.ReceiveSignal({ from: 'peer-2', signal: { kind: 'offer', data: 'v=0\na=ice-ufrag:rolled-back' } });
    for (const usernameFragment of ['rolled-back', 'accepted'])
        f.events.ReceiveSignal({ from: 'peer-2', signal: { kind: 'ice', data: JSON.stringify({ candidate: 'candidate:test', usernameFragment }) } });
    await flush(); assert.equal(f.pcs[0].candidates.length, 0);
    f.events.ReceiveSignal({ from: 'peer-2', signal: { kind: 'answer', data: 'v=0\na=ice-ufrag:accepted\n' } }); await flush();
    assert.equal(f.pcs[0].candidates.length, 1); assert.equal(f.pcs[0].candidates[0].usernameFragment, 'accepted');
    f.click('video-leave'); await flush(); f.dom.window.close();
});

test('a delayed screen replacement from an old call cannot change a newly joined group', async () => {
    const f = fixture({ groupEnabled: true, participants: ['a', 'b'].map(connectionId => ({ connectionId })) });
    f.click('video-join'); await flush();
    let release;
    f.pcs[0].senders.find(sender => sender.track.kind === 'video').replaceTrack = () => new Promise(resolve => release = resolve);
    f.click('video-share'); await flush();
    f.click('video-leave'); await flush(); f.click('video-join'); await flush();
    release(); await flush();
    assert.equal(f.pcs.length, 4); assert.equal(f.screens[0].getVideoTracks()[0].stopped, true);
    const camera = f.captures[1].stream.getVideoTracks()[0];
    assert.ok(f.pcs.slice(2).every(pc => pc.senders.find(sender => sender.track === camera)));
    f.click('video-leave'); await flush(); f.dom.window.close();
});

test('audio and screen tracks in separate incoming streams play together in the same participant tile', async () => {
    const f = fixture(); f.click('video-join'); await flush();
    const audio = track('audio'), video = track('video');
    f.pcs[0].ontrack({ streams: [stream([audio])], track: audio });
    f.pcs[0].ontrack({ streams: [stream([video])], track: video }); await flush();
    const received = f.w.document.querySelector('#video-remote').srcObject;
    assert.equal(received.getAudioTracks()[0], audio); assert.equal(received.getVideoTracks()[0], video);
    f.click('video-leave'); await flush(); f.dom.window.close();
});

test('each group pair has exactly one deterministic initial offerer and both sides can later renegotiate', async () => {
    const f = fixture({ groupEnabled: true, participants: ['a', 'z'].map(connectionId => ({ connectionId })) });
    f.click('video-join'); await flush();
    for (const pc of f.pcs) await pc.onnegotiationneeded();
    assert.equal(f.invocations.filter(item => item.name === 'Signal' && item.args[1].kind === 'offer').length, 1);
    assert.equal(f.invocations.find(item => item.name === 'Signal').args[0], 'z');
    f.events.ReceiveSignal({ from: 'a', signal: { kind: 'offer', data: 'v=0\ninitial' } }); await flush();
    await f.pcs[0].onnegotiationneeded();
    assert.ok(f.invocations.some(item => item.name === 'Signal' && item.args[0] === 'a' && item.args[1].kind === 'offer'));
    f.click('video-leave'); await flush(); f.dom.window.close();
});

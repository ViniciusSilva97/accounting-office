const { test } = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { webcrypto, createHash } = require('node:crypto');
const { JSDOM } = require('jsdom');
const source = readFileSync(__dirname + '/../../src/AccountingOffice.Api/wwwroot/appointment-recording.js', 'utf8');
const digest = bytes => createHash('sha256').update(bytes).digest('hex');
const last = Buffer.from([0x1a, 0x45, 0xdf, 0xa3, 7, 8, 9]);
const tick = () => new Promise(resolve => setImmediate(resolve));
async function until(predicate) { for (let i = 0; i < 200; i++) { if (predicate()) return; await new Promise(resolve => setTimeout(resolve, 2)); } assert.fail('Timed out waiting for recording action'); }
function fixture({ confirmed = true, pendingMixer = false } = {}) {
    const dom = new JSDOM('<input name="__RequestVerificationToken" value="test-token"><button id="video-leave">Sair</button>' +
        '<section id="appointment-recording" data-appointment="appointment" data-host="true"><p id="recording-status"></p>' +
        '<button id="recording-start">Gravar</button><button id="recording-stop" hidden>Parar</button></section>',
        { url: 'https://office.example/appointments/appointment/room', runScripts: 'outside-only' });
    const w = dom.window, calls = [], timers = [], intervals = [], recorders = [], inputs = [{ stopped: false }, { stopped: false }];
    let consent = confirmed, capture = null, mixerDisposed = 0, mixerResolve, heartbeatDenied = false;
    Object.defineProperty(w, 'isSecureContext', { value: true }); Object.defineProperty(w, 'crypto', { value: webcrypto });
    w.Blob = Blob; w.TextEncoder = TextEncoder; w.AudioContext = class {};
    w.setTimeout = (fn, delay) => { timers.push({ fn, delay }); return timers.length; }; w.clearTimeout = () => {};
    w.setInterval = fn => { intervals.push(fn); return intervals.length; }; w.clearInterval = () => {};
    w.MediaRecorder = class extends w.EventTarget {
        static isTypeSupported() { return true; }
        constructor(stream) { super(); this.stream = stream; this.state = 'inactive'; recorders.push(this); }
        start() { this.state = 'recording'; }
        emit(blob) { this.ondataavailable?.({ data: blob }); }
        stop() { this.state = 'inactive'; this.emit(new Blob([last])); this.dispatchEvent(new w.Event('stop')); }
    };
    w.AppointmentVideoCapture = { snapshot: () => ({ key: 'office|portal', connectionId: 'office', sources: inputs }) };
    w.fetch = async (url, init = {}) => {
        calls.push({ url, init });
        if (url.includes('/status/')) return { ok: true, status: 200, json: async () => ({ capture, consent: { requestId: 'consent', state: consent ? 'Confirmed' : 'Pending', isCurrent: consent } }) };
        assert.equal(init.headers.RequestVerificationToken, 'test-token');
        if (url.endsWith('/heartbeat') && heartbeatDenied) return { ok: false, status: 403, json: async () => ({ title: 'Revoked' }) };
        if (url.endsWith('/start')) {
            capture = { id: 'capture', state: 'Capturing', leaseUntil: new Date(Date.now() + 10000).toISOString(), endsAt: new Date(Date.now() + 60000).toISOString() };
            return { ok: true, status: 200, json: async () => capture };
        }
        if (url.endsWith('/heartbeat')) return { ok: true, status: 200, json: async () => capture };
        if (url.endsWith('/complete')) capture.state = 'AwaitingValidation';
        return { ok: true, status: 204 };
    };
    w.eval(source);
    const mixer = { stream: { owned: true }, dispose: () => mixerDisposed++ };
    w.createAppointmentRecordingMixer = async () => pendingMixer ? new Promise(resolve => mixerResolve = () => resolve(mixer)) : mixer;
    const click = id => w.document.getElementById(id).click();
    return { w, dom, calls, timers, intervals, recorders, inputs, click, mixerDisposed: () => mixerDisposed, resolveMixer: () => mixerResolve(),
        denyHeartbeat: () => heartbeatDenied = true, withdraw: () => consent = false };
}
test('capture is opt-in and requires all current confirmations before reserving a recorder', async () => {
    const f = fixture({ confirmed: false }); await tick(); assert.equal(f.recorders.length, 0);
    f.click('recording-start'); await until(() => f.w.document.querySelector('#recording-status').textContent.includes('confirmação individual'));
    assert.equal(f.recorders.length, 0); assert.ok(!f.calls.some(c => c.url.endsWith('/start'))); f.dom.window.close();
});
test('normal stop awaits the final blob and submits the ordered manifest without stopping call inputs', async () => {
    const f = fixture(); f.click('recording-start'); await until(() => f.recorders.length === 1);
    const first = Buffer.from([0x1a, 0x45, 0xdf, 0xa3, 1, 2]); f.recorders[0].emit(new Blob([first]));
    f.click('recording-stop'); await until(() => f.calls.some(c => c.url.endsWith('/complete')));
    const chunks = f.calls.filter(c => c.url.includes('/chunks/'));
    assert.deepEqual(chunks.map(c => c.url.split('/').at(-1)), ['0', '1']);
    assert.equal(chunks[0].init.headers['X-Chunk-SHA256'], digest(first)); assert.equal(chunks[1].init.headers['X-Chunk-SHA256'], digest(last));
    const complete = JSON.parse(f.calls.find(c => c.url.endsWith('/complete')).init.body);
    assert.equal(complete.chunks, 2); assert.equal(complete.bytes, first.length + last.length);
    assert.equal(complete.manifestHash, digest('0:' + first.length + ':' + digest(first) + '\n1:' + last.length + ':' + digest(last) + '\n'));
    assert.ok(f.mixerDisposed()); assert.ok(f.inputs.every(input => !input.stopped));
    assert.equal(f.recorders[0].state, 'inactive'); f.dom.window.close();
});
test('membership change, withdrawn confirmation and denied heartbeat interrupt without completing partial media', async () => {
    for (const reason of ['membership', 'consent', 'heartbeat']) {
        const f = fixture(); f.click('recording-start'); await until(() => f.recorders.length === 1);
        if (reason === 'membership') f.w.dispatchEvent(new f.w.CustomEvent('appointment-video-roster-changed'));
        if (reason === 'consent') f.withdraw(); if (reason === 'heartbeat') f.denyHeartbeat();
        if (reason !== 'membership') for (const timer of [...f.timers].filter(t => t.delay === 2000)) await timer.fn();
        await until(() => f.calls.some(c => c.url.endsWith('/interrupt')));
        assert.equal(f.recorders[0].state, 'inactive'); assert.ok(f.inputs.every(input => !input.stopped));
        assert.ok(!f.calls.some(c => c.url.endsWith('/complete'))); f.dom.window.close();
    }
});
test('page exit while compositor setup is pending releases late resources and never starts recording', async () => {
    const f = fixture({ pendingMixer: true }); f.click('recording-start'); await until(() => f.calls.some(c => c.url.endsWith('/start'))); await tick();
    f.w.dispatchEvent(new f.w.Event('pagehide')); f.resolveMixer(); await until(() => f.mixerDisposed() > 0);
    assert.equal(f.recorders.length, 0); assert.ok(f.calls.some(c => c.url.endsWith('/interrupt'))); f.dom.window.close();
});
test('bounded upload queue interrupts a stalled or oversized capture instead of buffering a meeting', async () => {
    const f = fixture(); f.click('recording-start'); await until(() => f.recorders.length === 1);
    f.recorders[0].emit(new Blob([new Uint8Array(8388609)])); await until(() => f.calls.some(c => c.url.endsWith('/interrupt')));
    assert.ok(!f.calls.some(c => c.url.includes('/chunks/'))); assert.ok(f.inputs.every(input => !input.stopped)); f.dom.window.close();
});

test('a separate local watchdog stops capture even when polling cannot renew the lease', async () => {
    const f = fixture(); f.click('recording-start'); await until(() => f.recorders.length === 1);
    const now = f.w.performance.now.bind(f.w.performance); f.w.performance.now = () => now() + 11000;
    for (const callback of f.intervals) callback();
    await until(() => f.calls.some(c => c.url.endsWith('/interrupt')));
    assert.equal(f.recorders[0].state, 'inactive'); assert.ok(!f.calls.some(c => c.url.endsWith('/complete')));
    f.dom.window.close();
});
test('a sealed final upload survives the call closing and still includes the last blob', async () => {
    const f = fixture(); f.click('recording-start'); await until(() => f.recorders.length === 1);
    f.click('recording-stop');
    f.w.dispatchEvent(new f.w.CustomEvent('appointment-video-stopped'));
    f.w.dispatchEvent(new f.w.CustomEvent('appointment-video-roster-changed'));
    await until(() => f.calls.some(c => c.url.endsWith('/complete')));
    assert.ok(!f.calls.some(c => c.url.endsWith('/interrupt'))); f.dom.window.close();
});

const { test } = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { JSDOM } = require('jsdom');
const vm = require('node:vm');
const source = readFileSync(`${__dirname}/../../src/AccountingOffice.Api/wwwroot/live.js`, 'utf8');
const clientId = '11111111-1111-1111-1111-111111111111';
const conversationId = '22222222-2222-2222-2222-222222222222';
const fieldId = 'support-message-' + conversationId;
const support = (text = 'Primeira mensagem', closed = false) => `<div id="live-support"><article data-conversation="${conversationId}"><ol class="support-thread"><li>${text}</li></ol>${closed ? '' : `<form method="post" action="?handler=Message"><input name="id" value="${clientId}"><input name="conversationId" value="${conversationId}"><input name="__RequestVerificationToken" value="csrf"><textarea id="${fieldId}" name="message"></textarea><button>Enviar</button></form>`}</article></div>`;
const tools = `<aside id="live-tools" data-user="user-1" data-portal="false"><span id="live-status"></span><a id="live-count"><span></span></a><a id="live-message-count"><span></span></a><input id="sound-enabled" type="checkbox"><select id="sound-tone"><option>1</option><option>2</option><option>3</option></select><input id="sound-volume" value="40"><button id="sound-preview"></button><p id="sound-feedback"></p></aside>`;
const flush = () => new Promise(resolve => setImmediate(resolve));
function fixture({ url = `https://office.example/clients/${clientId}/support`, noUuid = false, roomId = null, inbox = false } = {}) {
    const roomSupport = text => {
        if (inbox) return support(text).replace('id="live-support"', `id="live-support" data-portal-inbox data-selected-conversation="${conversationId}"`);
        if (roomId) return support(text).replace('id="live-support"', `id="live-support" data-appointment-room="${roomId}" data-client="${clientId}"`);
        return support(text);
    };
    const dom = new JSDOM(`<main>${roomSupport()}</main>${tools}`, { url, runScripts: 'outside-only', pretendToBeVisual: true });
    const w = dom.window;
    if (noUuid) Object.defineProperty(w.crypto, "randomUUID", { value: undefined });
    let observer, page = roomSupport(), plays = [], posts = [], reads = [], failPost = false, blocked = false, callbacks = {}, pageStatus = 200;
    const timers = [], streams = [], pageRequests = [];
    w.setTimeout = fn => { timers.push(fn); return timers.length; };
    w.clearTimeout = () => {};
    w.Audio = class { pause() {} async play() { if (blocked) throw Error('autoplay'); plays.push({ src: this.src, volume: this.volume }); } };
    Object.defineProperty(w.navigator, 'locks', { value: { request: async (key, options, run) => run({}) } });
    const connection = { start: async () => {}, stop: async () => {},
        stream: (...args) => { streams.push(args); return { subscribe: value => { observer = value; return { dispose() {} }; } }; },
        onreconnecting: fn => callbacks.reconnecting = fn, onreconnected: fn => callbacks.reconnected = fn, onclose: () => {} };
    w.signalR = { HubConnectionBuilder: class { withUrl() { return this; } withAutomaticReconnect() { return this; } build() { return connection; } } };
    w.fetch = async (url, init = {}) => {
        if (String(url).includes('handler=ReadMessages') && init.method === 'POST') {
            reads.push([...init.body.entries()]);
            return { ok: !failPost, status: failPost ? 500 : 200, url: w.location.href, text: async () => `<main>${page}</main>` };
        }
        if (url === '/api/live/message') {
            posts.push(JSON.parse(init.body));
            return { ok: !failPost, status: failPost ? 500 : 204, json: async () => ({ detail: 'Falha simulada' }) };
        }
        if (!url.startsWith('/api/live/state')) pageRequests.push(url);
        return { ok: pageStatus === 200, status: pageStatus, url: w.location.href, text: async () => `<main>${page}</main>` };
    };
    w.eval(source);
    return { w, dom, plays, posts, reads, callbacks, timers, streams, pageRequests, denyPage: () => pageStatus = 403,
        emit: state => observer.next(state), page: value => page = value,
        fail: value => failPost = value, block: () => blocked = true };
}
const state = (at, count = 1) => ({ revision: at, unread: count, alertAt: at });

test('portal inbox refresh keeps the selected conversation and the current draft', async () => {
    const f = fixture({ url: 'https://office.example/portal/support', inbox: true });
    await flush();
    f.w.document.getElementById(fieldId).value = 'Rascunho da conversa aberta';
    f.emit(state('2026-11-15T01:00:00Z'));
    await flush();
    f.emit(state('2026-11-15T01:01:00Z'));
    await flush();
    assert.equal(f.pageRequests.length, 2);
    assert.ok(f.pageRequests.every(path => path === `/portal/support?conversationId=${conversationId}`));
    assert.equal(f.w.document.getElementById(fieldId).value, 'Rascunho da conversa aberta');
    f.dom.window.close();
});

test('room chat refresh preserves the video panel and announces room closure to media controls', async () => {
    const roomId = '44444444-4444-4444-8444-444444444444';
    const f = fixture({ url: `https://office.example/appointments/${roomId}/room`, roomId }); await flush();
    const video = f.w.document.createElement('section'); video.id = 'appointment-video';
    const playback = {}; video.playback = playback;
    f.w.document.querySelector('main').prepend(video);
    let closed = false; f.w.addEventListener('appointment-room-closed', () => closed = true);
    f.page(support('Conversa atualizada durante a chamada')); f.emit(state('2026-11-15T01:00:00Z')); await flush();
    assert.equal(f.w.document.getElementById('appointment-video'), video);
    assert.equal(video.playback, playback);
    assert.match(f.w.document.querySelector('.support-thread').textContent, /durante a chamada/);
    f.denyPage(); await f.timers[0](); await flush();
    assert.equal(closed, true);
    f.dom.window.close();
});

test('room sends are scoped to the appointment and quiet rooms revalidate without a chat event', async () => {
    const roomId = '44444444-4444-4444-8444-444444444444';
    const f = fixture({ url: `https://office.example/appointments/${roomId}/room`, roomId });
    await flush();
    assert.equal(f.streams[0][1], clientId);
    let field = f.w.document.getElementById(fieldId); field.value = 'Mensagem na sala';
    field.form.dispatchEvent(new f.w.Event('submit', { bubbles: true, cancelable: true })); await flush();
    assert.equal(f.posts[0].appointmentId, roomId);
    field = f.w.document.getElementById(fieldId); field.value = 'Rascunho da sala'; field.focus();
    f.page(support('Resposta na sala'));
    await f.timers[0](); await flush();
    assert.match(f.w.document.querySelector('.support-thread').textContent, /Resposta na sala/);
    assert.equal(f.w.document.getElementById(fieldId).value, 'Rascunho da sala');
    f.denyPage(); await f.timers.at(-1)(); await flush();
    assert.equal(f.w.document.getElementById(fieldId), null);
    assert.doesNotMatch(f.w.document.querySelector('#live-support').textContent, /Resposta na sala|Rascunho da sala/);
    assert.match(f.w.document.querySelector('#live-support').textContent, /não está disponível/);
    assert.equal(f.w.document.querySelector('#live-support a').getAttribute('href'), '/appointments');
    f.dom.window.close();
});

test('receives a new reply while preserving draft, focus and caret; closed conversations preserve draft', async () => {
    const f = fixture(); await flush();
    let field = f.w.document.getElementById(fieldId);
    field.value = 'Rascunho que ainda não enviei'; field.focus(); field.setSelectionRange(5, 5);
    f.page(support('Resposta nova')); f.emit(state('2026-11-05T01:00:00Z')); await flush();
    field = f.w.document.getElementById(fieldId);
    assert.equal(field.value, 'Rascunho que ainda não enviei');
    assert.equal(f.w.document.activeElement.id, fieldId); assert.equal(field.selectionStart, 5);
    assert.match(f.w.document.querySelector('.support-thread').textContent, /Resposta nova/);
    f.page(support('Encerrado', true)); f.emit(state('2026-11-05T01:01:00Z')); await flush();
    assert.equal(f.w.document.getElementById(fieldId).value, 'Rascunho que ainda não enviei');
    assert.equal(f.w.document.getElementById(fieldId).readOnly, true);
    f.dom.window.close();
});

test('sound is opt-in, uses chosen tone and volume, deduplicates and stays silent on reconnect', async () => {
    const f = fixture(); await flush();
    f.emit(state('2026-11-05T01:00:00Z')); await flush(); assert.equal(f.plays.length, 0);
    const document = f.w.document;
    document.getElementById('sound-tone').value = '3'; document.getElementById('sound-volume').value = '25';
    document.getElementById('sound-enabled').checked = true;
    document.getElementById('sound-enabled').dispatchEvent(new f.w.Event('change')); await flush();
    assert.deepEqual(f.plays[0], { src: '/sounds/tone-3.mp3', volume: .25 });
    f.emit(state('2026-11-05T01:01:00Z')); await flush(); assert.equal(f.plays.length, 2);
    f.emit(state('2026-11-05T01:01:00Z')); await flush(); assert.equal(f.plays.length, 2);
    f.callbacks.reconnecting(); f.callbacks.reconnected();
    f.emit(state('2026-11-05T01:02:00Z', 4)); await flush(); assert.equal(f.plays.length, 2);
    assert.equal(document.querySelector('#live-count span').textContent, '4');
    f.block(); document.getElementById('sound-preview').click(); await flush();
    assert.match(document.getElementById('sound-feedback').textContent, /liberar o áudio/);
    f.dom.window.close();
});

test('an uncertain send preserves text and reuses operation key when user retries', async () => {
    const f = fixture(); await flush(); f.fail(true);
    let field = f.w.document.getElementById(fieldId); field.value = 'Minha resposta';
    field.form.dispatchEvent(new f.w.Event('submit', { bubbles: true, cancelable: true })); await flush();
    assert.equal(f.w.document.getElementById(fieldId).value, 'Minha resposta');
    assert.equal(f.posts.length, 1);
    f.fail(false); field = f.w.document.getElementById(fieldId);
    field.form.dispatchEvent(new f.w.Event('submit', { bubbles: true, cancelable: true })); await flush();
    assert.equal(f.posts.length, 2); assert.equal(f.posts[0].requestId, f.posts[1].requestId);
    assert.equal(f.w.document.getElementById(fieldId).value, '');
    f.dom.window.close();
});

test('service worker exposes no private payload, opens authorized entry and never caches pages', async () => {
    const handlers = {}, notifications = [], opened = [];
    const context = { self: { addEventListener: (name, fn) => handlers[name] = fn,
        skipWaiting: async () => {}, registration: { showNotification: async (...args) => notifications.push(args) } },
        clients: { claim: async () => {}, openWindow: async path => opened.push(path) },
        fetch: async () => { throw Error('offline'); }, Response };
    vm.runInNewContext(readFileSync(`${__dirname}/../../src/AccountingOffice.Api/wwwroot/sw.js`, 'utf8'), context);
    let operation;
    handlers.push({ data: { json: () => ({ body: 'Segredo de cliente' }) }, waitUntil: p => operation = p }); await operation;
    assert.equal(notifications[0][1].body, 'Há uma atualização no sistema.');
    handlers.notificationclick({ notification: { close() {} }, waitUntil: p => operation = p }); await operation;
    assert.deepEqual(opened, ['/']);
    handlers.fetch({ request: { mode: 'navigate' }, respondWith: p => operation = p });
    const response = await operation;
    assert.equal(response.status, 503); assert.doesNotMatch(await response.text(), /Segredo de cliente/);
    assert.equal('caches' in context, false);
});

test('installation uses the browser prompt and push enrollment requires explicit permission', async () => {
    const dom = new JSDOM(`<button id="install-app" hidden></button><p id="install-help"></p><button id="push-enable" hidden></button><button id="push-disable" hidden></button><p id="push-feedback"></p><form id="push-token"><input name="__RequestVerificationToken" value="csrf"></form>`, { url: 'https://office.example', runScripts: 'outside-only' });
    const w = dom.window;
    Object.defineProperty(w, 'isSecureContext', { value: true });
    w.matchMedia = () => ({ matches: false });
    let permission = 'denied', subscriptions = 0, prompted = 0, requests = [];
    w.PushManager = class {};
    w.Notification = { requestPermission: async () => permission };
    const worker = { pushManager: { getSubscription: async () => null, subscribe: async () => {
        subscriptions++; return { toJSON: () => ({ endpoint: 'https://fcm.googleapis.com/test', keys: { p256dh: 'key', auth: 'auth' } }) };
    } } };
    Object.defineProperty(w.navigator, 'serviceWorker', { value: { register: async () => worker, ready: Promise.resolve(worker) } });
    w.fetch = async (url, init) => {
        if (init?.method === 'POST') requests.push({ url, body: JSON.parse(init.body), token: init.headers.RequestVerificationToken });
        return { ok: true, json: async () => ({ enabled: true, publicKey: 'AQ' }) };
    };
    w.eval(readFileSync(`${__dirname}/../../src/AccountingOffice.Api/wwwroot/pwa.js`, 'utf8'));
    await flush(); assert.equal(subscriptions, 0); assert.equal(requests.length, 0);
    const event = new w.Event('beforeinstallprompt', { cancelable: true });
    event.prompt = async () => prompted++; event.userChoice = Promise.resolve({ outcome: 'accepted' });
    w.dispatchEvent(event);
    assert.equal(w.document.getElementById('install-app').hidden, false);
    w.document.getElementById('install-app').click(); await flush(); assert.equal(prompted, 1);
    w.document.getElementById('push-enable').click(); await flush(); assert.equal(subscriptions, 0);
    assert.match(w.document.getElementById('push-feedback').textContent, /Permissão não concedida/);
    permission = 'granted'; w.document.getElementById('push-enable').click(); await flush();
    assert.equal(subscriptions, 1); assert.equal(requests.length, 1); assert.equal(requests[0].token, 'csrf');
    assert.equal(requests[0].url, '/api/live/push');
    assert.match(w.document.getElementById('push-feedback').textContent, /ativadas por 30 dias/);
    dom.window.close();
});

 test('portal sends over LAN HTTP without randomUUID and preserves the retry key', async () => {
    const f = fixture({ url: 'http://192.168.1.10:8080/portal/support', noUuid: true });
    await flush();
    f.w.document.querySelector('input[name="id"]').remove();
    f.page(support().replace(`<input name="id" value="${clientId}">`, ''));
    f.fail(true);
    let field = f.w.document.getElementById(fieldId); field.value = 'Resposta pelo celular';
    field.form.dispatchEvent(new f.w.Event('submit', { bubbles: true, cancelable: true })); await flush();
    assert.equal(f.posts.length, 1);
    assert.equal(f.posts[0].clientId, null);
    assert.match(f.posts[0].requestId, /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i);
    assert.equal(f.w.document.getElementById(fieldId).value, 'Resposta pelo celular');
    f.fail(false); field = f.w.document.getElementById(fieldId);
    field.form.dispatchEvent(new f.w.Event('submit', { bubbles: true, cancelable: true })); await flush();
    assert.equal(f.posts.length, 2); assert.equal(f.posts[0].requestId, f.posts[1].requestId);
    field = f.w.document.getElementById(fieldId); assert.equal(field.value, '');
    field.value = 'Outra resposta';
    field.form.dispatchEvent(new f.w.Event('submit', { bubbles: true, cancelable: true })); await flush();
    assert.equal(f.posts.length, 3); assert.notEqual(f.posts[0].requestId, f.posts[2].requestId);
    f.dom.window.close();
});


test('explicit reading sends only displayed IDs and preserves the reply draft', async () => {
    const f = fixture({ url: 'http://192.168.1.10:8080/portal/support' }); await flush();
    const entry = '33333333-3333-4333-8333-333333333333';
    const formHtml = `<form data-read-messages action="?handler=ReadMessages" method="post"><input name="__RequestVerificationToken" value="csrf"><input name="conversationId" value="${conversationId}"><input name="entryIds" value="${entry}"><button>Marcar como lidas</button></form>`;
    f.w.document.querySelector('[data-conversation]').insertAdjacentHTML('beforeend', formHtml);
    const field = f.w.document.getElementById(fieldId); field.value = 'Ainda estou escrevendo'; field.focus();
    f.page(support('Mensagem que chegou depois'));
    assert.equal(f.reads.length, 0); // fetching/receiving alone is not a reading acknowledgement
    f.w.document.querySelector('[data-read-messages]').dispatchEvent(new f.w.Event('submit', { bubbles: true, cancelable: true }));
    await flush();
    assert.equal(f.reads.length, 1);
    assert.deepEqual(f.reads[0].filter(([key]) => key === 'entryIds').map(([,value]) => value), [entry]);
    assert.equal(f.w.document.getElementById(fieldId).value, 'Ainda estou escrevendo');
    assert.match(f.w.document.querySelector('.support-thread').textContent, /chegou depois/);
    f.emit({ ...state('2026-11-05T01:00:00Z', 3), unreadMessages: 1 }); await flush();
    assert.equal(f.w.document.querySelector('#live-message-count span').textContent, '1');
    assert.equal(f.w.document.querySelector('#live-count span').textContent, '3');
    assert.equal(f.reads.length, 1);
    f.dom.window.close();
});

test('failed reading does not clear the draft or report success', async () => {
    const f = fixture(); await flush(); f.fail(true);
    f.w.document.querySelector('[data-conversation]').insertAdjacentHTML('beforeend', '<form data-read-messages action="?handler=ReadMessages"><button>Marcar</button></form>');
    f.w.document.getElementById(fieldId).value = 'Rascunho importante';
    f.w.document.querySelector('[data-read-messages]').dispatchEvent(new f.w.Event('submit', { bubbles: true, cancelable: true })); await flush();
    assert.equal(f.w.document.getElementById(fieldId).value, 'Rascunho importante');
    assert.match(f.w.document.getElementById('live-status').textContent, /Não foi possível registrar/);
    f.dom.window.close();
});



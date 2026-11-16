// Feasibility spike only: not a product recording endpoint or recording UI.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const http = require('node:http');
const { readFileSync } = require('node:fs');
const production = readFileSync(__dirname + '/../../src/AccountingOffice.Api/wwwroot/appointment-recording.js');
const { chromium } = require('playwright');

test('production compositor records distinct audio sources without stopping the call tracks', { timeout: 45000 }, async () => {
    const server = http.createServer((request, response) => {
        if (request.url === '/recording.js') { response.setHeader('Content-Type', 'application/javascript'); response.end(production); return; }
        response.setHeader('Content-Type', 'text/html');
        response.end('<!doctype html><html><title>Recording feasibility spike</title><body><script src="/recording.js"></script></body></html>');
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    let browser;
    try {
        browser = await chromium.launch({ headless: true,
            ...(process.env.CHROME_BIN ? { executablePath: process.env.CHROME_BIN } : { channel: 'chrome' }),
            args: ['--autoplay-policy=no-user-gesture-required', '--mute-audio'] });
        const page = await browser.newPage();
        const errors = [];
        page.on('pageerror', error => errors.push(error.message));
        await page.goto('http://localhost:' + server.address().port);
        const result = await page.evaluate(async () => {
            const once = (target, event) => new Promise((resolve, reject) => {
                const listener = () => { clearTimeout(timer); resolve(); };
                const timer = setTimeout(() => { target.removeEventListener(event, listener); reject(Error('Timeout: ' + event)); }, 8000);
                target.addEventListener(event, listener, { once: true });
            });
            const mime = 'video/webm;codecs=vp8,opus';
            if (!MediaRecorder.isTypeSupported(mime)) throw Error('Target Chrome does not support ' + mime);
            const canvas = document.createElement('canvas');
            canvas.width = 640; canvas.height = 360;
            const graphics = canvas.getContext('2d');
            let frame = 0;
            const draw = () => {
                graphics.fillStyle = '#123959'; graphics.fillRect(0, 0, 320, 360);
                graphics.fillStyle = '#146c50'; graphics.fillRect(320, 0, 320, 360);
                graphics.fillStyle = '#fff'; graphics.font = '24px sans-serif';
                graphics.fillText('Synthetic office', 24, 60); graphics.fillText('Synthetic client', 344, 60);
                graphics.fillRect((frame++ * 9) % 600, 160, 30, 30);
            };
            draw();
            const paint = setInterval(draw, 50);
            const audio = new AudioContext();
            await audio.resume();
            const inputs = [], sources = [];
            const oscillators = [440, 880].map(frequency => {
                const destination = audio.createMediaStreamDestination(); inputs.push(destination.stream);
                const oscillator = audio.createOscillator(); oscillator.frequency.value = frequency;
                const gain = audio.createGain(); gain.gain.value = 0.12;
                oscillator.connect(gain).connect(destination); oscillator.start();
                return oscillator;
            });
            const videoStream = canvas.captureStream(15);
            for (let i = 0; i < inputs.length; i++) {
                const element = document.createElement('video'); element.muted = true; element.playsInline = true;
                element.srcObject = videoStream; document.body.append(element); await element.play();
                sources.push({ name: 'Synthetic source ' + i, video: element,
                    stream: new MediaStream([...videoStream.getVideoTracks(), ...inputs[i].getAudioTracks()]) });
            }
            const mixer = await window.createAppointmentRecordingMixer(sources), composite = mixer.stream;
            const chunks = [];
            let recorder, playback, url;
            try {
                recorder = new MediaRecorder(composite, { mimeType: mime, videoBitsPerSecond: 500000, audioBitsPerSecond: 64000 });
                recorder.ondataavailable = event => { if (event.data.size) chunks.push(event.data); };
                recorder.start(250);
                await new Promise(resolve => setTimeout(resolve, 1800));
                const stopped = once(recorder, 'stop'); recorder.stop(); await stopped;
                // Individual timeslice blobs are not assumed to be independently playable.
                const file = new Blob(chunks, { type: recorder.mimeType });
                const magic = [...new Uint8Array(await file.slice(0, 4).arrayBuffer())];
                playback = document.createElement('video'); playback.playsInline = true;
                document.body.append(playback);
                const loaded = once(playback, 'loadedmetadata');
                url = URL.createObjectURL(file); playback.src = url; await loaded;
                const decoded = audio.createMediaElementSource(playback);
                const analyser = audio.createAnalyser(); analyser.fftSize = 8192;
                decoded.connect(analyser).connect(audio.destination);
                await playback.play();
                await new Promise(resolve => setTimeout(resolve, 500));
                const spectrum = new Float32Array(analyser.frequencyBinCount);
                analyser.getFloatFrequencyData(spectrum);
                const band = frequency => {
                    const center = Math.round(frequency * analyser.fftSize / audio.sampleRate);
                    return Math.max(...spectrum.slice(center - 2, center + 3));
                };
                mixer.dispose();
                return { sourceTracksLive: inputs.every(stream => stream.getTracks().every(track => track.readyState === 'live')), secure: window.isSecureContext, chunks: chunks.length, bytes: file.size, mime: file.type, magic,
                    width: playback.videoWidth, height: playback.videoHeight, playbackTime: playback.currentTime,
                    mixedAudioTracks: composite.getAudioTracks().length, tone440: band(440), tone880: band(880) };
            } finally {
                if (recorder?.state === 'recording') recorder.stop();
                playback?.pause(); playback?.remove();
                if (url) URL.revokeObjectURL(url);
                clearInterval(paint);
                oscillators.forEach(item => item.stop());
                mixer.dispose(); videoStream.getTracks().forEach(track => track.stop());
                inputs.forEach(stream => stream.getTracks().forEach(track => track.stop()));
                sources.forEach(source => source.video.remove());
                await audio.close();
            }
        });
        assert.deepEqual(errors, []);
        assert.equal(result.secure, true);
        assert.equal(result.mime, 'video/webm;codecs=vp8,opus');
        assert.deepEqual(result.magic, [0x1a, 0x45, 0xdf, 0xa3]);
        assert.ok(result.chunks >= 1 && result.bytes > 1000);
        assert.equal(result.width, 960); assert.equal(result.height, 540); assert.equal(result.sourceTracksLive, true);
        assert.ok(result.playbackTime > 0.2);
        assert.equal(result.mixedAudioTracks, 1);
        assert.ok(Number.isFinite(result.tone440) && Number.isFinite(result.tone880));
        assert.ok(result.tone440 > -60 && result.tone880 > -60, JSON.stringify(result));
        process.stdout.write('Recording spike (synthetic sources): ' + JSON.stringify(result) + '\n');
    } finally {
        await browser?.close();
        await new Promise(resolve => server.close(resolve));
    }
});

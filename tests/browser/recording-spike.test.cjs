// Feasibility spike only: not a product recording endpoint or recording UI.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const http = require('node:http');
const { chromium } = require('playwright');

test('recording spike composes video and two audio sources into one playable WebM', { timeout: 45000 }, async () => {
    const server = http.createServer((_, response) => {
        response.setHeader('Content-Type', 'text/html');
        response.end('<!doctype html><html><title>Recording feasibility spike</title><body></body></html>');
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
            const mix = audio.createMediaStreamDestination();
            const oscillators = [440, 880].map(frequency => {
                const oscillator = audio.createOscillator(); oscillator.frequency.value = frequency;
                const gain = audio.createGain(); gain.gain.value = 0.12;
                oscillator.connect(gain).connect(mix); oscillator.start();
                return oscillator;
            });
            const videoStream = canvas.captureStream(15);
            const composite = new MediaStream([...videoStream.getVideoTracks(), ...mix.stream.getAudioTracks()]);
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
                return { secure: window.isSecureContext, chunks: chunks.length, bytes: file.size, mime: file.type, magic,
                    width: playback.videoWidth, height: playback.videoHeight, playbackTime: playback.currentTime,
                    mixedAudioTracks: composite.getAudioTracks().length, tone440: band(440), tone880: band(880) };
            } finally {
                if (recorder?.state === 'recording') recorder.stop();
                playback?.pause(); playback?.remove();
                if (url) URL.revokeObjectURL(url);
                clearInterval(paint);
                oscillators.forEach(item => item.stop());
                composite.getTracks().forEach(track => track.stop());
                await audio.close();
            }
        });
        assert.deepEqual(errors, []);
        assert.equal(result.secure, true);
        assert.equal(result.mime, 'video/webm;codecs=vp8,opus');
        assert.deepEqual(result.magic, [0x1a, 0x45, 0xdf, 0xa3]);
        assert.ok(result.chunks >= 1 && result.bytes > 1000);
        assert.equal(result.width, 640); assert.equal(result.height, 360);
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

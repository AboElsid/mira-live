"use strict";

const key = location.hash.slice(1);
history.replaceState(null, "", "/");
const socket = new WebSocket(`ws://${location.host}/audio/${key}`);
socket.binaryType = "arraybuffer";
socket.addEventListener("open", start);

function send(message) {
    if (socket.readyState === WebSocket.OPEN) socket.send(JSON.stringify(message));
}

async function start() {
    const Recognition = window.SpeechRecognition ?? window.webkitSpeechRecognition;
    if (!Recognition) {
        send({ type: "error", code: "unsupported" });
        return;
    }

    const rate = 16000;
    const audio = new AudioContext();
    try { await audio.resume(); }
    catch {
        send({ type: "error", code: "audio-capture" });
        return;
    }
    const destination = audio.createMediaStreamDestination();
    destination.channelCount = 1;
    const track = destination.stream.getAudioTracks()[0];
    const lang = document.querySelector('meta[name="mira-lang"]')?.content || "ar-EG";

    let recognition = null;
    let generation = 0;
    let running = false;
    let stopping = false;
    let failed = false;
    let readySent = false;
    let attempts = 0;
    let nextAudio = 0;
    let firstAudio = null;
    let lastCommitted = "";
    let lastDraft = "";
    let sessionStartedAt = 0;
    let lastResultAt = 0;
    let lastVoiceAt = 0;
    let voiceWithoutResultSince = null;
    let restartTimer = null;
    const pending = [];

    function elapsedMs() {
        return firstAudio === null ? 0 : Math.round(Math.max(0, performance.now() - firstAudio));
    }

    function flushDraft() {
        const text = lastDraft.trim();
        lastDraft = "";
        if (!text || text === lastCommitted) return;
        lastCommitted = text;
        send({
            type: "caption",
            lines: [text],
            draft: "",
            elapsed: elapsedMs(),
        });
    }

    function schedule(data) {
        if (audio.state === "suspended") void audio.resume();
        const pcm = new Int16Array(data);
        const buffer = audio.createBuffer(1, pcm.length, rate);
        const samples = buffer.getChannelData(0);
        let energy = 0;
        for (let index = 0; index < pcm.length; index++) {
            const sample = pcm[index] / 32768;
            samples[index] = sample;
            energy += sample * sample;
        }
        const rms = Math.sqrt(energy / Math.max(1, pcm.length));
        if (rms > 0.015) {
            const now = performance.now();
            lastVoiceAt = now;
            if (voiceWithoutResultSince === null) voiceWithoutResultSince = now;
        }

        const source = audio.createBufferSource();
        source.buffer = buffer;
        source.connect(destination);
        if (nextAudio < audio.currentTime + 0.02 || nextAudio > audio.currentTime + 1.5) {
            nextAudio = audio.currentTime + 0.08;
        }
        source.start(nextAudio);
        nextAudio += buffer.duration;
        firstAudio ??= performance.now() + (nextAudio - audio.currentTime - buffer.duration) * 1000;
    }

    const watchdog = setInterval(() => {
        if (!running || stopping || failed) return;
        const now = performance.now();

        // Case 1: Active voice detected for >5.5s with zero recognition results -> Chrome hung, force restart.
        if (voiceWithoutResultSince !== null && now - voiceWithoutResultSince > 5500) {
            forceRestart();
            return;
        }
        // Case 2: Draft stuck without update for >5s -> flush it and refresh cleanly.
        if (lastDraft.length > 0 && lastResultAt > 0 && now - lastResultAt > 5000) {
            forceRestart();
            return;
        }
        // Case 3: Preventive refresh during natural silence after 45s to avoid Google's ~60s silent drop.
        if (sessionStartedAt > 0 && now - sessionStartedAt > 45000 && now - lastVoiceAt > 1200) {
            forceRestart();
        }
    }, 1500);

    function scheduleRestart(delay) {
        if (restartTimer !== null || failed) return;
        restartTimer = setTimeout(() => {
            restartTimer = null;
            beginRecognition();
        }, delay);
    }

    function forceRestart() {
        if (failed || stopping) return;
        flushDraft();
        running = false;
        voiceWithoutResultSince = null;
        const old = recognition;
        recognition = null;
        generation++;
        try { old?.abort(); } catch { }
        scheduleRestart(150);
    }

    function end(error) {
        if (failed) return;
        failed = true;
        clearInterval(watchdog);
        if (restartTimer !== null) clearTimeout(restartTimer);
        flushDraft();
        send(error ? { type: "error", code: error } : { type: "done" });
        track.stop();
        void audio.close();
    }

    function beginRecognition() {
        if (failed) return;
        if (stopping) { end(); return; }
        const myGen = ++generation;
        const instance = new Recognition();
        recognition = instance;
        instance.lang = lang;
        instance.interimResults = true;
        instance.continuous = true;
        instance.processLocally = false;
        let nextFinal = 0;
        let restartDelay = 120;
        sessionStartedAt = performance.now();
        lastResultAt = sessionStartedAt;
        voiceWithoutResultSince = null;

        instance.onresult = event => {
            if (myGen !== generation) return;
            attempts = 0;
            lastResultAt = performance.now();
            voiceWithoutResultSince = null;

            const lines = [];
            const drafts = [];
            for (let index = 0; index < event.results.length; index++) {
                const result = event.results[index];
                const text = result[0].transcript.trim();
                if (!result.isFinal) drafts.push(text);
                else if (index >= nextFinal) {
                    nextFinal = index + 1;
                    if (text && text !== lastCommitted) {
                        lines.push(text);
                        lastCommitted = text;
                    }
                }
            }
            const nextDraft = drafts.join(" ").trim();
            // Rescue unfinalized speech if Chrome clears or suddenly drops a long interim phrase without finalizing.
            const droppedInterim = lastDraft.length > 0 && (
                nextDraft.length === 0 ||
                (lastDraft.length >= 12 && nextDraft.length < lastDraft.length * 0.4 && !lastDraft.startsWith(nextDraft))
            );
            if (lines.length === 0 && droppedInterim && lastDraft !== lastCommitted) {
                lines.push(lastDraft);
                lastCommitted = lastDraft;
            }
            lastDraft = nextDraft;
            send({
                type: "caption",
                lines,
                draft: nextDraft,
                elapsed: elapsedMs(),
            });
        };
        instance.onerror = event => {
            if (myGen !== generation) return;
            if (event.error === "no-speech" || event.error === "aborted") return;
            if (event.error === "network" && !stopping && ++attempts <= 8) {
                restartDelay = Math.min(2500, 350 * attempts);
                return;
            }
            end(event.error);
        };
        instance.onend = () => {
            if (myGen !== generation) return;
            running = false;
            flushDraft();
            if (failed) return;
            if (stopping) end();
            else scheduleRestart(restartDelay);
        };
        try {
            instance.start(track);
            running = true;
            for (const data of pending.splice(0)) schedule(data);
            if (!readySent) {
                readySent = true;
                send({ type: "ready" });
            }
        }
        catch { end("unsupported"); }
    }

    socket.addEventListener("message", event => {
        if (typeof event.data !== "string") {
            if (running) schedule(event.data);
            else {
                if (pending.length >= 40) pending.shift();
                pending.push(event.data);
            }
            return;
        }
        if (JSON.parse(event.data).type !== "stop" || stopping) return;
        stopping = true;
        if (!running) { end(); return; }
        const remainingMs = Math.max(0, (nextAudio - audio.currentTime) * 1000);
        setTimeout(() => { if (running && !failed) try { recognition?.stop(); } catch { } }, remainingMs + 180);
    });
    socket.addEventListener("close", () => { if (!failed) end(); });
    beginRecognition();
}

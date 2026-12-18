'use strict';

(() => {
  let minutes = 25;
  let remaining = minutes * 60;
  let deadline = 0;
  let task;
  let draw;
  let audio;
  let volume = 22;
  let sound = 'Off';
  const label = document.getElementById('focus-label');
  const pad = n => String(n).padStart(2, '0');
  const time = () => pad(Math.floor(remaining / 60)) + ':' + pad(remaining % 60);

  function silence() {
    const old = audio;
    audio = null;
    if (old) old.context.close().catch(() => {});
  }

  // Only synthesize noise on an explicit user gesture. No media files or network.
  function play() {
    silence();
    if (!deadline || sound === 'Off') return;
    try {
      const context = new AudioContext();
      const gain = context.createGain();
      audio = { context, gain };
      const buffer = context.createBuffer(1, context.sampleRate * 4, context.sampleRate);
      const data = buffer.getChannelData(0);
      for (let i = 0; i < data.length; i++) data[i] = 2 * Math.random() - 1;
      const source = context.createBufferSource();
      source.buffer = buffer;
      source.loop = true;
      const filter = context.createBiquadFilter();
      filter.type = 'lowpass';
      filter.frequency.value = sound === 'Breeze' ? 470 : 3100;
      gain.gain.value = 0;
      gain.gain.setTargetAtTime(volume / 500, context.currentTime, .15);
      source.connect(filter).connect(gain).connect(context.destination);
      source.start();
      context.resume().catch(() => { if (audio?.context === context) unavailable(); });
    } catch { unavailable(); }
  }

  function unavailable() {
    silence();
    sound = 'Off';
    draw?.('Audio unavailable');
  }

  function halt() {
    clearTimeout(task);
    deadline = 0;
    silence();
  }

  function tick() {
    if (deadline) {
      const ms = deadline - Date.now();
      remaining = Math.max(0, Math.min(minutes * 60, Math.ceil(ms / 1000)));
      if (remaining === 0) halt();
      else task = setTimeout(tick, ms % 1000 + 20);
    }
    if (label) label.textContent = deadline ? time() : !remaining ? 'Complete' :
      remaining === minutes * 60 ? 'Focus' : 'Paused · ' + time();
    draw?.();
  }

  window.addEventListener('pagehide', halt);
  luxiTools.register('focus', 'Focus', body => {
    const view = document.createElement('div');
    view.className = 'focus-session';
    view.innerHTML = `
      <div class="focus-face">
        <svg viewBox="0 0 200 200" aria-hidden="true">
          <circle cx="100" cy="100" r="93"/>
          <circle class="focus-track" cx="100" cy="100" r="93" pathLength="100"/>
          <circle class="focus-ticks" cx="100" cy="100" r="84" pathLength="120"/>
        </svg>
        <strong role="timer" id="focus-clock"></strong>
        <span id="focus-state" role="status"></span>
      </div>
      <div class="focus-buttons">
        <button type="button" id="focus-toggle">Start</button>
        <button type="button" id="focus-reset">Reset</button>
      </div>
      <div class="focus-group">
        <label for="focus-minutes">Minutes</label>
        <div class="focus-options" id="focus-presets">
          <button type="button">5</button><button type="button">25</button><button type="button">50</button>
          <input id="focus-minutes" type="number" min="1" max="120" step="1" title="Custom duration, 1–120 minutes">
        </div>
      </div>
      <div class="focus-group">
        <label for="focus-volume">Ambience</label>
        <div class="focus-options" id="focus-sounds">
          <button type="button">Off</button><button type="button">Breeze</button><button type="button">Rain</button>
        </div>
        <input type="range" id="focus-volume" min="0" max="100" aria-label="Ambience volume">
        <p id="focus-note" class="mini-note"></p>
      </div>`;
    body.append(view);
    const find = selector => view.querySelector(selector);
    const toggle = find('#focus-toggle');
    const custom = find('#focus-minutes');
    const level = find('#focus-volume');
    const presets = view.querySelectorAll('#focus-presets button');
    const sounds = view.querySelectorAll('#focus-sounds button');
    level.value = volume;
    custom.value = minutes;
    draw = message => {
      const ready = remaining === minutes * 60;
      find('#focus-clock').textContent = time();
      const status = deadline ? 'Focusing' : !remaining ? 'Complete' : ready ? 'Ready' : 'Paused';
      if (find('#focus-state').textContent !== status) find('#focus-state').textContent = status;
      find('.focus-track').style.strokeDashoffset = 100 * (1 - remaining / (minutes * 60));
      toggle.textContent = deadline ? 'Pause' : !remaining ? 'Start again' : ready ? 'Start' : 'Resume';
      for (const item of presets) {
        item.disabled = !!deadline;
        item.setAttribute('aria-pressed', String(Number(item.textContent) === minutes));
      }
      custom.disabled = !!deadline;
      for (const item of sounds) item.setAttribute('aria-pressed', String(item.textContent === sound));
      level.hidden = sound === 'Off';
      find('#focus-note').textContent = message || (sound !== 'Off' && !deadline ?
        'Sound plays while the timer runs.' : 'The timer keeps running when you close this panel.');
    };
    function reset(value) {
      halt();
      minutes = value;
      custom.value = minutes;
      remaining = minutes * 60;
      tick();
    }
    custom.onchange = () => {
      if (custom.validity.valid && custom.value) reset(custom.valueAsNumber);
      else custom.value = minutes;
    };
    for (const item of presets) item.onclick = () => reset(Number(item.textContent));
    for (const item of sounds) item.onclick = () => {
      sound = item.textContent;
      draw();
      play();
    };
    level.oninput = () => {
      volume = Number(level.value);
      if (audio) audio.gain.gain.setTargetAtTime(volume / 500, audio.context.currentTime, .03);
    };
    toggle.onclick = () => {
      if (deadline) {
        remaining = Math.max(0, Math.ceil((deadline - Date.now()) / 1000));
        halt();
        tick();
      } else {
        deadline = Date.now() + (remaining || minutes * 60) * 1000;
        tick();
        play();
      }
    };
    find('#focus-reset').onclick = () => reset(minutes);
    draw();
    return { dispose() { draw = null; } };
  });
})();

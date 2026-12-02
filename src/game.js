(function() {
'use strict';
const E = AG_Engine, S = AG_Skin, D = AG_DATA, L = AG_LCD, $ = id => document.getElementById(id),
      KEY = 'aethergotchi.life.v1', SKIN = 'aethergotchi.skin.v1';
let s, skin = S.makeDefault(), writable = true, storageOK = true, corrupt = false, lastSaved = 0,
       prevRender = '', audio, gameTimer = 0, lease = null;
const v = {
  screen: 'HOME',
  selected: -1,
  menu: 0,
  page: 0,
  round: 0,
  wins: 0,
  direction: null,
  correct: false,
  locked: false,
  anim: null,
  deadAge: false
};
function status(t) {
  $('message').textContent = t || '';
}
function read() {
  try {
    const raw = localStorage.getItem(KEY), backup = localStorage.getItem(KEY + '.backup');
    if (!raw && !backup) return E.fresh();
    for (const x of [raw, backup])
      if (x) {
        try {
          const a = JSON.parse(x);
          if (E.valid(a)) return a;
        } catch {
        }
      }
    corrupt = true;
    writable = false;
    status(
        'Save data is corrupt. The data is preserved; recover it from browser storage.');
    return E.fresh();
  } catch (e) {
    storageOK = false;
    status('Local storage is unavailable. Progress lasts only for this session.');
    return E.fresh();
  }
}
function save(force = false) {
  if (!writable || !storageOK || (!force && Date.now() - lastSaved < 15000)) return;
  try {
    const old = localStorage.getItem(KEY);
    if (old && E.valid(JSON.parse(old))) localStorage.setItem(KEY + '.backup', old);
    localStorage.setItem(KEY, JSON.stringify(s));
    lastSaved = Date.now();
  } catch {
    storageOK = false;
    status('Saving failed; progress lasts only for this session.');
  }
}
function beep(kind = 'button') {
  if (s.muted) return;
  try {
    audio ??= new AudioContext();
    if (audio.state === 'suspended') audio.resume().catch(() => {});
    let t = audio.currentTime;
    for (const [freq, ms] of D.sounds[kind] || D.sounds.button) {
      if (freq) {
        let o = audio.createOscillator(), gain = audio.createGain();
        o.type = 'square';
        o.frequency.value = freq;
        gain.gain.setValueAtTime(0, t);
        gain.gain.linearRampToValueAtTime(.025, t + .004);
        gain.gain.setValueAtTime(.025, t + Math.max(.004, ms / 1000 - .006));
        gain.gain.linearRampToValueAtTime(0, t + ms / 1000);
        o.connect(gain);
        gain.connect(audio.destination);
        o.start(t);
        o.stop(t + ms / 1000 + .01);
      }
      t += ms / 1000;
    }
  } catch {
  }
}
function home() {
  clearTimeout(gameTimer);
  v.screen = 'HOME';
  v.selected = -1;
  v.locked = false;
  v.direction = null;
}
function sync(offline = false) {
  if (!writable) return;
  const phase = s.phase, old = s.character,
        callCount = Object.values(s.calls).filter(c => !c.missed).length;
  if (E.advance(s)) {
    if (s.character !== old || s.phase !== phase) {
      home();
      if (!offline) {
        v.anim = {kind: 'EVOLUTION', previous: old, until: performance.now() + 2200};
        beep(s.phase === 'DEAD' ? 'death' : phase === 'EGG' ? 'hatch' : 'evolution');
      }
    } else if (!offline && Object.values(s.calls).filter(c => !c.missed).length > callCount)
      beep('attention');
    save(true);
  }
}
function care(k) {
  const ok = E.action(s, k);
  home();
  v.anim = {kind: ok ? k : 'REFUSE', until: performance.now() + 1400};
  beep(ok ? 'accept' : 'refuse');
}
function startGame() {
  if (!E.canGame(s)) {
    care('REFUSE');
    return;
  }
  v.screen = 'GAME';
  v.round = 0;
  v.wins = 0;
  v.direction = null;
  v.locked = false;
}
function key(k) {
  if (!writable) return;
  sync();
  if (s.paused) {
    if (k === 'A')
      s.clock = (s.clock + 60) % 1440;
    else if (k === 'B')
      s.clock = (s.clock + 1) % 1440;
    else if (k === 'C') {
      E.resume(s);
      home();
    }
    save(true);
    beep();
    return;
  }
  if (s.phase === 'DEAD') {
    if (k === 'C') v.deadAge = !v.deadAge;
    return;
  }
  if (v.screen === 'CLOCK') {
    if (k === 'B' || k === 'C') home();
  } else if (v.screen === 'FOOD' || v.screen === 'LIGHT') {
    if (k === 'A')
      v.menu = 1 - v.menu;
    else if (k === 'C')
      home();
    else if (k === 'B')
      care(v.screen === 'FOOD' ? (v.menu ? 'SNACK' : 'MEAL') : (v.menu ? 'LIGHT_OFF' : 'LIGHT_ON'));
  } else if (v.screen === 'STATUS') {
    if (k === 'B')
      v.page = (v.page + 1) % 4;
    else if (k === 'C')
      home();
  } else if (v.screen === 'GAME') {
    if (k === 'C')
      home();
    else if (!v.locked) {
      v.locked = true;
      const dir = k === 'A' ? 0 : 1;
      v.direction = E.guess(s, dir);
      v.correct = v.direction === dir;
      if (v.correct) v.wins++;
      const stage = s.stage;
      gameTimer = setTimeout(() => {
        sync();
        if (s.stage !== stage || s.phase === 'DEAD' || v.screen !== 'GAME') return;
        v.round++;
        if (v.round === 5) {
          E.finishGame(s, v.wins);
          v.screen = 'RESULT';
          save(true);
        }
        v.direction = null;
        v.locked = false;
      }, 650);
    }
  } else if (v.screen === 'RESULT') {
    if (k === 'C')
      home();
    else
      startGame();
  } else {
    if (k === 'A')
      v.selected = (v.selected + 1) % 7;
    else if (k === 'C')
      v.selected = -1;
    else if (v.selected === -1)
      v.screen = 'CLOCK';
    else if (s.phase === 'EGG') {
      home();
      beep('refuse');
    } else {
      switch (v.selected) {
        case 0:
          v.screen = 'FOOD';
          v.menu = 0;
          break;
        case 1:
          v.screen = 'LIGHT';
          v.menu = 0;
          break;
        case 2:
          startGame();
          break;
        case 3:
          care('MEDICINE');
          break;
        case 4:
          care('CLEAN');
          break;
        case 5:
          v.screen = 'STATUS';
          v.page = 0;
          break;
        case 6:
          care('DISCIPLINE');
          break;
      }
    }
  }
  beep();
  save(true);
}
function chord() {
  if (!writable) return;
  sync();
  if (s.phase === 'DEAD') {
    s = E.fresh(Date.now(), s.clock, s.muted, false);
    home();
    v.deadAge = false;
    v.anim = null;
  } else if (v.screen === 'CLOCK') {
    s.paused = true;
    home();
  } else if (v.screen === 'HOME' && !s.paused)
    s.muted = !s.muted;
  save(true);
}
const held = new Set(), pending = new Map();
let chordUsed = false;
function down(k) {
  if (held.has(k)) return;
  held.add(k);
  if (k === 'B') {
    key(k);
    return;
  }
  if (held.has('A') && held.has('C') && pending.has(k === 'A' ? 'C' : 'A')) {
    for (const t of pending.values()) clearTimeout(t);
    pending.clear();
    if (!chordUsed) {
      chordUsed = true;
      chord();
    }
    return;
  }
  pending.set(k, setTimeout(() => {
                pending.delete(k);
                if (!chordUsed) key(k);
              }, 100));
}
function up(k) {
  held.delete(k);
  if (!held.has('A') && !held.has('C')) chordUsed = false;
}
function release() {
  for (const t of pending.values()) clearTimeout(t);
  pending.clear();
  held.clear();
  chordUsed = false;
}
window.addEventListener('blur', release);
function place() {
  const wrap = $('device');
  for (let i = 0; i < 3; i++) {
    const b = skin.meta.buttons[i], el = $('abc' + i);
    el.style.left = ((b.x - 2) / 70 * 100) + '%';
    el.style.top = ((b.y - 2) / 90 * 100) + '%';
    el.style.width = (5 / 70 * 100) + '%';
    el.style.height = (5 / 90 * 100) + '%';
  }
  const n = Math.max(
      1,
      Math.min(10, Math.floor((Math.min(window.innerWidth - 32, window.innerHeight - 180)) / 70)));
  const scale = Math.max(1, Math.min(n, Math.floor((window.innerHeight - 145) / 90)));
  wrap.style.width = (70 * scale) + 'px';
  wrap.style.height = (90 * scale) + 'px';
}
for (let i = 0; i < 3; i++) {
  const el = $('abc' + i), k = 'ABC'[i];
  el.addEventListener('pointerdown', e => {
    e.preventDefault();
    el.setPointerCapture(e.pointerId);
    down(k);
  });
  el.addEventListener('pointerup', () => up(k));
  el.addEventListener('pointercancel', () => up(k));
  el.addEventListener('lostpointercapture', () => up(k));
}
function draw() {
  const d = L.make(s, v, performance.now()), pressed = [...held].map(k => 'ABC'.indexOf(k));
  const signature = Array.from(d.frame).join('') + '|' + d.segments + '|' + pressed.join(',');
  if (signature !== prevRender) {
    S.paint($('screen'), S.render(skin, d.frame, d.segments, true, pressed));
    prevRender = signature;
  }
}
$('skinFile').addEventListener('change', async e => {
  try {
    const file = e.target.files[0];
    if (!file) return;
    const newSkin = await S.load(file);
    skin = newSkin;
    try {
      localStorage.setItem(SKIN, S.toPNG(skin.primary));
      localStorage.setItem(
          SKIN + '.meta',
          JSON.stringify(
              {
                ...skin.meta,
                secondary: skin.secondary ? S.toPNG(skin.secondary) : null,
                displayTexture: skin.displayTexture ? S.toPNG(skin.displayTexture, 136, 136) : null
              }));
    } catch {
    }
    prevRender = '';
    place();
    draw();
    status('Design loaded: ' + (skin.meta.name || 'PNG'));
  } catch (e) {
    status(e.message);
  }
  e.target.value = '';
});
$('defaultSkin').addEventListener('click', () => {
  skin = S.makeDefault();
  try {
    localStorage.removeItem(SKIN);
    localStorage.removeItem(SKIN + '.meta');
  } catch {
  }
  prevRender = '';
  place();
  draw();
  status('Default design loaded.');
});
window.addEventListener('resize', place);
document.addEventListener('visibilitychange', () => {
  release();
  if (document.hidden)
    save(true);
  else
    sync(true);
});
window.addEventListener('pagehide', () => save(true));
window.addEventListener('storage', e => {
  if (!writable && e.key === KEY && e.newValue) {
    try {
      const t = JSON.parse(e.newValue);
      if (E.valid(t)) {
        s = t;
        draw();
      }
    } catch {
    }
  }
});
async function init() {
  s = read();
  if (navigator.locks && storageOK && !corrupt) {
    await new Promise(resolve => {
      navigator.locks
          .request(
              'aethergotchi-life', {ifAvailable: true},
              lock => {
                if (!lock) {
                  writable = false;
                  status('Another tab controls the pet. This tab is read only.');
                  resolve();
                  return;
                }
                resolve();
                return new Promise(r => lease = r);
              })
          .catch(() => resolve());
    });
  } else if (storageOK && !corrupt) {
    status('Web Locks are unavailable. Please open only one game tab.');
  }
  sync(true);
  save(true);
  try {
    const p = localStorage.getItem(SKIN), m = JSON.parse(localStorage.getItem(SKIN + '.meta'));
    if (p && m) {
      skin = {
        meta: m,
        bounds: S.validate(m),
        primary: await S.pixelsOf(p),
        secondary: m.secondary ? await S.pixelsOf(m.secondary) : null,
        displayTexture: m.displayTexture ? await S.pixelsOf(m.displayTexture, 136, 136) : null
      };
    }
  } catch {
  }
  place();
  draw();
  setInterval(() => {
    sync(document.hidden);
    save();
    draw();
  }, 200);
}
init();
})();

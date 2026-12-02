(function(g) {
'use strict';
const D = g.AG_DATA, R = D.characterRules, M = 60000,
      clamp = (n, a, b) => Math.max(a, Math.min(b, n));
const adultDays = {
  MAMETCHI: 16,
  GINJIROTCHI: 12,
  MASKUTCHI: 16,
  KUCHIPATCHI: 6,
  NYOROTCHI: 3,
  TARAKOTCHI: 4,
  BILL: 16
};
function fresh(
    now = Date.now(), clock = new Date(now).getHours() * 60 + new Date(now).getMinutes(),
    muted = false, setup = true) {
  return {
    version: 1,
    phase: 'EGG',
    character: 'EGG',
    stage: 0,
    stageAge: 0,
    stageAwake: 0,
    awake: 0,
    age: 0,
    hungry: 0,
    happy: 0,
    weight: 5,
    disc: 0,
    mistakes: 0,
    totalMistakes: 0,
    discMiss: 0,
    discTotal: 0,
    teenType: 2,
    origin: '',
    calls: {},
    poop: [],
    sick: 0,
    sickAt: 0,
    snacks: [],
    zeroH: null,
    zeroJ: null,
    asleep: false,
    light: true,
    nap: false,
    hNext: 0,
    jNext: 0,
    poopNext: 0,
    illNext: 0,
    disciplineCountdown: 0,
    disciplineRemaining: 0,
    aging: 0,
    agingStarted: false,
    clock,
    muted,
    paused: setup,
    last: now,
    minute: 0,
    rng: ((now >>> 0) || 1),
    deathReason: null
  };
}
function random(s) {
  let x = s.rng | 0;
  x ^= x << 13;
  x ^= x >>> 17;
  x ^= x << 5;
  s.rng = x >>> 0 || 1;
  return s.rng / 4294967296;
}
function rule(s) {
  return R[s.character];
}
function call(s, k) {
  if (!s.calls[k]) s.calls[k] = {until: s.minute + 15, stage: s.stage, missed: false};
}
function reconcile(s) {
  if (s.phase === 'EGG' || s.phase === 'DEAD') return;
  for (const [k, v] of [['HUNGER', s.hungry], ['HAPPINESS', s.happy]]) {
    const f = k === 'HUNGER' ? 'zeroH' : 'zeroJ';
    if (v === 0) {
      if (s[f] === null) s[f] = s.awake;
      call(s, k);
    } else {
      s[f] = null;
      delete s.calls[k];
    }
  }
  if (s.asleep && s.light)
    call(s, 'LIGHT');
  else
    delete s.calls.LIGHT;
  if (!s.asleep && !s.sick && s.hungry && s.happy && s.disciplineRemaining > 0 &&
      s.disciplineCountdown <= 0 && !s.calls.DISCIPLINE) {
    call(s, 'DISCIPLINE');
    s.disciplineRemaining--;
    s.disciplineCountdown = rule(s).count;
  }
}
function illness(s) {
  if (!s.sick) {
    s.sick = rule(s).doses;
    s.sickAt = s.awake;
  }
}
function death(s, why) {
  s.phase = 'DEAD';
  s.deathReason = why;
  s.calls = {};
  s.paused = false;
}
function intervals(s) {
  const a = D.agingRates[s.character];
  return a ? [a.h[Math.min(s.aging, a.h.length - 1)], a.j[Math.min(s.aging, a.j.length - 1)]] :
             [rule(s).h, rule(s).j];
}
function enter(s, char, phase, disc) {
  const prev = s.character;
  s.character = char;
  s.phase = phase;
  s.stage++;
  s.stageAge = 0;
  s.stageAwake = 0;
  s.mistakes = 0;
  s.disc = disc ?? rule(s).disc;
  s.aging = 0;
  s.agingStarted = false;
  const r = rule(s);
  s.weight = clamp(s.weight, r.min, r.max);
  s.hNext = s.awake + r.h;
  s.jNext = s.awake + r.j;
  s.poopNext = s.awake + (phase === 'CHILD' ? 5 : 180);
  s.illNext = s.awake + r.ill;
  s.disciplineCountdown = r.count;
  s.disciplineRemaining = r.count ? 4 - s.disc : 0;
  delete s.calls.DISCIPLINE;
  if (phase === 'BABY' || phase === 'CHILD') {
    s.hungry = phase === 'BABY' ? 0 : 4;
    s.happy = s.hungry;
    s.weight = r.min;
    s.calls = {};
    s.poop = [];
    s.sick = 0;
    s.zeroH = s.zeroJ = null;
    s.snacks = [];
    s.asleep = false;
    s.light = true;
  }
  if (phase === 'ADULT') s.origin = prev;
  reconcile(s);
}
function chooseAdult(teen, type, m, d) {
  const good = m <= 2;
  if (teen === 'TAMATCHI' && good) {
    if (type === 1 && d === 4) return 'MAMETCHI';
    if ((type === 1 && d === 3) || (type === 2 && d === 4)) return 'GINJIROTCHI';
    return 'MASKUTCHI';
  }
  if (type === 1 && d === 4) return 'KUCHIPATCHI';
  if ((type === 1 && d === 3) || (type === 2 && d === 4)) return 'NYOROTCHI';
  return 'TARAKOTCHI';
}
function sleepCheck(s) {
  if (!rule(s)) return;
  let desired = false;
  if (s.phase === 'BABY')
    desired = s.stageAge >= 40 && s.stageAge < 45;
  else {
    const r = rule(s), parse = t => {
      const [h, m] = t.split(':').map(Number);
      return h * 60 + m;
    };
    desired = s.clock >= parse(r.sleep) || s.clock < parse(r.wake);
  }
  if (s.asleep !== desired) {
    s.asleep = desired;
    if (desired) {
      if (s.light) call(s, 'LIGHT');
    } else {
      s.age++;
      s.light = true;
      delete s.calls.LIGHT;
      if (s.agingStarted) {
        s.aging = Math.min(11, s.aging + 1);
        const [h, j] = intervals(s);
        s.hNext = s.awake + h;
        s.jNext = s.awake + j;
      }
    }
  }
}
function tick(s) {
  s.minute++;
  s.clock = (s.clock + 1) % 1440;
  if (s.phase === 'DEAD') return;
  s.stageAge++;
  if (s.phase === 'EGG') {
    if (s.stageAge >= 5) {
      enter(s, 'BABYTCHI', 'BABY');
    }
    return;
  }
  if (!s.asleep) {
    s.awake++;
    s.stageAwake++;
  }
  const r = rule(s);
  if (s.phase !== 'BABY') {
    const zero = Math.max(
        s.zeroH === null ? 0 : s.awake - s.zeroH, s.zeroJ === null ? 0 : s.awake - s.zeroJ);
    if (zero >= 360 || (s.sick && s.awake - s.sickAt >= 180) || (s.sick && zero >= 60)) {
      death(s, 'neglect');
      return;
    }
    if (adultDays[s.character] &&
        s.stageAge >= Math.max(1440, adultDays[s.character] * 1440 - 120 * s.mistakes)) {
      death(s, 'age');
      return;
    }
  }
  for (const [k, c] of Object.entries(s.calls)) {
    if (!c.missed && s.minute >= c.until) {
      if (k === 'DISCIPLINE') {
        s.discMiss++;
        delete s.calls[k];
      } else {
        c.missed = true;
        s.totalMistakes++;
        if (c.stage === s.stage) s.mistakes++;
      }
    }
  }
  sleepCheck(s);
  if (s.phase === 'BABY' && s.stageAwake >= 60) {
    enter(s, 'MARUTCHI', 'CHILD');
    sleepCheck(s);
    return;
  }
  if (s.phase === 'CHILD' && s.stageAwake >= r.grow) {
    const ch = s.mistakes <= 2 ? 'TAMATCHI' : 'KUCHITAMATCHI';
    s.teenType = s.disc >= 3 ? 1 : 2;
    enter(s, ch, 'TEEN', s.teenType === 1 ? 2 : 0);
    sleepCheck(s);
    return;
  }
  if (s.phase === 'TEEN' && s.stageAwake >= r.grow) {
    const ch = chooseAdult(s.character, s.teenType, s.mistakes, s.disc);
    enter(s, ch, 'ADULT');
    sleepCheck(s);
    return;
  }
  if (s.character === 'MASKUTCHI' && s.origin === 'TAMATCHI' && s.teenType === 2 &&
      s.discTotal === 0 && s.stageAwake >= 2880) {
    enter(s, 'BILL', 'SECRET');
    sleepCheck(s);
    return;
  }
  if (s.phase === 'BABY') {
    if (s.stageAge === 15 || s.stageAge === 45) {
      if (s.poop.length < 4) s.poop.push(s.awake);
    }
    if (s.stageAge === 33) illness(s);
  } else if (!s.asleep) {
    if (s.awake >= s.poopNext) {
      if (s.poop.length < 4) s.poop.push(s.awake);
      s.poopNext = s.awake + 180;
    }
    if (s.awake >= s.illNext) {
      illness(s);
      s.illNext = s.awake + r.ill;
      if (adultDays[s.character]) s.agingStarted = true;
    }
  }
  if (s.poop.length && s.awake - s.poop[0] >= 180) illness(s);
  if (!s.asleep) {
    const [h, j] = intervals(s);
    if (s.awake >= s.hNext) {
      s.hungry = Math.max(0, s.hungry - 1);
      s.hNext = s.awake + h;
      s.disciplineCountdown--;
    }
    if (s.awake >= s.jNext) {
      s.happy = Math.max(0, s.happy - 1);
      s.jNext = s.awake + j;
      s.disciplineCountdown--;
    }
  }
  reconcile(s);
}
function advance(s, now = Date.now()) {
  if (!Number.isFinite(now)) return false;
  if (now < s.last) {
    s.last = now;
    return true;
  }
  if (s.paused) return false;
  let count = Math.floor((now - s.last) / M);
  if (!count) return false;
  s.last += count * M;
  while (count > 0 && s.phase !== 'DEAD') {
    tick(s);
    count--;
  }
  if (count > 0) s.clock = (s.clock + count) % 1440;
  return true;
}
function action(s, k) {
  if (s.paused || s.phase === 'EGG' || s.phase === 'DEAD') return false;
  const r = rule(s), misbehave = !!s.calls.DISCIPLINE;
  let ok = false;
  if (k === 'MEAL' && !s.asleep && !s.sick && !misbehave && s.hungry < 4) {
    s.hungry++;
    s.weight = clamp(s.weight + 1, r.min, r.max);
    ok = true;
  }
  if (k === 'SNACK' && !s.asleep && !s.sick) {
    s.happy = Math.min(4, s.happy + 1);
    s.weight = clamp(s.weight + 2, r.min, r.max);
    s.snacks = s.snacks.filter(t => s.awake - t < 60);
    s.snacks.push(s.awake);
    if (s.phase === 'BABY' && s.snacks.length >= 12)
      death(s, 'overfeed');
    else if (s.snacks.length >= 8)
      illness(s);
    ok = true;
  }
  if (k === 'CLEAN' && s.poop.length) {
    s.poop = [];
    ok = true;
  }
  if (k === 'MEDICINE' && s.sick) {
    s.sick--;
    if (!s.sick) s.sickAt = 0;
    ok = true;
  }
  if (k === 'DISCIPLINE' && misbehave) {
    s.disc = Math.min(4, s.disc + 1);
    s.discTotal++;
    delete s.calls.DISCIPLINE;
    ok = true;
  }
  if (k === 'LIGHT_ON' || k === 'LIGHT_OFF') {
    s.light = k === 'LIGHT_ON';
    ok = true;
  }
  reconcile(s);
  return ok;
}
function canGame(s) {
  return !!rule(s) && s.phase !== 'DEAD' && !s.asleep && !s.sick && !s.calls.DISCIPLINE;
}
function guess(s, dir) {
  return random(s) < rule(s).win ? dir : 1 - dir;
}
function finishGame(s, wins) {
  const r = rule(s);
  if (!r || s.phase === 'DEAD') return;
  s.weight = clamp(s.weight - 1, r.min, r.max);
  if (wins >= 3) s.happy = Math.min(4, s.happy + 1);
  reconcile(s);
}
function resume(s, now = Date.now()) {
  s.paused = false;
  s.last = now;
  sleepCheck(s);
  reconcile(s);
}
function valid(s) {
  return !!s && s.version === 1 &&
      ['EGG', 'BABY', 'CHILD', 'TEEN', 'ADULT', 'SECRET', 'DEAD'].includes(s.phase) &&
      !!D.pets[s.character] &&
      [
        'last',
        'clock',
        'minute',
        'awake',
        'stageAge',
        'stageAwake',
        'stage',
        'rng',
        'age',
        'hungry',
        'happy',
        'disc',
        'weight',
        'mistakes',
        'totalMistakes',
        'discTotal',
        'discMiss',
        'disciplineCountdown',
        'disciplineRemaining',
        'sick',
        'sickAt',
        'hNext',
        'jNext',
        'poopNext',
        'illNext',
        'aging'
      ].every(k => Number.isSafeInteger(s[k])) &&
      s.clock >= 0 && s.clock < 1440 &&
      ['hungry', 'happy', 'disc'].every(k => s[k] >= 0 && s[k] <= 4) && s.weight >= 0 &&
      s.weight <= 99 && s.sick >= 0 && s.sick <= 3 && Array.isArray(s.poop) && s.poop.length <= 4 &&
      s.poop.every(Number.isSafeInteger) && Array.isArray(s.snacks) &&
      s.snacks.every(Number.isSafeInteger) && s.calls && typeof s.calls === 'object' &&
      Object.entries(s.calls).every(
          ([k, c]) => ['HUNGER', 'HAPPINESS', 'LIGHT', 'DISCIPLINE'].includes(k) && c &&
              Number.isSafeInteger(c.until) && Number.isSafeInteger(c.stage) &&
              typeof c.missed === 'boolean') &&
      ['light', 'asleep', 'paused', 'muted', 'agingStarted'].every(
          k => typeof s[k] === 'boolean') &&
      [s.zeroH, s.zeroJ].every(n => n === null || Number.isSafeInteger(n));
}
g.AG_Engine = {
  M,
  fresh,
  advance,
  action,
  canGame,
  guess,
  finishGame,
  resume,
  valid,
  chooseAdult,
  enter,
  rule,
  reconcile,
  tick
};
})(globalThis);

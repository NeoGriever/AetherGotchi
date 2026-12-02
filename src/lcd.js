(function(g) {
'use strict';
const D = g.AG_DATA;
function make(s, v, now = 0) {
  const f = new Uint8Array(512), put = (x, y) => {
    if (x >= 0 && x < 32 && y >= 0 && y < 16) f[y * 32 + x] = 1;
  };
  function blit(b, x, y, flip = false) {
    if (!b) return;
    for (let j = 0; j < b.length; j++)
      for (let i = 0; i < b[j].length; i++)
        if (b[j][flip ? b[j].length - 1 - i : i] === '1') put(x + i, y + j);
  }
  function text(t, x, y) {
    for (const c of String(t).toUpperCase()) {
      blit(D.font3x5[c] || D.font3x5['?'], x, y);
      x += 4;
    }
  }
  function center(t, y) {
    text(t, Math.floor((32 - (t.length * 4 - 1)) / 2), y);
  }
  function pet(x = 12, y = 14, flip = false, char = s.character) {
    let b = D.pets[char] || D.pets.EGG;
    blit(b, Math.floor(x - (b[0].length - 1) / 2), y - b.length + 1, flip);
  }
  const o = D.objects,
        screen = s.paused ? 'CLOCK_SET' :
      s.phase === 'DEAD'  ? 'DEAD' :
                            v.screen,
        clock = String(Math.floor(s.clock / 60)).padStart(2, '0') + ':' +
      String(s.clock % 60).padStart(2, '0');
  let seg = (v.selected >= 0 ? 1 << v.selected : 0) |
      (Object.values(s.calls).some(c => !c.missed) ? 128 : 0);
  if (screen === 'CLOCK' || screen === 'CLOCK_SET') {
    center(clock, 2);
    if (screen === 'CLOCK_SET') center('SET', 10);
  } else if (screen === 'DEAD') {
    if (v.deadAge) {
      center('AGE', 0);
      center(s.age + ' YR', 9);
    } else
      blit(o.ANGEL, 9, 2);
    seg = 0;
  } else if (screen === 'FOOD' || screen === 'LIGHT') {
    let opts = screen === 'FOOD' ? ['MEAL', 'SNACK'] : ['ON', 'OFF'];
    opts.forEach((t, i) => {
      if (v.menu === i) blit(o.ARROW_RIGHT, 0, i * 8);
      text(t, 7, i * 8 + 1);
    });
  } else if (screen === 'STATUS') {
    let page = v.page;
    if (page === 0) {
      center(s.age + ' YR', 0);
      center(s.weight + ' OZ', 9);
    } else if (page === 1) {
      center('DISC', 0);
      for (let i = 0; i < 4; i++) {
        for (let y = 8; y < 14; y++)
          for (let x = 0; x < 6; x++)
            if (y === 8 || y === 13 || x === 0 || x === 5 || i < s.disc) put(i * 8 + 1 + x, y);
      }
    } else {
      center(page === 2 ? 'HUNGRY' : 'HAPPY', 0);
      for (let i = 0; i < 4; i++)
        blit(i < (page === 2 ? s.hungry : s.happy) ? o.HEART_FULL : o.HEART_EMPTY, i * 8, 9);
    }
  } else if (screen === 'GAME') {
    center(String(v.round + 1) + '/' + 5, 0);
    pet(15, 15, v.direction === 0);
    if (v.direction !== null)
      blit(v.correct ? o.CHECK : o.CROSS, 26, 8);
    else {
      blit(o.ARROW_RIGHT, 0, 9, true);
      blit(o.ARROW_RIGHT, 27, 9);
    }
  } else if (screen === 'RESULT') {
    center(v.wins >= 3 ? 'WIN' : 'LOSE', 0);
    center(v.wins + '/5', 9);
  } else if (s.phase === 'EGG') {
    pet(15 + (Math.floor(now / 500) % 2), 13, false, s.stageAge >= 4 ? 'EGG_CRACK' : 'EGG');
  } else if (!s.light) {
  } else if (v.anim && now < v.anim.until) {
    let k = v.anim.kind;
    if (k === 'EVOLUTION') {
      if (Math.floor(now / 200) % 2)
        pet(15, 14);
      else
        pet(15, 14, false, v.anim.previous);
    } else {
      pet(11, k === 'HAPPY' ? 13 : 15, k === 'REFUSE' && Math.floor(now / 220) % 2 === 0);
      const bmp = {
        MEAL: o.BREAD,
        SNACK: o.CANDY,
        MEDICINE: o.SYRINGE,
        CLEAN: o.WAVE,
        DISCIPLINE: o.ANGER,
        REFUSE: o.CROSS,
        HAPPY: o.HEART_FULL
      }[k];
      blit(bmp, 23, 6);
    }
  } else if (s.asleep) {
    pet(12, 13);
    blit(o.BLANKET, 6, 12);
    blit(o.Z, 24, 1);
  } else {
    let n = s.poop.length, x = n ? 9 : 15;
    pet(x + (Math.floor(now / 700) % 3) - 1, 14, Math.floor(now / 1700) % 2 === 0);
    if (s.sick)
      blit(o.SKULL, 24, 0);
    else if (s.calls.DISCIPLINE)
      blit(o.ANGER, 24, 0);
    else if (s.happy === 0)
      blit(o.TEAR, 24, 0);
    for (let i = 0; i < n; i++) blit(o.POOP, [27, 21, 27, 21][i], [11, 11, 5, 5][i]);
  }
  return {frame: f, segments: seg};
}
g.AG_LCD = {make};
})(globalThis);

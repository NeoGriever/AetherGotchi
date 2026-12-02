(function() {
'use strict';
const S = AG_Skin, $ = id => document.getElementById(id);
let skin = S.makeDefault(), busy = false, mode = 'none';
const inputIds = ['name', 'outline', 'lcdBg', 'lcdInk'];
const zoneColors = {
  '.': [0, 0, 0, 0],
  K: [0, 0, 0, 255],
  W: [255, 255, 255, 255],
  B: [0, 0, 255, 255],
  G: [0, 255, 0, 255],
  C: [0, 255, 255, 255],
  R: [255, 0, 0, 255],
  M: [255, 0, 255, 255],
  Y: [255, 255, 0, 255]
};
function message(t, err = false) {
  $('msg').textContent = t;
  $('msg').classList.toggle('error', err);
}
function show() {
  for (const k of inputIds) $(k).value = skin.meta[k] ?? '';
  skin.meta.buttons.forEach((b, i) => {
    $('x' + i).value = b.x;
    $('y' + i).value = b.y;
  });
  $('maskText').value = JSON.stringify(skin.meta.rows, null, 2);
  draw();
}
function draw() {
  const f = new Uint8Array(512), bmp = AG_DATA.pets.MAMETCHI;
  for (let y = 0; y < bmp.length; y++)
    for (let x = 0; x < bmp[y].length; x++)
      if (bmp[y][x] === '1') f[(y + 2) * 32 + x + 11] = 1;
  const demo = $('demo').checked;
  const preview = S.render(skin, undefined, 0, false);
  S.paint($('preview1x'), preview);
  S.paint($('result'), demo ? S.render(skin, f, 255, true) : preview);
  S.paint($('primary'), skin.primary);
  const b = new Uint8ClampedArray(70 * 90 * 4);
  for (let y = 0; y < 90; y++)
    for (let x = 0; x < 70; x++)
      b.set(zoneColors[S.effective(skin.meta, x, y)] || [0, 0, 0, 0], (y * 70 + x) * 4);
  S.paint($('form'), b);
  S.paint($('secondary'), skin.secondary || new Uint8ClampedArray(70 * 90 * 4));
  S.paint($('displayTexture'), skin.displayTexture || new Uint8ClampedArray(136 * 136 * 4), 136, 136);
  $('secondStatus').textContent = skin.secondary ? 'Secondary image active' : 'Secondary image empty';
  $('displayStatus').textContent = skin.displayTexture ? 'Display texture active' : 'Display color active';
  $('metaInfo').textContent = `PNG preview 70 × 90 (x1) · LCD (${skin.bounds.x}, ${skin.bounds.y})`;
}
function apply(meta) {
  const bounds = S.validate(meta);
  skin = {...skin, meta, bounds};
  show();
}
for (const k of inputIds)
  $(k).addEventListener('change', () => {
    try {
      apply({...skin.meta, [k]: $(k).value});
      message('Setting applied.');
    } catch (e) {
      message(e.message, true);
      show();
    }
  });
$('applyButtons').onclick = () => {
  try {
    apply({
      ...skin.meta,
      buttons: Array.from(
          {length: 3}, (_, i) => ({x: Number($('x' + i).value), y: Number($('y' + i).value)}))
    });
    message('Button centers applied.');
  } catch (e) {
    message(e.message, true);
  }
};
$('applyMask').onclick = () => {
  try {
    apply({...skin.meta, rows: JSON.parse($('maskText').value)});
    message('Mask applied.');
  } catch (e) {
    message(e.message, true);
  }
};
$('form').addEventListener('click', e => {
  if (mode === 'none' || $('brush').value !== 'none') return;
  const r = e.currentTarget.getBoundingClientRect(),
        x = Math.floor((e.clientX - r.left) * 70 / r.width),
        y = Math.floor((e.clientY - r.top) * 90 / r.height);
  try {
    const buttons = structuredClone(skin.meta.buttons);
    buttons[Number(mode)] = {x, y};
    apply({...skin.meta, buttons});
    message(
        'Button ' +
        'ABC'[Number(mode)] + ' positioned.');
  } catch (e) {
    message(e.message, true);
  }
});
$('placeMode').onchange = e => mode = e.target.value;
const undo = [];
let painting = false, lastPixel = -1;
function paintMask(e) {
  const brush = $('brush').value;
  if (brush === 'none') return;
  const r = $('form').getBoundingClientRect(), x = Math.floor((e.clientX - r.left) * 70 / r.width),
        y = Math.floor((e.clientY - r.top) * 90 / r.height), pixel = y * 70 + x;
  if (x < 0 || x >= 70 || y < 0 || y >= 90 || pixel === lastPixel) return;
  lastPixel = pixel;
  const rows = skin.meta.rows.map(
      row => row ? '.'.repeat(row[0]) + row[1].padEnd(70 - row[0], '.') : '.'.repeat(70));
  if (rows[y][x] === brush) return;
  rows[y] = rows[y].slice(0, x) + brush + rows[y].slice(x + 1);
  const compact = rows.map(row => {
    const start = row.search(/[^.]/);
    return start < 0 ? null : [start, row.slice(start).replace(/\.+$/, '')];
  });
  try {
    apply({...skin.meta, rows: compact});
    message('');
  } catch (err) {
    message(err.message, true);
  }
}
$('form').addEventListener('pointerdown', e => {
  if ($('brush').value === 'none') return;
  painting = true;
  lastPixel = -1;
  undo.push(structuredClone(skin.meta.rows));
  if (undo.length > 30) undo.shift();
  e.currentTarget.setPointerCapture(e.pointerId);
  paintMask(e);
});
$('form').addEventListener('pointermove', e => {
  if (painting) paintMask(e);
});
$('form').addEventListener('pointerup', () => painting = false);
$('form').addEventListener('pointercancel', () => painting = false);
$('undoMask').onclick = () => {
  if (!undo.length) return;
  try {
    apply({...skin.meta, rows: undo.pop()});
    message('Mask change undone.');
  } catch (e) {
    message(e.message, true);
  }
};
async function onFile(id, fn) {
  $(id).addEventListener('change', async e => {
    const file = e.target.files[0];
    if (!file || busy) return;
    busy = true;
    try {
      if (file.size > 2e6) throw Error('File too large (2 MB).');
      await fn(file);
      show();
      message('File loaded: ' + file.name);
    } catch (e) {
      message(e.message, true);
    } finally {
      busy = false;
      e.target.value = '';
    }
  });
}
onFile('openSkin', async file => {
  skin = await S.load(file);
  const match = file.name.match(/_v([1-9][0-9]*)\.png$/i);
  $('fileVersion').value = match ? match[1] : '1';
});
onFile('formFile', async file => {
  const p = await S.pixelsOf(file);
  const meta = {...skin.meta, rows: S.maskFromPixels(p)};
  skin = {...skin, meta, bounds: S.validate(meta)};
});
function opaque(p) {
  if (p.some((v, i) => i % 4 === 3 && v !== 255))
    throw Error('Design image must be fully opaque.');
  return p;
}
onFile('primaryFile', async file => {
  skin = {...skin, primary: opaque(await S.pixelsOf(file))};
});
onFile('secondaryFile', async file => {
  skin = {...skin, secondary: opaque(await S.pixelsOf(file))};
});
onFile('displayFile', async file => {
  const displayTexture = await S.pixelsOf(file, 136, 136);
  skin = {...skin, displayTexture, meta: {...skin.meta, version: 3, displayTexture: S.toPNG(displayTexture, 136, 136)}};
});
$('clearSecond').onclick = () => {
  skin = {...skin, secondary: null, meta: {...skin.meta, secondary: null}};
  show();
};
$('clearDisplay').onclick = () => {
  skin = {...skin, displayTexture: null, meta: {...skin.meta, displayTexture: null}};
  show();
};
$('reset').onclick = () => {
  skin = S.makeDefault();
  $('fileVersion').value = '1';
  show();
  message('Default restored.');
};
$('demo').onchange = draw;
$('exportSkin').onclick = () => {
  try {
    if (busy) return;
    const version = Number($('fileVersion').value);
    if (!Number.isInteger(version) || version < 1 || version > 9999)
      throw new Error('File version must be an integer from 1 to 9999.');
    S.download(
        S.exportSkin(skin), (skin.meta.name || 'skin').replace(/[^a-z0-9_-]+/gi, '_').replace(/_v[1-9][0-9]*$/i, '') + '_v' + version + '.png');
    message('Design PNG with iTXt metadata exported.');
  } catch (e) {
    message(e.message, true);
  }
};
$('exportPreview').onclick = () => {
  S.download(new Blob([S.bytesOf(S.toPNG(S.render(skin, undefined, 0, false)))],
      {type: 'image/png'}), 'Aethergotchi_preview.png');
};
$('exportJSON').onclick = () => {
  S.download(
      new Blob(
          [JSON.stringify(
              {
                ...skin.meta,
                primary: S.toPNG(skin.primary),
                secondary: skin.secondary ? S.toPNG(skin.secondary) : null,
                displayTexture: skin.displayTexture ? S.toPNG(skin.displayTexture, 136, 136) : null
              },
              null, 2)],
          {type: 'application/json'}),
      'Aethergotchi_skin.json');
};
show();
})();

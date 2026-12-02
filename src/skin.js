(function(g) {
'use strict';
const D = g.AG_DATA, W = 70, H = 90, KEY = 'Aethergotchi', VERSION = 3, buttonMask = D.BUTTON_MASK;
const color = (s) => [1, 3, 5].map(i => parseInt(s.slice(i, i + 2), 16));
const mix = (c, v, t) => c.map(x => Math.round(x + (v - x) * t));
function validate(meta) {
  if (!meta || ![1, 2, VERSION].includes(meta.version) || meta.width !== W || meta.height !== H)
    throw Error('Unknown design format or wrong size (70 × 90).');
  if (!Array.isArray(meta.rows) || meta.rows.length !== H)
    throw Error('Mask requires 90 rows.');
  let red = 0;
  for (let y = 0; y < H; y++) {
    const r = meta.rows[y];
    if (r === null) continue;
    if (!Array.isArray(r) || r.length !== 2 || !Number.isInteger(r[0]) || r[0] < 0 ||
        typeof r[1] !== 'string' || !/^([.KWBGCRMY])+$/.test(r[1]) || r[0] + r[1].length > W)
      throw Error('Invalid mask row ' + y);
    for (let i = 0; i < r[1].length; i++)
      if (r[1][i] === 'R') red++;
  }
  let minX = W, minY = H, maxX = -1, maxY = -1;
  for (let y = 0; y < H; y++)
    for (let x = 0; x < W; x++)
      if (zone(meta, x, y) === 'R') {
        minX = Math.min(minX, x);
        minY = Math.min(minY, y);
        maxX = Math.max(maxX, x);
        maxY = Math.max(maxY, y);
      }
  if (maxX - minX !== 33 || maxY - minY !== 33 || red < 1152 || red > 1156)
    throw Error('R must be 34 × 34 pixels (corners may be cut).');
  for (let y = minY; y <= maxY; y++)
    for (let x = minX; x <= maxX; x++) {
      const corner = (x === minX || x === maxX) && (y === minY || y === maxY);
      if (!corner && zone(meta, x, y) !== 'R') throw Error('LCD has gaps.');
    }
  if (!Array.isArray(meta.buttons) || meta.buttons.length !== 3)
    throw Error('Exactly three button centers are required.');
  const seen = new Set();
  for (const b of meta.buttons) {
    if (!b || !Number.isInteger(b.x) || !Number.isInteger(b.y))
      throw Error('Button centers must have integer coordinates.');
    for (let j = 0; j < 5; j++)
      for (let i = 0; i < 5; i++) {
        if (buttonMask[j][i] === '.') continue;
        const x = b.x + i - 2, y = b.y + j - 2, k = y * W + x;
        if (!'WBG C'.replace(' ', '').includes(zone(meta, x, y)) || seen.has(k))
          throw Error('Button outside the design or overlapping.');
        seen.add(k);
      }
  }
  for (const c of ['lcdBg', 'lcdInk', 'outline'])
    if (!/^#[0-9a-f]{6}$/i.test(meta[c])) throw Error('Invalid color: ' + c);
  for (const key of meta.version >= 2 ? ['primary', 'secondary'] : ['secondary']) {
    const value = meta[key];
    if ((key === 'primary' || value != null) &&
        (typeof value !== 'string' || !/^data:image\/png;base64,[A-Za-z0-9+/=]+$/.test(value) ||
         value.length > 200000))
      throw Error('Invalid texture: ' + key);
  }
  if (meta.version === 3 && meta.displayTexture != null &&
      (typeof meta.displayTexture !== 'string' ||
       !/^data:image\/png;base64,[A-Za-z0-9+/=]+$/.test(meta.displayTexture) ||
       meta.displayTexture.length > 200000))
    throw Error('Invalid display texture.');
  return {x: minX, y: minY, w: 34, h: 34};
}
function zone(m, x, y) {
  if (x < 0 || x >= W || y < 0 || y >= H) return '.';
  const r = m.rows[y];
  return r && x >= r[0] && x < r[0] + r[1].length ? r[1][x - r[0]] : '.';
}
function makeDefault() {
  const meta = {
    version: 3,
    name: 'Tiger Classic',
    width: W,
    height: H,
    rows: structuredClone(D.FORM_MASK.rows),
    buttons: structuredClone(D.BUTTON_CENTERS),
    outline: '#000000',
    lcdBg: '#b6c1aa',
    lcdInk: '#161616',
    primary: D.defaultPattern,
    secondary: null,
    displayTexture: null,
    shading: 'normal'
  };
  return {
    meta,
    primary: new Uint8ClampedArray(D.defaultPixels),
    secondary: null,
    displayTexture: null,
    bounds: validate(meta)
  };
}
function effective(m, x, y) {
  for (const b of m.buttons) {
    const xx = x - b.x + 2, yy = y - b.y + 2;
    if (xx >= 0 && xx < 5 && yy >= 0 && yy < 5 && buttonMask[yy][xx] !== '.')
      return buttonMask[yy][xx];
  }
  return zone(m, x, y);
}
function shade(c, z, mode) {
  if (z === 'W') return c;
  return z === 'B' ? mix(c, 255, .22) : z === 'G' ? mix(c, 0, .18) : mix(c, 255, .12);
}
function render(skin, frame = new Uint8Array(512), segments = 0, ghost = true, pressed = []) {
  const {meta, primary, secondary, displayTexture, bounds} = skin;
  const out = new Uint8ClampedArray(W * H * 4), bg = color(meta.lcdBg), ink = color(meta.lcdInk),
        outline = color(meta.outline), inactive = ghost ? mix(bg, 0, .18) : bg;
  const put = (x, y, c) => {
    if (x < 0 || x >= W || y < 0 || y >= H) return;
    out.set([...c, 255], (y * W + x) * 4);
  };
  for (let y = 0; y < H; y++)
    for (let x = 0; x < W; x++) {
      let z = effective(meta, x, y), i = (y * W + x) * 4;
      if (z === 'K')
        put(x, y, outline);
      else if (z === 'R') {
        if (displayTexture) {
          const tx = (x - bounds.x) * 4 + 2, ty = (y - bounds.y) * 4 + 2;
          const t = (ty * 136 + tx) * 4, alpha = displayTexture[t + 3] / 255;
          put(x, y, bg.map((c, i) => Math.round(c * (1 - alpha) + displayTexture[t + i] * alpha)));
        } else put(x, y, bg);
      }
      else if ('WBG C'.replace(' ', '').includes(z)) {
        let p = Array.from(primary.subarray(i, i + 3));
        if (z === 'C' && secondary)
          p = Array.from(secondary.subarray(i, i + 3));
        else
          p = shade(p, z, meta.shading);
        if (pressed.some(n => {
              const b = meta.buttons[n];
              return b && Math.abs(b.x - x) <= 1 && Math.abs(b.y - y) <= 1;
            }))
          p = mix(p, 0, .2);
        put(x, y, p);
      }
    }
  for (let y = 0; y < 16; y++)
    for (let x = 0; x < 32; x++)
      if (frame[y * 32 + x]) put(bounds.x + 1 + x, bounds.y + 8 + y, ink);
  Object.values(D.icons).forEach((bmp, n) => {
    const c = segments & (1 << n) ? ink : inactive;
    for (let y = 0; y < bmp.length; y++)
      for (let x = 0; x < bmp[y].length; x++)
        if (bmp[y][x] === '1')
          put(bounds.x + 2 + (n % 4) * 8 + x, bounds.y + (n < 4 ? 1 : 26) + y, c);
  });
  return out;
}
function paint(canvas, pixels, w = W, h = H) {
  canvas.width = w;
  canvas.height = h;
  const c = canvas.getContext('2d');
  c.imageSmoothingEnabled = false;
  c.putImageData(new ImageData(new Uint8ClampedArray(pixels), w, h), 0, 0);
}
function toPNG(pixels, w = W, h = H) {
  const c = document.createElement('canvas');
  paint(c, pixels, w, h);
  return c.toDataURL('image/png');
}
function bytesOf(dataURL) {
  return Uint8Array.from(atob(dataURL.split(',')[1]), x => x.charCodeAt(0));
}
async function pixelsOf(input, w = W, h = H) {
  const url = typeof input === 'string' ? input : URL.createObjectURL(input);
  try {
    const im = new Image();
    im.src = url;
    await im.decode();
    if (im.naturalWidth !== w || im.naturalHeight !== h)
      throw Error(`Image must be exactly ${w} × ${h} pixels.`);
    const c = document.createElement('canvas');
    c.width = w;
    c.height = h;
    const ctx = c.getContext('2d');
    ctx.imageSmoothingEnabled = false;
    ctx.drawImage(im, 0, 0, w, h);
    const data = ctx.getImageData(0, 0, w, h).data;
    return data;
  } finally {
    if (typeof input !== 'string') URL.revokeObjectURL(url);
  }
}
function crc32(arr) {
  let crc = 0xffffffff;
  for (const x of arr) {
    crc ^= x;
    for (let i = 0; i < 8; i++) crc = (crc >>> 1) ^ ((crc & 1) ? 0xedb88320 : 0);
  }
  return (crc ^ 0xffffffff) >>> 0;
}
const enc = new TextEncoder(), dec = new TextDecoder();
function chunks(bytes) {
  if (bytes.length < 20 || ![137, 80, 78, 71, 13, 10, 26, 10].every((v, i) => bytes[i] === v))
    throw Error('Not a PNG file.');
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength), out = [];
  let pos = 8;
  while (pos + 12 <= bytes.length) {
    let n = view.getUint32(pos), end = pos + 12 + n;
    if (end > bytes.length) throw Error('Corrupt PNG chunk.');
    let type = dec.decode(bytes.subarray(pos + 4, pos + 8));
    if (crc32(bytes.subarray(pos + 4, end - 4)) !== view.getUint32(end - 4))
      throw Error('Invalid PNG checksum.');
    out.push({type, start: pos, end, data: bytes.subarray(pos + 8, end - 4)});
    pos = end;
    if (type === 'IEND') return out;
  }
  throw Error('PNG has no IEND chunk.');
}
function metadata(bytes) {
  let result = null;
  for (const c of chunks(bytes)) {
    if (c.type !== 'iTXt') continue;
    const p = c.data.indexOf(0);
    if (dec.decode(c.data.subarray(0, p)) !== KEY) continue;
    if (p < 0 || c.data[p + 1] !== 0 || c.data[p + 2] !== 0)
      throw Error('Compressed metadata is unsupported.');
    let q = p + 3;
    for (let k = 0; k < 2; k++) {
      q = c.data.indexOf(0, q) + 1;
      if (q === 0) throw Error('Invalid iTXt.');
    }
    if (c.data.length - q > 250000) throw Error('Metadata is too large.');
    if (result) throw Error('Multiple design metadata blocks.');
    result = JSON.parse(dec.decode(c.data.subarray(q)));
  }
  return result;
}
function embed(bytes, meta) {
  validate(meta);
  const cs = chunks(bytes), header = enc.encode(KEY + '\0\0\0\0\0'),
        json = enc.encode(JSON.stringify(meta)),
        payload = new Uint8Array(header.length + json.length);
  payload.set(header);
  payload.set(json, header.length);
  const chunk = new Uint8Array(payload.length + 12), dv = new DataView(chunk.buffer);
  dv.setUint32(0, payload.length);
  chunk.set(enc.encode('iTXt'), 4);
  chunk.set(payload, 8);
  dv.setUint32(chunk.length - 4, crc32(chunk.subarray(4, chunk.length - 4)));
  const start = cs.find(c => c.type === 'IEND').start;
  const out = new Uint8Array(bytes.length + chunk.length);
  out.set(bytes.subarray(0, start));
  out.set(chunk, start);
  out.set(bytes.subarray(start), start + chunk.length);
  return out;
}
async function load(file) {
  if (file.size > 2e6) throw Error('PNG is too large (maximum 2 MB).');
  const bytes = new Uint8Array(await file.arrayBuffer());
  const meta = metadata(bytes);
  if (!meta) throw Error('PNG has no AetherGotchi metadata.');
  const bounds = validate(meta), primary = await pixelsOf(meta.version >= 2 ? meta.primary : file),
        secondary = meta.secondary ? await pixelsOf(meta.secondary) : null,
        displayTexture = meta.version === 3 && meta.displayTexture ?
      await pixelsOf(meta.displayTexture, 136, 136) : null;
  for (const p of [primary, secondary])
    if (p && p.some((v, i) => i % 4 === 3 && v !== 255))
      throw Error('Design image must be fully opaque.');
  return {
    meta: {
      ...meta,
      version: 3,
      primary: meta.version >= 2 ? meta.primary : toPNG(primary),
      displayTexture: meta.version === 3 ? meta.displayTexture ?? null : null
    },
    primary,
    secondary,
    displayTexture,
    bounds
  };
}
function exportSkin(skin) {
  const m = {
    ...skin.meta,
    version: 3,
    primary: toPNG(skin.primary),
    secondary: skin.secondary ? toPNG(skin.secondary) : null,
    displayTexture: skin.displayTexture ? toPNG(skin.displayTexture, 136, 136) : null
  };
  return new Blob(
      [embed(bytesOf(toPNG(render(skin, undefined, 0, false))), m)], {type: 'image/png'});
}
function download(blob, name) {
  const url = URL.createObjectURL(blob), a = document.createElement('a');
  a.href = url;
  a.download = name;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 2000);
}
function maskFromPixels(p) {
  const colors = {
    '255,255,255': 'W',
    '0,0,0': 'K',
    '255,0,0': 'R',
    '0,255,0': 'G',
    '0,0,255': 'B',
    '0,255,255': 'C',
    '255,0,255': 'M',
    '255,255,0': 'Y'
  };
  return Array.from({length: H}, (_, y) => {
    let r = '';
    for (let x = 0; x < W; x++) {
      const i = (y * W + x) * 4, k = Array.from(p.subarray(i, i + 3)).join(',');
      if (p[i + 3] === 0)
        r += '.';
      else if (p[i + 3] === 255 && colors[k])
        r += colors[k];
      else
        throw Error('Unknown mask color at ' + x + ',' + y);
    }
    const a = r.search(/[^.]/);
    return a < 0 ? null : [a, r.slice(a).replace(/\.+$/, '')];
  });
}
g.AG_Skin = {
  W,
  H,
  validate,
  zone,
  effective,
  makeDefault,
  render,
  paint,
  toPNG,
  bytesOf,
  pixelsOf,
  crc32,
  metadata,
  embed,
  load,
  exportSkin,
  download,
  maskFromPixels
};
})(globalThis);

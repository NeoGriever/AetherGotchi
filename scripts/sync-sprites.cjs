const fs = require('node:fs');
const path = require('node:path');

const root = path.join(__dirname, '..');
const sprites = path.join(root, 'DalamudPlugin', 'Assets', 'Sprites');
require(path.join(root, 'src', 'data.js'));
const data = globalThis.AG_DATA;

for (const [file, bank] of [
  ['pets', 'pets'],
  ['objects', 'objects'],
  ['icons', 'icons'],
  ['font', 'font3x5'],
]) {
  const values = JSON.parse(fs.readFileSync(path.join(sprites, file + '.json'), 'utf8'));
  for (const [name, rows] of Object.entries(values)) {
    if (!Array.isArray(rows) || rows.length === 0 || !rows.every(
      row => typeof row === 'string' && row.length === rows[0].length && /^[01]+$/.test(row)
    )) throw new Error(`Invalid pixel grid: ${file}/${name}`);
  }
  data[bank] = values;
}

fs.writeFileSync(path.join(root, 'src', 'data.js'), `globalThis.AG_DATA = ${JSON.stringify(data)};\n`);

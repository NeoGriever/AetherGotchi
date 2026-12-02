const fs = require('node:fs');
const path = require('node:path');

const root = __dirname;
const dist = path.join(root, 'dist');
fs.mkdirSync(dist, { recursive: true });

for (const [source, target] of [
  ['index.html', 'Aethergotchi_Game.html'],
  ['editor.html', 'Aethergotchi_Skin_Editor.html'],
]) {
  const html = fs.readFileSync(path.join(root, source), 'utf8')
    .replace(/<link href="style.css" rel="stylesheet"\s*\/>/, () =>
      `<style>${fs.readFileSync(path.join(root, 'style.css'), 'utf8')}</style>`)
    .replace(/<script src="([^"]+)">\s*<\/script>/g, (_, file) =>
      `<script>${fs.readFileSync(path.join(root, file), 'utf8')}</script>`)
    .replace('href="editor.html"', 'href="Aethergotchi_Skin_Editor.html"')
    .replace('href="index.html"', 'href="Aethergotchi_Game.html"');
  fs.writeFileSync(path.join(dist, target), html);
}
console.log('Standalone HTML build complete');

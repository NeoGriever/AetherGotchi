const {test}=require('node:test'),a=require('node:assert/strict');require('../src/data.js');require('../src/skin.js');require('../src/engine.js');require('../src/lcd.js');const E=AG_Engine,S=AG_Skin,D=AG_DATA,M=E.M;
const baby=()=>{const s=E.fresh(0,600,false,false);E.advance(s,5*M);return s;};
test('bitmap dimensions and bits',()=>{for(const bank of [D.icons,D.pets,D.objects,D.font3x5])for(const b of Object.values(bank)){a.ok(b.length);a.ok(b.every(r=>r.length===b[0].length&&/^[01]+$/.test(r)));}});
test('reference geometry / three 5x5 buttons / alpha',()=>{const skin=S.makeDefault();a.deepEqual(skin.bounds,{x:18,y:30,w:34,h:34});const p=S.render(skin);let visible=0;for(let y=0;y<90;y++)for(let x=0;x<70;x++){let z=S.zone(skin.meta,x,y);a.equal(p[(y*70+x)*4+3],z==='.'?0:255);if(z!=='.')visible++;}a.equal(visible,4656);for(const b of skin.meta.buttons){a.equal(S.effective(skin.meta,b.x,b.y),'C');a.equal(S.effective(skin.meta,b.x-2,b.y),'K');}});
test('egg, nap, child',()=>{const s=E.fresh(0,600,false,false);E.advance(s,5*M-1);a.equal(s.phase,'EGG');E.advance(s,5*M);a.equal(s.phase,'BABY');E.advance(s,45*M);a.equal(s.asleep,true);E.advance(s,50*M);a.equal(s.asleep,false);a.equal(s.age,1);E.advance(s,70*M);a.equal(s.phase,'CHILD');a.equal(s.hungry,4);a.equal(s.weight,10);});
test('food, weight bounds, calls and medicine',()=>{const s=baby();a.ok(E.action(s,'MEAL'));a.equal(s.hungry,1);a.equal(s.weight,5);a.equal(s.calls.HUNGER,undefined);E.advance(s,38*M);a.equal(s.sick,2);a.ok(E.action(s,'MEDICINE'));a.equal(s.sick,1);a.ok(E.action(s,'MEDICINE'));a.equal(s.sick,0);});
test('offline equivalence',()=>{let x=baby(),y=structuredClone(x);E.advance(x,3000*M);for(let i=6;i<=3000;i++)E.advance(y,i*M);a.deepEqual(x,y);});
test('pause, resumption and backward clock',()=>{const s=baby();s.paused=true;E.advance(s,100*M);a.equal(s.stageAge,0);E.resume(s,100*M);E.advance(s,101*M);a.equal(s.stageAge,1);E.advance(s,99*M);a.equal(s.stageAge,1);});
test('calls count once',()=>{let s=baby();E.advance(s,20*M);a.equal(s.mistakes,2);E.advance(s,23*M);a.equal(s.mistakes,2);});
test('evolution branches',()=>{const c=E.chooseAdult; a.equal(c('TAMATCHI',1,0,4),'MAMETCHI');a.equal(c('TAMATCHI',2,1,4),'GINJIROTCHI');a.equal(c('TAMATCHI',2,0,0),'MASKUTCHI');a.equal(c('KUCHITAMATCHI',1,0,4),'KUCHIPATCHI');a.equal(c('KUCHITAMATCHI',1,0,3),'NYOROTCHI');a.equal(c('KUCHITAMATCHI',2,0,0),'TARAKOTCHI');});
test('game payout',()=>{let s=baby();E.enter(s,'MARUTCHI','CHILD');s.happy=2;s.weight=12;E.finishGame(s,3);a.equal(s.happy,3);a.equal(s.weight,11);E.finishGame(s,1);a.equal(s.happy,3);a.equal(s.weight,10);});
test('framebuffer all screens',()=>{let s=baby();for(const screen of ['HOME','CLOCK','FOOD','LIGHT','STATUS','GAME','RESULT'])for(let page=0;page<4;page++){let r=AG_LCD.make(s,{screen,page,selected:0,round:0,wins:0,menu:0,direction:null},0);a.equal(r.frame.length,512);a.ok(r.frame.every(x=>x===0||x===1));a.ok(r.segments>=0&&r.segments<=255);} });
test('PNG iTXt roundtrip and CRC',()=>{let skin=S.makeDefault();let b=S.embed(S.bytesOf(D.defaultPattern),skin.meta);a.deepEqual(S.metadata(b),skin.meta);let broken=b.slice();broken[40]^=1;a.throws(()=>S.metadata(broken));});
test('valid save and terminal state',()=>{let s=baby();a.ok(E.valid(s));s.hungry=5;a.ok(!E.valid(s));s.hungry=0;E.advance(s,4000*M);a.equal(s.phase,'DEAD');a.ok(E.valid(s));});

test('design preview metadata and menu offsets', () => {
  const fs = require('node:fs');
  const meta = S.metadata(fs.readFileSync(require('node:path').join(__dirname, '../assets/Tiger_Classic_v1.png')));
  a.equal(meta.version, 3);
  a.ok(meta.primary.startsWith('data:image/png;base64,'));
  const skin = S.makeDefault();
  for (const n of [0, 4]) {
    const bmp = Object.values(D.icons)[n];
    const y = bmp.findIndex(row => row.includes('1'));
    const x = bmp[y].indexOf('1');
    const px = skin.bounds.x + 2 + x;
    const py = skin.bounds.y + (n < 4 ? 1 : 26) + y;
    const image = S.render(skin, undefined, 1 << n, false);
    a.deepEqual(Array.from(image.slice((py * 70 + px) * 4, (py * 70 + px) * 4 + 3)), [22, 22, 22]);
  }
});

test('optional display texture and old design fallback', () => {
  const skin = S.makeDefault();
  const x = skin.bounds.x + 16, y = skin.bounds.y + 16;
  const sample = image => Array.from(image.slice((y * 70 + x) * 4, (y * 70 + x) * 4 + 3));
  a.deepEqual(sample(S.render(skin, undefined, 0, false)), [182, 193, 170]);
  const texture = new Uint8ClampedArray(136 * 136 * 4);
  for (let i = 0; i < texture.length; i += 4) { texture[i] = 255; texture[i + 3] = 255; }
  a.deepEqual(sample(S.render({...skin, displayTexture: texture}, undefined, 0, false)), [255, 0, 0]);
  a.doesNotThrow(() => S.validate({...skin.meta, version: 2, displayTexture: undefined}));
});

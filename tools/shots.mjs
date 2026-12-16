// Records the README images from the demo drive in a headless Edge.  Needs Node 22+ and ffmpeg:  node tools/shots.mjs
import { spawn, execFileSync } from 'node:child_process';
import { mkdtempSync, writeFileSync, readFileSync, mkdirSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..'), docs = join(root, 'docs'), tmp = mkdtempSync(join(tmpdir(), 'offheft-shots-'));
const wait = ms => new Promise(r => setTimeout(r, ms));
let app; const fresh = async () => { if (app) { app.kill(); await wait(800); } app = spawn(join(root, 'Offheft.exe'), ['--demo', '--no-window', '--port', '7793']); await wait(2600); };
const edge = spawn('C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', ['--headless=new', '--remote-debugging-port=9377', '--hide-scrollbars', `--user-data-dir=${join(tmp, 'edge')}`, 'about:blank']);
const url = 'http://localhost:7793/', post = (p, b) => fetch(url + p, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(b) });

async function connect() {
  for (let i = 0; i < 60; i++) { await wait(250); try { const t = (await (await fetch('http://localhost:9377/json')).json()).find(x => x.type === 'page'); if (t) return new WebSocket(t.webSocketDebuggerUrl); } catch { } }
  throw Error('Edge did not start');
}
try {
  const ws = await connect(); await new Promise(r => ws.onopen = r);
  let id = 0; const todo = new Map();
  ws.onmessage = m => { const d = JSON.parse(m.data); if (todo.has(d.id)) { todo.get(d.id)(d); todo.delete(d.id); } };
  const cdp = (method, params = {}) => new Promise(r => { todo.set(++id, r); ws.send(JSON.stringify({ id, method, params })); });
  const js = async e => { const r = await cdp('Runtime.evaluate', { expression: `(async()=>{${e}})()`, awaitPromise: true, returnByValue: true }); if (r.result.exceptionDetails) throw Error(JSON.stringify(r.result.exceptionDetails)); return r.result.result.value; };
  const view = (w, h, s) => cdp('Emulation.setDeviceMetricsOverride', { width: w, height: h, deviceScaleFactor: s, mobile: false });
  const png = async f => writeFileSync(f, Buffer.from((await cdp('Page.captureScreenshot', { format: 'png' })).result.data, 'base64'));
  const go = async u => { await cdp('Page.navigate', { url: u }); await wait(2500); };
  await cdp('Page.enable');

  // ---- stills
  await fresh();
  await view(1360, 800, 1.5); await go(url);
  await js(`document.querySelector('[data-cat=uninstall]').click()`); await wait(300); await png(join(docs, 'map.png'));
  const A = 'C:\\Users\\Alex\\';

  // ---- loops
  const W = 1200, H = 700; await view(W, H, 1);
  // Moves the drawn cursor to an element (or map item), then clicks it for real.
  const click = async (find, pause = 900, count = 1) => {
    const p = await js(`const t=(()=>{${find}})();let x,y;if(Array.isArray(t)){[x,y]=t}else{const r=t.getBoundingClientRect();x=r.x+r.width/2;y=r.y+r.height/2}const c=document.getElementById('cur');(document.querySelector('dialog[open]')||document.body).append(c);await new Promise(r=>setTimeout(r,30));c.style.left=x+'px';c.style.top=y+'px';return [x,y]`);
    await wait(650); for (let k = 1; k <= count; k++) for (const type of ['mousePressed', 'mouseReleased']) await cdp('Input.dispatchMouseEvent', { type, x: p[0], y: p[1], button: 'left', clickCount: k });
    await wait(pause);
  };
  const tile = name => `const i=view.nodes.findIndex(n=>n[6]===${JSON.stringify(name)}),r=document.getElementById('stage').getBoundingClientRect();return [r.x+X[i]+RW[i]*.45,r.y+Y[i]+9]`;
  const loop = async (name, setup, play) => {
    await fresh(); await go(url);
    await js(`${setup};document.body.insertAdjacentHTML('beforeend','<svg id="cur" width="22" height="22" viewBox="0 0 22 22" style="position:fixed;z-index:99999;left:600px;top:640px;transition:left .5s ease,top .5s ease;pointer-events:none"><path d="M3 2l14 9-6.500 1.200L7 18z" fill="#fff" stroke="#000" stroke-width="1.300"/></svg>')`);
    const frames = join(tmp, name); mkdirSync(frames); let on = true, n = 0; const stamps = [];
    const rec = (async () => { while (on) { const t = Date.now(); await png(join(frames, String(n).padStart(4, '0') + '.png')); stamps.push(t); n++; const left = 90 - (Date.now() - t); if (left > 0) await wait(left); } })();
    await wait(900); await play(); on = false; await rec;
    const list = stamps.map((t, i) => `file '${join(frames, String(i).padStart(4, '0') + '.png').replaceAll('\\', '/')}'\nduration ${(((stamps[i + 1] ?? t + 1500) - t) / 1000).toFixed(3)}`).join('\n'); writeFileSync(join(tmp, name + '.txt'), list);
    execFileSync('ffmpeg', ['-y', '-loglevel', 'error', '-f', 'concat', '-safe', '0', '-i', join(tmp, name + '.txt'), '-vf', 'fps=10,scale=1000:-1:flags=lanczos,split[a][b];[a]palettegen=max_colors=160:stats_mode=diff[p];[b][p]paletteuse=dither=none:diff_mode=rectangle', join(docs, name + '.gif')]);
  };
  await loop('demo', `cat='uninstall';list()`, async () => {
    await click(tile('Starfall Odyssey'), 1300);
    await click(`return document.querySelector('#insp [data-a=uninstall]')`, 4300);
    await js(`select(0)`);
    await click(`return document.querySelector('[data-cat=safe]')`, 700);
    await click(`return document.querySelector('[data-all]')`, 1300);
    await click(`return document.getElementById('review')`, 1400);
    await click(`return document.querySelector('[value=permanent]')`, 400);
    await click(`return document.getElementById('sure')`, 400);
    await click(`return document.querySelector('[data-x=run]')`, 6200);
    await click(`return document.querySelector('[data-x=close]')`, 2600);
  });
  await loop('explore', `cat='';list()`, async () => {
    await click(tile('AppData'), 1500, 2);
    await click(tile('Docker'), 1200);
    await click(`return document.querySelector('#crumbs [data-id="0"]')`, 900);
    await click(`return document.querySelector('[data-l=age]')`, 1700);
    await click(`return document.querySelector('[data-l=type]')`, 1700);
    await click(`return document.querySelector('[data-t=top]')`, 1000);
    await click(`return document.querySelectorAll('.it')[2]`, 1500);
    await click(`return document.querySelector('[data-l=decide]')`, 1300);
  });
  await loop('assistant', `cat='review';list()`, async () => {
    const tip = async (path, title, reason) => { await post('api/suggest', { path: A + path, verdict: 'review', title, reason }); await wait(1600); };
    await tip('Videos\\Screen recordings', '22 screen recordings', 'Unedited recordings from two months ago, about 450 MB each.');
    await tip('Downloads\\iceland-footage-backup.zip', 'Backup of footage you still have', 'The same clips are in Videos\\Iceland trip.');
    await tip('code\\old-portfolio', 'Project untouched for over a year', 'Almost all of it is node_modules. If it is on GitHub, clone it again.');
    const at = t => `return [...document.querySelectorAll('.it')].find(x=>x.innerText.includes('${t}'))`;
    await click(at('22 screen') , 1700);
    await click(`return document.querySelector('#insp [data-a=mark]')`, 1300);
    await click(`return document.querySelector('#insp .x')`, 1800);
  });

  // ---- social preview
  await view(1280, 640, 1); const b64 = f => readFileSync(f).toString('base64');
  writeFileSync(join(tmp, 's.html'), `<meta charset="utf-8"><body style="margin:0;background:#141516;color:#efefef;font-family:'Segoe UI Variable Display','Segoe UI';width:1280px;height:640px;overflow:hidden;position:relative">
  <img src="data:image/png;base64,${b64(join(docs, 'map.png'))}" style="position:absolute;left:560px;top:96px;width:1080px;border-radius:12px;border:1px solid #303336">
  <div style="position:absolute;left:72px;top:150px;width:440px"><img src="data:image/png;base64,${b64(join(root, 'ui/icon.png'))}" width="104"><div style="font-size:76px;font-weight:650;letter-spacing:-2px;margin-top:22px">Offheft</div>
  <div style="font-size:30px;line-height:1.35;color:#b9bcc0;margin-top:10px">See what’s weighing your Windows drive down, and take it off.</div></div></body>`);
  await go('file:///' + join(tmp, 's.html').replaceAll('\\', '/')); await png(join(docs, 'social.png'));
  ws.close();
} finally { app?.kill(); edge.kill(); await wait(1500); try { rmSync(tmp, { recursive: true, force: true }); } catch { } }

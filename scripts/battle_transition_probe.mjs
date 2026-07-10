// Drive the start-of-combat transition in a headless build and report what the
// engine AND the GPU actually did.
//
//   cp scripts/probes/DojoTransitionProbe.cs unity-work/Assets/Scripts/Assembly-CSharp/
//   UNITY_BUILD_DEV=1 ./scripts/unity_build_webgl.sh
//   node scripts/battle_transition_probe.mjs unity-work/build/webgl-dev
//   rm unity-work/Assets/Scripts/Assembly-CSharp/DojoTransitionProbe.cs*
//
// The probe MonoBehaviour is deliberately NOT part of the build (see
// scripts/probes/DojoTransitionProbe.cs). This script just boots the build and
// pokes it via unityInstance.SendMessage, then prints the [PROBE] lines.
//
// The interesting output is `backbuffer ... brightPx=` -- an in-engine readback of
// what was really rasterized. That is how the missing _TextureSampleAdd was found.
import { createRequire } from 'module';
import { createServer } from 'http';
import { readFile, stat } from 'fs/promises';
import { join, extname, resolve } from 'path';
import { homedir } from 'os';

const require = createRequire(join(homedir(), 'projects/dojo/gateway/.verify-tools/package.json'));
const { chromium } = require('playwright');

const DIR = resolve(process.argv[2] || 'unity-work/build/webgl-dev');
const PORT = 8127;
const MIME = {
  '.html': 'text/html', '.js': 'application/javascript', '.wasm': 'application/wasm',
  '.json': 'application/json', '.css': 'text/css', '.png': 'image/png',
  '.ico': 'image/x-icon', '.unityweb': 'application/octet-stream', '.data': 'application/octet-stream',
};

const server = createServer(async (req, res) => {
  let rel = decodeURIComponent(req.url.split('?')[0]);
  if (rel === '/') rel = '/index.html';
  const file = join(DIR, rel);
  try {
    if (!(await stat(file)).isFile()) throw new Error('nf');
    let buf = await readFile(file);
    if (rel === '/index.html') {
      buf = Buffer.from(String(buf).replace('.then((unityInstance) => {',
                                            '.then((unityInstance) => { window.__unity = unityInstance;'));
    }
    res.writeHead(200, { 'Content-Type': MIME[extname(file)] || 'application/octet-stream' });
    res.end(buf);
  } catch { res.writeHead(404); res.end('404'); }
});
await new Promise(r => server.listen(PORT, '127.0.0.1', r));

const browser = await chromium.launch({
  args: ['--use-gl=swiftshader', '--enable-unsafe-swiftshader', '--no-sandbox',
         '--disable-dev-shm-usage', '--enable-webgl', '--ignore-gpu-blocklist'],
});
const page = await browser.newPage();
const lines = [];
page.on('console', m => lines.push(m.text()));
page.on('pageerror', e => lines.push('PAGEERROR ' + e.message));
await page.goto(`http://127.0.0.1:${PORT}/`);

const waitFor = (re, ms) => new Promise((res, rej) => {
  const t0 = Date.now();
  const tick = () => {
    const hit = lines.find(l => re.test(l));
    if (hit) return res(hit);
    if (Date.now() - t0 > ms) return rej(new Error('timeout: ' + re));
    setTimeout(tick, 250);
  };
  tick();
});

await page.waitForFunction('!!window.__unity', null, { timeout: 60_000 });
// Let the game finish booting into Main before poking the overlay.
await waitFor(/\[dojo\] cloud probe:/, 120_000);
await new Promise(r => setTimeout(r, 2000));
await page.evaluate(() => window.__unity.SendMessage('DojoProbe', 'Run'));

try {
  await waitFor(/\[PROBE\] done/, 60_000);
} catch (e) {
  console.log('probe never finished:', e.message);
}
for (const l of lines.filter(l => /\[PROBE\]|PAGEERROR/.test(l))) console.log('  ' + l);

await browser.close();
server.close();

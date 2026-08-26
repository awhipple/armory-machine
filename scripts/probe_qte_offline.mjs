// Drives DojoQteOfflineProbe (dev build) to reproduce the two 2026-08-17
// Reddit reports: the job-boost QTE and offline-gain under-credit.
//
//   node scripts/probe_qte_offline.mjs [build-dir]     (default webgl-dev)
//
// Serves the build at "/" (off-dojo, like the public site) and runs TWO
// passes, because the template picks the canvas by client type:
//   desktop  fixed 960x600 landscape canvas -- what desktop players get
//   mobile   emulated phone (UA+viewport) -> canvas fills a portrait screen
// The boost-zone geometry differs between them (fixed-pixel indicator vs
// layout-stretched bar), so both must be measured. The tap test uses a REAL
// Playwright touch tap on the button's world-rect center. The offline
// comparison runs once (desktop pass) -- it's layout-independent.
import { createRequire } from 'module';
import { createServer } from 'http';
import { readFile, stat } from 'fs/promises';
import { join, extname, resolve } from 'path';
import { homedir } from 'os';

const require = createRequire(join(homedir(), 'projects/dojo/gateway/.verify-tools/package.json'));
const { chromium } = require('playwright');

const DIR = resolve(process.argv[2] || 'unity-work/build/webgl-dev');
const BOOT_TIMEOUT_MS = 180_000;
const MIME = {
  '.html': 'text/html', '.js': 'application/javascript', '.wasm': 'application/wasm',
  '.json': 'application/json', '.css': 'text/css', '.png': 'image/png',
  '.unityweb': 'application/octet-stream', '.data': 'application/octet-stream',
};

const server = createServer(async (req, res) => {
  let rel = decodeURIComponent(new URL(req.url, 'http://x').pathname);
  if (rel === '' || rel === '/') rel = '/index.html';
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

function waitForLog(lines, re, ms, what) {
  return new Promise((resolvep, reject) => {
    const started = Date.now();
    const tick = () => {
      const hit = lines.find(l => re.test(l));
      if (hit) return resolvep(hit);
      if (Date.now() - started > ms) return reject(new Error(`timed out waiting for ${what}`));
      setTimeout(tick, 200);
    };
    tick();
  });
}

async function runPass(browser, name, ctxOpts, { offline }) {
  console.log(`\n######## PASS: ${name} ########`);
  const ctx = await browser.newContext(ctxOpts);
  const page = await ctx.newPage();
  const lines = [];
  page.on('console', m => lines.push(m.text()));
  page.on('pageerror', e => lines.push('PAGEERROR ' + e.message));
  await page.goto('http://127.0.0.1:8127/');
  const send = (method, arg) => page.evaluate(
    ([m, a]) => window.__unity.SendMessage('DojoQteOfflineProbe', m, a ?? ''), [method, arg]);

  try {
    await waitForLog(lines, /\[QOPROBE\] ready/, BOOT_TIMEOUT_MS, 'probe ready');
    await page.waitForFunction('!!window.__unity', null, { timeout: 30_000 });
    const mark = lines.length;
    await send('QteFabricate');
    const fab = await waitForLog(lines.slice ? lines : lines, /\[QOPROBE\] (fabricated|QTE ERROR)/, 15_000, 'fabricate');
    if (/QTE ERROR/.test(fab)) throw new Error(fab);

    // --- QTE1: one real touch tap on the button center; click count + burn ---
    const m2 = fab.match(/btncenter (\d+) (\d+) screen (\d+) (\d+)/);
    if (m2) {
      const [bx, by, sw, sh] = m2.slice(1).map(Number);
      const box = await page.evaluate(() => {
        const c = document.querySelector('canvas');
        const r = c.getBoundingClientRect();
        return { left: r.left, top: r.top, w: r.width, h: r.height };
      });
      const px = box.left + (bx / sw) * box.w;
      const py = box.top + (1 - by / sh) * box.h;
      console.log(`== tapping button center at page (${px.toFixed(0)}, ${py.toFixed(0)}) [canvas ${box.w}x${box.h}]`);
      await page.touchscreen.tap(px, py);
      await page.waitForTimeout(700);
      await send('QteTapReport');
      await waitForLog(lines, /\[QOPROBE\] tapreport/, 10_000, 'tap report');
    } else {
      console.log('!! no btncenter in fabricate line; skipping tap test');
    }

    await send('QtePressTests');
    await waitForLog(lines, /\[QOPROBE\] QTE PRESS DONE/, 30_000, 'press tests');
    await send('QteGeometry');
    await waitForLog(lines, /\[QOPROBE\] QTE GEOM DONE/, 30_000, 'geometry');

    if (offline) {
      console.log('== running offline credit comparison');
      await send('OfflineRun');
      await waitForLog(lines, /\[QOPROBE\] OFFLINE DONE/, 120_000, 'offline comparison');
    }

    console.log(`-------- [QOPROBE] output (${name}) --------`);
    for (const l of lines) {
      if (l.startsWith('[QOPROBE]')) console.log(l.split('\n')[0]);
    }
  } catch (e) {
    console.log('\nPASS FAILURE (' + name + '): ' + e.message);
    console.log('-- last 25 console lines --');
    for (const l of lines.slice(-25)) console.log(l.split('\n')[0]);
    process.exitCode = 1;
  } finally {
    await ctx.close();
  }
}

await new Promise(r => server.listen(8127, '127.0.0.1', r));
const browser = await chromium.launch({
  args: ['--use-gl=swiftshader', '--enable-unsafe-swiftshader', '--no-sandbox',
         '--disable-dev-shm-usage', '--enable-webgl', '--ignore-gpu-blocklist'],
});
try {
  await runPass(browser, 'desktop 960x600', {
    hasTouch: true, viewport: { width: 1280, height: 800 },
  }, { offline: true });
  await runPass(browser, 'mobile portrait 390x844', {
    hasTouch: true, isMobile: true, viewport: { width: 390, height: 844 },
    userAgent: 'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0 Mobile Safari/537.36',
  }, { offline: false });
} finally {
  await browser.close();
  server.close();
}

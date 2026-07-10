// Load a WebGL build in headless Chromium and dump everything it says.
// Headless needs SwiftShader for WebGL2; Unity won't start without a context.
//
//   node scripts/webgl_console.mjs [dir] [seconds]
//
// Uses playwright out of the dojo's gateway/.verify-tools.
import { createRequire } from 'module';
import { createServer } from 'http';
import { readFile, stat } from 'fs/promises';
import { join, extname, resolve } from 'path';
import { homedir } from 'os';

const require = createRequire(join(homedir(), 'projects/dojo/gateway/.verify-tools/package.json'));
const { chromium } = require('playwright');

const DIR = resolve(process.argv[2] || 'unity-work/build/webgl-dev');
const SECONDS = Number(process.argv[3] || 45);
const PORT = 8124;

const MIME = {
  '.html': 'text/html', '.js': 'application/javascript', '.wasm': 'application/wasm',
  '.json': 'application/json', '.css': 'text/css', '.png': 'image/png',
  '.ico': 'image/x-icon', '.unityweb': 'application/octet-stream', '.data': 'application/octet-stream',
};

const server = createServer(async (req, res) => {
  const path = join(DIR, decodeURIComponent(req.url.split('?')[0]) === '/' ? 'index.html' : decodeURIComponent(req.url.split('?')[0]));
  try {
    if (!(await stat(path)).isFile()) throw new Error('not a file');
    res.writeHead(200, { 'Content-Type': MIME[extname(path)] || 'application/octet-stream' });
    res.end(await readFile(path));
  } catch {
    res.writeHead(404); res.end('404');
  }
});

await new Promise(r => server.listen(PORT, '127.0.0.1', r));
console.log(`serving ${DIR} on :${PORT}\n`);

const browser = await chromium.launch({
  args: ['--enable-unsafe-swiftshader', '--use-gl=angle', '--use-angle=swiftshader', '--no-sandbox'],
});
const page = await browser.newPage();

const seen = [];
page.on('console', m => { const t = `[${m.type()}] ${m.text()}`; seen.push(t); console.log(t.slice(0, 400)); });
page.on('pageerror', e => { const t = `[pageerror] ${e.message}`; seen.push(t); console.log(t.slice(0, 800)); });
page.on('requestfailed', r => console.log(`[reqfail] ${r.url().slice(-60)} ${r.failure()?.errorText}`));

await page.goto(`http://127.0.0.1:${PORT}/`, { waitUntil: 'load' });
await page.waitForTimeout(SECONDS * 1000);

console.log('\n===== summary =====');
const errs = seen.filter(l => /error|exception|halting|nullreference|keynotfound|invalidoperation/i.test(l));
if (errs.length) errs.slice(0, 25).forEach(l => console.log('  ' + l.slice(0, 500)));
else console.log('  no errors captured');

await page.screenshot({ path: '/tmp/am-webgl.png' }).catch(() => {});
await browser.close();
server.close();

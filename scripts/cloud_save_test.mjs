// End-to-end test for the dojo cloud save, headless.
//
//   node scripts/cloud_save_test.mjs [build-dir]
//
// SwiftShader cannot render this game's UI, so the settings buttons are
// untappable in a browser we control. Instead this drives DojoCloudSave directly
// via unityInstance.SendMessage and asserts on the console + on what the mock
// gateway receives. The download path can destroy somebody's progress, so it is
// tested for real: upload a save, mark the cloud copy newer, pull it back, and
// check the game reloads and comes up on the restored file.
//
// Two servers, two runs:
//
//   NO-DOJO   the build served at "/", nothing answering `cloud`. This is
//             GitHub Pages. Expect state=Absent and no exceptions -- the whole
//             feature must vanish rather than error.
//
//   DOJO      the build served at "/armory/" (the real mount path, which the
//             gateway preserves even on the installable subdomain) plus a mock
//             implementation of gateway/cloud_saves.py's contract.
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
const BOOT_TIMEOUT_MS = 120_000;

const MIME = {
  '.html': 'text/html', '.js': 'application/javascript', '.wasm': 'application/wasm',
  '.json': 'application/json', '.css': 'text/css', '.png': 'image/png',
  '.ico': 'image/x-icon', '.unityweb': 'application/octet-stream', '.data': 'application/octet-stream',
};

const STORE_MARKER = 'dojo-cloud-save';

let failures = 0;
const check = (ok, label, detail = '') => {
  console.log(`  ${ok ? 'PASS' : 'FAIL'}  ${label}${detail ? '   ' + detail : ''}`);
  if (!ok) failures++;
};

// --- the mock gateway ------------------------------------------------------

function makeServer({ base, cloud }) {
  // `cloud` null => nothing answers the cloud path (the GitHub Pages case).
  const state = { bytes: null, savedAt: 0, puts: [] };

  const server = createServer(async (req, res) => {
    const url = new URL(req.url, 'http://x');
    let path = decodeURIComponent(url.pathname);

    if (cloud && path === `${base}/cloud`) {
      const body = { store: STORE_MARKER, version: 1, exists: !!state.bytes };
      if (state.bytes) { body.savedAt = state.savedAt; body.size = state.bytes.length; }
      res.writeHead(200, { 'Content-Type': 'application/json' });
      res.end(JSON.stringify(body));
      return;
    }
    if (cloud && path === `${base}/cloud/save`) {
      if (req.method === 'PUT') {
        const chunks = [];
        for await (const c of req) chunks.push(c);
        state.bytes = Buffer.concat(chunks);
        state.savedAt = Number(req.headers['x-save-mtime'] || 0);
        state.puts.push({ size: state.bytes.length, mtime: state.savedAt,
                          ctype: req.headers['content-type'] });
        res.writeHead(200, { 'Content-Type': 'application/json' });
        res.end(JSON.stringify({ store: STORE_MARKER, version: 1, exists: true,
                                 savedAt: state.savedAt, size: state.bytes.length }));
        return;
      }
      if (state.bytes) {
        // Mirrors cloud_saves._get_bytes: the bytes carry their own save time.
        res.writeHead(200, { 'Content-Type': 'application/octet-stream',
                             'X-Save-Mtime': String(state.savedAt) });
        res.end(state.bytes);
        return;
      }
      res.writeHead(404, { 'Content-Type': 'application/json' });
      res.end('{"error":"no cloud save"}');
      return;
    }

    // static files under `base`
    if (base && !path.startsWith(base + '/') && path !== base) { res.writeHead(404); res.end('404'); return; }
    let rel = base ? path.slice(base.length) : path;
    if (rel === '' || rel === '/') rel = '/index.html';
    const file = join(DIR, rel);
    try {
      if (!(await stat(file)).isFile()) throw new Error('not a file');
      let buf = await readFile(file);
      if (rel === '/index.html') {
        // Expose the Unity instance so we can SendMessage into the game. Purely a
        // test affordance -- the shipped index.html is untouched.
        buf = Buffer.from(String(buf).replace('.then((unityInstance) => {',
                                              '.then((unityInstance) => { window.__unity = unityInstance;'));
      }
      res.writeHead(200, { 'Content-Type': MIME[extname(file)] || 'application/octet-stream' });
      res.end(buf);
    } catch {
      res.writeHead(404); res.end('404');
    }
  });
  return { server, state };
}

const listen = (server, port) => new Promise(r => server.listen(port, '127.0.0.1', r));
const close = (server) => new Promise(r => server.close(r));

// --- driving the game ------------------------------------------------------

/** Resolve once a console line matching `re` shows up (or reject on timeout). */
function waitForLog(lines, re, ms, what) {
  return new Promise((resolve, reject) => {
    const started = Date.now();
    const tick = () => {
      const hit = lines.find(l => re.test(l));
      if (hit) return resolve(hit);
      if (Date.now() - started > ms) return reject(new Error(`timed out waiting for ${what}`));
      setTimeout(tick, 250);
    };
    tick();
  });
}

async function run() {
  const browser = await chromium.launch({
    args: ['--use-gl=swiftshader', '--enable-unsafe-swiftshader', '--no-sandbox',
           '--disable-dev-shm-usage', '--enable-webgl', '--ignore-gpu-blocklist'],
  });

  // ---------- run 1: no dojo behind this origin ----------
  console.log('\n=== NO-DOJO (build served at "/", nothing answers `cloud`) ===');
  {
    const { server } = makeServer({ base: '', cloud: false });
    await listen(server, 8125);
    const ctx = await browser.newContext();
    const page = await ctx.newPage();
    const lines = [];
    page.on('console', m => lines.push(m.text()));
    page.on('pageerror', e => lines.push('PAGEERROR ' + e.message));
    await page.goto('http://127.0.0.1:8125/?qteboost');
    try {
      const hit = await waitForLog(lines, /\[dojo\] cloud probe:/, BOOT_TIMEOUT_MS, 'the cloud probe');
      check(/state=Absent/.test(hit), 'off-dojo probe reports Absent (feature hides itself)', hit.trim());
    } catch (e) { check(false, 'off-dojo probe ran', e.message); }

    // The ?qteboost tester must refuse off-dojo, like debug speed.
    {
      const hit = await waitForLog(lines, /qte demo refused \(no dojo/, 15_000, 'the qte-demo refusal')
        .catch(e => { check(false, 'qte demo refused off-dojo', e.message); return null; });
      if (hit) check(true, 'qte demo refused off-dojo', hit.trim());
      check(!lines.some(l => /qte demo: boost window/.test(l)), 'no qte fabrication off-dojo');
    }

    // A fresh file boots with the nav menu locked, so the settings button must
    // park itself on the main screen (public feature, EarlySettingsButton.cs).
    {
      const hit = await waitForLog(lines, /early settings button parked/, 30_000, 'the early settings park')
        .catch(e => { check(false, 'settings button parked on a fresh file', e.message); return null; });
      if (hit) check(true, 'settings button parked on a fresh file', hit.trim());
    }

    // ---------- save-file export/import (what replaces the cloud rows here) ----
    // Export: force-saves the live game, then hands GameSave.bin to the browser.
    // The headless browser can't observe a real download, so DojoFileSave.jslib
    // stashes the blob's bytes on window.__dojoExportedSave for us.
    await page.waitForFunction('!!window.__unity', null, { timeout: 30_000 });
    await page.evaluate(() => window.__unity.SendMessage('DojoCloudSave', 'ExportNow'));
    let hit = await waitForLog(lines, /\[dojo\] save file export:/, 30_000, 'the file export')
      .catch(e => { check(false, 'file export ran', e.message); return null; });
    if (hit) check(/\(\d+ bytes\)/.test(hit), 'file export produced a file', hit.trim());
    const exported = await page.evaluate(() =>
      window.__dojoExportedSave &&
      { name: window.__dojoExportedSave.name, size: window.__dojoExportedSave.size });
    check(!!exported && exported.size > 0, 'exported blob is the non-empty save',
          JSON.stringify(exported));
    check(/^ArmoryMachine-\d{8}-\d{4}\.bin$/.test(exported?.name || ''),
          'export filename is dated', exported?.name);

    // Import: feed the exported bytes back through the same code path the file
    // picker uses (the picker itself can't be driven headlessly), stamped an
    // hour in the past. The game must reload onto the restored save and adopt
    // the file's timestamp -- exactly the cloud-download contract.
    const beforeReload = lines.length;
    const importStamp = Date.now() - 3_600_000;
    await page.evaluate(
      (stamp) => window.__dojoApplySaveImport(window.__dojoExportedSave.bytes, stamp),
      importStamp);
    hit = await waitForLog(lines, /\[dojo\] save file import:/, 30_000, 'the file import')
      .catch(e => { check(false, 'file import ran', e.message); return null; });
    if (hit) {
      check(lines.some(l => /file import: autosave writes suspended/.test(l)),
            'import suspended autosave writes before overwriting');
      // The page reloads itself; wait for the fresh runtime's probe.
      const started = Date.now();
      let post = null;
      while (Date.now() - started < BOOT_TIMEOUT_MS) {
        const probes = lines.slice(beforeReload).filter(l => /\[dojo\] cloud probe:/.test(l));
        if (probes.length) { post = probes[probes.length - 1]; break; }
        await new Promise(r => setTimeout(r, 500));
      }
      check(!!post, 'game reloaded and probed again after the import');
      if (post) {
        const localAfter = Number(/localSavedAt=(\d+)/.exec(post)?.[1] ?? 0);
        check(localAfter === importStamp,
              'restored save adopts the file timestamp (no false "device is newer")',
              `local=${localAfter} file=${importStamp}`);
      }
      const postLines = lines.slice(beforeReload).join('\n');
      check(!/Save file could not be found/.test(postLines),
            'reloaded game found the imported save on disk');
      check(!/Generating New User/.test(postLines), 'reloaded game did not start a new game');
    }

    // The debug speed mode is dojo-only and must refuse here, even via its key
    // (backtick; D belongs to the combat hotkeys now).
    await page.waitForFunction('!!window.__unity', null, { timeout: 30_000 });
    await page.keyboard.press('`');
    hit = await waitForLog(lines, /debug speed refused \(no dojo/, 15_000, 'the debug-speed refusal')
      .catch(e => { check(false, 'debug speed refused off-dojo', e.message); return null; });
    if (hit) check(true, 'debug speed refused off-dojo', hit.trim());
    check(!lines.some(l => /debug speed x\d+ ACTIVE/.test(l)), 'debug speed never activates off-dojo');

    // ---------- background-tab contract (PUBLIC feature) ----------
    // Audio mutes when the tab is backgrounded and hidden time is credited on
    // return. The jslib hooks read document.hidden / document.hasFocus(), so
    // the test overrides those and dispatches the exact events they listen to.
    await page.evaluate(() => {
      document.hasFocus = () => false;
      window.dispatchEvent(new Event('blur'));
    });
    hit = await waitForLog(lines, /\[dojo\] audio muted \(tab backgrounded\)/, 15_000, 'the blur mute')
      .catch(e => { check(false, 'audio mutes when the tab is backgrounded', e.message); return null; });
    if (hit) check(true, 'audio mutes when the tab is backgrounded', hit.trim());
    await page.evaluate(() => {
      document.hasFocus = () => true;
      window.dispatchEvent(new Event('focus'));
    });
    hit = await waitForLog(lines, /\[dojo\] audio unmuted \(tab focused\)/, 15_000, 'the focus unmute')
      .catch(e => { check(false, 'audio unmutes when focus returns', e.message); return null; });
    if (hit) check(true, 'audio unmutes when focus returns', hit.trim());

    // ---------- "Background Audio" opt-out of the mute ----------
    // Off by default (the two checks above ARE the default-off assertion).
    // With the pref on, backgrounding must keep the sound; turning it back
    // off must restore the mute. Driven by SendMessage like the cloud rows --
    // SetBackgroundAudio is the same entry point the settings row calls.
    await page.evaluate(() => window.__unity.SendMessage('DojoCloudSave', 'SetBackgroundAudio', 1));
    hit = await waitForLog(lines, /\[dojo\] background audio on/, 15_000, 'the background-audio enable')
      .catch(e => { check(false, 'background-audio pref turns on', e.message); return null; });
    if (hit) check(true, 'background-audio pref turns on', hit.trim());
    const beforeBgBlur = lines.length;
    await page.evaluate(() => {
      document.hasFocus = () => false;
      window.dispatchEvent(new Event('blur'));
    });
    hit = await waitForLog(lines, /\[dojo\] audio kept \(background audio on\)/, 15_000, 'the kept line')
      .catch(e => { check(false, 'background audio keeps sound while backgrounded', e.message); return null; });
    if (hit) check(true, 'background audio keeps sound while backgrounded', hit.trim());
    check(!lines.slice(beforeBgBlur).some(l => /audio muted \(tab backgrounded\)/.test(l)),
          'the mute is skipped while background audio is on');
    await page.evaluate(() => {
      document.hasFocus = () => true;
      window.dispatchEvent(new Event('focus'));
    });
    await page.evaluate(() => window.__unity.SendMessage('DojoCloudSave', 'SetBackgroundAudio', 0));
    hit = await waitForLog(lines, /\[dojo\] background audio off/, 15_000, 'the background-audio disable')
      .catch(e => { check(false, 'background-audio pref turns off', e.message); return null; });
    if (hit) check(true, 'background-audio pref turns off', hit.trim());
    await page.evaluate(() => {
      document.hasFocus = () => false;
      window.dispatchEvent(new Event('blur'));
    });
    hit = await waitForLog(lines, /\[dojo\] audio muted \(tab backgrounded\)/, 15_000, 'the mute after disable')
      .catch(e => { check(false, 'the mute returns once background audio is off', e.message); return null; });
    if (hit) check(true, 'the mute returns once background audio is off', hit.trim());
    await page.evaluate(() => {
      document.hasFocus = () => true;
      window.dispatchEvent(new Event('focus'));
    });

    // hidden -> visible must credit the frozen gap through the game's own
    // pause path (save-on-hide stamps pausedDateTime on the way out, so the
    // credited amount here is ~0s -- the LOG is the contract under test).
    await page.evaluate(() => {
      Object.defineProperty(document, 'hidden', { get: () => true, configurable: true });
      Object.defineProperty(document, 'visibilityState', { get: () => 'hidden', configurable: true });
      document.dispatchEvent(new Event('visibilitychange'));
    });
    await page.evaluate(() => {
      Object.defineProperty(document, 'hidden', { get: () => false, configurable: true });
      Object.defineProperty(document, 'visibilityState', { get: () => 'visible', configurable: true });
      document.dispatchEvent(new Event('visibilitychange'));
    });
    hit = await waitForLog(lines, /\[dojo\] tab return: crediting ~\d+s/, 15_000, 'the hidden-time credit')
      .catch(e => { check(false, 'hidden->visible credits paused time', e.message); return null; });
    if (hit) check(true, 'hidden->visible credits paused time', hit.trim());

    check(!lines.some(l => l.startsWith('PAGEERROR')), 'no uncaught page errors off-dojo');
    check(!lines.some(l => /Unhandled|NullReference|MissingReference/.test(l)),
          'no managed exceptions off-dojo');
    await ctx.close();
    await close(server);
  }

  // ---------- run 2: a dojo, with the real contract ----------
  console.log('\n=== DOJO (build at "/armory/", mock cloud_saves.py) ===');
  {
    const { server, state } = makeServer({ base: '/armory', cloud: true });
    await listen(server, 8126);
    // Persistent context: IndexedDB must survive the reload the download triggers.
    const ctx = await browser.newContext();
    const page = await ctx.newPage();
    const lines = [];
    page.on('console', m => lines.push(m.text()));
    page.on('pageerror', e => lines.push('PAGEERROR ' + e.message));

    await page.goto('http://127.0.0.1:8126/armory/?qteboost');
    let hit = await waitForLog(lines, /\[dojo\] cloud probe:/, BOOT_TIMEOUT_MS, 'the first cloud probe');
    {
      const demo = await waitForLog(lines, /qte demo: boost window on/, 30_000, 'the qte demo fabrication')
        .catch(e => { check(false, 'qte demo fabricates on the dojo', e.message); return null; });
      if (demo) check(true, 'qte demo fabricates on the dojo', demo.trim());
    }
    check(/state=Ready/.test(hit), 'on-dojo probe reports Ready', hit.trim());
    check(/exists=False/.test(hit), 'empty cloud reports exists=false');

    // Upload. This force-saves the live game first, so it also proves SaveState()
    // + the freshly-written GameSave.bin are readable from C#.
    await page.waitForFunction('!!window.__unity', null, { timeout: 30_000 });
    await page.evaluate(() => window.__unity.SendMessage('DojoCloudSave', 'UploadNow'));
    hit = await waitForLog(lines, /\[dojo\] cloud upload:/, 30_000, 'the upload');
    check(/ok=True/.test(hit), 'upload succeeded', hit.trim());
    check(state.puts.length === 1, 'gateway received exactly one PUT');
    check(state.bytes && state.bytes.length > 0, 'uploaded save is non-empty',
          `${state.bytes?.length} bytes`);
    check(state.puts[0]?.ctype === 'application/octet-stream', 'PUT sent octet-stream');
    const uploadedMtime = state.puts[0]?.mtime ?? 0;
    check(Math.abs(Date.now() - uploadedMtime) < 10 * 60_000,
          'X-Save-Mtime is the local save time, not epoch 0', String(uploadedMtime));

    // Pretend the cloud copy is an hour newer than what's on this device, then
    // pull it down. The game must reload and come up on the restored file, with
    // its mtime adopted from the cloud (else the device would instantly look
    // "newer" than the save it just copied).
    const fakeCloudMtime = uploadedMtime + 3_600_000;
    state.savedAt = fakeCloudMtime;

    const beforeReload = lines.length;
    await page.evaluate(() => window.__unity.SendMessage('DojoCloudSave', 'DownloadNow'));
    hit = await waitForLog(lines, /\[dojo\] cloud save restored/, 30_000, 'the download');
    check(/restored \(\d+ bytes\)/.test(hit), 'download wrote the save and asked for a reload', hit.trim());

    // The page reloads itself; wait for the SECOND probe on the fresh runtime.
    const after = () => lines.slice(beforeReload).filter(l => /\[dojo\] cloud probe:/.test(l));
    await waitForLog(lines, /cloud save restored/, 5_000, 'restore');
    const started = Date.now();
    let post = null;
    while (Date.now() - started < BOOT_TIMEOUT_MS) {
      const probes = after();
      if (probes.length) { post = probes[probes.length - 1]; break; }
      await new Promise(r => setTimeout(r, 500));
    }
    check(!!post, 'game reloaded and probed again after the download');
    if (post) {
      const localAfter = Number(/localSavedAt=(\d+)/.exec(post)?.[1] ?? 0);
      check(localAfter === fakeCloudMtime,
            'restored save adopts the cloud timestamp (no false "device is newer")',
            `local=${localAfter} cloud=${fakeCloudMtime}`);
    }
    const post_lines = lines.slice(beforeReload).join('\n');
    check(!/Save file could not be found/.test(post_lines),
          'reloaded game found the restored save on disk');
    check(!/Generating New User/.test(post_lines), 'reloaded game did not start a new game');
    check(!lines.some(l => l.startsWith('PAGEERROR')), 'no uncaught page errors on-dojo');

    // ---------- save-on-hide ----------
    // Autosave only ticks every 60s, so closing or refreshing the tab used to
    // drop up to a minute of play. Hiding the page must write GameSave.bin now.
    check(lines.some(l => /save-on-hide installed/.test(l)),
          'save-on-hide listeners installed at startup');

    // The restored save currently carries the cloud's (future) timestamp. A real
    // visibilitychange->hidden -- exactly what a tab close fires -- must overwrite
    // it with a save stamped NOW.
    await page.evaluate(() => {
      Object.defineProperty(document, 'visibilityState', { value: 'hidden', configurable: true });
      document.dispatchEvent(new Event('visibilitychange'));
    });
    hit = await waitForLog(lines, /\[dojo\] save-on-hide: saved/, 15_000, 'the save-on-hide')
      .catch(e => { check(false, 'hiding the page saved the game', e.message); return null; });
    if (hit) check(true, 'hiding the page saved the game', hit.trim());

    // Confirm on disk, not just in the log: re-upload and read the mtime back.
    await page.evaluate(() => window.__unity.SendMessage('DojoCloudSave', 'UploadNow'));
    const deadline = Date.now() + 30_000;
    while (Date.now() < deadline && state.puts.length < 2) await new Promise(r => setTimeout(r, 250));
    check(state.puts.length >= 2, 'second upload landed');
    if (state.puts.length >= 2) {
      const after = state.puts[1].mtime;
      check(after !== fakeCloudMtime, 'save-on-hide rewrote the file (mtime is no longer the cloud stamp)');
      check(Math.abs(Date.now() - after) < 60_000, 'save-on-hide stamped the save with now',
            `mtime=${after}`);
    }

    // ---------- file export on the dojo ----------
    // The save-file rows show on the dojo too (below the cloud rows) -- they're
    // how a save moves to the public site or into a bug report. Export must
    // work alongside a Ready cloud.
    await page.evaluate(() => window.__unity.SendMessage('DojoCloudSave', 'ExportNow'));
    hit = await waitForLog(lines, /\[dojo\] save file export:/, 30_000, 'the on-dojo file export')
      .catch(e => { check(false, 'on-dojo file export ran', e.message); return null; });
    if (hit) check(/\(\d+ bytes\)/.test(hit), 'on-dojo file export produced a file', hit.trim());

    // ---------- debug speed (dojo only) ----------
    // Drives Main.runtimeSpeedModifier (Uken's own SetGlobalSpeed knob), gated
    // on the probe reporting Ready. Both entry points: SendMessage and ?speed=.
    await page.evaluate(() => window.__unity.SendMessage('DojoCloudSave', 'SetSpeed', 100));
    hit = await waitForLog(lines, /debug speed x100 ACTIVE/, 15_000, 'the debug speed activation')
      .catch(e => { check(false, 'debug speed activates on the dojo (SendMessage)', e.message); return null; });
    if (hit) check(true, 'debug speed activates on the dojo (SendMessage)', hit.trim());

    await page.goto('http://127.0.0.1:8126/armory/?speed=50');
    hit = await waitForLog(lines, /debug speed x50 ACTIVE/, BOOT_TIMEOUT_MS, 'the ?speed= activation')
      .catch(e => { check(false, 'debug speed activates on the dojo (?speed= URL)', e.message); return null; });
    if (hit) check(true, 'debug speed activates on the dojo (?speed= URL)', hit.trim());

    // The backtick key toggles it (a real keydown, through the jslib listener):
    // currently ON at x50, so one press turns it OFF, another back ON at x100.
    // D must NOT touch it anymore -- it is combat hotkey slot 6 now, so press it
    // first while ON and make sure the speed mode doesn't budge.
    const beforeD = lines.length;
    await page.keyboard.press('d');
    await page.waitForTimeout(1500);
    check(!lines.slice(beforeD).some(l => /debug speed/.test(l)),
          'D key no longer touches debug speed (it is a combat hotkey)');
    await page.keyboard.press('`');
    hit = await waitForLog(lines, /debug speed OFF/, 15_000, 'the backtick off toggle')
      .catch(e => { check(false, 'backtick toggles debug speed off', e.message); return null; });
    if (hit) check(true, 'backtick toggles debug speed off', hit.trim());
    await page.keyboard.press('`');
    hit = await waitForLog(lines, /debug speed x100 ACTIVE/, 15_000, 'the backtick on toggle')
      .catch(e => { check(false, 'backtick toggles debug speed back on', e.message); return null; });
    if (hit) check(true, 'backtick toggles debug speed back on', hit.trim());

    await ctx.close();
    await close(server);
  }

  await browser.close();
  console.log(`\n${failures ? `${failures} FAILURE(S)` : 'all checks passed'}\n`);
  process.exit(failures ? 1 : 0);
}

run().catch(e => { console.error(e); process.exit(1); });

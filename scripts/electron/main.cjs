// Armory & Machine — desktop shell (offline archival build).
//
// A minimal Electron main process around the SAME dist/webgl artifact the
// dojo and the public site serve. The WebGL build is staged next to this
// file as ./webgl by scripts/package_desktop.sh — never committed here.
//
// Why a custom protocol instead of loadFile(): Unity's loader fetch()es the
// .unityweb payloads, and fetch() is forbidden on file://. app://game/* maps
// onto the webgl folder; missing paths 404 exactly like GitHub Pages does,
// which is what makes the dojo-only features (cloud save, remote logging)
// self-disable the same way they do on the public site.
//
// Test mode (used by package_desktop.sh --test, Linux electron under xvfb):
//   electron <appdir> --shell-test=<outdir>
// waits for the "[dojo] cloud probe:" boot marker, writes console.txt and
// screenshot.png to <outdir>, exits 0 on success / 1 on timeout or crash.

const { app, BrowserWindow, protocol, net, shell } = require('electron');
const fs = require('fs');
const path = require('path');
const { pathToFileURL } = require('url');

const WEBGL_ROOT = path.join(__dirname, 'webgl');

const testArg = process.argv.find((a) => a.startsWith('--shell-test='));
const TEST_DIR = testArg ? testArg.slice('--shell-test='.length) : null;

protocol.registerSchemesAsPrivileged([
  { scheme: 'app', privileges: { standard: true, secure: true, supportFetchAPI: true, stream: true } },
]);

// Chromium no longer falls back to software WebGL on its own; without this a
// GPU-less box (VM, xvfb) gets a black canvas instead of a running game.
app.commandLine.appendSwitch('enable-unsafe-swiftshader');

function serveGameFile(request) {
  let rel;
  try {
    rel = decodeURIComponent(new URL(request.url).pathname);
  } catch {
    return new Response('bad request', { status: 400 });
  }
  if (rel === '/' || rel === '') rel = '/index.html';
  const file = path.resolve(WEBGL_ROOT, '.' + rel);
  if (file !== WEBGL_ROOT && !file.startsWith(WEBGL_ROOT + path.sep)) {
    return new Response('forbidden', { status: 403 });
  }
  return net.fetch(pathToFileURL(file).toString()).catch(() => new Response('not found', { status: 404 }));
}

function createWindow() {
  const win = new BrowserWindow({
    // The game is a portrait phone layout; open phone-shaped, let it resize.
    width: 520,
    height: 940,
    minWidth: 360,
    minHeight: 600,
    autoHideMenuBar: true,
    backgroundColor: '#000000',
    title: 'Armory & Machine',
    icon: process.platform !== 'win32' ? path.join(__dirname, 'icon.png') : undefined,
    webPreferences: { contextIsolation: true, sandbox: true },
  });
  win.webContents.setWindowOpenHandler(({ url }) => {
    if (/^https?:/i.test(url)) shell.openExternal(url);
    return { action: 'deny' };
  });
  return win;
}

function runShellTest(win) {
  const BOOT_MS = 120_000;
  const lines = [];
  let done = false;
  fs.mkdirSync(TEST_DIR, { recursive: true });

  const finish = async (ok, why) => {
    if (done) return;
    done = true;
    lines.push(`[shell-test] ${ok ? 'PASS' : 'FAIL'}: ${why}`);
    try {
      // Let a few frames render past the boot marker before the screenshot.
      await new Promise((r) => setTimeout(r, 5000));
      const img = await win.webContents.capturePage();
      fs.writeFileSync(path.join(TEST_DIR, 'screenshot.png'), img.toPNG());
    } catch (e) {
      lines.push(`[shell-test] screenshot failed: ${e}`);
    }
    fs.writeFileSync(path.join(TEST_DIR, 'console.txt'), lines.join('\n') + '\n');
    app.exit(ok ? 0 : 1);
  };

  // Electron has both the legacy (event, level, message, ...) and the newer
  // (event-with-.message) shapes for console-message; accept either.
  win.webContents.on('console-message', (...cb) => {
    const message = typeof cb[2] === 'string' ? cb[2] : String((cb[0] && cb[0].message) || '');
    lines.push(message);
    if (/\[dojo\] cloud probe:/.test(message)) finish(true, 'boot marker seen');
  });
  win.webContents.on('render-process-gone', (_e, details) => finish(false, `renderer gone: ${details.reason}`));
  setTimeout(() => finish(false, `no boot marker within ${BOOT_MS}ms`), BOOT_MS);
}

app.whenReady().then(() => {
  protocol.handle('app', serveGameFile);
  const win = createWindow();
  if (TEST_DIR) runShellTest(win);
  win.loadURL('app://game/index.html');
});

app.on('window-all-closed', () => app.quit());

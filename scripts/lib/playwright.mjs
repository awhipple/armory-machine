// Resolve Playwright without assuming where it lives.
//
// The headless suites here (cloud_save_test, webgl_console, the probes) need a
// browser. This project's own machine keeps one in the dojo's verify-tools; a
// contributor won't have that. Search, in order:
//
//   1. $PLAYWRIGHT_ROOT   — a directory whose node_modules holds playwright
//   2. this repo          — `npm i playwright && npx playwright install chromium`
//   3. the dojo's gateway/.verify-tools (this machine's copy)
//
// Usage:  import { chromium } from './lib/playwright.mjs';
import { createRequire } from 'module';
import { join } from 'path';
import { homedir } from 'os';
import { fileURLToPath } from 'url';

const candidates = [
  process.env.PLAYWRIGHT_ROOT && join(process.env.PLAYWRIGHT_ROOT, 'package.json'),
  fileURLToPath(import.meta.url),   // resolves up through this repo's node_modules
  join(homedir(), 'projects/dojo/gateway/.verify-tools/package.json'),
].filter(Boolean);

let chromium;
const tried = [];
for (const base of candidates) {
  try {
    ({ chromium } = createRequire(base)('playwright'));
    break;
  } catch {
    tried.push(base);
  }
}

if (!chromium) {
  console.error('playwright not found. From the repo root:');
  console.error('  npm i playwright && npx playwright install chromium');
  console.error('or point at an existing install: PLAYWRIGHT_ROOT=/dir/with/node_modules');
  console.error('tried:\n  ' + tried.join('\n  '));
  process.exit(1);
}

export { chromium };

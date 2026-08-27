// Resolve Playwright without assuming anyone's directory layout.
//
// The headless suites here (cloud_save_test, webgl_console, the probes) need a
// browser. Search order:
//
//   1. $PLAYWRIGHT_ROOT — a directory whose node_modules holds playwright,
//      set in the environment or in the repo's untracked .env
//   2. this repo — `npm i playwright && npx playwright install chromium`
//
// Usage:  import { chromium } from './lib/playwright.mjs';
import './env.mjs';
import { createRequire } from 'module';
import { join } from 'path';
import { fileURLToPath } from 'url';

const candidates = [
  process.env.PLAYWRIGHT_ROOT && join(process.env.PLAYWRIGHT_ROOT, 'package.json'),
  fileURLToPath(import.meta.url),   // resolves up through this repo's node_modules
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
  console.error('or point PLAYWRIGHT_ROOT at an existing install (see .env.example)');
  console.error('tried:\n  ' + tried.join('\n  '));
  process.exit(1);
}

export { chromium };

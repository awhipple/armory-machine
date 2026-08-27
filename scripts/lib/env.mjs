// Load machine-local configuration from the repo's untracked .env file.
// Node twin of scripts/lib/env.sh — same file, same rules: the real
// environment wins, `~/` expands, `.env.example` documents the keys.
//
// Import for the side effect before reading process.env:
//   import './lib/env.mjs';
import { readFileSync } from 'fs';
import { homedir } from 'os';
import { join, dirname } from 'path';
import { fileURLToPath } from 'url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const file = process.env.ARMORY_ENV_FILE || join(root, '.env');

let text = '';
try {
  text = readFileSync(file, 'utf8');
} catch {
  /* no .env is fine — everything it holds is optional or has a default */
}

for (const raw of text.split('\n')) {
  const line = raw.replace(/\r$/, '');
  if (/^\s*(#|$)/.test(line)) continue;
  const eq = line.indexOf('=');
  if (eq < 0) continue;
  const key = line.slice(0, eq).trim();
  if (!/^[A-Za-z_][A-Za-z0-9_]*$/.test(key)) continue;
  if (key in process.env) continue;
  let val = line.slice(eq + 1).trim().replace(/^(['"])(.*)\1$/, '$2');
  if (val.startsWith('~/')) val = join(homedir(), val.slice(2));
  process.env[key] = val;
}

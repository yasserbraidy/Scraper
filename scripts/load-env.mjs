// Loads KEY=value lines of the repository's .env into process.env (without overriding variables already set).
// Nothing is printed: the scripts that import this read their login (SEED_ADMIN_*) and never show it.
import { readFileSync } from 'node:fs';
try {
  for (const l of readFileSync(new URL('../.env', import.meta.url), 'utf8').split(/\r?\n/)) {
    const m = l.match(/^([A-Z_]+)=(.*)$/);
    if (m && !(m[1] in process.env)) process.env[m[1]] = m[2];
  }
} catch {
  // No .env: the environment must already hold the variables.
}

import { spawnSync } from 'node:child_process';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { describe, expect, it } from 'vitest';

const SCRIPT_DIR = dirname(fileURLToPath(import.meta.url));
const FRONTEND_ROOT = resolve(SCRIPT_DIR, '..');
const HOOK_URL = pathToFileURL(join(SCRIPT_DIR, 'typescript-legacy-hook.mjs')).href;

function runNode(args) {
  return spawnSync(process.execPath, args, {
    cwd: FRONTEND_ROOT,
    encoding: 'utf8',
  });
}

describe('typescript-legacy-hook', () => {
  it('root typescript is the TS 7 native package without the JS compiler API', () => {
    const result = runNode([
      '--input-type=module',
      '-e',
      "const mod = await import('typescript'); const ts = mod.default ?? mod; console.log(JSON.stringify({ version: ts.version, createSourceFile: typeof ts.createSourceFile }));",
    ]);
    expect(result.status, result.stderr).toBe(0);
    const output = JSON.parse(result.stdout.trim());
    expect(output.version).toMatch(/^7\./);
    expect(output.createSourceFile).toBe('undefined');
  });

  it('hooks the bare typescript import to the legacy compiler API', () => {
    const result = runNode([
      '--import',
      HOOK_URL,
      '--input-type=module',
      '-e',
      "const mod = await import('typescript'); const ts = mod.default ?? mod; console.log(JSON.stringify({ version: ts.version, sourceFile: typeof ts.createSourceFile, printer: typeof ts.createPrinter, factory: typeof ts.factory?.createKeywordTypeNode }));",
    ]);
    expect(result.status, result.stderr).toBe(0);
    const output = JSON.parse(result.stdout.trim());
    expect(output.version).toMatch(/^6\./);
    expect(output).toMatchObject({
      sourceFile: 'function',
      printer: 'function',
      factory: 'function',
    });
  });
});

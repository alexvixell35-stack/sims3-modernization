// Shared by the selftests with in-script source mutants: a mutant counts as killed only when the test itself fails.
import { execFileSync } from './csc-shim.ts'; // hides the window; runs a shim-built exe through dotnet on Linux

/** false only for the test's own failure (exit 1 + its FAIL line); a start failure, crash or hang throws. */
// The limit is a hang stop only, never under 300 s: a busy PC once took over 60 s to start a 0.4 s exe (ETIMEDOUT, false FAIL).
export function testPasses(exe: string, tag: string, timeout: number, args: string[] = []): boolean {
  try { const o = execFileSync(exe, args, { encoding: 'utf8', stdio: 'pipe', timeout: Math.max(timeout, 300_000), windowsHide: true, maxBuffer: 64 << 20 }); if (!tag) process.stdout.write(o); return true; }
  catch (e: any) {
    if (!tag) process.stdout.write(e.stdout ?? '');
    if (e.status !== 1 || !/^FAIL /m.test(e.stdout)) throw e;
    return false;
  }
}

export function once(text: string, from: string, to: string): string {
  const n = text.split(from).length - 1;
  if (n !== 1) throw new Error(`anchor found ${n} times, not once: ${JSON.stringify(from)}`);
  return text.replace(from, () => to);
}

export function killed(name: string, passes: () => boolean): boolean {
  try { if (!passes()) return true; console.log('FAIL mutant survived: ' + name); }
  catch (e: any) { console.log(`FAIL mutant not proven: ${name}: ${String(e.message).split('\n')[0].slice(0, 200)}`); }
  return false;
}

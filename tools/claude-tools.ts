// Per-project toggle of heavy Claude Code tools (no AI needed): REA MCP server and Claude in Chrome, for THIS repo's block in ~/.claude.json.
//   node tools/claude-tools.ts status | rea on|off | chrome on|off
//   node tools/claude-tools.ts --self-check
// rea off saves the server definition to <main checkout>/.claude/local/rea-server.json (gitignored, may hold local paths) and removes it
// from the project's mcpServers; rea on puts it back. chrome off adds 'claude-in-chrome' to the project's disabledMcpServers.
// Every write: timestamped backup in ~/.claude/backups/, temp file + rename. Output never shows config values. Restart Claude Code or use /mcp.
import { execFileSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, readFileSync, renameSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join, resolve } from 'node:path';

const CHROME = 'claude-in-chrome';
const norm = (p: string) => p.replace(/\\/g, '/').replace(/\/+$/, '').toLowerCase();

type Cfg = { projects?: Record<string, { mcpServers?: Record<string, unknown>; disabledMcpServers?: string[] }> };

export function findKey(cfg: Cfg, root: string): string | undefined {
  return Object.keys(cfg.projects ?? {}).find(k => norm(k) === norm(root));
}
function block(cfg: Cfg, root: string) {
  const k = findKey(cfg, root);
  if (!k) throw new Error(`project block for ${root} missing in ~/.claude.json (open the project once in Claude Code)`);
  return cfg.projects![k];
}
export function status(cfg: Cfg, root: string, hasSaved: boolean) {
  const b = block(cfg, root);
  return { rea: !!b.mcpServers?.rea, reaSaved: hasSaved, chrome: !(b.disabledMcpServers ?? []).includes(CHROME) };
}
// Returns the saved definition to write (or undefined = leave the file alone). Mutates cfg.
export function setRea(cfg: Cfg, root: string, on: boolean, saved: unknown): unknown {
  const b = block(cfg, root);
  if (on) {
    if (b.mcpServers?.rea) return undefined;
    if (!saved) throw new Error('no saved rea definition (.claude/local/rea-server.json)');
    (b.mcpServers ??= {}).rea = saved;
    return undefined;
  }
  const cur = b.mcpServers?.rea;
  if (!cur) return undefined;
  delete b.mcpServers!.rea;
  return cur;
}
export function setChrome(cfg: Cfg, root: string, on: boolean): void {
  const b = block(cfg, root);
  const l = (b.disabledMcpServers ?? []).filter(n => n !== CHROME);
  b.disabledMcpServers = on ? l : [...l, CHROME];
}

function selfCheck() {
  const fx = (): Cfg => ({ projects: { 'C:/r/p': { mcpServers: { rea: { command: 'node' }, x: { a: 1 } }, disabledMcpServers: ['idea'] } } });
  const ok = (c: boolean, w: string) => { if (!c) { console.error(`self-check FAILED: ${w}`); process.exit(1); } };
  const c = fx(), root = 'c:\\R\\p\\';
  ok(findKey(c, root) === 'C:/r/p', 'key match slashes and case');
  ok(status(c, root, false).rea && status(c, root, false).chrome, 'initial on');
  const saved = setRea(c, root, false, undefined);
  ok(JSON.stringify(saved) === '{"command":"node"}' && !c.projects!['C:/r/p'].mcpServers!.rea && !!c.projects!['C:/r/p'].mcpServers!.x, 'rea off saves and removes only rea');
  ok(setRea(c, root, false, undefined) === undefined, 'rea off idempotent');
  setRea(c, root, true, saved);
  ok(JSON.stringify(c.projects!['C:/r/p'].mcpServers!.rea) === '{"command":"node"}' && !!c.projects!['C:/r/p'].mcpServers!.x, 'rea on/off/on round trip');
  setRea(c, root, true, { command: 'other' });
  ok((c.projects!['C:/r/p'].mcpServers!.rea as { command: string }).command === 'node', 'rea on idempotent keeps current');
  let threw = false; try { setRea({ projects: { 'C:/r/p': {} } }, root, true, undefined); } catch { threw = true; }
  ok(threw, 'rea on without saved definition errors');
  setChrome(c, root, false); setChrome(c, root, false);
  ok(c.projects!['C:/r/p'].disabledMcpServers!.join() === `idea,${CHROME}`, 'chrome off once');
  ok(!status(c, root, true).chrome, 'status chrome off');
  setChrome(c, root, true); setChrome(c, root, true);
  ok(c.projects!['C:/r/p'].disabledMcpServers!.join() === 'idea', 'chrome on once');
  threw = false; try { status({ projects: {} }, root, false); } catch (e) { threw = /missing/.test(String(e)); }
  ok(threw, 'missing block errors clearly');
  console.log('claude-tools self-check ok');
}

function main() {
  const [a, b] = process.argv.slice(2);
  if (process.argv.includes('--self-check')) return selfCheck();
  // main checkout (not a worktree): the parent of the shared .git directory
  const root = resolve(execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { windowsHide: true, cwd: import.meta.dirname, encoding: 'utf8' }).trim(), '..');
  const cfgPath = join(homedir(), '.claude.json');
  const savedPath = join(root, '.claude', 'local', 'rea-server.json');
  const cfg: Cfg = JSON.parse(readFileSync(cfgPath, 'utf8'));
  const savedNow = existsSync(savedPath) ? JSON.parse(readFileSync(savedPath, 'utf8')) : undefined;
  const onoff = b === 'on' ? true : b === 'off' ? false : undefined;
  if (a === 'status' || !a) {
    const s = status(cfg, root, !!savedNow);
    console.log(`rea: ${s.rea ? 'on' : 'off'} (saved definition: ${s.reaSaved ? 'yes' : 'no'})\nchrome: ${s.chrome ? 'on' : 'off'}\nconfig: ${cfgPath}\nsaved: ${savedPath}`);
    return;
  }
  if ((a !== 'rea' && a !== 'chrome') || onoff === undefined) { console.error('usage: node tools/claude-tools.ts status | rea on|off | chrome on|off'); process.exit(2); }
  const before = JSON.stringify(cfg);
  if (a === 'rea') {
    const out = setRea(cfg, root, onoff, savedNow);
    if (out) { mkdirSync(dirname(savedPath), { recursive: true }); writeFileSync(savedPath, JSON.stringify(out, null, 2) + '\n'); }
  } else setChrome(cfg, root, onoff);
  if (JSON.stringify(cfg) !== before) {
    const bdir = join(homedir(), '.claude', 'backups');
    mkdirSync(bdir, { recursive: true });
    copyFileSync(cfgPath, join(bdir, `claude.json.${new Date().toISOString().replace(/[:.]/g, '-')}`)); // selftest-pure-ok: backup name stamp, not in the self-check
    const tmp = cfgPath + '.tmp-tools';
    writeFileSync(tmp, JSON.stringify(cfg, null, 2));
    renameSync(tmp, cfgPath);
  }
  console.log(`${a} ${b}: done\nrestart Claude Code (or use /mcp) for the change to apply`);
}
if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) main();

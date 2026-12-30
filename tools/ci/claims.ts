// Claims on the shared channel (dev PR #3) so that two build laptops never stage the same game test request (docs/1022 §11).
//   a host posts  <!-- ts3ci-claim id=<request id> sha=<sha12> host=<host> -->  before it stages a request, then re-reads the PR:
//   the EARLIEST (lowest comment id) trusted claim for that id+sha wins. A release marker from the owner frees it again:
//   <!-- ts3ci-release id=<request id> host=<host> -->  (reject, failed approve, or no OK within requestTimeoutHours).
//   Losers post nothing more and delete nothing. No claim posted (API failure) = no staging; the poller retries next tick.
//   Only comments by trusted authors count (the repo owner, or config claimAuthors): a branch agent writing on the PR cannot hold or steal a request.
// Run: node tools/ci/claims.ts --self-check   (fakes only; no network)
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { type Cmt, type List, type Post } from './ci-common.ts';

const CLAIM = /<!-- ts3ci-claim id=([a-z0-9][a-z0-9-]{0,80}) sha=([0-9a-f]{12}) host=([a-z0-9][a-z0-9-]{0,31}) -->/g;
const RELEASE = /<!-- ts3ci-release id=([a-z0-9][a-z0-9-]{0,80}) host=([a-z0-9][a-z0-9-]{0,31}) -->/g;
export const claimMarker = (id: string, sha12: string, host: string) => `<!-- ts3ci-claim id=${id} sha=${sha12} host=${host} -->`;
export const releaseMarker = (id: string, host: string) => `<!-- ts3ci-release id=${id} host=${host} -->`;

// current owner of id+sha12 after replaying the comments in id order; null = free
export function owner(cmts: Cmt[], id: string, sha12: string, trusted: (login: string) => boolean): string | null {
  let who: string | null = null;
  for (const c of [...cmts].sort((a, b) => a.id - b.id)) {
    if (!trusted(c.login)) continue;
    const ev: { at: number; kind: 'claim' | 'release'; host: string; sha?: string }[] = [];
    for (const m of c.body.matchAll(CLAIM)) if (m[1] === id) ev.push({ at: m.index!, kind: 'claim', host: m[3], sha: m[2] });
    for (const m of c.body.matchAll(RELEASE)) if (m[1] === id) ev.push({ at: m.index!, kind: 'release', host: m[2] });
    for (const x of ev.sort((a, b) => a.at - b.at)) {
      if (x.kind === 'claim') { if (who === null && x.sha === sha12) who = x.host; }
      else if (who === x.host) who = null;   // only the owner releases
    }
  }
  return who;
}

// whose claim and release comments count: config claimAuthors, else the repo owner (comments by a branch agent or a visitor never do)
export const trustedOf = (cfg: { repo: string; claimAuthors?: string[] }) => { const ok = (cfg.claimAuthors ?? [cfg.repo.split('/')[0]]).map(x => x.toLowerCase()); return (login: string) => ok.includes(login.toLowerCase()); };
export type ClaimEnv = { repo: string; pr: number; token: string; host: string; list: List; post: Post; trusted: (login: string) => boolean; log?: (s: string) => void };
export type ClaimResult = 'won' | 'lost' | 'error';
export async function claim(e: ClaimEnv, id: string, sha: string): Promise<ClaimResult> {
  const sha12 = sha.slice(0, 12), say = (s: string) => e.log?.(`claim ${id}: ${s}`);
  const read = async () => { const r = await e.list(e.repo, e.pr, e.token).catch(() => ({ ok: false, comments: [] as Cmt[] })); return r.ok ? owner(r.comments, id, sha12, e.trusted) : undefined; };
  const before = await read();
  if (before === undefined) { say('could not read PR comments, not staging this tick'); return 'error'; }
  if (before) return before === e.host ? 'won' : 'lost';
  const p = await e.post(e.repo, e.pr, `${claimMarker(id, sha12, e.host)}\nHost \`${e.host}\` claims test request \`${id}\` (it stages it; other hosts skip it).`, e.token).catch(() => ({ ok: false, status: 0 }));
  if (!p.ok) { say(`claim not posted (HTTP ${p.status}), not staging this tick`); return 'error'; }
  const after = await read();
  if (after === undefined) { say('could not re-read PR comments after claiming'); return 'error'; }   // our claim stays; the next tick finds it and wins or loses
  return after === e.host ? 'won' : 'lost';
}
export async function release(e: Pick<ClaimEnv, 'repo' | 'pr' | 'token' | 'host' | 'post'>, id: string): Promise<boolean> {
  const r = await e.post(e.repo, e.pr, `${releaseMarker(id, e.host)}\nHost \`${e.host}\` released test request \`${id}\`: another host may claim it.`, e.token).catch(() => ({ ok: false, status: 0 }));
  return r.ok;
}

// ---------- self-check ----------
// mutant: ["earliest claim not winning", "if (who === null && x.sha === sha12)", "if (x.sha === sha12)"]
// mutant: ["untrusted author counts", "if (!trusted(c.login)) continue;", ""]
// mutant: ["release by a loser frees it", "else if (who === x.host) who = null;", "else who = null;"]
// mutant: ["claim for another sha counts", "x.sha === sha12", "true"]
// mutant: ["other request id counts", "if (m[1] === id) ev.push({ at: m.index!, kind: 'claim'", "if (true) ev.push({ at: m.index!, kind: 'claim'"]
// mutant: ["claim order by array not id", "[...cmts].sort((a, b) => a.id - b.id)", "[...cmts]"]
// mutant: ["foreign claim ignored before posting", "if (before) return before === e.host ? 'won' : 'lost';", ""]
// mutant: ["post failure still stages", "if (!p.ok) { say(`claim not posted (HTTP ${p.status}), not staging this tick`); return 'error'; }", ""]
// mutant: ["read failure still stages", "if (before === undefined) { say('could not read PR comments, not staging this tick'); return 'error'; }", ""]
// mutant: ["no re-read after posting", "const after = await read();", "const after = e.host as string | undefined;"]
export async function selfCheck(): Promise<void> {
  const A = 'a'.repeat(12), id = `redemptor-x-${A}`, owner0 = 'rodneypantonial', trusted = (l: string) => l === owner0;
  const c = (n: number, body: string, login = owner0): Cmt => ({ id: n, body, login });
  assert.ok(trustedOf({ repo: 'Own/r' })('own') && !trustedOf({ repo: 'own/r' })('agent') && trustedOf({ repo: 'own/r', claimAuthors: ['a', 'B'] })('b') && !trustedOf({ repo: 'own/r', claimAuthors: ['a'] })('own'));
  assert.equal(owner([], id, A, trusted), null);
  assert.equal(owner([c(5, claimMarker(id, A, 'lenovo')), c(9, claimMarker(id, A, 'alienware'))], id, A, trusted), 'lenovo', 'earliest wins');
  assert.equal(owner([c(9, claimMarker(id, A, 'alienware')), c(5, claimMarker(id, A, 'lenovo'))], id, A, trusted), 'lenovo', 'order by comment id, not by list order');
  assert.equal(owner([c(5, claimMarker(id, A, 'lenovo'), 'someone-else')], id, A, trusted), null, 'untrusted author ignored');
  assert.equal(owner([c(4, claimMarker(id, A, 'evil'), 'agent'), c(5, claimMarker(id, A, 'lenovo'))], id, A, trusted), 'lenovo', 'a branch agent cannot take it');
  assert.equal(owner([c(5, claimMarker(id, 'b'.repeat(12), 'lenovo'))], id, A, trusted), null, 'other sha');
  assert.equal(owner([c(5, claimMarker('redemptor-y-' + A, A, 'lenovo'))], id, A, trusted), null, 'other id');
  // release then reclaim; a loser's release changes nothing
  assert.equal(owner([c(5, claimMarker(id, A, 'lenovo')), c(6, releaseMarker(id, 'alienware'))], id, A, trusted), 'lenovo', 'only the owner releases');
  assert.equal(owner([c(5, claimMarker(id, A, 'lenovo')), c(6, releaseMarker(id, 'lenovo'))], id, A, trusted), null, 'released');
  assert.equal(owner([c(5, claimMarker(id, A, 'lenovo')), c(6, releaseMarker(id, 'lenovo')), c(7, claimMarker(id, A, 'alienware')), c(8, claimMarker(id, A, 'lenovo'))], id, A, trusted), 'alienware', 'reclaim: first claim after the release');
  assert.equal(owner([c(5, `${claimMarker(id, A, 'lenovo')} ${releaseMarker(id, 'lenovo')} ${claimMarker(id, A, 'alienware')}`)], id, A, trusted), 'alienware', 'markers in one comment replay in text order');
  assert.equal(owner([c(5, '<!-- ts3ci-claim id=Bad sha=zz host=X -->')], id, A, trusted), null, 'malformed marker');
  // the protocol against a fake PR: comments added by post, list returns them (optionally failing)
  type Pr = { cmts: Cmt[]; next: number; failList: number; failPost: boolean; onPost?: (body: string) => void };
  const mk = (pr: Pr, host: string): ClaimEnv => ({ repo: 'o/r', pr: 3, token: 't', host, trusted,
    list: async () => pr.failList-- > 0 ? { ok: false, comments: [] } : { ok: true, comments: pr.cmts.map(x => ({ ...x })) },
    post: async (_r, _p, body) => { if (pr.failPost) return { ok: false, status: 502 }; pr.onPost?.(body); pr.cmts.push(c(pr.next++, body)); return { ok: true, status: 201 }; } });
  const fresh = (): Pr => ({ cmts: [], next: 100, failList: 0, failPost: false });
  const sha = 'a'.repeat(40);
  let pr = fresh();
  assert.equal(await claim(mk(pr, 'alienware'), id, sha), 'won'); assert.equal(pr.cmts.length, 1, 'one claim comment');
  assert.equal(await claim(mk(pr, 'alienware'), id, sha), 'won'); assert.equal(pr.cmts.length, 1, 'own claim found again: nothing more posted');
  assert.equal(await claim(mk(pr, 'lenovo'), id, sha), 'lost'); assert.equal(pr.cmts.length, 1, 'a loser posts nothing');
  // simultaneous: lenovo's claim lands between alienware's first read and its post (alienware reads free, then lenovo posts first, then alienware posts)
  pr = fresh();
  const lenovo = mk(pr, 'lenovo'), alien = mk(pr, 'alienware');
  const aPost = alien.post; alien.post = async (...a) => { await claim(lenovo, id, sha); return aPost(...a); };
  assert.equal(await claim(alien, id, sha), 'lost', 'alienware read free but lenovo claimed first'); assert.equal(pr.cmts.length, 2);
  assert.equal(await claim(lenovo, id, sha), 'won');
  // both read free, both post: exactly one wins, the same one for both
  pr = fresh(); const order: string[] = [];
  const one = mk(pr, 'lenovo'), two = mk(pr, 'alienware'); let reads = 0;
  for (const e of [one, two]) { const l = e.list; e.list = async (...a) => { const r = await l(...a); if (++reads <= 2) await Promise.resolve(); return r; }; }
  const [r1, r2] = await Promise.all([claim(one, id, sha), claim(two, id, sha)]); order.push(r1, r2);
  assert.deepEqual(order.slice().sort(), ['lost', 'won'], `exactly one winner: ${order}`);
  // API failures: list fails -> nothing posted; post fails -> error; re-read fails -> error but the claim stays and the next tick wins
  pr = fresh(); pr.failList = 1; assert.equal(await claim(mk(pr, 'alienware'), id, sha), 'error'); assert.equal(pr.cmts.length, 0, 'no list, no claim');
  pr = fresh(); pr.failPost = true; assert.equal(await claim(mk(pr, 'alienware'), id, sha), 'error'); assert.equal(pr.cmts.length, 0);
  pr = fresh(); pr.onPost = () => { pr.failList = 1; }; assert.equal(await claim(mk(pr, 'alienware'), id, sha), 'error'); assert.equal(pr.cmts.length, 1, 'claim posted, re-read failed');
  assert.equal(await claim(mk(pr, 'alienware'), id, sha), 'won', 'next tick: own claim found');
  assert.equal(await claim(mk(pr, 'lenovo'), id, sha), 'lost');
  // release then reclaim by the other host
  pr = fresh(); await claim(mk(pr, 'alienware'), id, sha);
  assert.equal(await release(mk(pr, 'alienware'), id), true);
  assert.equal(await claim(mk(pr, 'lenovo'), id, sha), 'won', 'released: the other host may claim');
  assert.equal(await claim(mk(pr, 'alienware'), id, sha), 'lost');
  pr.failPost = true; assert.equal(await release(mk(pr, 'lenovo'), id), false, 'release failure is reported');
  // an untrusted comment with a marker is not a claim
  pr = fresh(); pr.cmts.push(c(50, claimMarker(id, A, 'evil'), 'agent')); assert.equal(await claim(mk(pr, 'alienware'), id, sha), 'won');
  console.log('claims self-check ok');
}
if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  if (process.argv.includes('--self-check')) await selfCheck(); else console.log('usage: node tools/ci/claims.ts --self-check');
}

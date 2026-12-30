// Camera poses outside the clouding ring, and the repro.ts step "camera_away" {lot}. Used by save-matrix.ts and repro.ts.
//   node tools/harness/camera-pose.ts --self-check
// A re-cloud holds only with the camera outside ts3fixes' ring (lod 300 m * 1.415 + 32 = 456 m, docs/1007) from the lot.
export const CAM_FAR_M = 700, CAM_CLEAR_M = 600;
export type V3 = { x: number; y: number; z: number };
const MAP_M = 2048;
// Eye and target close together, CAM_FAR_M from the lot centre, toward the middle of the map first.
export function farPoses(c: V3): { pos: V3; target: V3 }[] {
  const base = Math.atan2(MAP_M / 2 - c.z, MAP_M / 2 - c.x);
  return [0, 45, -45, 90, -90, 135, -135, 180].map(deg => {
    const a = base + deg * Math.PI / 180, at = (m: number, up: number) => ({ x: c.x + Math.cos(a) * m, y: c.y + up, z: c.z + Math.sin(a) * m });
    return { pos: at(CAM_FAR_M, 80), target: at(CAM_FAR_M + 40, 0) };
  });
}
export function clearOfLot(c: V3, ...p: V3[]) { return p.every(v => Math.hypot(v.x - c.x, v.z - c.z) >= CAM_CLEAR_M); }

type Ag = (c: string, args?: object) => Promise<any>;
const spot = (v: any) => Number.isFinite(v?.x) && Number.isFinite(v?.z); // null would count as 0 in the distance
// "park": a second lot the same pose must also be clear of.
export async function cameraAway(args: { lot?: string; park?: string } | undefined, ag: Ag): Promise<{ ok: boolean; result?: unknown; error?: string }> {
  const hollow = (why: string) => ({ ok: false, error: `hollow repro: camera_away lot ${args?.lot}: ${why}` });
  const centres: V3[] = [];
  for (const id of args?.park === undefined ? [args?.lot] : [args.lot, args.park]) {
    let lot: string;
    try { lot = String(BigInt(id!)); } catch { return hollow('bad lot id'); }
    const on = await ag('lot_objects', { lot, samples: 0 }), at = on?.result?.lot?.centre; // read, never a jump onto the lot
    if (!on?.ok || !spot(at)) return hollow(`no lot centre for ${id} (${on?.error ?? 'none in the answer'})`);
    centres.push(at);
  }
  const c = centres[0];
  let seen = 'no pose inside the map';
  for (const p of farPoses(c)) {
    if (![p.pos, p.target].every(v => v.x >= 0 && v.x <= MAP_M && v.z >= 0 && v.z <= MAP_M)) continue;
    const r = await ag('camera', { pos: p.pos, target: p.target }), pos = r?.result?.pos, target = r?.result?.target;
    // the game may keep another pose than the one set: judge the read-back
    if (r?.ok && spot(pos) && spot(target) && centres.every(o => clearOfLot(o, pos, target))) return { ok: true, result: { lot: args!.lot, park: args!.park, pos, target } };
    seen = `camera not proven ${CAM_CLEAR_M} m away: ${JSON.stringify(r?.result ?? r?.error)?.slice(0, 200)}`;
  }
  return hollow(seen);
}

if (import.meta.main && process.argv[2] === '--self-check') {
  const assert = (await import('node:assert')).strict;
  const c = { x: 500, y: 10, z: 1500 };
  // fake game: lot_objects answers `centre`, camera keeps `keep(args)`
  const game = (centre: unknown, keep: (a: any) => unknown, sent: any[] = []): Ag => async (cmd, a: any) => {
    if (cmd === 'lot_objects') return { ok: true, result: { lot: { centre } } };
    sent.push(a); return { ok: true, result: keep(a) };
  };
  assert.ok(farPoses(c).every(p => clearOfLot(c, p.pos, p.target)));
  assert.equal((await cameraAway({ lot: '0x10' }, game(c, a => a))).ok, true, 'far enough');
  for (const [why, kept] of [['too near', { pos: c, target: c }], ['unknown', {}], ['NaN', { pos: { x: NaN, z: 0 }, target: { x: 0, z: 0 } }], ['null', { pos: { x: null, z: null }, target: { x: null, z: null } }]] as const)
    assert.match((await cameraAway({ lot: '0x10' }, game(c, () => kept))).error!, /^hollow repro: .*camera not proven/, why);
  assert.match((await cameraAway({ lot: '0x10' }, game(undefined, a => a))).error!, /^hollow repro: .*no lot centre/);
  const sent: any[] = [];
  assert.match((await cameraAway({ lot: '0x10' }, game({ x: 9000, y: 0, z: 9000 }, a => a, sent))).error!, /^hollow repro: .*no pose inside the map/);
  assert.equal(sent.length, 0);
  // a second lot: the pose taken is clear of both; one that the kept pose is near reads hollow
  const two = (park: V3, keep: (a: any) => unknown): Ag => async (cmd, a: any) => cmd === 'lot_objects' ? { ok: true, result: { lot: { centre: a.lot === '16' ? c : park } } } : { ok: true, result: keep(a) };
  const park = farPoses(c)[0].pos;
  const got: any = await cameraAway({ lot: '0x10', park: '0x20' }, two(park, a => a));
  assert.ok(got.ok && clearOfLot(park, got.result.pos, got.result.target) && clearOfLot(c, got.result.pos, got.result.target));
  assert.match((await cameraAway({ lot: '0x10', park: '0x20' }, two(park, () => ({ pos: park, target: park })))).error!, /camera not proven/);
  assert.match((await cameraAway({ lot: '{{b}}' }, game(c, a => a))).error!, /bad lot id/);
  console.log('self-check ok');
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Clouded objects keep stable ids, one central reattach list (docs/370 §65, switch kCloudedStableIds, default off; rules in
    // CloudedIdentityCore.cs). Ids come back by themselves through EA's stream create; this file
    //  - records every marked lot's object ids (CiMark) and checks them at each page-in and round trip (CiPageIn) and on the
    //    harness op "ids" / "idsrefs" (CiCheckOp);
    //  - is the one page-out entry for outside holders (CiRelease): every holder the reference walk names must be in the catalogue,
    //    kRelease holders are released to an id and reattached by id at page-in, an unknown holder refuses the page-out.
    // Household, selected and unknown-scope Sims: their holders are never released (IsPlayerDesc), so a lot they hold refuses.
    public static partial class Fixes
    {
        static bool CiOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedStableIds; }

        // ids per marked lot, kept for the process session like sCbMarkClasses (the reload after the mark reads them), cleared at
        // the next mark; bounded by one world's marked lots
        static readonly Dictionary<ulong, List<ulong>> sCiMark = new Dictionary<ulong, List<ulong>>();
        // released refs per lot until its page-in; bounded by the holders of paged-out lots
        // ids of each lot at its first page-in this process session: every later page-in, round trip and reload must equal them
        static readonly Dictionary<ulong, List<ulong>> sCiRef = new Dictionary<ulong, List<ulong>>();
        static readonly Dictionary<ulong, List<CloudedIdentityCore.Ref>> sCiOut = new Dictionary<ulong, List<CloudedIdentityCore.Ref>>();
        static int sCiChecks, sCiEqual, sCiDiffer, sCiAttached, sCiDangling, sCiRefused;
        static int sCiVehBase = -1;   // preferred-vehicle ids naming no object at the first "idsrefs" (vanilla: the mark game, all lots in)

        // docs/389 S3 row 22: the same ids as a set, for the per-destroy test (List.Contains walked up to 2943 ids per destroy)
        static readonly Dictionary<ulong, Dictionary<ulong, bool>> sCiMarkSet = new Dictionary<ulong, Dictionary<ulong, bool>>();
        static void CiMarkClear() { sCiMark.Clear(); sCiMarkSet.Clear(); sCbStations.Clear(); sCbStationLate.Clear(); sCiRef.Clear(); sCiRefCls.Clear(); sCiUrns.Clear(); sCiHeld.Clear(); sCiChecks = sCiEqual = sCiDiffer = sCiAttached = sCiDangling = sCiRefused = 0; sCiVehBase = -1; CiEpReset(); }

        // §170: id in the lot's mark; no mark ids (identity off or not marked) = true, so origin rules keep nothing (fail-closed)
        static bool CiInMark(ulong lot, ulong v)
        {
            Dictionary<ulong, bool> set;
            return !sCiMarkSet.TryGetValue(lot, out set) || set.ContainsKey(v);
        }

        static void CiMark(ulong lot, List<ulong> ids)
        {
            if (!CiOn() || ids == null) return;
            sCiMark[lot] = new List<ulong>(ids);
            Dictionary<ulong, bool> set = new Dictionary<ulong, bool>(); foreach (ulong v in ids) set[v] = true; sCiMarkSet[lot] = set;
            CbDiag("clouded-ids: mark lot=0x" + lot.ToString("X16") + " ids=" + ids.Count + " hash=0x" + CloudedIdentityCore.IdHash(ids).ToString("X8"));
        }

        // docs/370 §102 diag: a world-file-id object (in its lot's mark) that goes through GameObject.Destroy names its lot, class and
        // callers; non-plant ones logged (max 64, watch ids always), plant disposes counted, total in the check line's summary. No line for a mark id gone after a reload = EA's native load dropped it (no script destroy).
        static int sCiMarkGone, sCiMarkPlants, sCiMarkLogged, sCiMarkSummed;
        // shortcut: hardcoded watch ids of the bp-publicroom repro (TreeBamboo, TreePlumbPurple), always logged; drop with the diag
        static bool CiTreeWatchId(ulong id) { return id == 0x2859003729D21E80UL || id == 0x285900372A34AA10UL; }

        // docs/370 s118: one watched tree's state: position, InWorld, parent, the lot its floor lies on (as EA's CleanupObjectsNotOnLot
        // decides: World.GetLotLocation of PositionOnFloor) and LotCurrent
        static string CiTreeState(GameObject g, ulong id)
        {
            if (g == null) return "id=0x" + id.ToString("X16") + " object=none";
            try
            {
                Vector3 pos = g.Position, floor = g.PositionOnFloor;
                string fl = "none";
                if (floor != Vector3.OutOfWorld && floor != Vector3.Empty) { LotLocation loc = LotLocation.Invalid; fl = "0x" + World.GetLotLocation(floor, ref loc).ToString("X16"); }
                else fl = floor == Vector3.OutOfWorld ? "oow" : "empty";
                string par = "none";
                if (g.Parent != null) { GameObject pg = g.Parent as GameObject; par = pg != null ? "0x" + pg.ObjectId.Value.ToString("X16") : "other"; }
                return "id=0x" + id.ToString("X16") + " class=" + g.GetType().Name + " pos=" + pos.x.ToString("F1") + "," + pos.y.ToString("F1") + "," + pos.z.ToString("F1")
                    + " inworld=" + g.InWorld + " destroyed=" + g.HasBeenDestroyed + " parent=" + par + " floorlot=" + fl
                    + " lotcurrent=" + (g.LotCurrent != null ? "0x" + g.LotCurrent.LotId.ToString("X16") : "none");
            }
            catch (Exception x) { return "id=0x" + id.ToString("X16") + " state threw " + x.GetType().Name; }
        }

        // both watch trees once, at a phase (save, world-start end): "cloudedborn: treewatch <phase> ..."
        static void CiTreeWatchLog(string phase)
        {
            try
            {
                foreach (ulong id in new ulong[] { 0x2859003729D21E80UL, 0x285900372A34AA10UL })
                    CbDiag("cloudedborn: treewatch " + phase + " " + CiTreeState(GameObject.GetObject<GameObject>(new ObjectGuid(id)), id));
            }
            catch (Exception) { }
        }

        static void CiMarkDestroy(GameObject o, ulong id)
        {
            if (id != 0 && CiTreeWatchId(id))   // every destroy of a watched tree, whatever its lot or the mark (arm A has no mark)
            {
                try { CbDiag("cloudedborn: treewatch destroy " + CiTreeState(o, id) + " by " + Callers()); } catch (Exception) { }
            }
            if (id == 0 || sCiMark.Count == 0 || !CiOn()) return;
            try
            {
                Lot lot = o.LotCurrent; Dictionary<ulong, bool> ids;
                if (lot == null || !sCiMarkSet.TryGetValue(lot.LotId, out ids) || !ids.ContainsKey(id)) return;
                sCiMarkGone++;
                string by = Callers();
                bool watch = CiTreeWatchId(id);
                int act = CloudedIdentityCore.DestroyLog(watch, by.Contains("Plant.Dispose"), sCiMarkLogged, 64);
                if (act == CloudedIdentityCore.kDestroyPlant) { sCiMarkPlants++; return; }   // harvested-plant disposes are counted only
                if (act == CloudedIdentityCore.kDestroyNone) return;
                sCiMarkLogged++;
                CbDiag("clouded-ids: mark-destroy lot=0x" + lot.LotId.ToString("X16") + " id=0x" + id.ToString("X16") + " class=" + o.GetType().Name + " n=" + sCiMarkGone + " by " + by);
            }
            catch (Exception) { }
        }

        // §102 diag: gone ids that are still live objects (moved off the lot, e.g. a resident car driven away) as " alive <id>@<lot|none>"; max 4
        static readonly CloudedIdentityCore.Where sCiWhere = delegate(ulong v)
        {
            GameObject g = GameObject.GetObject<GameObject>(new ObjectGuid(v));
            if (g == null || g.HasBeenDestroyed) return null;
            return g.LotCurrent != null ? g.LotCurrent.LotId.ToString("X16") : "none";
        };
        static string CiAliveGone(List<ulong> want, List<ulong> ids)
        {
            return CloudedIdentityCore.AliveGone(want, ids, sCiWhere) + CiNewClasses(want, ids);
        }
        // §170 diag: class of each new id (max 8) on the differs / churn lines, " new-classes=Gem,none"
        static string CiNewClasses(List<ulong> want, List<ulong> ids)
        {
            Dictionary<ulong, bool> had = new Dictionary<ulong, bool>();
            foreach (ulong v in want) had[v] = true;
            List<string> r = new List<string>();
            foreach (ulong v in ids)
            {
                if (had.ContainsKey(v)) continue;
                if (r.Count == 8) { r.Add("..."); break; }
                GameObject g = GameObject.GetObject<GameObject>(new ObjectGuid(v));
                r.Add(g == null ? "none" : g.GetType().Name);
            }
            return r.Count == 0 ? "" : " new-classes=" + string.Join(",", r.ToArray());
        }

        // after a page-in's check (when = pagein) or in the round trip: ids against the mark, then the released holders back
        static void CiPageIn(Lot lot, ulong id, List<ulong> ids, List<string> classes, string when)
        {
            if (!CiOn()) { RsfPageIn(id, true); return; }
            if (ids != null && CiCompare(id, ids, classes, when)) sCiChecks++;
            CiResPageIn(id);   // §58.8: our ids leave the native set, collision pairs remap the released refs first
            RsfPageIn(id, true);
            CiReattach(id);
        }

        // a paged lot is in (page-in rc 0 or -21) whatever its check says: what the page-out released goes back. Once per release: an
        // attached ref leaves its list. rc = the page-in's answer; after a failed one only what is live gets its reference back
        static void CiLotIn(ulong id, int rc)
        {
            if (CloudedIdentityCore.LotIn(rc)) { CiResPageIn(id); RsfPageIn(id, false); }   // collision pairs remap the released refs first, as CiPageIn
            try { CiReattach(id); }
            catch (Exception x) { DiagLine("clouded-ids: FAIL reattach lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
        }

        // a page-out op ended or stepped: released refs of a lot that did not go out (refused, aborted, damaged, threw) go back
        static void CiOutEnd(ulong id)
        {
            if (RcSlicing(id) || RcIsOut(id)) return;
            List<CloudedIdentityCore.Ref> refs;
            if (!CiUrnsHeld(id) && !(sCiOut.TryGetValue(id, out refs) && refs.Count > 0)) return;
            DiagLine("clouded-ids: page-out ended with the lot in lot=0x" + id.ToString("X16") + ", released refs go back");
            CiLotIn(id, -1);
        }

        // ---- docs/370 §65.8 managed half of the native id reserve ([Clouded] ReserveIds=1, native op 13 = hooks in): ids of born
        // and paged-out objects go into the native set so a script create never draws them; a collision at page-in anyway comes
        // back as old -> new pairs, which rewrite the released refs and held urns (Remap). Native absent or ReserveIds=0: no-op.
        static readonly Dictionary<ulong, List<ulong>> sCiRes = new Dictionary<ulong, List<ulong>>();   // ids we added, per lot out
        static int sCiResAdded, sCiResFull, sCiRemaps, sCiResLive = -1;

        static bool CiResOn()
        {
            if (!CiOn()) return false;
            if (sCiResLive < 0) { try { sCiResLive = CloudedIc.Reserve(13, 0, 0) == 1 ? 1 : 0; } catch (Exception) { sCiResLive = 0; } }
            return sCiResLive == 1;
        }

        // world load (born = the native born list is open) and quit: the native set starts empty; born lots' mark ids go in
        static void CiResWorld(bool born)
        {
            RsfWorld(born);
            sCiRes.Clear(); sCiTwinDropped.Clear(); sCiResLive = -1; sCiResAdded = sCiResFull = sCiRemaps = 0;
            if (!CiResOn()) return;
            try
            {
                CloudedIc.Reserve(0, 0, 0);
                if (!born) return;
                int n = CloudedIc.Count();
                for (int i = 0; i < n; i++) { ulong lot = CloudedIc.Id(i); List<ulong> ids; if (sCiMark.TryGetValue(lot, out ids)) CiResAdd(lot, ids); }
                CbDiag("clouded-ids: reserve world born=" + n + " ids=" + sCiResAdded + " full=" + sCiResFull);
            }
            catch (Exception x) { sCiResLive = 0; DiagLine("clouded-ids: reserve threw " + x.GetType().Name); }
        }

        // a lot's object ids into the native set (born at world load, re-cloud after its page is written)
        static void CiResAdd(ulong lot, List<ulong> ids)
        {
            if (ids == null || !CiResOn()) return;
            List<ulong> have;
            if (!sCiRes.TryGetValue(lot, out have)) sCiRes[lot] = have = new List<ulong>();
            foreach (ulong v in ids)
            {
                int r = CloudedIc.Reserve(1, Lo(v), Hi(v));
                if (r == 1) { have.Add(v); sCiResAdded++; }
                else if (r < 0) sCiResFull++;   // set full: the page-in remap is the backstop
            }
        }

        // docs/370 §211: after a page-in, before the check. A collision pair (old -> new) whose old id is still a live object of the
        // same class at the same spot on this lot: EA loaded that original before the page-in (France 0xB128002B8215A170 doors,
        // `before-objects before=4 kept=2`, `differs .. extra DoorDoubleFranceCellar`), so the layer copy is a twin and is destroyed.
        // Born lots without a household only (a household lot is never touched: the twin stays and the check reads differs).
        static readonly Dictionary<ulong, bool> sCiTwinDropped = new Dictionary<ulong, bool>();   // copies dropped, until CiResPageIn reads the pair
        static void CiDropCollisionTwins(Lot lot, ulong id, List<ObjectGuid> dropped)
        {
            if (!CiResOn() || lot == null || lot.Household != null) return;
            int n = 0, twins = 0;
            try { n = CloudedIc.Reserve(5, 0, 0); } catch (Exception) { return; }
            for (int k = 0; k < n; k++)
            {
                ulong o = CloudedIdentityCore.U64(CloudedIc.Reserve(6, (uint)k, 0), CloudedIc.Reserve(7, (uint)k, 0));
                ulong nu = CloudedIdentityCore.U64(CloudedIc.Reserve(8, (uint)k, 0), CloudedIc.Reserve(9, (uint)k, 0));
                GameObject og = GameObject.GetObject<GameObject>(new ObjectGuid(o)), ng = GameObject.GetObject<GameObject>(new ObjectGuid(nu));
                if (ng == null || ng.HasBeenDestroyed || ng.LotCurrent != lot) continue;
                bool alive = og != null && !og.HasBeenDestroyed;
                Vector3 op = alive ? og.Position : Vector3.Empty, np = ng.Position;
                if (!CloudedIdentityCore.CollisionTwin(alive, alive && og.LotCurrent == lot, alive ? og.GetType().FullName : null, ng.GetType().FullName,
                    new float[] { op.x, op.y, op.z }, new float[] { np.x, np.y, np.z }, ng.ActorsUsingMe != null && ng.ActorsUsingMe.Count > 0)) continue;
                try { CbDestroyGated(ng); } catch (Exception) { continue; }
                sCiTwinDropped[nu] = true; dropped.Add(ng.ObjectId); twins++;
                CbDiag("clouded-ids: collision twin lot=0x" + id.ToString("X16") + " kept=0x" + o.ToString("X16") + " dropped=0x" + nu.ToString("X16") + " class " + ng.GetType().Name);
            }
        }

        // page-in: the lot's ids leave the set; every native pair (any lot: ids are unique) rewrites released refs and held urns
        static void CiResPageIn(ulong lot)
        {
            if (!CiResOn()) return;
            try
            {
                List<ulong> have;
                if (sCiRes.TryGetValue(lot, out have)) { foreach (ulong v in have) CloudedIc.Reserve(2, Lo(v), Hi(v)); sCiRes.Remove(lot); }
                int n = CloudedIc.Reserve(5, 0, 0);
                for (int k = 0; k < n; k++)
                {
                    ulong o = CloudedIdentityCore.U64(CloudedIc.Reserve(6, (uint)k, 0), CloudedIc.Reserve(7, (uint)k, 0));
                    ulong nu = CloudedIdentityCore.U64(CloudedIc.Reserve(8, (uint)k, 0), CloudedIc.Reserve(9, (uint)k, 0));
                    if (sCiTwinDropped.Remove(nu)) continue;   // §211: the copy was dropped, the holders keep the original
                    RsfMove(o, nu);
                    int h = 0;
                    foreach (List<CloudedIdentityCore.Ref> refs in sCiOut.Values) h += CloudedIdentityCore.Remap(refs, o, nu);
                    foreach (List<CiUrn> urns in sCiUrns.Values) foreach (CiUrn e in urns) if (e.UrnId == o) { e.UrnId = nu; h++; }
                    sCiRemaps++;
                    CbDiag(CloudedIdentityCore.RemapLine(o, nu, h));
                }
                if (n > 0) CloudedIc.Reserve(10, 0, 0);
            }
            catch (Exception x) { DiagLine("clouded-ids: reserve page-in threw " + x.GetType().Name); }
        }

        // true when the lot has a reference. With a first-page-in reference: exact. Else against the mark game (world-file ids
        // kept; EA's per-load script creates count as remade), then this page-in becomes the reference.
        static bool CiCompare(ulong id, List<ulong> ids, List<string> classes, string when)
        {
            List<ulong> want; List<string> markCls;
            if (sCiRef.TryGetValue(id, out want))
            {
                string d = CloudedIdentityCore.IdDiff(want, ids, 4);
                if (d.Length == 0) sCiEqual++;
                else if (when == "op" && CiOpChurn(id, want, ids, classes, d)) sCiEqual++;   // live play since the first page-in, no id changed
                else if (when == "op" && CiEpExempt(id, want, ids)) sCiEqual++;   // EA's new-game venue rebuild (B4 target), not clouding
                else { sCiDiffer++; CbDiag("clouded-ids: differs lot=0x" + id.ToString("X16") + " when=" + when + " " + d + CiAliveGone(want, ids)); }
                return true;
            }
            sCiMark.TryGetValue(id, out want); sCbMarkClasses.TryGetValue(id, out markCls);
            if (!CloudedIdentityCore.PairReady(want, markCls, ids, classes)) return false;
            int kept, remade; List<string> rc = new List<string>();
            List<ulong> pw = want, pi = ids; List<string> pwc = markCls, pic = classes;
            List<ulong> sDrop = new List<ulong>(), sNew = CbStationsNow(id, want, ids, sDrop);   // §165 E: EA's station assembly
            if (sNew != null && sNew.Count > 0) { CloudedEpCensusCore.Without(want, markCls, sDrop, out pw, out pwc); CloudedEpCensusCore.Without(ids, classes, sNew, out pi, out pic); }
            int un = CloudedIdentityCore.Pair(pw, pwc, pi, pic, out kept, out remade, rc);
            if (sNew != null && sNew.Count > 0) { remade += sNew.Count; rc.Add("station-pieces"); }
            if (un == 0) sCiEqual++; else sCiDiffer++;
            CbDiag("clouded-ids: first lot=0x" + id.ToString("X16") + " when=" + when + " kept=" + kept + " remade=" + remade + " unpaired=" + un + (rc.Count > 0 ? " remade-classes " + string.Join(",", rc.ToArray()) : ""));
            sCiRef[id] = new List<ulong>(ids);
            sCiRefCls[id] = classes == null ? null : new List<string>(classes);
            return true;
        }

        // B4 targets of this load's "ep venue placement" (CbEpVenues) with their type before EA ran: {commercial 0/1, subtype}
        static Dictionary<ulong, int[]> sCiEpBefore = new Dictionary<ulong, int[]>();
        static int[] sCiEpSubs = new int[0];
        static bool sCiEpNew;
        static int[] sCiEpAlways = new int[0];
        // world quit: the next load records its own targets (a save load after a new game must not inherit them)
        static void CiEpReset() { sCiEpBefore = new Dictionary<ulong, int[]>(); sCiEpSubs = new int[0]; sCiEpAlways = new int[0]; sCiEpNew = false; }
        static void CiEpTargets(List<ulong> targets, int[] venueSubs, bool newGame, int[] alwaysMissing)
        {
            sCiEpAlways = alwaysMissing ?? new int[0];
            Dictionary<ulong, int[]> b = new Dictionary<ulong, int[]>();
            foreach (ulong id in targets)
            {
                Lot l = LotManager.GetLot(id);
                if (l != null) b[id] = new int[] { l.LotType == LotType.Commercial ? 1 : 0, (int)l.CommercialLotSubType };
            }
            sCiEpBefore = b; sCiEpSubs = venueSubs; sCiEpNew = newGame;
        }
        static bool CiEpExempt(ulong id, List<ulong> want, List<ulong> ids)
        {
            int[] before;
            Lot l = LotManager.GetLot(id);
            bool target = sCiEpBefore.TryGetValue(id, out before) && l != null;
            // new game as EA's own gate saw it at B4 (CloudedIdentityCore.EpVenueNewGame): PlayFlowState.Shutdown sets IsNewGame=false before the op runs
            if (!target || !CloudedIdentityCore.EpVenueExempt(true, CloudedIdentityCore.EpVenueNewGame(sCiEpNew, Sims3.Gameplay.GameStates.IsNewGame), before[0] == 1, before[1],
                l.LotType == LotType.Commercial, (int)l.CommercialLotSubType, sCiEpSubs, sCiEpAlways, CloudedIdentityCore.AllGone(want, ids))) return false;
            string[] g = CloudedIdentityCore.IdDiff(want, ids, 0).Split(' ');   // "gone N new M"
            CbDiag("ids: ep-venue exempt lot=0x" + id.ToString("X16") + " gone=" + g[1] + " new=" + g[3]);
            return true;
        }

        // harness op only (CloudedIdentityCore.OpRemakes): true = the lot's differences since its first page-in are play (moved,
        // made, died), no remake; logged with the new objects' classes. A page-in / round trip compare stays exact.
        static readonly Dictionary<ulong, List<string>> sCiRefCls = new Dictionary<ulong, List<string>>();
        static bool CiOpChurn(ulong id, List<ulong> want, List<ulong> ids, List<string> classes, string d)
        {
            List<string> wc; sCiRefCls.TryGetValue(id, out wc);
            int moved, made, died;
            if (CloudedIdentityCore.OpRemakes(want, wc, ids, classes, sCiWhere, out moved, out made, out died) > 0) return false;
            Dictionary<ulong, bool> ws = new Dictionary<ulong, bool>(); foreach (ulong v in want) ws[v] = true;
            List<string> nc = new List<string>();
            for (int j = 0; j < ids.Count && nc.Count < 4; j++) if (!ws.ContainsKey(ids[j]) && classes != null && j < classes.Count) nc.Add(classes[j]);
            CbDiag("clouded-ids: churn lot=0x" + id.ToString("X16") + " when=op moved=" + moved + " made=" + made + " died=" + died + " " + d + CiAliveGone(want, ids)
                + (nc.Count > 0 ? " new-classes " + string.Join(",", nc.ToArray()) : ""));
            return true;
        }

        // ---- page-out entry (called by every page-out path before its objects go; recloud at the merge) ----
        // walkHits: "Type.member" of every outside reference to an object of the lot (the recloud Dangling walk). Returns null
        // when the lot may go (kRelease holders now hold ids), else the refusal; nothing is released on a refusal.
        public static string CiRelease(Lot lot, List<string> walkHits)
        {
            if (!CiOn()) return null;   // off: the page-out keeps its own checks, nothing changes
            if (lot == null) return "no lot";
            List<string> unknown = new List<string>();
            string why = CloudedIdentityCore.Refuse(walkHits, CiLiveCustom(), unknown);
            List<CloudedIdentityCore.Ref> refs = new List<CloudedIdentityCore.Ref>();
            List<Career> careers = new List<Career>();
            if (why == null) why = CiCareersOf(lot, refs, careers);
            List<CiUrn> urns = new List<CiUrn>();
            if (why == null) why = CiUrnsOf(lot, urns);
            if (why != null)
            {
                sCiRefused++;
                CbDiag("clouded-ids: refused lot=0x" + lot.LotId.ToString("X16") + " " + why + (unknown.Count > 1 ? " (+" + (unknown.Count - 1) + " more)" : ""));
                return why;
            }
            // only now, all-or-nothing: drop the direct references, EA's id field stays (the field write skips the setter)
            foreach (Career c in careers) sCiCareerLoc.SetValue(c, null);
            CiUrnsRelease(lot.LotId, urns);
            List<CloudedIdentityCore.Ref> have;
            if (!sCiOut.TryGetValue(lot.LotId, out have)) sCiOut[lot.LotId] = have = new List<CloudedIdentityCore.Ref>();
            have.AddRange(refs);
            CbDiag("clouded-ids: released lot=0x" + lot.LotId.ToString("X16") + " refs=" + refs.Count + " urns=" + urns.Count);
            return null;
        }

        // re-cloud page-out gate (docs/370 §65.1): walk every description for outside references to the lot's objects, then
        // CiRelease. Null = go (released refs reattach at this lot's page-in); else the refusal. Off: null, no walk.
        static string CiOutGate(Lot lot, CiWalk w)
        {
            if (!CiOn()) return null;
            if (w == null) { w = new CiWalk(lot); w.Step(long.MaxValue); }   // no sliced walk: the whole walk in this step
            else if (w.Refuse == null) CiLate(lot, w);
            string refuse = w.Refuse;
            List<string> hits = w.Hits;
            if (refuse != null) { sCiRefused++; CbDiag("clouded-ids: refused lot=0x" + lot.LotId.ToString("X16") + " " + refuse); return refuse; }
            string st = CiStaticScan(lot, null);
            if (st != null) { sCiRefused++; CbDiag("clouded-ids: refused lot=0x" + lot.LotId.ToString("X16") + " " + st); return st; }
            return CiRelease(lot, hits);
        }

        // ---- static holders (docs/370 §65.11): the description walk has no static roots, and a static that EA's teardown clears
        // (instance registries) is no holder, so statics are checked after the drop: every static field that can hold a game
        // object (the object, an array or a collection of them, one level) is read; one still holding a destroyed object of the page
        // logs "clouded-ids: static dangling Type.field" (logForbid) and is pinned: from then on a lot with a live object in that
        // field refuses before its page-out (fail-closed). Shortcut: one collection level, 5,000 items a field; deeper statics
        // (a static object's own fields) are not read, upgrade when a run names one.
        static readonly RecloudCore.FieldScan sCiStaticScan = new RecloudCore.FieldScan();
        static readonly Dictionary<string, bool> sCiStaticPinned = new Dictionary<string, bool>();
        static int sCiStaticDangling;

        static bool CiObjType(Type t)
        {
            if (t == typeof(object) || typeof(IGameObject).IsAssignableFrom(t)) return true;
            if (t.IsArray) return CiObjType(t.GetElementType());
            if (t.IsGenericType) foreach (Type a in t.GetGenericArguments()) if (a != typeof(object) && typeof(IGameObject).IsAssignableFrom(a)) return true;
            return false;
        }

        // pinned only (dropped == null): first pinned field holding a live object of the lot = the refusal. After the drop
        // (dropped = the page's ids): every field holding a destroyed object of the page is logged and pinned. Null = clean.
        static string CiStaticScan(Lot lot, Dictionary<ulong, bool> dropped)
        {
            CiFlushScan();   // a deferred scan of an earlier drop ends first (its pins count for this gate)
            if (dropped == null && sCiStaticPinned.Count == 0) return null;
            string first = null;
            foreach (FieldInfo f in CiStaticFieldList())
            {
                string h = CiStaticField(f, lot, dropped);
                if (h == null) continue;
                if (dropped == null) return h;
                if (first == null) first = h;
            }
            return first;
        }

        static List<FieldInfo> CiStaticFieldList()
        {
            List<Assembly> asms = new List<Assembly>();
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (Array.IndexOf(kRcGameplay, a.GetName().Name) >= 0) asms.Add(a);
            return sCiStaticScan.Get(asms.ToArray(), delegate(FieldInfo x) { return !x.FieldType.IsValueType && CiObjType(x.FieldType); });
        }

        // one field: before the drop (dropped == null) "static holder pinned: key" for a pinned field holding a live object of the lot;
        // after it the key of a field holding a destroyed object of the page (logged, pinned). Null = clean. No state across fields.
        static string CiStaticField(FieldInfo f, Lot lot, Dictionary<ulong, bool> dropped)
        {
            string key = f.DeclaringType.FullName + "." + f.Name;
            if (dropped == null && !sCiStaticPinned.ContainsKey(key)) return null;
            object v = null;
            try { v = f.GetValue(null); } catch (Exception) { }
            if (v == null) return null;
            List<object> items = new List<object>();
            if (v is GameObject) items.Add(v);
            else if (v is System.Collections.IDictionary) { foreach (System.Collections.DictionaryEntry e in (System.Collections.IDictionary)v) { items.Add(e.Key); items.Add(e.Value); if (items.Count > 5000) break; } }
            else if (v is System.Collections.IEnumerable && !(v is string)) { foreach (object o in (System.Collections.IEnumerable)v) { items.Add(o); if (items.Count > 5000) break; } }
            foreach (object o in items)
            {
                GameObject g = o as GameObject;
                if (g == null || g is Lot || g is Sim) continue;
                bool hit;
                try { hit = dropped == null ? !g.HasBeenDestroyed && g.LotCurrent == lot : g.HasBeenDestroyed && dropped.ContainsKey(g.ObjectId.Value); }
                catch (Exception) { hit = dropped == null; }   // unreadable: refuse before, never claim dangling after
                if (!hit) continue;
                if (dropped == null) return "static holder pinned: " + key;
                if (!sCiStaticPinned.ContainsKey(key)) { sCiStaticPinned[key] = true; sCiStaticDangling++; }
                DiagLine("clouded-ids: static dangling " + key + " lot=0x" + lot.LotId.ToString("X16") + " (pinned from now)");
                return key;
            }
            return null;
        }

        // triage 1209 (spawngate max-tick-ms 173.8, inferred RcSliceEnd): after a SLICED drop the after-drop scan (result ignored: it only
        // logs and pins) resumes in 10 ms steps (CiStaticStep, from CbStep) instead of one call inside the end tick. A pin is set by the
        // time the next page-out gate runs: CiStaticScan finishes a pending scan first. Same fields, same order, same pins as one call.
        sealed class CiScanJob { public Lot Lot; public Dictionary<ulong, bool> Dropped; public List<FieldInfo> Fields; public int Next, Ticks, Dangling0; public long BusyUs, MaxTickUs, T0; }
        static CiScanJob sCiScan;

        // after the re-cloud drop (RcOut): statics still holding destroyed page objects
        static void CiStaticAfterDrop(Lot lot, List<ulong> vector, bool defer)
        {
            if (!CiOn() || lot == null || vector == null) return;
            CiFlushScan();
            Dictionary<ulong, bool> d = new Dictionary<ulong, bool>();
            foreach (ulong v in vector) d[v] = true;
            try
            {
                if (!defer) { CiStaticScan(lot, d); return; }
                CiScanJob j = new CiScanJob();
                j.Lot = lot; j.Dropped = d; j.Fields = CiStaticFieldList(); j.T0 = CbNowUs(); j.Dangling0 = sCiStaticDangling;
                sCiScan = j;
            }
            catch (Exception x) { sCiScan = null; DiagLine("clouded-ids: static scan threw " + x.GetType().Name); }
        }

        // one 10 ms step of the deferred scan (CbStep, unpaused and not saving); true = work left
        static bool CiStaticStep() { return CiStaticStep(RecloudCore.kSliceBudgetUs); }
        static bool CiStaticStep(long budgetUs)
        {
            CiScanJob j = sCiScan;
            if (j == null) return false;
            long t0 = CbNowUs();
            try
            {
                j.Next = RecloudCore.ScanSlice(j.Fields.Count, j.Next, budgetUs, CbNowUs, delegate(int i) { CiStaticField(j.Fields[i], j.Lot, j.Dropped); });
            }
            catch (Exception x) { j.Next = j.Fields.Count; DiagLine("clouded-ids: static scan threw " + x.GetType().Name); }
            long us = CbNowUs() - t0;
            j.Ticks++; j.BusyUs += us; if (us > j.MaxTickUs) j.MaxTickUs = us;
            if (j.Next < j.Fields.Count) return true;
            sCiScan = null;
            DiagLine(RecloudCore.StaticScanLine(j.Lot.LotId, j.Fields.Count, j.Ticks, (CbNowUs() - j.T0) / 1000.0, j.BusyUs / 1000.0, j.MaxTickUs / 1000.0, sCiStaticDangling - j.Dangling0));
            return false;
        }

        // the rest of a deferred scan at once (a gate or the next drop needs its pins; world reset drops it with CiStaticWorldReset)
        static void CiFlushScan() { while (sCiScan != null) if (!CiStaticStep(long.MaxValue)) break; }

        // "Type.field" of every reference from a description (depth 4, BCL collections keep their holder's key) to a non-Sim
        // object on the lot or to a CareerLocation of one. A household / selected / unknown-scope description holding one refuses
        // (household untouched); past the node cap refuses (incomplete = never a silent accept).
        // docs/12391: resumable (RecloudCore.RootWalk, one root per description). Only the keys are kept: CiRelease reads the
        // careers and urns it writes again at the commit, so a slice never leaves a stale object to write to.
        sealed class CiWalk
        {
            public readonly List<string> Hits = new List<string>();
            public string Refuse;
            public long Gen, Sims;   // the change stamps at the start (CiWalkStale)
            Dictionary<object, bool> seen = new Dictionary<object, bool>(new RcByRef());
            // byte stamp (RecloudCore.StampChanged), only with a stamp switch: every dequeued entry, the hashed ones with their
            // {size, hash, status} at the end of the step that read them (no sim runs inside a step)
            public readonly bool Stamped;
            public long RecordUs;
            readonly List<object[]> all, hashed;
            readonly Dictionary<ulong, bool> seeded;
            readonly List<int> size, status; readonly List<long> hash;
            Dictionary<object, object[]> at;   // re-walk only: object -> the entry that claimed it
            int done_;                         // hashed entries that have a record
            readonly List<object> kids = new List<object>();
            readonly Lot lot;
            readonly IEnumerator<bool> it;
            readonly Dictionary<ulong, bool> keep;   // RkKeptRef reads a static: another op between two slices must not change it
            int nodes, steps; long reads, us, maxUs;

            public CiWalk(Lot l) : this(l, false) { }

            // recheck: only the descriptions that can have gained a reference while the sliced walk ran (RecloudCore.Recheck)
            public CiWalk(Lot l, bool recheck)
            {
                lot = l; keep = sRkKeep;
                Stamped = !recheck && (kStampOn());
                if (Stamped) { all = new List<object[]>(); hashed = new List<object[]>(); seeded = new Dictionary<ulong, bool>(); size = new List<int>(); status = new List<int>(); hash = new List<long>(); }
                List<object[]> seeds = new List<object[]>();
                foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
                    if (d != null && (!recheck || RecloudCore.Recheck(CiPlayer(d), d.CreatedSim != null))) seeds.Add(new object[] { d, 0, "SimDescription", CiPlayer(d) });
                if (Stamped)
                {
                    foreach (object[] e in seeds) seeded[((SimDescription)e[0]).SimDescriptionId] = (bool)e[3];
                    seeds = PlayerFirst(seeds);   // an NPC root must not claim what a household root reaches
                }
                it = RecloudCore.RootWalk<object[]>(seeds, Node);
            }

            // the re-walk of the changed entries, on the first walk's seen set
            CiWalk(CiWalk first, List<object[]> roots)
            {
                lot = first.lot; keep = first.keep; seen = first.seen;
                at = new Dictionary<object, object[]>(new RcByRef());
                foreach (object[] e in first.all) at[e[0]] = e;
                it = RecloudCore.RootWalk<object[]>(PlayerFirst(roots), Node);
            }

            static bool kStampOn() { return Instantiator.kCloudedRecloudStampShadow || Instantiator.kCloudedRecloudStampDecide; }

            static List<object[]> PlayerFirst(List<object[]> l)
            {
                List<object[]> r = new List<object[]>(l.Count), npc = new List<object[]>();
                foreach (object[] e in l) ((bool)e[3] ? r : npc).Add(e);
                r.AddRange(npc);
                return r;
            }

            static void Hash(List<object[]> es, int from, out int[] sz, out long[] h, out int[] st)
            {
                int n = es.Count - from;
                object[] o = new object[n];
                for (int i = 0; i < n; i++) o[i] = es[from + i][0];
                sz = new int[n]; h = new long[n]; st = new int[n];
                if (n > 0 && CloudedIc.RecHash(o, new int[n], h, st, sz, new int[n], 0, n, 1) != 0)
                    for (int i = 0; i < n; i++) st[i] = -1;   // no native, or an odd class: unreadable
            }

            void Record()
            {
                if (!Stamped) return;
                long t0 = CbNowUs();
                int[] sz, st; long[] h;
                Hash(hashed, done_, out sz, out h, out st);
                size.AddRange(sz); hash.AddRange(h); status.AddRange(st); done_ = hashed.Count;
                RecordUs += CbNowUs() - t0;
            }

            // At the commit: the re-walk (not yet stepped), or null = doubt
            public CiWalk Again(out string doubt, out int nodeCount, out int changedCount)
            {
                nodeCount = hashed.Count; changedCount = 0;
                foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
                {
                    if (d == null) continue;
                    doubt = RecloudCore.StampSeedDoubt(seeded, d.SimDescriptionId, CiPlayer(d), d.CreatedSim != null);
                    if (doubt != null) return null;
                }
                int[] sz, st; long[] h;
                Hash(hashed, 0, out sz, out h, out st);
                List<int> changed = RecloudCore.StampChanged(size.ToArray(), hash.ToArray(), status.ToArray(), sz, h, st, out doubt);
                if (changed == null) return null;
                changedCount = changed.Count;
                List<object[]> roots = new List<object[]>(changed.Count);
                foreach (int i in changed) roots.Add(hashed[i]);
                return new CiWalk(this, roots);
            }

            // true = done (hits or a refusal); a throw refuses
            public bool Step(long untilUs)
            {
                long t0 = CbNowUs(); bool done = true;
                Dictionary<ulong, bool> was = sRkKeep; sRkKeep = keep;
                sCiAt = at;
                try { done = RecloudCore.WalkStep(it, untilUs, CbNowUs); Record(); }
                catch (Exception x) { Refuse = "reference walk threw " + x.GetType().Name + " (unknown scope)"; }
                finally
                {
                    sRkKeep = was;
                    sCiAt = null;
                    long u = CbNowUs() - t0; us += u; steps++; if (u > maxUs) maxUs = u;
                }
                if (done) { CiCost("ciwalk", lot, nodes, reads, us); DiagLine("clouded-ids: walk lot=0x" + lot.LotId.ToString("X16") + " steps=" + steps + " max-step-ms=" + (maxUs / 1000.0).ToString("F1")); }
                return done;
            }

            bool Node(object[] e, Queue<object[]> q)
            {
                if (++nodes > 200000) { Refuse = "reference walk incomplete (node cap)"; return false; }
                object o = e[0]; int depth = (int)e[1]; string via = (string)e[2]; bool player = (bool)e[3];
                if (Stamped) all.Add(e);
                if (depth >= 4 || RecloudCore.Leaf(o)) return true;
                if (Stamped) hashed.Add(e);
                if (o is Array) { if (!RecloudCore.Children(o, kids, 100000)) { Refuse = "reference walk incomplete (array)"; return false; } foreach (object v in kids) CiStep(lot, v, depth, via, player, Hits, seen, q, ref Refuse); }
                else
                {
                    CiWalkType wt = CiWalkTypeOf(o.GetType());
                    for (int k = 0; k < wt.Fields.Length; k++)
                    {
                        object v = null;
                        try { v = wt.Fields[k].GetValue(o); } catch (Exception) { }
                        reads++;
                        CiStep(lot, v, depth, wt.Bcl ? via : wt.Keys[k], player, Hits, seen, q, ref Refuse);
                    }
                }
                return Refuse == null;
            }
        }

        // which Sim descriptions exist (a birth, death or new NPC between two slices)
        static long CiSimStamp()
        {
            long n = 0, set = 0;
            foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
                if (d != null) { n++; unchecked { set += RecloudTriggerCore.Mix(4, (long)d.SimDescriptionId); } }
            return RecloudTriggerCore.Mix(n, set);
        }

        // docs/389 S3 row 14: per type once: the walked fields (RecloudCore.Fields minus those whose declared type only holds
        // leaves: delegates, Type / MemberInfo; CiStep returned on those at once), their "Type.field" keys (one concat per field
        // per node before) and the BCL verdict (a Namespace StartsWith per node before). Same order, same keys: same walk.
        sealed class CiWalkType { public FieldInfo[] Fields; public string[] Keys; public bool Bcl; }
        static readonly Dictionary<Type, CiWalkType> sCiWalkTypes = new Dictionary<Type, CiWalkType>();
        static CiWalkType CiWalkTypeOf(Type t)
        {
            CiWalkType w;
            if (sCiWalkTypes.TryGetValue(t, out w)) return w;
            List<FieldInfo> fs = new List<FieldInfo>();
            foreach (FieldInfo f in RecloudCore.Fields(t)) if (!CloudedIdentityCore.LeafOnlyField(f.FieldType)) fs.Add(f);
            w = new CiWalkType();
            w.Fields = fs.ToArray(); w.Keys = new string[w.Fields.Length];
            for (int k = 0; k < w.Fields.Length; k++) w.Keys[k] = w.Fields[k].DeclaringType.Name + "." + w.Fields[k].Name;
            w.Bcl = t.IsArray || t.Namespace != null && t.Namespace.StartsWith("System");
            sCiWalkTypes[t] = w;
            return w;
        }

        // docs/389 R2: light cost line, one per call, at most 200 per session (noisy numbers are fine)
        static int sCiCostLines;
        static void CiCost(string step, Lot lot, int n, long cmp, long us)
        {
            if (sCiCostLines >= 200) return;
            sCiCostLines++;
            DiagLine("clouded: cost " + step + " lot=0x" + (lot == null ? 0UL : lot.LotId).ToString("X16") + " n=" + n + " cmp=" + cmp + " icalls=0 us=" + us);
        }

        static Dictionary<object, object[]> sCiAt;

        static bool sRcStampOff;
        static int sRcStampDecided;

        // The commit's second walk. Shadow: the old late walk decides, the stamp runs beside it. Decide (shadow off): the changed
        // nodes' re-walk decides; doubt, and the 1st / 9th / 17th ... decided commit as a check, run the old walk. A miss
        // against the old walk turns the stamp off for the session.
        static void CiLate(Lot lot, CiWalk w)
        {
            CiWalk again = null; string doubt = null; int nodes = 0, changed = 0; long stampUs = 0, walkUs = 0;
            bool shadow = Instantiator.kCloudedRecloudStampShadow, old = true;
            if (w.Stamped && !sRcStampOff)
            {
                long t0 = CbNowUs();
                try
                {
                    again = w.Again(out doubt, out nodes, out changed);
                    if (again != null) again.Step(long.MaxValue);
                }
                catch (Exception x) { again = null; doubt = "threw " + x.GetType().Name; }
                stampUs = CbNowUs() - t0;
                old = again == null || shadow || !Instantiator.kCloudedRecloudStampDecide || sRcStampDecided++ % 8 == 0;
            }
            if (!old)
            {
                w.Refuse = again.Refuse;
                foreach (string k in again.Hits) if (!w.Hits.Contains(k)) w.Hits.Add(k);
            }
            else
            {
                // docs/12391: the sim ran between the slices; a reference gained after its visit is in no change stamp, so walk
                // those Sims again in this step. A new hit joins the old ones: CiRelease refuses it unless it is catalogued.
                long t1 = CbNowUs();
                CiWalk late = new CiWalk(lot, true); late.Step(long.MaxValue);
                walkUs = CbNowUs() - t1;
                if (again != null)
                {
                    int missed = late.Refuse != null && again.Refuse == null ? 1 : 0, extra = 0;
                    foreach (string k in late.Hits) if (!w.Hits.Contains(k) && !again.Hits.Contains(k)) missed++;
                    foreach (string k in again.Hits) if (!w.Hits.Contains(k) && !late.Hits.Contains(k)) extra++;
                    CbDiag("recloud-stamp: lot=0x" + lot.LotId.ToString("X16") + " result=ok nodes=" + nodes + " changed=" + changed
                        + " stamp-ms=" + (stampUs / 1000.0).ToString("F1") + " record-ms=" + (w.RecordUs / 1000.0).ToString("F1")
                        + " walk-ms=" + (walkUs / 1000.0).ToString("F1") + " missed=" + missed + " extra=" + extra);
                    if (missed > 0) { sRcStampOff = true; CbDiag("recloud-stamp: disagreement, old walk for the rest of the session"); }
                }
                w.Refuse = late.Refuse;
                foreach (string k in late.Hits) if (!w.Hits.Contains(k)) w.Hits.Add(k);
            }
            if (again == null && doubt != null)
                CbDiag("recloud-stamp: lot=0x" + lot.LotId.ToString("X16") + " result=doubt:" + doubt + " nodes=" + nodes + " stamp-ms=" + (stampUs / 1000.0).ToString("F1") + " walk-ms=" + (walkUs / 1000.0).ToString("F1"));
            else if (!old)
                CbDiag("recloud-stamp: lot=0x" + lot.LotId.ToString("X16") + " result=decided nodes=" + nodes + " changed=" + changed
                    + " stamp-ms=" + (stampUs / 1000.0).ToString("F1") + " record-ms=" + (w.RecordUs / 1000.0).ToString("F1"));
        }

        static void CiStep(Lot lot, object v, int depth, string key, bool player, List<string> hits, Dictionary<object, bool> seen, Queue<object[]> q, ref string refuse)
        {
            if (RecloudCore.Leaf(v) || refuse != null) return;
            bool on = false;
            GameObject g = v as GameObject;
            CareerLocation cl = v as CareerLocation;
            try
            {
                // a Lot is no page object (its LotCurrent is itself; page-out keeps it, as CiStaticScan skips it): an NPC's
                // SimDescription.mVirtualLotHome refused every apartment re-cloud as "unknown holder" (bp-publicroom c1205d3).
                // A household / unknown-scope description pointing at the lot still refuses (household untouched).
                if (g != null) on = CloudedIdentityCore.ObjOn(g is Sim, g is Lot, player, !(g is Sim) && g.HasBeenDestroyed, delegate { return g.LotCurrent == lot; });
                else if (cl != null) on = cl.Owner != null && cl.Owner.LotCurrent == lot;
            }
            catch (Exception) { on = true; key += " (threw)"; }   // unknown = treated as a holder: refuses unless catalogued
            if (on && RkKeptRef(g, cl)) on = false;   // docs/1003: a kept rabbit hole / door jig stays live, no page holder
            int step = CloudedIdentityCore.Step(on, player);
            if (step == CloudedIdentityCore.kStepRefuse) { refuse = "household or unknown Sim holds " + key; return; }
            if (step == CloudedIdentityCore.kStepHit) { if (!hits.Contains(key)) hits.Add(key); return; }
            if (g != null || v is Lot || v is SimDescription || v is Household) return;   // other roots walk themselves
            if (seen.ContainsKey(v))
            {
                object[] claim;   // stamp re-walk: a shallower or newly household path expands it again
                if (sCiAt == null || !sCiAt.TryGetValue(v, out claim) || !RecloudCore.StampExpand((int)claim[1], (bool)claim[3], depth + 1, player)) return;
            }
            // a dictionary bucket chain costs no depth (as RecloudCore.Enqueue). shortcut: one stack frame per chained slot, loop it if a chain ever runs to thousands
            object next = RecloudCore.ChainNext(v, seen);
            if (next != null) CiStep(lot, next, depth, key, player, hits, seen, q, ref refuse);
            if (!v.GetType().IsValueType) seen[v] = true;
            object[] entry = new object[] { v, depth + 1, key, player };
            if (sCiAt != null) sCiAt[v] = entry;
            q.Enqueue(entry);
        }

        static ICollection<string> CiLiveCustom()
        {
            // custom holders whose module is live in this build (the others arrive with their branches, docs/370 §65.4)
            List<string> l = new List<string>();
            l.Add("TombObject.replay");
            return l;
        }

        static readonly FieldInfo sCiCareerLoc = typeof(Career).GetField("mCareerLoc", BindingFlags.Instance | BindingFlags.NonPublic);
        const string kCiCareer = "Career.mCareerLoc";

        // descriptor Career.mCareerLoc: every job / school (current, retired, graduated) whose building is on the lot, a hidden combo
        // piece by its visible combo building (docs/370 §220.1). A player description or a live Sim holds the lot (refuse): household
        // untouched, and a live Sim may read CareerLoc on any frame.
        static Career[] CiJobs(CareerManager cm)
        {
            return new Career[] { cm.Occupation as Career, cm.School, cm.RetiredCareer as Career, cm.GraduatedSchool };
        }
        static ulong CiLotId(GameObject g) { Lot l = g == null ? null : g.LotCurrent; return l == null ? 0 : l.LotId; }
        static string CiCareersOf(Lot lot, List<CloudedIdentityCore.Ref> refs, List<Career> careers)
        {
            if (sCiCareerLoc == null) return "Career.mCareerLoc field not found";
            foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
            {
                if (d == null || d.CareerManager == null) continue;
                foreach (Career c in CiJobs(d.CareerManager))
                {
                    RabbitHole o = c == null || c.CareerLoc == null ? null : c.CareerLoc.Owner;
                    if (o == null) continue;
                    RabbitHole px = o.RabbitHoleProxy;
                    ulong site = CloudedIdentityCore.CareerSite(lot.LotId, CiLotId(o), o.ObjectId.Value, CiLotId(px), px == null ? 0 : px.ObjectId.Value);
                    if (site == 0) continue;
                    if (IsPlayerDesc(d)) return "household or unknown Sim works here";
                    if (d.CreatedSim != null) return "a live Sim works here";
                    refs.Add(new CloudedIdentityCore.Ref(kCiCareer, d.SimDescriptionId, site));
                    careers.Add(c);
                }
            }
            return null;
        }

        static void CiReattach(ulong lot)
        {
            CiUrnsReattach(lot);
            List<CloudedIdentityCore.Ref> refs;
            if (!sCiOut.TryGetValue(lot, out refs) || refs.Count == 0) return;
            List<CloudedIdentityCore.Ref> dangling = new List<CloudedIdentityCore.Ref>();
            int done = CloudedIdentityCore.Reattach(refs, id => GameObject.GetObject<GameObject>(new ObjectGuid(id)) != null, CiAttach, dangling);
            sCiAttached += done; sCiDangling += dangling.Count;
            foreach (CloudedIdentityCore.Ref r in dangling)
                CbDiag("clouded-ids: dangling lot=0x" + lot.ToString("X16") + " holder=" + r.Key + " desc=0x" + r.Holder.ToString("X16") + " id=0x" + r.Id.ToString("X16"));
            if (refs.Count == 0) sCiOut.Remove(lot);
            CbDiag("clouded-ids: reattached lot=0x" + lot.ToString("X16") + " refs=" + done + " dangling=" + dangling.Count + " left=" + refs.Count);
        }

        // the building's location for this career; a combo building's own pieces (re-made with it) hold their careers (docs/370 §220.1)
        static bool CiLoc(RabbitHole rh, ulong guid, out CareerLocation loc)
        {
            loc = null;
            if (rh.CareerLocations != null && rh.CareerLocations.TryGetValue(guid, out loc)) return true;
            ComboRabbitHole combo = rh as ComboRabbitHole;
            if (combo != null && combo.ContainedRabbitholes != null)
                foreach (RabbitHole p in combo.ContainedRabbitholes.Keys)
                    if (p != null && p.CareerLocations != null && p.CareerLocations.TryGetValue(guid, out loc)) return true;
            return false;
        }

        // the same binding EA's Career.OnLoadFixup makes from mCareerLocOwnerGuid: the building's location for this career, worker added
        static bool CiAttach(CloudedIdentityCore.Ref r)
        {
            if (r.Key != kCiCareer) return false;
            try
            {
                SimDescription d = SimDescription.Find(r.Holder);
                RabbitHole rh = GameObject.GetObject<RabbitHole>(new ObjectGuid(r.Id));
                if (d == null || d.CareerManager == null || rh == null) return false;
                foreach (Career c in CiJobs(d.CareerManager))
                {
                    CareerLocation loc;
                    if (c == null || c.CareerLoc != null || !CiLoc(rh, (ulong)c.Guid, out loc)) continue;
                    c.CareerLoc = loc;
                    if (!loc.Workers.Contains(d)) loc.Workers.Add(d);
                    return true;
                }
            }
            catch (Exception x) { DiagLine("clouded-ids: attach threw " + x.GetType().Name); }
            return false;
        }

        // harness "ids": every marked lot that is in now, ids against the mark; "idsrefs" also counts career and preferred-vehicle ids
        // that name no object while no born lot is left (a stable id must always resolve once everything is in)
        static string CiCheckOp(bool refs)
        {
            if (!CiOn()) return "clouded-ids: off";
            int lots = 0, equal = 0, pending = 0, careerBad = 0, vehBad = 0;
            Dictionary<ulong, bool> sp = null;
            foreach (Lot lot in LotManager.AllLots)
            {
                List<ulong> mark;
                if (lot == null || !sCiMark.TryGetValue(lot.LotId, out mark)) continue;
                if (CbNotDone(lot.LotId)) { pending++; continue; }
                lots++;
                CbLotState st = CbStateMk(lot, lot.LotId, sp ?? (sp = CbSpawned()), null);   // §104 R2: as the mark ids
                int before = sCiDiffer;
                if (CiCompare(lot.LotId, st.Ids, st.Classes, "op") && sCiDiffer == before) equal++;
            }
            if (refs && pending == 0)
                foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
                {
                    if (d == null) continue;
                    if (d.CareerManager != null)
                        foreach (Career c in new Career[] { d.CareerManager.Occupation as Career, d.CareerManager.School })
                            if (c != null && c.CareerLoc != null && (c.CareerLoc.Owner == null || c.CareerLoc.Owner.HasBeenDestroyed)) careerBad++;
                    if (d.GetPreferredVehicle() == null && CiPreferredSet(d)) vehBad++;
                }
            if (refs && pending == 0 && sCiVehBase < 0) sCiVehBase = vehBad;
            string r = "clouded-ids: check lots " + lots + " equal " + equal + " differs " + (lots - equal) + " pending " + pending + " marked " + sCiMark.Count
                + " pageins " + sCiChecks + "/" + sCiEqual + "/" + sCiDiffer + " attached " + sCiAttached + " dangling " + sCiDangling + " refused " + sCiRefused
                + " out " + sCiOut.Count + " urns " + sCiUrnOut + "/" + sCiUrnIn + "/" + sCiUrnDangling + " held " + sCiHeld.Count + " ghosts " + sCiGhostDesim + "/" + sCiGhostGaveUp + " reserve " + (sCiResLive == 1 ? sCiResAdded + "/" + sCiResFull : "off") + " remaps " + sCiRemaps + " static-pinned " + sCiStaticPinned.Count + (refs ? " career-unresolved " + careerBad + " vehicle-unresolved " + vehBad + " vehicle-new " + Math.Max(0, vehBad - Math.Max(0, sCiVehBase)) : "");
            DiagLine(r);
            if (sCiMarkGone != sCiMarkSummed) { sCiMarkSummed = sCiMarkGone; CbDiag("clouded-ids: mark-destroy total " + sCiMarkGone + " plants " + sCiMarkPlants + " logged " + sCiMarkLogged); }
            return r;
        }

        static readonly FieldInfo sCiPrefVeh = typeof(SimDescription).GetField("mPreferredVehicleGuid", BindingFlags.Instance | BindingFlags.NonPublic);
        static bool CiPreferredSet(SimDescription d)
        {
            try { return sCiPrefVeh != null && ((ObjectGuid)sCiPrefVeh.GetValue(d)) != ObjectGuid.InvalidObjectGuid; } catch (Exception) { return false; }
        }
    }
}

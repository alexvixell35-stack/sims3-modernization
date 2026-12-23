using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Urnstones on a re-clouded lot (docs/370 §65.7, switch kCloudedStableIds, default off). EA's Urnstone.Dispose disposes the
    // dead Sim's description (relationships, family tree, outfits) when DeadSimsDescription is set, so page-out first assigns the
    // field null (a plain field write: SetDeadSimDescription would also clear the household id and the plaque) and holds the
    // description here keyed by the urn's id. Page-in assigns it back and runs what EA's OnLoad / startup run for it. While the
    // urn is out, SimDescription.Find, GetHomelessSimDescriptionsFromUrnstones and the daily genealogy purge see the held
    // descriptions as if the urn were in (hooks below). Links from outside: BuffInstanceHaunted.mUrnStone (a haunted non-player
    // Sim) is a stub (id) resolved at page-in; the grim reaper situation and travel lists refuse (a Sim on the lot / travel
    // already refuses the re-cloud); ScienceLab only touches urns in a Sim's inventory, which never page.
    public static partial class Fixes
    {
        sealed class CiUrn
        {
            public ulong UrnId; public SimDescription Desc; public bool HadAlarm; public List<ulong> Haunted = new List<ulong>();
            public double IdleLeftH = -1; public long OutTicks;   // EA's required-idle alarm left at page-out (-1 = the daily spawn alarm)
        }

        // ---- ghost rule (Rodney 2026-12-05, docs/370 §65.11): an NPC urn ghost that is out is de-instantiated before its urn pages
        // out. Off screen: EA's CancelAllInteractions, then UnloadDesim's EA fade (UdFade); Sim.Destroy runs EA's own
        // Urnstone.ReturnToGraveCleanup (GhostCleanup + CreateAlarmRequiredIdle: the next spawn >= 24 h later, at the urn) [V,
        // decompiled Sim.Destroy]. The description stays (the urn still holds it; CiUrnsOf holds it on the next pass). On screen:
        // re-checked every frame (CiGhostTick), never popped; past the ceiling a log line and the lot stays.
        sealed class CiGhostWait { public Sim G; public ulong Urn; public long T0; public bool Faded; }
        static readonly List<CiGhostWait> sCiGhosts = new List<CiGhostWait>();
        const double kCiGhostCeilingS = 60;   // = the re-cloud retry window (RcStep)
        static int sCiGhostDesim, sCiGhostGaveUp;

        static void CiGhostOut(Urnstone u) { Sim g = u.MyGhost; if (g != null) CiGhostOut(g, u.ObjectId.Value); }
        static void CiGhostOut(Sim g, ulong urn)
        {
            foreach (CiGhostWait x in sCiGhosts) if (x.G == g) return;
            CiGhostWait w = new CiGhostWait(); w.G = g; w.Urn = urn; w.T0 = CbNowUs();
            sCiGhosts.Add(w);
            CbDiag("clouded-ids: ghost wait urn=0x" + w.Urn.ToString("X16") + " sim=" + g.FullName);
            CiGhostStep(w);
        }

        // UnloadDesim (ClearArea on any unloading lot) hands an urn ghost here instead of walking it off: never popped on screen.
        // Only with kCloudedStableIds (the urn hold); off, the ghost takes UnloadDesim's own path as before.
        static bool CiGhostTake(Sim s)
        {
            try
            {
                if (!CiOn() || !s.SimDescription.IsGhost || s.SimDescription.IsPlayableGhost) return false;
                Urnstone u = Urnstone.FindGhostsGrave(s);
                if (u == null) return false;
                CiGhostOut(s, u.ObjectId.Value);
                return true;
            }
            catch (Exception) { return false; }
        }

        // true = the wait is over (drop it)
        static bool CiGhostStep(CiGhostWait w)
        {
            bool alive = w.G != null && !w.G.HasBeenDestroyed;
            double waited = (CbNowUs() - w.T0) / 1000000.0;
            if (w.Faded) return !alive || waited > 2 * kCiGhostCeilingS;   // EA's fade alarm destroys it one sim-minute later
            bool player = alive && UdPlayer(w.G);
            bool onScreen = !alive || player || UcOnScreen(w.G);
            int r = CloudedIdentityCore.GhostStep(alive, player, onScreen, waited, kCiGhostCeilingS);
            string at = " urn=0x" + w.Urn.ToString("X16") + " sim=" + (alive ? w.G.FullName : "?") + " waited-ms=" + (long)(waited * 1000);
            if (r == CloudedIdentityCore.kGhostWait) return false;
            if (r == CloudedIdentityCore.kGhostDesim)
            {
                try { if (w.G.InteractionQueue != null) w.G.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }   // EA's cancel path, ghost actions too
                UdFade(w.G);   // UnloadDesim: reset + EA fade-and-destroy; the description is not disposed
                w.Faded = true; sCiGhostDesim++;
                CbDiag("clouded-ids: ghost desim" + at);
                return false;
            }
            if (r == CloudedIdentityCore.kGhostGiveUp) { sCiGhostGaveUp++; CbDiag("clouded-ids: ghost seen ceiling" + at + " (lot stays)"); }
            if (r == CloudedIdentityCore.kGhostRefuse) CbDiag("clouded-ids: ghost refused (household, selected or unknown scope)" + at);
            return true;
        }

        static void CiGhostTick()
        {
            for (int i = sCiGhosts.Count - 1; i >= 0; i--) if (CiGhostStep(sCiGhosts[i])) sCiGhosts.RemoveAt(i);
        }

        // ---- harness (queue step for the ghost rule): "ghostout" spawns an NPC ghost through EA's GhostSpawn at an urn of the lot
        // "recloud-kind:cemetery" would pick; "ghoststate" reads that urn (live / held, ghost out, alarm kind + hours left, description
        // valid); "ghostspawn" runs EA's GhostSpawn again at that urn (after the idle alarm is over) and answers the distance.
        static ulong sCiGhostUrn;

        static string CiGhostOp(string op)
        {
            if (op == "ghostout")
            {
                ulong lid = RcPickKind("cemetery");
                Lot lot = lid == 0 ? null : LotManager.GetLot(lid);
                if (lot == null) return "clouded-ids: ghostout REFUSED no cemetery lot";
                foreach (Urnstone u in lot.GetObjects<Urnstone>())
                {
                    SimDescription d = u == null ? null : u.DeadSimsDescription;
                    if (d == null || u.InInventory || u.MyGhost != null || d.IsPlayableGhost || CiPlayer(d)) continue;
                    bool ok = u.GhostSpawn(false);
                    Sim g = u.MyGhost;
                    if (!ok || g == null) continue;
                    sCiGhostUrn = u.ObjectId.Value;
                    return CbDiagRet("clouded-ids: ghostout urn=0x" + sCiGhostUrn.ToString("X16") + " lot=0x" + lid.ToString("X16") + " sim=" + g.FullName);
                }
                return "clouded-ids: ghostout REFUSED no NPC urn spawned a ghost on lot 0x" + lid.ToString("X16");
            }
            if (sCiGhostUrn == 0) return "clouded-ids: " + op + " REFUSED no ghostout yet";
            Urnstone w = GameObject.GetObject<Urnstone>(new ObjectGuid(sCiGhostUrn));
            if (op == "ghostspawn")
            {
                if (w == null) return "clouded-ids: ghostspawn REFUSED urn not live";
                if (w.MyGhost != null) return "clouded-ids: ghostspawn REFUSED ghost already out";
                bool ok = w.GhostSpawn(false);
                Sim g = w.MyGhost;
                float m = g == null ? -1 : (g.Position - w.Position).Length();
                return CbDiagRet("clouded-ids: ghostspawn urn=0x" + sCiGhostUrn.ToString("X16") + " spawned=" + (ok && g != null ? 1 : 0) + " at-urn-m=" + m.ToString("F1"));
            }
            // ghoststate
            bool held = false;
            foreach (List<CiUrn> l in sCiUrns.Values) foreach (CiUrn e in l) if (e.UrnId == sCiGhostUrn) held = true;
            string alarm = "none"; double left = 0;
            if (w != null)
            {
                AlarmHandle h = (AlarmHandle)sCiGhostAlarm.GetValue(w);
                if (w.MyGhost != null) alarm = "return";
                else if (h != AlarmHandle.kInvalidHandle) { double idle = CiIdleLeft(w, h); alarm = idle >= 0 ? "idle" : "spawn"; left = idle >= 0 ? idle : w.GetTimeLeft(h, TimeUnit.Hours); }
            }
            SimDescription dd = w == null ? null : w.DeadSimsDescription;
            return CbDiagRet("clouded-ids: ghoststate urn=0x" + sCiGhostUrn.ToString("X16") + " live=" + (w != null ? 1 : 0) + " held=" + (held ? 1 : 0) + " out=" + (w != null && w.MyGhost != null ? 1 : 0)
                + " alarm=" + alarm + " left=" + left.ToString("F1") + " desc=" + (dd == null ? (held ? "held" : "none") : dd.IsValidDescription ? "valid" : "disposed") + " desims=" + sCiGhostDesim + " gaveup=" + sCiGhostGaveUp);
        }

        static string CbDiagRet(string s) { CbDiag(s); return s; }

        // hours left on the urn's alarm when it is EA's required-idle alarm (callback CreateAlarmSpawnGhost), else -1 (daily spawn
        // alarm). Unreadable: the full idle time (later than vanilla at most, never a spawn the same night).
        static readonly FieldInfo sCiTimers = typeof(AlarmManager).GetField("mTimers", BindingFlags.Instance | BindingFlags.NonPublic);
        static double CiIdleLeft(Urnstone u, AlarmHandle h)
        {
            try
            {
                AlarmManager m = u.LotCurrent != null && u.LotCurrent.AlarmManager != null ? u.LotCurrent.AlarmManager : AlarmManager.Global;
                System.Collections.IDictionary t = sCiTimers.GetValue(m) as System.Collections.IDictionary;
                // a dead handle has no entry, and the game's Mono throws on it instead of answering null (docs/12233)
                System.Collections.IList l = t == null || !t.Contains(h) ? null : t[h] as System.Collections.IList;
                if (l == null || l.Count == 0) return -1;
                FieldInfo cb = l[0].GetType().GetField("CallBack");
                Delegate d = cb == null ? null : cb.GetValue(l[0]) as Delegate;
                if (d == null || d.Method.Name != "CreateAlarmSpawnGhost") return -1;
                return u.GetTimeLeft(h, TimeUnit.Hours);
            }
            catch (Exception) { return 24; }   // EA kNumHoursBeforeSpawn (private, 24)
        }

        // Forced case (docs/12233, repro urnhandle-force): three throwaway alarms on a town urn, read by CiIdleLeft. A removed one is
        // the dead handle EA leaves in mGhostAlarm when its daily spawn callback throws (AlarmManager.Simulate drops the timer, the
        // field keeps the handle). The urn's own alarm and its field are not touched. Read-only otherwise.
        public static object UrnHandleCheck(string what)
        {
            if (what != "run") return "urnhandle: REFUSED unknown op " + what;
            Urnstone u = null;
            foreach (Urnstone x in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                if (x != null && !x.HasBeenDestroyed && !x.InInventory && x.LotCurrent != null) { u = x; break; }
            if (u == null) return CbDiagRet("urnhandle: verdict: NOSETUP no urn stands in this world");
            AlarmHandle dead = AlarmHandle.kInvalidHandle, idle = dead, daily = dead;
            try
            {
                dead = u.AddAlarm(5f, TimeUnit.Hours, u.CreateAlarmSpawnGhost, "urnhandle dead", AlarmType.NeverPersisted);
                idle = u.AddAlarm(5f, TimeUnit.Hours, u.CreateAlarmSpawnGhost, "urnhandle idle", AlarmType.NeverPersisted);
                daily = u.AddAlarmDay(3f, DaysOfTheWeek.All, u.AlarmCallbackSpawnGhost, "urnhandle daily", AlarmType.NeverPersisted);
                if (dead == AlarmHandle.kInvalidHandle || idle == AlarmHandle.kInvalidHandle || daily == AlarmHandle.kInvalidHandle)
                    return CbDiagRet("urnhandle: verdict: NOSETUP the urn's lot takes no alarm");
                u.RemoveAlarm(dead);
                AlarmManager m = u.LotCurrent.AlarmManager != null ? u.LotCurrent.AlarmManager : AlarmManager.Global;
                System.Collections.IDictionary t = (System.Collections.IDictionary)sCiTimers.GetValue(m);
                string plain;   // what the read without the test does here
                try { plain = t[dead] == null ? "null" : "an entry"; } catch (Exception e) { plain = e.GetType().Name; }
                double rDead = CiIdleLeft(u, dead), rIdle = CiIdleLeft(u, idle), rDaily = CiIdleLeft(u, daily);
                double wait = CloudedIdentityCore.UrnAlarmAtIn(true, rDead, 2);   // hours without a spawn alarm after two hours out
                bool controls = rIdle > 4 && rIdle <= 5 && rDaily == -1;
                string v = !controls || plain == "an entry" ? "NOSETUP" : rDead == -1 && wait == 0 ? "FIXED" : "BROKEN";
                return CbDiagRet("urnhandle: verdict: " + v + " dead handle reads " + rDead.ToString("F1") + " (-1 = no idle time), idle left at page-in after 2 h out " + wait.ToString("F1")
                    + "; plain read gives " + plain + "; controls: idle alarm " + rIdle.ToString("F1") + ", daily alarm " + rDaily.ToString("F1"));
            }
            catch (Exception e) { return CbDiagRet("urnhandle: verdict: ERROR " + e.GetType().Name + ": " + e.Message); }
            finally { u.RemoveAlarm(dead); u.RemoveAlarm(idle); u.RemoveAlarm(daily); }
        }

        // per lot until its page-in; bounded by the urns of paged-out lots
        static readonly Dictionary<ulong, List<CiUrn>> sCiUrns = new Dictionary<ulong, List<CiUrn>>();
        // held descriptions by SimDescriptionId (the lookups read this)
        static readonly Dictionary<ulong, SimDescription> sCiHeld = new Dictionary<ulong, SimDescription>();
        static int sCiUrnOut, sCiUrnIn, sCiUrnDangling;

        static readonly FieldInfo sCiGhostAlarm = typeof(Urnstone).GetField("mGhostAlarm", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo sCiUrnMaterial = typeof(Urnstone).GetMethod("UpdateMaterialState", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);

        static bool CiPlayer(SimDescription d)
        {
            try
            {
                if (d == null) return true;
                return CloudedIdentityCore.DeadDescPlayer(Household.ActiveHousehold != null, d.IsDead, d.Household != null, d.CreatedSim != null, IsPlayerDesc(d));
            }
            catch (Exception) { return true; }
        }

        // every urn of the lot's object vector: refusal or the release list (nothing changes here)
        static string CiUrnsOf(Lot lot, List<CiUrn> urns)
        {
            if (sCiGhostAlarm == null || sCiUrnMaterial == null) return "urnstone: Urnstone fields not found";
            Urnstone[] here = lot.GetObjects<Urnstone>();
            if (here == null || here.Length == 0) return null;
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            List<Urnstone> ghosts = new List<Urnstone>();
            foreach (Urnstone u in here)
            {
                if (u == null || u.HasBeenDestroyed) continue;
                SimDescription d = u.DeadSimsDescription;
                bool claimed = false, hauntsPlayer = false;
                CiUrn e = new CiUrn();
                foreach (Sim s in sims)
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    WorldBuilderDeathComponent wb = s.WorldBuilderDeath;
                    if (wb != null && wb.ClaimedGrave == u.ObjectId) claimed = true;
                    BuffHaunted.BuffInstanceHaunted h = s.BuffManager == null ? null : s.BuffManager.GetElement(BuffNames.Haunted) as BuffHaunted.BuffInstanceHaunted;
                    if (h == null || h.mUrnStone != u) continue;
                    if (CiPlayer(s.SimDescription)) hauntsPlayer = true; else e.Haunted.Add(s.SimDescription.SimDescriptionId);
                }
                string why = CloudedIdentityCore.UrnDecide(u.InInventory, d != null, u.MyGhost != null, claimed, d != null && CiPlayer(d), Sims3.Gameplay.GameStates.IsTravelling, hauntsPlayer,
                    d != null && d.IsPlayableGhost, UdOn());
                if (why == CloudedIdentityCore.kUrnSkip) continue;
                if (why == CloudedIdentityCore.kUrnGhostDesim) { ghosts.Add(u); continue; }
                if (why != null) return why + " urn=0x" + u.ObjectId.Value.ToString("X16");
                if (d == null) continue;
                e.UrnId = u.ObjectId.Value; e.Desc = d;
                AlarmHandle ah = (AlarmHandle)sCiGhostAlarm.GetValue(u);
                e.HadAlarm = ah != AlarmHandle.kInvalidHandle;
                if (e.HadAlarm) e.IdleLeftH = CiIdleLeft(u, ah);
                e.OutTicks = SimClock.CurrentTicks;
                urns.Add(e);
            }
            // ghost rule: only once every other urn passed; this pass refuses, the re-cloud retries (RcStep) after the fade
            if (ghosts.Count > 0)
            {
                foreach (Urnstone u in ghosts) CiGhostOut(u);
                return "desim in flight (urn ghosts " + ghosts.Count + ")";
            }
            return null;
        }

        // all-or-nothing caller: every check passed
        static void CiUrnsRelease(ulong lot, List<CiUrn> urns)
        {
            if (urns.Count == 0) return;
            List<CiUrn> have;
            if (!sCiUrns.TryGetValue(lot, out have)) sCiUrns[lot] = have = new List<CiUrn>();
            foreach (CiUrn e in urns)
            {
                Urnstone u = GameObject.GetObject<Urnstone>(new ObjectGuid(e.UrnId));
                foreach (ulong sd in e.Haunted) { BuffHaunted.BuffInstanceHaunted h = CiHaunt(sd); if (h != null && h.mUrnStone == u) h.mUrnStone = null; }
                u.DeadSimsDescription = null;   // Dispose now skips SimDescription.Dispose
                sCiHeld[e.Desc.SimDescriptionId] = e.Desc;
                have.Add(e);
                sCiUrnOut++;
                CbDiag("clouded-ids: urn out lot=0x" + lot.ToString("X16") + " urn=0x" + e.UrnId.ToString("X16") + " desc=0x" + e.Desc.SimDescriptionId.ToString("X16") + " alarm=" + (e.HadAlarm ? 1 : 0) + " haunted=" + e.Haunted.Count);
            }
        }

        static BuffHaunted.BuffInstanceHaunted CiHaunt(ulong descId)
        {
            SimDescription d = SimDescription.Find(descId);
            Sim s = d == null ? null : d.CreatedSim;
            return s == null || s.BuffManager == null ? null : s.BuffManager.GetElement(BuffNames.Haunted) as BuffHaunted.BuffInstanceHaunted;
        }

        // page-in (and every "lot untouched" failure): an urn that is back gets its description, EA's load steps and its stubs
        static void CiUrnsReattach(ulong lot)
        {
            BuReattach();   // docs/370 §71.4: born cemetery urns, by guid (their lot is not known in a fresh process)
            List<CiUrn> have;
            if (!sCiUrns.TryGetValue(lot, out have)) return;
            for (int i = have.Count - 1; i >= 0; i--)
            {
                CiUrn e = have[i];
                Urnstone u = GameObject.GetObject<Urnstone>(new ObjectGuid(e.UrnId));
                if (u == null) continue;   // not back yet: stays held, the lookups keep serving it
                have.RemoveAt(i);
                sCiHeld.Remove(e.Desc.SimDescriptionId);
                if (u.DeadSimsDescription != null && u.DeadSimsDescription != e.Desc)
                {
                    sCiUrnDangling++;
                    CbDiag("clouded-ids: dangling urn=0x" + e.UrnId.ToString("X16") + " holds another description");
                    continue;
                }
                try
                {
                    u.DeadSimsDescription = e.Desc;
                    if (e.Desc.CreatedSim == null) e.Desc.Fixup();          // Urnstone.OnLoad
                    double idle = CloudedIdentityCore.UrnAlarmAtIn(e.HadAlarm, e.IdleLeftH, SimClock.ConvertFromTicks(SimClock.CurrentTicks - e.OutTicks, TimeUnit.Hours));
                    if (idle == 0) u.CreateAlarmSpawnGhost();              // startup path with no ghost out (spawn hour re-rolled 0-3 h, as EA's own re-create)
                    else if (idle > 0)
                    {
                        // EA's required-idle alarm (CreateAlarmRequiredIdle) with the hours it still had: never a spawn the same night
                        AlarmHandle old = (AlarmHandle)sCiGhostAlarm.GetValue(u);
                        if (old != AlarmHandle.kInvalidHandle) u.RemoveAlarm(old);
                        sCiGhostAlarm.SetValue(u, u.AddAlarm((float)idle, TimeUnit.Hours, u.CreateAlarmSpawnGhost, "Ghost - Required Idle Time", AlarmType.AlwaysPersisted));
                    }
                    sCiUrnMaterial.Invoke(u, null);
                    foreach (ulong sd in e.Haunted) { BuffHaunted.BuffInstanceHaunted h = CiHaunt(sd); if (h != null && h.mUrnStone == null) h.mUrnStone = u; }
                    sCiUrnIn++;
                    CbDiag("clouded-ids: urn in lot=0x" + lot.ToString("X16") + " urn=0x" + e.UrnId.ToString("X16") + " desc=0x" + e.Desc.SimDescriptionId.ToString("X16"));
                }
                catch (Exception x) { sCiUrnDangling++; DiagLine("clouded-ids: urn attach threw " + x.GetType().Name); }
            }
            if (have.Count == 0) sCiUrns.Remove(lot);
        }

        // ---- harness "deadrel[:<hex desc id>]" (read-only): every dead Sim in a lot urn (live) or held, its relationships + family
        // tree hashed (RelHash); the first answer per id is the reference, later answers count equal / differs. "disposed" =
        // IsValidDescription false (EA's Dispose ran), "lost" = a reference id no urn or held set has now, ghost alarms live
        // urns with an alarm (reference = the first answer). Process-session reference: survives save + reload.
        static readonly Dictionary<ulong, uint> sCiRelRef = new Dictionary<ulong, uint>();
        static int sCiGhostRef = -1;

        static string CiDeadRelOp(string op)
        {
            ulong only = 0;
            if (op.StartsWith("deadrel:") && !RcParse(op.Substring(8), out only)) return "clouded-ids: deadrel REFUSED bad id";
            Dictionary<ulong, SimDescription> dead = new Dictionary<ulong, SimDescription>();
            int ghosts = 0, urns = 0;
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
            {
                if (u == null || u.HasBeenDestroyed || u.LotCurrent == null || u.LotCurrent.IsWorldLot) continue;
                SimDescription d = u.DeadSimsDescription;
                if (d == null) continue;
                urns++;
                try { if (sCiGhostAlarm != null && ((AlarmHandle)sCiGhostAlarm.GetValue(u)) != AlarmHandle.kInvalidHandle) ghosts++; } catch (Exception) { }
                dead[d.SimDescriptionId] = d;
            }
            foreach (KeyValuePair<ulong, SimDescription> e in sCiHeld) if (e.Value != null) dead[e.Key] = e.Value;
            int fresh = 0, equal = 0, differs = 0, disposed = 0, lost = 0;
            uint all = 0;
            foreach (KeyValuePair<ulong, SimDescription> e in dead)
            {
                if (only != 0 && e.Key != only) continue;
                if (!e.Value.IsValidDescription) disposed++;
                uint h = CloudedIdentityCore.RelHash(CiRelLines(e.Value));
                all += h;
                uint r;
                if (!sCiRelRef.TryGetValue(e.Key, out r)) { sCiRelRef[e.Key] = h; fresh++; }
                else if (r == h) equal++;
                else { differs++; CbDiag("clouded-ids: deadrel differs desc=0x" + e.Key.ToString("X16")); }
            }
            foreach (ulong id in sCiRelRef.Keys) if ((only == 0 || id == only) && !dead.ContainsKey(id)) lost++;
            if (sCiGhostRef < 0 && only == 0) sCiGhostRef = ghosts;
            string res = "clouded-ids: deadrel dead " + (only != 0 ? (dead.ContainsKey(only) ? 1 : 0) : dead.Count) + " new " + fresh + " equal " + equal + " differs " + differs
                + " disposed " + disposed + " lost " + lost + " urns " + urns + " ghost " + ghosts + " ghost-lost " + Math.Max(0, sCiGhostRef - ghosts) + " hash " + all.ToString("X8");
            DiagLine(res);
            return res;
        }

        static List<string> CiRelLines(SimDescription d)
        {
            List<string> l = new List<string>();
            try
            {
                Relationship[] rs = Relationship.GetRelationships(d);
                if (rs != null) foreach (Relationship r in rs) if (r != null) l.Add("rel " + r.GetOtherSimDescriptionId(d).ToString("X16") + " " + r.CurrentLTR);
                Genealogy g = d.Genealogy;
                if (g == null) { l.Add("no-genealogy"); return l; }
                if (g.Spouse != null) l.Add("spouse " + CiGenId(g.Spouse));
                if (g.Parents != null) foreach (Genealogy p in g.Parents) l.Add("parent " + CiGenId(p));
                if (g.Children != null) foreach (Genealogy c in g.Children) l.Add("child " + CiGenId(c));
                if (g.GetSiblings() != null) foreach (Genealogy s in g.GetSiblings()) l.Add("sibling " + CiGenId(s));
            }
            catch (Exception x) { l.Add("threw " + x.GetType().Name); }
            return l;
        }

        static string CiGenId(Genealogy g)
        {
            IMiniSimDescription m = g == null ? null : g.IMiniSimDescription;
            return m == null ? "none" : m.SimDescriptionId.ToString("X16");
        }

        // ---- lookups that read urns: answered for held descriptions as if the urn were in (installed only with kCloudedStableIds) ----
        static void ApplyCloudedIdentity()
        {
            if (!Instantiator.kCloudedStableIds) return;  // always False here: Apply runs before the tuning is loaded, so the switch does nothing yet (docs/12243)
            bool find = Patch(typeof(SimDescription), "Find", new Type[] { typeof(ulong) }, typeof(CiFindHook), "FindHook", "FindOrig");
            bool homeless = Patch(typeof(SimDescription), "GetHomelessSimDescriptionsFromUrnstones", Type.EmptyTypes, typeof(CiFindHook), "HomelessHook", "HomelessOrig");
            bool purge = Patch(typeof(Genealogy), "PurgeDistantGenealogyRelations", new Type[] { typeof(List<Pair<Genealogy, int>>) }, typeof(CiFindHook), "PurgeHook", "PurgeOrig");
            sCiHooksIn = find && homeless && purge;
        }

        static readonly FieldInfo sCiDeadLinks = typeof(SimDescription).GetField("kPreservedGenealogyLinksForDeadSims", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        public static class CiFindHook
        {
            public static SimDescription FindHook(ulong id)
            {
                SimDescription d = FindOrig(id);
                SimDescription h;
                return d != null || sCiHeld.Count == 0 || !sCiHeld.TryGetValue(id, out h) ? d : h;
            }
            public static SimDescription FindOrig(ulong id) { return null; }

            public static List<SimDescription> HomelessHook()
            {
                List<SimDescription> l = HomelessOrig();
                if (sCiHeld.Count > 0 && l != null) foreach (SimDescription d in sCiHeld.Values) if (d != null && d.Household == null && !l.Contains(d)) l.Add(d);
                return l;
            }
            public static List<SimDescription> HomelessOrig() { return null; }

            // EA's caller adds every urn's dead Sim with the current home world as a root; held ones get the same root
            public static void PurgeHook(List<Pair<Genealogy, int>> roots)
            {
                if (sCiHeld.Count > 0 && roots != null && sCiDeadLinks != null)
                {
                    int links = (int)sCiDeadLinks.GetValue(null);
                    WorldName w = GameUtils.GetCurrentWorld();
                    foreach (SimDescription d in sCiHeld.Values)
                        if (d != null && d.HomeWorld == w && d.Genealogy != null) roots.Add(new Pair<Genealogy, int>(d.Genealogy, links));
                }
                PurgeOrig(roots);
            }
            public static void PurgeOrig(List<Pair<Genealogy, int>> roots) { }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 sec. 52 kCloudedReaderProxy (default off) + kCloudedRabbitHoleHold (default off, pending Rodney): the live rules of
    // the reader proxy. The mark (CbMark) writes the served families and the role window into the born row; everything here reads
    // the row, not the switches, so a list marked with the proxy is served the same way when a switch is later turned off.
    //   role givers: the lot pages in from window start - 150 sim-min to window end (every fill pass, also a forced one, finds it);
    //   resident vehicles: the home pages in before any resident is instantiated (UdDescHook) or while one exists;
    //   rabbit holes: a job / school whose rabbit hole is out at load is parked (every scope, docs/370 sec. 159; held = fallback) instead of dropped, the lots page in at live start,
    //   then EA's CareerManager.OnLoadFixup reruns (vanilla runs it up to three times per Sim: SimDescription, Household, Sim).
    public static partial class Fixes
    {
        static bool CbProxyOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedReaderProxy; }

        // the row record for a lot pinned only by served pins; 0 = keep the pin (a family whose rule is not built or not exact)
        static uint CbProxyRecord(Lot lot, List<string> pins)
        {
            if (!CloudedReaderProxyCore.ProxyLot(pins.ToArray())) return 0;
            uint rec = 0;
            foreach (string p in pins)
            {
                if (!CloudedCareersSettleCore.ProxyAllowed(p)) return 0;   // docs/370 sec. 201: a rabbit hole is never out (keep lot or pinned)
                if (p == "rabbit hole") { if (!Instantiator.kCloudedRabbitHoleHold) return 0; rec |= CloudedReaderProxyCore.kPxRabbitHole; }
                else if (p == "role giver") { uint w = CbRoleWindow(lot); if (w == 0) return 0; rec |= CloudedReaderProxyCore.kPxRoleGiver | w; }
                else if (p == "resident vehicle") { if (!UdOn() || !CbProxyVehOk(lot)) return 0; rec |= CloudedReaderProxyCore.kPxVehicle; }
                else return 0;   // BuildableShell: record + reader hooks not built yet (docs/370 sec. 52.5)
            }
            // docs/370 sec. 68: career map, only on rows without a role window (it reuses the window bits 9-22)
            if ((rec & CloudedReaderProxyCore.kPxRabbitHole) != 0 && (rec & CloudedReaderProxyCore.kPxRoleGiver) == 0 && Instantiator.kCloudedRabbitHoleLive)
                rec |= RhLiveMapBits(lot);
            return rec;
        }

        // one daily window covering every role giver on the lot (EA RoleManagerTask.IsValidTimeForRoleGiver: GetRoleTimes, else the
        // world's RoleData windows); 0 = none short of the whole day
        static uint CbRoleWindow(Lot lot)
        {
            List<double> s = new List<double>(), e = new List<double>();
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                IRoleGiver rg = g as IRoleGiver;
                if (rg == null) continue;
                IRoleGiverExtended x = rg as IRoleGiverExtended;
                if (x != null) { float a, b; x.GetRoleTimes(out a, out b); s.Add(a); e.Add(b); continue; }
                RoleData d = RoleData.GetDataForCurrentWorld(rg.RoleType, true);
                if (d == null || d.StartTime == null || d.EndTime == null || d.StartTime.Length != d.EndTime.Length) return 0;
                for (int i = 0; i < d.StartTime.Length; i++) { s.Add(d.StartTime[i]); e.Add(d.EndTime[i]); }
            }
            double cs, ce;
            return CloudedReaderProxyCore.Cover(s.ToArray(), e.ToArray(), out cs, out ce) ? CloudedReaderProxyCore.EncodeWindow(cs, ce) : 0;
        }

        // every vehicle on the lot is read only by its residents: owner lot is this lot (or none), and no Sim living elsewhere has
        // it as preferred / reserved vehicle (OwnableHold names a resident lot first, so the other readers are checked here)
        static bool CbProxyVehOk(Lot lot)
        {
            foreach (Sims3.Gameplay.Objects.Vehicles.Vehicle v in lot.GetObjects<Sims3.Gameplay.Objects.Vehicles.Vehicle>())
            {
                if (v == null) continue;
                Lot owner = v.GetOwnerLot();
                if (owner != null && owner != lot) return false;
            }
            foreach (Household h in Household.sHouseholdList)
                if (h != null) foreach (SimDescription d in h.AllSimDescriptions)
                    {
                        IGameObject p = d == null ? null : d.GetPreferredVehicle();
                        if (p != null && p.LotCurrent == lot && d.LotHome != lot) return false;
                    }
            foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
            {
                GameObject r = s == null ? null : s.GetReservedVehicle();
                if (r != null && r.LotCurrent == lot && s.LotHome != lot) return false;
            }
            return true;
        }

        static uint CbRow(ulong id) { return CloudedIc.Expect(Lo(id), Hi(id), 3); }
        static bool CbIsProxy(ulong id, uint family) { uint f = CbRow(id); return (f & CloudedReaderProxyCore.kFlagProxy) != 0 && (f & family) != 0; }

        static readonly Dictionary<ulong, string> sCbProxyWhy = new Dictionary<ulong, string>();   // one line per lot and reason

        // CbScan: the live must-load rule of a proxy-born lot (kCloudable = may stay out)
        static int CbProxyMust(Lot lot, ulong id)
        {
            uint fl = CbRow(id);
            if ((fl & CloudedReaderProxyCore.kFlagProxy) == 0) return CloudedCore.kCloudable;
            string why = null;
            if (CloudedCareersSettleCore.MustLoad(fl)) why = CloudedCareersSettleCore.kWhy;   // docs/370 sec. 201: an old list's rabbit-hole row pages in at once
            else if ((fl & CloudedReaderProxyCore.kPxRabbitHole) != 0) { why = RhLiveMust(fl); if (why == null) sRhAnyOut = true; }   // off: live start (readers unbounded); on: docs/370 sec. 68
            if (why == null && (fl & CloudedReaderProxyCore.kPxRoleGiver) != 0 && CloudedReaderProxyCore.Due(SimClock.HoursPassedOfDay,
                CloudedReaderProxyCore.WindowStart(fl), CloudedReaderProxyCore.WindowEnd(fl), CloudedReaderProxyCore.kRoleLeadMinutes)) why = "role window";
            else if (why == null && (fl & CloudedReaderProxyCore.kPxVehicle) != 0 && CbResidentIn(lot)) why = "resident instantiated";
            if (why == null) return CloudedCore.kCloudable;
            string old;
            if (!sCbProxyWhy.TryGetValue(id, out old) || old != why) { sCbProxyWhy[id] = why; CbDiag("cloudedborn: proxy due lot=0x" + id.ToString("X16") + " why=" + why + " hour=" + SimClock.HoursPassedOfDay.ToString("F2")); }
            return CloudedCore.kPinned;
        }

        static bool CbResidentIn(Lot lot)
        {
            Household h = lot.Household;
            if (h == null) return false;
            foreach (SimDescription d in h.AllSimDescriptions) if (d != null && d.CreatedSim != null) return true;
            return false;
        }

        // UdDescHook pre-hooks: a resident's home pages in before the Sim exists (every scope; Sim.OnStartup registers SimUpdate, so
        // the Sim's first own route, which reads the home's vehicles, runs in a later simulator pass [verified])
        static void CbProxyHome(SimDescription d)
        {
            Lot h = d == null ? null : d.LotHome;
            if (h == null || CbCount() <= 0 || CbIndex(h.LotId) < 0 || !CbIsProxy(h.LotId, CloudedReaderProxyCore.kPxVehicle)) return;
            CbFirst(h, "proxy home");
        }

        // ---- rabbit-hole job hold (docs/370 sec. 52.5) ----
        static readonly FieldInfo sRhJob = typeof(CareerManager).GetField("mJob", kInstAll), sRhSchool = typeof(CareerManager).GetField("mSchool", kInstAll);
        static readonly FieldInfo sRhOwner = typeof(Career).GetField("mCareerLocOwnerGuid", kInstAll);
        sealed class RhHeld { public Occupation Job, School; public bool Unheld; }   // Unheld: a hold the gate put back (EA's full fixup at the rebind)
        static readonly Dictionary<SimDescription, RhHeld> sRhHeld = new Dictionary<SimDescription, RhHeld>();
        static long sRhSince;
        const long kRhCeilingUs = 300000000;   // 5 min real: rebind anyway (EA's own result for a missing rabbit hole) and log

        static void ApplyCloudedProxy()
        {
            Patch(typeof(CareerManager), "OnLoadFixup", typeof(RhHook), "FixHook", "FixOrig");
        }

        // a born proxy row with rabbit holes is still out
        static bool CbRhOut()
        {
            int n = CbCount();
            for (int i = 0; i < n; i++) if (CbIsProxy(CloudedIc.Id(i), CloudedReaderProxyCore.kPxRabbitHole)) return true;
            return false;
        }

        // the occupation in fi if it is bound to a rabbit hole that is not in the world (EA Career.OnLoadFixup would rebind it to
        // another location or fail, and CareerManager.OnLoadFixup would drop the job): taken out of the manager, else null
        static Occupation RhTake(CareerManager cm, FieldInfo fi)
        {
            Career c = fi.GetValue(cm) as Career;
            if (c == null) return null;
            ObjectGuid g = (ObjectGuid)sRhOwner.GetValue(c);
            if (g == ObjectGuid.InvalidObjectGuid || GameObject.GetObject(g) != null) return null;
            fi.SetValue(cm, null);
            return c;
        }

        static void RhReset() { RhHhReset(); sRhHeld.Clear(); sRhSince = 0; sRhDropLogged = 0; RhGateReset(); sCbProxyWhy.Clear(); sRhAnyOut = false; RhqReset(); }

        // CbStep, once a frame: every held job is rebound once no rabbit-hole row is out and every page-in finished its replay
        static void RhTick()
        {
            RhLjStep();   // docs/370 sec. 159.1: deferred pre-init leaves / relocations, once their career is bound
            if (sRhHeld.Count == 0) return;
            long now = CbNowUs();
            if (sRhSince == 0) sRhSince = now;
            bool live = RhLiveOn();   // docs/370 sec. 68: per Sim once its own buildings are in; no ceiling drop
            bool ceiling = !live && now - sRhSince > kRhCeilingUs;
            if (!ceiling && !sCbChecks.TrueForAll(c => c.Replayed)) return;
            if (!live && !ceiling && CbRhOut()) return;
            List<SimDescription> ds = new List<SimDescription>();
            foreach (KeyValuePair<SimDescription, RhHeld> kv in sRhHeld) if (!live || RhLiveReady(kv.Key, kv.Value)) ds.Add(kv.Key);
            if (ds.Count == 0) return;
            int ok = 0, dropped = 0;
            foreach (SimDescription d in ds)
            {
                RhHeld h = sRhHeld[d];
                sRhHeld.Remove(d);
                int r = RhRebindOne(d, h);
                if (r > 0) ok++; else if (r < 0) dropped++;
            }
            string l = "cloudedborn: rabbit-hole rebind jobs=" + ds.Count + " bound=" + ok + " dropped=" + dropped + (ceiling ? " ceiling" : "");
            ShortcutLog(l);
            DiagLine(l);
            sRhSince = 0;
        }
        static bool sRhRebind;

        // one Sim's rebind (RhTick, and the occupation gate of docs/370 sec. 159 right after its page-in): a parked Sim gets EA's
        // bind step only; a held one (or a hold the gate put back) gets EA's own CareerManager.OnLoadFixup, which binds by owner id
        // or drops (vanilla's result for a missing building). 1 = bound, 0 = no manager, -1 = dropped / threw (logged)
        static int RhRebindOne(SimDescription d, RhHeld h)
        {
            try
            {
                CareerManager cm = d.CareerManager;
                if (cm == null) return 0;
                if (sRhHhParked.ContainsKey(d) && !h.Unheld && RhHhBind(d)) { RhHhAfterRebind(d); return 1; }   // docs/370 sec. 74: EA's bind step only
                if (h.Job != null && sRhJob.GetValue(cm) == null) sRhJob.SetValue(cm, h.Job);
                if (h.School != null && sRhSchool.GetValue(cm) == null) sRhSchool.SetValue(cm, h.School);
                sRhRebind = true;
                RhHhAfterRebind(d);
                try { cm.OnLoadFixup(); } finally { sRhRebind = false; }   // EA's own fixup: binds by owner id, else drops (vanilla)
                if ((h.Job == null || cm.Occupation == h.Job) && (h.School == null || cm.School == h.School)) return 1;
                // light key logging: which Sim lost which held job at the rebind (clouded-integ-1205c13 dropped=1 had no name); DiagLine
                // too: ShortcutLog is the in-memory recent log only (sv-rhaway-sp-c1205c dropped=1 again had no name)
                if (++sRhDropLogged <= 5)
                {
                    string dl = "cloudedborn: rabbit-hole rebind dropped sim=" + d.FullName + " id=0x" + d.SimDescriptionId.ToString("X16")
                        + " held " + (h.Job != null ? RhOcc(h.Job) : "-") + "/" + (h.School != null ? RhOcc(h.School) : "-") + " now " + RhOcc(cm.Occupation) + "/" + RhOcc(cm.School);
                    ShortcutLog(dl); DiagLine(dl);
                }
                return -1;
            }
            catch (Exception x) { ShortcutLog("cloudedborn: rabbit-hole rebind threw " + x.GetType().Name + ": " + x.Message); return -1; }
        }
        static int sRhDropLogged;

        // harness: every Sim's job and school (occupation, level, bound rabbit hole) keyed by Sim id. "careers-base" stores it (the
        // first-visit game, every lot loaded = the vanilla control), "careers" compares the born game against it. Kept across world
        // loads (script statics), never saved.
        // Both games are new games of the same .world (PlayFlow), so two EA random effects are left out (docs/370 sec. 77.1,
        // sv-rhaway-prosports-c1205c): Sims without a home lot (townies, services, special households) are generated with new ids on
        // every new game ("regen", never paired), and the household Sims' boss and coworkers are random EA picks made at the join
        // (Career.ChooseCoworkerFromSet / ChooseBossFromSet give a random unemployed NPC the job: "picks"). Residents of a lot, clouded
        // homes included, and household Sims stay strict.
        // Keyed by home lot + full name for residents: Bridgeport (and other EP worlds) give every Sim a new SimDescriptionId on each
        // new game (Beau Merrick 0xF1B5.., 0x33F4.., 0xF875.. in three BP runs, clouded or not), so an id key pairs nothing there
        // (bp-clouded-proxy c1207r1f: equal 0 missing 67 regen 88). Lot ids come from the .world and stay. Others keep the id key.
        static Dictionary<string, string> sCbCareerBase, sCbCareerBaseRes;
        static Dictionary<string, bool> sCbCareerBasePick;   // no HashSet: System.Core is not referenced
        static Dictionary<string, string[]> sCbCareerBaseParts;   // job and school text apart (the random-pick rule reads them; "-/-" text cannot be split: owners hold '/')
        // every boss / coworker the household's jobs had at any census or before a harness job change (process lifetime): EA's
        // Career.SetBoss promotes the pick to kMinimumBossLevel 5 (Career.cs SetBoss) and ChooseBossFromSet / AddCoworker hand an
        // unemployed NPC the job, so a pick of a job the household left before the census still differs between the two games
        // (sv-l1-prosports-1207 1208o: Nick Alto's Business boss, Iqbal Alvi 3 -> 5 in game 1, Thornton Wolff 4 -> 5 in game 2)
        static readonly Dictionary<string, bool> sCbPickSeen = new Dictionary<string, bool>();
        static void CkNotePicks(Dictionary<string, bool> into)
        {
            Household hh = Household.ActiveHousehold;
            if (hh == null) return;
            foreach (SimDescription d in hh.AllSimDescriptions)
            {
                Occupation o = d != null && d.CareerManager != null ? d.CareerManager.Occupation : null;
                if (o == null) continue;
                if (o.Boss != null) into[CkKey(o.Boss)] = true;
                if (o.Coworkers != null) foreach (SimDescription c in o.Coworkers) if (c != null) into[CkKey(c)] = true;
            }
        }
        // the random-pick rule (RecloudCore.RandomCareerPick, 1209): an NPC's school level or performance career from none. Household,
        // selected and unknown scope (RhScope) never: a row with no live description, no baseline parts or no scope read is no pick.
        static bool CkRandomPick(string key, string nowText, Dictionary<string, SimDescription> nowDesc, Dictionary<string, string[]> parts)
        {
            try
            {
                SimDescription d; string[] was, now;
                if (sCbCareerBaseParts == null || !nowDesc.TryGetValue(key, out d) || d == null || !sCbCareerBaseParts.TryGetValue(key, out was) || !parts.TryGetValue(key, out now)) return false;
                bool hh = RhScope(d) == CloudedRhLiveCore.kHousehold || (d.Household != null && d.Household == Household.ActiveHousehold);
                if (!RecloudCore.RandomCareerPick(hh, was[0], was[1], now[0], now[1])) return false;
                DiagLine("cloudedborn: careers random-pick key=" + key + " " + d.FullName + " job " + was[0] + " -> " + now[0] + " school " + was[1] + " -> " + now[1] + CkSrc(key));
                return true;
            }
            catch (Exception) { return false; }
        }
        static string CkKey(SimDescription d)
        {
            Household h = d.Household;
            return h != null && h.LotHome != null ? h.LotHome.LotId.ToString("X16") + " " + d.FullName : "id " + d.SimDescriptionId.ToString("X16");
        }
        static string CbCareersCheck(bool store)
        {
            Dictionary<string, string> now = new Dictionary<string, string>(), res = new Dictionary<string, string>();
            Dictionary<string, bool> pick = new Dictionary<string, bool>();
            Dictionary<string, SimDescription> nowDesc = new Dictionary<string, SimDescription>();
            Dictionary<string, string[]> parts = new Dictionary<string, string[]>();
            foreach (Household h in Household.sHouseholdList)
                if (h != null) foreach (SimDescription d in h.AllSimDescriptions)
                        if (d != null && d.CareerManager != null)
                        {
                            string k = CkKey(d);
                            now[k] = RhOcc(d.CareerManager.Occupation) + "/" + RhOcc(d.CareerManager.School);
                            nowDesc[k] = d;
                            parts[k] = new string[] { RhOcc(d.CareerManager.Occupation), RhOcc(d.CareerManager.School) };
                            if (h.LotHome != null) res[k] = d.FullName;
                        }
            CkNotePicks(pick);
            CkNotePicks(sCbPickSeen);
            string held = " held " + sRhHeld.Count;
            if (store)
            {
                sCbCareerBase = now; sCbCareerBaseRes = res; sCbCareerBasePick = pick; sCbCareerBaseParts = parts;
                string st = "cloudedborn: careers stored " + now.Count + held + " residents " + res.Count + " picks " + pick.Count;
                DiagLine(st);   // rerun-tail-1209: queues logRequire this line in ts3native.log; it was only the step answer
                return st;
            }
            if (sCbCareerBase == null) return "cloudedborn: careers REFUSED no baseline";
            int eq = 0, diff = 0, missing = 0, jobs = 0, regen = 0, picks = 0, rpicks = 0;
            string first = null;
            foreach (KeyValuePair<string, string> kv in sCbCareerBase)
            {
                string v, nm;
                if (!now.TryGetValue(kv.Key, out v))
                {
                    if (!sCbCareerBaseRes.TryGetValue(kv.Key, out nm)) { regen++; continue; }
                    missing++;
                    if (first == null) first = " first " + kv.Key + " missing";
                    if (missing + diff <= 60) DiagLine("cloudedborn: careers row gone key=" + kv.Key + " was " + kv.Value + CkWhere(nm) + CkSrc(kv.Key));
                    continue;
                }
                if (kv.Value != "-/-") jobs++;
                if (v == kv.Value) eq++;
                else if (sCbCareerBasePick.ContainsKey(kv.Key) || pick.ContainsKey(kv.Key) || sCbPickSeen.ContainsKey(kv.Key)) picks++;
                else if (CkRandomPick(kv.Key, v, nowDesc, parts)) { picks++; rpicks++; }
                else
                {
                    diff++;
                    if (missing + diff <= 60) DiagLine("cloudedborn: careers row changed key=" + kv.Key + " " + kv.Value + " -> " + v + CkSrc(kv.Key));
                    if (first == null)
                    {   // name + household flag: tells a household loss from an NPC one in the log line itself
                        SimDescription fd; nowDesc.TryGetValue(kv.Key, out fd);
                        first = " first " + kv.Key + (fd == null ? "" : " " + fd.FullName + (fd.Household != null && fd.Household == Household.ActiveHousehold ? " (household)" : ""))
                            + " " + kv.Value + " -> " + v;
                    }
                }
            }
            string l = "cloudedborn: careers equal " + eq + " differs " + diff + " missing " + missing + " jobs " + jobs + held + " regen " + regen + " picks " + picks + (first ?? "");
            if (rpicks > 0) DiagLine("cloudedborn: careers random-picks accepted " + rpicks + " of " + picks + " picks");
            DiagLine(l);
            return l;
        }
        // light key logging (bp-clouded-rhhh 1208o: 42 NPC jobs -> none with no rhleave / park line): which path drops a job that
        // was not parked while lots are clouded, its building and whether that building's lot is out. DiagLine: ts3native.log.
        // one cap per kind (60 each): a flood of one kind (leave-run) no longer hides another (load-drop)
        static readonly Dictionary<string, int> sCkDropLogged = new Dictionary<string, int>();
        // triage 1209 (bp-clouded-rhhh differs 41, sv l1 prosports; the drop source of an NPC job was unknown): the LAST source that touched a
        // Sim's job while lots are clouded, never capped (the 60-line caps above hide a flood), stack-free: kind, caller (the first frame
        // outside the leave chain), phase. The careers compare prints it on every changed / missing / random-pick row (CkSrc).
        static readonly Dictionary<string, string> sCkDropBy = new Dictionary<string, string>();
        static int sCkAcqWalks;
        static string CkPhase() { return (sRhLocAwaySim ? "npc-job-search " : "") + (GameStates.IsLiveState ? "live" : "load") + " born=" + CbCount(); }
        static void CkDropNote(SimDescription d, string kind, string by)
        {
            if (d == null || CbCount() <= 0) return;
            try { sCkDropBy[CkKey(d)] = kind + " by=" + by + " phase=" + CkPhase(); } catch (Exception) { }
        }
        static string CkSrc(string key)
        {
            string s;
            return " src=" + (sCkDropBy.TryGetValue(key, out s) ? s : "none-hooked");
        }
        static bool CkDropRoom(string kind) { int n; sCkDropLogged.TryGetValue(kind, out n); return n < 60; }
        static bool CkDropTake(string kind) { int n; sCkDropLogged.TryGetValue(kind, out n); if (n >= 60) return false; sCkDropLogged[kind] = n + 1; return true; }
        static void CkDropLog(string kind, Occupation o, string by)
        {
            if (!CkDropTake(kind)) return;
            try
            {
                Career c = o as Career;
                ObjectGuid g = c != null ? (ObjectGuid)sRhOwner.GetValue(c) : ObjectGuid.InvalidObjectGuid;
                GameObject owner = g == ObjectGuid.InvalidObjectGuid ? null : GameObject.GetObject(g) as GameObject;
                ulong rec = c != null ? RhRecLot(g) : 0;
                SimDescription d = o.OwnerDescription;
                string l = "cloudedborn: careers " + kind + " sim=" + (d != null ? d.FullName + " scope " + RhScope(d) : "?") + " job " + o.Guid + ":" + o.CareerLevel
                    + " owner=" + (g == ObjectGuid.InvalidObjectGuid ? "none" : g.Value.ToString("X") + (owner == null ? " gone" : " in")
                        + (owner != null && owner.LotCurrent != null ? " lot=0x" + owner.LotCurrent.LotId.ToString("X16") + (CbOut(owner.LotCurrent) ? " out" : "") : ""))
                    + " rec-lot=0x" + rec.ToString("X16") + " by " + by;   // no Career Locations read: its hook may page a lot in
                ShortcutLog(l); DiagLine(l);
            }
            catch (Exception x) { DiagLine("cloudedborn: careers " + kind + " log threw " + x.GetType().Name); }
        }

        // a missing resident (sv-clouded-proxy 1208k: Judy Bunch, Household set to none during the born load): where the name is now
        // docs/370 sec. 164 G-c: why a career was not masked at load (EA's OnLoadFixup then binds or drops it itself)
        static void CkNoMaskLog(Career c, string reason, ObjectGuid g)
        {
            if (!CkDropTake("load-nomask")) return;
            try
            {
                GameObject owner = g == ObjectGuid.InvalidObjectGuid ? null : GameObject.GetObject(g) as GameObject;
                ulong rec = RhRecLot(g);
                DiagLine("cloudedborn: careers load-nomask sim=" + c.OwnerDescription.FullName + " job=" + c.Guid + ":" + c.CareerLevel + " reason=" + reason
                    + " owner=" + (g == ObjectGuid.InvalidObjectGuid ? "none" : g.Value.ToString("X")) + " lot=0x" + rec.ToString("X16") + " born=" + CbCount());
            }
            catch (Exception x) { DiagLine("cloudedborn: careers load-nomask log threw " + x.GetType().Name); }
        }

        static string CkWhere(string name)
        {
            foreach (Household h in Household.sHouseholdList)
                if (h != null) foreach (SimDescription d in h.AllSimDescriptions)
                        if (d != null && d.FullName == name)
                            return " now in household " + h.Name + " home " + (h.LotHome != null ? h.LotHome.LotId.ToString("X16") : "none") + " job " + (d.CareerManager != null ? RhOcc(d.CareerManager.Occupation) : "-");
            return " now in no household";
        }
        static string RhOcc(Occupation o)
        {
            if (o == null) return "-";
            Career c = o as Career;
            GameObject owner = c != null && c.CareerLoc != null ? c.CareerLoc.Owner as GameObject : null;
            ObjectGuid og = owner != null ? owner.ObjectId : c != null && c.CareerLoc == null ? (ObjectGuid)sRhOwner.GetValue(c) : ObjectGuid.InvalidObjectGuid;   // docs/370 sec. 74: a parked job reads its kept owner id
            return o.Guid + ":" + o.CareerLevel + "@" + (og == ObjectGuid.InvalidObjectGuid ? "none" : RhStable(og, owner));
        }
        // The rabbit hole by lot + whole-unit position, not by object id: a new game may hand world objects new ids like it hands Sims
        // (Bridgeport does for Sims; no BP log shows a rabbit-hole id, SV ones repeat across games). A live owner reads its own lot and
        // position, a parked one (lot clouded) the mark's record of that id; no lot or record = the id (never paired when it differs).
        static string RhStable(ObjectGuid og, GameObject owner)
        {
            try
            {
                RabbitHole px = owner is RabbitHole ? ((RabbitHole)owner).RabbitHoleProxy : null;
                bool piece = px != null && px != owner && px.LotCurrent != null;   // docs/370 §220.1: hidden combo piece, keyed by its building
                if (owner != null && (piece || owner.LotCurrent != null))
                    return CloudedIdentityCore.CareerOwnerKey(piece ? 0 : owner.LotCurrent.LotId, owner.Position.x, owner.Position.z, piece,
                        piece ? px.LotCurrent.LotId : 0, piece ? px.Position.x : 0, piece ? px.Position.z : 0, owner.GetType().Name);
                int n = (int)CloudedIc.RhRec(-1, 0);
                for (int i = 0; i < n; i++)
                    if ((CloudedIc.RhRec(i, 2) | (ulong)CloudedIc.RhRec(i, 3) << 32) == og.Value)
                        return (CloudedIc.RhRec(i, 0) | (ulong)CloudedIc.RhRec(i, 1) << 32).ToString("X16") + "/" + (int)Math.Round(CloudedRhQueryCore.BitsFloat(CloudedIc.RhRec(i, 6))) + "," + (int)Math.Round(CloudedRhQueryCore.BitsFloat(CloudedIc.RhRec(i, 8)));
            }
            catch (Exception) { }
            return og.Value.ToString("X");
        }

        public class RhHook
        {
            public void FixHook()
            {
                CareerManager cm = (CareerManager)(object)this;
                Occupation job = null, school = null;
                SimDescription d = null;
                List<RhHhMask> masked = null;
                try
                {
                    sCbChecked = false;   // the hook runs during world load, before CbWorldLoaded re-reads native's state
                    if (!sRhRebind && CbCount() > 0 && CbRhOut())
                    {
                        masked = RhHhMaskAll(cm);   // docs/370 sec. 74: household scope keeps EA's setup, only the bind is skipped (no-op when off)
                        job = RhTake(cm, sRhJob); school = RhTake(cm, sRhSchool);
                        Occupation o = job ?? school;
                        d = o == null ? null : o.OwnerDescription;
                        if (d == null && (job != null || school != null))
                        {   // no owner to rebind later: give it back, EA decides now
                            if (job != null) sRhJob.SetValue(cm, job);
                            if (school != null) sRhSchool.SetValue(cm, school);
                            job = school = null;
                        }
                    }
                }
                catch (Exception) { job = school = null; }
                Occupation pre = CbCount() > 0 ? cm.Occupation : null;   // diag: a job EA's fixup drops silently (mJob = null)
                try { FixOrig(); }
                finally { if (masked != null) RhHhUnmask(cm, masked); }
                if (pre != null && cm.Occupation == null) { CkDropNote(pre.OwnerDescription, "load-drop", "CareerManager.OnLoadFixup"); CkDropLog("load-drop", pre, "CareerManager.OnLoadFixup"); }
                if (d == null) return;
                // held: the manager stays without the job until the rebind (no reader sees a half-fixed career)
                RhHeld h;
                if (!sRhHeld.TryGetValue(d, out h)) { sRhHeld[d] = h = new RhHeld(); if (sRhHeld.Count <= 20) CbDiag("cloudedborn: rabbit-hole hold sim=" + d.FullName + " job=" + (job != null) + " school=" + (school != null)); }
                if (job != null) h.Job = job;
                if (school != null) h.School = school;
            }

            // Released v0.3.6 body, kept for saved frames (docs/1021). Do not change.
            public void FixHook_v036()
            {
                CareerManager cm = (CareerManager)(object)this;
                Occupation job = null, school = null;
                SimDescription d = null;
                List<RhHhMask> masked = null;
                try
                {
                    sCbChecked = false;   // the hook runs during world load, before CbWorldLoaded re-reads native's state
                    if (!sRhRebind && CbCount() > 0 && CbRhOut())
                    {
                        masked = RhHhMaskAll(cm);   // docs/370 sec. 74: household scope keeps EA's setup, only the bind is skipped (no-op when off)
                        job = RhTake(cm, sRhJob); school = RhTake(cm, sRhSchool);
                        Occupation o = job ?? school;
                        d = o == null ? null : o.OwnerDescription;
                        if (d == null && (job != null || school != null))
                        {   // no owner to rebind later: give it back, EA decides now
                            if (job != null) sRhJob.SetValue(cm, job);
                            if (school != null) sRhSchool.SetValue(cm, school);
                            job = school = null;
                        }
                    }
                }
                catch (Exception) { job = school = null; }
                try { FixOrig(); }
                finally { if (masked != null) RhHhUnmask(cm, masked); }
                if (d == null) return;
                // held: the manager stays without the job until the rebind (no reader sees a half-fixed career)
                RhHeld h;
                if (!sRhHeld.TryGetValue(d, out h)) { sRhHeld[d] = h = new RhHeld(); if (sRhHeld.Count <= 20) CbDiag("cloudedborn: rabbit-hole hold sim=" + d.FullName + " job=" + (job != null) + " school=" + (school != null)); }
                if (job != null) h.Job = job;
                if (school != null) h.School = school;
            }
            public void FixOrig() { } // receives CareerManager.OnLoadFixup()
        }
    }
}

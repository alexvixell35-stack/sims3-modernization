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
    //   rabbit holes: a job / school whose rabbit hole is out at load is held instead of dropped, the lots page in at live start,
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

        static uint CbRow(ulong id) { return CloudedNative.Expect(Lo(id), Hi(id), 3); }
        static bool CbIsProxy(ulong id, uint family) { uint f = CbRow(id); return (f & CloudedReaderProxyCore.kFlagProxy) != 0 && (f & family) != 0; }

        static readonly Dictionary<ulong, string> sCbProxyWhy = new Dictionary<ulong, string>();   // one line per lot and reason

        // CbScan: the live must-load rule of a proxy-born lot (kCloudable = may stay out)
        static int CbProxyMust(Lot lot, ulong id)
        {
            uint fl = CbRow(id);
            if ((fl & CloudedReaderProxyCore.kFlagProxy) == 0) return CloudedCore.kCloudable;
            string why = null;
            if ((fl & CloudedReaderProxyCore.kPxRabbitHole) != 0) { why = RhLiveMust(fl); if (why == null) sRhAnyOut = true; }   // off: live start (readers unbounded); on: docs/370 sec. 68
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
        sealed class RhHeld { public Occupation Job, School; }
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
            for (int i = 0; i < n; i++) if (CbIsProxy(CloudedNative.Id(i), CloudedReaderProxyCore.kPxRabbitHole)) return true;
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

        static void RhReset() { RhHhReset(); sRhHeld.Clear(); sRhSince = 0; sCbProxyWhy.Clear(); sRhAnyOut = false; RhqReset(); }

        // CbStep, once a frame: every held job is rebound once no rabbit-hole row is out and every page-in finished its replay
        static void RhTick()
        {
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
                try
                {
                    CareerManager cm = d.CareerManager;
                    if (cm == null) continue;
                    if (sRhHhParked.ContainsKey(d) && RhHhBind(d)) { RhHhAfterRebind(d); ok++; continue; }   // docs/370 sec. 74: EA's bind step only
                    if (h.Job != null && sRhJob.GetValue(cm) == null) sRhJob.SetValue(cm, h.Job);
                    if (h.School != null && sRhSchool.GetValue(cm) == null) sRhSchool.SetValue(cm, h.School);
                    sRhRebind = true;
                    RhHhAfterRebind(d);
                    try { cm.OnLoadFixup(); } finally { sRhRebind = false; }   // EA's own fixup: binds by owner id, else drops (vanilla)
                    if ((h.Job == null || cm.Occupation == h.Job) && (h.School == null || cm.School == h.School)) ok++;
                    else
                    {   // light key logging: which Sim lost which held job at the rebind (clouded-integ-1205c13 dropped=1 had no name)
                        dropped++;
                        // DiagLine too: ShortcutLog is the in-memory recent log only (sv-rhaway-sp-c1205c dropped=1 again had no name)
                        if (dropped <= 5) { string dl = "cloudedborn: rabbit-hole rebind dropped sim=" + d.FullName + " id=0x" + d.SimDescriptionId.ToString("X16")
                            + " held " + (h.Job != null ? RhOcc(h.Job) : "-") + "/" + (h.School != null ? RhOcc(h.School) : "-") + " now " + RhOcc(cm.Occupation) + "/" + RhOcc(cm.School);
                            ShortcutLog(dl); DiagLine(dl); }
                    }
                }
                catch (Exception x) { dropped++; ShortcutLog("cloudedborn: rabbit-hole rebind threw " + x.GetType().Name + ": " + x.Message); }
            }
            string l = "cloudedborn: rabbit-hole rebind jobs=" + ds.Count + " bound=" + ok + " dropped=" + dropped + (ceiling ? " ceiling" : "");
            ShortcutLog(l);
            DiagLine(l);
            sRhSince = 0;
        }
        static bool sRhRebind;

        // harness: every Sim's job and school (occupation, level, bound rabbit hole) keyed by Sim id. "careers-base" stores it (the
        // first-visit game, every lot loaded = the vanilla control), "careers" compares the born game against it. Kept across world
        // loads (script statics), never saved.
        // Both games are new games of the same .world (PlayFlow), so two EA random effects are left out (docs/370 sec. 77.1,
        // sv-rhaway-prosports-c1205c): Sims without a home lot (townies, services, special households) are generated with new ids on
        // every new game ("regen", never paired), and the household Sims' boss and coworkers are random EA picks made at the join
        // (Career.ChooseCoworkerFromSet / ChooseBossFromSet give a random unemployed NPC the job: "picks"). Residents of a lot, clouded
        // homes included, and household Sims stay strict.
        static Dictionary<ulong, string> sCbCareerBase, sCbCareerBaseRes;
        static Dictionary<ulong, bool> sCbCareerBasePick;   // no HashSet: System.Core is not referenced
        static string CbCareersCheck(bool store)
        {
            Dictionary<ulong, string> now = new Dictionary<ulong, string>(), res = new Dictionary<ulong, string>();
            Dictionary<ulong, bool> pick = new Dictionary<ulong, bool>();
            foreach (Household h in Household.sHouseholdList)
                if (h != null) foreach (SimDescription d in h.AllSimDescriptions)
                        if (d != null && d.CareerManager != null)
                        {
                            now[d.SimDescriptionId] = RhOcc(d.CareerManager.Occupation) + "/" + RhOcc(d.CareerManager.School);
                            if (h.LotHome != null) res[d.SimDescriptionId] = d.FullName;
                            Occupation o = h == Household.ActiveHousehold ? d.CareerManager.Occupation : null;
                            if (o == null) continue;
                            if (o.Boss != null) pick[o.Boss.SimDescriptionId] = true;
                            if (o.Coworkers != null) foreach (SimDescription c in o.Coworkers) if (c != null) pick[c.SimDescriptionId] = true;
                        }
            string held = " held " + sRhHeld.Count;
            if (store) { sCbCareerBase = now; sCbCareerBaseRes = res; sCbCareerBasePick = pick; return "cloudedborn: careers stored " + now.Count + held + " residents " + res.Count + " picks " + pick.Count; }
            if (sCbCareerBase == null) return "cloudedborn: careers REFUSED no baseline";
            int eq = 0, diff = 0, missing = 0, jobs = 0, regen = 0, picks = 0;
            string first = null;
            foreach (KeyValuePair<ulong, string> kv in sCbCareerBase)
            {
                string v, nm;
                if (!now.TryGetValue(kv.Key, out v))
                {
                    if (!sCbCareerBaseRes.TryGetValue(kv.Key, out nm)) { regen++; continue; }
                    missing++;
                    if (first == null) first = " first 0x" + kv.Key.ToString("X16") + " " + nm + " missing";
                    continue;
                }
                if (kv.Value != "-/-") jobs++;
                if (v == kv.Value) eq++;
                else if (sCbCareerBasePick.ContainsKey(kv.Key) || pick.ContainsKey(kv.Key)) picks++;
                else
                {
                    diff++;
                    if (first == null)
                    {   // name + household flag: tells a household loss from an NPC one in the log line itself
                        SimDescription fd = SimDescription.Find(kv.Key);
                        first = " first 0x" + kv.Key.ToString("X16") + (fd == null ? "" : " " + fd.FullName + (fd.Household != null && fd.Household == Household.ActiveHousehold ? " (household)" : ""))
                            + " " + kv.Value + " -> " + v;
                    }
                }
            }
            string l = "cloudedborn: careers equal " + eq + " differs " + diff + " missing " + missing + " jobs " + jobs + held + " regen " + regen + " picks " + picks + (first ?? "");
            DiagLine(l);
            return l;
        }
        static string RhOcc(Occupation o)
        {
            if (o == null) return "-";
            Career c = o as Career;
            GameObject owner = c != null && c.CareerLoc != null ? c.CareerLoc.Owner as GameObject : null;
            ObjectGuid og = owner != null ? owner.ObjectId : c != null && c.CareerLoc == null ? (ObjectGuid)sRhOwner.GetValue(c) : ObjectGuid.InvalidObjectGuid;   // docs/370 sec. 74: a parked job reads its kept owner id
            return o.Guid + ":" + o.CareerLevel + "@" + (og == ObjectGuid.InvalidObjectGuid ? "none" : og.Value.ToString("X"));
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

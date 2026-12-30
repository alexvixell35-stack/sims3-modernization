using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 sec. 69 kCloudedRabbitHoleDeferredQuery (default off; needs kCloudedRabbitHoleLive): a rabbit-hole query pages in only
    // what its caller uses, instead of every out rabbit-hole row (sec. 68 (b)).
    //   records: the mark writes one record per rabbit hole of a proxy row into the skip list (object id, type key, position);
    //       the object id survives a page-in (stream create restores it, docs/51 V-613-1 / V-613-3).
    //   class 1 count: CountGlobalObjects = loaded + records (exact); exists sites (GetObjects, caller in the table) page in one lot
    //       only when nothing loaded matches.
    //   class 3 pick: the hooked pick helpers run the pick on loaded objects + records and page in only the winner's lot.
    //   class 2 / 4 and every caller not in the table: page in every out row, as sec. 68 (fail closed).
    // Records missing, unreadable or incomplete (an out rabbit-hole row with none, an unknown type key) = fail closed.
    // The result is the vanilla result for every caller (household, selected and unknown Sims included): no scope rule needed.
    public static partial class Fixes
    {
        static bool RhqOn() { return RhLiveOn() && Instantiator.kCloudedRabbitHoleDeferredQuery; }

        sealed class RhqRec { public ulong Lot, Obj, Guid; public Type Type; public Vector3 Pos; public Vector3 Tag = Vector3.Invalid; }   // Guid = RabbitHoleType, Pos = proxy position, Tag = EA's map-tag draw point at the mark (sec. 62.7)
        static List<RhqRec> sRhqRecs;          // null = not read this world
        static bool sRhqBad;                   // records unusable this world: fail closed
        static readonly Dictionary<string, int[]> sRhqSites = new Dictionary<string, int[]>();   // site -> calls, page-ins, class
        static readonly int[] sRhqClass = new int[CloudedRhQueryCore.kClasses * 2];   // per class: calls, page-ins
        static bool tRhqPass;   // inside a hooked helper (sim thread only; the game's Mono has no thread statics): inner queries pass through

        static void RhqReset() { MtReset(); sRhqPend = null; sRhqRoute = null; sRhqLookups = sRhqLookupUs = 0; sRhqRecs = null; sRhqBad = false; sRhqSites.Clear(); Array.Clear(sRhqClass, 0, sRhqClass.Length); }

        // ---- mark: proxy rows with rabbit holes are collected per row (CbMark), the records written once before the list closes ----
        // sec. 69.4: one record per rabbit hole of the WORLD (not only proxy rows), in the engine's global query order at the mark
        // (Query_GetObjects walks a hash map by id bucket, head-insert per bucket, docs/51 I-370-56d): the record index is the
        // candidate's rank, so a pick can rebuild the marking session's order for loaded and out candidates alike. Records of rows
        // that are not out are skipped at use. A combo piece (created out of world) is recorded under its combo's lot.
        static readonly Dictionary<ulong, bool> sRhqMarkRows = new Dictionary<ulong, bool>();
        static void RhRecMark(Lot lot) { if (RhqOn()) sRhqMarkRows[lot.LotId] = true; }
        static void RhRecMarkAll()
        {
            if (!RhqOn() || sRhqMarkRows.Count == 0) return;
            sRhqMarkRows.Clear();
            try
            {
                foreach (RabbitHole rh in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                {
                    if (rh == null) continue;
                    RabbitHole px = rh.RabbitHoleProxy ?? rh;
                    Lot lot = px.LotCurrent;
                    if (lot == null) continue;
                    ulong id = rh.ObjectId.Value, g = (ulong)rh.Guid;
                    Vector3 p = rh is IStation ? rh.Position : px.Position;   // EA's closest pick reads the proxy, the station lookup the station
                    uint key = CloudedRhQueryCore.TypeHash(rh.GetType().FullName);
                    if (CloudedIc.Mark(7, Lo(lot.LotId), Hi(lot.LotId), Lo(id), Hi(id), key, Lo(g)) <= 0) return;
                    CloudedIc.Mark(8, Lo(lot.LotId), Hi(lot.LotId), CloudedRhQueryCore.FloatBits(p.x), CloudedRhQueryCore.FloatBits(p.y), CloudedRhQueryCore.FloatBits(p.z), Hi(g));
                    MtMarkTag(lot.LotId, rh);   // sec. 62.7: EA's own map-tag draw point while the object is in
                }
                MtMarkShells();   // sec. 62.7: shells after every rabbit hole (rabbit-hole record ranks unchanged), then the marker
            }
            catch (Exception x) { ShortcutLog("rhquery: mark threw " + x.GetType().Name); }
        }

        // ---- records of this world's skip list (read once; rows paged in since are skipped at use) ----
        static List<RhqRec> RhqRecs()
        {
            if (sRhqBad) return null;
            if (sRhqRecs != null) return sRhqRecs;
            try
            {
                Dictionary<uint, Type> types = new Dictionary<uint, Type>();
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type[] ts;
                    try { ts = a.GetTypes(); } catch (ReflectionTypeLoadException x) { ts = x.Types; }
                    foreach (Type t in ts) if (t != null && (typeof(RabbitHole).IsAssignableFrom(t) || typeof(Shell).IsAssignableFrom(t))) types[CloudedRhQueryCore.TypeHash(t.FullName)] = t;
                }
                List<RhqRec> r = new List<RhqRec>();
                List<RhqRec> shells = new List<RhqRec>();   // sec. 62.7: shell records follow the rabbit holes; kept apart (ranks are rabbit-hole only)
                bool shellsMarked = false;
                int n = (int)CloudedIc.RhRec(-1, 0);
                for (int i = 0; i < n; i++)
                {
                    RhqRec e = new RhqRec();
                    e.Lot = CloudedIc.RhRec(i, 0) | (ulong)CloudedIc.RhRec(i, 1) << 32;
                    e.Obj = CloudedIc.RhRec(i, 2) | (ulong)CloudedIc.RhRec(i, 3) << 32;
                    uint key = CloudedIc.RhRec(i, 4);
                    if (key == CloudedMapTagCore.kShellsMarkedKey && e.Lot == CloudedMapTagCore.kShellsMarkedLot) { shellsMarked = true; continue; }
                    if (!types.TryGetValue(key, out e.Type)) { sRhqBad = true; ShortcutLog("rhquery: record type unknown, fail closed"); return null; }
                    e.Guid = CloudedIc.RhRec(i, 5) | (ulong)CloudedIc.RhRec(i, 9) << 32;
                    e.Pos = new Vector3(CloudedRhQueryCore.BitsFloat(CloudedIc.RhRec(i, 6)), CloudedRhQueryCore.BitsFloat(CloudedIc.RhRec(i, 7)), CloudedRhQueryCore.BitsFloat(CloudedIc.RhRec(i, 8)));
                    if (CloudedIc.RhRec(i, 13) == 1)   // sec. 62.7: EA's draw point at the mark (old native or old list: 0 = none)
                        e.Tag = new Vector3(CloudedRhQueryCore.BitsFloat(CloudedIc.RhRec(i, 10)), CloudedRhQueryCore.BitsFloat(CloudedIc.RhRec(i, 11)), CloudedRhQueryCore.BitsFloat(CloudedIc.RhRec(i, 12)));
                    (typeof(Shell).IsAssignableFrom(e.Type) ? shells : r).Add(e);
                }
                sMtShellRecs = shellsMarked ? shells : null;
                sRhqRecs = r;
                string l = "cloudedborn: rhquery records " + r.Count;
                ShortcutLog(l); DiagLine(l);
                return r;
            }
            catch (Exception x) { sRhqBad = true; ShortcutLog("rhquery: records threw " + x.GetType().Name + ", fail closed"); return null; }
        }

        // the records of the rows still out whose type answers t (and RabbitHoleType g unless Any); null = unusable: fail closed
        static List<RhqRec> RhqOut(Type t) { return RhqOut(t, RabbitHoleType.Any); }
        static List<RhqRec> RhqOut(Type t, RabbitHoleType g)
        {
            List<RhqRec> all = RhqRecs();
            if (all == null) return null;
            Dictionary<ulong, bool> rows = new Dictionary<ulong, bool>();
            int c = CbCount();
            for (int i = 0; i < c; i++) { ulong id = CloudedIc.Id(i); if (CbIsProxy(id, CloudedReaderProxyCore.kPxRabbitHole)) rows[id] = false; }
            List<RhqRec> r = new List<RhqRec>();
            foreach (RhqRec e in all)
            {
                if (!rows.ContainsKey(e.Lot)) continue;
                rows[e.Lot] = true;
                if (t.IsAssignableFrom(e.Type) && (g == RabbitHoleType.Any || e.Guid == (ulong)g)) r.Add(e);
            }
            int with = 0;
            foreach (bool b in rows.Values) if (b) with++;
            return CloudedRhQueryCore.Complete(rows.Count, with) ? r : null;
        }

        static void RhqNote(int cls, string site, int pageins)
        {
            if (cls < 0 || cls >= CloudedRhQueryCore.kClasses) cls = 0;
            sRhqClass[cls * 2]++; sRhqClass[cls * 2 + 1] += pageins;
            int[] s;
            if (!sRhqSites.TryGetValue(site, out s))
            {
                sRhqSites[site] = s = new int[3];
                string l = "cloudedborn: rhquery: class=" + cls + " site=" + site + " pagein=" + pageins;   // first call per site only
                ShortcutLog(l); DiagLine(l);
            }
            s[0]++; s[1] += pageins; s[2] = cls;
        }

        // the caller's site, timed (sec. 69.4 item 5: the stack read on each query while rabbit-hole lots are out; rhqstats prints
        // lookups and total us; if it matters, per-caller hooks set the site instead, as the station hook does)
        static long sRhqLookups, sRhqLookupUs;
        static string RhqCaller()
        {
            uint t0 = SrcNowUs();
            string s = RhqCallerWalk();
            sRhqLookupUs += unchecked(SrcNowUs() - t0); sRhqLookups++;
            return s;
        }

        // the first frame outside the query wrappers and our hooks: "<type>.<method>"
        static string RhqCallerWalk()
        {
            try
            {
                for (int i = 1; i < 12; i++)
                {
                    MethodBase m = new StackFrame(i, false).GetMethod();
                    if (m == null) return "?";
                    Type d = m.DeclaringType;
                    if (d == null) continue;
                    string ns = d.FullName;
                    if (ns.StartsWith("Ts3Fixes.") || ns == "Sims3.SimIFace.Queries" || ns == "Sims3.Gameplay.Queries" || ns == "ScriptCore.Queries") continue;
                    if (d == typeof(RabbitHole) && m.Name.StartsWith("Get") && m.Name.Contains("RabbitHole")) continue;   // the helpers: their caller decides
                    return ns + "." + m.Name;
                }
            }
            catch (Exception) { }
            return "?";
        }

        static bool RhqPageOne(ulong lot, string why)
        {
            bool ok = CbPageIn(lot, why);
            if (ok) PatchCounters()[6007]++;
            sRhAnyOut = CbRhOut();
            return ok;
        }

        // GetObjects(Type) of a rabbit-hole type with rows out: true = handled (no page-in of every row)
        // false = not handled: the caller pages in (RhqNarrow) and notes site / cls with the page-ins
        static bool RhqObjects(Type t, ref string site, ref int cls)
        {
            if (cls == CloudedRhQueryCore.kPad || cls == CloudedRhQueryCore.kPadDraw) { site += " (pad fallback)"; cls = CloudedRhQueryCore.kUnknown; }
            if (cls != CloudedRhQueryCore.kCount) return false;
            List<RhqRec> outs = RhqOut(t);
            if (outs == null) { site += " (records)"; cls = CloudedRhQueryCore.kUnknown; return false; }
            int loaded = (int)RhLiveQueryHook.CountOrig(t);
            int k = CloudedRhQueryCore.ExistsPick(loaded, outs.Count);
            RhqNote(cls, site, k >= 0 && RhqPageOne(outs[k].Lot, "query exists " + t.Name) ? 1 : 0);
            return true;
        }

        static int RhOutRows()
        {
            int n = 0, c = CbCount();
            for (int i = 0; i < c; i++) if (CbIsProxy(CloudedIc.Id(i), CloudedReaderProxyCore.kPxRabbitHole)) n++;
            return n;
        }

        // CountGlobalObjects(Type): loaded + records, no page-in; -1 = records unusable (fail closed)
        static int RhqCount(Type t)
        {
            List<RhqRec> outs = RhqOut(t);
            if (outs == null) return -1;
            RhqNote(CloudedRhQueryCore.kCount, "count " + t.Name, 0);
            return outs.Count;
        }

        // the rows to page in for a query of t (RabbitHoleType g): only rows holding a matching record (exact: no other row adds to
        // the result); every out rabbit-hole row when the records are unusable (sec. 68). Returns the page-ins.
        static int RhqNarrow(Type t, RabbitHoleType g, string why)
        {
            List<RhqRec> outs = RhqOut(t, g);
            int before = RhOutRows();
            if (outs == null) RhPageRows(f => true, why);
            else
            {
                Dictionary<ulong, bool> lots = new Dictionary<ulong, bool>();
                foreach (RhqRec e in outs) lots[e.Lot] = true;
                foreach (ulong lot in lots.Keys) RhqPageOne(lot, why);
            }
            sRhAnyOut = CbRhOut();
            return before - RhOutRows();
        }

        static void ApplyCloudedRhQuery()
        {
            // class 1 sites (docs/370 sec. 69.1): the caller only tests "any?" (verified in the decompiled body)
            CloudedRhQueryCore.Site("Sims3.Gameplay.Actors.Sim+GoShopping+Definition.Test", CloudedRhQueryCore.kCount);
            CloudedRhQueryCore.Site("Sims3.Gameplay.Actors.Sim+GoToBookstore+Definition.Test", CloudedRhQueryCore.kCount);
            CloudedRhQueryCore.Site("Sims3.Gameplay.ActorSystems.Pregnancy+TakeToHospital+Definition.Test", CloudedRhQueryCore.kCount);
            CloudedRhQueryCore.Site("Sims3.Gameplay.Careers.AfterschoolActivity.WorldHasSchoolRabbitHole", CloudedRhQueryCore.kCount);
            // sec. 69.4 pick-one sites: query (or a copy), then one RandomUtil draw over all of it, only the drawn slot read, no RNG
            // draw and no other rabbit-hole query between (verified in each decompiled body)
            foreach (string s in new string[] {
                "Sims3.Gameplay.Objects.HobbiesSkills.Inventing.DrillHole.TriggerConvictEscape",   // Hideout (freed convict reward)
                "Sims3.Gameplay.Objects.RabbitHoles.Theatre.ForceShowAtRandomTheatre",
                "Sims3.Gameplay.Actors.Sim+GoShopping.Run",           // H3 Clothing + Grocery joined
                "Sims3.Gameplay.Actors.Sim+GoToBookstore.Run",        // H3 Bookstore
                "Sims3.Gameplay.Actors.Sim+GoToTheatre.Run",          // H3 Theatre
                "Sims3.Gameplay.Actors.Sim.SetDefaultGraduatedStateIfNeccessary",   // ISchoolRabbitHole (alma mater name)
                "Sims3.Gameplay.Careers.School.FinishWorking",        // IFieldTrippable (field trip)
                "Sims3.Gameplay.Objects.Coupon.GetStoreForCouponType",   // IBookstore / IGrocery / IDaySpa (own GetInt(0, n - 1))
                "Sims3.Gameplay.Objects.DaySpaCoupon.CreateCoupon",
                "Sims3.Gameplay.Rewards.RewardsManager+OccupationRewardInfo+OccupationRewardInfoHelper.StartCelebration",   // H3 CityHall
                "Sims3.Gameplay.Rewards.RewardsManager+OccupationRewardInfo.Deliver",   // H3 CityHall
                "Sims3.Gameplay.Services.GrimReaperSituation.AddGraveToRandomMausoleum",
                "Sims3.Gameplay.StoryProgression.KillSim.KillSimExecute",
                "Sims3.Gameplay.StoryProgression.KillRoommate.KillSimExecute",
                "Sims3.Gameplay.TimeTravel.FutureDescendantService+FutureDescendantHouseholdInfo.KillDescendant",
                "Sims3.Gameplay.Situations.PoliceBreakJuiceKeggerPartySituation+CreateCopAndRoute.Init",
                "Sims3.Gameplay.Situations.PoliceBreakTeenPartySituation+CreateCopAndRoute.Init",
                "Sims3.Gameplay.Situations.SimArrestSituation+CreateCopAndRoute.Init",
                "Sims3.Gameplay.Situations.PromSituation.FindValidLocation",
                "Sims3.Gameplay.Socializing.Secrets.GetFormatedString",   // any RabbitHole
                "Sims3.Gameplay.Tutorial.IntroTutorial.TutorialOverEvents",   // IStadium / ITheatre / ShoppingRabbitHole
            }) CloudedRhQueryCore.Site(s, CloudedRhQueryCore.kPad);
            CloudedRhQueryCore.Site("Sims3.Gameplay.Situations.BarBrawlSituation.CallPoliceAndJoinBrawl", CloudedRhQueryCore.kPadDraw);   // draw, result unused
            CloudedRhQueryCore.Site("Sims3.Gameplay.Abstracts.RabbitHole.InitAmbientSounds", CloudedRhQueryCore.kAway);   // rerun-open-1209: exact not-there (CloudedRhQueryCore.ExactNotThere)
            // kCloudedRhqLength's class 1 Length sites: ApplyCloudedRhqLengthTuned (Fixes.ApplyTuned), here the tuning read false
            sRhqJoin["Sims3.Gameplay.Actors.Sim+GoShopping.Run"] = new RabbitHoleType[] { RabbitHoleType.Clothing, RabbitHoleType.Grocery };
            Patch(typeof(SimRoutingComponent), "CheckAndUpdateRouteForStations", typeof(RhqStationHook), "StationsHook", "StationsOrig");
            Patch(typeof(Sims3.SimIFace.Queries), "CountObjects", new Type[] { typeof(Type) }, typeof(RhLiveQueryHook), "CountObjHook", "CountObjOrig");
            Patch(typeof(RabbitHole), "GetRabbitHolesOfType", typeof(RhqHelperHook), "OfTypeHook", "OfTypeOrig");
            Patch(typeof(RabbitHole), "GetClosestRabbitHoleOfType", typeof(RhqHelperHook), "ClosestHook", "ClosestOrig");
        }

        // docs/370 §133 class 1 (kCloudedRhqLength, default off; RUN FIRST gate: build only pays if the rhquery run shows lookups
        // cost): these sites read only the array Length [verified, decompiled 1.67: Subway.cs:706 / :943 `Length > 1`, School.cs:2435
        // `Length == 0`], so the null-padded answer (loaded objects in their slots, nulls for out records) is exact and pages nothing
        // in. Opportunity.CheckRequirement stays paging in: it removes the workplace, filters by type name and university (reads each).
        // Fixes.ApplyTuned: until 2026-12-08 this sat in ApplyCloudedRhQuery (Apply), where the tuning read false, so the sites were
        // never registered (tools/apply-tuning-gate.ts). No key is shared with ApplyCloudedRhQuery's or RhAway's sites.
        static void ApplyCloudedRhqLengthTuned()
        {
            if (!Instantiator.kCloudedRhqLength) return;
            string[] sites = {
                "Sims3.Gameplay.Objects.RabbitHoles.Subway+TravelTo+Definition.Test",
                "Sims3.Gameplay.Objects.RabbitHoles.Subway+TravelToWith+Definition.Test",
                "Sims3.Gameplay.Careers.School.ShowGraduationMessageCallback",
            };
            foreach (string s in sites) CloudedRhQueryCore.Site(s, CloudedRhQueryCore.kPadDraw);
            TunedLog("kCloudedRhqLength", true, sites.Length + " Length-only query sites");
        }

        // CloudedRhQueryCore.NotThere's household guard, read only for an exact not-there site: an active-household Sim on an out lot
        // (or an unreadable household) keeps EA's page-in
        static bool RhqHhOnOut(int cls, string site)
        {
            if (cls != CloudedRhQueryCore.kAway || !CloudedRhQueryCore.ExactNotThere(site)) return false;
            try
            {
                Sims3.Gameplay.CAS.Household h = Sims3.Gameplay.CAS.Household.ActiveHousehold;
                if (h == null || h.Sims == null) return false;   // no selectable Sim yet (world load): nothing to start
                foreach (Sim s in h.Sims) { Lot l = s == null ? null : s.LotCurrent; if (l != null && !l.IsWorldLot && CbIndex(l.LotId) >= 0) return true; }
                return false;
            }
            catch (Exception) { return true; }
        }

        static bool RhqLive() { return RhqOn() && sRhAnyOut && !sRhPaging && !tRhqPass && !OnWorker(); }

        public static class RhqHelperHook
        {
            // H3: class 1 callers get loaded matches, or one lot paged in; every other caller pages in only rows with that type
            public static List<RabbitHole> OfTypeHook(RabbitHoleType t)
            {
                if (sRhqPend != null && !tRhqPass && RhqOn())   // second half of a joined pick: answered even when no row is out any more
                {
                    RhqPend p = sRhqPend;
                    sRhqPend = null;
                    if (p.Type == t && p.Site == RhqCaller()) return RhqFill(p.Winner, p.Count);
                }
                if (!RhqLive()) return OfTypeOrig(t);
                if (t == RabbitHoleType.CityHall && MtCityHallServed())   // sec. 62.7: Reset's City Hall query answered from the records
                {
                    tRhqPass = true;
                    try { RhqNote(CloudedRhQueryCore.kAll, "maptag reset cityhall (records)", 0); return OfTypeOrig(t); }
                    finally { tRhqPass = false; }
                }
                string site = RhqCaller();
                int cls = CloudedRhQueryCore.Classify(site), n = 0;
                tRhqPass = true;
                try
                {
                    if (cls == CloudedRhQueryCore.kPad)
                    {
                        List<RabbitHole> pl = RhqPadH3(t, site);
                        if (pl != null) return pl;
                        site += " (pad fallback)"; cls = CloudedRhQueryCore.kUnknown;
                    }
                    if (CloudedRhQueryCore.NotThere(cls, site, RhAwayOn(), RhqHhOnOut(cls, site))) { RhqNote(CloudedRhQueryCore.kAway, site, 0); return OfTypeOrig(t); }   // docs/376 sec. 11.1: not there
                    List<RhqRec> outs = RhqOut(typeof(RabbitHole), t);
                    if (cls == CloudedRhQueryCore.kCount && outs != null)
                    {
                        List<RabbitHole> l = OfTypeOrig(t);
                        int k = CloudedRhQueryCore.ExistsPick(l.Count, outs.Count);
                        if (k < 0) { RhqNote(cls, site, 0); return l; }
                        n = RhqPageOne(outs[k].Lot, "query exists " + t) ? 1 : 0;
                    }
                    else { if (cls == CloudedRhQueryCore.kCount) cls = CloudedRhQueryCore.kUnknown; n = RhqNarrow(typeof(RabbitHole), t, "query type " + t); }
                    RhqNote(cls, site, n);
                    return OfTypeOrig(t);
                }
                finally { tRhqPass = false; }
            }
            public static List<RabbitHole> OfTypeOrig(RabbitHoleType t) { return null; }

            // H4: the closest pick on loaded proxies + records; only the winner's lot pages in, then EA's body picks it
            public static RabbitHole ClosestHook(RabbitHoleType t, Vector3 pos)
            {
                if (!RhqLive()) return ClosestOrig(t, pos);
                string site = RhqCaller();
                tRhqPass = true;
                try
                {
                    List<RhqRec> outs = RhqOut(typeof(RabbitHole), t);
                    int n;
                    if (outs == null) n = RhqNarrow(typeof(RabbitHole), t, "query closest " + t);
                    else
                    {
                        float best = float.MaxValue;
                        foreach (RabbitHole rh in OfTypeOrig(t))
                            if (rh != null && rh.RabbitHoleProxy != null) best = Math.Min(best, (rh.RabbitHoleProxy.Position - pos).LengthSqr());
                        float[] d = new float[outs.Count];
                        for (int i = 0; i < d.Length; i++) d[i] = (outs[i].Pos - pos).LengthSqr();
                        int k = CloudedRhQueryCore.PickClosest(best, d);
                        n = k >= 0 && RhqPageOne(outs[k].Lot, "query closest " + t) ? 1 : 0;
                    }
                    RhqNote(outs == null ? CloudedRhQueryCore.kUnknown : CloudedRhQueryCore.kPick, site, n);
                    return ClosestOrig(t, pos);
                }
                finally { tRhqPass = false; }
            }
            public static RabbitHole ClosestOrig(RabbitHoleType t, Vector3 pos) { return null; }
        }

        // ---- sec. 69.4 pick-one sites (kPad): the caller takes the query (or a copy) and draws once with RandomUtil.GetInt(0, n - 1)
        // (none for n == 1), reading only the drawn slot [verified per site, docs/370 sec. 69.4]. The answer has the vanilla length n
        // (loaded + out candidates in the mark's query order); the draw is peeked (script RNG saved, the caller's own GetInt, the
        // winner's lot paged in, RNG put back: the page-in's own draws are undone too), and every slot holds the winner, so the
        // caller's real draw lands on it whatever slot it picks. kPadDraw (result unused): loaded objects in their slots, nulls for
        // out ones, no page-in. null = cannot (records, order, RNG): the caller narrows as before.
        static int sRhqRngType = -1;   // 1 = RandomGen draws from the engine (ScriptCore.Random), 0 = not (no peek)

        // the candidates of t (RabbitHoleType g) in the mark's order: loaded objects and out records; null = cannot order
        static List<object> RhqOrdered(System.Collections.IEnumerable loaded, Type t, RabbitHoleType g)
        {
            List<RhqRec> all = RhqRecs(), outs = all != null ? RhqOut(t, g) : null;
            if (outs == null) return null;
            Dictionary<ulong, int> rank = new Dictionary<ulong, int>();
            for (int i = 0; i < all.Count; i++) rank[all[i].Obj] = i;
            List<object> c = new List<object>();
            List<int> r = new List<int>();
            int k;
            foreach (object o in loaded)
            {
                IGameObject go = o as IGameObject;
                if (go == null || !rank.TryGetValue(go.ObjectId.Value, out k)) return null;   // new since the mark, or not a rabbit hole
                c.Add(o); r.Add(k);
            }
            foreach (RhqRec e in outs) { c.Add(e); r.Add(rank[e.Obj]); }
            int[] ord = CloudedRhQueryCore.OrderByRank(r.ToArray());
            if (ord == null) return null;
            List<object> s = new List<object>(c.Count);
            foreach (int i in ord) s.Add(c[i]);
            return s;
        }

        // the drawn candidate as a live object (its lot paged in when out); null = cannot. RNG state unchanged on return.
        static object RhqPadWinner(List<object> c, Type t, string site)
        {
            if (c.Count == 0) return null;
            bool draw = CloudedRhQueryCore.Draws(c.Count);
            if (!draw && !(c[0] is RhqRec)) return c[0];   // one loaded candidate: EA returns it, nothing to page in
            if (sRhqRngType < 0)
            {
                try
                {
                    object g = typeof(RandomGen).GetField("gRandomGen", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                    sRhqRngType = g != null && g.GetType().FullName == "ScriptCore.Random" ? 1 : 0;
                }
                catch (Exception) { sRhqRngType = 0; }
            }
            bool held;
            try { held = sRhqRngType == 1 && CloudedIc.Rng(1) == 1; }
            catch (Exception) { sRhqRngType = 0; held = false; }   // native without the Rng IC
            if (!held) return draw ? null : RhqLiveOf(c[0], t);   // one out candidate: no draw to keep, the page-in's own draws stay (as sec. 68)
            try { return RhqLiveOf(c[draw ? Sims3.Gameplay.Core.RandomUtil.GetInt(0, c.Count - 1) : 0], t); }
            finally { CloudedIc.Rng(2); }
        }

        static object RhqLiveOf(object o, Type t)
        {
            RhqRec e = o as RhqRec;
            if (e == null) return o;
            if (!RhqPageOne(e.Lot, "pick " + t.Name)) return null;
            object w = GameObject.GetObject(new ObjectGuid(e.Obj));
            return w != null && t.IsInstanceOfType(w) ? w : null;
        }

        static Array RhqPadObjects(Type t, string site, int cls)
        {
            if (cls != CloudedRhQueryCore.kPad && cls != CloudedRhQueryCore.kPadDraw) return null;
            List<object> c = RhqOrdered(RhLiveQueryHook.GetObjectsOrig(t), t, RabbitHoleType.Any);
            if (c == null) return null;
            Array a = Array.CreateInstance(t, c.Count);
            int before = RhOutRows();
            if (cls == CloudedRhQueryCore.kPadDraw) { for (int i = 0; i < c.Count; i++) if (!(c[i] is RhqRec)) a.SetValue(c[i], i); }
            else
            {
                object w = RhqPadWinner(c, t, site);
                if (w == null && c.Count > 0) return null;
                for (int i = 0; i < c.Count; i++) a.SetValue(w, i);
            }
            RhqNote(cls, site, before - RhOutRows());
            return a;
        }

        // H3 GetRabbitHolesOfType at a kPad site; Sim.GoShopping.Run joins two (Clothing then Grocery) before its one draw
        static RhqPend sRhqPend;   // the second half of a joined pick: same site, the next type, the winner already drawn
        sealed class RhqPend { public string Site; public RabbitHoleType Type; public object Winner; public int Count; }
        static readonly Dictionary<string, RabbitHoleType[]> sRhqJoin = new Dictionary<string, RabbitHoleType[]>();

        static List<RabbitHole> RhqPadH3(RabbitHoleType t, string site)
        {
            sRhqPend = null;
            RabbitHoleType[] join;
            if (!sRhqJoin.TryGetValue(site, out join) || join[0] != t) join = new RabbitHoleType[] { t };
            List<object> all = new List<object>();
            int first = 0;
            for (int j = 0; j < join.Length; j++)
            {
                List<object> c = RhqOrdered(RhqHelperHook.OfTypeOrig(join[j]), typeof(RabbitHole), join[j]);
                if (c == null) return null;
                if (j == 0) first = c.Count;
                all.AddRange(c);
            }
            int before = RhOutRows();
            object w = RhqPadWinner(all, typeof(RabbitHole), site);
            if (w == null && all.Count > 0) return null;
            if (join.Length > 1) sRhqPend = new RhqPend { Site = site, Type = join[1], Winner = w, Count = all.Count - first };
            RhqNote(CloudedRhQueryCore.kPad, site, before - RhOutRows());
            return RhqFill(w, first);
        }

        static List<RabbitHole> RhqFill(object w, int n)
        {
            List<RabbitHole> l = new List<RabbitHole>(n);
            for (int i = 0; i < n; i++) l.Add((RabbitHole)w);
            return l;
        }

        // ---- sec. 69.4 route station lookup (SimRoutingComponent.CheckAndUpdateRouteForStations, every route plan with subway /
        // hover-train planning): the caller hook names the route (no stack read); the query answers from loaded stations +
        // records. Out stations that win neither end stay out (they lose EA's loop); an out winner pages in only when the body
        // then builds the station route (the Sim boards there); when the body would return anyway, the answer is empty (it
        // returns at the same test). A tie at a minimum with an out record falls back to the narrowed page-in.
        static Route sRhqRoute;   // set by StationsHook around EA's body (sim thread)
        static ObjectGuid sRhqRouteTask;   // the task that set it: the body can yield (vehicle destroy), another task must not read it

        public static class RhqStationHook
        {
            public static void StationsHook(Route r)
            {
                if (!RhqLive()) { StationsOrig(r); return; }
                sRhqRoute = r; sRhqRouteTask = Simulator.CurrentTask;
                try { StationsOrig(r); } finally { sRhqRoute = null; }
            }
            public static void StationsOrig(Route r) { }
        }

        // null = not answered here (records unusable, tie, no Sim): the caller narrows as before
        static Array RhqStations(Type type, out int pageins)
        {
            pageins = 0;
            Route r = sRhqRoute;
            if (Simulator.CurrentTask != sRhqRouteTask) return null;   // another task's IStation query while the hooked body yields
            Sim sim = r != null && r.Follower != null ? r.Follower.Target as Sim : null;
            List<RhqRec> outs = sim != null ? RhqOut(type) : null;
            if (outs == null) return null;
            Array loaded = RhLiveQueryHook.GetObjectsOrig(type);
            if (outs.Count == 0) return loaded;
            Vector3 s = r.GetCurrentStartPoint(), d = r.GetDestPoint();
            float ls = float.MaxValue, ld = float.MaxValue;
            foreach (object o in loaded)
            {
                IStation st = o as IStation;
                if (st == null) continue;
                float a = (st.Position - s).Length(), b = (st.Position - d).Length();
                if (a < ls) ls = a;
                if (b < ld) ld = b;
            }
            float[] os = new float[outs.Count], od = new float[outs.Count];
            for (int i = 0; i < os.Length; i++) { os[i] = (outs[i].Pos - s).Length(); od[i] = (outs[i].Pos - d).Length(); }
            int ks = CloudedRhQueryCore.StationWin(ls, os), kd = CloudedRhQueryCore.StationWin(ld, od);
            if (ks == -2 || kd == -2) return null;
            if (ks < 0 && kd < 0) return loaded;
            bool same = ks >= 0 && kd >= 0 && outs[ks].Obj == outs[kd].Obj;   // a loaded and an out station are never the same
            bool hover = sim.CurrentInteraction is IHoverTrainStationInteraction;
            if (!CloudedRhQueryCore.StationProceeds(true, same, ks < 0 ? ls : os[ks], kd < 0 ? ld : od[kd], r.GetDistanceRemaining(), SimRoutingComponent.DistanceMustSaveInOrderToUseSubway, hover))
                return Array.CreateInstance(type, 0);
            if (ks >= 0 && RhqPageOne(outs[ks].Lot, "station start")) pageins++;
            if (kd >= 0 && outs[kd].Lot != (ks >= 0 ? outs[ks].Lot : 0UL) && RhqPageOne(outs[kd].Lot, "station dest")) pageins++;
            return RhLiveQueryHook.GetObjectsOrig(type);
        }

        static string RhqStats()
        {
            string s = "cloudedborn: rhqstats on " + RhqOn() + " records " + (sRhqRecs == null ? (sRhqBad ? "bad" : "unread") : sRhqRecs.Count.ToString());
            string[] names = { "unknown", "count", "serve", "pick", "all", "pad", "paddraw", "station", "away" };
            s += " lookups " + sRhqLookups + "/" + sRhqLookupUs + "us";
            for (int c = 0; c < CloudedRhQueryCore.kClasses; c++) s += " " + names[c] + " " + sRhqClass[c * 2] + "/" + sRhqClass[c * 2 + 1];
            int shown = 0;
            foreach (KeyValuePair<string, int[]> kv in sRhqSites)
                if (shown++ < 24) s += " | " + kv.Key + " c" + kv.Value[2] + " n" + kv.Value[0] + " p" + kv.Value[1];
            DiagLine(s);   // ts3native.log: the queue reads the per-class drop back
            return s;
        }
    }
}

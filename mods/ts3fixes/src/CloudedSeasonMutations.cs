using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // docs/370 §161 (study: docs/clouded-mutations-seasons.md, ids M1-M18): world / calendar mutations a paged-out lot misses.
    //   M18 (always on with cloudedborn, exactness): EA's lot type change (Edit Town, resort conversion and purchase, build-mode
    //        resort) finds the objects the new type forbids with lot.GetObjects and deletes them. A paged-out lot has none, so they
    //        came back at page-in. EditTownModel.ChangeLotTypeHelper (both ChangeLotType paths and every caller go through it before
    //        any change) now pages the lot in first: EA then sees the lot as vanilla does. Counters 6090 page-ins, 6091 still out (must 0).
    //   M4  (always on, only narrows re-cloud): a festival lot (SeasonalLotMarker on it, or the kEP8_Festival sub type) is refused
    //        by re-cloud ("recloud refused lot=..: festival ..."); Lot.Name and the venue type read the marker live. Counter 6092.
    //        That also closes M1-M3, M5 and M17 for re-cloud (no festival lot is ever re-clouded).
    //   kCloudedSeasonReplay (default off), page-in steps from a memory-only log of kSeasonTransition and kWorldFreezingOrMelting
    //   events (this session, never saved; no mod data in saves):
    //   M2/M5 born festival page-in: a season change + 3:00 since the mark = vanilla's kick: EA's IsKickNeeded (notification,
    //        kFestivalStarted, venue preferences), then UpdateSeason, then ChangeSeason's egg-hunt step (Sims part skipped: no Sim on
    //        a just-paged-in lot is reset or sent home). EggHuntController.RefreshEggs on a paged-out lot pages it in first.
    //   M6 wildflowers fade (a Winter transition since t0), M8 leaf piles rot (any transition), M13 face-paint booths take the
    //        current season's parts (any transition; one draw, random-equal), M12 snowmen / igloos get each missed freeze / melt
    //        event in order (EA's handler), M10 World.LotSnowUpdate. All by EA's own private methods.
    // Household / selected / unknown: the household lot never clouds; the active household's lot and an unknown scope (no active
    // household) are skipped and logged. No Sim is touched except EA's own kick events to the active household (vanilla's 3:00).
    public static partial class Fixes
    {
        const int kSmTypeIn = 6090, kSmTypeOut = 6091, kSmFestRefused = 6092, kSmKick = 6093, kSmEggs = 6094, kSmFlowers = 6095,
            kSmPiles = 6096, kSmMelt = 6097, kSmBooths = 6098, kSmSnow = 6099;
        const int kSmLogMax = 4096;
        static readonly List<long> sSmSeasonT = new List<long>(), sSmMeltT = new List<long>();
        static readonly List<int> sSmSeasonS = new List<int>(), sSmSeasonP = new List<int>();   // P: the season each transition ended (docs/370 §54.8, docs/408)
        static readonly List<float> sSmMeltA = new List<float>();
        static EventListener sSmSeasonL, sSmMeltL;
        static long sSmLogStart;   // docs/370 §54.8: the clock when the log began; earlier times are unknown (season jump collapses to today)

        // CbWorldLoaded: this world's log starts empty; listeners only while the switch is on
        static void SmWorldLoaded()
        {
            sSmPend.Clear();   // lot ids repeat across saves of one town: a pending cleanup must not reach the next world's lot
            sSmSeasonT.Clear(); sSmSeasonS.Clear(); sSmSeasonP.Clear(); sSmMeltT.Clear(); sSmMeltA.Clear();
            try { if (sSmSeasonL != null) EventTracker.RemoveListener(sSmSeasonL); if (sSmMeltL != null) EventTracker.RemoveListener(sSmMeltL); } catch (Exception) { }
            sSmSeasonL = sSmMeltL = null;
            sSmLogStart = SimClock.CurrentTicks;
            if (!CbSeasonOn() && !Instantiator.kCloudedCatchUpSeasonJump) return;
            try
            {
                sSmSeasonL = EventTracker.AddListener(EventTypeId.kSeasonTransition, SmOnSeason);
                sSmMeltL = EventTracker.AddListener(EventTypeId.kWorldFreezingOrMelting, SmOnMelt);
            }
            catch (Exception x) { CbDiag("cloudedborn: season-log listeners threw " + x.GetType().Name); }
        }

        static ListenerAction SmOnSeason(Event e)
        {
            SeasonTransitionEvent s = e as SeasonTransitionEvent;
            if (s != null) { SmAdd(sSmSeasonT, SimClock.CurrentTicks); SmAdd(sSmSeasonS, (int)s.CurrentSeason); SmAdd(sSmSeasonP, (int)s.PreviousSeason); }
            return ListenerAction.Keep;
        }

        static ListenerAction SmOnMelt(Event e)
        {
            WorldFreezingOrMeltingEvent m = e as WorldFreezingOrMeltingEvent;
            if (m != null) { SmAdd(sSmMeltT, SimClock.CurrentTicks); SmAdd(sSmMeltA, m.Amount); }
            return ListenerAction.Keep;
        }

        static void SmAdd<T>(List<T> l, T v) { if (l.Count >= kSmLogMax) l.RemoveAt(0); l.Add(v); }

        // ---- M18 ---------------------------------------------------------------------------------------------------------------
        public static class CbLotTypeHook
        {
            public static bool HelperHook(Lot lot, bool deleteInvalidObjects, LotType newType, CommercialLotSubType commercialSubType, ResidentialLotSubType residentialSubType)
            {
                bool paged = false;
                try { paged = SmLotTypeFirst(lot, newType + "/" + commercialSubType + "/" + residentialSubType); }
                catch (Exception x) { ShortcutLog("cloudedborn: lot-type page-in threw " + x.GetType().Name); }
                bool r = HelperOrig(lot, deleteInvalidObjects, newType, commercialSubType, residentialSubType);
                if (paged && deleteInvalidObjects) SmLateAdd(lot, newType, commercialSubType, residentialSubType);   // its script objects attach after this returns
                return r;
            }
            public static bool HelperOrig(Lot lot, bool deleteInvalidObjects, LotType newType, CommercialLotSubType commercialSubType, ResidentialLotSubType residentialSubType) { return false; } // receives EditTownModel.ChangeLotTypeHelper's original body
        }

        // test-only (harness op recloud-lottype-m18:off, reference arm): EA's helper runs on the paged-out lot as without M18.
        // Default on; only the op clears it, for the rest of that game session (never saved, no tunable, shipped behaviour unchanged)
        static bool sSmM18On = true;

        static bool SmLotTypeFirst(Lot lot, string to)
        {
            if (lot == null || CbCount() <= 0 || CbIndex(lot.LotId) < 0) return false;
            if (!sSmM18On) { DiagLine("cloudedborn: lot-type m18-off-test lot=0x" + lot.LotId.ToString("X16") + " to=" + to + " out"); return false; }
            int[] c = PatchCounters();
            c[kSmTypeIn]++;
            CbFirst(lot, "lot type change");
            bool still = CbIndex(lot.LotId) >= 0;
            if (still) c[kSmTypeOut]++;
            else SmTypeCount(lot, out sSmTypeObjs, out sSmTypeBad);   // what EA's helper sees now (harness read-back)
            DiagLine("cloudedborn: lot-type page-in lot=0x" + lot.LotId.ToString("X16") + " to=" + to + (still ? " STILL-OUT (EA reads an empty lot)" : " ok"));
            return true;
        }

        // M18 late (docs/370 sec. 200): the page-in above is the native load; the lot's script objects (and late kept spawns) attach in
        // the check's finish and after it, so EA's helper just ran on an empty lot (gate 4: objects-before=0, later forbidden=4). The helper
        // (deletes only what the new type forbids, idempotent) is run again after the finish and on the 1 s scan, at most
        // CloudedCore.kLotTypeLatePasses times, only on a known non-household lot (clouded lots never are one; unknown scope = household).
        sealed class SmPend { public ulong Id; public LotType T; public CommercialLotSubType C; public ResidentialLotSubType R; public int Passes; }
        static readonly List<SmPend> sSmPend = new List<SmPend>();

        static void SmLateAdd(Lot lot, LotType t, CommercialLotSubType c, ResidentialLotSubType r)
        {
            SmPend p = new SmPend(); p.Id = lot.LotId; p.T = t; p.C = c; p.R = r;
            sSmPend.RemoveAll(delegate (SmPend o) { return o.Id == p.Id; });
            sSmPend.Add(p);
        }

        // once per scan second (only = 0) and right after a check's finish (only = lot id)
        static void SmLateRun(ulong only, string why)
        {
            if (sSmPend.Count == 0) return;
            for (int i = sSmPend.Count - 1; i >= 0; i--)
            {
                SmPend p = sSmPend[i];
                if (only != 0 && p.Id != only) continue;
                try
                {
                    Lot lot = LotManager.GetLot(p.Id);
                    if (lot == null || p.Passes >= CloudedCore.kLotTypeLatePasses) { sSmPend.RemoveAt(i); continue; }
                    if (CbIndex(p.Id) >= 0) continue;   // clouded again: nothing to read
                    p.Passes++;
                    bool known = lot.Household == null && Household.ActiveHousehold != null;
                    int objs, bad;
                    SmTypeCount(lot, out objs, out bad);
                    if (!CloudedCore.LotTypeRerun(known, bad, p.Passes - 1)) { if (!known) sSmPend.RemoveAt(i); continue; }
                    SmListForbidden(lot, "late-" + why + "-" + p.Passes);
                    CbLotTypeHook.HelperOrig(lot, true, p.T, p.C, p.R);
                    int objs2, bad2;
                    SmTypeCount(lot, out objs2, out bad2);
                    DiagLine("cloudedborn: lot-type late cleanup lot=0x" + p.Id.ToString("X16") + " why=" + why + " pass=" + p.Passes + " objects=" + objs + "->" + objs2 + " forbidden=" + bad + "->" + bad2);
                }
                catch (Exception x) { DiagLine("cloudedborn: lot-type late cleanup threw " + x.GetType().Name); sSmPend.RemoveAt(i); }
            }
        }

        // one line per forbidden object left (class, id, where it sits): shows what attached after EA's helper and when (the tag names the pass)
        static void SmListForbidden(Lot lot, string tag)
        {
            MethodInfo m = sSmEditTown.GetMethod("IsNotValidCommunityLotObject", kStaticAll);
            if (m == null) return;
            int n = 0;
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || !(bool)m.Invoke(null, new object[] { g })) continue;
                if (++n > 12) break;
                DiagLine("cloudedborn: lot-type forbidden-left tag=" + tag + " lot=0x" + lot.LotId.ToString("X16") + " class=" + g.GetType().Name + " id=0x" + g.ObjectId.Value.ToString("X16") + " parent=" + (g.Parent == null ? "none" : g.Parent.GetType().Name));
            }
        }

        static readonly Type sSmEditTown = typeof(Lot).Assembly.GetType("Sims3.Gameplay.EditTownModel");   // internal class
        static int sSmTypeObjs = -1, sSmTypeBad = -1;
        static void SmTypeCount(Lot lot, out int objs, out int bad)
        {
            MethodInfo m = sSmEditTown.GetMethod("IsNotValidCommunityLotObject", kStaticAll);
            GameObject[] all = lot.GetObjects<GameObject>();
            objs = all.Length; bad = m == null ? -1 : 0;
            if (m != null) foreach (GameObject g in all) if (g != null && (bool)m.Invoke(null, new object[] { g })) bad++;
        }

        // ---- M4 ----------------------------------------------------------------------------------------------------------------
        // docs/370 §164: with kCloudedFestivalLots on, only inside the festival window / a pending kick or notice (CloudedFestivalLots.cs)
        static string RcFestivalRefusal(Lot lot) { return FlRefusal(lot); }

        // ---- M2 / M5 -----------------------------------------------------------------------------------------------------------
        // CbSpecialReplay's marker step: UpdateSeason as EA's PostWorldLoad; with the switch on and a missed 3:00 kick, the kick first
        static void SmMarkerReplay(Lot lot)
        {
            SeasonalLotMarker[] ms = lot.GetObjects<SeasonalLotMarker>();
            if (FlMarkerReplay(lot, ms)) return;   // docs/370 §164: a re-clouded festival lot replays what its loaded twin did
            bool kick = false;
            if (ms.Length > 0 && ms[0] != null && CbSeasonOn() && Household.ActiveHousehold != null && sSmSeasonT.Count > 0)
            {
                long tph = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
                kick = CloudedCore.KickMissed(CbBornSince(tph), sSmSeasonT[sSmSeasonT.Count - 1], SimClock.CurrentTicks, tph);
            }
            if (kick) { SmKick(lot, ms); return; }
            foreach (SeasonalLotMarker m in ms) if (m != null) m.UpdateSeason(false);
        }

        // vanilla's 3:00 kick of a festival marker: EA's IsKickNeeded (notification alarm, kFestivalStarted, venue preferences), then
        // UpdateSeason, then Lot.ChangeSeason's egg step (its Sim part is skipped: no Sim is reset or sent home at page-in)
        static void SmKick(Lot lot, SeasonalLotMarker[] ms)
        {
            bool kicked = ms[0].IsKickNeeded();
            if (kicked) PatchCounters()[kSmKick]++;
            CbDiag("cloudedborn: festival-kick lot=0x" + lot.LotId.ToString("X16") + " kicked=" + (kicked ? 1 : 0));
            foreach (SeasonalLotMarker m in ms) if (m != null) m.UpdateSeason(false);
            if (!kicked) return;
            if (lot.GetMetaAutonomyVenueType() == Sims3.Gameplay.Autonomy.MetaAutonomyVenueType.SpringFestival)
            {
                if (lot.CurrEggHuntController == null) lot.CurrEggHuntController = new EggHuntController(lot);
            }
            else if (lot.CurrEggHuntController != null) { lot.CurrEggHuntController.StopAndCleanEggHunt(); lot.CurrEggHuntController = null; }
        }

        public class CbEggHook
        {
            public void RefreshHook()
            {
                try
                {
                    EggHuntController h = (EggHuntController)(object)this;
                    if (CbSeasonOn() && h.EggHuntLot != null && CbIndex(h.EggHuntLot.LotId) >= 0) { PatchCounters()[kSmEggs]++; CbFirst(h.EggHuntLot, "egg refresh"); }
                }
                catch (Exception x) { ShortcutLog("cloudedborn: egg refresh page-in threw " + x.GetType().Name); }
                RefreshOrig();
            }
            public void RefreshOrig() { } // receives EggHuntController.RefreshEggs's original body
        }

        static void ApplyCloudedSeasonMutations()
        {
            Patch(sSmEditTown, "ChangeLotTypeHelper", typeof(CbLotTypeHook), "HelperHook", "HelperOrig");   // M18
            Patch(typeof(EggHuntController), "RefreshEggs", typeof(CbEggHook), "RefreshHook", "RefreshOrig");   // M5, inert while off
            ApplyCloudedFestivalLots();   // docs/370 §164: Lot.Name / venue type of a re-clouded festival lot, inert while kCloudedFestivalLots is off
        }

        // ---- M6 M8 M10 M12 M13: page-in season step (CbDayReplay, born and re-cloud) -----------------------------------------
        static string SmSeasonStep(Lot lot, long t0)
        {
            if (!CbSeasonOn()) return null;
            if (Household.ActiveHousehold == null) return "unknown-scope";
            if (lot.Household != null && lot.Household == Household.ActiveHousehold) return "household";
            int[] c = PatchCounters();
            int si = CloudedCore.FirstAfter(sSmSeasonT, t0), seasons = sSmSeasonT.Count - si;
            bool winter = false;
            for (int i = si; i < sSmSeasonS.Count; i++) if (sSmSeasonS[i] == (int)Season.Winter) winter = true;
            int flowers = 0, piles = 0, booths = 0, meltObjs = 0, snow = 0;
            if (winter)
                foreach (Wildflower w in lot.GetObjects<Wildflower>())
                    if (w != null && !w.HasBeenDestroyed && SmCall(w, typeof(Wildflower), "OnBaseLifespanEnded", null)) flowers++;
            if (seasons > 0)
            {
                foreach (LeafPile p in lot.GetObjects<LeafPile>())
                {
                    if (p == null || p.HasBeenDestroyed || SmField(typeof(LeafPile), "mIsRotten", p) is bool && (bool)SmField(typeof(LeafPile), "mIsRotten", p)) continue;
                    EventListener l = SmField(typeof(LeafPile), "mOnSeasonTransitionEvent", p) as EventListener;
                    if (!SmCall(p, typeof(LeafPile), "OnSeasonTransitioned", new object[] { null })) continue;
                    if (l != null) try { EventTracker.RemoveListener(l); } catch (Exception) { }   // EA's handler answers Remove
                    piles++;
                }
                Season now = SeasonsManager.CurrentSeason;
                foreach (FacePaintingBooth b in lot.GetObjects<FacePaintingBooth>())
                    if (b != null && SmCall(b, typeof(FacePaintingBooth), "UpdateParts", new object[] { now })) booths++;
            }
            int mi = CloudedCore.FirstAfter(sSmMeltT, t0);
            if (mi < sSmMeltT.Count)
            {
                foreach (Snowman s in lot.GetObjects<Snowman>()) if (s != null && SmMeltReplay(s, typeof(Snowman), mi)) meltObjs++;
                foreach (Sims3.Gameplay.Objects.Beds.Igloo g in lot.GetObjects<Sims3.Gameplay.Objects.Beds.Igloo>()) if (g != null && SmMeltReplay(g, g.GetType(), mi)) meltObjs++;
            }
            if (SeasonsManager.Enabled) { World.LotSnowUpdate(lot.LotId); snow = 1; }
            c[kSmFlowers] += flowers; c[kSmPiles] += piles; c[kSmBooths] += booths; c[kSmMelt] += meltObjs; c[kSmSnow] += snow;
            return "seasons=" + seasons + " winter=" + (winter ? 1 : 0) + " melts=" + (sSmMeltT.Count - mi) + " wildflowers=" + flowers + " leafpiles=" + piles
                + " melt-objs=" + meltObjs + " booths=" + booths + " snow=" + snow;
        }

        // each missed freeze / melt event in order through EA's handler; stops when the handler answers Remove (melted away)
        static bool SmMeltReplay(GameObject o, Type t, int from)
        {
            MethodInfo h = t.GetMethod("OnWorldFreezingOrMeltingListener", kInstAll);
            FieldInfo lf = t.GetField("mMeltingListener", kInstAll);
            if (h == null) { CbDiag("cloudedborn: season-step missing " + t.Name + ".OnWorldFreezingOrMeltingListener"); return false; }
            for (int i = from; i < sSmMeltT.Count && !o.HasBeenDestroyed; i++)
            {
                EventListener l = lf != null ? lf.GetValue(o) as EventListener : null;
                object r;
                try { r = h.Invoke(o, new object[] { new WorldFreezingOrMeltingEvent(sSmMeltA[i]) }); }
                catch (Exception x) { CbDiag("cloudedborn: season-step " + t.Name + " melt threw " + x.GetType().Name); return false; }
                if (r is ListenerAction && (ListenerAction)r == ListenerAction.Remove)
                {
                    if (l != null) try { EventTracker.RemoveListener(l); } catch (Exception) { }
                    break;
                }
            }
            return true;
        }

        static bool SmCall(object o, Type t, string name, object[] args)
        {
            MethodInfo m = t.GetMethod(name, kInstAll);
            if (m == null) { CbDiag("cloudedborn: season-step missing " + t.Name + "." + name); return false; }
            try { m.Invoke(o, args); return true; } catch (Exception x) { CbDiag("cloudedborn: season-step " + t.Name + "." + name + " threw " + x.GetType().Name); return false; }
        }

        // harness (docs/370 §161 repros; stress, labelled as such in the queues):
        //   (season changes: the agent's test_env season step)
        //   recloud-melt:<amount>                        one kWorldFreezingOrMelting event (>0 melt, <0 freeze), as SeasonsManager sends
        //   recloud-lottype:<hex|out|vacant>:<CommercialLotSubType>  EA's EditTownModel.ChangeLotType(lot, Commercial, sub) (resort
        //       conversion path) on a lot id, the re-clouded lot (out) or recloud-kind:vacant's pick (vanilla arm); answers the objects
        //       the new type forbids that are left (must be 0), the lot as EA's helper saw it (objects / forbidden before; fix arm: right
        //       after the hook's page-in) and ensure-delta = after - before + forbidden (EA's ensure step; compared with the vanilla arm)
        //   recloud-lottype-m18:<off|on>  the test-only M18 gate (reference arm: Born=1, M18 off, same re-clouded lot)
        //   recloud-lottype-left  pages the last op's lot in (CbFirst, as any reader) and counts the objects its type forbids:
        //       the reference arm shows them back (the bug), the fix arm 0
        static ulong sSmLastLot;
        static string SmHarness(string op)
        {
            if (op == "recloud-lottype-m18:off" || op == "recloud-lottype-m18:on") { sSmM18On = op.EndsWith(":on"); return "recloud-lottype-m18: " + (sSmM18On ? "on" : "off"); }
            if (op == "recloud-lottype-left")
            {
                Lot l = sSmLastLot != 0 ? LotManager.GetLot(sSmLastLot) : null;
                if (l == null) return "recloud-lottype-left: REFUSED no lot (run recloud-lottype first)";
                CbFirst(l, "lot type left");
                int o, b;
                SmTypeCount(l, out o, out b);
                string r = "recloud-lottype-left: lot=0x" + l.LotId.ToString("X16") + " type=" + l.CommercialLotSubType + " out-now=" + (CbIndex(l.LotId) >= 0 ? 1 : 0) + " objects=" + o + " forbidden=" + b;
                DiagLine(r);
                if (b > 0) SmListForbidden(l, "left-op");
                                return r;
            }
            if (op.StartsWith("recloud-melt:"))
            {
                float a = float.Parse(op.Substring(13), System.Globalization.CultureInfo.InvariantCulture);
                EventTracker.SendEvent(new WorldFreezingOrMeltingEvent(a));
                return "recloud-melt: sent " + a + " logged=" + sSmMeltT.Count;
            }
            string[] ps = op.Substring(16).Split(':');
            if (ps.Length != 2) return "recloud-lottype: REFUSED want <hex>:<CommercialLotSubType>";
            ulong lid = 0;
            if (ps[0] == "out") { foreach (ulong k in sRcLots.Keys) lid = k; }
            else if (ps[0] == "vacant") lid = RcPickKind("vacant");
            else lid = Convert.ToUInt64(ps[0].Replace("0x", ""), 16);
            Lot lot = lid != 0 ? LotManager.GetLot(lid) : null;
            if (lot == null) return "recloud-lottype: REFUSED no lot " + ps[0];
            if (Household.ActiveHousehold == null || lot.Household != null) return "recloud-lottype: REFUSED household or unknown scope (lot.Household set)";
            sSmLastLot = lot.LotId;
            CommercialLotSubType sub = (CommercialLotSubType)Enum.Parse(typeof(CommercialLotSubType), ps[1], true);
            bool wasOut = CbIndex(lot.LotId) >= 0;
            sSmTypeObjs = sSmTypeBad = -1;
            if (!wasOut) SmTypeCount(lot, out sSmTypeObjs, out sSmTypeBad);   // vanilla arm: the lot as EA's helper sees it
            MethodInfo ct = sSmEditTown.GetMethod("ChangeLotType", kStaticAll, null, new Type[] { typeof(Lot), typeof(LotType), typeof(CommercialLotSubType), typeof(ResidentialLotSubType) }, null);
            if (ct == null) return "recloud-lottype: REFUSED no EditTownModel.ChangeLotType(Lot, ..)";
            bool ok = (bool)ct.Invoke(null, new object[] { lot, LotType.Commercial, sub, ResidentialLotSubType.kResidentialUndefined });
            int after, left;
            SmTypeCount(lot, out after, out left);
            string res = "recloud-lottype: lot=0x" + lot.LotId.ToString("X16") + " to=" + lot.CommercialLotSubType + " ok=" + (ok ? 1 : 0) + " was-out=" + (wasOut ? 1 : 0)
                + " out-now=" + (CbIndex(lot.LotId) >= 0 ? 1 : 0) + " forbidden-left=" + left + " objects-before=" + sSmTypeObjs + " forbidden-before=" + sSmTypeBad
                + " objects-after=" + after + " ensure-delta=" + (sSmTypeObjs < 0 ? "?" : (after - sSmTypeObjs + sSmTypeBad).ToString());
            DiagLine(res);
            return res;
        }

        static object SmField(Type t, string name, object o)
        {
            FieldInfo f = t.GetField(name, kInstAll);
            return f != null ? f.GetValue(o) : null;
        }
    }
}

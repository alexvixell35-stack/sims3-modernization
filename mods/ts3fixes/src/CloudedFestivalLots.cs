using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // docs/370 §164 festival lots clouding. Switch kCloudedFestivalLots (default off; needs cloudedborn + kCloudedSeasonReplay).
    // Off: the always-on M4 rule (§161) refuses every festival lot at re-cloud and a born festival lot pages in at once.
    // On: a festival lot (one SeasonalLotMarker, Seasons sub type) may re-cloud outside its festival window and stays out until it:
    //   - window: the marker's light hours (EA's UpdateAlarms hours: venue tuning or the marker constants) with kFlLeadHours before
    //     the opening (NPC festival visits and the light alarms only happen inside those hours);
    //   - kick pending: the season moved away from the marker's set (IsKickNeeded's own test, no side effects): the lot pages in
    //     before vanilla's 3:00 kick so EA kicks a loaded lot (notification, kFestivalStarted, venue preferences, set swap);
    //   - notice pending: the marker's FestivalTNS alarm has not fired (refused at page-out only).
    // Page-out snapshot (memory only, never saved): marker season, set sizes, Lot.Name and the venue type as EA computed them,
    // the light hours. While out, Lot.Name and Lot.GetMetaAutonomyVenueType answer from it (EA reads the marker live and would see
    // none); the marker season cannot change while out (a kick pending pages the lot in), so the answers equal a loaded lot's.
    // Page-in (CbSpecialReplay's marker step) replaces the unconditional UpdateSeason: same season, or a moved season with no 3:00
    // yet = only EA's UpdateAlarms (vanilla still shows the old set and kicks at its 3:00); a moved season with a 3:00 passed (the
    // page-in came late) = the §161 kick replay (IsKickNeeded, UpdateSeason, egg step).
    // Household / selected / unknown: re-cloud already refuses the active lot, household lots, a selected Sim near and an unknown
    // scope (RecloudDecide); a festival lot is a community lot and never a household's. The hooks only return what a loaded lot
    // returns. Counters 6501 re-clouded festival lots, 6502 page-ins due (window / kick), 6503 page-in replays alarms-only,
    // 6504 page-in kick replays, 6505 name / venue reads answered while out, 6506 snapshot misses (must 0).
    public static partial class Fixes
    {
        const int kFlKickDeferred = 6507, kFlLeadWide = 6508;   // docs/398: kick handed to a one-shot task; window tests that only the speed-widened lead made true
        const int kFlOut = 6501, kFlDue = 6502, kFlAlarms = 6503, kFlKick = 6504, kFlReads = 6505, kFlMiss = 6506;
        const float kFlLeadHours = 1f;   // page-in lead before the opening hour (a page-in takes well under a sim hour)

        // docs/398: the lead scales with the game speed (a page-in takes the same real time, a sim hour passes faster)
        static float FlLead()
        {
            int sp = 1;
            try { Sims3.SimIFace.Gameflow.GameSpeed g = Sims3.Gameplay.Gameflow.CurrentGameSpeed; sp = g == Sims3.SimIFace.Gameflow.GameSpeed.Double ? 2 : g == Sims3.SimIFace.Gameflow.GameSpeed.Triple ? 3 : g == Sims3.SimIFace.Gameflow.GameSpeed.Skip ? 4 : 1; }
            catch (Exception) { }
            return CloudedFestivalCore.Lead(kFlLeadHours, sp);
        }

        sealed class FlSnap { public int Season; public int[] Items; public string Name; public MetaAutonomyVenueType Venue; public float Open, Close; public bool DueLogged; }
        static readonly Dictionary<ulong, FlSnap> sFlSnap = new Dictionary<ulong, FlSnap>();
        static FieldInfo sFlSeasonF, sFlItemsF, sFlTnsF, sFlOnF, sFlOffF, sFlVenueF;
        static MethodInfo sFlAlarms;

        // needs kCloudedAlarmCarry: the festival objects' own persisted alarms (SpringDanceFloor's 8:00 winner pick, whose OnStartup
        // skips a stale handle; the marker's light and notice alarms) come back under their handles only through the carry
        static bool FlOn() { return Instantiator.kCloudedFestivalLots && CbSeasonOn() && AcOn(); }
        static void FlWorldReset() { sFlSnap.Clear(); FlTestNoDue = false; }
        // docs/1002 G6: lots whose SeasonalLotMarker pin the born mark lifted (CldPinOf); cleared at world quit only (the mark runs at load)
        static readonly Dictionary<ulong, bool> sFlBornMarker = new Dictionary<ulong, bool>();

        static bool FlReflect()
        {
            if (sFlSeasonF != null) return sFlItemsF != null && sFlTnsF != null && sFlAlarms != null;
            Type t = typeof(SeasonalLotMarker);
            sFlSeasonF = t.GetField("mLotSeason", kInstAll); sFlItemsF = t.GetField("mSeasonalItems", kInstAll);
            sFlTnsF = t.GetField("mDisplayFestivalTNSAlarm", kInstAll); sFlAlarms = t.GetMethod("UpdateAlarms", kInstAll);
            sFlOnF = t.GetField("kTimeToTurnOnSearchLights", kStaticAll); sFlOffF = t.GetField("kTimeToTurnOffSearchLights", kStaticAll);
            sFlVenueF = t.GetField("kUseVenueTuningForLights", kStaticAll);
            return sFlSeasonF != null && sFlItemsF != null && sFlTnsF != null && sFlAlarms != null;
        }

        static int FlLs(Season s)
        {
            switch (s) { case Season.Spring: return 1; case Season.Summer: return 2; case Season.Fall: return 3; case Season.Winter: return 4; }
            return CloudedFestivalCore.kLsNone;
        }

        // EA's season pick for this marker now (gate = UpdateSeason's SeasonsManager.Enabled test; IsKickNeeded has none)
        static int FlTarget(int[] items, bool gate)
        {
            return CloudedFestivalCore.TargetSeason(GameUtils.IsInstalled(ProductVersion.EP8), SeasonsManager.Enabled, gate, SeasonsManager.DaysElapsed,
                items != null && items.Length > 5 ? items[5] : 0, FlLs(SeasonsManager.CurrentSeason));
        }

        static int[] FlItems(SeasonalLotMarker m)
        {
            System.Collections.IDictionary d = sFlItemsF.GetValue(m) as System.Collections.IDictionary;
            int[] n = new int[6];
            if (d == null) return n;
            foreach (System.Collections.DictionaryEntry e in d)
            {
                int k = Convert.ToInt32(e.Key);
                System.Collections.ICollection c = e.Value as System.Collections.ICollection;
                if (k >= 0 && k < 6 && c != null) n[k] = c.Count;
            }
            return n;
        }

        // the hours EA's UpdateAlarms uses for the marker's light alarms (venue tuning when kUseVenueTuningForLights)
        static void FlHours(Lot lot, MetaAutonomyVenueType venue, out float open, out float close)
        {
            open = sFlOnF == null ? 8f : Convert.ToSingle(sFlOnF.GetValue(null));
            close = sFlOffF == null ? 23f : Convert.ToSingle(sFlOffF.GetValue(null));
            if (sFlVenueF != null && (bool)sFlVenueF.GetValue(null))
            {
                MetaAutonomyTuning tu = MetaAutonomyManager.GetTuning(venue);
                if (tu != null && tu.HasHours()) { open = tu.HourOpen; close = tu.HourClose; }
            }
        }

        // RcObjectsRefusal's first step (replaces RcFestivalRefusal): null = may re-cloud
        static string FlRefusal(Lot lot)
        {
            int markers = 0; bool sub = false, fail = false, job = false, window = false, kick = false, notice = false; int season = CloudedFestivalCore.kLsNone;
            SeasonalLotMarker[] ms = null;
            try { ms = lot.GetObjects<SeasonalLotMarker>(); markers = ms.Length; sub = lot.CommercialLotSubType == CommercialLotSubType.kEP8_Festival; }
            catch (Exception) { return "festival check threw (unknown)"; }
            bool on = FlOn();
            if (on && markers == 1 && ms[0] != null)
            {
                try
                {
                    if (!FlReflect()) fail = true;
                    else
                    {
                        SeasonalLotMarker m = ms[0];
                        season = Convert.ToInt32(sFlSeasonF.GetValue(m));
                        int[] items = FlItems(m);
                        kick = CloudedFestivalCore.KickPending(season, FlTarget(items, false), items);
                        float open, close;
                        FlHours(lot, lot.GetMetaAutonomyVenueType(), out open, out close);
                        window = CloudedFestivalCore.InWindow(SimClock.HoursPassedOfDay, open, close, FlLead());
                        notice = lot.AlarmManager.GetTimeLeft((AlarmHandle)sFlTnsF.GetValue(m), TimeUnit.Minutes) > 0f;
                        job = Sims3.Gameplay.Careers.Occupation.DoesLotHaveAnyActiveJobs(lot);
                    }
                }
                catch (Exception) { fail = true; }
            }
            string why = CloudedFestivalCore.Hold(on, markers, sub, fail, job, window, kick, notice, season);
            return why == null ? null : why + " (markers=" + markers + " sub=" + lot.CommercialLotSubType + ")";
        }

        // re-cloud page-out, before the drop (the lot is still loaded): the snapshot the reads and the live rule use
        static void FlCapture(Lot lot, ulong id)
        {
            try { FlCaptureInner(lot, id); }
            catch (Exception x) { sFlSnap.Remove(id); PatchCounters()[kFlMiss]++; CbDiag("cloudedborn: festival-out lot=0x" + id.ToString("X16") + " MISS threw " + x.GetType().Name); }   // the live rule then answers the §70 rule (due at once)
        }
        static void FlCaptureInner(Lot lot, ulong id)
        {
            sFlSnap.Remove(id);
            if (!FlOn() || !FlReflect()) return;
            SeasonalLotMarker[] ms = lot.GetObjects<SeasonalLotMarker>();
            if (ms.Length != 1 || ms[0] == null) return;   // FlRefusal let only one-marker lots through
            FlSnap s = new FlSnap();
            s.Season = Convert.ToInt32(sFlSeasonF.GetValue(ms[0])); s.Items = FlItems(ms[0]);
            s.Name = lot.Name; s.Venue = lot.GetMetaAutonomyVenueType();
            FlHours(lot, s.Venue, out s.Open, out s.Close);
            sFlSnap[id] = s;
            PatchCounters()[kFlOut]++;
            CbDiag(string.Format("cloudedborn: festival-out lot=0x{0} season={1} venue={2} open={3} close={4} {5}", id.ToString("X16"), s.Season, s.Venue, s.Open, s.Close, FlVisibility(ms[0], s.Season, false)));
        }

        static FlSnap FlOut(Lot lot)
        {
            FlSnap s;
            if (lot == null || sFlSnap.Count == 0 || !sFlSnap.TryGetValue(lot.LotId, out s)) return null;
            return RcIsOut(lot.LotId) && CbIndex(lot.LotId) >= 0 ? s : null;
        }

        // CbSpecialMust's festival fact: a lot with a page-out snapshot is due in its window or with a kick pending; without one
        // (switch off, a born festival lot) the §70 rule stays: the festival sub type is due at once
        static bool FlDue(Lot lot)
        {
            FlSnap s;
            if (!FlOn() || !sFlSnap.TryGetValue(lot.LotId, out s)) return CloudedFestivalCore.BornDue(lot.CommercialLotSubType == CommercialLotSubType.kEP8_Festival, sFlBornMarker.ContainsKey(lot.LotId));
            bool window = CloudedFestivalCore.InWindow(SimClock.HoursPassedOfDay, s.Open, s.Close, FlLead());
            bool kick = FlTestNoDue ? false : CloudedFestivalCore.KickPending(s.Season, FlTarget(s.Items, false), s.Items);
            if (FlTestNoDue) window = false;
            bool job = Sims3.Gameplay.Careers.Occupation.DoesLotHaveAnyActiveJobs(lot);   // household scope: never held out by the stress flag
            bool due = CloudedFestivalCore.Due(true, true, job, window, kick);
            if (due && !s.DueLogged)
            {
                s.DueLogged = true;
                PatchCounters()[kFlDue]++;
                if (window && !job && !kick && !CloudedFestivalCore.InWindow(SimClock.HoursPassedOfDay, s.Open, s.Close, kFlLeadHours)) PatchCounters()[kFlLeadWide]++;   // docs/398: due only through the speed-widened lead
                CbDiag(string.Format("cloudedborn: festival-due lot=0x{0}{1}{2}{3} hour={4}", lot.LotId.ToString("X16"), job ? " job" : "", window ? " window" : "", kick ? " kick" : "", SimClock.HoursPassedOfDay.ToString("F2")));
            }
            return due;
        }

        // harness festival-nodue:<0|1> (stress, labelled in the queue): the live rule ignores the window and the kick, so a test can
        // keep a festival lot out over a season change and a 3:00 (the late page-in path). Memory only, reset at world load.
        static bool FlTestNoDue;

        // CbSpecialReplay's marker step on a re-clouded festival lot (switch on, snapshot present); false = not ours (§161 path runs)
        static bool FlMarkerReplay(Lot lot, SeasonalLotMarker[] ms)
        {
            FlSnap s;
            if (!FlOn() || !RcIsOut(lot.LotId) || !sFlSnap.TryGetValue(lot.LotId, out s)) return false;
            sFlSnap.Remove(lot.LotId);
            if (ms.Length != 1 || ms[0] == null || !FlReflect()) { PatchCounters()[kFlMiss]++; CbDiag("cloudedborn: festival-in lot=0x" + lot.LotId.ToString("X16") + " MISS markers=" + ms.Length); return false; }
            SeasonalLotMarker m = ms[0];
            int season = Convert.ToInt32(sFlSeasonF.GetValue(m));
            int[] items = FlItems(m);
            string vis = FlVisibility(m, season, true), eggs = FlEggs(lot);
            bool kick = CloudedFestivalCore.KickPending(season, FlTarget(items, false), items);
            long tph = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
            bool missed = kick && sSmSeasonT.Count > 0 && CloudedCore.KickMissed(sRcLots[lot.LotId].OutT, sSmSeasonT[sSmSeasonT.Count - 1], SimClock.CurrentTicks, tph);
            int r = CloudedFestivalCore.Replay(true, true, kick, missed);
            if (r == CloudedFestivalCore.kReplayAlarms)
            {
                sFlAlarms.Invoke(m, new object[] { lot, lot });   // UpdateSeason's tail: EA's light alarms, old handles removed first
                PatchCounters()[kFlAlarms]++;
            }
            else if (Household.ActiveHousehold == null)
            {
                // unknown scope counts as household: no EA kick (its kFestivalStarted goes to the active household); the next 3:00 kicks
                sFlAlarms.Invoke(m, new object[] { lot, lot });
                CbDiag("cloudedborn: festival-in lot=0x" + lot.LotId.ToString("X16") + " kick skipped unknown-scope");
            }
            else
            {
                PatchCounters()[kFlKick]++;
                // docs/398 (I-742-6): EA's SetSeason resets Sims / intersecting objects and regenerates the imposter only in a yielding context
                if (CloudedFestivalCore.KickRoute(true, Simulator.CheckYieldingContext(false)) == CloudedFestivalCore.kKickNow) SmKick(lot, ms);
                else { PatchCounters()[kFlKickDeferred]++; Simulator.AddObject(new FlKickTask(lot.LotId)); }
            }
            CbDiag(string.Format("cloudedborn: festival-in lot=0x{0} replay={1} season={2}/{3} kick={4} missed={5} {6} {7}", lot.LotId.ToString("X16"),
                CloudedFestivalCore.ReplayName(r), season, s.Season, kick ? 1 : 0, missed ? 1 : 0, vis, eggs));
            return true;
        }

        // the kick of a page-in replay that ran outside a yielding context: a task's Simulate yields, so SetSeason does its resets
        // and the imposter regeneration. The lot may have left meanwhile (re-cloud again) or the marker changed: then nothing is kicked
        // and the next page-in replays it from the logged season again.
        sealed class FlKickTask : Task
        {
            readonly ulong mId;
            public FlKickTask(ulong id) { mId = id; }
            public override void Simulate()
            {
                try
                {
                    Lot lot = LotManager.GetLot(mId);
                    if (lot == null || GameStates.IsWorldShuttingDown || Household.ActiveHousehold == null) { CbDiag("cloudedborn: festival-kick lot=0x" + mId.ToString("X16") + " deferred dropped"); return; }
                    if (RcSlicing(mId)) { CbDiag("cloudedborn: festival-kick lot=0x" + mId.ToString("X16") + " deferred dropped slicing"); return; }   // the next page-in replays it
                    SeasonalLotMarker[] ms = lot.GetObjects<SeasonalLotMarker>();
                    if (ms.Length != 1 || ms[0] == null) { CbDiag("cloudedborn: festival-kick lot=0x" + mId.ToString("X16") + " deferred dropped markers=" + ms.Length); return; }
                    CbDiag("cloudedborn: festival-kick lot=0x" + mId.ToString("X16") + " deferred yielding=" + (Simulator.CheckYieldingContext(false) ? 1 : 0));
                    SmKick(lot, ms);
                }
                catch (Exception x) { ShortcutLog("cloudedborn: festival deferred kick threw " + x.GetType().Name + ": " + x.Message); }
            }
        }

        // the season sets' world state as the loaded marker keeps it (EA's InitialUpdate / SetSeason end state, without SetSeason's
        // relocation of intersecting objects, which already happened before the page-out): every set but Common and the shown one
        // out of the world with its floor cutout off, the shown set in the world with its cutout on; script-less GUIDs by hidden
        // flags as SetSeason. fixed = objects whose state the page-in had changed (0 = the page file kept it).
        static string FlVisibility(SeasonalLotMarker m, int shown, bool apply)   // apply=false: page-out read, changes nothing
        {
            System.Collections.IDictionary d = sFlItemsF.GetValue(m) as System.Collections.IDictionary;
            int hid = 0, show = 0, fixd = 0;
            if (d == null) return "vis=none";
            foreach (System.Collections.DictionaryEntry e in d)
            {
                int ls = Convert.ToInt32(e.Key);
                if (ls == 0) continue;   // Common: EA never hides it
                System.Collections.IEnumerable ids = e.Value as System.Collections.IEnumerable;
                if (ids == null) continue;
                foreach (object o in ids)
                {
                    ObjectGuid g = (ObjectGuid)o;
                    GameObject go = GameObject.GetObject<GameObject>(g);
                    if (ls == shown)
                    {
                        show++;
                        if (go != null) { if (!go.InWorld) { fixd++; if (apply) go.AddToWorld(); } if (apply) World.SetFloorCutoutStateForObject(g, true); }
                        else if (apply) World.ObjectSetHiddenFlags(g, 0u);
                    }
                    else
                    {
                        hid++;
                        if (go != null) { if (go.InWorld) { fixd++; if (apply) go.RemoveFromWorld(); } if (apply) World.SetFloorCutoutStateForObject(g, false); }
                        else if (apply) World.ObjectSetHiddenFlags(g, uint.MaxValue);
                    }
                }
            }
            return "vis=shown:" + show + ",hidden:" + hid + ",fixed:" + fixd;
        }

        // the Lot record's egg hunt keeps the placed EasterEgg objects; page-in made new instances under the same ids (the record is
        // outside the page): point the list at them so RefreshEggs destroys the live eggs as vanilla does
        static FieldInfo sFlEggsF;
        static string FlEggs(Lot lot)
        {
            EggHuntController h = lot.CurrEggHuntController;
            if (h == null) return "eggs=none";
            if (sFlEggsF == null) sFlEggsF = typeof(EggHuntController).GetField("mPlacedEggs", kInstAll);
            List<EasterEgg> l = sFlEggsF == null ? null : sFlEggsF.GetValue(h) as List<EasterEgg>;
            if (l == null) return "eggs=unknown";
            int moved = 0, lost = 0;
            for (int i = 0; i < l.Count; i++)
            {
                EasterEgg e = l[i];
                if (e == null || !e.HasBeenDestroyed) continue;
                EasterEgg n = GameObject.GetObject<EasterEgg>(e.ObjectId);
                if (n != null && !n.HasBeenDestroyed) { l[i] = n; moved++; } else lost++;
            }
            if (lost > 0) PatchCounters()[kFlMiss]++;
            return "eggs=" + l.Count + ",remapped:" + moved + ",lost:" + lost;
        }

        // hook frames can sleep: they take the value, never our snapshot (waitinglocals)
        static bool FlName(Lot lot, out string name)
        {
            FlSnap s = FlOut(lot);
            name = null;
            if (s == null) return false;
            PatchCounters()[kFlReads]++; name = s.Name; return true;
        }
        static bool FlVenue(Lot lot, out MetaAutonomyVenueType venue)
        {
            FlSnap s = FlOut(lot);
            venue = default(MetaAutonomyVenueType);
            if (s == null) return false;
            PatchCounters()[kFlReads]++; venue = s.Venue; return true;
        }

        // sim thread only (EA's script readers of Lot.Name / venue type run there; the snapshot is written there too)
        public class FlLotHook
        {
            public string NameHook()
            {
                string n;
                return FlName((Lot)(object)this, out n) ? n : NameOrig();
            }
            public string NameOrig() { return null; } // receives Lot.get_Name's original body

            public MetaAutonomyVenueType VenueHook()
            {
                MetaAutonomyVenueType v;
                return FlVenue((Lot)(object)this, out v) ? v : VenueOrig();
            }
            public MetaAutonomyVenueType VenueOrig() { return default(MetaAutonomyVenueType); } // receives Lot.GetMetaAutonomyVenueType's original body
        }

        // harness (docs/370 §164 repros):
        //   festival-nodue:<0|1>          stress: the live rule ignores window and kick (keeps a re-clouded festival lot out)
        //   festival-state:<hex|out|any>  the lot as EA's readers see it now: out, markers, marker season (loaded only), EA's target,
        //                                 kick pending, Lot.Name, venue type, window, snapshot; "out" = the re-clouded lot, "any" = the
        //                                 first festival-sub-type lot
        static string FlHarness(string op)
        {
            if (op.StartsWith("festival-nodue:")) { FlTestNoDue = op.EndsWith("1"); return "festival-nodue: " + (FlTestNoDue ? 1 : 0); }
            if (!op.StartsWith("festival-state:")) return "festival: REFUSED unknown op " + op;
            string a = op.Substring(15);
            ulong lid = 0;
            if (a == "out") { foreach (ulong k in sRcLots.Keys) lid = k; }
            else if (a == "any") { foreach (Lot l in LotManager.AllLots) if (l != null && l.CommercialLotSubType == CommercialLotSubType.kEP8_Festival) { lid = l.LotId; break; } }
            else lid = Convert.ToUInt64(a.Replace("0x", ""), 16);
            Lot lot = lid != 0 ? LotManager.GetLot(lid) : null;
            if (lot == null) return "festival-state: REFUSED no lot " + a;
            bool out1 = RcIsOut(lid) && CbIndex(lid) >= 0;
            int markers = -1, season = CloudedFestivalCore.kLsNone, target = CloudedFestivalCore.kLsNone; bool kick = false;
            SeasonalLotMarker[] ms = lot.GetObjects<SeasonalLotMarker>();
            markers = ms.Length;
            if (markers == 1 && ms[0] != null && FlReflect())
            {
                int[] items = FlItems(ms[0]);
                season = Convert.ToInt32(sFlSeasonF.GetValue(ms[0])); target = FlTarget(items, false);
                kick = CloudedFestivalCore.KickPending(season, target, items);
            }
            FlSnap s;
            bool snap = sFlSnap.TryGetValue(lid, out s);
            if (snap) { season = out1 ? s.Season : season; if (out1) { target = FlTarget(s.Items, false); kick = CloudedFestivalCore.KickPending(s.Season, target, s.Items); } }
            float open, close;
            MetaAutonomyVenueType v = lot.GetMetaAutonomyVenueType();
            if (FlReflect()) FlHours(lot, v, out open, out close); else { open = close = -1f; }
            string r = "festival-state: lot=0x" + lid.ToString("X16") + " out=" + (out1 ? 1 : 0) + " markers=" + markers + " season=" + season + " target=" + target
                + " kick=" + (kick ? 1 : 0) + " venue=" + v + " window=" + (CloudedFestivalCore.InWindow(SimClock.HoursPassedOfDay, open, close, FlLead()) ? 1 : 0)
                + " snap=" + (snap ? 1 : 0) + " hour=" + SimClock.HoursPassedOfDay.ToString("F2") + " name=" + lot.Name;
            DiagLine(r);
            return r;
        }

        static void ApplyCloudedFestivalLots()
        {
            // inert while sFlSnap is empty (switch off: nothing is ever captured)
            Patch(typeof(Lot), "get_Name", Type.EmptyTypes, typeof(FlLotHook), "NameHook", "NameOrig");
            Patch(typeof(Lot), "GetMetaAutonomyVenueType", Type.EmptyTypes, typeof(FlLotHook), "VenueHook", "VenueOrig");
        }
    }
}

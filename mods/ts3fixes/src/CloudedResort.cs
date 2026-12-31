using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/415 §2: Island Paradise resort lots (kEP10_Resort) may be born (kCloudedResorts, needs kCloudedVenues). Static map of
    // ResortManager's timers [verified, decompiled Steam 1.67 ResortManager]: HourlyCheck reads a resort's objects only when the
    // active household owns it or a selectable Sim is on it (both keep the lot loaded by the mark's household rules); its
    // UpdateCheckins touches only check-in data; ThoughtBubbleCheck / ResortDegradationCheck return on !IsControllable (= not owned by
    // the active household outside build mode); SendNPCsToFeed skips a lot with no buffet. Only DailyUpdate -> DoUpdate reads a born
    // resort's (absent) objects with a lasting effect: GetMaxOccupancy 0 closes the resort for an owner household (mClosed) and
    // UpdateRating rates 0 objects. While the lot is out DoUpdate is skipped and counted; the page-in runs it once (plausible catch-up:
    // one daily update for N missed days, docs/415 §2.3). The mark keeps a resort with any check-in (tower / VIP door ids, guests).
    // Household / selected / unknown scope: DoUpdate always runs for a resort the active household owns or when there is no active
    // household; no Sim is changed here.
    public static partial class Fixes
    {
        static bool RzOn() { return Instantiator.kCloudedResorts && VnOn(); }

        static readonly FieldInfo sRzChecked = typeof(ResortManager).GetField("mCheckedInSims", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sRzOwner = typeof(ResortManager).GetField("mOwnerLot", BindingFlags.Instance | BindingFlags.NonPublic);
        delegate void RzVoidFn();
        static readonly MethodInfo sRzDoUpdate = typeof(ResortManager).GetMethod("DoUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly Dictionary<ulong, int> sRzMissed = new Dictionary<ulong, int>();   // lot -> DoUpdate calls skipped while out
        static readonly Dictionary<ulong, string> sRzRating = new Dictionary<ulong, string>();   // lot -> rating when the first DoUpdate was skipped
        static int sRzMarkYes, sRzMarkKept, sRzSkipped, sRzCaught, sRzCatchFail;            // session counts, harness op "resort"

        static void RzReset() { sRzMissed.Clear(); sRzRating.Clear(); RgReset(); sRzMarkYes = sRzMarkKept = sRzSkipped = sRzCaught = sRzCatchFail = 0; }

        // the mark's Resort fact: yes = keep (rule 14). No only with the switch on, a known active household that does not own the
        // venue, and no check-in at the resort; anything unread keeps it (unknown counts as household).
        static int RzResortFact(Lot lot)
        {
            if (lot.CommercialLotSubType != CommercialLotSubType.kEP10_Resort) return CloudedCore.kNo;
            if (!RzOn()) return CloudedCore.kYes;
            try
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null || hh.RealEstateManager == null || hh.RealEstateManager.FindVenueProperty(lot) != null) { if (!sRvQuiet) sRzMarkKept++; return CloudedCore.kYes; }
                ResortManager rm = lot.ResortManager;
                int checkins = 0;
                if (rm != null)
                {
                    ICollection c = sRzChecked == null ? null : sRzChecked.GetValue(rm) as ICollection;
                    if (c == null) { if (!sRvQuiet) sRzMarkKept++; return CloudedCore.kYes; }
                    checkins = c.Count;
                }
                bool born = checkins == 0;
                if (!sRvQuiet) { if (born) sRzMarkYes++; else sRzMarkKept++; }
                if (!sRvQuiet) CbDiag("cloudedresort: mark lot=0x" + lot.LotId.ToString("X16") + " manager=" + (rm != null) + " checkins=" + checkins + " born=" + (born ? "yes" : "no"));
                return born ? CloudedCore.kNo : CloudedCore.kYes;
            }
            catch (Exception x) { if (!sRvQuiet) DiagLine("cloudedresort: mark lot=0x" + lot.LotId.ToString("X16") + " threw " + x.GetType().Name + " (kept)"); if (!sRvQuiet) sRzMarkKept++; return CloudedCore.kYes; }
        }

        // DoUpdate skips only for a lot that is out, with a known active household that does not own it; household / no household /
        // unknown: EA's body runs.
        static bool RzSkip(Lot lot)
        {
            Household hh = Household.ActiveHousehold;
            return RzOn() && lot != null && hh != null && hh.RealEstateManager != null && hh.RealEstateManager.FindVenueProperty(lot) == null && CbOut(lot);
        }

        // harness op "resort-own" (test world only): the active household buys the first resort lot, then the mark fact and the skip
        // predicate read it: both must keep the resort loaded.
        static string RzOwn(Lot target = null)
        {
            try
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null || hh.RealEstateManager == null) return "cloudedresort: own no household";
                if (target == null) foreach (object o in LotManager.AllLots) { Lot l = o as Lot; if (l != null && l.CommercialLotSubType == CommercialLotSubType.kEP10_Resort) { target = l; break; } }
                if (target == null) return "cloudedresort: own no resort lot";
                RzReset();
                hh.RealEstateManager.AddToProperties(new PropertyData.Venue(target, hh.RealEstateManager));
                int fact = RzResortFact(target);
                string v = "cloudedresort: own lot=0x" + target.LotId.ToString("X16") + " fact=" + (fact == CloudedCore.kYes ? "keep" : "born") + " skip=" + RzSkip(target) + " mark yes " + sRzMarkYes + " kept " + sRzMarkKept;
                DiagLine(v);
                return v;
            }
            catch (Exception x) { string v = "cloudedresort: own threw " + x.GetType().Name; DiagLine(v); return v; }
        }

        static void ApplyCloudedResort()
        {
            ApplyCloudedResortGuests();   // CloudedResortGuests.cs
            if (sRzDoUpdate == null || sRzOwner == null) { DiagLine("cloudedresort: ResortManager.DoUpdate / mOwnerLot not found, hook off"); return; }
            Patch(typeof(ResortManager), "DoUpdate", typeof(RzHook), "DoUpdateHook", "DoUpdateOrig");
        }

        // page-in (CbFinish, born and re-cloud paths): the daily update the lot missed while out, once
        static void RzCatchUp(Lot lot, ulong id)
        {
            int n;
            if (!sRzMissed.TryGetValue(id, out n)) return;
            sRzMissed.Remove(id);
            ResortManager rm = lot.ResortManager;
            if (rm == null || lot.CommercialLotSubType != CommercialLotSubType.kEP10_Resort) return;
            string before; if (!sRzRating.TryGetValue(id, out before)) before = "?"; sRzRating.Remove(id);
            try
            {
                RgMissedDays(rm, n);   // CloudedResortGuests.cs, own switch
                ((RzVoidFn)Bind(typeof(RzVoidFn), rm, sRzDoUpdate))();   // Fixes.Bind, not Invoke (Mono rejects a swapped target); CbOut is false now: the hook runs EA's body
                sRzCaught++;
                CbDiag("cloudedresort: catch-up lot=0x" + id.ToString("X16") + " missed=" + n + " closed=" + rm.Closed + " rating-before=" + before + " rating=" + rm.GetResortData().Rating + " same=" + (before == rm.GetResortData().Rating.ToString()));
            }
            catch (Exception x) { sRzCatchFail++; DiagLine("cloudedresort: catch-up lot=0x" + id.ToString("X16") + " threw " + (x.InnerException ?? x).GetType().Name); }
        }

        static string RzCheck()
        {
            string v = "cloudedresort: on=" + RzOn() + " mark yes " + sRzMarkYes + " kept " + sRzMarkKept + " skipped " + sRzSkipped + " caught-up " + sRzCaught
                + " fail " + sRzCatchFail + " pending " + sRzMissed.Count;
            DiagLine(v);
            DiagLine(RgCounts());
            return v;
        }

        // harness op "resort-daily": EA's own DailyUpdate now (born resorts skip, loaded ones run as vanilla)
        static string RzDaily()
        {
            MethodInfo m = typeof(ResortManager).GetMethod("DailyUpdate", BindingFlags.Static | BindingFlags.NonPublic);
            if (m == null) return "cloudedresort: daily not found";
            m.Invoke(null, null);
            return RzCheck();
        }

        public class RzHook
        {
            public void DoUpdateHook()
            {
                ResortManager rm = (ResortManager)(object)this;
                Lot lot = null;
                bool skip = false;
                try { lot = sRzOwner.GetValue(rm) as Lot; skip = RzSkip(lot); }
                catch (Exception) { skip = false; }
                if (!skip) { DoUpdateOrig(); return; }
                int n;
                sRzMissed.TryGetValue(lot.LotId, out n);
                sRzMissed[lot.LotId] = n + 1;
                if (n == 0) { try { sRzRating[lot.LotId] = rm.GetResortData().Rating.ToString(); } catch (Exception) { } }
                sRzSkipped++;
                if (sRzSkipped <= 20) CbDiag("cloudedresort: daily skipped lot=0x" + lot.LotId.ToString("X16") + " missed=" + (n + 1) + " (lot out)");
            }
            public void DoUpdateOrig() { } // receives ResortManager.DoUpdate's original body
        }
    }
}

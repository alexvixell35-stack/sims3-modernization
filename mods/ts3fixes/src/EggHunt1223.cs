using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // docs/12311, two EA bugs of the spring festival's egg hunt, both on by default.
    // eggcancelkeep: EasterEgg.PickUpEgg.Run destroys the egg when the walk to it fails, which is meant for an egg nobody can reach. A
    //   cancelled or interrupted walk fails too, so the egg was gone after a change of mind. Now an egg whose walk ended with an exit
    //   reason other than RouteFailed stays, and stays on the hunt's list. The hook sits on InteractionInstance.DestroyObject, the call in
    //   that branch, and not on Run: ilpatch b72 changes Run's own body and finds it by name, a hook on Run would take it out.
    // egghuntlate: Lot.ChangeSeason is the only place that makes an EggHuntController, and it runs only when the lot's season marker is
    //   behind. Edit Town and leaving build mode set the marker themselves: the lot is a spring festival without eggs until next spring.
    //   Now the missing controller is made in the first Sim minute after a world load and after the daily cleanup; EA's alarm in it places the eggs.
    // Counters: would / fixed / errors, 116663-116665 eggcancelkeep, 116666-116668 egghuntlate.
    public static partial class Fixes
    {
        const int kEghKeep = 116663, kEghLate = 116666;
        const ExitReason kEghStopped = ExitReason.Default & ~ExitReason.RouteFailed;  // what ends a walk, without the failed walk itself
        static FieldInfo sEghProp, sEghPlaced, sEghItems;  // PickUpEgg.mEggProp, EggHuntController.mPlacedEggs, SeasonalLotMarker.mSeasonalItems
        static Type sEghOrder;  // EasterEgg.PickUpEgg, a private class
        static bool sEghDone;

        static void ApplyEggHunt1223()
        {
            if (sEghDone) return;
            sEghDone = true;
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            sEghOrder = typeof(EasterEgg).GetNestedType("PickUpEgg", BindingFlags.NonPublic | BindingFlags.Public);
            sEghProp = sEghOrder == null ? null : sEghOrder.GetField("mEggProp", inst);
            sEghPlaced = typeof(EggHuntController).GetField("mPlacedEggs", inst);
            sEghItems = typeof(SeasonalLotMarker).GetField("mSeasonalItems", inst);
            if (sEghProp == null || sEghPlaced == null) AppliedLog().Add("eggcancelkeep: PickUpEgg.mEggProp or EggHuntController.mPlacedEggs not found, off");
            else Patch(typeof(InteractionInstance), "DestroyObject", new Type[] { typeof(IGameObject) }, typeof(EghDestroyHook), "DestroyHook", "DestroyOrig");
            if (sEghItems == null) { AppliedLog().Add("egghuntlate: SeasonalLotMarker.mSeasonalItems not found, off"); return; }
            Patch(typeof(LotManager), "CleanUpLotsAndInventories", Type.EmptyTypes, typeof(EghCleanupHook), "CleanHook", "CleanOrig");
            World.OnWorldLoadFinishedEventHandler -= EghWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += EghWorldLoaded;
        }

        static void EghError(int slot, Exception e) { if (PatchCounters()[slot]++ < 5) DiagLine("egghunt1223: " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace); }

        // ---- eggcancelkeep -----------------------------------------------------------------------------------------------

        public class EghDestroyHook
        {
            public void DestroyHook(IGameObject obj)
            {
                object self = this;
                if (self.GetType() == sEghOrder && EghKeep((InteractionInstance)self, obj as EasterEgg)) return;
                DestroyOrig(obj);
            }
            public void DestroyOrig(IGameObject obj) { throw new InvalidOperationException("stub"); }  // receives InteractionInstance.DestroyObject's original body
        }

        // The rule: only an order that never got to the egg, and only when something stopped it.
        internal static bool EghStopped(bool arrived, ExitReason why) { return !arrived && (why & kEghStopped) != ExitReason.None; }

        static bool EghKeep(InteractionInstance order, EasterEgg egg)
        {
            try
            {
                Sim s = order.InstanceActor;
                if (egg == null || s == null || order.Target != egg || egg.HasBeenDestroyed) return false;
                // the egg in the hand is made after the walk and goes in the clean-up: with it the egg is being picked up
                if (!EghStopped(((ObjectGuid)sEghProp.GetValue(order)).IsValid, s.ExitReason)) return false;
                if (!ShortcutOn("eggcancelkeep")) { PatchCounters()[kEghKeep]++; return false; }
                // EA has already taken it off the list: without its place there the next refill would leave it lying
                EggHuntController hunt = egg.LotCurrent == null ? null : egg.LotCurrent.CurrEggHuntController;
                List<EasterEgg> placed = hunt == null ? null : (List<EasterEgg>)sEghPlaced.GetValue(hunt);
                if (placed != null && !placed.Contains(egg)) placed.Add(egg);
                PatchCounters()[kEghKeep + 1]++;
                return true;
            }
            catch (Exception e) { EghError(kEghKeep + 2, e); return false; }
        }

        // ---- egghuntlate -------------------------------------------------------------------------------------------------

        public class EghCleanupHook
        {
            public static void CleanHook() { CleanOrig(); EghLatePass(); }
            public static void CleanOrig() { throw new InvalidOperationException("stub"); }  // receives LotManager.CleanUpLotsAndInventories' original body
        }

        // Not in the load event itself: a lot's kind of venue is not saved, EA works it out later (LotManager.PostWorldLoad). Until then no lot
        // is a festival. The alarm runs in the first Sim minute.
        static void EghWorldLoaded(object sender, EventArgs x)
        {
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, EghLatePass, "Ts3Fixes.EggHuntLate", AlarmType.NeverPersisted, null); }
            catch (Exception e) { EghError(kEghLate + 2, e); }
        }

        internal static void EghLatePass()
        {
            try
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP8) || !SeasonsManager.Enabled || SeasonsManager.CurrentSeason != Season.Spring) return;
                foreach (Lot lot in LotManager.AllLots)
                {
                    try
                    {
                        if (!EghMissing(lot)) continue;
                        if (!ShortcutOn("egghuntlate")) { PatchCounters()[kEghLate]++; continue; }
                        lot.CurrEggHuntController = new EggHuntController(lot);
                        PatchCounters()[kEghLate + 1]++;
                    }
                    catch (Exception e) { EghError(kEghLate + 2, e); }
                }
            }
            catch (Exception e) { EghError(kEghLate + 2, e); }
        }

        // A lot that is a spring festival now, without a hunt. While the marker still shows another season EA's own change is due and
        // makes the hunt itself. A marker without spring objects never makes EA change the lot, so such a lot gets no hunt here either.
        static bool EghMissing(Lot lot)
        {
            if (lot == null || lot.HasBeenDestroyed || lot.CurrEggHuntController != null || lot.GetMetaAutonomyVenueType() != MetaAutonomyVenueType.SpringFestival) return false;
            SeasonalLotMarker[] markers = lot.GetObjects<SeasonalLotMarker>();
            if (markers.Length == 0 || markers[0].MarkerSeason != SeasonalLotMarker.LotSeason.Spring) return false;
            IDictionary items = sEghItems.GetValue(markers[0]) as IDictionary;
            ICollection spring = items == null || !items.Contains(SeasonalLotMarker.LotSeason.Spring) ? null : items[SeasonalLotMarker.LotSeason.Spring] as ICollection;
            return spring != null && spring.Count > 0;
        }

        // ---- checks (read-only, except EggHuntLatePass) ------------------------------------------------------------------

        public static object EggCancelKeepCheck(string what) { return EghCheck("eggcancelkeep", what, kEghKeep); }
        public static object EggHuntLateCheck(string what) { return EghCheck("egghuntlate", what, kEghLate); }
        // For the forced repro: the pass after a load, once more, with the switch as it is now
        public static object EggHuntLatePass(string what) { EghLatePass(); return EghCheck("egghuntlate", "result", kEghLate); }

        static object EghCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = EghStopped(false, ExitReason.UserCanceled) && EghStopped(false, ExitReason.HigherPriorityNext) && EghStopped(false, ExitReason.RouteFailed | ExitReason.UserCanceled)
                && !EghStopped(false, ExitReason.None) && !EghStopped(false, ExitReason.RouteFailed) && !EghStopped(true, ExitReason.UserCanceled);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", hooks " + EpSwapCount(typeof(EghDestroyHook)) + "/" + EpSwapCount(typeof(EghCleanupHook));
        }
    }
}

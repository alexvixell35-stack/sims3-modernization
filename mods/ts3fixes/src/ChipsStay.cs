using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12701, four EA bugs, all ON by default. No tuning change, nothing new in a save.
    // chipsstay: the travelling copy of a Plumbot is thrown away after the trip. Its chips know their Plumbot only by number, and the one who stays has the same
    //   number, so EA takes the chips' effects, the learned skills and the lifetime wish from him. Here the copy's chips forget their owner first; EA then destroys them.
    //   A Plumbot who lost the wish that way in an older save gets it back after loading: his description still names it.
    // splitrelic: Pangu's Axe or an Eye of Horus that stands in the world is taken out of an inventory it is not in when a part of the family moves out; the move
    //   breaks off. Here the object and the family's mark stay with those who stay.
    // soccertickets: a shoot-out that was broken off pays festival tickets. Here only a full match does, the same test that EA uses for the tournament.
    // contestlist: a Sim whose contest at the arboretum or the vault was broken off stays on the list of contestants. Here whoever is no longer in the contest is taken off it.
    public static partial class Fixes
    {
        const int kChst = 123020;  // copies that took the effects along (off) / whose chips were let go (on) / errors / lifetime wishes given back after loading
        const int kSrlc = 123030;  // moves that break off (off) / objects that stay (on) / errors
        const int kStkt = 123040;  // payments for a broken-off match (off) / left out (on) / errors
        const int kClst = 123050;  // names left on the list (off) / taken off (on) / errors

        static readonly MethodInfo sSrlcAvoid = typeof(UniqueObject).GetMethod("AvoidMovingToNewHousehold", kInstAll), sSrlcClaim = typeof(UniqueObject).GetMethod("Claim", kInstAll, null, new Type[] { typeof(Sim) }, null);
        static readonly Type sStktRun = typeof(SoccerGoal).GetNestedType("ShootOut", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sStktMine = sStktRun == null ? null : sStktRun.GetField("mScore", kInstAll), sStktTheirs = sStktRun == null ? null : sStktRun.GetField("mOpponentScore", kInstAll),
            sStktKicks = sStktRun == null ? null : sStktRun.GetField("kNumKicks", kStaticAll);

        static void ApplyChipsStay()
        {
            Patch(typeof(TraitChipManager), "Dispose", Type.EmptyTypes, typeof(ChstHook), "GoneHook", "GoneOrig");
            if (sWcPromise == null) { AppliedLog().Add("chipsstay: not found: mPromiseNodes, no wish is given back"); return; }
            World.OnWorldLoadFinishedEventHandler -= ChstLoaded;
            World.OnWorldLoadFinishedEventHandler += ChstLoaded;
        }

        static void ApplySplitRelic()
        {
            if (sSrlcAvoid == null || sSrlcClaim == null) { AppliedLog().Add("splitrelic: not found: UniqueObject.AvoidMovingToNewHousehold or Claim"); return; }
            Patch(typeof(UniqueObject), "GameEntryMovingModel_SplitMergeHouseholds", new Type[] { typeof(Household), typeof(Household), typeof(List<Sim>), typeof(bool) }, typeof(SrlcHook), "SplitHook", "SplitOrig");
        }

        static void ApplySoccerTickets()
        {
            if (sStktMine == null || sStktTheirs == null || sStktKicks == null) { AppliedLog().Add("soccertickets: not found: SoccerGoal.ShootOut or its scores"); return; }
            Patch(sStktRun, "CheckForGiveFestivalTickets", new Type[] { typeof(bool), typeof(Sim), typeof(Sim) }, typeof(StktHook), "PayHook", "PayOrig");
        }

        static void ApplyContestList()
        {
            if (sClstArb.Ready) Patch(typeof(Arboretum), "IsAGardeningCompetitionInProgressAndIfNecessaryStartOne", Type.EmptyTypes, typeof(ClstHook), "ArbHook", "ArbOrig");
            else AppliedLog().Add("contestlist: not found: Arboretum contestants");
            if (sClstVault.Ready) Patch(typeof(VaultOfAntiquity), "IsACompetitionInProgressAndIfNecessaryStartOne", Type.EmptyTypes, typeof(ClstHook), "VaultHook", "VaultOrig");
            else AppliedLog().Add("contestlist: not found: VaultOfAntiquity contestants");
        }

        // ---- chipsstay -----------------------------------------------------------------------------------------------

        // Another description with the same number lives on and has chips of its own. Owner is what the chips themselves would find: a description that is being
        // thrown away is no longer valid and no longer in its household. A Plumbot who is really gone has nobody here, and one who stays has this very manager.
        static bool ChstLivesOn(TraitChipManager gone)
        {
            SimDescription d = gone.Owner;
            return d != null && d.TraitChipManager != null && !object.ReferenceEquals(d.TraitChipManager, gone);
        }

        // A Plumbot with the Sentience chip whose description names a lifetime wish that is not among his promises any more. Choosing the same wish again does nothing
        // in EA's dialog. Only a wish EA knows: for another number TryAddLifetimeWish picks a random one.
        static bool ChstWishLost(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.DreamsAndPromisesManager == null) return false;
            SimDescription d = s.SimDescription;
            return d != null && d.IsEP11Bot && d.TraitChipManager != null && d.TraitChipManager.HasElement((ulong)TraitChipName.Sentience) && d.LifetimeWish != 0
                && !d.HasCompletedLifetimeWish && WcSlot0(s.DreamsAndPromisesManager) == null && DreamsAndPromisesManager.sMajorWishes.ContainsKey(d.LifetimeWish);
        }

        static void ChstLoaded(object sender, EventArgs e)
        {
            if (!ShortcutOn("chipsstay")) return;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try
                {
                    if (!ChstWishLost(s)) continue;
                    s.DreamsAndPromisesManager.TryAddLifetimeWish();
                    PatchCounters()[kChst + 3]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChst + 2]++; }
            }
        }

        public class ChstHook
        {
            public void GoneHook()
            {
                int[] c = PatchCounters();
                try
                {
                    TraitChipManager m = (TraitChipManager)(object)this;
                    List<TraitChip> chips = m.GetInstalledTraitChips();
                    if (chips.Count > 0 && ChstLivesOn(m))
                    {
                        if (!ShortcutOn("chipsstay")) c[kChst]++;
                        else
                        {
                            for (int i = 0; i < chips.Count; i++) if (chips[i] != null) chips[i].SetOwner(null);
                            c[kChst + 1]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kChst + 2]++; }
                GoneOrig();
            }
            public void GoneOrig() { } // receives TraitChipManager.Dispose
        }

        // ---- splitrelic ----------------------------------------------------------------------------------------------

        // A Sim of the family who does not move out; a grown one first.
        static Sim SrlcStays(Household from, List<Sim> movers)
        {
            Sim any = null;
            foreach (Sim s in from.Sims)
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || movers.Contains(s)) continue;
                if (s.SimDescription.YoungAdultOrAbove) return s;
                if (any == null) any = s;
            }
            return any;
        }

        // EA's body would reach ItemComp.InventoryParent.TryToRemove for an object that is in no inventory. True: dealt with here.
        static bool SrlcKeep(bool on, UniqueObject o, Household from, Household to, List<Sim> movers, bool merge)
        {
            if (o.Unclaimed || from == null || to == null || movers == null || movers.Count == 0 || movers.Count == from.Sims.Count || from != o.Household) return false;
            if (to.HasObtained(o.SpawnedObjectKey) || (o.ItemComp != null && o.ItemComp.InventoryParent != null)) return false;
            if (!(bool)sSrlcAvoid.Invoke(o, new object[] { from, to, movers, merge })) return false;
            int[] c = PatchCounters();
            if (!on) { c[kSrlc]++; return false; }
            // Its owner moves out: one who stays takes the claim, by the step EA uses when an owner dies.
            if (movers.Contains(o.Claimant))
            {
                Sim heir = SrlcStays(from, movers);
                if (heir != null) sSrlcClaim.Invoke(o, new object[] { heir });
            }
            c[kSrlc + 1]++;
            return true;
        }

        public class SrlcHook
        {
            public void SplitHook(Household sourceHousehold, Household targetHousehold, List<Sim> simsMovingToTargetHousehold, bool familyInventoriesWillMerge)
            {
                try { if (SrlcKeep(ShortcutOn("splitrelic"), (UniqueObject)(object)this, sourceHousehold, targetHousehold, simsMovingToTargetHousehold, familyInventoriesWillMerge)) return; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSrlc + 2]++; }
                SplitOrig(sourceHousehold, targetHousehold, simsMovingToTargetHousehold, familyInventoriesWillMerge);
            }
            public void SplitOrig(Household sourceHousehold, Household targetHousehold, List<Sim> simsMovingToTargetHousehold, bool familyInventoriesWillMerge) { } // receives UniqueObject.GameEntryMovingModel_SplitMergeHouseholds
        }

        // ---- soccertickets -------------------------------------------------------------------------------------------

        internal static bool StktFull(int mine, int theirs, int kicks) { return mine + theirs >= 2 * kicks; }

        // Broken off on a festival lot, where EA pays at least one of the two.
        static bool StktHold(bool on, object run, Sim a, Sim b)
        {
            if (StktFull((int)sStktMine.GetValue(run), (int)sStktTheirs.GetValue(run), (int)sStktKicks.GetValue(null))) return false;
            IGameObject goal = ((InteractionInstance)run).Target;
            if (goal == null || goal.LotCurrent == null || goal.LotCurrent.GetMetaAutonomyType != Lot.MetaAutonomyType.FestivalLot || !(a.IsSelectable || b.IsSelectable)) return false;
            int[] c = PatchCounters();
            if (!on) { c[kStkt]++; return false; }
            c[kStkt + 1]++;
            return true;
        }

        public class StktHook
        {
            public void PayHook(bool isDraw, Sim winner, Sim loser)
            {
                try { if (StktHold(ShortcutOn("soccertickets"), this, winner, loser)) return; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStkt + 2]++; }
                PayOrig(isDraw, winner, loser);
            }
            public void PayOrig(bool isDraw, Sim winner, Sim loser) { } // receives SoccerGoal.ShootOut.CheckForGiveFestivalTickets
        }

        // ---- contestlist ---------------------------------------------------------------------------------------------

        // The same contest in two buildings; only the names differ.
        sealed class ClstKind
        {
            internal readonly Type Building, Order, Contestant;
            internal readonly FieldInfo List, Open, Who;
            internal readonly MethodInfo Drop;  // EA's ListSorted is no IList and keeps its own count
            internal ClstKind(Type building, string order, string list)
            {
                const BindingFlags nested = BindingFlags.Public | BindingFlags.NonPublic;
                Building = building;
                Order = building.GetNestedType(order, nested);
                Contestant = building.GetNestedType("Contestant", nested);
                List = building.GetField(list, kInstAll);
                Open = building.GetField("mCompetitionInProgress", kInstAll);
                Who = Contestant == null ? null : Contestant.GetField("mSim", kInstAll);
                Drop = List == null ? null : List.FieldType.GetMethod("RemoveAt", kInstAll);  // swapinvoke-ok: ListSorted.RemoveAt, which nothing swaps
            }
            internal bool Ready { get { return Order != null && Open != null && Who != null && Drop != null; } }
        }
        static readonly ClstKind sClstArb = new ClstKind(typeof(Arboretum), "EnterGardeningCompetition", "mGardeningContestants"),
            sClstVault = new ClstKind(typeof(VaultOfAntiquity), "EnterTriviaCompetition", "mTriviaContestants");

        // Whatever ends EA's contest loop without a place. Finished is how the contest itself ends.
        const ExitReason kClstBroken = ExitReason.Default & ~(ExitReason.Finished | ExitReason.StageComplete);

        // The order is in its part inside the building: from StandardEntry to StandardExit. After that the Sim only walks out.
        static bool ClstIs(ClstKind k, object hole, InteractionInstance i)
        {
            return i != null && k.Order.IsInstanceOfType(i) && object.ReferenceEquals(i.Target, hole) && i.StandardEntryCalled && !i.StandardExitCalled;
        }

        // He is in the contest of this building now, and not just being called away from it.
        static bool ClstInside(ClstKind k, object hole, Sim s)
        {
            return !s.HasBeenDestroyed && !s.HasExitReason(kClstBroken) && s.InteractionQueue != null && (ClstIs(k, hole, s.InteractionQueue.RunningInteraction) || ClstIs(k, hole, s.InteractionQueue.GetHeadInteraction()));
        }

        // While a contest is on, and in the one look that closes it, everybody who still takes part is inside. Whoever is not was broken off today or is left over
        // from another day. Later looks leave the list alone: those who took part go home one after the other then, and the places count them all.
        static void ClstClean(bool on, ClstKind k, object hole)
        {
            int[] c = PatchCounters();
            object list = k.List.GetValue(hole);
            if (list == null) return;
            List<int> gone = null;
            int at = 0;
            foreach (object x in (IEnumerable)list)
            {
                Sim s = (Sim)k.Who.GetValue(x);
                if (s != null && !ClstInside(k, hole, s)) { if (gone == null) gone = new List<int>(); gone.Add(at); }  // no Sim: one of EA's made-up rivals
                at++;
            }
            if (gone == null) return;
            if (!on) { c[kClst] += gone.Count; return; }
            for (int i = gone.Count - 1; i >= 0; i--) { k.Drop.Invoke(list, new object[] { gone[i] }); c[kClst + 1]++; }
        }

        static bool ClstOpen(ClstKind k, object hole)
        {
            try { return (bool)k.Open.GetValue(hole); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kClst + 2]++; return false; }
        }

        static void ClstAfter(bool on, ClstKind k, object hole, bool was, bool now)
        {
            if (!was && !now) return;
            try { ClstClean(on, k, hole); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kClst + 2]++; }
        }

        public class ClstHook
        {
            public bool ArbHook()
            {
                bool was = ClstOpen(sClstArb, this), now = ArbOrig();
                ClstAfter(ShortcutOn("contestlist"), sClstArb, this, was, now);
                return now;
            }
            public bool ArbOrig() { return false; } // receives Arboretum.IsAGardeningCompetitionInProgressAndIfNecessaryStartOne

            public bool VaultHook()
            {
                bool was = ClstOpen(sClstVault, this), now = VaultOrig();
                ClstAfter(ShortcutOn("contestlist"), sClstVault, this, was, now);
                return now;
            }
            public bool VaultOrig() { return false; } // receives VaultOfAntiquity.IsACompetitionInProgressAndIfNecessaryStartOne
        }
    }
}

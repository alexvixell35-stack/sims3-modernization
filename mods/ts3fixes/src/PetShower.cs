using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12304: a pet put up for adoption (petputupitems, petputupfree) and WooHoo in a shower that is already in use
    // (showerwoohoowait, showerwoohoofail). All ON by default, all read per call. [verified, decompiled]
    //
    // petputupitems: SocialWorkerPetPutUpSituation.Leave.CleanUpPet destroys the pet, and with it everything it carries. A sold
    //   horse gives its things to the seller first, a sold Plumbot to the family inventory. Before EA's step every item goes to
    //   the oldest Sim of the family (teen or older) on the lot; if none is home or he can't take it, to the family inventory; as
    //   the last way out onto the ground beside the pet. CleanUpPet runs twice per visit; the second time the pet is gone.
    // petputupfree: GrabPet.Init switches the pet's interactions, autonomy and selection off; only CleanUpPet ends that. When the
    //   situation ends another way (worker deleted, trip) and the pet is still in the family, the four are given back.
    // showerwoohoowait: A clicks WooHoo with B, who is showering. EA puts A's real order at the end of his queue and B showers on
    //   until it has run, deaf to a cancel. Now B's extra shower time goes on only while A's order runs or is next in line; and
    //   when B's shower loop ends (cancel or any other reason) and A is not at the shower yet, B leaves at once. A's order stays
    //   where the player put it; when its turn comes and B is not showering for it, it ends the way EA's own "B is not in the
    //   shower" exit does (Run returns false). If A already stands there, his order is told to stop: EA's next step ends it.
    //   Once the WooHoo itself is going, EA's wait stays.
    // showerwoohoofail: when A's last step to the shower fails, EA skips the act but returns success and marks both Sims as having
    //   had their first WooHoo. The marks go back to what they were, the outfit helper is freed, the order counts as failed.
    // Counters: petputupitems [116523] items would, [116524] items moved, [116525] errors, [116526] of them to the family
    //   inventory, [116527] of them onto the ground; petputupfree [116530] would, [116531] freed, [116532] errors;
    //   showerwoohoowait [116535] would (once per check), [116536] B let go, [116537] errors, [116538] A's order ended because B is
    //   not there, [116539] A told to stop; showerwoohoofail [116545] would, [116546] fixed, [116547] errors.
    public static partial class Fixes
    {
        const int kPshItemWould = 116523, kPshItemFixed = 116524, kPshItemErr = 116525, kPshItemFamily = 116526, kPshItemGround = 116527;
        const int kPshFreeWould = 116530, kPshFreeFixed = 116531, kPshFreeErr = 116532;
        const int kPshWaitWould = 116535, kPshWaitFixed = 116536, kPshWaitErr = 116537, kPshWaitEnded = 116538, kPshWaitStop = 116539;
        const int kPshFailWould = 116545, kPshFailFixed = 116546, kPshFailErr = 116547;
        static FieldInfo sPshPet, sPshPetDesc, sPshInUse, sPshSteam, sPshHelper, sPshReason;
        static PropertyInfo sPshFirst;

        static void ApplyPetShower()
        {
            sPshPet = typeof(SocialWorkerPetPutUpSituation).GetField("mPetToPutUp", kInstAll);
            sPshPetDesc = typeof(SocialWorkerPetPutUpSituation).GetField("mPetToPutUpDesc", kInstAll);
            if (sPshPet == null || sPshPetDesc == null) AppliedLog().Add("petputupitems / petputupfree: EA members not found, not patched");
            else
            {
                Patch(typeof(SocialWorkerPetPutUpSituation.Leave), "CleanUpPet", Type.EmptyTypes, typeof(PshLeaveHook), "Hook", "Orig");
                Patch(typeof(SocialWorkerPetPutUpSituation), "CleanUp", Type.EmptyTypes, typeof(PshPutUpEndHook), "Hook", "Orig");
            }
            sPshInUse = typeof(Shower.WooHoo).GetField("mInUseList", kInstAll);
            sPshSteam = typeof(Shower.WooHoo).GetField("mSteamVfx", kInstAll);
            sPshHelper = typeof(Shower.WooHoo).GetField("mSwitchOutfitHelper", kInstAll);
            sPshReason = typeof(Sim.SwitchOutfitHelper).GetField("mInitReason", kInstAll); // Reason itself stays unset for this constructor
            sPshFirst = typeof(SimDescription).GetProperty("HadFirstWooHoo", kInstAll);
            if (sPshInUse == null || sPshSteam == null || sPshHelper == null || sPshReason == null || sPshFirst == null || sPshFirst.GetSetMethod(true) == null)
            { AppliedLog().Add("showerwoohoowait / showerwoohoofail: EA members not found, not patched"); return; }
            Patch(typeof(Shower.WooHoo), "Run", Type.EmptyTypes, typeof(PshWooHooHook), "Hook", "Orig");
            Patch(typeof(Shower.TakeShower), "DuringShower", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(PshDuringHook), "Hook", "Orig");
            Patch(typeof(Shower), "set_SimInShower", new Type[] { typeof(Sim) }, typeof(PshSetShowerHook), "Hook", "Orig");
            Patch(typeof(ShowerTub), "set_SimInShower", new Type[] { typeof(Sim) }, typeof(PshSetTubHook), "Hook", "Orig");
        }

        // ---- petputupitems
        // the oldest human of the family from teen up who is on the lot (EA's IsAdultSimOnLot, narrowed to the pet's own family)
        static Sim PshReceiver(Household h, Lot lot)
        {
            Sim best = null;
            foreach (Sim s in h.Sims)
            {
                if (s == null || s.HasBeenDestroyed || s.LotCurrent != lot || s.Inventory == null) continue;
                SimDescription d = s.SimDescription;
                if (d == null || !d.TeenOrAbove || (d.DeathStyle != SimDescription.DeathType.None && !d.IsPlayableGhost)) continue;
                if (Household.RoommateManager != null && Household.RoommateManager.IsNPCRoommate(s)) continue; // a roommate would take it along
                if (best == null || d.Age > best.SimDescription.Age) best = s;
            }
            return best;
        }

        // also the harness entry; returns the number of items handed over (or that would be)
        internal static int PshHandOver(Sim pet, Household h, Lot lot)
        {
            if (pet == null || pet.HasBeenDestroyed || h == null || pet.Inventory == null || pet.Inventory.IsEmpty || !h.Contains(pet.SimDescription)) return 0;
            int[] c = PatchCounters();
            List<IGameObject> items = pet.Inventory.FindAll<IGameObject>(false);
            if (!ShortcutOn("petputupitems")) { c[kPshItemWould] += items.Count; return items.Count; }
            Sim to = PshReceiver(h, lot);
            Inventory family = h.SharedFamilyInventory != null ? h.SharedFamilyInventory.Inventory : null;
            int n = 0;
            foreach (IGameObject o in items)
            {
                try
                {
                    if (o == null || o.HasBeenDestroyed) continue;
                    pet.Inventory.RemoveByForce(o);
                    if (to != null && to.Inventory.TryToAdd(o)) { }
                    else if (family != null && family.TryToAdd(o)) c[kPshItemFamily]++;
                    else
                    {
                        World.FindGoodLocationParams p = new World.FindGoodLocationParams(pet.Position);
                        if (GlobalFunctions.PlaceAtGoodLocation(o, p, false)) c[kPshItemGround]++;
                        else { c[kPshItemErr]++; continue; }
                    }
                    n++;
                    c[kPshItemFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kPshItemErr]++; }
            }
            return n;
        }

        public class PshLeaveHook
        {
            public void Hook()
            {
                try
                {
                    SocialWorkerPetPutUpSituation s = ((SocialWorkerPetPutUpSituation.Leave)(object)this).Parent;
                    if (s != null && s.Lot != null) PshHandOver(sPshPet.GetValue(s) as Sim, s.Lot.EffectiveHousehold, s.Lot);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPshItemErr]++; }
                Orig();
            }
            public void Orig() { } // SocialWorkerPetPutUpSituation+Leave.CleanUpPet
        }

        // ---- petputupfree
        // IsNeverSelectable is the last thing GrabPet.Init sets: with it set and the pet still in the family, all four are ours to undo
        internal static bool PshFree(Sim pet, SimDescription d, Household h)
        {
            if (d == null || h == null || !d.IsNeverSelectable || !h.Contains(d)) return false;
            int[] c = PatchCounters();
            if (!ShortcutOn("petputupfree")) { c[kPshFreeWould]++; return false; }
            d.IsNeverSelectable = false;
            if (pet != null && !pet.HasBeenDestroyed)
            {
                pet.EnableInteractions();
                pet.EnableAutonomousInteractions();
                if (pet.Autonomy != null) pet.Autonomy.DecrementAutonomyDisabled();
            }
            c[kPshFreeFixed]++;
            return true;
        }

        public class PshPutUpEndHook
        {
            public void Hook()
            {
                try
                {
                    SimDescription d = sPshPetDesc.GetValue(this) as SimDescription;
                    PshFree(sPshPet.GetValue(this) as Sim, d, d != null ? d.Household : null);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPshFreeErr]++; }
                Orig();
            }
            public void Orig() { } // SocialWorkerPetPutUpSituation.CleanUp
        }

        // ---- showerwoohoowait
        // A's order for this shower: place 0 = running or first, 1 = next, more = other orders before it, -1 = not found
        static Shower.WooHoo PshPartner(Shower.TakeShower ts, out int place)
        {
            place = -1;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                int i = 0;
                foreach (InteractionInstance q in s.InteractionQueue.InteractionList)
                {
                    Shower.WooHoo w = q as Shower.WooHoo;
                    if (w != null && w.TakeShowerInst == ts) { place = i; return w; }
                    i++;
                }
            }
            return null;
        }

        // Pure (also used by the check): B's extra shower time goes on only while A's order runs or is next
        internal static bool PshKeep(int place) { return place == 0 || place == 1; }

        // 0 = A is not there, 1 = at the shower but the act has not begun, 2 = the act has begun
        static int PshStage(Shower.WooHoo w, int place)
        {
            if (w == null || place != 0 || w.Actor == null || w.Actor.CurrentInteraction != w) return 0;
            if (sPshSteam.GetValue(w) != null) return 2;
            if ((bool)sPshInUse.GetValue(w)) return 1;
            // he stands at the door and only waits for his outfit; 0.5 m is our own number
            GameObject o = w.Shower as GameObject;
            return o != null && !w.Actor.IsRouting && (w.Actor.Position - o.GetPositionOfSlot(Slot.RoutingSlot_0)).Length() < 0.5f ? 1 : 0;
        }

        static void PshLetGo(Shower.TakeShower ts)
        {
            ts.HavingWooHoo = false;
            PatchCounters()[kPshWaitFixed]++;
        }

        // inside B's shower, each pass of EA's loop: only in the extra time after the shower itself is done
        static void PshDuring(Shower.TakeShower ts)
        {
            if (!ts.HavingWooHoo || !ts.Actor.HasExitReason(ExitReason.StageComplete)) return;
            int place;
            PshPartner(ts, out place);
            if (PshKeep(place)) return;
            if (!ShortcutOn("showerwoohoowait")) { PatchCounters()[kPshWaitWould]++; return; }
            PshLetGo(ts);
            ts.Actor.AddExitReason(ExitReason.Finished);
        }

        // B's shower loop is over (EA sets SimInShower to null right before it waits for HavingWooHoo to clear)
        static void PshLeaves(Sim b, IShowerable shower)
        {
            Shower.TakeShower ts = b.InteractionQueue != null ? b.InteractionQueue.GetCurrentInteraction() as Shower.TakeShower : null;
            if (ts == null || !ts.HavingWooHoo || ts.Target != shower) return;
            int place;
            Shower.WooHoo w = PshPartner(ts, out place);
            int stage = PshStage(w, place);
            if (stage == 2) return;
            if (!ShortcutOn("showerwoohoowait")) { PatchCounters()[kPshWaitWould]++; return; }
            bool running = w != null && place == 0 && w.Actor != null && w.Actor.CurrentInteraction == w;
            if (running)
            {
                // his way to the shower, or his next step there, fails: EA's own ends of WooHoo.Run
                w.Actor.AddExitReason(ExitReason.CanceledByScript);
                PatchCounters()[kPshWaitStop]++;
            }
            if (stage == 0) PshLetGo(ts); // at the shower: A's own end clears it, his animation still runs on B's state machine
        }

        static void PshSetter(Sim before, Sim value, IShowerable shower)
        {
            if (value != null || before == null) return;
            try { PshLeaves(before, shower); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPshWaitErr]++; }
        }

        public class PshSetShowerHook
        {
            public void Hook(Sim value)
            {
                Shower s = (Shower)(object)this;
                Sim before = s.SimInShower;
                Orig(value);
                PshSetter(before, value, s);
            }
            public void Orig(Sim value) { } // Shower.set_SimInShower
        }

        public class PshSetTubHook
        {
            public void Hook(Sim value)
            {
                ShowerTub s = (ShowerTub)(object)this;
                Sim before = s.SimInShower;
                Orig(value);
                PshSetter(before, value, s);
            }
            public void Orig(Sim value) { } // ShowerTub.set_SimInShower
        }

        public class PshDuringHook
        {
            public void Hook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                Orig(smc, loopData);
                try { PshDuring((Shower.TakeShower)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPshWaitErr]++; }
            }
            public void Orig(StateMachineClient smc, InteractionInstance.LoopData loopData) { } // Shower+TakeShower.DuringShower
        }

        // the start "somebody is showering already": is B still showering for this order? (the other start has EA's own test)
        static bool PshPartnerGone(Shower.WooHoo w)
        {
            if (w.WaitForBToEnterShower) return false;
            Shower.TakeShower ts = w.TakeShowerInst;
            if (ts != null && ts.HavingWooHoo && w.Target != null && !w.Target.HasBeenDestroyed && w.Target.InteractionQueue != null
                && w.Target.InteractionQueue.GetCurrentInteraction() == ts) return false;
            if (!ShortcutOn("showerwoohoowait")) { PatchCounters()[kPshWaitWould]++; return false; }
            PatchCounters()[kPshWaitEnded]++;
            return true;
        }

        // ---- showerwoohoofail: EA's Run returned true; only the act itself changes to the "getting out" outfit helper
        static bool PshSkipped(Shower.WooHoo w, bool hadA, bool hadB)
        {
            Sim.SwitchOutfitHelper h = sPshHelper.GetValue(w) as Sim.SwitchOutfitHelper;
            if (h == null || (Sim.ClothesChangeReason)sPshReason.GetValue(h) == Sim.ClothesChangeReason.GettingOutOfBath) return false;
            if (!ShortcutOn("showerwoohoofail")) { PatchCounters()[kPshFailWould]++; return false; }
            if (!hadA) sPshFirst.SetValue(w.Actor.SimDescription, false, null);
            if (!hadB) sPshFirst.SetValue(w.Target.SimDescription, false, null);
            h.Dispose();
            PatchCounters()[kPshFailFixed]++;
            return true;
        }

        public class PshWooHooHook
        {
            public bool Hook()
            {
                bool hadA = true, hadB = true;
                try
                {
                    Shower.WooHoo w = (Shower.WooHoo)(object)this;
                    if (PshPartnerGone(w)) return false;
                    hadA = w.Actor.SimDescription.HadFirstWooHoo;
                    hadB = w.Target.SimDescription.HadFirstWooHoo;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPshWaitErr]++; }
                bool r = Orig();
                try { if (r && PshSkipped((Shower.WooHoo)(object)this, hadA, hadB)) return false; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPshFailErr]++; }
                return r;
            }
            public bool Orig() { return false; } // Shower+WooHoo.Run
        }
    }
}

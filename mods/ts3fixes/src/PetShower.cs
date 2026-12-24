using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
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
    //   situation ends another way (worker deleted, trip) and the pet is still in the family, the four are given back. Once after a
    //   load the same is done for pets of the played family that an older save kept that way (the signs in PshFrozen).
    // showerwoohoowait: A clicks WooHoo with B, who is showering. EA puts A's real order at the end of his queue and B showers on
    //   until it has run, deaf to a cancel. Now B's extra shower time goes on only while A's order runs or is next in line; and
    //   when B's shower loop ends (cancel or any other reason; seen by a small task) and A is not there yet, B leaves. A's order stays
    //   where the player put it; when its turn comes and B is not showering for it, it ends the way EA's own "B is not in the
    //   shower" exit does (Run returns false). If A already stands there, his order is told to stop: EA's next step ends it
    //   (each route looks at the exit reasons before its first step, also one of no length; and so does EA's shooing).
    //   Once the WooHoo itself is going, EA's wait stays.
    // showerwoohoofail: when A's last step to the shower fails, EA skips the act but returns success and marks both Sims as having
    //   had their first WooHoo. The marks go back to what they were, the outfit helper is freed, the order counts as failed.
    // Counters: petputupitems [116523] items would, [116524] items moved, [116525] errors, [116526] of them to the family
    //   inventory, [116527] of them onto the ground; petputupfree [116530] would, [116531] freed, [116532] errors, [116533] frozen pets found after a load, [116534] passes after a load;
    //   showerwoohoowait [116535] would (once per check), [116536] B let go, [116537] errors, [116538] A's order ended because B is
    //   not there, [116539] A told to stop; showerwoohoofail [116545] would, [116546] fixed, [116547] errors.
    public static partial class Fixes
    {
        const int kPshItemWould = 116523, kPshItemFixed = 116524, kPshItemErr = 116525, kPshItemFamily = 116526, kPshItemGround = 116527;
        const int kPshFreeWould = 116530, kPshFreeFixed = 116531, kPshFreeErr = 116532, kPshFreeOld = 116533, kPshFreePass = 116534;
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
                World.OnWorldLoadFinishedEventHandler -= PshWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += PshWorldLoaded;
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
            Patch(typeof(Shower.WooHooInShower), "Run", Type.EmptyTypes, typeof(PshOrderHook), "Hook", "Orig");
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
                bool loose = false;
                try
                {
                    if (o == null || o.HasBeenDestroyed) continue;
                    pet.Inventory.RemoveByForce(o);
                    loose = true;
                    // the "temporary" add: EA's TryToAdd destroys the item when the taker's family is not the played one (any more)
                    if (to != null && to.Inventory.TryToAddTemporary(o)) { }
                    else if (family != null && family.TryToAddTemporary(o)) c[kPshItemFamily]++;
                    else
                    {
                        World.FindGoodLocationParams p = new World.FindGoodLocationParams(pet.Position);
                        if (GlobalFunctions.PlaceAtGoodLocation(o, p, false)) c[kPshItemGround]++;
                        else { c[kPshItemErr]++; pet.Inventory.TryToAddTemporary(o); continue; } // back to the pet, as without the fix
                    }
                    loose = false;
                    n++;
                    c[kPshItemFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kPshItemErr]++; if (loose && o.ItemComp != null && o.ItemComp.InventoryParent == null) pet.Inventory.TryToAddTemporary(o); }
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
            if (d.DeathStyle != SimDescription.DeathType.None && !d.IsPlayableGhost) return false; // a dying pet has the same flag, from EA's death
            int[] c = PatchCounters();
            if (!ShortcutOn("petputupfree")) { c[kPshFreeWould]++; return false; }
            d.IsNeverSelectable = false;
            if (pet != null && !pet.HasBeenDestroyed)
            {
                // GrabPet.Init resets the pet in between, and the reset already gives the first of the two back
                if (pet.InteractionsAreDisabled(InteractionsDisabledType.UserDirected)) pet.EnableInteractions();
                pet.EnableAutonomousInteractions();
                if (pet.Autonomy != null) pet.Autonomy.DecrementAutonomyDisabled();
            }
            c[kPshFreeFixed]++;
            return true;
        }

        // A pet an adoption visit left frozen: the flag and one more trace of GrabPet.Init are there and no visit has it any more. Others set the flag
        // too: a death (its DeathStyle), a birth (no saving meanwhile), a unicorn that goes back to the wild (left out)
        internal static bool PshFrozen(Sim pet)
        {
            SimDescription d = pet == null || pet.HasBeenDestroyed ? null : pet.SimDescription;
            if (d == null || !d.IsPet || !d.IsNeverSelectable || d.DeathStyle != SimDescription.DeathType.None || d.IsUnicorn) return false;
            // one of the two is enough: every reset, also one at a load, opens the pet's interactions again (InteractionsDisabledComponent.OnReset)
            // and leaves the flag and the missing free will
            if (!pet.InteractionsAreDisabled(InteractionsDisabledType.Autonomous) && (pet.Autonomy == null || !pet.Autonomy.AutonomyDisabled)) return false;
            foreach (Situation s in Situation.sAllSituations)
                if (s is SocialWorkerPetPutUpSituation && !s.SituationExited && sPshPetDesc.GetValue(s) == d) return false;
            return true;
        }

        // in the first Sim minute: in the load event itself neither the player's tuning (Fixes.ApplyTuned, same event) nor EA's own set-up is done
        static void PshWorldLoaded(object sender, EventArgs e)
        {
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, PshLoadPass, "Ts3Fixes.PetPutUpFree", AlarmType.NeverPersisted, null); }
            catch (Exception) { PatchCounters()[kPshFreeErr]++; }
        }

        static void PshLoadPass()
        {
            try
            {
                Household h = Household.ActiveHousehold;
                if (h == null) return;
                int[] c = PatchCounters();
                c[kPshFreePass]++;
                foreach (Sim pet in new List<Sim>(h.Pets))
                {
                    if (!PshFrozen(pet)) continue;
                    c[kPshFreeOld]++;
                    PshFree(pet, pet.SimDescription, h);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPshFreeErr]++; }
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
        // every order for this shower (a third Sim, or two clicks, can hang more than one on it); place = the best place in a queue:
        // 0 = running or first, 1 = next, more = other orders before it, -1 = none
        static List<Shower.WooHoo> PshPartners(Shower.TakeShower ts, out int place)
        {
            place = -1;
            List<Shower.WooHoo> all = new List<Shower.WooHoo>();
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                int i = 0;
                foreach (InteractionInstance q in s.InteractionQueue.InteractionList)
                {
                    Shower.WooHoo w = q as Shower.WooHoo;
                    if (w != null && w.TakeShowerInst == ts) { all.Add(w); if (place < 0 || i < place) place = i; }
                    i++;
                }
            }
            return all;
        }

        // Pure (also used by the check): B's extra shower time goes on only while A's order runs or is next
        internal static bool PshKeep(int place) { return place == 0 || place == 1; }

        static bool PshRuns(Shower.WooHoo w) { return w.Actor != null && w.Actor.CurrentInteraction == w; }

        // 0 = A is not there, 1 = at the shower but the act has not begun, 2 = the act has begun
        static int PshStage(Shower.WooHoo w)
        {
            if (!PshRuns(w)) return 0;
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
            if (!ts.HavingWooHoo) return;
            PshSee(ts); // also picks a running shower up again after a load
            if (!ts.Actor.HasExitReason(ExitReason.StageComplete)) return;
            int place;
            PshPartners(ts, out place);
            if (PshKeep(place)) return;
            if (!ShortcutOn("showerwoohoowait")) { PatchCounters()[kPshWaitWould]++; return; }
            PshLetGo(ts);
            ts.Actor.AddExitReason(ExitReason.Finished);
        }

        // B's shower loop is over (SimInShower is null again) and HavingWooHoo still holds him, or his order is gone and A still comes
        static void PshLeaves(Shower.TakeShower ts)
        {
            int place, top = 0;
            List<Shower.WooHoo> all = PshPartners(ts, out place);
            foreach (Shower.WooHoo w in all) top = Math.Max(top, PshStage(w));
            if (top == 2) return;
            if (!ShortcutOn("showerwoohoowait")) { PatchCounters()[kPshWaitWould]++; return; }
            foreach (Shower.WooHoo w in all)
                if (PshRuns(w))
                {
                    // his way to the shower, or his next step there, fails: EA's own ends of WooHoo.Run
                    w.Actor.AddExitReason(ExitReason.CanceledByScript);
                    PatchCounters()[kPshWaitStop]++;
                }
            if (top == 0) PshLetGo(ts); // at the shower: A's own end clears it, his animation still runs on B's state machine
        }

        // EA's SimInShower setter can't be hooked (the game inlines it, docs/293) and the shower loop ends without a last call, so a
        // small task looks at the showers with a WooHoo order, and ends with the last of them. Not saved: PshSee starts it again.
        class PshEntry { public Shower.TakeShower Ts; public Sim B; public bool Seen; }
        static readonly List<PshEntry> sPshList = new List<PshEntry>();
        static readonly FlagWaitCore.Watcher sPshWatcher = new FlagWaitCore.Watcher();
        internal static void PshQuit() { sPshList.Clear(); sPshWatcher.Quit(); } // world quit

        static void PshSee(Shower.TakeShower ts)
        {
            if (ts == null || ts.Actor == null) return;
            foreach (PshEntry e in sPshList) if (e.Ts == ts) return;
            PshEntry n = new PshEntry();
            n.Ts = ts; n.B = ts.Actor;
            sPshList.Add(n);
            int gen; if (sPshWatcher.Start(out gen)) Simulator.AddObject(new LoopTask(delegate { PshWatch(gen); }));
        }

        static void PshWatch(int gen)
        {
            try
            {
                while (sPshWatcher.Live(gen) && sPshList.Count > 0)
                {
                    for (int i = sPshList.Count - 1; i >= 0; i--)
                    {
                        bool done = true;
                        try { done = PshPass(sPshList[i]); }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kPshWaitErr]++; }
                        if (done) sPshList.RemoveAt(i);
                    }
                    Simulator.Sleep(10u); // EA's own step in the wait it ends
                }
            }
            finally { sPshWatcher.End(gen); }
        }

        // true = nothing left to watch
        static bool PshPass(PshEntry e)
        {
            Shower.TakeShower ts = e.Ts;
            if (!ts.HavingWooHoo) return true;
            bool runs = e.B != null && !e.B.HasBeenDestroyed && e.B.InteractionQueue != null && e.B.InteractionQueue.GetCurrentInteraction() == ts;
            if (runs && ts.Target != null && ts.Target.SimInShower == e.B) { e.Seen = true; return false; }
            if (!e.Seen) return !runs && !PshAnyRuns(ts); // B is still on his way in
            PshLeaves(ts);
            return true;
        }
        static bool PshAnyRuns(Shower.TakeShower ts)
        {
            int place;
            foreach (Shower.WooHoo w in PshPartners(ts, out place)) if (PshRuns(w)) return true;
            return false;
        }

        // "WooHoo with the one in the shower": EA's Run only queues A's order and marks B's shower
        public class PshOrderHook
        {
            public bool Hook()
            {
                bool r = Orig();
                try
                {
                    Shower.WooHooInShower o = (Shower.WooHooInShower)(object)this;
                    Sim b = o.Target != null ? o.Target.SimInShower : null;
                    Shower.TakeShower ts = b != null && b.InteractionQueue != null ? b.InteractionQueue.GetCurrentInteraction() as Shower.TakeShower : null;
                    if (ts != null && ts.HavingWooHoo) PshSee(ts);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPshWaitErr]++; }
                return r;
            }
            public bool Orig() { return false; } // Shower+WooHooInShower.Run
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
            // HavingWooHoo may be off while he still showers: a first order for the same shower has ended (two clicks), EA plays the second
            if (ts != null && (ts.HavingWooHoo || (w.Shower != null && w.Shower.SimInShower == w.Target)) && w.Target != null && !w.Target.HasBeenDestroyed && w.Target.InteractionQueue != null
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
                    if (w.TakeShowerInst != null && w.TakeShowerInst.HavingWooHoo) PshSee(w.TakeShowerInst);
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

using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Pets;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12683. Four orders the game gives and then refuses itself, each ON by default (EA bugs), all hooks always in, switches read per call. Nothing new in a save.
    //
    // litterrefuse  a cat that finds its litter box too dirty, or is scared there, gets CatPeeStart with the "autonomous" mark of the visit. Its tuning forbids
    //               autonomous use, so a cat in real need is refused too. Here CatPee, the act CatPeeStart leads to, is ordered directly: its tuning allows it, and its
    //               limit (bladder not above -40) stays, so a cat without that need still just turns away.
    // sandplay      AutonomousPlayInSand orders PlayInSand with its own "autonomous" mark, and the first line of that one's test refuses those. Here the order
    //               is made again without the mark, but only when the code as it stands did not start the play (simler90's core repairs the same line).
    // meteorlook    the tuning of ReactToMeteorShower allows no lot, so a Sim in the open away from home is refused; that of the older ReactToMeteor allows all. Here the loaded tuning
    //               of this one definition allows all lots, set when a shower starts. The shower calls everybody within 20 m, through walls too; so the
    //               definition's own test then refuses a Sim who is indoors on another lot, as the game did, for every order to react (the call, the warning step, other fixes).
    // waitercomes   PushRoleStartingInteraction orders WaitTables as if by the player, which its tuning forbids. WaitTables does not walk, so with the right mark the
    //               waiter would serve where he stands; the right order is the visit to the cafeteria's lot. There EA's SimulateRole gives him WaitTables.
    // Counters: would (off) / done (on) / errors at the slot of each switch; the fourth: litterrefuse cats without the need, meteorlook orders refused to Sims indoors on another lot. Checks: OrdersRefusedChecks.cs.
    public static partial class Fixes
    {
        const int kLtr = 122310, kSpldog = 122320, kMlk = 122330, kWtc = 122340;
        static readonly Type sLtrUse = typeof(LitterBox).GetNestedType("UseLitterBox", BindingFlags.Public | BindingFlags.NonPublic),
            sMlkReact = typeof(MeteorShower).GetNestedType("ReactToMeteorShower", BindingFlags.Public | BindingFlags.NonPublic),
            sMlkDef = sMlkReact == null ? null : sMlkReact.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyOrdersRefused()
        {
            if (sLtrUse == null) AppliedLog().Add("litterrefuse: not found: LitterBox.UseLitterBox");
            else
            {
                Patch(sLtrUse, "TryPushPeeOnFloor", Type.EmptyTypes, typeof(LtrHook), "FloorHook", "FloorOrig");
                Patch(sLtrUse, "Run", Type.EmptyTypes, typeof(LtrHook), "RunHook", "RunOrig");
            }
            Patch(typeof(Terrain.AutonomousPlayInSand), "Run", Type.EmptyTypes, typeof(SpldogHook), "RunHook", "RunOrig");
            if (sMlkDef == null || sMlkAll == 0) AppliedLog().Add("meteorlook: not found: MeteorShower.ReactToMeteorShower.Definition or Availability.mFlags");
            else
            {
                Patch(sMlkDef, "Test", new Type[] { typeof(Sim), typeof(MeteorShower), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(MlkTestHook), "TestHook", "TestOrig");
                // never the lots without the rule for Sims indoors
                if (EpSwapCount(typeof(MlkTestHook)) == 0) AppliedLog().Add("meteorlook: the test hook did not go in, the tuning stays");
                else Patch(typeof(MeteorShower), "StartBroadcaster", Type.EmptyTypes, typeof(MlkHook), "StartHook", "StartOrig");
            }
            Patch(typeof(FutureFoodSynthesizer), "PushRoleStartingInteraction", new Type[] { typeof(Sim) }, typeof(WtcHook), "PushHook", "PushOrig");
        }

        // ---- litterrefuse --------------------------------------------------------------------------------------------------

        static System.Collections.Generic.List<Sim> sLtrSeen;  // check only: the cats whose visit came to the order

        // true: the cat goes here, after "trigger".
        static bool LtrPee(InteractionInstance visit, InteractionInstance trigger)
        {
            int[] c = PatchCounters();
            try
            {
                Sim cat = visit.InstanceActor;
                if (cat == null || cat.InteractionQueue == null) return false;
                Sim.CatPee pee = Sim.CatPee.PeeOutdoorSingleton.CreateInstance(cat, cat, new InteractionPriority(InteractionPriorityLevel.High), true, true) as Sim.CatPee;  // "outdoor": as EA's 95 %; from a litter box neither kind walks anywhere
                if (pee == null) return false;
                pee.FromLitterBox = true;
                if (sLtrSeen != null) sLtrSeen.Add(cat);
                if (!pee.Test()) { c[kLtr + 3]++; return false; }  // EA's limit: the bladder is above -40. A neat cat also comes for the trait alone, with no need at all
                if (!ShortcutOn("litterrefuse")) { c[kLtr]++; return false; }
                if (!cat.InteractionQueue.TryPushAsContinuation(trigger, pee)) return false;
                c[kLtr + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kLtr + 2]++; return false; }
        }

        // The scare at the box that EA has just put into the queue, when its CatPeeStart did not follow; else null.
        static InteractionInstance LtrScare(InteractionInstance visit)
        {
            InteractionInstance scare = null;
            Sim cat = visit.InstanceActor;
            if (cat == null || cat.InteractionQueue == null) return null;
            foreach (InteractionInstance i in cat.InteractionQueue.InteractionList)
            {
                if (i is Sim.CatPeeStart || i is Sim.CatPee) return null;
                if (i is Sim.PetStartle && i.Target == visit.Target) scare = i;
            }
            return scare;
        }

        public class LtrHook
        {
            public bool FloorHook()
            {
                InteractionInstance visit = (InteractionInstance)(object)this;
                return FloorOrig() || LtrPee(visit, visit);
            }
            public bool FloorOrig() { return false; } // receives LitterBox.UseLitterBox.TryPushPeeOnFloor
            public bool RunHook()
            {
                bool r = RunOrig();
                if (!r) return false;
                InteractionInstance visit = (InteractionInstance)(object)this, scare = LtrScare(visit);
                if (scare != null) LtrPee(visit, scare);
                return true;
            }
            public bool RunOrig() { return false; } // receives LitterBox.UseLitterBox.Run
        }

        // ---- sandplay ------------------------------------------------------------------------------------------------------

        static InteractionInstance SpldogOrder(InteractionInstance self, bool autonomous)
        {
            Sim child = self.InstanceActor;
            Terrain.PlayInSand play = Terrain.PlayInSand.Singleton.CreateInstance(Terrain.Singleton, child, self.GetPriority(), autonomous, self.CancellableByPlayer) as Terrain.PlayInSand;
            if (play == null) return null;
            play.Hit = new GameObjectHit(GameObjectHitType.LotTerrain);
            play.Hit.mPoint = child.Position;
            return play;
        }

        // started: what the code as it stands answered (EA's: false for every autonomous order; a core mod's: true).
        static bool SpldogStart(InteractionInstance self, bool started)
        {
            if (started) return true;
            int[] c = PatchCounters();
            try
            {
                if (self.InstanceActor == null || self.InstanceActor.InteractionQueue == null) return false;
                InteractionInstance play = SpldogOrder(self, false);
                if (play == null || !play.Test()) return false;  // no sand here, or another good reason
                if (!ShortcutOn("sandplay")) { c[kSpldog]++; return false; }
                if (!self.InstanceActor.InteractionQueue.PushAsContinuation(play, false)) return false;
                c[kSpldog + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSpldog + 2]++; return false; }
        }

        public class SpldogHook
        {
            public bool RunHook() { return SpldogStart((InteractionInstance)(object)this, RunOrig()); }
            public bool RunOrig() { return false; } // receives Terrain.AutonomousPlayInSand.Run
        }

        // ---- meteorlook ----------------------------------------------------------------------------------------------------

        static bool sMlkSet;  // the flag on the loaded tuning is ours
        static readonly FieldInfo sMlkFlags = typeof(Availability).GetField("mFlags", kInstAll);  // its enum is internal
        static readonly int sMlkAll = MlkBit("AllowOnAllLots"), sMlkAny = sMlkAll | MlkBit("AllowOnCommunityLots") | MlkBit("AllowGreetedSims")
            | MlkBit("AllowNonGreetedSimsIfObjectOutsideUserDirected") | MlkBit("AllowNonGreetedSimsIfObjectOutsideAutonomous");

        static int MlkBit(string name) { return sMlkFlags == null || !Enum.IsDefined(sMlkFlags.FieldType, name) ? 0 : Convert.ToInt32(Enum.Parse(sMlkFlags.FieldType, name)); }
        static int MlkFlags(InteractionTuning t) { return Convert.ToInt32(sMlkFlags.GetValue(t.Availability)); }
        static void MlkFlags(InteractionTuning t, int flags) { sMlkFlags.SetValue(t.Availability, Enum.ToObject(sMlkFlags.FieldType, flags)); }

        static InteractionTuning MlkTuning(MeteorShower m)
        {
            return new InteractionObjectPair((InteractionDefinition)sMlkReact.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null), m).Tuning;
        }

        static void MlkTune(MeteorShower m)
        {
            int[] c = PatchCounters();
            try
            {
                InteractionTuning t = MlkTuning(m);
                if (t == null) return;
                bool on = ShortcutOn("meteorlook");
                if (sMlkSet && !on) { MlkFlags(t, MlkFlags(t) & ~sMlkAll); sMlkSet = false; }
                bool none = (MlkFlags(t) & sMlkAny) == 0;  // somebody else's tuning that allows any other lot is left alone
                if (none && on) { MlkFlags(t, MlkFlags(t) | sMlkAll); sMlkSet = true; }
                if (none && !on) c[kMlk]++;
                if (on && sMlkSet) c[kMlk + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kMlk + 2]++; }
        }

        public class MlkHook
        {
            public void StartHook()
            {
                MlkTune((MeteorShower)(object)this);
                StartOrig();
            }
            public void StartOrig() { } // receives MeteorShower.StartBroadcaster
        }

        // true: this order passes only because the lots are allowed now, and the Sim is safe where he is. The game's own lot rule (Autonomy.CheckAvailabilityOnLot)
        // lets a Sim react who is indoors on the shower's lot, or whose home it is, and asks nothing for a shower on the street: that stays.
        static bool MlkStay(Sim a, MeteorShower m)
        {
            if (!sMlkSet || a == null || m == null || a.IsOutside) return false;
            Lot lot = m.LotCurrent;
            if (lot == null || lot.IsWorldLot || lot == a.LotHome || lot.IsResidentialOwnedBy(a)) return false;
            return a.LotCurrent != lot || a.IsInPublicResidentialRoom;
        }

        public class MlkTestHook
        {
            public bool TestHook(Sim a, MeteorShower target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                int[] c = PatchCounters();
                try
                {
                    if (!MlkStay(a, target)) return true;
                    c[kMlk + 3]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMlk + 2]++; return true; }
            }
            public bool TestOrig(Sim a, MeteorShower target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives ReactToMeteorShower.Definition.Test
        }

        // ---- waitercomes ---------------------------------------------------------------------------------------------------

        // true: the waiter has the order to come.
        static bool WtcCome(FutureFoodSynthesizer place, Sim sim)
        {
            int[] c = PatchCounters();
            try
            {
                if (sim == null || sim.InteractionQueue == null || sim.IsSelectable || sim.LotCurrent == null) return false;
                Lot lot = place.LotCurrent;
                if (lot == null || !lot.IsCommunityLot || sim.LotCurrent == lot) return false;
                if (sim.InteractionQueue.HasInteractionOfType((InteractionDefinition)Sim.GoToLotThatSatisfiesMyRole.Singleton)) return false;  // StartRole has sent him already
                // EA's priority for this push: it waits behind everything that matters more
                InteractionInstance visit = VisitCommunityLot.Singleton.CreateInstance(lot, sim, new InteractionPriority(InteractionPriorityLevel.Autonomous), false, false);
                if (!ShortcutOn("waitercomes"))
                {
                    if (visit.Test()) c[kWtc]++;
                    return false;
                }
                if (!sim.InteractionQueue.AddAfterCheckingForDuplicates(visit)) return false;
                c[kWtc + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWtc + 2]++; return false; }
        }

        public class WtcHook
        {
            public void PushHook(Sim sim)
            {
                if (!WtcCome((FutureFoodSynthesizer)(object)this, sim)) PushOrig(sim);
            }
            public void PushOrig(Sim sim) { } // receives FutureFoodSynthesizer.PushRoleStartingInteraction
        }
    }
}

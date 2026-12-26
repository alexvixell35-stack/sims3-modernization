using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12306: a hot tub's boom box, and the partner's half of three WooHoo orders. Both ON by default, read per call. [verified, decompiled]
    //
    // tubboombox: the last Sim out of a hot tub puts the boom box in his inventory, whoever owns it (his Run asks for the owner,
    //   his Cleanup doesn't). One that isn't his household's is treated as when an NPC is the last one out: back to its owners if
    //   there are any, else it stays. EA leaves it there invisible (faded out first): it is shown again.
    // woohoopartnernext: in the all-in-one bathroom, a leaf pile or hay stack and the pet house the partner's half goes to the END of the
    //   partner's queue; bed, time machine and trailer put it next. The other Sim waits up to 30 minutes and gives up. Here it goes next as
    //   well, when the player ordered the WooHoo or no order of the player waits there. EA's own AddNext: nothing is taken out, the running
    //   order goes on. Never next in front of an order of higher priority: EA would throw the half out.
    // Counters: tubboombox [116587] would, [116588] put back on the tub first (both ways), [116589] errors, [116590] shown again, [116591] back to its owners;
    //   woohoopartnernext [116597] would, [116598] put next, [116599] errors, [116600] left behind the player's orders, [116601] EA's AddNext said no.
    public static partial class Fixes
    {
        const int kTwhBoxWould = 116587, kTwhBoxFixed = 116588, kTwhBoxErr = 116589, kTwhBoxShown = 116590, kTwhBoxHome = 116591;
        const int kTwhNextWould = 116597, kTwhNextFixed = 116598, kTwhNextErr = 116599, kTwhNextKept = 116600, kTwhNextRefused = 116601;
        static MethodInfo sTwhReturn;
        static Type sTwhHalfBath, sTwhHalfPile, sTwhHalfPet;

        static void ApplyTubWooHoo()
        {
            sTwhReturn = typeof(HotTubBase).GetMethod("ReturnBoomboxToOwnerHousehold", kInstAll);
            if (sTwhReturn == null) AppliedLog().Add("tubboombox: EA member not found, not patched");
            else Patch(typeof(HotTubBase.GetOut), "Cleanup", Type.EmptyTypes, typeof(TwhOutHook), "Hook", "Orig");
            sTwhHalfBath = typeof(AllInOneBathroom).GetNestedType("WoohooInAllInOneBathroomB", BindingFlags.NonPublic | BindingFlags.Public);
            sTwhHalfPile = typeof(LeafPile).GetNestedType("WoohooInPileOrStackB", BindingFlags.NonPublic | BindingFlags.Public);
            sTwhHalfPet = typeof(PetHouse).GetNestedType("WoohooPetHouseB", BindingFlags.NonPublic | BindingFlags.Public);
            if (sTwhHalfBath == null || sTwhHalfPile == null || sTwhHalfPet == null) AppliedLog().Add("woohoopartnernext: EA class not found, not patched");
            else Patch(typeof(InteractionQueue), "Add", new Type[] { typeof(InteractionInstance) }, typeof(TwhAddHook), "Hook", "Orig");
        }

        // ---- tubboombox
        // The box when nobody is in the tub any more: EA is about to fade it out
        static StereoCheap TwhBox(HotTubBase.GetOut g)
        {
            HotTubBase tub = g.Target;
            if (tub == null || g.Actor == null || tub.HasBeenDestroyed || tub.ActorsUsingMe.Count >= 1) return null;
            return tub.GetContainedObject(tub.BoomboxSlot) as StereoCheap;
        }

        public class TwhOutHook
        {
            public void Hook()
            {
                HotTubBase tub = null;
                StereoCheap box = null;
                bool aside = false;
                try
                {
                    HotTubBase.GetOut g = (HotTubBase.GetOut)(object)this;
                    box = TwhBox(g);
                    if (box != null)
                    {
                        tub = g.Target;
                        bool foreign = !g.Actor.IsNPC && !box.SimIsInOwnerHousehold(g.Actor);
                        if (!ShortcutOn("tubboombox")) { if (foreign) PatchCounters()[kTwhBoxWould]++; box = null; }
                        else if (foreign)
                        {
                            box.TurnOff();
                            box.UnParent();  // EA's Cleanup finds the slot empty
                            aside = true;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTwhBoxErr]++; }
                try { Orig(); }
                finally { if (box != null) TwhPutBack(tub, box, aside); }
            }
            public void Orig() { } // HotTubBase+GetOut.Cleanup
        }

        static void TwhPutBack(HotTubBase tub, StereoCheap box, bool aside)
        {
            try
            {
                if (box.HasBeenDestroyed) return;
                if (aside)
                {
                    box.ParentToSlot(tub, tub.BoomboxSlot);
                    PatchCounters()[kTwhBoxFixed]++;
                    ((TwhVoid)Bind(typeof(TwhVoid), tub, sTwhReturn))();
                    if (box.InInventory) { PatchCounters()[kTwhBoxHome]++; return; }
                }
                if (tub.GetContainedObject(tub.BoomboxSlot) != box) return;
                box.SetOpacity(1f, 0f);
                if (!aside) PatchCounters()[kTwhBoxShown]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTwhBoxErr]++; }
        }
        delegate void TwhVoid();

        // ---- woohoopartnernext
        // 0 as EA does (nothing to overtake, or a waiting order of higher priority), 1 next, 2 stays behind the player's orders
        internal static int TwhNextRule(InteractionQueue q, InteractionInstance half)
        {
            Sim partner = half.InstanceActor, asker = half.Target as Sim;
            bool clicked = !half.Autonomous && asker != null && asker.IsSelectable, waits = false, players = false, higher = false;
            foreach (InteractionInstance w in q.InteractionList)
            {
                if (q.IsRunning(w, true)) continue;
                waits = true;
                if (w.GetPriority().CompareTo(half.GetPriority()) > 0) { higher = true; break; }
                if (!w.Autonomous && partner != null && partner.IsSelectable) players = true;
            }
            return TwhNextPick(clicked, players, waits, higher);
        }

        static int TwhNextPick(bool clicked, bool players, bool waits, bool higher) { return !waits || higher ? 0 : clicked || !players ? 1 : 2; }

        static bool TwhNext(InteractionQueue q, InteractionInstance entry)
        {
            try
            {
                Type t = entry == null ? null : entry.GetType();
                if (t == null || (t != sTwhHalfBath && t != sTwhHalfPile && t != sTwhHalfPet)) return false;
                int rule = TwhNextRule(q, entry);
                if (rule == 2) PatchCounters()[kTwhNextKept]++;
                if (rule != 1) return false;
                if (ShortcutOn("woohoopartnernext")) return true;
                PatchCounters()[kTwhNextWould]++;
            }
            catch (Exception) { PatchCounters()[kTwhNextErr]++; }
            return false;
        }

        public class TwhAddHook
        {
            public bool Hook(InteractionInstance entry)
            {
                if (TwhNext((InteractionQueue)(object)this, entry))
                {
                    if (((InteractionQueue)(object)this).AddNext(entry)) { PatchCounters()[kTwhNextFixed]++; return true; }
                    PatchCounters()[kTwhNextRefused]++;
                }
                return Orig(entry);
            }
            public bool Orig(InteractionInstance entry) { return false; } // InteractionQueue.Add(InteractionInstance)
        }
    }
}

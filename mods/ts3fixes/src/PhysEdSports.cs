using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // physedsports (tuning kPhysEdSports, ON by default, restores EA's intended opportunity; docs/3401).
    //
    // [verified, decompiled Stadium.PlayCollegiateSport.InRabbitHole; EA data OpportunitiesSetup EP9_Academics_PhysEd_11]
    // The University Phys Ed extra-credit task "EP9_Academics_PhysEd_11" counts kPlayCollegiateSports (EventListenerInfo1
    // = kPlayCollegiateSports,1, target Stadium, timeout one Sim day, repeat Always). That id exists only in the enum:
    // PlayCollegiateSport.InRabbitHole sends kPlaySportsAtStadium(Actor, Target) after a completed loop, and nothing
    // sends kPlayCollegiateSports. So the task always fails after a day (EP9_ExtraCreditFailure) and is offered again.
    // Fix: a swap of InRabbitHole (installed only when the switch is on at load) runs EA's body and, when it returns
    // true (the same condition EA uses for kPlaySportsAtStadium), also sends kPlayCollegiateSports with the same actor and
    // target. No other change; the existing event is still sent by EA's body.
    //
    // Counters: [34010] would (a completed collegiate game, runtime switch off), [34011] fixed (events sent), [34012]
    // errors. 34013-34019 spare. Check: PhysEdSportsChecks.cs.
    public static partial class Fixes
    {
        const int kPesWould = 34010, kPesFixed = 34011, kPesErrors = 34012;
        static readonly int kSwPhysEdSports = SwSlot("physedsports");

        static void ApplyPhysEdSports()
        {
            if (!ShortcutOn("physedsports")) return;
            Type pcs = typeof(Stadium).GetNestedType("PlayCollegiateSport", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (pcs == null) { AppliedLog().Add("physedsports: Stadium.PlayCollegiateSport not found, not patched"); return; }
            Patch(pcs, "InRabbitHole", Type.EmptyTypes, typeof(PesHook), "RunHook", "RunOrig");
        }

        // After a collegiate game: what EA's body would have sent alongside kPlaySportsAtStadium. Public: the repro calls it.
        public static bool PesAfter(Sim actor, IGameObject target, bool succeeded)
        {
            try
            {
                if (!succeeded || actor == null) return false;
                int[] c = PatchCounters();
                if (!SwOn(kSwPhysEdSports)) { c[kPesWould]++; return false; }
                EventTracker.SendEvent(EventTypeId.kPlayCollegiateSports, actor, target);
                c[kPesFixed]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPesErrors]++; return false; }
        }

        public class PesHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                InteractionInstance ia = (InteractionInstance)(object)this;
                PesAfter(ia.InstanceActor, ia.Target, r);
                return r;
            }
            public bool RunOrig() { return false; } // receives Stadium.PlayCollegiateSport.InRabbitHole's body
        }
    }
}

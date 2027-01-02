using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two choices of a Sim that can only be refused, made again and again (docs/12760). Both on by default. No tuning change, nothing in a save.
    //   emptytalk  [125150-125154] would / done / errors / empty looks for a talk noted / partners left out because their present action counts as sleep
    //   nursesleep [125160-125162] would / done / errors
    //
    // emptytalk [verified, decompiled Sim.SocializeWith and SocialInteractionA.Definition]: a Sim first chooses a partner and then looks for a talk. The choice asks
    // CanSocializeWith(null, ...), so every rule that belongs to a talk (umbrella, glass, the partner goes to sleep) is skipped. Run then finds no talk, returns false and
    // gives no exit reason: EA's block time does not start, the score stays, and the same partner is chosen again. Here the pair is noted for 30 game minutes.
    // Only the choice is touched (a search of the autonomy is running). EA's own scripts push SocializeWith too (going inside on a visit, an audition): they pass.
    public static partial class Fixes
    {
        const int kTmoTalk = 125150, kTmoNurse = 125160, kTmoNotes = 64;
        const float kTmoMinutes = 30f;

        // The notes, a ring: who, with whom, from when until when (ticks). Object ids only, so nothing is kept alive.
        static readonly ulong[] sTmoWho = new ulong[kTmoNotes], sTmoWith = new ulong[kTmoNotes];
        static readonly long[] sTmoFrom = new long[kTmoNotes], sTmoUntil = new long[kTmoNotes];
        static int sTmoNext;
        static bool sTmoAny;

        static void ApplyTalkMemo()
        {
            Type[] test = new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
            if (Patch(typeof(Sim.SocializeWith), "Run", Type.EmptyTypes, typeof(TmoRunHook), "RunHook", "RunOrig"))
            {
                Patch(typeof(Sim.SocializeWith.InteractionTuningDefinition), "Test", test, typeof(TmoPickHook), "TestHook", "TestOrig");
                World.OnWorldQuitEventHandler -= TmoQuit;
                World.OnWorldQuitEventHandler += TmoQuit;
            }
            Type nurse = typeof(Sim.FoalNurse).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
            if (nurse == null) AppliedLog().Add("nursesleep: not found: Sim.FoalNurse.Definition");
            else Patch(nurse, "Test", test, typeof(TmoNurseHook), "TestHook", "TestOrig");
        }

        static void TmoError(string name, int at, Exception e)
        {
            if (PatchCounters()[at + 2]++ < 5) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message);
        }

        // ---- emptytalk -----------------------------------------------------------------------------------------------------

        static void TmoQuit(object sender, EventArgs e) { TmoForget(); }
        static void TmoForget()
        {
            for (int i = 0; i < kTmoNotes; i++) { sTmoWho[i] = 0; sTmoWith[i] = 0; }
            sTmoNext = 0;
            sTmoAny = false;
        }

        // A clock that was put back ends a note as well.
        internal static bool TmoTimely(long from, long until, long now) { return now >= from && now < until; }

        static int TmoFind(ulong who, ulong with)
        {
            for (int i = 0; i < kTmoNotes; i++) if (sTmoWho[i] == who && sTmoWith[i] == with) return i;
            return -1;
        }

        static void TmoNote(Sim who, Sim with)
        {
            try
            {
                if (who == null || with == null || who.HasBeenDestroyed || with.HasBeenDestroyed) return;
                int i = TmoFind(who.ObjectId.Value, with.ObjectId.Value);
                if (i < 0) { i = sTmoNext; sTmoNext = (sTmoNext + 1) % kTmoNotes; }
                sTmoFrom[i] = SimClock.CurrentTime().Ticks;
                sTmoUntil[i] = sTmoFrom[i] + SimClock.ConvertToTicks(kTmoMinutes, TimeUnit.Minutes);
                sTmoWho[i] = who.ObjectId.Value;
                sTmoWith[i] = with.ObjectId.Value;
                sTmoAny = true;
                PatchCounters()[kTmoTalk + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TmoError("emptytalk", kTmoTalk, e); }
        }

        static bool TmoNoted(Sim who, Sim with)
        {
            if (!sTmoAny) return false;
            int i = TmoFind(who.ObjectId.Value, with.ObjectId.Value);
            return i >= 0 && TmoTimely(sTmoFrom[i], sTmoUntil[i], SimClock.CurrentTime().Ticks);
        }

        // EA refuses every talk by free will with a partner whose present action counts as sleep, also when it is none (a Plumbot that recharges, a child that is read
        // to). Two things that are no talks can still be offered: the question to move in, to the selected Sim, and what one may ask a Sim at work.
        static bool TmoRests(Sim with)
        {
            return with != Sim.ActiveActor && with.Service == null && with.InteractionQueue != null && with.InteractionQueue.GetHeadInteraction() is ISleeping;
        }

        static bool TmoLeavesOut(Sim who, Sim with)
        {
            try
            {
                if (who == null || with == null || who.Autonomy == null || who.Autonomy.CurrentSearchType == AutonomySearchType.None) return false;
                bool rests = TmoRests(with);
                if (!rests && !TmoNoted(who, with)) return false;
                bool on = ShortcutOn("emptytalk");
                int[] c = PatchCounters();
                c[on ? kTmoTalk + 1 : kTmoTalk]++;
                if (on && rests) c[kTmoTalk + 4]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TmoError("emptytalk", kTmoTalk, e); return false; }
        }

        public class TmoRunHook
        {
            public bool RunHook()
            {
                bool talk = RunOrig();
                if (!talk) TmoNote(((Interaction<Sim, Sim>)(object)this).Actor, ((Interaction<Sim, Sim>)(object)this).Target);
                return talk;
            }
            public bool RunOrig() { return false; } // receives Sim.SocializeWith.Run: false only when FindBestSocial has found nothing
        }

        public class TmoPickHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !(isAutonomous && TmoLeavesOut(a, target));
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Sim.SocializeWith.InteractionTuningDefinition.Test
        }

        // ---- nursesleep ----------------------------------------------------------------------------------------------------
        // [verified, decompiled Sim.FoalNurse]: the test asks only for a female parent. Run goes to her (into her box stall first) and BeginSocialInteraction refuses
        // without an exit reason while she sleeps or is in a car. A mare never gets the labour moodlet of a human (PetPregnancy has its own rules), so it is not asked.

        static bool TmoMotherRefuses(Sim foal, Sim mother)
        {
            return mother.IsSleeping && !SocialInteraction.CanInteractWithSleepingSim(foal, mother)
                || mother.SimRoutingComponent != null && mother.SimRoutingComponent.IsInCarSequence();
        }

        static bool TmoLetsHerBe(Sim foal, Sim mother)
        {
            try
            {
                if (!TmoMotherRefuses(foal, mother)) return false;
                bool on = ShortcutOn("nursesleep");
                PatchCounters()[on ? kTmoNurse + 1 : kTmoNurse]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TmoError("nursesleep", kTmoNurse, e); return false; }
        }

        public class TmoNurseHook
        {
            public bool TestHook(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return TestOrig(actor, target, isAutonomous, ref greyedOutTooltipCallback) && !(isAutonomous && TmoLetsHerBe(actor, target));
            }
            public bool TestOrig(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Sim.FoalNurse.Definition.Test
        }
    }
}

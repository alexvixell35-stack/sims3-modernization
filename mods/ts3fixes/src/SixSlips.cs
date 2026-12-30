using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two slips in EA's code (docs/12602), each with its own switch, both on. [verified, decompiled]
    //   halfpipeturn: UseHalfPipe takes the whole time since the start off the turn again and again, so a turn with others in line ends far too early.
    //   romanceperk: Player -> Don Juan (and Manipulator <-> Casanova) use the same list of better romantic socials: it is taken away again right after it was given.
    // Counters: halfpipeturn [120866] would / [120867] done / [120868] errors, romanceperk [120875-120877] the same.
    public static partial class Fixes
    {
        const int kSvBoard = 120866, kSvPerk = 120875;
        const BindingFlags kSvInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, kSvStat = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly FieldInfo sSvPerks = typeof(SocialComponent).GetField("IncreasedEffectiveness", kSvInst);
        static readonly Type sSvRide = typeof(HalfPipe).GetNestedType("UseHalfPipe", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sSvStart = sSvRide == null ? null : sSvRide.GetField("mStartTime", kSvInst);
        static readonly FieldInfo sSvTurn = sSvRide == null ? null : sSvRide.GetField("mMaxTimeIfTakingTurns", kSvInst);

        static void ApplySixSlips()
        {
            if (sSvPerks != null) Patch(typeof(ReputationStatistics), "SetReputation", new Type[] { typeof(SimDescription), typeof(Reputation) }, typeof(SvPerkHook), "RepHook", "RepOrig");
            else AppliedLog().Add("romanceperk: SocialComponent.IncreasedEffectiveness not found, not patched");
            if (sSvStart != null && sSvTurn != null) Patch(sSvRide, "LoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(SvBoardHook), "RideHook", "RideOrig");
            else AppliedLog().Add("halfpipeturn: UseHalfPipe.mStartTime not found, not patched");
        }

        public class SvBoardHook
        {
            // on: the time since the last round is taken off here and the start moves on, so EA's own subtraction right after it is 0
            public void RideHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                if (ShortcutOn("halfpipeturn"))
                {
                    DateAndTime now = SimClock.CurrentTime();
                    float passed = (now - (DateAndTime)sSvStart.GetValue(this)).Minute;
                    sSvTurn.SetValue(this, (float)sSvTurn.GetValue(this) - passed);
                    sSvStart.SetValue(this, now);
                    PatchCounters()[kSvBoard + 1]++;
                }
                else PatchCounters()[kSvBoard]++;
                RideOrig(smc, ld);
            }

            public void RideOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { } // receives HalfPipe.UseHalfPipe.LoopCallback
        }

        static List<SocialManager.SocialEffectiveness> SvPerks(SocialComponent s) { return (List<SocialManager.SocialEffectiveness>)sSvPerks.GetValue(s); }

        public class SvPerkHook
        {
            public void RepHook(SimDescription who, Reputation rep)
            {
                RepOrig(who, rep);
                string list = rep == Reputation.Manipulator || rep == Reputation.Casanova ? "kRomancerReputationTrackIncreasedSocialEffectiveness"
                    : rep == Reputation.Player || rep == Reputation.DonJuan ? "kExperiencedReputationTrackIncreasedSocialEffectiveness" : null;
                SocialComponent social = list == null || who == null || who.CreatedSim == null ? null : who.CreatedSim.SocialComponent;
                if (social == null) return;
                bool on = ShortcutOn("romanceperk"), lost = false;
                foreach (SocialManager.SocialEffectiveness e in (SocialManager.SocialEffectiveness[])typeof(RomanceVisibilityState).GetField(list, kSvStat).GetValue(null))
                {
                    if (SvPerks(social).Contains(e)) continue;
                    lost = true;
                    if (on) social.AddIncreasedEffectiveness(e);
                }
                if (lost) PatchCounters()[on ? kSvPerk + 1 : kSvPerk]++;
            }

            public void RepOrig(SimDescription who, Reputation rep) { } // receives ReputationStatistics.SetReputation
        }
    }
}

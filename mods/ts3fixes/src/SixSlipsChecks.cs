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
    // Harness checks of SixSlips.cs (docs/12602), one per switch. They call EA's own methods and put everything back but the traits of the test Sim.
    public static partial class Fixes
    {
        delegate string SvForce(Sim a, Sim b, bool on);

        public static object HalfPipeTurnCheck(string what) { return SvCheck("halfpipeturn", kSvBoard, what, SvBoardForce); }
        public static object RomancePerkCheck(string what) { return SvCheck("romanceperk", kSvPerk, what, SvPerkForce); }

        static object SvCheck(string sw, int slot, string what, SvForce force)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else
                {
                    Sim a = PlumbBob.SelectedActor, b = null;
                    if (a != null) foreach (Sim s in a.Household.Sims) if (s != a && s.IsHuman) { b = s; break; }
                    line += b == null ? "two Sims needed; verdict: UNKNOWN" : force(a, b, on);
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        static string SvVerdict(bool good, bool broken, bool on) { return "; verdict: " + (good && on ? "FIXED" : broken && !on ? "BROKEN" : "WRONG"); }

        delegate void SvRide(StateMachineClient smc, InteractionInstance.LoopData ld);

        static string SvBoardForce(Sim a, Sim b, bool on)
        {
            object ride = Activator.CreateInstance(sSvRide, true);
            ((InteractionInstance)ride).InstanceActor = a;
            sSvRide.GetField("Actor", kSvInst).SetValue(ride, a);
            sSvRide.GetField("mLastTimeFailChecked", kSvInst).SetValue(ride, SimClock.CurrentTime());
            sSvTurn.SetValue(ride, 1000f);
            sSvStart.SetValue(ride, SimClock.CurrentTime() - new DateAndTime(SimClock.ConvertToTicks(5f, TimeUnit.Minutes)));
            SvRide round = (SvRide)Bind(typeof(SvRide), ride, sSvRide.GetMethod("LoopCallback", kSvInst));
            for (int i = 0; i < 4; i++)
            {
                try { round(null, new InteractionInstance.LoopData()); }
                catch (NullReferenceException) { }  // EA's last line tells the animation the skill level: there is none in this check
            }
            float gone = 1000f - (float)sSvTurn.GetValue(ride);
            return "five minutes on the board, four rounds: " + gone.ToString("0") + " minutes taken off the turn" + SvVerdict(Math.Abs(gone - 5f) < 0.2f, Math.Abs(gone - 20f) < 0.2f, on);
        }


        static string SvPerkForce(Sim a, Sim b, bool on)
        {
            SimDescription d = b.SimDescription;
            SocialComponent s = b.SocialComponent;
            d.SetReputation(Reputation.None);
            List<SocialManager.SocialEffectiveness> before = new List<SocialManager.SocialEffectiveness>(SvPerks(s));
            d.SetReputation(Reputation.Player);
            int player = SvPerks(s).Count - before.Count;
            d.SetReputation(Reputation.DonJuan);
            int juan = SvPerks(s).Count - before.Count;
            d.SetReputation(Reputation.None);
            int none = SvPerks(s).Count - before.Count;
            return "better socials as Player " + player + ", as Don Juan " + juan + ", without a reputation " + none + SvVerdict(player > 0 && juan == player && none == 0, player > 0 && juan == 0 && none == 0, on);
        }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of BoothClosed.cs (docs/12648). Real: EA's posture with its closing alarm, and EA's Run (the branch for a Sim who has the place already, so no
    // walk and no booth is needed). Forced: the clock, the posture, and the 50 % draw of the idle (100 %, put back). Nothing of it lasts longer than the call.
    public static partial class Fixes
    {
        delegate bool BclRun();

        // Hours until the Sim is sent off, having taken the place at this hour.
        static float BclAt(Sim me, float hour)
        {
            FieldInfo pf = typeof(Sim).GetField("mPosture", kInstAll), chance = typeof(KissingBooth).GetField("kChanceNeutralStandIdle", BindingFlags.Static | BindingFlags.NonPublic);
            object was = pf.GetValue(me), draw = chance.GetValue(null), posture = null;
            string only = me.SocialComponent.OnlyAllowedSocial;
            long clock = SimClock.TicksAdvanced;
            StateMachineClient smc = StateMachineClient.Acquire(me.ObjectId, "kissingBooth", AnimationPriority.kAPDefault, false);
            try
            {
                WklClock(hour);
                posture = Activator.CreateInstance(sBclPosture, me, null, smc);
                pf.SetValue(me, posture);
                chance.SetValue(null, 100f);
                Interaction<Sim, KissingBooth> run = (Interaction<Sim, KissingBooth>)Activator.CreateInstance(sBclRun, true);
                run.Actor = me;
                ((BclRun)Bind(typeof(BclRun), run, sBclRun.GetMethod("Run", kInstAll)))();
                return AlarmManager.Global.GetTimeLeft((AlarmHandle)sBclAlarm.GetValue(posture), TimeUnit.Hours);
            }
            finally
            {
                pf.SetValue(me, was);
                chance.SetValue(null, draw);
                if (posture != null)
                {
                    AlarmManager.Global.RemoveAlarm((AlarmHandle)sBclAlarm.GetValue(posture));
                    me.Autonomy.DecrementAutonomyDisabled();
                }
                me.SocialComponent.OnlyAllowedSocial = only;
                SimClock.TicksAdvanced = clock;
                if (smc != null) smc.Dispose();
            }
        }

        static string BclForce(Sim me)
        {
            float close = ((float[])typeof(KissingBooth).GetField("kSelectableSimHoursKissingBooth", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null))[1];
            if (close < 3f || close > 23f || !me.IsSelectable) return "closing hour " + close + "; verdict: SETUP";
            float open = BclAt(me, close - 2f), shut = BclAt(me, close + 0.5f);
            bool well = open > 1.5f && open < 2.5f;
            return "closes at " + close + ": sent off after " + open.ToString("0.00") + " h when there 2 h before, " + shut.ToString("0.00") + " h when there half an hour after; verdict: "
                + (!well ? "WRONG" : shut > 25f ? "BROKEN" : shut > 0f && shut < 0.1f ? "FIXED" : "WRONG");
        }

        public static object BoothClosedCheck(string what) { return WklCheck("boothclosed", what, kBcl, BclForce); }
    }
}

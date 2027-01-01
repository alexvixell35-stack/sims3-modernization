using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of the refused follow (PaparazziCooldown.cs, docs/12249). Two test Sims of a family of their own stand at the home: a
    // celebrity, and one with a paparazzo's role that no role manager knows. again: the pair's cooldown starts and he follows once more, in
    // his own queue. againlook: how long the refused follow lasted; then another one and, behind it, one marked as called
    // (queued directly: EA's menu test is not asked). called: the order behind ended the wait and runs at once; asked again until it does. againclean: both Sims away.
    public static partial class Fixes
    {
        static SimDescription sPpgPap, sPpgStar;
        static Household sPpgHome;
        static InteractionInstance sPpgFirst, sPpgSecond;
        static RolePaparazzi.FollowCelebrity sPpgCall;
        static int sPpgRefused;
        static bool sPpgCalled;

        static void PpgClean()
        {
            foreach (SimDescription d in new SimDescription[] { sPpgPap, sPpgStar })
            {
                if (d == null) continue;
                d.AssignedRole = null;
                if (d.CreatedSim != null)
                {
                    if (sPpgPap != null && sPpgStar != null && sPpgPap.CreatedSim != null && sPpgStar.CreatedSim != null)
                        sPpc.Forget(sPpgPap.CreatedSim.ObjectId.Value, sPpgStar.CreatedSim.ObjectId.Value);
                }
            }
            foreach (SimDescription d in new SimDescription[] { sPpgPap, sPpgStar })
            {
                if (d == null) continue;
                if (d.CreatedSim != null) d.CreatedSim.Destroy();
                d.Dispose();
            }
            if (sPpgHome != null && !sPpgHome.HasBeenDestroyed) sPpgHome.Destroy();
            sPpgPap = sPpgStar = null; sPpgHome = null; sPpgFirst = sPpgSecond = null; sPpgCall = null; sPpgCalled = false;
        }

        static SimDescription PpgSim(string name, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = name; d.LastName = "Followtest";
            sPpgHome.Add(d);
            Vector3 at, facing;
            if (!GlobalFunctions.FindGoodLocation(Sim.ActiveActor, new World.FindGoodLocationParams(near), out at, out facing)) return d;
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return d;
        }

        static RolePaparazzi.FollowCelebrity PpgFollow()
        {
            return (RolePaparazzi.FollowCelebrity)RolePaparazzi.FollowCelebrity.Singleton.CreateInstance(sPpgStar.CreatedSim, sPpgPap.CreatedSim,
                new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
        }

        static string PpgStart()
        {
            PpgClean();
            Sim me = Sim.ActiveActor;
            if (!GameUtils.IsInstalled(ProductVersion.EP3)) return "no Late Night (EP3); verdict: SETUP";
            Mailbox box = me == null || me.LotHome == null ? null : Mailbox.GetMailboxOnLot(me.LotHome);
            if (box == null) return "no selected Sim with a mailbox at home; verdict: SETUP";
            sPpgHome = Household.Create();
            sPpgHome.SetName("Followtest");
            sPpgStar = PpgSim("Stella", box.Position);
            sPpgPap = PpgSim("Patty", box.Position);
            Sim star = sPpgStar.CreatedSim, pap = sPpgPap.CreatedSim;
            if (star == null || pap == null) return "no test Sims could be made; verdict: SETUP";
            FieldInfo level = typeof(CelebrityManager).GetField("mLevel", kInstAll);
            if (level == null || sPpgStar.CelebrityManager == null) return "no celebrity level to set; verdict: SETUP";
            level.SetValue(sPpgStar.CelebrityManager, 1u);
            // A stranger may not follow anybody on his own account on a lot where nobody has greeted him.
            if (pap.LotCurrent != null && !pap.LotCurrent.IsWorldLot) { pap.GreetSimOnLot(pap.LotCurrent); star.GreetSimOnLot(pap.LotCurrent); }
            sPpgPap.AssignedRole = (Role)Activator.CreateInstance(typeof(RolePaparazzi), true);
            bool ready = sPpgStar.IsCelebrity && RolePaparazzi.IsSimPaparazzi(pap), own = PpcExempt(pap, star);
            if (!ready || own) return "celebrity and paparazzo ready " + ready + ", of the played family " + own + "; verdict: SETUP";
            sPpc.Ended(pap.ObjectId.Value, star.ObjectId.Value, SimClock.CurrentTicks);
            sPpcWaited = -1;
            sPpgRefused = 0;
            sPpgFirst = PpgFollow();
            return "the cooldown runs, follow asked " + pap.InteractionQueue.Add(sPpgFirst);
        }

        static string PpgLook()
        {
            if (sPpgFirst == null) return "no again before; verdict: SETUP";
            Sim pap = sPpgPap.CreatedSim;
            int refused = sPpgRefused;
            if (pap.InteractionQueue.HasInteraction(sPpgFirst)) return "the follow is still there, refused so far " + refused + "; verdict: SETUP";
            string line = "follow refused " + refused + " time, ended after a wait of " + sPpcWaited + " sim ticks";
            if (refused != 1) return line + "; verdict: SETUP";
            if (!sPpgCalled)
            {
                sPpgCalled = true;
                sPpgSecond = PpgFollow();
                sPpgCall = PpgFollow();
                sPpgCall.CalledToFollow = true;
                pap.InteractionQueue.Add(sPpgSecond);
                pap.InteractionQueue.Add(sPpgCall);
            }
            return line + "; verdict: " + (sPpcWaited >= 200 ? "FIXED" : "BROKEN");
        }

        static string PpgCalled()
        {
            if (sPpgCall == null) return "no againlook before; verdict: SETUP";
            Sim pap = sPpgPap.CreatedSim;
            int refused = sPpgRefused;
            bool secondGone = !pap.InteractionQueue.HasInteraction(sPpgSecond), callRuns = pap.InteractionQueue.GetCurrentInteraction() == sPpgCall || (float)sPpcLoopTime.GetValue(sPpgCall) > 0f;
            if (!callRuns && (!secondGone || pap.InteractionQueue.HasInteraction(sPpgCall)))
                return "not yet: second follow still there " + !secondGone + ", refused so far " + refused + "; verdict: SETUP";
            string line = "a second follow refused " + (refused == 2) + " and over " + secondGone + " after " + sPpcWaited + " sim ticks, the called follow runs " + callRuns;
            return line + "; verdict: " + (refused == 2 && secondGone && callRuns && sPpcWaited < 200 ? "FIXED" : "BROKEN");
        }

        static object PpgCheck(string what)
        {
            string line = "paparazzicooldown " + what + " (switch " + (ShortcutOn("paparazzicooldown") ? "on" : "off") + "): ";
            try
            {
                if (what == "again") line += PpgStart();
                else if (what == "againlook") line += PpgLook();
                else if (what == "called") line += PpgCalled();
                else { PpgClean(); line += "test Sims taken away"; }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Upgrades of objects in use stay in the menu (docs/12234). One switch, ON by default. No tuning value changes. [verified, decompiled].
    //
    //   upgradewait  [114730-114732] would / fixed / errors; [114733] shown greyed out; [114734] waits that ended at the limit
    //
    // Jukebox, karaoke machine, dartboard, juice keg: the player's order is taken and waits beside the object. Stove, bowling lane: greyed out.
    // The wait is the inner loop of EA's SimQueue.WaitForTurn (same distance, same check once a minute, same exit reasons), and it ends on a critical need, as
    // the loops of EA's orders do. The line itself
    // cannot be used: it knows only Sims who joined it, and the users of these objects never do.
    public static partial class Fixes
    {
        const int kUpwWait = 114730, kUpwGreyed = 114733, kUpwLimit = 114734;
        const int kUpwGo = 0, kUpwGone = 1, kUpwStop = 2, kUpwStay = 3;
        const BindingFlags kUpwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). UpwDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool UpwTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void UpwDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool UpwHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static FieldInfo sUpwNear, sUpwFar, sUpwPeriod, sUpwKeg, sUpwSkill, sUpwLaneBusy, sUpwBowler;
        static Type sUpwLane;

        static void ApplyUpgradeWait()
        {
            if (!ShortcutOn("upgradewait")) return;
            // Tunables of EA's, read when they are used: the shipped XML is in them then.
            sUpwNear = typeof(SimQueue).GetField("kMinimumRadialDistanceFromObject", kUpwAll);
            sUpwFar = typeof(SimQueue).GetField("kMaximumRadialDistanceFromObject", kUpwAll);
            sUpwPeriod = typeof(SimQueue).GetField("kCheckPeriodInMinutes", kUpwAll);
            sUpwKeg = typeof(JuiceKeg).GetField("kTimeToWaitToEvict", kUpwAll);
            sUpwLane = typeof(Dartboard).Assembly.GetType("Sims3.Gameplay.Objects.HobbiesSkills.BowlingLane");  // internal
            if (!UpwHave("upgradewait", sUpwLane, "BowlingLane")) return;
            sUpwSkill = sUpwLane.GetField("kHandinessLevelCosmicBowling", kUpwAll);
            sUpwLaneBusy = sUpwLane.GetField("IsBeingUpgraded", kUpwAll);
            sUpwBowler = sUpwLane.GetField("mCurrentSimID", kUpwAll);
            if (!UpwHave("upgradewait", sUpwNear, "SimQueue.kMinimumRadialDistanceFromObject") || !UpwHave("upgradewait", sUpwFar, "SimQueue.kMaximumRadialDistanceFromObject")
                || !UpwHave("upgradewait", sUpwPeriod, "SimQueue.kCheckPeriodInMinutes") || !UpwHave("upgradewait", sUpwKeg, "JuiceKeg.kTimeToWaitToEvict")
                || !UpwHave("upgradewait", sUpwSkill, "BowlingLane.kHandinessLevelCosmicBowling") || !UpwHave("upgradewait", sUpwLaneBusy, "BowlingLane.IsBeingUpgraded")
                || !UpwHave("upgradewait", sUpwBowler, "BowlingLane.mCurrentSimID")) return;
            // The wait first: without it the order must not be offered.
            Type order, def, why = typeof(GreyedOutTooltipCallback).MakeByRefType();
            if (UpwFind(typeof(Jukebox), "UpgradeMakeUnbreakable", out order, out def)
                && Patch(order, "Run", Type.EmptyTypes, typeof(UpwJukeRunHook), "RunHook", "RunOrig"))
                Patch(def, "Test", new Type[] { typeof(Sim), typeof(Jukebox), typeof(bool), why }, typeof(UpwJukeTestHook), "TestHook", "TestOrig");
            if (UpwFind(typeof(KaraokeMachine), "UpgradeKaraokeMachineUnbreakable", out order, out def)
                && Patch(order, "Run", Type.EmptyTypes, typeof(UpwKarRunHook), "RunHook", "RunOrig"))
                Patch(def, "Test", new Type[] { typeof(Sim), typeof(KaraokeMachine), typeof(bool), why }, typeof(UpwKarTestHook), "TestHook", "TestOrig");
            if (UpwFind(typeof(KaraokeMachine), "UpgradeKaraokeMachineSingingSynthesizer", out order, out def)
                && Patch(order, "Run", Type.EmptyTypes, typeof(UpwSingRunHook), "RunHook", "RunOrig"))
                Patch(def, "Test", new Type[] { typeof(Sim), typeof(KaraokeMachine), typeof(bool), why }, typeof(UpwSingTestHook), "TestHook", "TestOrig");
            if (UpwFind(typeof(Dartboard), "UpgradeNeverLoses", out order, out def)
                && Patch(order, "Run", Type.EmptyTypes, typeof(UpwDartRunHook), "RunHook", "RunOrig"))
                Patch(def, "Test", new Type[] { typeof(Sim), typeof(Dartboard), typeof(bool), why }, typeof(UpwDartTestHook), "TestHook", "TestOrig");
            if (UpwFind(typeof(JuiceKeg), "UpgradeAutoRefill", out order, out def)
                && Patch(order, "Run", Type.EmptyTypes, typeof(UpwKegRunHook), "RunHook", "RunOrig"))
                Patch(def, "Test", new Type[] { typeof(Sim), typeof(JuiceKeg), typeof(bool), why }, typeof(UpwKegTestHook), "TestHook", "TestOrig");
            if (UpwFind(typeof(Stove), "UpgradeSelfCleaning", out order, out def))
                Patch(def, "Test", new Type[] { typeof(Sim), typeof(Stove), typeof(bool), why }, typeof(UpwCleanTestHook), "TestHook", "TestOrig");
            if (UpwFind(typeof(Stove), "UpgradeFireproof", out order, out def))
                Patch(def, "Test", new Type[] { typeof(Sim), typeof(Stove), typeof(bool), why }, typeof(UpwFireTestHook), "TestHook", "TestOrig");
            if (UpwFind(typeof(Stove), "UpgradeImproveCookingQuality", out order, out def))
                Patch(def, "Test", new Type[] { typeof(Sim), typeof(Stove), typeof(bool), why }, typeof(UpwCookTestHook), "TestHook", "TestOrig");
            if (UpwFind(sUpwLane, "UpgradeCosmicBowling", out order, out def))
                Patch(def, "Test", new Type[] { typeof(Sim), sUpwLane, typeof(bool), why }, typeof(UpwLaneTestHook), "TestHook", "TestOrig");
        }

        static bool UpwFind(Type target, string name, out Type order, out Type def)
        {
            order = target.GetNestedType(name, kUpwAll);
            def = order == null ? null : order.GetNestedType("Definition", kUpwAll);
            return UpwHave("upgradewait", def, target.Name + "+" + name + "+Definition");
        }

        // ---- pure rule (also used by the check) --------------------------------------------------------------------------

        internal static int UpwNext(bool busy, bool gone, bool over) { return !busy ? kUpwGo : gone ? kUpwGone : over ? kUpwStop : kUpwStay; }

        // ---- menu ----------------------------------------------------------------------------------------------------------

        // A dart game goes on between two throws, when nobody uses the board. The same for the lane.
        static bool UpwBusy(GameObject t)
        {
            if (t.InUse) return true;
            Dartboard d = t as Dartboard;
            if (d != null) return d.Teams.Count > 0;
            return sUpwLane.IsInstanceOfType(t) && (ulong)sUpwBowler.GetValue(t) != 0;
        }

        // EA said no to a player's order on an object in use. The caller then asks EA's other conditions one by one.
        static bool UpwAsks(Sim a, GameObject t, bool isAutonomous) { return !isAutonomous && a != null && t != null && IsPlayerSim(a) && UpwBusy(t); }

        // RepairableComponent.UpgradeUnbreakable's own test.
        static bool UpwBreaks(GameObject t) { return t.Repairable.HasChanceOfBreaking() && !t.Repairable.Broken && !t.Upgradable.Unbreakable; }

        static bool UpwLane(Sim a, GameObject t)
        {
            return !t.Upgradable.CosmicBowling && !(bool)sUpwLaneBusy.GetValue(t) && a.SkillManager.GetSkillLevel(SkillNames.Handiness) >= (int)sUpwSkill.GetValue(null);
        }

        static bool UpwOffer() { return UpwTry("upgradewait", kUpwWait); }

        static bool UpwGrey(ref GreyedOutTooltipCallback why)
        {
            if (!UpwTry("upgradewait", kUpwWait)) return false;
            PatchCounters()[kUpwGreyed]++;
            why = UpwInUse;
            return false;
        }

        static string UpwInUse() { return Localization.LocalizeString("Ui/Tooltip:ObjectInUse"); }

        // ---- wait ----------------------------------------------------------------------------------------------------------

        // The keg has a limit of its own. The others have none: the dishwasher's, an object with a line and upgrades (our choice).
        static float UpwLimit(GameObject t) { return t is JuiceKeg ? (float)sUpwKeg.GetValue(null) : Dishwasher.kTimeToWaitInLine; }

        // Before EA's Run. false: the order ends here.
        static bool UpwTurn(InteractionInstance ia)
        {
            try
            {
                GameObject t = ia.Target as GameObject;
                Sim s = ia.InstanceActor;
                if (t == null || s == null || !ShortcutOn("upgradewait") || !HhPlayerOrder(ia) || !UpwBusy(t)) return true;
                if (!s.RouteToObjectRadialRange(t, (float)sUpwNear.GetValue(null), (float)sUpwFar.GetValue(null))) return false;
                long start = SimClock.CurrentTicks;
                while (true)
                {
                    bool gone = t.HasBeenDestroyed || !ia.Test();  // broken, or somebody else has done this upgrade
                    int next = UpwNext(gone || UpwBusy(t), gone, OjsMinutes(start) >= UpwLimit(t));
                    if (next == kUpwGone) { s.AddExitReason(ExitReason.FailedToStart); return false; }
                    if (next == kUpwGo) { PatchCounters()[kUpwWait + 1]++; return true; }
                    if (next == kUpwStop) { UpwOver(s, t); return false; }
                    if (s.Motives.StressExitCheck()) { s.AddExitReason(ExitReason.MoodFailure); return false; }  // EA's own loops end like this
                    s.LoopIdle();
                    if (s.WaitForExitReason((float)sUpwPeriod.GetValue(null), ExitReason.Default)) return false;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kUpwWait + 2]++; }
            return true;
        }

        // The end of EA's line: both reasons, and the shake with a picture of the user.
        static void UpwOver(Sim s, GameObject t)
        {
            PatchCounters()[kUpwLimit]++;
            s.AddExitReason(ExitReason.ObjectInUse);
            s.AddExitReason(ExitReason.TimedOut);
            if (t.ActorsUsingMe.Count > 0) s.PlayRouteFailure(t.ActorsUsingMe[0].GetThoughtBalloonThumbnailKey());
            else s.PlayRouteFailure();
        }

        // ---- hooks -----------------------------------------------------------------------------------------------------------

        public class UpwJukeTestHook
        {
            public bool TestHook(Sim a, Jukebox target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try { return UpwAsks(a, target, isAutonomous) && UpwBreaks(target) && UpwOffer(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUpwWait + 2]++; }
                return false;
            }
            public bool TestOrig(Sim a, Jukebox target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class UpwKarTestHook
        {
            public bool TestHook(Sim a, KaraokeMachine target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try { return UpwAsks(a, target, isAutonomous) && UpwBreaks(target) && UpwOffer(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUpwWait + 2]++; }
                return false;
            }
            public bool TestOrig(Sim a, KaraokeMachine target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class UpwSingTestHook
        {
            public bool TestHook(Sim a, KaraokeMachine target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try { return UpwAsks(a, target, isAutonomous) && !target.Repairable.Broken && !target.Upgradable.SingingSynthesizer && UpwOffer(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUpwWait + 2]++; }
                return false;
            }
            public bool TestOrig(Sim a, KaraokeMachine target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class UpwDartTestHook
        {
            public bool TestHook(Sim a, Dartboard target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try { return UpwAsks(a, target, isAutonomous) && target is ExpensiveDartboard && a != target.CheatingSim && UpwOffer(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUpwWait + 2]++; }
                return false;
            }
            public bool TestOrig(Sim a, Dartboard target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class UpwKegTestHook
        {
            public bool TestHook(Sim a, JuiceKeg target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try { return UpwAsks(a, target, isAutonomous) && !target.Upgradable.AutoFillKeg && UpwOffer(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUpwWait + 2]++; }
                return false;
            }
            public bool TestOrig(Sim a, JuiceKeg target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class UpwCleanTestHook
        {
            public bool TestHook(Sim a, Stove target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try { return UpwAsks(a, target, isAutonomous) && !target.HasGasLeak && !target.IsSelfCleaning && (target.Repairable == null || !target.Repairable.Broken) && !target.Upgradable.SelfCleaning && UpwGrey(ref greyedOutTooltipCallback); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUpwWait + 2]++; }
                return false;
            }
            public bool TestOrig(Sim a, Stove target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class UpwFireTestHook
        {
            public bool TestHook(Sim a, Stove target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try { return UpwAsks(a, target, isAutonomous) && !target.HasGasLeak && !target.Upgradable.Fireproof && target.StoveTuning.CanCatchFire && UpwGrey(ref greyedOutTooltipCallback); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUpwWait + 2]++; }
                return false;
            }
            public bool TestOrig(Sim a, Stove target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class UpwCookTestHook
        {
            public bool TestHook(Sim a, Stove target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try { return UpwAsks(a, target, isAutonomous) && !target.HasGasLeak && !target.Upgradable.ImprovedCookingQuality && UpwGrey(ref greyedOutTooltipCallback); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUpwWait + 2]++; }
                return false;
            }
            public bool TestOrig(Sim a, Stove target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class UpwLaneTestHook
        {
            public bool TestHook(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try { return UpwAsks(a, target, isAutonomous) && UpwLane(a, target) && UpwGrey(ref greyedOutTooltipCallback); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUpwWait + 2]++; }
                return false;
            }
            public bool TestOrig(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class UpwJukeRunHook
        {
            public bool RunHook() { return UpwTurn((InteractionInstance)(object)this) && RunOrig(); }
            public bool RunOrig() { return false; }
        }

        public class UpwKarRunHook
        {
            public bool RunHook() { return UpwTurn((InteractionInstance)(object)this) && RunOrig(); }
            public bool RunOrig() { return false; }
        }

        public class UpwSingRunHook
        {
            public bool RunHook() { return UpwTurn((InteractionInstance)(object)this) && RunOrig(); }
            public bool RunOrig() { return false; }
        }

        public class UpwDartRunHook
        {
            public bool RunHook() { return UpwTurn((InteractionInstance)(object)this) && RunOrig(); }
            public bool RunOrig() { return false; }
        }

        public class UpwKegRunHook
        {
            public bool RunHook() { return UpwTurn((InteractionInstance)(object)this) && RunOrig(); }
            public bool RunOrig() { return false; }
        }
    }
}

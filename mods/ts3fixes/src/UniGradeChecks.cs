namespace Ts3Fixes
{
    // docs/12367 harness check. Changes nothing.
    public static partial class Fixes
    {
        // UniGradeCheck run: the hooks are in and EA's three tuning rows are as the fix expects them.
        //   <switch>  "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object UniGradeCheck(string what)
        {
            int slot = what == "followergrade" ? kUgrFollower : what == "skeletongrade" ? kUgrSkeleton : -1;
            if (slot >= 0)
            {
                int[] c = PatchCounters();
                string line = what + " result (switch " + (ShortcutOn(what) ? "on" : "off") + "): would " + slot + "=" + c[slot]
                    + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "unigrade <run|followergrade|skeletongrade>";
            string miss = "";
            if (EpSwapCount(typeof(UgrFollowerHook)) <= 0) miss += " UgrFollowerHook";
            if (EpSwapCount(typeof(UgrSkeletonHook)) <= 0 || sUgrTest == null) miss += " UgrSkeletonHook";
            Sims3.Gameplay.Autonomy.CommodityChange own = UgrRow(Sims3.Gameplay.Autonomy.AutonomyTuning.GetTuning("Sims3.Gameplay.Objects.Electronics.Phone+AskFollowersForHelpWithSchool+Definition", "Sims3.Gameplay.Objects.Electronics.PhoneSmart"));
            Sims3.Gameplay.Autonomy.CommodityChange question = UgrModel("Sims3.Gameplay.Situations.AskQuestion+Definition", "Sims3.Gameplay.Actors.Sim", Sims3.Gameplay.Autonomy.OutputUpdateType.ImmediateDelta);
            Sims3.Gameplay.Autonomy.CommodityChange test = UgrRow(Sims3.Gameplay.Autonomy.AutonomyTuning.GetTuning(kUgrSkelName + "+TestSkeletal+Definition", kUgrSkelName));
            Sims3.Gameplay.Autonomy.CommodityChange bone = UgrModel(kUgrSkelName + "+BoneUp+Definition", kUgrSkelName, Sims3.Gameplay.Autonomy.OutputUpdateType.ContinuousFlow);
            bool ok = miss == "" && own != null && own.mActualValue == 0f && question != null && test == null && bone != null;
            return "unigrade check: hooks missing:" + (miss == "" ? " none" : miss) + "; tuning: followers " + UgrSay(own) + ", question " + UgrSay(question)
                + ", test skeletal " + UgrSay(test) + ", bone up " + UgrSay(bone) + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
        }

        static string UgrSay(Sims3.Gameplay.Autonomy.CommodityChange c) { return c == null ? "no row" : c.mActualValue.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture); }
    }
}

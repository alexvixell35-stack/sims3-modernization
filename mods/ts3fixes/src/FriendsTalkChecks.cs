using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // friendstalk / talklonger / divaask harness checks (docs/12404). Read-only.
    public static partial class Fixes
    {
        static object FrtReport(string name, string what, bool ok, string counters)
        {
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { DiagLine(head + counters); return head + counters; }
            if (what != "run") return name + " <run|result>";
            return head + "rows and hook " + ok + "; verdict: " + (ok ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object FriendsTalkCheck(string what)
        {
            int[] c = PatchCounters();
            bool ok = FrtWant(0.8f, 1.2f, true) == 1.2f && FrtWant(0.8f, 1.2f, false) == 0.8f && FrtWant(0f, 1.2f, true) == 0f && FrtWant(1.3f, 1.2f, true) == 1.3f
                && FrtClose(LongTermRelationshipTypes.Spouse) && !FrtClose(LongTermRelationshipTypes.Ex) && !FrtClose(LongTermRelationshipTypes.Enemy) && !FrtClose(LongTermRelationshipTypes.Stranger)
                && EpSwapCount(typeof(SreMultHook)) == 1;
            return FrtReport("friendstalk", what, ok, "would 119681=" + c[kFrtWould] + ", fixed 119682=" + c[kFrtRaised] + ", played 119683=" + c[kFrtPlayed] + ", errors 119684=" + c[kFrtErrors]);
        }

        public static object TalkLongerCheck(string what)
        {
            int[] c = PatchCounters();
            return FrtReport("talklonger", what, sFrtTalkSwaps == 1, "would 119691=" + c[kFrtTalkWould] + ", fixed 119692=" + c[kFrtTalkRenewed] + ", draw lost 119693=" + c[kFrtTalkLost]
                + ", busy 119694=" + c[kFrtTalkBusy] + ", errors 119695=" + c[kFrtTalkErrors]);
        }

        public static object DivaAskCheck(string what)
        {
            int[] c = PatchCounters();
            return FrtReport("divaask", what, sFrtUdo != null, "would 119701=" + c[kFrtDivaWould] + ", fixed 119702=" + c[kFrtDivaDone] + ", errors 119704=" + c[kFrtDivaErrors]);
        }

        // The number of times dislikeschildrenvisit kept EA's zero, for its own forced repro.
        // The rule's own count. It is a static field here and a counter slot (would / fixed / errors) once SocialRel.cs counts like the newer fixes.
        static int FrtDislikes()
        {
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            System.Reflection.FieldInfo f = typeof(Fixes).GetField("sSreDislikes", all);
            if (f != null) return (int)f.GetValue(null);
            f = typeof(Fixes).GetField("kSreDislikes", all);
            return f == null ? -1 : PatchCounters()[(int)f.GetValue(null) + 1];
        }

        public static object DislikesChildrenCheck(string what)
        {
            return FrtReport("dislikeschildrenvisit", what, sSreScSim != null && EpSwapCount(typeof(SreMultHook)) == 1, "fixed " + FrtDislikes() + ", errors " + sSreErrors);
        }
    }
}

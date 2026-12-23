using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Partners of the town who are out together flirt as on a date (docs/12394). EA weighs romantic actions higher on a date
    // (GroupingSituation.kDateRomanticSocialMultiplier, 2 in the shipped tuning), but two NPCs' outing is hardly ever one:
    // VisitCommunityLot.Run starts it as a plain group, and ContinueRomanticSTC, which turns a group into a date, returns at once for two NPCs.
    //   towncouple [119421-119423] would / fixed / errors: EA's factor for two partners nobody plays who are a group of two.
    // The group itself stays a plain one. A real date would ask the player (ConfirmRemovingRomanticGrouping) when such a pair takes a third Sim
    // along, refuses the player's "ask to join", and is scored with a liking change when the player takes the household over.
    // The installed body (EA's or simler90's) runs first and its answer is only multiplied: in both the date factor is a plain factor.
    public static partial class Fixes
    {
        const int kLgrCouple = 119421;

        static void ApplyTownCouple()
        {
            Patch(typeof(Autonomy), "CalculateScoreForSocial", new Type[] { typeof(SocialInteractionA.Definition), typeof(InteractionObjectPair) }, typeof(LgrScoreHook), "ScoreHook", "ScoreOrig");
        }

        public class LgrScoreHook : Autonomy
        {
            public float ScoreHook(SocialInteractionA.Definition social, InteractionObjectPair iop)
            {
                float r = ScoreOrig(social, iop);
                if (r == 0f) return r;
                try { return LgrScore(Actor, social, iop, r); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLgrCouple + 2]++; }
                return r;
            }
            public float ScoreOrig(SocialInteractionA.Definition social, InteractionObjectPair iop) { return 0f; } // receives Autonomy.CalculateScoreForSocial's original header
        }

        // The cheapest question first: nearly every call ends at "is that his partner?".
        static float LgrScore(Sim a, SocialInteractionA.Definition social, InteractionObjectPair iop, float r)
        {
            Sim b = iop.Target as Sim;
            if (a == null || b == null || a.SimDescription == null || b.SimDescription == null || a.SimDescription.Partner != b.SimDescription) return r;
            ActionData d = ActionData.Get(social.ActionKey);
            if (d == null || !d.IsRomantic || !LgrCouple(a, b)) return r;
            bool on = ShortcutOn("towncouple");
            PatchCounters()[on ? kLgrCouple + 1 : kLgrCouple]++;
            return on ? r * GroupingSituation.kDateRomanticSocialMultiplier : r;
        }

        // Two partners nobody plays, out as a group of two that is no date already (then EA's factor is in the score). Age and feelings as in
        // EA's CanGoOnDate, without its dice roll for Irresistible Sims, which only lets a pair without feelings through.
        static bool LgrCouple(Sim a, Sim b)
        {
            GroupingSituation g = a.GetSituationOfType<GroupingSituation>();
            if (g == null || g.RomanticGrouping || g.Count != 2 || !g.IsSimInGroup(b)) return false;
            SimDescription x = a.SimDescription, y = b.SimDescription;
            if (!(x.YoungAdultOrAbove && y.YoungAdultOrAbove) && !(x.Teen && y.Teen)) return false;
            Relationship rel = Relationship.Get(a, b, false);
            return rel != null && rel.AreRomantic() && !IsPlayerSim(a) && !IsPlayerSim(b);
        }

        public static object TowncoupleCheck(string what)
        {
            int[] c = PatchCounters();
            int w = kLgrCouple;
            string on = "(switch " + (ShortcutOn("towncouple") ? "on" : "off") + ")";
            if (what != "result")
            {
                bool ok = EpSwapCount(typeof(LgrScoreHook)) == 1 && GroupingSituation.kDateRomanticSocialMultiplier > 1f;
                return "towncouple check " + on + ": rows " + ok + "; EA's date factor " + GroupingSituation.kDateRomanticSocialMultiplier + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
            }
            string line = "towncouple result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            DiagLine(line);
            return line;
        }
    }
}

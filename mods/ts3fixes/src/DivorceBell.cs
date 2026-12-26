using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.Controller;
using System;

namespace Ts3Fixes
{
    // Two small slips around other people's homes (docs/12537). Both ON, read per call. No tuning value changes, nothing new
    // is saved.
    // [verified, decompiled]
    // askdivorcewitness: "Ask to Break Up With" ends a marriage as a divorce (SetInteractionBitsAfterBreakup), but tells
    // BreakUpDescriptions that it was no marriage, so family and friends nearby do not react to the divorce. EA's other two
    // callers (Divorce, and the break-up after an accusation) say what it was. The hook corrects that one argument.
    // descendantbell: AskToStayOverDescendantHome.Run finds somebody in the yard and turns the bell off for this visit, but in
    // the definition all visits share (Singleton), and nothing turns it on again. Back on when the visit ends.
    public static partial class Fixes
    {
        const int kDvbAsk = 120479, kDvbBell = 120482;  // would (both arms) / fixed / errors

        // the couple EA's callback is parting right now, only when they are married
        static SimDescription sDvbLeaver, sDvbLeft;

        static void ApplyDivorceBell()
        {
            Type[] cb = new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) };
            Patch(typeof(SocialCallback), "BreakUpDescriptions", new Type[] { typeof(SimDescription), typeof(SimDescription), typeof(bool) }, typeof(DvbTellHook), "TellHook", "TellOrig");
            Patch(typeof(SocialCallback), "BreakUpRequestSucceded", cb, typeof(DvbAskHook), "AskHook", "AskOrig");
            Patch(typeof(AskToStayOverDescendantHome), "Run", Type.EmptyTypes, typeof(DvbVisitHook), "RunHook", "RunOrig");
        }

        // ---- askdivorcewitness ---------------------------------------------------------------------------------------------

        public class DvbAskHook
        {
            public static void AskHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                try
                {
                    // before EA's body: it takes the marriage away first. No partner here (or one in another world): nothing to do
                    SimDescription partner = target.Partner;
                    Relationship r = partner == null ? null : Relationship.Get(partner, target.SimDescription, false);
                    if (r != null && r.CurrentLTR == LongTermRelationshipTypes.Spouse) { sDvbLeaver = target.SimDescription; sDvbLeft = partner; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvbAsk + 2]++; }
                try { AskOrig(actor, target, interaction, topic, i); }
                finally { sDvbLeaver = null; sDvbLeft = null; }
            }
            public static void AskOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // EA's ReactToDivorce reads both bodies and stops with an error when one is missing: then the break-up stays as it is.
        static bool DvbDivorce(SimDescription actor, SimDescription target)
        {
            try
            {
                if (sDvbLeaver == null || actor != sDvbLeaver || target != sDvbLeft) return false;
                sDvbLeaver = null; sDvbLeft = null;  // once
                if (actor.CreatedSim == null || target.CreatedSim == null) return false;
                PatchCounters()[kDvbAsk]++;
                if (!ShortcutOn("askdivorcewitness")) return false;
                PatchCounters()[kDvbAsk + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDvbAsk + 2]++; return false; }
        }

        public class DvbTellHook
        {
            // EA's body reacts one way or the other, never both
            public static void TellHook(SimDescription actor, SimDescription target, bool isMarriage) { TellOrig(actor, target, isMarriage || DvbDivorce(actor, target)); }
            public static void TellOrig(SimDescription actor, SimDescription target, bool isMarriage) { }
        }

        // ---- descendantbell ------------------------------------------------------------------------------------------------

        static void DvbBellBack(InteractionInstance visit)
        {
            try
            {
                AskToStayOverDescendantHome.Definition d = visit.InteractionDefinition as AskToStayOverDescendantHome.Definition;
                if (d == null || d.bRingDoorbell) return;
                PatchCounters()[kDvbBell]++;
                if (!ShortcutOn("descendantbell")) return;
                d.bRingDoorbell = true;
                PatchCounters()[kDvbBell + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDvbBell + 2]++; }
        }

        public class DvbVisitHook
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                finally { DvbBellBack((InteractionInstance)(object)this); }  // also when the visit ends early
            }
            public bool RunOrig() { return false; }
        }

        // reflect_call Ts3Fixes.Fixes.DivorceBellCheck: "run" = the hooks are in, a switch name = its counters.
        public static object DivorceBellCheck(string what)
        {
            int at = what == "askdivorcewitness" ? kDvbAsk : what == "descendantbell" ? kDvbBell : 0;
            if (at != 0)
            {
                int[] c = PatchCounters();
                string line = what + " result (switch " + (ShortcutOn(what) ? "on" : "off") + "): would " + at + "=" + c[at] + ", fixed " + (at + 1) + "=" + c[at + 1] + ", errors " + (at + 2) + "=" + c[at + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "divorcebell <run|askdivorcewitness|descendantbell>";
            int hooks = EpSwapCount(typeof(DvbAskHook)) + EpSwapCount(typeof(DvbTellHook)) + EpSwapCount(typeof(DvbVisitHook));
            return "divorcebell check: hooks " + hooks + " of 3; verdict: " + (hooks == 3 ? "OK" : "UNEXPECTED");
        }
    }
}

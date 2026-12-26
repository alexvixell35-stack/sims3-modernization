using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Gifts and letters (docs/12539). Two switches, both ON by default, for all Sims. Counters are would / fixed / errors.
    //
    //   giftpileorder    [120491-120493] a Sim who cancels his turn at the gift pile no longer sends the round back to the start
    //   letterdeadreply  [120494-120496] no reply to a love letter from a Sim who died in the meantime
    public static partial class Fixes
    {
        const int kGltOrder = 120491, kGltDead = 120494;
        static readonly FieldInfo sGltReady = typeof(GiftPile).GetField("mSimsReady", kInstAll);
        static readonly FieldInfo sGltCurrent = typeof(GiftPile).GetField("mCurrentSim", kInstAll);

        static void ApplyGiftLetter()
        {
            if (ShortcutOn("giftpileorder"))
            {
                if (sGltReady == null || sGltCurrent == null) AppliedLog().Add("giftpileorder: not found: GiftPile.mSimsReady/mCurrentSim");
                else Patch(typeof(GiftPile), "RemoveSim", new Type[] { typeof(Sim) }, typeof(GltPileHook), "RemoveHook", "RemoveOrig");
            }
            if (ShortcutOn("letterdeadreply"))
                Patch(typeof(LoveLetter), "OnRemovalFromMailbox", new Type[] { typeof(Sim) }, typeof(GltLetterHook), "TakeHook", "TakeOrig");
        }

        // ---- giftpileorder: before EA takes the Sim out of the list, the turn goes back to the one before him ----------------

        static void GltTurnBack(GiftPile pile, Sim sim)
        {
            List<Sim> ready = sGltReady.GetValue(pile) as List<Sim>;
            if (ready == null || sim == null || !ReferenceEquals(sGltCurrent.GetValue(pile), sim)) return;
            int to = GiftLetterCore.TurnBefore(ready.IndexOf(sim), ready.Count);
            if (to == GiftLetterCore.Leave) return;
            if (!ShortcutOn("giftpileorder")) { PatchCounters()[kGltOrder]++; return; }
            sGltCurrent.SetValue(pile, to == GiftLetterCore.Nobody ? null : ready[to]);
            PatchCounters()[kGltOrder + 1]++;
        }

        public class GltPileHook
        {
            public void RemoveHook(Sim sim)
            {
                try { GltTurnBack((GiftPile)(object)this, sim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGltOrder + 2]++; }
                RemoveOrig(sim);
            }
            public void RemoveOrig(Sim sim) { } // receives GiftPile.RemoveSim's original header
        }

        // ---- letterdeadreply ---------------------------------------------------------------------------------------------

        static bool GltDeadReply(LoveLetter l)
        {
            if (!l.IsResponse) return false;
            IMiniSimDescription writer = SimDescription.GetIMiniSimDescription(l.TargetSimID);
            if (writer == null) return false;  // a writer who no longer exists is another case
            SimDescription d = writer as SimDescription;
            bool home = d != null && d.Household != null && !d.Household.IsServiceNpcHousehold;
            return GiftLetterCore.DeadReply(true, writer.IsDead, writer.IsPlayableGhost, home);
        }

        public class GltLetterHook
        {
            public void TakeHook(Sim actor)
            {
                try
                {
                    if (GltDeadReply((LoveLetter)(object)this))
                    {
                        if (ShortcutOn("letterdeadreply"))
                        {
                            PatchCounters()[kGltDead + 1]++;
                            return;  // no message, no change of liking; the mailbox goes on and destroys the letter as usual
                        }
                        PatchCounters()[kGltDead]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGltDead + 2]++; }
                TakeOrig(actor);
            }
            public void TakeOrig(Sim actor) { } // receives LoveLetter.OnRemovalFromMailbox's original header
        }

        // <Name>Check result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object GiftpileorderCheck(string what) { return GltCheck("giftpileorder", what, kGltOrder); }
        public static object LetterdeadreplyCheck(string what) { return GltCheck("letterdeadreply", what, kGltDead); }

        static object GltCheck(string sw, string what, int would)
        {
            if (what != "result") return sw + " <result>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                + ", errors " + (would + 2) + "=" + c[would + 2];
            DiagLine(line);
            return line;
        }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Couples of the town can break up (docs/12002). One switch, ON by default. No tuning value changes. [verified, decompiled].
    //
    //   spcouplesplit  [107080-107082] a quarrel in EA's story progression can end a couple, by EA's own branch and limits
    public static partial class Fixes
    {
        const int kSplCouple = 107080;
        const BindingFlags kSplAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SplDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SplTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SplDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SplHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sSplType = typeof(ChangeRelationship).GetField("mActionType", kSplAll), sSplA = typeof(ChangeRelationship).GetField("mSimIdA", kSplAll), sSplB = typeof(ChangeRelationship).GetField("mSimIdB", kSplAll),
            sSplNew = typeof(ChangeRelationship).GetField("mNewLTR", kSplAll);

        static void ApplySplitCouple()
        {
            if (!ShortcutOn("spcouplesplit") || !SplHave("spcouplesplit", sSplType, "ChangeRelationship.mActionType") || !SplHave("spcouplesplit", sSplA, "ChangeRelationship.mSimIdA") || !SplHave("spcouplesplit", sSplB, "ChangeRelationship.mSimIdB")
                || !SplHave("spcouplesplit", sSplNew, "ChangeRelationship.mNewLTR")) return;
            foreach (AssemblyName an in typeof(ChangeRelationship).Assembly.GetReferencedAssemblies())
                if (an.Name == "simler90Extras") { AppliedLog().Add("spcouplesplit: simler90's core has its own break-ups: not patched"); return; }
            Patch(typeof(ChangeRelationship), "Execute", Type.EmptyTypes, typeof(SplHook), "ExecuteHook", "ExecuteOrig");
        }

        // Pure: may this quarrel end the couple? Only below EA's own limit for the state, and never near the player.
        internal static bool SplEnds(bool quarrel, bool couple, bool player, float liking, float exit) { return quarrel && couple && !player && liking < exit; }

        // A Sim of the player's household, or one who is romantically tied to such a Sim.
        static bool SplPlayers(SimDescription d)
        {
            Household h = Household.ActiveHousehold;
            if (h == null || d.Household == null || d.Household == h || d.CreatedSim != null && d.CreatedSim.IsSelectable) return true;
            foreach (IMiniRelationship r in Relationship.GetMiniRelationships(d))
            {
                if (!r.AreRomantic()) continue;
                SimDescription o = SimDescription.Find(r.GetOtherSimDescriptionId(d));
                if (o != null && (o.Household == h || o.CreatedSim != null && o.CreatedSim.IsSelectable)) return true;
            }
            return false;
        }

        // A quarrel between partners, with EA's steps. EA's own branch for it is the "else" of a test that is true for every couple, so
        // it never runs; what runs in its place can only move the couple up.
        static bool SplQuarrel(ChangeRelationship action)
        {
            try
            {
                if (sSplType.GetValue(action).ToString() != "Decrease") return false;
                SimDescription a = SimDescription.Find((ulong)sSplA.GetValue(action)), b = SimDescription.Find((ulong)sSplB.GetValue(action));
                SimUtils.RelationshipSpec now = sSplNew.GetValue(action) as SimUtils.RelationshipSpec;
                if (a == null || b == null || now == null || a.Partner != b || SplPlayers(a) || SplPlayers(b)) return false;
                Relationship r = Relationship.Get(a, b, false);
                if (r == null) return false;
                if (!ShortcutOn("spcouplesplit"))
                {
                    // the off arm counts a quarrel whose target is below the limit; EA's method does the rest
                    if (SplEnds(true, true, false, now.Liking, LTRData.Get(r.LTR.CurrentLTR).StoryProgressionExit)) PatchCounters()[kSplCouple]++;
                    return false;
                }
                r.LTR.AddInteractionBit(now.Bits);
                r.LTR.UpdateLiking(now.Liking - r.LTR.Liking);
                LongTermRelationshipTypes state = r.LTR.CurrentLTR;
                if (!SplEnds(true, true, false, r.LTR.Liking, LTRData.Get(state).StoryProgressionExit)) return true;
                LongTermRelationshipTypes next = ChangeRelationship.NextNegativeRomanceState(state, a.IsPet && b.IsPet);
                if (next == LongTermRelationshipTypes.Undefined) return true;
                if (r.WeddingAnniversary != null)
                {
                    AlarmManager.Global.RemoveAlarm(r.WeddingAnniversary.AnniversaryAlarm);  // as EA's divorce does
                    r.WeddingAnniversary = null;
                }
                r.LTR.ForceChangeState(next);
                SplDone(a.Partner != b && b.Partner != a, kSplCouple);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSplCouple + 2]++; return true; }
        }

        public class SplHook
        {
            public void ExecuteHook() { if (!SplQuarrel((ChangeRelationship)(object)this)) ExecuteOrig(); }
            public void ExecuteOrig() { }
        }

        internal static bool SplRows()
        {
            return SplEnds(true, true, false, 9f, 10f) && !SplEnds(true, true, false, 10f, 10f) && !SplEnds(true, true, true, -50f, 10f) && !SplEnds(false, true, false, -50f, 10f) && !SplEnds(true, false, false, -50f, 10f);
        }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // barbrawlexit (tuning kBarBrawlExit, ON by default: a stuck-NPC / leaked-situation cleanup through EA's own path;
    // docs/2566).
    //
    // [verified, decompiled BarBrawlSituation] The brawl's root leaves its states only through StartBrawl.Run's end (master:
    // SetState(BarBrawlStatePoliceLecture), whose constructor exits at once when no cop was called, else has the cop lecture
    // the initiator and drive off -> OnExitSituation -> Exit) and through that cop's callbacks. When the master's Run leaves
    // early - StartSync fails (the target's StartBrawl was cancelled or never started) or the master is reset or cancelled
    // mid-loop - StartBrawl.Cleanup destroys the jig and nothing exits the situation: the Loop state's duration alarm moves
    // it to WinnersAndLosers / Camaraderie, which have no exit, and the root stays in Situation.sAllSituations for good. If 7
    // or more Sims had reacted (kPoliceInterventionRequiredAmount, as shipped), CallPoliceAndJoinBrawl had already made a cop and a cop
    // car (AttemptToSedateBrawl pushed with null callbacks): the cop's JoinBrawl target is gone, the cop is never sent off,
    // and the car (destroyed only in the root's Dispose) is never removed.
    // Fix: after EA's StartBrawl.Cleanup on the master, when the situation has not exited and its state is not already
    // PoliceLecture, set EA's BarBrawlStatePoliceLecture (EA's own next step at the end of Run): no cop -> EA's Exit; a cop ->
    // EA's lecture with OnCopShouldLeave on success and failure, the drive-off, then Exit and Dispose (car destroyed).
    // No buffs or outcomes are given (EA's RunExitBehavior runs only for a brawl that finished). No teleport, fake or save
    // change; no Sim is moved by us (CLAUDE.md, docs/1024).
    //
    // Counters: [13560] leaked brawl ended (no cop), [13561] ended with a cop sent off, [13562] errors, [14420] would (switch
    // off: the master's cleanup left a live brawl outside PoliceLecture).
    // Check: BarBrawlExitChecks.cs.
    public static partial class Fixes
    {
        const int kBbxNoCop = 13560, kBbxCop = 13561, kBbxErrors = 13562, kBbxWould = 14420;
        static readonly Type sBbxStart = typeof(BarBrawlSituation).GetNestedType("StartBrawl", BindingFlags.NonPublic);
        static readonly Type sBbxLecture = typeof(BarBrawlSituation).GetNestedType("BarBrawlStatePoliceLecture", BindingFlags.NonPublic);
        static readonly FieldInfo sBbxSit = sBbxStart == null ? null : sBbxStart.GetField("mSituation", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo sBbxMasterDef = sBbxStart == null ? null : sBbxStart.GetField("SingletonA", BindingFlags.Public | BindingFlags.Static);
        static readonly ConstructorInfo sBbxLectureCtor = sBbxLecture == null ? null : sBbxLecture.GetConstructor(new Type[] { typeof(BarBrawlSituation) });

        static void ApplyBarBrawlExit()
        {
            if (!ShortcutOn("barbrawlexit")) return;
            if (sBbxSit == null || sBbxMasterDef == null || sBbxLectureCtor == null) { AppliedLog().Add("barbrawlexit: BarBrawlSituation members not found, not patched"); return; }
            Patch(sBbxStart, "Cleanup", typeof(BbxHook), "CleanupHook", "CleanupOrig");
        }

        // Pure (also used by the check): should the master's cleanup move the brawl on?
        internal static bool BbxMoveOn(bool on, bool master, bool hasSituation, bool exited, bool inLecture)
        {
            return on && master && hasSituation && !exited && !inLecture;
        }

        public class BbxHook
        {
            public void CleanupHook()
            {
                BarBrawlSituation sit = null;
                bool master = false;
                try
                {
                    object self = this;
                    sit = sBbxSit.GetValue(self) as BarBrawlSituation;
                    master = ((InteractionInstance)self).InteractionDefinition == sBbxMasterDef.GetValue(null);
                }
                catch (Exception) { PatchCounters()[kBbxErrors]++; }
                CleanupOrig();
                try
                {
                    // read-only detection first (the same cost as the on path), so the off arm counts the case too
                    if (!BbxMoveOn(true, master, sit != null, sit != null && sit.SituationExited,
                        sit != null && sit.Child != null && sit.Child.GetType() == sBbxLecture)) return;
                    if (!ShortcutOn("barbrawlexit")) { PatchCounters()[kBbxWould]++; return; }
                    PatchCounters()[sit.Cop == null ? kBbxNoCop : kBbxCop]++;
                    sit.SetState((Situation)sBbxLectureCtor.Invoke(new object[] { sit }));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBbxErrors]++; }
            }
            public void CleanupOrig() { } // receives BarBrawlSituation+StartBrawl.Cleanup's original body
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // careertransfergate (tuning kCareerTransferGate, ON by default: restores EA intent, no offer the game then refuses;
    // docs/3501).
    //
    // [verified, decompiled Career.EventTransferToDifferentCareer.DoTransfer and the RunEvent of Military.TransferFromMilitary,
    // LawEnforcement.TransferFromLawEnforcement, Science.TransferToMilitaryCareer, Science.TransferToMedicalCareer,
    // Business.TransferToPoliticalCareer] RunEvent rolls a level (GetNewCareerLevel: current -1 .. +1), finds a CareerLevel
    // with that number in ANY branch of the target career, shows the Yes/No dialog, and on Yes calls DoTransfer. DoTransfer
    // then needs (1) CanSimTransferToThisOccupation(level, BranchName) - BranchName is "Base" in all five - and (2) when the
    // Sim once quit the target career, QuitCareers[target].HighestLevelAchieved >= level. Either test failing after the player
    // said Yes is a silent no-op. [verified, Careers table] Law Enforcement's Base branch has levels 1-5 only (6-10 are
    // SpecialAgent / ForensicAnalyst), and Military's LawEnforcementTransfer runs at Military levels 4-6, so rolls of 6 and 7
    // name a "Vice Squad, level 6"-style job the player can never get.
    // Fix: each class's RunEvent is hooked (a context for the roll), and each class's own GetNewCareerLevel override is hooked
    // so that, inside that RunEvent, a rolled level that DoTransfer would refuse becomes a level no branch has: EA's RunEvent
    // then shows nothing (the card is skipped for the day, as EA does for a roll of 0 at level 1). Valid rolls, the dialog text,
    // Display and DoTransfer are EA's own. DoTransfer itself is not hooked (NRaas Careers' OmniCareer transfer calls it, and its
    // CareerTransfer event has its own GetNewCareerLevel / RunEvent overrides, so it is untouched).
    //
    // Counters: [34608] would (a refused roll offered, runtime switch off), [34609] skipped (refused roll, card skipped),
    // [34610] of those, by the branch test, [34611] errors. 34612-34615 spare. Check: CareerTransferGateChecks.cs.
    public static partial class Fixes
    {
        const int kCtgWould = 34608, kCtgSkipped = 34609, kCtgBranch = 34610, kCtgErrors = 34611;
        internal const int kCtgNoLevel = -1;  // no career has a level -1: EA's RunEvent finds nothing and shows nothing
        static object sCtgRun;               // the Career whose transfer RunEvent is running (the roll's context)
        static readonly Dictionary<Type, PropertyInfo[]> sCtgProps = new Dictionary<Type, PropertyInfo[]>();

        static void ApplyCareerTransferGate()
        {
            if (!ShortcutOn("careertransfergate")) return;
            Type[] run = new Type[] { typeof(Career) };
            Patch(typeof(Military.TransferFromMilitary), "RunEvent", run, typeof(CtgHook), "RunMil", "RunMilOrig");
            Patch(typeof(Military.TransferFromMilitary), "GetNewCareerLevel", run, typeof(CtgHook), "LvlMil", "LvlMilOrig");
            Patch(typeof(LawEnforcement.TransferFromLawEnforcement), "RunEvent", run, typeof(CtgHook), "RunLaw", "RunLawOrig");
            Patch(typeof(LawEnforcement.TransferFromLawEnforcement), "GetNewCareerLevel", run, typeof(CtgHook), "LvlLaw", "LvlLawOrig");
            Patch(typeof(Science.TransferToMilitaryCareer), "RunEvent", run, typeof(CtgHook), "RunSciMil", "RunSciMilOrig");
            Patch(typeof(Science.TransferToMilitaryCareer), "GetNewCareerLevel", run, typeof(CtgHook), "LvlSciMil", "LvlSciMilOrig");
            Patch(typeof(Science.TransferToMedicalCareer), "RunEvent", run, typeof(CtgHook), "RunSciMed", "RunSciMedOrig");
            Patch(typeof(Science.TransferToMedicalCareer), "GetNewCareerLevel", run, typeof(CtgHook), "LvlSciMed", "LvlSciMedOrig");
            Patch(typeof(Business.TransferToPoliticalCareer), "RunEvent", run, typeof(CtgHook), "RunBiz", "RunBizOrig");
            Patch(typeof(Business.TransferToPoliticalCareer), "GetNewCareerLevel", run, typeof(CtgHook), "LvlBiz", "LvlBizOrig");
        }

        // Pure (also used by the check): DoTransfer's two tests. quitHighest < 0 = never quit the target career.
        // 0 = DoTransfer accepts the level, 1 = refused by the branch test, 2 = refused by the quit-career test.
        internal static int CtgRefusal(bool inBranch, int quitHighest, int level)
        {
            if (quitHighest >= 0 && quitHighest < level) return 2;
            return inBranch ? 0 : 1;
        }

        // Pure: does any branch of the target career have this level (EA's RunEvent shows the dialog only then)?
        internal static bool CtgShown(Dictionary<string, Dictionary<int, CareerLevel>> levels, int level)
        {
            if (levels == null) return false;
            foreach (Dictionary<int, CareerLevel> b in levels.Values) if (b != null && b.ContainsKey(level)) return true;
            return false;
        }

        // NewCareer and BranchName are protected on EventTransferToDifferentCareer: read through reflection, cached per class.
        static PropertyInfo[] CtgProps(Type t)
        {
            PropertyInfo[] p;
            if (sCtgProps.TryGetValue(t, out p)) return p;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            p = new PropertyInfo[] { t.GetProperty("NewCareer", f), t.GetProperty("BranchName", f) };
            if (p[0] == null || p[1] == null) p = null;
            sCtgProps[t] = p;
            return p;
        }

        // The gate: the level EA's RunEvent should use. Runs only inside a hooked RunEvent for that career.
        static int CtgGate(object ev, Career old, int level)
        {
            if (old == null || !object.ReferenceEquals(sCtgRun, old)) return level;
            int[] c = PatchCounters();
            try
            {
                PropertyInfo[] p = CtgProps(ev.GetType());
                Career target = p == null ? null : p[0].GetValue(ev, null) as Career;
                if (target == null) return level;  // EA's RunEvent returns at once for a non-Career target
                if (!CtgShown(target.CareerLevels, level)) return level;  // EA shows nothing anyway
                string branch = p[1].GetValue(ev, null) as string;
                int quit = -1;
                SimDescription sd = old.OwnerDescription;
                Occupation q;
                if (sd != null && sd.CareerManager != null && sd.CareerManager.QuitCareers != null && sd.CareerManager.QuitCareers.TryGetValue(target.Guid, out q) && q != null)
                    quit = Math.Max(0, q.HighestLevelAchieved);
                int why = CtgRefusal(target.CanSimTransferToThisOccupation(level, branch), quit, level);
                if (why == 0) return level;
                if (!ShortcutOn("careertransfergate")) { c[kCtgWould]++; return level; }
                c[kCtgSkipped]++;
                if (why == 1) c[kCtgBranch]++;
                return kCtgNoLevel;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCtgErrors]++; return level; }
        }

        static object CtgEnter(Career c) { object prev = sCtgRun; sCtgRun = c; return prev; }

        // Instance hooks: `this` is the EA event at run time.
        public class CtgHook
        {
            public void RunMil(Career c) { object p = CtgEnter(c); try { RunMilOrig(c); } finally { sCtgRun = p; } }
            public void RunMilOrig(Career c) { } // receives Military.TransferFromMilitary.RunEvent's body
            public int LvlMil(Career o) { return CtgGate(this, o, LvlMilOrig(o)); }
            public int LvlMilOrig(Career o) { return 0; } // receives Military.TransferFromMilitary.GetNewCareerLevel's body

            public void RunLaw(Career c) { object p = CtgEnter(c); try { RunLawOrig(c); } finally { sCtgRun = p; } }
            public void RunLawOrig(Career c) { } // receives LawEnforcement.TransferFromLawEnforcement.RunEvent's body
            public int LvlLaw(Career o) { return CtgGate(this, o, LvlLawOrig(o)); }
            public int LvlLawOrig(Career o) { return 0; } // receives LawEnforcement.TransferFromLawEnforcement.GetNewCareerLevel's body

            public void RunSciMil(Career c) { object p = CtgEnter(c); try { RunSciMilOrig(c); } finally { sCtgRun = p; } }
            public void RunSciMilOrig(Career c) { } // receives Science.TransferToMilitaryCareer.RunEvent's body
            public int LvlSciMil(Career o) { return CtgGate(this, o, LvlSciMilOrig(o)); }
            public int LvlSciMilOrig(Career o) { return 0; } // receives Science.TransferToMilitaryCareer.GetNewCareerLevel's body

            public void RunSciMed(Career c) { object p = CtgEnter(c); try { RunSciMedOrig(c); } finally { sCtgRun = p; } }
            public void RunSciMedOrig(Career c) { } // receives Science.TransferToMedicalCareer.RunEvent's body
            public int LvlSciMed(Career o) { return CtgGate(this, o, LvlSciMedOrig(o)); }
            public int LvlSciMedOrig(Career o) { return 0; } // receives Science.TransferToMedicalCareer.GetNewCareerLevel's body

            public void RunBiz(Career c) { object p = CtgEnter(c); try { RunBizOrig(c); } finally { sCtgRun = p; } }
            public void RunBizOrig(Career c) { } // receives Business.TransferToPoliticalCareer.RunEvent's body
            public int LvlBiz(Career o) { return CtgGate(this, o, LvlBizOrig(o)); }
            public int LvlBizOrig(Career o) { return 0; } // receives Business.TransferToPoliticalCareer.GetNewCareerLevel's body
        }
    }
}

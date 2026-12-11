using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.DynamicChallenges;

namespace Ts3Fixes
{
    // docs/370 §63 kCloudedShellRecord (default off, needs cloudedborn): the wish and challenge "already lives in a penthouse" checks
    // walk every lot with virtual residential slots and read BuildableShells[0].Tuning.kIsPenthouse. A born lot answers an empty
    // shell array. The mark stores one bit per row (CloudedCore.kExtPenthouse: the lot passed EA's own predicate); the reader hooks
    // page in only the rows with that bit, then EA's body runs on live lots: exact. A row that cannot carry the bit (a future-world
    // row, whose ext bits 8-30 hold the lever 3c cost) keeps such a lot pinned. Apartment lots are still held by rule 15 on this
    // branch; this is the reader side for when apartment units are born (gaps/holders-epB-1205). Household lots are never marked.
    public static partial class Fixes
    {
        static int sCbShellPaged;

        static bool CbShellOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedShellRecord; }

        static void ApplyCloudedShell()
        {
            Patch(typeof(Sims3.Gameplay.Objects.DreamsAndPromises.DreamsAndPromisesDelegateFunctions), "SimAlreadyLivesInPenthouseCheckFunction",
                new Type[] { typeof(ActiveDreamNode) }, typeof(CbShellHook), "DnpHook", "DnpOrig");
            Patch(typeof(Sims3.Gameplay.Objects.ChallengeDelegates.ChallengeDelegateFunctions), "SimAlreadyLivesInPenthouseCheckFunction",
                new Type[] { typeof(ChallengeNode), typeof(Sim) }, typeof(CbShellHook), "ChHook", "ChOrig");
        }

        // EA's predicate of both readers, on a live lot at mark time
        static bool CbShellPenthouse(Lot lot)
        {
            if (!lot.HasVirtualResidentialSlots) return false;
            BuildableShell[] s = lot.BuildableShells;
            return s != null && s.Length > 0 && s[0] != null && s[0].Tuning != null && s[0].Tuning.kIsPenthouse;
        }

        // the row's ext bits for the shell record; false = the lot must stay pinned (record cannot be stored)
        static bool CbShellExt(Lot lot, ref uint rowExt)
        {
            if (!CbShellOn() || !CbShellPenthouse(lot)) return true;
            if (!CloudedCore.ShellExtFits(rowExt)) return false;
            rowExt |= CloudedCore.kExtPenthouse;
            return true;
        }

        // the readers' pre-step: rows recorded as a penthouse page in, so EA's walk sees them live
        static void CbShellPageIn()
        {
            if (!CbShellOn() || CbCount() <= 0) return;
            System.Collections.Generic.List<ulong> ids = new System.Collections.Generic.List<ulong>();
            for (int i = 0; i < CloudedNative.Count(); i++) ids.Add(CloudedNative.Id(i));
            foreach (ulong id in ids)
                if (CloudedCore.ShellPenthouse(CloudedNative.Expect(Lo(id), Hi(id), 5)) && CbPageIn(id, "penthouse check")) sCbShellPaged++;
        }

        public class CbShellHook
        {
            public static ActiveNodeBase.CheckResult DnpHook(ActiveDreamNode node)
            {
                try { CbShellPageIn(); } catch (Exception x) { DiagLine("cloudedborn: penthouse check threw " + x.GetType().Name + ": " + x.Message); }
                return DnpOrig(node);
            }
            public static ActiveNodeBase.CheckResult DnpOrig(ActiveDreamNode node) { return default(ActiveNodeBase.CheckResult); } // receives EA's body

            public static ChallengeCheckResult ChHook(ChallengeNode node, Sim owner)
            {
                try { CbShellPageIn(); } catch (Exception x) { DiagLine("cloudedborn: penthouse check threw " + x.GetType().Name + ": " + x.Message); }
                return ChOrig(node, owner);
            }
            public static ChallengeCheckResult ChOrig(ChallengeNode node, Sim owner) { return default(ChallengeCheckResult); } // receives EA's body
        }
    }
}

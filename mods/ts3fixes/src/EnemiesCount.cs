using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.DynamicChallenges;
using Sims3.Gameplay.Objects.ChallengeDelegates;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // enemiescount (tuning kEnemiesCount, ON by default, crash guard that restores EA intent; docs/2198).
    //
    // [verified, decompiled DreamsAndPromisesDelegateFunctions / ChallengeDelegateFunctions .HaveNEnemiesCountFunction]
    // Both "have N enemies" progress-text functions take Relationship.GetMiniRelationships(owner) (a List<IMiniRelationship>)
    // and walk it as `foreach (Relationship item in ...)`, a cast per item. [verified, Relationship.GetMiniRelationships]
    // The list holds every live Relationship plus one MiniRelationship (class MiniRelationship : IMiniRelationship, not a
    // Relationship) for every id in the owner's MiniSimDescription with no live pair: a Sim met in another world. So after
    // any trip the count throws InvalidCastException at home. The sibling HaveNEnemiesCheckFunction in both classes walks
    // the same list as IMiniRelationship, and only reads CurrentLTR, which IMiniRelationship has.
    // Install time (docs/2902): EA binds every wish and challenge function to a delegate when it parses the tables at start-up, and Patch
    // refuses a bound method ("already compiled"). So both swaps go in from Apply, always, and only pass through until
    // ApplyEnemiesCount arms them when the switch is on at load.
    // Fix: a swap of each count function. When the owner's list holds an
    // entry that is not a Relationship, the hook counts Enemy / OldEnemies over IMiniRelationship (the check function's
    // rule) and returns EA's own progress text; any other call runs EA's body unchanged.
    //
    // Counters: [29624] would (a list with a MiniRelationship, runtime switch off: EA's body runs and throws), [29625]
    // counted over IMiniRelationship (wish), [29626] the same (challenge), [29627] errors. 29628-29631 spare.
    // Check: EnemiesCountChecks.cs.
    public static partial class Fixes
    {
        const int kEcWould = 29624, kEcFixedDnp = 29625, kEcFixedCh = 29626, kEcErrors = 29627;
        const string kEcDnpText = "Gameplay/Objects/DreamsAndPromises/DreamsAndPromisesDelegateFunctions:GeneralProgressText";
        const string kEcChText = "Gameplay/Objects/Challenge/ChallengeDelegateFunctions:GeneralProgressText";

        static bool sEcArmed;  // the switch was on at load

        static void ApplyEnemiesCount() { sEcArmed = ShortcutOn("enemiescount"); }

        // From Apply (the tuning is not read yet, so no switch test here).
        static void ApplyEnemiesCountHooks()
        {
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "HaveNEnemiesCountFunction", new Type[] { typeof(ActiveDreamNode) }, typeof(EnCntHook), "DnpHook", "DnpOrig");
            Patch(typeof(ChallengeDelegateFunctions), "HaveNEnemiesCountFunction", new Type[] { typeof(ChallengeNode), typeof(Sim) }, typeof(EnCntHook), "ChHook", "ChOrig");
        }

        // Pure (also used by the check): EA's enemy rule (Enemy or OldEnemies), the same in the check and count functions.
        internal static bool EcIsEnemy(LongTermRelationshipTypes t)
        {
            return t == LongTermRelationshipTypes.Enemy || t == LongTermRelationshipTypes.OldEnemies;
        }

        // Pure: enemies in the list, read over IMiniRelationship; minis = entries that are not a Relationship (EA's cast fails).
        internal static int EcCount(List<IMiniRelationship> list, out int minis)
        {
            int n = 0;
            minis = 0;
            if (list == null) return 0;
            foreach (IMiniRelationship r in list)
            {
                if (r == null) continue;
                if (!(r is Relationship)) minis++;
                if (EcIsEnemy(r.CurrentLTR)) n++;
            }
            return n;
        }

        // The hook's answer: true with EA's progress text when the list would break EA's cast and the switch is on; false
        // means run EA's body (no MiniRelationship in the list, not at home, switch off, or an error).
        static bool EcTry(Sim owner, int input, string key, int fixedSlot, out string text)
        {
            text = null;
            if (!sEcArmed) return false;
            try
            {
                SimDescription sd = owner == null ? null : owner.SimDescription;
                if (sd == null || GameUtils.GetCurrentWorld() != sd.HomeWorld) return false; // EA's own early path
                int minis;
                int n = EcCount(Relationship.GetMiniRelationships(sd), out minis);
                if (minis == 0) return false; // EA's cast holds: EA's body, same answer
                int[] c = PatchCounters();
                if (!ShortcutOn("enemiescount")) { c[kEcWould]++; return false; } // switch flipped off after load: EA throws
                text = Localization.LocalizeString(key, n, input);
                c[fixedSlot]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEcErrors]++; return false; }
        }

        public class EnCntHook
        {
            public static string DnpHook(ActiveDreamNode node)
            {
                string text;
                if (node != null && node.NodeInstance != null && EcTry(node.Owner, node.NodeInstance.InputNumber, kEcDnpText, kEcFixedDnp, out text)) return text;
                return DnpOrig(node);
            }
            public static string DnpOrig(ActiveDreamNode node) { return ""; } // receives DreamsAndPromisesDelegateFunctions.HaveNEnemiesCountFunction's body

            public static string ChHook(ChallengeNode node, Sim Owner)
            {
                string text;
                int input = node == null ? -1 : EcInput(node);
                if (input >= 0 && EcTry(Owner, input, kEcChText, kEcFixedCh, out text)) return text;
                return ChOrig(node, Owner);
            }
            public static string ChOrig(ChallengeNode node, Sim Owner) { return ""; } // receives ChallengeDelegateFunctions.HaveNEnemiesCountFunction's body

            // ChallengeNode.InputNumber reads its parent circumstance; a node without one keeps EA's body (and its error).
            static int EcInput(ChallengeNode node)
            {
                try { return node.InputNumber; }
                catch (ResetException) { throw; }
                catch (Exception) { return -1; }
            }
        }
    }
}

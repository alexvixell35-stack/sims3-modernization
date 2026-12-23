using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // randomtraitflag / traitlookupfast harness check (docs/2913). Nothing in the world changes: no trait is added.
    public static partial class Fixes
    {
        // TraitLogicCheck
        //   run          pure rows and, for every dictionary pair of visible traits, TlfqConflict against EA's clone path (mismatches)
        //   force-flag   on an NPC's manager, inside the gift scope EA's roll opens (TrsEnter + TrfGiftEnter, as TrsGiftHook does),
        //                EA's own hooked IsConflictingTrait for each visible trait EA marks CanBeLearnedRandomly false; off = allowed
        //                (would 30701), on = refused (30700). Line "randomtraitflag force (switch on|off): ...; verdict: BROKEN|FIXED"
        //   force-fast   EA's own hooked DoTraitsConflict over pairs of dictionary traits; off = EA's clones (would 30707), on = fast
        //                answers (30703) with 0 mismatches against EA's clone path. Line "traitlookupfast force (...): ...; verdict: ..."
        //   result-flag / result-fast   "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object TraitLogicCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result-flag" || what == "result-fast")
            {
                bool flag = what == "result-flag";
                string sw = flag ? "randomtraitflag" : "traitlookupfast";
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): " + (flag
                    ? "would " + kTrfWould + "=" + c[kTrfWould] + ", fixed " + kTrfRefused + "=" + c[kTrfRefused] + ", errors " + kTrfErrors + "=" + c[kTrfErrors]
                    : "would " + kTlfqWould + "=" + c[kTlfqWould] + ", fixed " + kTlfqHits + "=" + c[kTlfqHits] + ", errors " + kTlfqErrors + "=" + (c[kTlfqErrors] + c[kTlfqMismatch]));
                DiagLine(line);
                return line;
            }
            if (what == "force-flag") return TrfForce();
            if (what == "force-fast") return TlfForce();
            if (what != "run") return "traitlogic <run|force-flag|force-fast|result-flag|result-fast>";
            bool rows = TrfRefuses(true, false) && !TrfRefuses(true, true) && !TrfRefuses(false, false);
            int pairs, mism;
            TlfCompare(out pairs, out mism);
            return "traitlogic check (randomtraitflag " + (ShortcutOn("randomtraitflag") ? "on" : "off") + ", traitlookupfast " + (ShortcutOn("traitlookupfast") ? "on" : "off")
                + "): rows=" + rows + "; pairs " + pairs + ", mismatches " + mism;
        }

        // Every pair of dictionary traits: the fast answer against EA's body on clones (GetTraitFromDictionary).
        static void TlfCompare(out int pairs, out int mism)
        {
            pairs = 0; mism = 0;
            Dictionary<ulong, Trait> d = TlfqDict();
            if (d == null) return;
            List<ulong> keys = new List<ulong>(d.Keys);
            foreach (ulong a in keys)
                foreach (ulong b in keys)
                {
                    pairs++;
                    if (TlfqConflict(d, (TraitNames)a, (TraitNames)b) != TlfEaClones((TraitNames)a, (TraitNames)b)) mism++;
                }
        }

        // EA's DoTraitsConflict body, written out (the clones it makes).
        static bool TlfEaClones(TraitNames t1, TraitNames t2)
        {
            Trait a = TraitManager.GetTraitFromDictionary(t1), b = TraitManager.GetTraitFromDictionary(t2);
            if (a == null || b == null || a.AdditionalSetNumbers == null) return false;
            foreach (int n in a.AdditionalSetNumbers) if (b.IsSet(n)) return true;
            return false;
        }

        static string TrfForce()
        {
            bool on = ShortcutOn("randomtraitflag");
            int[] c = PatchCounters();
            int w0 = c[kTrfWould], f0 = c[kTrfRefused], e0 = c[kTrfErrors];
            Sim npc = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman && s.TraitManager != null
                    && (s.Household == null || s.Household != Household.ActiveHousehold)) { npc = s; break; }
            if (npc == null) return "randomtraitflag force (switch " + (on ? "on" : "off") + "): no NPC; verdict: UNEXPECTED";
            TraitManager tm = npc.TraitManager;
            int tried = 0, refused = 0;
            Dictionary<ulong, Trait> d = TlfqDict();
            TraitManager prevTm = sTrsTm; bool prevPlayer = sTrsPlayer;
            bool entered = TrsEnter(tm, false, false);
            TraitManager prevGift = TrfGiftEnter(tm);
            try
            {
                if (d != null)
                    foreach (Trait t in d.Values)
                    {
                        if (t == null || !t.IsVisible || t.CanBeLearnedRandomly || tm.HasElement(t.Guid)) continue;
                        tried++;
                        Trait conflict;
                        if (tm.IsConflictingTrait(t.Guid, out conflict)) refused++; // EA's own method (hooked by TraitScan.cs)
                    }
            }
            finally { TrfGiftExit(prevGift); if (entered) TrsExit(prevTm, prevPlayer, false); }
            int would = c[kTrfWould] - w0, fixd = c[kTrfRefused] - f0, err = c[kTrfErrors] - e0;
            string verdict = err > 0 || tried == 0 ? "UNEXPECTED" : !on && would > 0 && fixd == 0 ? "BROKEN" : on && fixd > 0 && would == 0 ? "FIXED" : "UNEXPECTED";
            return "randomtraitflag force (switch " + (on ? "on" : "off") + "): " + npc.FullName + ": " + tried + " traits not learnable at random, " + refused
                + " refused in the gift scope; would 30701 +" + would + ", fixed 30700 +" + fixd + ", errors 30702 +" + err + "; verdict: " + verdict;
        }

        static string TlfForce()
        {
            bool on = ShortcutOn("traitlookupfast");
            int[] c = PatchCounters();
            int w0 = c[kTlfqWould], f0 = c[kTlfqHits], e0 = c[kTlfqErrors] + c[kTlfqMismatch];
            Dictionary<ulong, Trait> d = TlfqDict();
            int pairs = 0, mism = 0;
            if (d != null)
            {
                List<ulong> keys = new List<ulong>(d.Keys);
                for (int i = 0; i < keys.Count && i < 60; i++)
                    for (int j = 0; j < keys.Count && j < 60; j++)
                    {
                        pairs++;
                        bool ea = TlfEaClones((TraitNames)keys[i], (TraitNames)keys[j]);
                        if (TraitManager.DoTraitsConflict((TraitNames)keys[i], (TraitNames)keys[j]) != ea) mism++; // EA's own method (hooked)
                    }
            }
            int would = c[kTlfqWould] - w0, fixd = c[kTlfqHits] - f0, err = c[kTlfqErrors] + c[kTlfqMismatch] - e0 + mism;
            string verdict = err > 0 || pairs == 0 ? "UNEXPECTED" : !on && would > 0 && fixd == 0 ? "BROKEN" : on && fixd > 0 ? "FIXED" : "UNEXPECTED";
            return "traitlookupfast force (switch " + (on ? "on" : "off") + "): " + pairs + " pairs through EA's DoTraitsConflict, " + mism
                + " answers differ from EA's clone path; would 30707 +" + would + ", fixed 30703 +" + fixd + ", errors 30706 +" + err + "; verdict: " + verdict;
        }
    }
}

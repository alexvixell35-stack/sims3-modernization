using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // The daily family tree clean-up in a travel world (docs/12217). ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   treeabroad  [114000-114002] relatives at home are not cut out of the family tree during a trip
    //
    // It only ever takes entries off EA's list of Sims to cut out; it never adds one and never removes a Sim. At home nothing changes.
    public static partial class Fixes
    {
        const int kTabTree = 114000;
        const BindingFlags kTabAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TabDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TabTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TabDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TabHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        // Set by the forced repro only: the clean-up then behaves as in a travel world.
        public static bool TreeAbroadTest;

        static void ApplyTreeAbroad()
        {
            if (ShortcutOn("treeabroad"))
                Patch(typeof(Genealogy), "Expand", new Type[] { typeof(Genealogy), typeof(int), typeof(SortedDictionary<int, List<Genealogy>>), typeof(Dictionary<Genealogy, bool>), typeof(List<Genealogy>) },
                    typeof(TabExpandHook), "ExpandHook", "ExpandOrig");
        }

        // pure rule (also used by the check): can the world we are in judge this entry? Only a Sim who lives here and is here.
        internal static bool TabLocal(bool hasEntry, bool homeIsHere, bool simIsHere) { return hasEntry && homeIsHere && simIsHere; }

        static bool TabIsLocal(Genealogy g)
        {
            IMiniSimDescription d = g == null ? null : g.IMiniSimDescription;
            if (d == null || d.HomeWorld != GameUtils.GetCurrentWorld()) return TabLocal(d != null, false, false);
            SimDescription full = d as SimDescription ?? SimDescription.Find(d.SimDescriptionId);
            return TabLocal(true, true, full != null && full.IsValidDescription);
        }

        // Cutting an entry out also cuts the links its relatives have to it, so all of them must be local too.
        static bool TabMayCut(Genealogy g)
        {
            if (!TabIsLocal(g) || g.Spouse != null && !TabIsLocal(g.Spouse)) return false;
            if (g.Children != null) foreach (Genealogy c in g.Children) if (!TabIsLocal(c)) return false;
            if (g.GetSiblings() != null) foreach (Genealogy s in g.GetSiblings()) if (!TabIsLocal(s)) return false;
            if (g.Parents != null) foreach (Genealogy p in g.Parents) if (!TabIsLocal(p)) return false;
            return true;
        }

        // EA's body takes up every entry. simler90's core leaves out entries of other worlds, and those without any Sim, itself: there
        // this fix does nothing. Asked once, with an empty entry that belongs to no tree.
        static int sTabBody;  // 0 = not asked, 1 = EA, 2 = another body
        static bool TabEaBody()
        {
            if (sTabBody == 0)
            {
                Dictionary<Genealogy, bool> seen = new Dictionary<Genealogy, bool>();
                TabExpandHook.ExpandOrig((Genealogy)Activator.CreateInstance(typeof(Genealogy), true), 1, new SortedDictionary<int, List<Genealogy>>(), seen, new List<Genealogy>());
                sTabBody = seen.Count > 0 ? 1 : 2;
                if (sTabBody == 2) DiagLine("treeabroad: another mod keeps relatives of other worlds itself, nothing to do");
            }
            return sTabBody == 1;
        }

        public static class TabExpandHook
        {
            // The walk through the tree and its distances stay EA's. Only the entry it has just put on the cut list is looked at.
            public static void ExpandHook(Genealogy genealogy, int depth, SortedDictionary<int, List<Genealogy>> open, Dictionary<Genealogy, bool> visited, List<Genealogy> purge)
            {
                int n = purge.Count;
                ExpandOrig(genealogy, depth, open, visited, purge);
                if (purge.Count == n) return;
                try
                {
                    if (!TreeAbroadTest && !GameUtils.IsAnyTravelBasedWorld() || !TabEaBody() || TabMayCut(genealogy) || !TabTry("treeabroad", kTabTree)) return;
                    purge.RemoveAt(n);
                    TabDone(purge.Count == n, kTabTree);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTabTree + 2]++; }
            }
            public static void ExpandOrig(Genealogy genealogy, int depth, SortedDictionary<int, List<Genealogy>> open, Dictionary<Genealogy, bool> visited, List<Genealogy> purge) { }
        }
    }
}

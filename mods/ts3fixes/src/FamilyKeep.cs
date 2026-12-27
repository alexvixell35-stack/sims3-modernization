using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // A family over generations (docs/12379). Three switches, ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   revivedmemories  [118891-118893] a Sim brought back to life keeps his memories
    //   marrysurname     [118894-118896] at a wedding, children who live with neither of the two keep their surname
    //   purgeurnhome     [118897-118899] graves brought along from another town protect their place in the family tree
    //
    // None of them deletes anything. In a save they leave only what EA writes itself: an empty time of death, a surname as it was, a link that stays.
    public static partial class Fixes
    {
        const int kFtkMemory = 118891, kFtkName = 118894, kFtkGrave = 118897;
        const BindingFlags kFtkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sFtkTime = typeof(LifeEventManager).GetField("mTimeOfDeath", kFtkAll);
        static readonly FieldInfo sFtkOwner = typeof(LifeEventManager).GetField("mOwnerDescription", kFtkAll);
        static readonly FieldInfo sFtkLast = typeof(SimDescriptionCore).GetField("mLastName", kFtkAll);
        static readonly FieldInfo sFtkLinks = typeof(SimDescription).GetField("kPreservedGenealogyLinksForDeadSims", kFtkAll);

        static void ApplyFamilyKeep()
        {
            if (sFtkTime != null && sFtkOwner != null)
            {
                Patch(typeof(LifeEventManager), "PurgeIfNecessary", Type.EmptyTypes, typeof(FtkPurgeHook), "PurgeHook", "PurgeOrig");
                Patch(typeof(SimDescription), "SetDeathStyle", new Type[] { typeof(SimDescription.DeathType), typeof(bool) }, typeof(FtkDeathHook), "DeathHook", "DeathOrig");
            }
            else AppliedLog().Add("revivedmemories: not found: a member of LifeEventManager");
            if (sFtkLast != null)
            {
                Patch(typeof(SocialCallback), "OnMarried", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(FtkMarryHook), "MarriedHook", "MarriedOrig");
                Patch(typeof(Genealogy), "ApplySpouseUpdate", new Type[] { typeof(IGenealogy), typeof(PartnerType) }, typeof(FtkSpouseHook), "SpouseHook", "SpouseOrig");
            }
            else AppliedLog().Add("marrysurname: not found: SimDescriptionCore.mLastName");
            if (sFtkLinks != null)
            {
                Patch(typeof(Genealogy), "PurgeDistantGenealogyRelations", new Type[] { typeof(List<Pair<Genealogy, int>>) }, typeof(FtkTreeHook), "TreeHook", "TreeOrig");
                Patch(typeof(Genealogy), "Expand", new Type[] { typeof(Genealogy), typeof(int), typeof(SortedDictionary<int, List<Genealogy>>), typeof(Dictionary<Genealogy, bool>), typeof(List<Genealogy>) },
                    typeof(FtkExpandHook), "ExpandHook", "ExpandOrig");
            }
            else AppliedLog().Add("purgeurnhome: not found: SimDescription.kPreservedGenealogyLinksForDeadSims");
        }

        // ---- revivedmemories ---------------------------------------------------------------------------------------------

        // EA stamps the time of death at the first midnight and takes the stamp away only from a playable ghost. A stamp on a Sim who
        // is alive is always left over from an earlier death.
        static void FtkForget(LifeEventManager m)
        {
            try
            {
                SimDescription d = m == null ? null : sFtkOwner.GetValue(m) as SimDescription;
                if (d == null || d.IsDead || (DateAndTime)sFtkTime.GetValue(m) == DateAndTime.Invalid) return;
                if (!ShortcutOn("revivedmemories")) { PatchCounters()[kFtkMemory]++; return; }
                sFtkTime.SetValue(m, DateAndTime.Invalid);
                PatchCounters()[kFtkMemory + 1]++;
            }
            catch (Exception) { PatchCounters()[kFtkMemory + 2]++; }
        }

        public class FtkPurgeHook
        {
            public void PurgeHook()
            {
                object self = this;
                FtkForget(self as LifeEventManager);
                PurgeOrig();
            }
            public void PurgeOrig() { }
        }

        // Revived and dead again between two midnights: the days of grace start anew.
        public class FtkDeathHook
        {
            public SimDescription.DeathType DeathHook(SimDescription.DeathType deathType, bool isSelectable)
            {
                object self = this;
                SimDescription d = self as SimDescription;
                if (deathType != SimDescription.DeathType.None && d != null) FtkForget(d.LifeEventManager);
                return DeathOrig(deathType, isSelectable);
            }
            public SimDescription.DeathType DeathOrig(SimDescription.DeathType deathType, bool isSelectable) { return deathType; }
        }

        // ---- marrysurname ------------------------------------------------------------------------------------------------

        // The children of the running wedding who live with neither of the two, with their name as it is stored. Lives from the start
        // of EA's method to its end; nothing in it waits before the names are back.
        static Dictionary<SimDescription, string> sFtkApart;

        static void FtkApart(Dictionary<SimDescription, string> l, Sim parent, Household a, Household b)
        {
            if (parent == null || parent.Genealogy == null || parent.Genealogy.Children == null) return;
            foreach (Genealogy g in parent.Genealogy.Children)
            {
                SimDescription c = g == null ? null : g.SimDescription;
                if (c != null && c.Household != null && c.Household != a && c.Household != b) l[c] = sFtkLast.GetValue(c) as string;
            }
        }

        static void FtkBack()
        {
            Dictionary<SimDescription, string> l = sFtkApart;
            if (l == null) return;
            try
            {
                bool on = ShortcutOn("marrysurname"), any = false;
                foreach (KeyValuePair<SimDescription, string> k in l)
                {
                    if (k.Value == sFtkLast.GetValue(k.Key) as string) continue;
                    any = true;
                    if (on) k.Key.LastName = k.Value;
                    PatchCounters()[on ? kFtkName + 1 : kFtkName]++;
                }
                if (any) sFtkApart = null;
            }
            catch (Exception) { sFtkApart = null; PatchCounters()[kFtkName + 2]++; }
        }

        public class FtkMarryHook
        {
            public static void MarriedHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                Dictionary<SimDescription, string> mine = null;
                try
                {
                    if (actor != null && target != null)
                    {
                        mine = new Dictionary<SimDescription, string>();
                        FtkApart(mine, actor, actor.Household, target.Household);
                        FtkApart(mine, target, actor.Household, target.Household);
                        if (mine.Count == 0) mine = null;
                    }
                }
                catch (Exception) { mine = null; PatchCounters()[kFtkName + 2]++; }
                sFtkApart = mine;
                try { MarriedOrig(actor, target, interaction, topic, i); }
                finally { if (mine != null && sFtkApart == mine) { FtkBack(); sFtkApart = null; } }
            }
            public static void MarriedOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // EA links the couple right after the renaming and before the moving dialog. (It is linked once before that too, with nothing renamed yet.)
        public class FtkSpouseHook
        {
            public void SpouseHook(IGenealogy iOther, PartnerType type)
            {
                SpouseOrig(iOther, type);
                FtkBack();
            }
            public void SpouseOrig(IGenealogy iOther, PartnerType type) { }
        }

        // ---- purgeurnhome ------------------------------------------------------------------------------------------------

        // What the graves from other towns protect, only while EA's clean-up runs. EA counts a grave only when the dead came from this
        // town. Not added to EA's starting points: a new starting point can reach a tree EA would not have looked at, and cut there.
        // So entries only come off the list of those to be cut out.
        static Dictionary<Genealogy, bool> sFtkKeep;

        static Dictionary<Genealogy, bool> FtkGraves()
        {
            if (GameStates.IsTravelling || GameUtils.IsAnyTravelBasedWorld()) return null;  // a trip is treeabroad's (docs/12217)
            Dictionary<Genealogy, bool> keep = null;
            WorldName here = GameUtils.GetCurrentWorld();
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
            {
                SimDescription d = u == null ? null : u.DeadSimsDescription;
                if (d == null || d.HomeWorld == here || d.Genealogy == null) continue;
                if (keep == null) keep = new Dictionary<Genealogy, bool>();
                List<Genealogy> now = new List<Genealogy>();
                now.Add(d.Genealogy);
                for (int links = (int)sFtkLinks.GetValue(null); ; links--)
                {
                    List<Genealogy> next = new List<Genealogy>();
                    foreach (Genealogy g in now)
                    {
                        if (g == null) continue;
                        keep[g] = true;
                        next.Add(g.Spouse);
                        if (g.Children != null) next.AddRange(g.Children);
                        if (g.GetSiblings() != null) next.AddRange(g.GetSiblings());
                        if (g.Parents != null) next.AddRange(g.Parents);
                    }
                    if (links <= 0) break;
                    now = next;
                }
            }
            return keep;
        }

        public class FtkTreeHook
        {
            public static void TreeHook(List<Pair<Genealogy, int>> roots)
            {
                try { sFtkKeep = FtkGraves(); }
                catch (Exception) { sFtkKeep = null; PatchCounters()[kFtkGrave + 2]++; }
                try { TreeOrig(roots); }
                finally { sFtkKeep = null; }
            }
            public static void TreeOrig(List<Pair<Genealogy, int>> roots) { }
        }

        public class FtkExpandHook
        {
            public static void ExpandHook(Genealogy genealogy, int depth, SortedDictionary<int, List<Genealogy>> open, Dictionary<Genealogy, bool> visited, List<Genealogy> purge)
            {
                int n = purge.Count;
                ExpandOrig(genealogy, depth, open, visited, purge);
                if (purge.Count == n || sFtkKeep == null || !sFtkKeep.ContainsKey(genealogy)) return;
                if (!ShortcutOn("purgeurnhome")) { PatchCounters()[kFtkGrave]++; return; }
                purge.RemoveAt(n);
                PatchCounters()[kFtkGrave + 1]++;
            }
            public static void ExpandOrig(Genealogy genealogy, int depth, SortedDictionary<int, List<Genealogy>> open, Dictionary<Genealogy, bool> visited, List<Genealogy> purge) { }
        }

        // ---- harness checks: "run" the hooks and EA's members, "result" the counters (also to ts3native.log) -------------------

        public static object RevivedmemoriesCheck(string what) { return FtkCheck("revivedmemories", what, kFtkMemory, sFtkTime != null && sFtkOwner != null && EpSwapCount(typeof(FtkPurgeHook)) == 1 && EpSwapCount(typeof(FtkDeathHook)) == 1); }
        public static object MarrysurnameCheck(string what) { return FtkCheck("marrysurname", what, kFtkName, sFtkLast != null && EpSwapCount(typeof(FtkMarryHook)) == 1 && EpSwapCount(typeof(FtkSpouseHook)) == 1); }
        public static object PurgeurnhomeCheck(string what) { return FtkCheck("purgeurnhome", what, kFtkGrave, sFtkLinks != null && EpSwapCount(typeof(FtkTreeHook)) == 1 && EpSwapCount(typeof(FtkExpandHook)) == 1); }

        static object FtkCheck(string sw, string what, int w, bool rows)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            if (what != "result") return sw + " check " + on + ": rows " + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            DiagLine(line);
            return line;
        }
    }
}

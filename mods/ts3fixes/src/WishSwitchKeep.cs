using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Wishes across a household switch (docs/12214). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   wishswitchkeep     [113300-113302] ON: the lifetime wish keeps its count and its "already counted" list
    //   wishswitchpromises [113303-113305] OFF: the other promised wishes come back too
    //
    // EA throws the wish manager away when a Sim stops being playable. Before that, what is kept goes into EA's own trip record
    // (SimDescription.DnPExportData, saved by EA, read at home by nobody and emptied by EA when the Sim is played again), so a game
    // without this mod loads the save. EA then builds its new manager as always, and the kept values are laid over it.
    public static partial class Fixes
    {
        const int kWskKeep = 113300, kWskProm = 113303;
        const BindingFlags kWskAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). WskDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool WskTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WskDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool WskHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sWskActive = typeof(DnPExportData).GetField("mActiveDreams", kWskAll), sWskSleeping = typeof(DnPExportData).GetField("mSleepingDreams", kWskAll);
        static readonly FieldInfo sWskList = typeof(ActiveDreamExport).GetField("mDataList", kWskAll), sWskPrim = typeof(DreamExport).GetField("mPrimitiveId", kWskAll);
        static readonly MethodInfo sWskAdd = typeof(DreamsAndPromisesManager).GetMethod("AddActiveNode", kWskAll, null, new Type[] { typeof(ActiveNodeBase) }, null);
        delegate void WskAddFn(ActiveNodeBase n);

        // The same records for this session: NRaas Overwatch empties the field of every resident after a load.
        static readonly Dictionary<ulong, DnPExportData> sWskKept = new Dictionary<ulong, DnPExportData>();

        static void ApplyWishSwitchKeep()
        {
            if (!ShortcutOn("wishswitchkeep") && !ShortcutOn("wishswitchpromises")) return;
            if (!WskHave("wishswitchkeep", sWskActive != null && sWskSleeping != null && sWskList != null && sWskPrim != null && sWskAdd != null ? sWskAdd : null, "fields of the trip record")) return;
            World.OnWorldLoadFinishedEventHandler -= WskLoaded;
            World.OnWorldLoadFinishedEventHandler += WskLoaded;
            Patch(typeof(Sim), "NullSelectableSimManagers", Type.EmptyTypes, typeof(WskSimHook), "NullHook", "NullOrig");  // for wishswitchkeep
            Patch(typeof(DreamsAndPromisesManager), "SetupForNewSim", Type.EmptyTypes, typeof(WskMgrHook), "NewSimHook", "NewSimOrig");  // for wishswitchkeep
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // At home only, and never while EA's own record is in use: a trip, a passport visit, the parents' free vacation.
        internal static bool WskMayStore(bool travelWorld, bool travelling, bool passport, bool freeVacation) { return !travelWorld && !travelling && !passport && !freeVacation; }

        // Is there anything a new node would not have?
        internal static bool WskProgress(float count, int listed) { return count != 0f || listed > 0; }

        // The lifetime wish may have been changed or completed while the Sim was not played.
        internal static bool WskSameWish(uint kept, uint now, bool completed) { return kept != 0 && kept == now && !completed; }

        // ---- leaving -----------------------------------------------------------------------------------------------------

        static int WskCount(List<ActiveDreamNode.DataListEntry> l) { return l == null ? 0 : l.Count; }

        // An object may be gone before the Sim is played again, and a save must not point at it.
        static bool WskNoObject(ActiveNodeBase.NodeSubject s) { return s == null || s.mType != DreamNodePrimitive.InputSubjectType.Object; }

        static void WskStore(Sim s)
        {
            DreamsAndPromisesManager m = s.DreamsAndPromisesManager;
            SimDescription d = s.SimDescription;
            if (m == null || d == null) return;
            if (!WskMayStore(GameUtils.IsAnyTravelBasedWorld(), GameStates.IsTravelling, Sims3.Gameplay.Passport.Passport.IsPassportSim(d), ParentsLeavingTownSituation.IsSimOnFreeVacation(d.SimDescriptionId))) return;
            List<DreamExport> keep = new List<DreamExport>();
            ActiveDreamNode life = m.LifetimeWishNode;
            if (life != null && !d.HasCompletedLifetimeWish && WskNoObject(life.Subject) && WskProgress(life.InternalCount, WskCount(life.DataListNew)) && WskTry("wishswitchkeep", kWskKeep))
                keep.Add(life.CreateExportFromNode());
            foreach (ActiveDreamNode n in m.GetPromisedNodes())
                if (n != null && n != life && n.IsPromised && WskNoObject(n.Subject) && WskTry("wishswitchpromises", kWskProm))
                    keep.Add(n.CreateExportFromNode());
            if (!ShortcutOn("wishswitchkeep") && !ShortcutOn("wishswitchpromises")) return;
            sWskKept.Remove(d.SimDescriptionId);
            d.DnPExportData = null;
            if (keep.Count == 0) return;
            DnPExportData x = new DnPExportData();
            sWskActive.SetValue(x, keep);
            sWskSleeping.SetValue(x, new List<DreamExport>());
            d.DnPExportData = x;
            sWskKept[d.SimDescriptionId] = x;
        }

        public class WskSimHook
        {
            public void NullHook()
            {
                try { WskStore((Sim)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWskKeep + 2]++; }
                NullOrig();
            }
            public void NullOrig() { }
        }

        // ---- coming back -------------------------------------------------------------------------------------------------

        static void WskRestore(DreamsAndPromisesManager m)
        {
            Sim s = m.Actor;
            SimDescription d = s == null ? null : s.SimDescription;
            if (d == null || !ShortcutOn("wishswitchkeep") && !ShortcutOn("wishswitchpromises")) return;
            DnPExportData x = d.DnPExportData;
            if (x == null) sWskKept.TryGetValue(d.SimDescriptionId, out x);
            sWskKept.Remove(d.SimDescriptionId);
            if (x == null || x.ActiveDreams == null) return;
            foreach (DreamExport e in x.ActiveDreams)
            {
                ActiveDreamExport a = e as ActiveDreamExport;
                if (a == null || a.PromiseIndex < 0) continue;
                if (a.PromiseIndex == DreamsAndPromisesManager.kMajorWishIndex)
                {
                    try { WskLife(m, d, a); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kWskKeep + 2]++; }
                }
                else
                {
                    try { WskPromise(m, s, a); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kWskProm + 2]++; }
                }
            }
        }

        static void WskCopyList(ActiveDreamNode n, ActiveDreamExport a)
        {
            List<ActiveDreamNode.DataListEntry> l = (List<ActiveDreamNode.DataListEntry>)sWskList.GetValue(a);
            if (WskCount(l) > WskCount(n.DataListNew)) n.DataListNew = new List<ActiveDreamNode.DataListEntry>(l);
        }

        // EA's new node of the same wish gets what the old one had.
        static void WskLife(DreamsAndPromisesManager m, SimDescription d, ActiveDreamExport a)
        {
            ActiveDreamNode n = m.LifetimeWishNode;
            if (!ShortcutOn("wishswitchkeep") || n == null || !WskSameWish((uint)sWskPrim.GetValue(a), n.PrimitiveId, d.HasCompletedLifetimeWish)) return;
            int listed = WskCount((List<ActiveDreamNode.DataListEntry>)sWskList.GetValue(a));
            if (n.InternalCount == a.InternalCount && WskCount(n.DataListNew) >= listed) return;
            n.InternalCount = a.InternalCount;
            WskCopyList(n, a);
            WskDone(m.LifetimeWishNode.InternalCount == a.InternalCount && WskCount(n.DataListNew) >= listed, kWskKeep);
        }

        // The steps of EA's own trip return for one wish, with EA's test first: what makes no sense any more stays away.
        static void WskPromise(DreamsAndPromisesManager m, Sim s, ActiveDreamExport a)
        {
            ActiveDreamNode[] slots = m.GetPromisedNodes();
            if (!ShortcutOn("wishswitchpromises") || a.PromiseIndex >= slots.Length || slots[a.PromiseIndex] != null) return;
            ActiveDreamNode n = a.CreateNode(s, true) as ActiveDreamNode;
            if (n == null) return;  // the wish is not in this game any more
            ActiveNodeBase.CheckResult t = n.Test();
            if (t == ActiveNodeBase.CheckResult.kThrowAway || t == ActiveNodeBase.CheckResult.kNotSupported) { n.RemoveListenerFromTracker(); return; }
            ((WskAddFn)Bind(typeof(WskAddFn), m, sWskAdd))(n);
            n.SetupFromExport(a);
            WskCopyList(n, a);
            WskDone(m.GetPromisedNodes()[a.PromiseIndex] == n && n.IsPromised, kWskProm);
        }

        public class WskMgrHook
        {
            public void NewSimHook()
            {
                NewSimOrig();
                try { WskRestore((DreamsAndPromisesManager)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWskKeep + 2]++; }
            }
            public void NewSimOrig() { }
        }

        // ---- load --------------------------------------------------------------------------------------------------------

        static void WskLoaded(object sender, EventArgs e)
        {
            try
            {
                sWskKept.Clear();
                if (GameUtils.IsAnyTravelBasedWorld()) return;
                foreach (Household h in Household.sHouseholdList)
                    foreach (SimDescription d in h.AllSimDescriptions)
                        if (d.DnPExportData != null) sWskKept[d.SimDescriptionId] = d.DnPExportData;
                if (sWskKept.Count > 0 && AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Hours, WskPutBack, "Ts3Fixes.WishSwitchKeep", AlarmType.NeverPersisted, null);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWskKeep + 2]++; }
        }

        // An hour later: a record that was emptied after the load goes back, so that the next save has it.
        static void WskPutBack()
        {
            try
            {
                foreach (KeyValuePair<ulong, DnPExportData> k in sWskKept)
                {
                    SimDescription d = SimDescription.Find(k.Key);
                    if (d != null && d.DnPExportData == null && (d.CreatedSim == null || d.CreatedSim.DreamsAndPromisesManager == null)) d.DnPExportData = k.Value;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWskKeep + 2]++; }
        }
    }
}

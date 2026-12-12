using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;

namespace Ts3Fixes
{
    // docs/924 M7 census (reflect_call Ts3Fixes.Fixes.WishM7Census, log only): reads every Sim's wish manager, its active
    // nodes (ActiveNodes) and its sleeping repeatable nodes (mSleepingNodes, DreamCleanup.cs), and tallies them with
    // WishM7CensusCore. Reads only: no switch, no counters, no game state changed.
    // shortcut: the subject key is (type, Sim id or enum value), so two object subjects of one type count as the same; upgrade if M7.1 is built.
    public static partial class Fixes
    {
        public static string WishM7Census()
        {
            List<WishM7CensusCore.Row> rows = new List<WishM7CensusCore.Row>();
            Dictionary<DreamsAndPromisesManager, bool> seen = new Dictionary<DreamsAndPromisesManager, bool>();
            int mgr = 0, bad = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                DreamsAndPromisesManager m = s != null ? s.DreamsAndPromisesManager : null;
                if (m == null || seen.ContainsKey(m)) continue;
                seen[m] = true;
                mgr++;
                foreach (ActiveNodeBase n in m.ActiveNodes) bad += M7Row(rows, mgr, n, false);
                IEnumerable sl = sDcSleeping != null ? sDcSleeping.GetValue(m) as IEnumerable : null;
                if (sl != null) foreach (object o in sl) bad += M7Row(rows, mgr, o as ActiveNodeBase, true);
            }
            WishM7CensusCore.Result r = WishM7CensusCore.Tally(rows, (ulong)EventTypeId.kDnPSynchronizeEvent);
            return WishM7CensusCore.Format(r, 12) + " | woken nodes put back beside a twin since load (9282, DreamCleanup.cs) " + PatchCounters()[9282]
                + (bad > 0 ? " | nodes not read " + bad : "");
        }

        static int M7Row(List<WishM7CensusCore.Row> rows, int mgr, ActiveNodeBase n, bool sleeping)
        {
            if (n == null) return 1;
            try
            {
                WishM7CensusCore.Row r = new WishM7CensusCore.Row();
                r.Mgr = mgr; r.Sleeping = sleeping; r.Timer = n.IsTimerNode; r.Visible = n.IsVisible;
                r.Prim = n.PrimitiveId; r.Inst = n.InstanceId; r.Tree = n.OwnerTreeId; r.Name = n.PrimitiveName ?? "";
                DreamNodeInstance di = n.GetNodeInstance() as DreamNodeInstance;
                if (di != null) { r.Trigger = (ulong)di.TriggerEvent; r.Number = di.InputNumber; r.PotentialStart = di.PotentialStartNode; }
                ActiveNodeBase.NodeSubject sj = n.Subject;
                if (sj != null && sj.mType != DreamNodePrimitive.InputSubjectType.None)
                    r.Subject = sj.mType + ":" + (sj.SimDescription != null ? sj.SimDescription.SimDescriptionId.ToString() : sj.EnumValue.ToString());
                rows.Add(r);
                return 0;
            }
            catch { return 1; }
        }
    }
}

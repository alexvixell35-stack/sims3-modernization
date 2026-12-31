using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of QuestEnd.cs (docs/12667). Each does all in one step and puts back what it changed. No trip is made.
    // questgonefinal: a real quest is noted as taken along, with a giver who does not exist; EA's arrival step finds that out, then EA's update runs.
    // questchainwait: a real step is finished while "a trip is ordered" is set, then the mark is taken away. EA's window is told to answer "no" by itself.
    // powercellroom: EA's OnAdded with a stand-in for the time portal, and the game's dice throw a place that is not free for the chosen cells.
    public static partial class Fixes
    {
        delegate string QndForce(Sim me);

        static object QndCheck(string sw, string what, int slot, QndForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2] + (slot == kQcw ? ", offered " + c[slot + 3] + ", dropped " + c[slot + 4] + ", refused " + c[slot + 5] : "");
                else if (me == null || me.OpportunityManager == null || me.LotHome == null) line += "no selected Sim with quests and a home; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 6; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static Dictionary<ulong, Opportunity> QndQuests() { return (Dictionary<ulong, Opportunity>)typeof(OpportunityManager).GetField("sDictionary", kStaticAll | BindingFlags.FlattenHierarchy).GetValue(null); }
        static Dictionary<ulong, Opportunity> QndRunning(OpportunityManager m) { return (Dictionary<ulong, Opportunity>)typeof(OpportunityManager).GetField("mValues", kInstAll).GetValue(m); }

        static bool QndFree(Sim s, OpportunityCategory cat)
        {
            OpportunityHistory.OpportunityExportInfo i = s.SimDescription.OpportunityHistory.GetCurrentOpportunity(cat);
            return s.OpportunityManager.GetActiveOpportunity(cat) == null && (i == null || i.Guid == OpportunityNames.Undefined);
        }

        // ---- questgonefinal ----

        // One arrival with this giver (target: a target of this world, or none). Returns how many quests EA marked as gone; left: is the quest still in the history after the updates.
        static int QgfArrive(Sim me, Opportunity plan, ulong keepSim, ObjectGuid target, out bool left)
        {
            OpportunityManager m = me.OpportunityManager;
            OpportunityHistory hist = me.SimDescription.OpportunityHistory;
            List<Opportunity> list = (List<Opportunity>)sOufRemoved.GetValue(m);
            list.Clear();
            hist.AddCurrentOpportunity(plan.OpportunityCategory, plan.Guid, 12667UL, 0UL, new List<OpportunityNames>(), new List<int>(), "test", "test", "");
            OpportunityHistory.OpportunityExportInfo i = hist.GetCurrentOpportunity(plan.OpportunityCategory);
            i.WorldStartedIn = GameUtils.GetCurrentWorld();
            i.OriginalSource.WorldId = GameUtils.GetCurrentWorld();
            i.OriginalSource.ObjectId = new ObjectGuid(0x00F0F0F0F0F01267UL);
            if (target != ObjectGuid.InvalidObjectGuid) { i.OriginalTarget.WorldId = GameUtils.GetCurrentWorld(); i.OriginalTarget.ObjectId = target; }
            m.TravelFixup();
            int n = list.Count;
            if (keepSim != 0) i.SourceSimDescriptionId = keepSim;
            try { for (int k = 0; k < 2; k++) m.UpdateOpportunities(); }
            finally { list.Clear(); }
            left = hist.HasCurrentOpportunity(plan.OpportunityCategory, plan.Guid);
            return n;
        }

        // What is missing of the hook that questgonefinal and questchainwait share ("": nothing). CkLive can't tell: the hook class does not name these two switches.
        static string QndHook() { return EpLive(typeof(OufHook), 1, "sOufRemoved", sOufRemoved, null); }

        // As QgfArrive, with a giver the game has only its short note of, living in this world. The note is made here and taken away again.
        static int QgfAway(Sim me, Opportunity plan, WorldName home, out bool left)
        {
            const ulong id = 0x00F0F0F0F0F12667UL;
            Dictionary<ulong, MiniSimDescription> notes = (Dictionary<ulong, MiniSimDescription>)typeof(MiniSimDescription).GetField("sMiniSims", kStaticAll).GetValue(null);
            left = false;
            if (notes == null || notes.ContainsKey(id)) return -1;
            MiniSimDescription note = (MiniSimDescription)typeof(MiniSimDescription).GetConstructor(kInstAll, null, new Type[] { typeof(ulong), typeof(Sims3.Gameplay.Socializing.Genealogy), typeof(bool) }, null).Invoke(new object[] { id, null, false });
            note.HomeWorld = home;
            typeof(MiniSimDescription).GetField("mFirstName", kInstAll).SetValue(note, "Test");
            notes.Add(id, note);
            try { return MiniSimDescription.Find(id) == null || SimDescription.Find(id) != null ? -1 : QgfArrive(me, plan, id, ObjectGuid.InvalidObjectGuid, out left); }
            finally { notes.Remove(id); }
        }

        static string QgfForce(Sim me)
        {
            string miss = QndHook();
            if (miss != "") return "the hook of UpdateOpportunities is not in: " + miss + "; verdict: SETUP";
            if (me.OpportunityManager.Count > 0) return "the selected Sim has a quest already; verdict: SETUP";
            Sim kin = null;
            foreach (Sim s in me.Household.AllActors) if (s != me && s.OpportunityManager != null) { kin = s; break; }
            if (kin == null) return "no second Sim in the household; verdict: SETUP";
            Opportunity plan = null;
            foreach (Opportunity o in QndQuests().Values)
                if (o.GetType() == typeof(Opportunity) && o.RepeatLevel == Repeatability.OncePerHousehold && o.SourceData != null && o.SourceData != "TimeTraveler"
                    && !o.IsPrivateEyeCase && QndFree(me, o.OpportunityCategory) && me.OpportunityManager.CheckRepeatOpportunity(o.RepeatLevel, o.Guid) && kin.OpportunityManager.CheckRepeatOpportunity(o.RepeatLevel, o.Guid)) { plan = o; break; }
            if (plan == null) return "no quest given once per household with a giver is open for this Sim (they come with World Adventures); verdict: SETUP";
            OpportunityHistory hist = me.SimDescription.OpportunityHistory;
            bool left, alive, aliveTarget, abroad, movedOut, open;
            int gone, here, hereTarget, away, moved;
            WorldName world = plan.SharedData.mTargetWorldRequired;
            try
            {
                plan.SharedData.mTargetWorldRequired = WorldName.Undefined;  // nearly all of them are for a vacation world: the check makes no trip
                gone = QgfArrive(me, plan, 0, ObjectGuid.InvalidObjectGuid, out left);
                open = kin.OpportunityManager.CheckRepeatOpportunity(plan.RepeatLevel, plan.Guid);
                hist.RemoveCurrentOpportunity(plan.OpportunityCategory);
                here = QgfArrive(me, plan, me.SimDescription.SimDescriptionId, ObjectGuid.InvalidObjectGuid, out alive);
                hist.RemoveCurrentOpportunity(plan.OpportunityCategory);
                hereTarget = QgfArrive(me, plan, me.SimDescription.SimDescriptionId, me.LotHome.ObjectId, out aliveTarget);
                hist.RemoveCurrentOpportunity(plan.OpportunityCategory);
                away = QgfAway(me, plan, WorldName.France, out abroad);
                hist.RemoveCurrentOpportunity(plan.OpportunityCategory);
                moved = QgfAway(me, plan, GameUtils.GetCurrentWorld(), out movedOut);
            }
            finally { plan.SharedData.mTargetWorldRequired = world; hist.RemoveCurrentOpportunity(plan.OpportunityCategory); }
            return "quest " + plan.Guid + "; giver gone: marked by the game " + gone + ", still in the list " + left + ", open for the family " + open + "; giver alive: marked " + here + ", still in the list " + alive + "; giver alive and a target: marked " + hereTarget + ", still in the list " + aliveTarget
                + "; giver lives in another world: marked " + away + ", still in the list " + abroad + "; giver taken out of this world: marked " + moved + ", still in the list " + movedOut
                + "; verdict: " + (gone != 1 || here != 1 || hereTarget != 1 || away != 1 || moved != 1 ? "SETUP" : !alive || !aliveTarget || !abroad ? "WRONG" : left && movedOut && !open ? "BROKEN" : !left && !movedOut && open ? "FIXED" : "WRONG");
        }

        public static object QuestGoneFinalCheck(string what) { return QndCheck("questgonefinal", what, kQgf, QgfForce); }

        // ---- questchainwait ----

        // Nearly every step is an OrderedOpportunity; with nothing left to wait for, both kinds are complete. The others count something.
        static bool QcwPlain(Opportunity o) { return o.GetType() == typeof(Opportunity) || o.GetType() == typeof(OrderedOpportunity); }

        static bool QcwBefore(OpportunityTargetTypes t) { return t == OpportunityTargetTypes.PreviousSource || t == OpportunityTargetTypes.PreviousTarget; }

        // The requirements of the next step and of those after it (skill, career, steps before) are set aside for the time of the check: no Sim of a new game meets them.
        static List<KeyValuePair<Opportunity.OpportunitySharedData, object[]>> QcwAside(OpportunityNames next)
        {
            List<KeyValuePair<Opportunity.OpportunitySharedData, object[]>> was = new List<KeyValuePair<Opportunity.OpportunitySharedData, object[]>>();
            for (int i = 0; i < 30 && next != OpportunityNames.Undefined; i++)
            {
                Opportunity o = OpportunityManager.GetStaticOpportunity(next);
                if (o == null) break;
                Opportunity.OpportunitySharedData d = o.SharedData;
                was.Add(new KeyValuePair<Opportunity.OpportunitySharedData, object[]>(d, new object[] { d.mRequirementList, d.mRequirementDelegate }));
                d.mRequirementList = new System.Collections.ArrayList();
                d.mRequirementDelegate = null;
                next = d.mCompletionTriggerOpportunity;
            }
            return was;
        }

        static void QcwBack(List<KeyValuePair<Opportunity.OpportunitySharedData, object[]>> was)
        {
            for (int i = was.Count - 1; i >= 0; i--)
            {
                was[i].Key.mRequirementList = (System.Collections.ArrayList)was[i].Value[0];
                was[i].Key.mRequirementDelegate = (Sims3.Gameplay.Opportunities.OpportunityRequirementDelegate)was[i].Value[1];
            }
        }

        static string sQcwWhy = "";

        // Steps this Sim could finish without any effect, and whose next step the game would offer.
        static List<Opportunity> QcwPlans(Sim me, out int kinds)
        {
            OpportunityHistory hist = me.SimDescription.OpportunityHistory;
            List<Opportunity> plans = new List<Opportunity>();
            kinds = 0;
            int plain = 0, open = 0;
            int[] why = new int[5];
            foreach (Opportunity o in QndQuests().Values)
            {
                Opportunity.OpportunitySharedData d = o.SharedData;
                if (d.mCompletionTriggerOpportunity == OpportunityNames.Undefined || o.TriggerQuietly) continue;
                kinds++;
                // Each reason counts the steps it stops, so an empty list says why. What the step itself gives (rewards, own end) is set aside in the round.
                if (!QcwPlain(o) || o.IsPrivateEyeCase) { why[0]++; continue; }
                if (o.RepeatLevel == Repeatability.OncePerHousehold) { why[1]++; continue; }
                if (d.mCompletionWinChance < 100f) { why[2]++; continue; }
                if (o.TargetInteractionItemsDeleted) { why[3]++; continue; }
                if (!QndFree(me, o.OpportunityCategory) || hist.HasCompletedOpportunity(me, o.Guid)) { why[4]++; continue; }
                plain++;
                Opportunity n = OpportunityManager.GetStaticOpportunity(d.mCompletionTriggerOpportunity);
                if (n == null || !QcwPlain(n) || n.OpportunityCategory != o.OpportunityCategory || (n.TargetWorldRequired != WorldName.Undefined && n.TargetWorldRequired != GameUtils.GetCurrentWorld()) || n.IsPrivateEyeCase
                    || QcwBefore(n.SharedData.mSourceType) || QcwBefore(n.SharedData.mTargetType) || hist.HasRejectedOpportunity(n.Guid)) continue;
                open++;
                OpportunityNames was = hist.GetLastOpportunity(o.OpportunityCategory);
                List<KeyValuePair<Opportunity.OpportunitySharedData, object[]>> aside = QcwAside(n.Guid);
                try
                {
                    hist.SetLastOpportunityGiven(o.Guid, o.OpportunityCategory);
                    if (n.IsAvailable(me)) plans.Add(o);
                }
                finally { QcwBack(aside); hist.SetLastOpportunityGiven(was, o.OpportunityCategory); }
            }
            sQcwWhy = " (other kind " + why[0] + ", once per household " + why[1] + ", by chance " + why[2] + ", takes items " + why[3] + ", not free or done " + why[4] + "), without effect " + plain + ", next step usable " + open + ", open for this Sim " + plans.Count;
            return plans;
        }

        // The step is finished, with a trip ordered or not, then the update runs once more without. True: the next one was offered.
        static bool QcwRound(Sim me, Opportunity prev, bool trip, out bool early, out bool over)
        {
            OpportunityManager m = me.OpportunityManager;
            OpportunityHistory hist = me.SimDescription.OpportunityHistory;
            OpportunityCategory cat = prev.OpportunityCategory;
            OpportunityNames next = prev.SharedData.mCompletionTriggerOpportunity, before = hist.GetLastOpportunity(cat);
            bool windows = ModalDialog.EnableModalDialogs;
            List<KeyValuePair<Opportunity.OpportunitySharedData, object[]>> aside = QcwAside(next);
            Opportunity.OpportunitySharedData own = prev.SharedData;
            System.Collections.ArrayList gives = own.mWinRewardsList;
            Sims3.Gameplay.Opportunities.OpportunityCompletionDelegate ends = own.mWinCompletionDelegate;
            own.mWinRewardsList = new System.Collections.ArrayList();
            own.mWinCompletionDelegate = null;
            try
            {
                ModalDialog.EnableModalDialogs = false;  // EA's window then answers "no" at once
                Opportunity op = prev.Clone();
                op.Actor = me;
                op.WorldStartedIn = GameUtils.GetCurrentWorld();
                hist.SetLastOpportunityGiven(prev.Guid, cat);
                QndRunning(m).Add((ulong)cat, op);  // nothing left to do in it: finished
                TravelUtil.PlayerMadeTravelRequest = trip;
                m.UpdateOpportunities();
                early = hist.GetLastOpportunity(cat) == next;
                TravelUtil.PlayerMadeTravelRequest = false;
                m.UpdateOpportunities();
                over = !m.HasOpportunity(prev.Guid);
                return hist.GetLastOpportunity(cat) == next;
            }
            finally
            {
                own.mWinRewardsList = gives;
                own.mWinCompletionDelegate = ends;
                QcwBack(aside);
                TravelUtil.PlayerMadeTravelRequest = false;
                ModalDialog.EnableModalDialogs = windows;
                if (m.HasOpportunity(prev.Guid)) QndRunning(m).Remove((ulong)cat);
                hist.RemoveCompletedOpportunity(prev.Guid);
                hist.SetLastOpportunityGiven(before, cat);
                ((Dictionary<ulong, float>)typeof(OpportunityHistory).GetField("mUserRejectedOpportunities", kInstAll).GetValue(hist)).Remove((ulong)next);
            }
        }

        static string QcwForce(Sim me)
        {
            string miss = QndHook();
            if (miss != "") return "the hook of UpdateOpportunities is not in: " + miss + "; verdict: SETUP";
            if (me.OpportunityManager.Count > 0 || TravelUtil.PlayerMadeTravelRequest || !UIUtils.IsOkayToStartModalDialog(true)) return "a quest is running or no window may open; verdict: SETUP";
            sQcwHeld.Clear();
            int kinds, tried = 0;
            string error = "";
            foreach (Opportunity prev in QcwPlans(me, out kinds))
            {
                if (++tried > 15) break;
                bool now, over, early;
                try { if (!QcwRound(me, prev, false, out now, out over) || !over) continue; }  // the game finds no giver or place for this one
                catch (ResetException) { throw; }
                catch (Exception e) { error = ", " + e.GetType().Name; continue; }
                bool after = QcwRound(me, prev, true, out early, out over);
                return "next step offered: at a free moment " + now + ", with a trip ordered " + early + ", after that " + after + "; step finished " + over + ", still waiting " + sQcwHeld.Count
                    + "; verdict: " + (!now || !over || early ? "SETUP" : after ? "FIXED" : "BROKEN");
            }
            return "steps at risk " + kinds + sQcwWhy + ", tried " + tried + ", none is offered to this Sim" + error + "; verdict: SETUP";
        }

        public static object QuestChainWaitCheck(string what) { return QndCheck("questchainwait", what, kQcw, QcwForce); }

        // ---- powercellroom ----

        // The game's dice. While a cell that is to find no place is the newest one, they always show the same place, which is not free.
        class PcrDice : IRandom
        {
            public IRandom Real; public IList Cells; public double Bad, Bad2; public bool Always, Second; public bool[] Fail = new bool[0];
            public readonly List<object> Seen = new List<object>();
            public double NextDouble()
            {
                if (Always) return Place();
                object c = Cells.Count == 0 ? null : Cells[Cells.Count - 1];
                if (c == null) return Real.NextDouble();
                int at = Seen.IndexOf(c);
                if (at < 0) { at = Seen.Count; Seen.Add(c); }
                return at < Fail.Length && Fail[at] ? Place() : Real.NextDouble();
            }
            double Place() { Second = !Second; return Second ? Bad : Bad2; }  // a place takes two throws; always below 1
        }

        // One start of the quest; fail: one letter per cell, x = finds no place.
        static string PcrStart(Sim me, PcrDice dice, string fail, out bool runs, out int cells)
        {
            OpportunityManager m = me.OpportunityManager;
            Opportunity op = OpportunityManager.GetStaticOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01).Clone();
            op.Actor = me;
            dice.Seen.Clear();
            dice.Fail = new bool[fail.Length];
            for (int i = 0; i < fail.Length; i++) dice.Fail[i] = fail[i] == 'x';
            me.SimDescription.OpportunityHistory.AddCurrentOpportunity(op.OpportunityCategory, op.Guid, 0UL, 0UL, new List<OpportunityNames>(), new List<int>(), "test", "test", "");
            QndRunning(m).Add((ulong)op.OpportunityCategory, op);  // what EA's AcceptOpportunity does just before OnAdded
            op.OnAdded();
            runs = m.HasOpportunity(op.Guid);
            cells = dice.Cells.Count;
            m.CancelOpportunity(op.Guid);
            PowerCell.DestroyAllPowerCells();
            return "places " + fail + ": tried " + dice.Seen.Count + ", quest runs " + runs + ", cells " + cells;
        }

        // A place on the lot that the game never takes, whichever of the two values comes first. Some throws before it can turn them round.
        static bool PcrFindBad(PcrDice dice, Lot home)
        {
            dice.Always = true;
            try
            {
                for (int a = 0; a < 20; a++)
                    for (int b = 0; b <= a; b++)
                    {
                        dice.Bad = 0.05 * ((a + 10) % 20) + 0.025; dice.Bad2 = 0.05 * ((b + 10) % 20) + 0.025;  // from the middle of the lot on
                        dice.Second = false;
                        if (home.GetRandomPosition(false, true, TerrainType.LotTerrain) != Vector3.Invalid) continue;
                        dice.Second = true;
                        if (home.GetRandomPosition(false, true, TerrainType.LotTerrain) == Vector3.Invalid) return true;
                    }
                return false;
            }
            finally { dice.Always = false; }
        }

        static string PcrForce(Sim me)
        {
            Opportunity plan = OpportunityManager.GetStaticOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01);
            FieldInfo gen = typeof(RandomGen).GetField("gRandomGen", kStaticAll), lot = typeof(GameObject).GetField("mLotCurrent", kInstAll), levels = typeof(Lot).GetField("sRandomLevels", kStaticAll);
            if (plan == null || sPcrCount == null || sPcrCells == null || gen == null || lot == null || levels == null) return "Into the Future or a field is missing; verdict: SETUP";
            IList cells = (IList)sPcrCells.GetValue(null);
            if (cells.Count > 0 || me.OpportunityManager.GetActiveOpportunity(plan.OpportunityCategory) != null || (int)sPcrCount.GetValue(null) != 10 || HelpTimeTravelerOpportunity1.kNumPowerCellsToFixTimePortal != 5)
                return "power cells or a quest in this slot are there, or other numbers than 10 and 5; verdict: SETUP";
            RandomUtil.GetFloat(1f);  // the game's dice are there after the first throw
            PcrDice dice = new PcrDice();
            dice.Real = (IRandom)gen.GetValue(null);
            dice.Cells = cells;
            TimePortal portal = (TimePortal)FormatterServices.GetUninitializedObject(typeof(TimePortal));  // only its lot and "broken" are asked for
            lot.SetValue(portal, me.LotHome);
            ITimePortal was = CauseEffectService.OpportunityPortal;
            int collected = PowerCell.CollectPowerCell.PowerCellsCollected;
            bool allRuns, enoughRuns, fewRuns;
            int all, enough, few;
            string line;
            object floors = levels.GetValue(null);
            try
            {
                gen.SetValue(null, dice);
                bool found = PcrFindBad(dice, me.LotHome);
                if (!found)  // above every spot of this lot is open air: then only the ground floor counts during the check
                {
                    levels.SetValue(null, new List<sbyte>(new sbyte[] { 0 }));
                    found = PcrFindBad(dice, me.LotHome);
                }
                if (!found) return "no place that is never free was found; verdict: SETUP";
                CauseEffectService.OpportunityPortal = portal;
                line = PcrStart(me, dice, "oooooooooo", out allRuns, out all);
                line += "; " + PcrStart(me, dice, "ooxooooooo", out enoughRuns, out enough);
                line += "; " + PcrStart(me, dice, "oxxxxxxxoo", out fewRuns, out few);
            }
            finally
            {
                gen.SetValue(null, dice.Real);
                levels.SetValue(null, floors);
                if (me.OpportunityManager.HasOpportunity(plan.Guid)) me.OpportunityManager.CancelOpportunity(plan.Guid);  // a start that threw
                if (me.SimDescription.OpportunityHistory.HasCurrentOpportunity(plan.OpportunityCategory, plan.Guid)) me.SimDescription.OpportunityHistory.RemoveCurrentOpportunity(plan.OpportunityCategory);
                PowerCell.DestroyAllPowerCells();
                CauseEffectService.OpportunityPortal = was;
                PowerCell.CollectPowerCell.PowerCellsCollected = collected;
            }
            return line + "; verdict: " + (!allRuns || all != 10 ? "SETUP" : !enoughRuns && enough > 0 && !fewRuns && few > 0 ? "BROKEN" : enoughRuns && enough == 9 && !fewRuns && few == 0 ? "FIXED" : "WRONG");
        }

        public static object PowerCellRoomCheck(string what) { return QndCheck("powercellroom", what, kPcr, PcrForce); }
    }
}

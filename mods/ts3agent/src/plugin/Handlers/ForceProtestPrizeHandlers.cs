using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/12369 (ops setup | trigger | read | undo; read prints "<switch> force (switch off|on): ...;
    // control ...; would N, fixed N, errors N; verdict: BROKEN|FIXED|NOBUG").
    public static partial class Handlers
    {
        const BindingFlags kFprzAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFprzBase;
        static ObjectSpawner sFprzPlace;
        static ImprovedProtestSituation sFprzProtest;
        static Situation sFprzChild;
        static Sim sFprzSim;
        static string sFprzWhat;
        static bool sFprzBug, sFprzCtl;
        static Lot sFprzLot;
        delegate bool FprzRunOrder();

        static void RegisterForceProtestPrize()
        {
            Dispatcher.Register("protestspawncount_force", delegate (Args a) { return FprzRun(a, "protestspawncount", 118581); });
            Dispatcher.Register("protestcancelstart_force", delegate (Args a) { return FprzRun(a, "protestcancelstart", 118584); });
        }

        static object FprzRun(Args a, string sw, int w)
        {
            RequireLive();
            string op = a.Str("op", "read");
            bool spawn = sw == "protestspawncount";
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FprzUndo(); r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup") { FprzUndo(); if (spawn) FprzPlaceSetup(r); else FprzProtestSetup(r); return r; }
            if (sFprzPlace == null && sFprzSim == null) throw new McpException("setup: run op setup first");
            if (op == "trigger") { sFprzBase = null; int[] now = (int[])c.Clone(); if (spawn) FprzPlaceTrigger(); else FprzProtestTrigger(); sFprzBase = now; r["done"] = true; return r; }
            if (sFprzBase == null) throw new McpException("setup: run op trigger before read");
            int would = c[w] - sFprzBase[w], fix = c[w + 1] - sFprzBase[w + 1], err = c[w + 2] - sFprzBase[w + 2];
            string v = err > 0 || !sFprzCtl ? "NOBUG" : would > 0 && fix == 0 && sFprzBug ? "BROKEN" : fix > 0 && would == 0 && !sFprzBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFprzWhat + "; control " + (sFprzCtl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        static object FprzGet(object o, Type t, string f) { return t.GetField(f, kFprzAll).GetValue(o); }
        static int FprzHolds(ObjectSpawner s) { return ((ICollection)FprzGet(s, typeof(ObjectSpawner), "mObjectSet")).Count; }
        static bool FprzWaits(ObjectSpawner s, string alarm) { return (AlarmHandle)FprzGet(s, typeof(ObjectSpawner), alarm) != AlarmHandle.kInvalidHandle; }

        // ---- protestspawncount: a place that is full by EA's number ------------------------------------------------------
        static void FprzPlaceSetup(Dictionary<string, object> r)
        {
            foreach (ObjectSpawner s in Sims3.Gameplay.Queries.GetObjects<ObjectSpawner>())
            {
                if (s == null || !s.InWorld || s.LotCurrent == null || s.CountBoost != 0 || !(s is RockGemMetalSpawner || s is InsectSpawner) || s.TuningObjectSpawner == null) continue;
                int max = s.TuningObjectSpawner.MaxSpawnCapacity;
                if (max < 1 || max > 3 || FprzHolds(s) > max) continue;
                float was = s.PercentChanceBoost;
                s.PercentChanceBoost = 3f;
                for (int i = 0; i < 4 && FprzHolds(s) < max; i++) s.ForceAnUnscheduledSpawnAttempt();
                s.PercentChanceBoost = was;
                if (FprzHolds(s) != max) continue;
                // a forced object leaves the alarm "a new object later" running; EA's own step after each object ends it when the place is full
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), s, typeof(ObjectSpawner).GetMethod("UpdateSpawnAlarm", kFprzAll, null, Type.EmptyTypes, null)))();  // bind-ok: a fix hooks it, Invoke would refuse the target
                if (FprzWaits(s, "mSpawnNewObjectAlarm")) continue;
                sFprzPlace = s;
                r["place"] = s.GetType().Name + " holds " + max + " of " + max;
                return;
            }
            throw new McpException("setup: no gem, metal or insect place lets itself be filled");
        }

        static AlarmHandle sFprzOld;

        static int FprzEnds()
        {
            int n = 0;
            foreach (DictionaryEntry e in (IDictionary)FprzGet(AlarmManager.Global, typeof(AlarmManager), "mTimers"))
            {
                IList l = e.Value as IList;
                Delegate cb = l == null || l.Count == 0 || l[0] == null ? null : l[0].GetType().GetField("CallBack", kFprzAll).GetValue(l[0]) as Delegate;
                if (cb != null && cb.Method.Name == "SpawnerAlarmCallback") n++;
            }
            return n;
        }

        static void FprzPlaceTrigger()
        {
            ObjectSpawner s = sFprzPlace;
            int max = s.TuningObjectSpawner.MaxSpawnCapacity;
            // two wins: EA's two lines each (AffectSpawners), three days
            for (int i = 0; i < 2; i++)
            {
                ObjectSpawner.SetProtestBoosts(3f, 1);
                AlarmHandle h = AlarmManager.Global.AddAlarm(3f, TimeUnit.Days, ImprovedProtestSituation.ProtestOutcomeVictory.SpawnerAlarmCallback, "SpawnerAlarmCallback", AlarmType.AlwaysPersisted, null);
                if (i == 0) sFprzOld = h; else sFprzNew = h;
            }
            int ends = FprzEnds();
            // The place's own next step, as often as it has one: "a new object later" runs now. Never more than the prize.
            for (int i = 0; i < 3 && FprzWaits(s, "mSpawnNewObjectAlarm"); i++) typeof(ObjectSpawner).GetMethod("TriggerSpawn", kFprzAll).Invoke(s, null);
            int holds = FprzHolds(s);
            ObjectSpawner.SetProtestBoosts(0f, 0);
            bool rest = !FprzWaits(s, "mSpawnNewObjectAlarm") && FprzHolds(s) == holds && s.TuningObjectSpawner.MaxSpawnCapacity == max;
            sFprzCtl = rest && holds <= max + 1 && (holds > max) == (ends == 1);
            sFprzBug = holds == max && ends == 2;
            sFprzWhat = "holds " + holds + " of " + max + ", end alarms after a second win " + ends;
        }
        static AlarmHandle sFprzNew;

        // ---- protestcancelstart ------------------------------------------------------------------------------------------
        static bool FprzListens(Situation child)
        {
            Delegate d = FprzGet(null, typeof(Sim), "sOnLotChangedDelegates") as Delegate;  // the event's own field
            if (d != null) foreach (Delegate x in d.GetInvocationList()) if (ReferenceEquals(x.Target, child)) return true;
            return false;
        }

        static void FprzProtestSetup(Dictionary<string, object> r)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.Service != null || s.SimDescription.AssignedRole != null
                    || s.IsSleeping || s.LotHome == null || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.Household == null || s.Household.IsServiceNpcHousehold || s.RoutingComponent.RoutingParent != null
                    || ImprovedProtestSituation.FindProtestByOrganizer(s) != null) continue;
                foreach (Lot l in LotManager.AllLots)
                    if (l != null && l.IsCommunityLot && l != s.LotCurrent && ImprovedProtestSituation.FindProtest(l) == null) { sFprzSim = s; sFprzLot = l; r["protest"] = "place and organiser found"; return; }
            }
            throw new McpException("setup: no NPC with a community lot elsewhere");
        }

        // SIMULATED, all in one command: EA starts the protest, its order leaves the queue before it can begin, then EA's own Run of that order is called
        // from here. EA refuses a walk that the Sim's own task did not ask for (RoutingComponent.DoRoute), so Run takes the way of a failed walk at once.
        static void FprzProtestTrigger()
        {
            Sim s = sFprzSim;
            if (s.HasBeenDestroyed || Simulator.CurrentTask == s.ObjectId) throw new McpException("setup: the NPC is gone, or this runs as his own task");
            sFprzProtest = ImprovedProtestSituation.Create(s, sFprzLot, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 5f), 0, ImprovedProtestSituationType.StandardProtest, ImprovedProtestCauses.WorldResourcesTooLow);
            if (sFprzProtest == null) throw new McpException("setup: EA made no protest");
            ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sFprzProtest, typeof(ImprovedProtestSituation).GetMethod("StartProtestCallback", kFprzAll)))();  // bind-ok: a plain method with a body; a fix hooks it, Invoke would refuse the target
            sFprzChild = sFprzProtest.Child;
            List<Sims3.Gameplay.Interactions.InteractionInstance> list = (List<Sims3.Gameplay.Interactions.InteractionInstance>)FprzGet(s.InteractionQueue, s.InteractionQueue.GetType(), "mInteractionList");
            Sims3.Gameplay.Interactions.InteractionInstance order = null;
            foreach (Sims3.Gameplay.Interactions.InteractionInstance i in list) if (i is ImprovedProtestSituation.StartImprovedProtest) order = i;
            if (order == null || sFprzChild == null) throw new McpException("setup: EA gave the NPC no order for the protest, or the protest no child");
            list.Remove(order);  // without EA's cancel: that would end the protest the right way
            sFprzCtl = FprzListens(sFprzChild);  // while the protest lives the child listens, in both arms
            float leadIn = Sims3.Gameplay.TuningValues.TraitTuning.ChanceForRouteLeadIn;
            Sim.RouteFailFrequency shows = s.PlayRouteFailFrequency;
            bool ran, had = s.HasExitReason(ExitReason.UserCanceled);
            try
            {
                // no animations: they would make this command wait
                Sims3.Gameplay.TuningValues.TraitTuning.ChanceForRouteLeadIn = 0f;
                s.PlayRouteFailFrequency = Sim.RouteFailFrequency.NeverPlayRouteFail;
                s.AddExitReason(ExitReason.UserCanceled);  // the walk was cancelled
                ran = ((FprzRunOrder)Delegate.CreateDelegate(typeof(FprzRunOrder), order, typeof(ImprovedProtestSituation.StartImprovedProtest).GetMethod("Run", kFprzAll, null, Type.EmptyTypes, null)))();  // bind-ok: a plain method with a body, our own fix hooks it
            }
            finally
            {
                Sims3.Gameplay.TuningValues.TraitTuning.ChanceForRouteLeadIn = leadIn;
                s.PlayRouteFailFrequency = shows;
                if (!had) s.RemoveExitReason(ExitReason.UserCanceled);
            }
            if (ran || ImprovedProtestSituation.FindProtestByOrganizer(s) != null) throw new McpException("setup: EA's order did not take the way of a failed walk (result " + ran + ")");
            sFprzProtest.FailedSetUpImprovedProtest(s, 0f);  // what the queue calls after an order that failed
            sFprzBug = FprzListens(sFprzChild);
            sFprzWhat = "SIMULATED, EA's order after a failed walk: the listener is left " + sFprzBug + ", the child still names its protest " + (sFprzChild.GenericParent != null);
        }

        static void FprzUndo()
        {
            if (sFprzPlace != null)
            {
                AlarmManager.Global.RemoveAlarm(sFprzOld); AlarmManager.Global.RemoveAlarm(sFprzNew);
                sFprzOld = sFprzNew = AlarmHandle.kInvalidHandle;
                ObjectSpawner.SetProtestBoosts(0f, 0);
            }
            if (sFprzProtest != null && Situation.sAllSituations.Contains(sFprzProtest)) sFprzProtest.Exit();
            if (sFprzChild != null && FprzListens(sFprzChild)) sFprzChild.Dispose();
            sFprzPlace = null; sFprzLot = null; sFprzProtest = null; sFprzChild = null; sFprzSim = null; sFprzBase = null; sFprzWhat = null; sFprzBug = sFprzCtl = false;
        }
    }
}

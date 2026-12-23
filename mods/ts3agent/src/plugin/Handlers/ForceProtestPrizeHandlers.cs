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
        const BindingFlags kFpzAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpzBase;
        static ObjectSpawner sFpzPlace;
        static ImprovedProtestSituation sFpzProtest;
        static Situation sFpzChild;
        static Sim sFpzSim;
        static string sFpzWhat;
        static bool sFpzBug, sFpzCtl;

        static void RegisterForceProtestPrize()
        {
            Dispatcher.Register("protestspawncount_force", delegate (Args a) { return FpzRun(a, "protestspawncount", 118581); });
            Dispatcher.Register("protestcancelstart_force", delegate (Args a) { return FpzRun(a, "protestcancelstart", 118584); });
        }

        static object FpzRun(Args a, string sw, int w)
        {
            RequireLive();
            string op = a.Str("op", "read");
            bool spawn = sw == "protestspawncount";
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FpzUndo(); r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup") { FpzUndo(); if (spawn) FpzPlaceSetup(r); else FpzProtestSetup(r); return r; }
            if (sFpzPlace == null && sFpzProtest == null) throw new McpException("setup: run op setup first");
            if (op == "trigger") { sFpzBase = (int[])c.Clone(); if (spawn) FpzPlaceTrigger(); else FpzProtestTrigger(); r["done"] = true; return r; }
            if (sFpzBase == null) throw new McpException("setup: run op trigger before read");
            if (!spawn)
            {
                bool left = FpzListens(sFpzChild);
                sFpzBug = left; sFpzWhat = "the listener is left " + left;
                if (ImprovedProtestSituation.FindProtestByOrganizer(sFpzSim) != null) { sFpzCtl = false; sFpzWhat += " (the protest is still there)"; }
            }
            int would = c[w] - sFpzBase[w], fix = c[w + 1] - sFpzBase[w + 1], err = c[w + 2] - sFpzBase[w + 2];
            string v = err > 0 || !sFpzCtl ? "NOBUG" : would > 0 && fix == 0 && sFpzBug ? "BROKEN" : fix > 0 && would == 0 && !sFpzBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFpzWhat + "; control " + (sFpzCtl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        static object FpzGet(object o, Type t, string f) { return t.GetField(f, kFpzAll).GetValue(o); }
        static int FpzHolds(ObjectSpawner s) { return ((ICollection)FpzGet(s, typeof(ObjectSpawner), "mObjectSet")).Count; }
        static bool FpzWaits(ObjectSpawner s, string alarm) { return (AlarmHandle)FpzGet(s, typeof(ObjectSpawner), alarm) != AlarmHandle.kInvalidHandle; }

        // ---- protestspawncount: a place that is full by EA's number ------------------------------------------------------
        static void FpzPlaceSetup(Dictionary<string, object> r)
        {
            foreach (ObjectSpawner s in Sims3.Gameplay.Queries.GetObjects<ObjectSpawner>())
            {
                if (s == null || !s.InWorld || s.LotCurrent == null || s.CountBoost != 0 || !(s is RockGemMetalSpawner || s is InsectSpawner) || s.TuningObjectSpawner == null) continue;
                int max = s.TuningObjectSpawner.MaxSpawnCapacity;
                if (max < 1 || max > 3 || FpzHolds(s) > max) continue;
                float was = s.PercentChanceBoost;
                s.PercentChanceBoost = 3f;
                for (int i = 0; i < 4 && FpzHolds(s) < max; i++) s.ForceAnUnscheduledSpawnAttempt();
                s.PercentChanceBoost = was;
                if (FpzHolds(s) != max) continue;
                sFpzPlace = s;
                r["place"] = s.GetType().Name + " holds " + max + " of " + max;
                return;
            }
            throw new McpException("setup: no gem, metal or insect place lets itself be filled");
        }

        static AlarmHandle sFpzOld;

        static int FpzEnds()
        {
            int n = 0;
            foreach (DictionaryEntry e in (IDictionary)FpzGet(AlarmManager.Global, typeof(AlarmManager), "mTimers"))
            {
                IList l = e.Value as IList;
                Delegate cb = l == null || l.Count == 0 || l[0] == null ? null : l[0].GetType().GetField("CallBack", kFpzAll).GetValue(l[0]) as Delegate;
                if (cb != null && cb.Method.Name == "SpawnerAlarmCallback") n++;
            }
            return n;
        }

        static void FpzPlaceTrigger()
        {
            ObjectSpawner s = sFpzPlace;
            int max = s.TuningObjectSpawner.MaxSpawnCapacity;
            // two wins: EA's two lines each (AffectSpawners), three days
            for (int i = 0; i < 2; i++)
            {
                ObjectSpawner.SetProtestBoosts(3f, 1);
                AlarmHandle h = AlarmManager.Global.AddAlarm(3f, TimeUnit.Days, ImprovedProtestSituation.ProtestOutcomeVictory.SpawnerAlarmCallback, "SpawnerAlarmCallback", AlarmType.AlwaysPersisted, null);
                if (i == 0) sFpzOld = h; else sFpzNew = h;
            }
            int ends = FpzEnds();
            // The place's own next step, as often as it has one: "a new object later" runs now. Never more than the prize.
            for (int i = 0; i < 3 && FpzWaits(s, "mSpawnNewObjectAlarm"); i++) typeof(ObjectSpawner).GetMethod("TriggerSpawn", kFpzAll).Invoke(s, null);
            int holds = FpzHolds(s);
            ObjectSpawner.SetProtestBoosts(0f, 0);
            bool rest = !FpzWaits(s, "mSpawnNewObjectAlarm") && FpzHolds(s) == holds && s.TuningObjectSpawner.MaxSpawnCapacity == max;
            sFpzCtl = rest && holds <= max + 1 && (holds > max) == (ends == 1);
            sFpzBug = holds == max && ends == 2;
            sFpzWhat = "holds " + holds + " of " + max + ", end alarms after a second win " + ends;
        }
        static AlarmHandle sFpzNew;

        // ---- protestcancelstart ------------------------------------------------------------------------------------------
        static bool FpzListens(Situation child)
        {
            Delegate d = FpzGet(null, typeof(Sim), "OnLotChangedEvent") as Delegate;
            if (d != null) foreach (Delegate x in d.GetInvocationList()) if (ReferenceEquals(x.Target, child)) return true;
            return false;
        }

        static void FpzProtestSetup(Dictionary<string, object> r)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.Service != null || s.SimDescription.AssignedRole != null
                    || s.IsSleeping || s.LotHome == null || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.Household == null || s.Household.IsServiceNpcHousehold) continue;
                Lot far = null;
                float best = 100f;  // metres: still walking when the trigger comes
                foreach (Lot l in LotManager.AllLots)
                    if (l != null && l.IsCommunityLot && l != s.LotCurrent && ImprovedProtestSituation.FindProtest(l) == null && (l.Position - s.Position).Length() > best) { far = l; best = (l.Position - s.Position).Length(); }
                if (far == null) continue;
                sFpzSim = s;
                sFpzProtest = ImprovedProtestSituation.Create(s, far, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 5f), 0, ImprovedProtestSituationType.StandardProtest, ImprovedProtestCauses.WorldResourcesTooLow);
                if (sFpzProtest == null) continue;
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sFpzProtest, typeof(ImprovedProtestSituation).GetMethod("StartProtestCallback", kFpzAll)))();  // bind-ok: a plain method with a body; a fix hooks it, Invoke would refuse the target
                sFpzChild = sFpzProtest.Child;
                r["protest"] = "started, " + (int)best + " m away";
                return;
            }
            throw new McpException("setup: no NPC with a community lot far away");
        }

        static void FpzProtestTrigger()
        {
            Sims3.Gameplay.Interactions.InteractionInstance now = sFpzSim.InteractionQueue.GetHeadInteraction();
            if (sFpzChild == null || sFpzProtest.Child != sFpzChild || !(now is ImprovedProtestSituation.StartImprovedProtest)) throw new McpException("setup: the NPC is not on the way to the protest (order " + (now == null ? "none" : now.GetType().Name) + ")");
            sFpzCtl = FpzListens(sFpzChild);  // while the protest lives the child listens, in both arms
            sFpzSim.AddExitReason(ExitReason.UserCanceled);  // the walk stops with this reason, as after the player's cancel
        }

        static void FpzUndo()
        {
            if (sFpzPlace != null)
            {
                AlarmManager.Global.RemoveAlarm(sFpzOld); AlarmManager.Global.RemoveAlarm(sFpzNew);
                sFpzOld = sFpzNew = AlarmHandle.kInvalidHandle;
                ObjectSpawner.SetProtestBoosts(0f, 0);
            }
            if (sFpzProtest != null && Situation.sAllSituations.Contains(sFpzProtest)) sFpzProtest.Exit();
            if (sFpzChild != null && FpzListens(sFpzChild)) sFpzChild.Dispose();
            sFpzPlace = null; sFpzProtest = null; sFpzChild = null; sFpzSim = null; sFpzBase = null; sFpzWhat = null; sFpzBug = sFpzCtl = false;
        }
    }
}

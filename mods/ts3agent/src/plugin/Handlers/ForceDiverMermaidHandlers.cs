using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Scuba;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/11101 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs. Only diveagain uses the
    // active Sim, because it is for Sims of the player; he stays where he is.
    public static partial class Handlers
    {
        static void RegisterForceDiverMermaid()
        {
            Dispatcher.Register("divetired_force", delegate (Args a) { return DmfqRun(a, 0); });
            Dispatcher.Register("diveagain_force", delegate (Args a) { return DmfqRun(a, 1); });
        }

        static readonly string[] kDmfqSwitch = { "divetired", "diveagain" };
        static readonly int[] kDmfqWould = { 98033, 98036 };
        const BindingFlags kDmfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sDmfqBase;
        static bool sDmfqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim DmfqPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T DmfqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sDmfqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sDmfqMade = new List<GameObject>();
        delegate void DmfqVoidFn();
        static object DmfqGet(object o, Type t, string f) { return t.GetField(f, kDmfqAll).GetValue(o); }
        static void DmfqSet(object o, Type t, string f, object v) { t.GetField(f, kDmfqAll).SetValue(o, v); }
        static Delegate DmfqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kDmfqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance DmfqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kDmfqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sDmfqSim;
        static Lot sDmfqLot;
        static bool sDmfqBug;
        static string sDmfqWhat;
        delegate bool DmfqTestFn(Sim a, Sim t, bool autonomous, ref GreyedOutTooltipCallback cb);

        static MethodInfo DmfqFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kDmfqAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        // The active Sim (diveagain is for Sims of the player only); his orders are cancelled.
        static void DmfqDiver(Args a)
        {
            Sim s = Util.ActiveSim();
            if (s == null) throw new McpException("no active Sim");
            sDmfqLot = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsDivingLot) { sDmfqLot = l; break; }
            if (sDmfqLot == null) throw new McpException("no dive lot in this world (Isla Paradiso needed)");
            if (!ScubaDiving.ScubaTest(s, sDmfqLot) || s.SimDescription.IsMummy)  // e.g. a child is active: another Sim of the household
                foreach (Sim o in new List<Sim>(Household.ActiveHousehold.Sims))
                    if (o != null && o != s && o.InWorld && ScubaDiving.ScubaTest(o, sDmfqLot) && !o.SimDescription.IsMummy)
                    {
                        Util.SelectGuard(o, a);
                        if (PlumbBob.SelectActor(o)) { s = o; break; }
                    }
            if (!ScubaDiving.ScubaTest(s, sDmfqLot) || s.SimDescription.IsMummy) throw new McpException("the active Sim cannot dive (teen or older, human, not pregnant, no mummy)");
            sDmfqSim = s;
            s.InteractionQueue.CancelAllInteractions();
        }

        // SIMULATED, one command: nobody goes to the dive lot or dives. For this call the active Sim has the dive lot as his lot and EA's
        // posture of a swimmer in the sea, and that lot asks for no diving level. The fix's own two steps are called: an ordered dive ended
        // by the air (the pause begins), then the end of the pause. EA's queue takes or refuses the next dive; the order is taken back.
        static void DmfqAgain()
        {
            Sim s = sDmfqSim;
            Type go = typeof(GameObject), sim = typeof(Sim);
            object lot = DmfqGet(s, go, "mLotCurrent"), floor = DmfqGet(s, go, "mLevel"), posture = DmfqGet(s, sim, "mPosture");
            int level = sDmfqLot.RequiredDivingLevel;
            bool skilled = s.SkillManager.GetElement(SkillNames.ScubaDiving) != null;
            List<InteractionInstance> before = new List<InteractionInstance>(s.InteractionQueue.InteractionList);
            foreach (InteractionInstance i in before) if (i != null && !i.Autonomous) throw new McpException("diveagain_force: the Sim still has an order (" + i.GetType().Name + ")");
            foreach (CommodityKind k in kShownMotives) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            if ((bool)DmfqFixes("DvmNeedsLow").Invoke(null, new object[] { s })) throw new McpException("diveagain_force: a need of the Sim is still low or he is tired");
            SwimmingInPool swim = null;
            try
            {
                if (!skilled) s.SkillManager.AddElement(SkillNames.ScubaDiving);
                DmfqSet(s, go, "mLotCurrent", sDmfqLot);
                swim = new SwimmingInPool(Ocean.Singleton, s);
                DmfqSet(s, sim, "mPosture", swim);
                // Level 0 of a dive lot is the sea floor (GameObject.IsOnDivingFloor): there EA refuses the order to dive. A swimmer is above it.
                DmfqSet(s, go, "mLevel", 1);
                if (level > 0) sDmfqLot.RequiredDivingLevel = 0;
                s.BuffManager.AddElement(BuffNames.Repressurizing, Origin.FromScubaDiving);
                if (!s.BuffManager.HasElement(BuffNames.Repressurizing)) throw new McpException("diveagain_force: the pause for breath did not begin");
                DmfqFixes("DvmBreathe").Invoke(null, new object[] { s, false });
                s.BuffManager.RemoveElement(BuffNames.Repressurizing);  // the pause is over
                // The fix hands the order to EA's queue, which asks this test. It refused in the first game run: then the stand-in is not good enough, and that says nothing about the fix.
                InteractionInstance ask = Sims3.Gameplay.Scuba.ScubaDive.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                InteractionInstanceParameters asked = ask.GetInteractionParameters();
                GreyedOutTooltipCallback why = null;
                InteractionTestResult answer = Sims3.Gameplay.Scuba.ScubaDive.Singleton.Test(ref asked, ref why);
                if (!InteractionDefinitionUtilities.IsPass(answer)) throw new McpException("setup: EA refuses the dive in the simulated state: " + answer + " (level " + s.Level + ", on the sea floor " + s.IsOnDivingFloor + ")");
                DmfqFixes("DvmLook").Invoke(null, null);
                bool again = s.InteractionQueue.HasInteractionOfType(Sims3.Gameplay.Scuba.ScubaDive.Singleton);
                sDmfqBug = !again;
                sDmfqWhat = "SIMULATED, after the pause for breath of an ordered dive: dives again " + again;
            }
            finally
            {
                foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList)) if (!before.Contains(i)) s.InteractionQueue.RemoveInteractionByRef(i);
                s.BuffManager.RemoveElement(BuffNames.Repressurizing);
                if (level > 0) sDmfqLot.RequiredDivingLevel = level;
                DmfqSet(s, sim, "mPosture", posture);
                try { if (swim != null) swim.OnExitPosture(); } catch (Exception) { }  // its wake, alarm and place in the sea's use list
                DmfqSet(s, go, "mLevel", floor);
                DmfqSet(s, go, "mLotCurrent", lot);
                if (!skilled) s.SkillManager.RemoveElement(SkillNames.ScubaDiving);
            }
        }

        static object DmfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kDmfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { DmfqUndo(); sDmfqSet = true; DmfqSetup(a, part, r); return r; }
            if (op == "undo") { r["undone"] = sDmfqSet; DmfqUndo(); return r; }
            if (!sDmfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 98038) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sDmfqBase = (int[])c.Clone(); DmfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sDmfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kDmfqWould[part];
            int would = c[ws] - sDmfqBase[ws], fixd = c[ws + 1] - sDmfqBase[ws + 1], err = c[ws + 2] - sDmfqBase[ws + 2];
            bool bug;
            string detail = DmfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void DmfqSetup(Args a, int part, Dictionary<string, object> r)
        {
            string sw = kDmfqSwitch[part];
            switch (sw)
            {
                case "divetired":
                {
                    sDmfqSim = DmfqPick();
                    break;
                }
                case "diveagain":
                {
                    DmfqDiver(a);
                    break;
                }
            }
        }

        static void DmfqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kDmfqSwitch[part];
            switch (sw)
            {
                case "divetired":
                {
                    Sim s = sDmfqSim;
                    s.BuffManager.RemoveElement(BuffNames.Exhausted);
                    s.BuffManager.AddElement(BuffNames.Exhausted, Origin.None);
                    if (!s.BuffManager.HasElement(BuffNames.Exhausted)) throw new McpException("divetired_force: the Sim did not get tired");
                    Type t = typeof(Sims3.Gameplay.Scuba.ScubaDive).GetNestedType("Definition", kDmfqAll);
                    GreyedOutTooltipCallback why = null;
                    DmfqTestFn test = (DmfqTestFn)Delegate.CreateDelegate(typeof(DmfqTestFn), Sims3.Gameplay.Scuba.ScubaDive.Singleton, t.GetMethod("Test", kDmfqAll, null, new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null));  // bind-ok: EA's concrete method
                    bool own = test(s, s, true, ref why), order = test(s, s, false, ref why);
                    s.BuffManager.RemoveElement(BuffNames.Exhausted);
                    sDmfqBug = own || !order;
                    sDmfqWhat = "an exhausted Sim: may dive of his own free will " + own + ", on an order " + order;
                    break;
                }
                case "diveagain":
                {
                    DmfqAgain();
                    break;
                }
            }
        }

        static string DmfqRead(int part, out bool bug)
        {
            bug = sDmfqBug;
            return sDmfqWhat;
        }

        static void DmfqUndo()
        {
            if (sDmfqSim != null && !sDmfqSim.HasBeenDestroyed)
            {
                sDmfqSim.InteractionQueue.CancelAllInteractions();
            }
            foreach (GameObject g in sDmfqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sDmfqMade.Clear();
            sDmfqSim = null; sDmfqWhat = null; sDmfqLot = null; sDmfqBug = false;
            sDmfqSet = false; sDmfqBase = null;
        }
    }
}

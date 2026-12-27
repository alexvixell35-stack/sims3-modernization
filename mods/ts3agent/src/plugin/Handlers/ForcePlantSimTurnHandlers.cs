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
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Gardening;

namespace Ts3Agent
{
    // Forced repros for docs/7102 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   plantwoohoonull_force: an NPC PlantSim and an NPC human; trigger calls EA's Pregnancy.Start. BROKEN = "pregnant", and nobody is.
    //   poisonkissturn_force:  an NPC made a vampire; trigger ends EA's Poisoned moodlet with the chance at 1. BROKEN = it starts to turn.
    //   occultcanbecome_force: an NPC PlantSim; trigger asks EA's four CanBecome tests. BROKEN = one says yes.
    //   planthaircolor_force:  an NPC PlantSim; trigger restores the occult, as a trip does. BROKEN = another green.
    //   plantoutfitwait_force: an NPC with another outfit change still open; trigger turns it in a task. BROKEN = it still waits when read.
    //   plantsprinkler_force:  an NPC PlantSim; trigger runs EA's start of playing in the sprinkler. BROKEN = no water.
    // undo cures the NPC and removes the fruit.
    public static partial class Handlers
    {
        static void RegisterForcePlantSimTurn()
        {
            Dispatcher.Register("plantwoohoonull_force", delegate (Args a) { return PtfqRun(a, 0); });
            Dispatcher.Register("poisonkissturn_force", delegate (Args a) { return PtfqRun(a, 1); });
            Dispatcher.Register("occultcanbecome_force", delegate (Args a) { return PtfqRun(a, 2); });
            Dispatcher.Register("planthaircolor_force", delegate (Args a) { return PtfqRun(a, 3); });
            Dispatcher.Register("plantoutfitwait_force", delegate (Args a) { return PtfqRun(a, 4); });
            Dispatcher.Register("plantsprinkler_force", delegate (Args a) { return PtfqRun(a, 5); });
        }

        static readonly string[] kPtfqSwitch = { "plantwoohoonull", "poisonkissturn", "occultcanbecome", "planthaircolor", "plantoutfitwait", "plantsprinkler" };
        static readonly int[] kPtfqWould = { 60040, 60043, 60046, 60049, 60052, 60055 };
        const BindingFlags kPtfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sPtfqBase;
        static bool sPtfqSet;
        // An adult human NPC on a lot, without an occult; made a PlantSim for the test (no outfit is changed).
        static Sim PtfqPick(bool plant, Dictionary<string, object> r, Sim not, bool man = false)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && (!man || s.IsMale) && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsAlien && s.Service == null && s.SimDescription.AssignedRole == null
                    && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsOutfitPending() && !s.IsSleeping
                    && s.Household != null && !s.DoesSimHaveTransformationBuff() && s.SimDescription.DeathStyle == SimDescription.DeathType.None)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (plant && !s.OccultManager.AddOccultType(OccultTypes.PlantSim, false, false, false)) continue;
                    r["sim" + (not == null ? "" : "2")] = s.FullName;
                    return s;
                }
            throw new McpException("no adult NPC without an occult on a lot (or University Life is not installed)");
        }

        static void PtfqDrop(Sim s)
        {
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            if (!s.OccultManager.HasOccultType(OccultTypes.PlantSim)) return;
            try { s.OccultManager.RemoveOccultType(OccultTypes.PlantSim); }
            catch (NullReferenceException) { }  // EA's removal needs outfit data that a PlantSim made without an outfit change can lack; the Sim stays a PlantSim
        }

        delegate void PtfqVoid();
        static Sim sPtfqSim, sPtfqOther;
        static OccultPlantSim sPtfqOccult;
        static bool sPtfqBug, sPtfqDone;
        static string sPtfqText, sPtfqError;
        static float sPtfqChance = -1f;
        static readonly FieldInfo sPtfqReady = typeof(OccultPlantSim).GetField("mOutfitIsReady", BindingFlags.Instance | BindingFlags.NonPublic);

        static List<ForbiddenFruit> PtfqFruit()
        {
            List<ForbiddenFruit> all = new List<ForbiddenFruit>();
            foreach (Sim s in new Sim[] { sPtfqSim, sPtfqOther }) if (s != null && !s.HasBeenDestroyed && s.Inventory != null) foreach (ForbiddenFruit f in s.Inventory.FindAll<ForbiddenFruit>(false)) all.Add(f);
            return all;
        }

        static void PtfqStale() { }

        static void PtfqTurn()
        {
            try { sPtfqSim.OccultManager.AddOccultType(OccultTypes.PlantSim, true, false, false, sPtfqOccult); }
            catch (Exception e) { sPtfqError = e.GetType().Name + ": " + e.Message; }
            sPtfqDone = true;
        }

        // An order of the Sim itself: EA's outfit change and idle work only in the Sim's own task.
        [DoesntRequireTuning]
        class PtfqDo : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            class Definition : InteractionDefinition<Sim, Sim, PtfqDo>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "ts3agent: plantsprinkler test"; }
            }
            internal static readonly InteractionDefinition Singleton = new Definition();
            protected override bool Run() { PtfqPlay(); return true; }
        }

        static void PtfqPlay()
        {
            try
            {
                Type pt = typeof(Sprinkler).GetNestedType("PlayWithSprinkler", BindingFlags.Public | BindingFlags.NonPublic);
                InteractionDefinition def = (InteractionDefinition)pt.GetField("Singleton", kPtfqAll).GetValue(null);
                Sprinkler[] all = Sims3.Gameplay.Queries.GetObjects<Sprinkler>();
                InteractionInstance i = def.CreateInstance(all.Length > 0 ? all[0] : new Sprinkler(), sPtfqSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                ((PtfqVoid)Delegate.CreateDelegate(typeof(PtfqVoid), i, pt.GetMethod("StartPlaying", kPtfqAll)))();  // bind-ok: EA's concrete method
                float water = 0f;
                foreach (MotiveDelta m in i.MotiveDeltas) if (m.Motive == CommodityKind.Hygiene) water += m.ChangePerHour;
                ((PtfqVoid)Delegate.CreateDelegate(typeof(PtfqVoid), i, pt.GetMethod("FinishPlaying", kPtfqAll)))();  // bind-ok: EA's concrete method
                sPtfqBug = water <= 0f;
                sPtfqText = "PlantSim in the sprinkler, water an hour " + water;
            }
            catch (Exception e) { sPtfqError = e.GetType().Name + ": " + e.Message; }
            sPtfqDone = true;
        }

        static object PtfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kPtfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { PtfqUndo(); sPtfqSet = true; PtfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sPtfqSet; PtfqUndo(); return r; }
            if (!sPtfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 60057) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sPtfqBase = (int[])c.Clone(); PtfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sPtfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kPtfqWould[part];
            int would = c[ws] - sPtfqBase[ws], fixd = c[ws + 1] - sPtfqBase[ws + 1], err = c[ws + 2] - sPtfqBase[ws + 2];
            bool bug;
            string detail = PtfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void PtfqSetup(int part, Dictionary<string, object> r)
        {
            sPtfqSim = PtfqPick(part == 0 || part == 2 || part == 3 || part == 5, r, null, part == 0);
            if (part == 0)
            {
                // EA gives the fruit to the woman, and an NPC's pocket drops it at once: the woman is a household Sim, the PlantSim a man
                sPtfqOther = null;
                foreach (Sim s in Household.ActiveHousehold.Sims) if (sPtfqOther == null && s.IsHuman && s.IsFemale && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsPlantSim) sPtfqOther = s;
                if (sPtfqOther == null) throw new McpException("plantwoohoonull_force: no woman in the active household");
                r["sim2"] = sPtfqOther.FullName;
                if (PtfqFruit().Count > 0) throw new McpException("plantwoohoonull_force: an NPC already carries a forbidden fruit");
            }
            if (part == 1 && !sPtfqSim.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false)) throw new McpException("poisonkissturn_force: could not make the NPC a vampire");
            if (part == 4)
            {
                FieldInfo f = typeof(CASUtils).GetField("sClothingSwapDelegates", kPtfqAll);
                if (f == null || sPtfqReady == null) throw new McpException("plantoutfitwait_force: CASUtils.sClothingSwapDelegates or OccultPlantSim.mOutfitIsReady not found");
                ((Dictionary<ulong, CASUtils.SwapReadyCallback>)f.GetValue(null))[sPtfqSim.ObjectId.Value] = PtfqStale;  // an outfit change that is still open
                sPtfqOccult = new OccultPlantSim();
            }
        }

        static void PtfqTrigger(int part, Dictionary<string, object> r)
        {
            SimDescription d = sPtfqSim.SimDescription;
            if (part == 0)
            {
                bool yes = Pregnancy.Start(sPtfqSim, sPtfqOther);
                sPtfqBug = yes && d.Pregnancy == null && sPtfqOther.SimDescription.Pregnancy == null;
                sPtfqText = "Pregnancy.Start said " + yes + ", Sims with a pregnancy " + ((d.Pregnancy != null ? 1 : 0) + (sPtfqOther.SimDescription.Pregnancy != null ? 1 : 0)) + ", forbidden fruit " + PtfqFruit().Count;
                if (PtfqFruit().Count != 1) throw new McpException("plantwoohoonull_force: EA gave no fruit");
            }
            else if (part == 1)
            {
                BuffInstance b;
                if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.Poisoned, out b)) throw new McpException("poisonkissturn_force: no Poisoned moodlet in this game");
                sPtfqChance = BuffPoisoned.kChanceToTurnPlantSim;
                BuffPoisoned.kChanceToTurnPlantSim = 1f;
                b.mBuff.OnTimeout(sPtfqSim.BuffManager, b, Buff.OnTimeoutReasons.kBuffTimedOut);
                BuffPoisoned.kChanceToTurnPlantSim = sPtfqChance; sPtfqChance = -1f;
                sPtfqBug = sPtfqSim.InteractionQueue.HasInteractionOfType((InteractionDefinition)Sim.BecomePlantSim.Singleton);
                sPtfqText = "poisoned vampire starts to turn into a PlantSim " + sPtfqBug;
            }
            else if (part == 2)
            {
                int yes = (OccultWerewolf.CanBecomeWerewolf(d, true) ? 1 : 0) + (OccultWitch.CanBecomeWitch(d, true) ? 1 : 0) + (OccultFairy.CanBecomeFairy(d, true) ? 1 : 0) + (OccultVampire.CanBecomeVampire(d, true) ? 1 : 0);
                sPtfqBug = yes > 0;
                sPtfqText = "of EA's four tests, yes for a PlantSim " + yes;
            }
            else if (part == 3)
            {
                uint had = d.HairColors[0].ActiveColor.ARGB, now = had;
                // EA rolls one of 121 greens: up to three restores if one gives the same
                for (int i = 0; i < 3 && now == had; i++) { sPtfqSim.OccultManager.AddOccultType(OccultTypes.PlantSim, false, false, true); now = d.HairColors[0].ActiveColor.ARGB; }
                sPtfqBug = now != had;
                sPtfqText = "hair colour " + had.ToString("X8") + ", after a restore " + now.ToString("X8");
            }
            else if (part == 4) Simulator.AddObject(new OneShotFunctionTask(PtfqTurn));
            else if (!sPtfqSim.InteractionQueue.Add(PtfqDo.Singleton.CreateInstance(sPtfqSim, sPtfqSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("plantsprinkler_force: the queue refused the test order");
        }

        static string PtfqRead(int part, out bool bug)
        {
            if (sPtfqError != null) throw new McpException("the test action failed: " + sPtfqError);
            if (part == 4) { bug = !sPtfqDone; return "two hours after the turn began it still waits for the outfit " + bug; }
            if (part == 5 && !sPtfqDone) throw new McpException("plantsprinkler_force: still playing");
            bug = sPtfqBug;
            return sPtfqText;
        }

        static void PtfqUndo()
        {
            if (sPtfqChance >= 0f) { BuffPoisoned.kChanceToTurnPlantSim = sPtfqChance; sPtfqChance = -1f; }
            foreach (ForbiddenFruit f in PtfqFruit()) f.Destroy();
            if (sPtfqOccult != null && !sPtfqDone) sPtfqReady.SetValue(sPtfqOccult, true);  // ends EA's wait; the NPC stays a PlantSim
            else PtfqDrop(sPtfqSim);
            if (sPtfqSim != null && !sPtfqSim.HasBeenDestroyed)
            {
                if (sPtfqSim.OccultManager.HasOccultType(OccultTypes.Vampire)) sPtfqSim.OccultManager.RemoveOccultType(OccultTypes.Vampire);
                if (sPtfqOccult == null) sPtfqSim.InteractionQueue.CancelAllInteractions();
            }
            sPtfqSim = null; sPtfqOther = null; sPtfqOccult = null; sPtfqBug = false; sPtfqDone = false; sPtfqText = null; sPtfqError = null;
            sPtfqSet = false; sPtfqBase = null;
        }
    }
}

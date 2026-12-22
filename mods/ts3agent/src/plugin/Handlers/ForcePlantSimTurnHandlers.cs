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
            Dispatcher.Register("plantwoohoonull_force", delegate (Args a) { return PtfRun(a, 0); });
            Dispatcher.Register("poisonkissturn_force", delegate (Args a) { return PtfRun(a, 1); });
            Dispatcher.Register("occultcanbecome_force", delegate (Args a) { return PtfRun(a, 2); });
            Dispatcher.Register("planthaircolor_force", delegate (Args a) { return PtfRun(a, 3); });
            Dispatcher.Register("plantoutfitwait_force", delegate (Args a) { return PtfRun(a, 4); });
            Dispatcher.Register("plantsprinkler_force", delegate (Args a) { return PtfRun(a, 5); });
        }

        static readonly string[] kPtfSwitch = { "plantwoohoonull", "poisonkissturn", "occultcanbecome", "planthaircolor", "plantoutfitwait", "plantsprinkler" };
        static readonly int[] kPtfWould = { 60040, 60043, 60046, 60049, 60052, 60055 };
        const BindingFlags kPtfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sPtfBase;
        static bool sPtfSet;
        // An adult human NPC on a lot, without an occult; made a PlantSim for the test (no outfit is changed).
        static Sim PtfPick(bool plant, Dictionary<string, object> r, Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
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

        static void PtfDrop(Sim s)
        {
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            if (s.OccultManager.HasOccultType(OccultTypes.PlantSim)) s.OccultManager.RemoveOccultType(OccultTypes.PlantSim);
        }

        delegate void PtfVoid();
        static Sim sPtfSim, sPtfOther;
        static OccultPlantSim sPtfOccult;
        static bool sPtfBug, sPtfDone;
        static string sPtfText, sPtfError;
        static float sPtfChance = -1f;
        static readonly FieldInfo sPtfReady = typeof(OccultPlantSim).GetField("mOutfitIsReady", BindingFlags.Instance | BindingFlags.NonPublic);

        static List<ForbiddenFruit> PtfFruit()
        {
            List<ForbiddenFruit> all = new List<ForbiddenFruit>();
            foreach (Sim s in new Sim[] { sPtfSim, sPtfOther }) if (s != null && !s.HasBeenDestroyed && s.Inventory != null) foreach (ForbiddenFruit f in s.Inventory.FindAll<ForbiddenFruit>(false)) all.Add(f);
            return all;
        }

        static void PtfStale() { }

        static void PtfTurn()
        {
            try { sPtfSim.OccultManager.AddOccultType(OccultTypes.PlantSim, true, false, false, sPtfOccult); }
            catch (Exception e) { sPtfError = e.GetType().Name + ": " + e.Message; }
            sPtfDone = true;
        }

        static void PtfPlay()
        {
            try
            {
                Type pt = typeof(Sprinkler).GetNestedType("PlayWithSprinkler", BindingFlags.Public | BindingFlags.NonPublic);
                InteractionDefinition def = (InteractionDefinition)pt.GetField("Singleton", kPtfAll).GetValue(null);
                Sprinkler[] all = Sims3.Gameplay.Queries.GetObjects<Sprinkler>();
                InteractionInstance i = def.CreateInstance(all.Length > 0 ? all[0] : new Sprinkler(), sPtfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                ((PtfVoid)Delegate.CreateDelegate(typeof(PtfVoid), i, pt.GetMethod("StartPlaying", kPtfAll)))();  // bind-ok: EA's concrete method
                float water = 0f;
                foreach (MotiveDelta m in i.MotiveDeltas) if (m.Motive == CommodityKind.Hygiene) water += m.ChangePerHour;
                ((PtfVoid)Delegate.CreateDelegate(typeof(PtfVoid), i, pt.GetMethod("FinishPlaying", kPtfAll)))();  // bind-ok: EA's concrete method
                sPtfBug = water <= 0f;
                sPtfText = "PlantSim in the sprinkler, water an hour " + water;
            }
            catch (Exception e) { sPtfError = e.GetType().Name + ": " + e.Message; }
            sPtfDone = true;
        }

        static object PtfRun(Args a, int part)
        {
            RequireLive();
            string sw = kPtfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { PtfUndo(); sPtfSet = true; PtfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sPtfSet; PtfUndo(); return r; }
            if (!sPtfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 60057) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sPtfBase = (int[])c.Clone(); PtfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sPtfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kPtfWould[part];
            int would = c[ws] - sPtfBase[ws], fixd = c[ws + 1] - sPtfBase[ws + 1], err = c[ws + 2] - sPtfBase[ws + 2];
            bool bug;
            string detail = PtfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void PtfSetup(int part, Dictionary<string, object> r)
        {
            sPtfSim = PtfPick(part == 0 || part == 2 || part == 3 || part == 5, r, null);
            if (part == 0)
            {
                sPtfOther = PtfPick(false, r, sPtfSim);
                if (PtfFruit().Count > 0) throw new McpException("plantwoohoonull_force: an NPC already carries a forbidden fruit");
            }
            if (part == 1 && !sPtfSim.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false)) throw new McpException("poisonkissturn_force: could not make the NPC a vampire");
            if (part == 4)
            {
                FieldInfo f = typeof(CASUtils).GetField("sClothingSwapDelegates", kPtfAll);
                if (f == null || sPtfReady == null) throw new McpException("plantoutfitwait_force: CASUtils.sClothingSwapDelegates or OccultPlantSim.mOutfitIsReady not found");
                ((Dictionary<ulong, CASUtils.SwapReadyCallback>)f.GetValue(null))[sPtfSim.ObjectId.Value] = PtfStale;  // an outfit change that is still open
                sPtfOccult = new OccultPlantSim();
            }
        }

        static void PtfTrigger(int part, Dictionary<string, object> r)
        {
            SimDescription d = sPtfSim.SimDescription;
            if (part == 0)
            {
                bool yes = Pregnancy.Start(sPtfSim, sPtfOther);
                sPtfBug = yes && d.Pregnancy == null && sPtfOther.SimDescription.Pregnancy == null;
                sPtfText = "Pregnancy.Start said " + yes + ", Sims with a pregnancy " + ((d.Pregnancy != null ? 1 : 0) + (sPtfOther.SimDescription.Pregnancy != null ? 1 : 0)) + ", forbidden fruit " + PtfFruit().Count;
                if (PtfFruit().Count != 1) throw new McpException("plantwoohoonull_force: EA gave no fruit");
            }
            else if (part == 1)
            {
                BuffInstance b;
                if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.Poisoned, out b)) throw new McpException("poisonkissturn_force: no Poisoned moodlet in this game");
                sPtfChance = BuffPoisoned.kChanceToTurnPlantSim;
                BuffPoisoned.kChanceToTurnPlantSim = 1f;
                b.mBuff.OnTimeout(sPtfSim.BuffManager, b, Buff.OnTimeoutReasons.kBuffTimedOut);
                BuffPoisoned.kChanceToTurnPlantSim = sPtfChance; sPtfChance = -1f;
                sPtfBug = sPtfSim.InteractionQueue.HasInteractionOfType((InteractionDefinition)Sim.BecomePlantSim.Singleton);
                sPtfText = "poisoned vampire starts to turn into a PlantSim " + sPtfBug;
            }
            else if (part == 2)
            {
                int yes = (OccultWerewolf.CanBecomeWerewolf(d, true) ? 1 : 0) + (OccultWitch.CanBecomeWitch(d, true) ? 1 : 0) + (OccultFairy.CanBecomeFairy(d, true) ? 1 : 0) + (OccultVampire.CanBecomeVampire(d, true) ? 1 : 0);
                sPtfBug = yes > 0;
                sPtfText = "of EA's four tests, yes for a PlantSim " + yes;
            }
            else if (part == 3)
            {
                uint had = d.HairColors[0].ActiveColor.ARGB, now = had;
                // EA rolls one of 121 greens: up to three restores if one gives the same
                for (int i = 0; i < 3 && now == had; i++) { sPtfSim.OccultManager.AddOccultType(OccultTypes.PlantSim, false, false, true); now = d.HairColors[0].ActiveColor.ARGB; }
                sPtfBug = now != had;
                sPtfText = "hair colour " + had.ToString("X8") + ", after a restore " + now.ToString("X8");
            }
            else Simulator.AddObject(new OneShotFunctionTask(part == 4 ? new Function(PtfTurn) : new Function(PtfPlay)));
        }

        static string PtfRead(int part, out bool bug)
        {
            if (sPtfError != null) throw new McpException("the test action failed: " + sPtfError);
            if (part == 4) { bug = !sPtfDone; return "two hours after the turn began it still waits for the outfit " + bug; }
            if (part == 5 && !sPtfDone) throw new McpException("plantsprinkler_force: still playing");
            bug = sPtfBug;
            return sPtfText;
        }

        static void PtfUndo()
        {
            if (sPtfChance >= 0f) { BuffPoisoned.kChanceToTurnPlantSim = sPtfChance; sPtfChance = -1f; }
            foreach (ForbiddenFruit f in PtfFruit()) f.Destroy();
            if (sPtfOccult != null && !sPtfDone) sPtfReady.SetValue(sPtfOccult, true);  // ends EA's wait; the NPC stays a PlantSim
            else PtfDrop(sPtfSim);
            if (sPtfSim != null && !sPtfSim.HasBeenDestroyed)
            {
                if (sPtfSim.OccultManager.HasOccultType(OccultTypes.Vampire)) sPtfSim.OccultManager.RemoveOccultType(OccultTypes.Vampire);
                if (sPtfOccult == null) sPtfSim.InteractionQueue.CancelAllInteractions();
            }
            sPtfSim = null; sPtfOther = null; sPtfOccult = null; sPtfBug = false; sPtfDone = false; sPtfText = null; sPtfError = null;
            sPtfSet = false; sPtfBase = null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // robotrepairshock_force (repro robotrepairshock-force, docs/5502): a robot's Repair on a broken computer fails, and EA's
    // Computer.RepairComputer singes it (Singed outfit, SingedElectricity) where every other object gives Energized.
    //   {op: "setup"}   a robot Sim not in the active household (if none, EA's OccultRobot.MakeRobot + Genetics.
    //                   InstantiateRobotAndGrantPhone into a new household, as the game's makeRobot cheat does) and a computer;
    //                   EA's Repairable.BreakObject breaks it; for this test only, its repair tuning's electrocution chance is
    //                   set to 100 (restored by "undo") so StartRepair fails; Energized and SingedElectricity removed.
    //   {op: "trigger"} queues EA's Computer.RepairComputer for the robot on that computer (the real Run; the queue waits).
    //   {op: "read"}    line "robotrepairshock force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = singed (would up, SingedElectricity); FIXED = Energized, not singed (fixed up).
    //   {op: "undo"}    restores the tuning, EA's ForceRepaired on the computer, buffs removed, queue cancelled.
    public static partial class Handlers
    {
        static void RegisterForceRobotRepairShock() { Dispatcher.Register("robotrepairshock_force", ForceRobotRepairShock); }

        const int kRrfWould = 46630, kRrfFixed = 46631, kRrfErr = 46632;
        static readonly FieldInfo sRrfTuning = typeof(RepairableComponent).GetField("mTuning", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static Sim sRrfBot;
        static Computer sRrfPc;
        static RepairableComponent.Tuning sRrfTun;
        static int sRrfMin = -1, sRrfMax = -1;
        static bool sRrfMade;
        static int[] sRrfBase;

        static int[] RrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRrfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static string sRrfChip;
        // EA's BuffManager refuses a moodlet for a Plumbot that has none of the chips the moodlet names.
        static string RrfChip(BuffNames b)
        {
            BuffInstance i;
            FieldInfo all = typeof(Sims3.Gameplay.Utilities.GenericManager<BuffNames, BuffInstance, BuffInstance>).GetField("sDictionary", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (!((Dictionary<ulong, BuffInstance>)all.GetValue(null)).TryGetValue((ulong)b, out i) || i == null) return b + ": unknown";
            List<TraitNames> need = i.mBuff.NeededTraitList;
            if (need == null || need.Count == 0) return b + ": no chip";
            foreach (TraitNames n in need) if (sRrfBot.TraitManager.HasElement(n)) return b + ": has " + n;
            return b + ": " + need[0] + " given " + sRrfBot.TraitManager.AddHiddenElement(need[0]);
        }

        static string RrfTest(InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback c = null;
            return i.InteractionDefinition.Test(ref p, ref c).ToString();
        }

        static Sim sRrfOwn;

        static Dictionary<string, object> RrfSetup()
        {
            RrfUndo();
            foreach (Computer pc in Sims3.Gameplay.Queries.GetObjects<Computer>())
                if (pc != null && !pc.HasBeenDestroyed && pc.InWorld && pc.Repairable != null && pc.LotCurrent != null && !pc.LotCurrent.IsWorldLot
                    && !(pc is HoloComputer) && !pc.InUse && pc.LotCurrent.Household != Household.ActiveHousehold && pc.IsComputerUsable(Sim.ActiveActor, false, false, false)) { sRrfPc = pc; break; }  // EA's repair wants a chair at it
            if (sRrfPc == null) throw new McpException("robotrepairshock_force: no computer on a lot");
            if (sRrfOwn != null && !sRrfOwn.HasBeenDestroyed && sRrfOwn.InWorld) { sRrfBot = sRrfOwn; sRrfMade = true; }  // the robot of the first arm
            else foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsRobot && !s.IsSelectable
                    && (s.Household == null || s.Household != Household.ActiveHousehold)) { sRrfBot = s; break; }
            if (sRrfBot == null)
            {
                SimDescription d = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, RobotForms.Humanoid);
                if (d == null) throw new McpException("robotrepairshock_force: no robot Sim and OccultRobot.MakeRobot failed (Into the Future missing?)");
                Household h = Household.Create();
                h.SetName("ts3agent robot repro");
                h.Add(d);
                sRrfBot = Genetics.InstantiateRobotAndGrantPhone(d, sRrfPc.Position);
                if (sRrfBot == null) throw new McpException("robotrepairshock_force: robot not instantiated");
                sRrfMade = true; sRrfOwn = sRrfBot;
            }
            else sRrfBot.SetPosition(sRrfPc.Position);
            sRrfBot.InteractionQueue.CancelAllInteractions();
            sRrfBot.BuffManager.RemoveElement(BuffNames.Energized);
            sRrfBot.BuffManager.RemoveElement(BuffNames.SingedElectricity);
            sRrfChip = RrfChip(BuffNames.Energized) + ", " + RrfChip(BuffNames.SingedElectricity);
            if (!sRrfPc.Repairable.Broken) sRrfPc.Repairable.BreakObject(sRrfBot, false);
            sRrfTun = sRrfTuning != null ? sRrfTuning.GetValue(sRrfPc.Repairable) as RepairableComponent.Tuning : null;
            if (sRrfTun == null) throw new McpException("robotrepairshock_force: RepairableComponent.mTuning not found");
            sRrfMin = sRrfTun.MinChanceOfElectrocution; sRrfMax = sRrfTun.MaxChanceOfElectrocution;
            sRrfTun.MinChanceOfElectrocution = 100; sRrfTun.MaxChanceOfElectrocution = 100;
            Dictionary<string, object> r = Util.Obj();
            r["robot"] = sRrfBot.FullName; r["made"] = sRrfMade; r["computer"] = sRrfPc.GetType().Name; r["broken"] = sRrfPc.Repairable.Broken;
            return r;
        }

        static object ForceRobotRepairShock(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup") return RrfSetup();
            if (op == "undo") { bool had = sRrfBot != null; RrfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sRrfBot == null || sRrfPc == null) throw new McpException("robotrepairshock_force: run op setup first");
            if (op == "trigger")
            {
                if (sRrfBot.HasBeenDestroyed || sRrfBot.InteractionQueue == null || sRrfBot.TraitManager == null || sRrfBot.LotCurrent == null)
                {
                    RrfSetup();
                    throw new McpException("robotrepairshock_force: the robot was taken away, another one is not ready yet");
                }
                sRrfBase = (int[])RrfCounters().Clone();
                InteractionInstance ii = Computer.RepairComputer.Singleton.CreateInstance(sRrfPc, sRrfBot, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                // EA's tuning asks a robot for the trait of a repair chip
                List<TraitNames> need = ii.InteractionObjectPair.Tuning == null ? null : ii.InteractionObjectPair.Tuning.Availability.RequiredTraits;
                if (need != null) foreach (TraitNames n in need) if (Sims3.Gameplay.Socializing.ActionData.IsBotSpecificTrait(n) && !sRrfBot.TraitManager.HasElement(n)) sRrfBot.TraitManager.AddHiddenElement(n);
                bool added = sRrfBot.InteractionQueue.Add(ii);
                Dictionary<string, object> t = Util.Obj();
                t["queued"] = added; t["test"] = RrfTest(ii); t["broken"] = sRrfPc.Repairable.Broken; t["serviceable"] = sRrfPc.IsServiceableBySim(sRrfBot); t["usable"] = sRrfPc.IsComputerUsable(sRrfBot, false, false, false);
                return t;
            }
            if (op != "read") throw new McpException("robotrepairshock_force: op setup|trigger|read|undo");
            if (sRrfBase == null) throw new McpException("robotrepairshock_force: run op trigger before read");
            int[] c = RrfCounters();
            int would = c[kRrfWould] - sRrfBase[kRrfWould], fixd = c[kRrfFixed] - sRrfBase[kRrfFixed], err = c[kRrfErr] - sRrfBase[kRrfErr];
            bool singed = sRrfBot.BuffManager.HasElement(BuffNames.SingedElectricity), energized = sRrfBot.BuffManager.HasElement(BuffNames.Energized);
            bool? on = ModOn("robotrepairshock");
            if (would + fixd + err == 0 && sRrfBot.InteractionQueue.Count > 0) throw new McpException("robotrepairshock_force: the repair has not failed yet");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && !energized ? "BROKEN" : fixd > 0 && would == 0 && energized && !singed ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "robotrepairshock force (switch " + (on == true ? "on" : "off") + "): " + sRrfBot.FullName + (sRrfMade ? " (made)" : "") + " repairing "
                + sRrfPc.GetType().Name + " (moodlet chips: " + sRrfChip + "), singed " + singed + ", energized " + energized + "; would " + would + ", energized instead " + fixd + ", errors " + err
                + "; verdict: " + verdict;
            res["would_46630"] = would; res["fixed_46631"] = fixd; res["errors_46632"] = err;
            return res;
        }

        static void RrfUndo()
        {
            if (sRrfTun != null && sRrfMin >= 0) { sRrfTun.MinChanceOfElectrocution = sRrfMin; sRrfTun.MaxChanceOfElectrocution = sRrfMax; }
            if (sRrfPc != null && !sRrfPc.HasBeenDestroyed && sRrfPc.Repairable != null && sRrfPc.Repairable.Broken) sRrfPc.Repairable.ForceRepaired(sRrfBot);
            if (sRrfBot != null && !sRrfBot.HasBeenDestroyed)
            {
                sRrfBot.InteractionQueue.CancelAllInteractions();
                sRrfBot.BuffManager.RemoveElement(BuffNames.Energized);
                sRrfBot.BuffManager.RemoveElement(BuffNames.SingedElectricity);
            }
            sRrfTun = null; sRrfMin = -1; sRrfMax = -1; sRrfPc = null; sRrfBot = null; sRrfMade = false; sRrfBase = null;
        }
    }
}

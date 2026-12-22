using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6601 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). One NPC without an
    // occult is made a vampire for the test.
    //   vampthirstchecks_force: an adult vampire with Madly Thirsty; trigger asks EA's MoodManager.GetMotiveSingleColor and, when the
    //                           world has a police station, runs one pass of EA's jail loop. BROKEN = no colour and still thirsty.
    //   vampmotivefill_force:   an adult vampire with low thirst; trigger calls EA's Motives.SetMax(Hunger), as Power Nap, the
    //                           experimental drugs and the Teppanyaki grill do. BROKEN = the thirst did not move.
    //   teenstarvedeath_force:  a teen vampire with Hunger at the minimum that EA cannot kill now (no household Sim on its lot);
    //                           trigger calls EA's Sim.Kill(Thirst), as the Hunger motive does. BROKEN = Thirst was asked for.
    // undo cures the NPC, takes the moodlets off and fills its food motive.
    public static partial class Handlers
    {
        delegate bool VmtColorFn(ref Vector3 color, ref float alpha);
        delegate void VmtLoopFn(StateMachineClient smc, InteractionInstance.LoopData data);
        delegate bool VmtKillFn(SimDescription.DeathType type, Sims3.Gameplay.Abstracts.GameObject target, bool anim);
        static readonly string[] kVmtSwitch = { "vampthirstchecks", "vampmotivefill", "teenstarvedeath" };
        const int kVmtFirst = 55020;  // would / fixed / errors, three slots a switch
        const BindingFlags kVmtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceVampMotives()
        {
            Dispatcher.Register("vampthirstchecks_force", delegate (Args a) { return ForceVmt(a, 0); });
            Dispatcher.Register("vampmotivefill_force", delegate (Args a) { return ForceVmt(a, 1); });
            Dispatcher.Register("teenstarvedeath_force", delegate (Args a) { return ForceVmt(a, 2); });
        }

        static Sim sVmtSim;
        static bool sVmtDone, sVmtBroken, sVmtOk;
        static string sVmtDetail;
        static int[] sVmtBase;

        static int[] VmtCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 55028) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // A living NPC without any occult, on a lot; a teen only where EA's CanBeKilled says no.
        static Sim VmtPick(bool teen)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && !s.IsSelectable && s.Service == null
                    && (teen ? s.SimDescription.Teen && !s.CanBeKilled() : s.SimDescription.YoungAdultOrAbove)
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None
                    && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.BuffManager.HasAnyElement(BuffNames.Exhausted, BuffNames.Nauseous)) return s;
            return null;
        }

        static object ForceVmt(Args a, int part)
        {
            RequireLive();
            string sw = kVmtSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sVmtSim != null; VmtUndo(); return r; }
            if (op == "setup")
            {
                VmtUndo();
                sVmtSim = VmtPick(part == 2);
                if (sVmtSim == null) throw new McpException(sw + "_force: no fitting NPC " + (part == 2 ? "teen" : "adult") + " without an occult on a lot");
                sVmtSim.InteractionQueue.CancelAllInteractions();
                if (!sVmtSim.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false)) { VmtUndo(); throw new McpException(sw + "_force: could not make the NPC a vampire for the test"); }
                r["sim"] = sVmtSim.FullName;
                return r;
            }
            if (sVmtSim == null) throw new McpException(sw + "_force: run op setup first");
            Motives m = sVmtSim.Motives;
            if (op == "trigger")
            {
                sVmtBase = (int[])VmtCounters().Clone();
                sVmtDone = true;
                if (part == 0)
                {
                    m.SetValue(CommodityKind.VampireThirst, -90f);
                    sVmtSim.BuffManager.AddElement(BuffNames.MadlyThirsty, Origin.None);
                    if (!sVmtSim.BuffManager.HasElement(BuffNames.MadlyThirsty)) throw new McpException(sw + "_force: Madly Thirsty was refused");
                    MethodInfo cm = typeof(MoodManager).GetMethod("GetMotiveSingleColor", kVmtAll);
                    if (cm == null) throw new McpException(sw + "_force: MoodManager.GetMotiveSingleColor not found");
                    Vector3 color = Vector3.Zero; float alpha = 0f;
                    bool red = ((VmtColorFn)Delegate.CreateDelegate(typeof(VmtColorFn), sVmtSim.MoodManager, cm))(ref color, ref alpha);  // bind-ok: EA's concrete private method
                    PoliceStation[] ps = Sims3.Gameplay.Queries.GetObjects<PoliceStation>();
                    string jail = "no police station";
                    bool fed = true, hungry = true;
                    if (ps.Length > 0)
                    {
                        Type jt = typeof(PoliceStation).GetNestedType("GoToJail", BindingFlags.Public | BindingFlags.NonPublic);
                        MethodInfo lm = jt != null ? jt.GetMethod("LoopDel", kVmtAll) : null;
                        if (lm == null) throw new McpException(sw + "_force: PoliceStation+GoToJail.LoopDel not found");
                        InteractionDefinition jd = (InteractionDefinition)jt.GetField("Singleton", kVmtAll).GetValue(null);
                        InteractionInstance ji = jd.CreateInstance(ps[0], sVmtSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
                        ((VmtLoopFn)Delegate.CreateDelegate(typeof(VmtLoopFn), ji, lm))(null, new InteractionInstance.LoopData());  // bind-ok: EA's concrete private method
                        fed = m.GetValue(CommodityKind.VampireThirst) > 0f; hungry = !fed;
                        jail = "thirst " + m.GetValue(CommodityKind.VampireThirst);
                    }
                    sVmtBroken = !red && hungry; sVmtOk = red && fed;
                    sVmtDetail = "Madly Thirsty shown in the mood colour " + red + ", after a jail pass: " + jail;
                }
                else if (part == 1)
                {
                    m.SetValue(CommodityKind.VampireThirst, -50f);
                    float low = m.GetValue(CommodityKind.VampireThirst);
                    m.SetMax(CommodityKind.Hunger);
                    float now = m.GetValue(CommodityKind.VampireThirst);
                    sVmtBroken = now == low; sVmtOk = now > low;
                    sVmtDetail = "thirst " + low + ", after EA's hunger fill " + now;
                }
                else
                {
                    if (sVmtSim.CanBeKilled()) throw new McpException(sw + "_force: a household Sim came to the teen's lot, EA could kill it now");
                    m.SetValue(CommodityKind.Hunger, m.GetMin(CommodityKind.Hunger));
                    AppDomain.CurrentDomain.SetData("ts3fixes.teenstarvedeath.asked", null);
                    MethodInfo km = typeof(Sim).GetMethod("Kill", kVmtAll, null, new Type[] { typeof(SimDescription.DeathType), typeof(Sims3.Gameplay.Abstracts.GameObject), typeof(bool) }, null);
                    bool dead = ((VmtKillFn)Delegate.CreateDelegate(typeof(VmtKillFn), sVmtSim, km))(SimDescription.DeathType.Thirst, null, true);  // bind-ok: EA's concrete method
                    string asked = AppDomain.CurrentDomain.GetData("ts3fixes.teenstarvedeath.asked") as string;
                    m.SetMax(CommodityKind.Hunger);
                    sVmtBroken = asked == "Thirst"; sVmtOk = asked == "Starve";
                    sVmtDetail = "starving teen vampire, death asked for " + asked + " (killed " + dead + ")";
                }
                return r;
            }
            if (sVmtBase == null || !sVmtDone) throw new McpException(sw + "_force: run op trigger first");
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            int[] c = VmtCounters();
            int ws = kVmtFirst + part * 3;
            int would = c[ws] - sVmtBase[ws], fixd = c[ws + 1] - sVmtBase[ws + 1], err = c[ws + 2] - sVmtBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sVmtBroken ? "BROKEN" : fixd > 0 && would == 0 && sVmtOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sVmtDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void VmtUndo()
        {
            if (sVmtSim != null && !sVmtSim.HasBeenDestroyed)
            {
                if (sVmtSim.OccultManager.HasOccultType(OccultTypes.Vampire)) sVmtSim.OccultManager.RemoveOccultType(OccultTypes.Vampire);
                sVmtSim.BuffManager.RemoveElement(BuffNames.MadlyThirsty);
                sVmtSim.BuffManager.RemoveElement(BuffNames.Nauseous);
                sVmtSim.Motives.SetMax(CommodityKind.Hunger);
                sVmtSim.InteractionQueue.CancelAllInteractions();
            }
            sVmtSim = null; sVmtDone = false; sVmtBroken = false; sVmtOk = false; sVmtDetail = null; sVmtBase = null;
        }
    }
}

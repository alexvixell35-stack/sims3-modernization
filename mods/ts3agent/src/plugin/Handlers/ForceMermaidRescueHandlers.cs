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
using Sims3.UI.Hud;
using Sims3.Gameplay.Pools;

namespace Ts3Agent
{
    // Forced repros for docs/7003 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   mermaidnodrown_force:    trigger gives an NPC mermaid EA's Drowning moodlet, as entering a pool while exhausted does. BROKEN = she has it.
    //   rehydrateflag_force:     a dehydration interaction of an NPC mermaid marked as being helped, with no helper; trigger is one pass of
    //                            EA's loop. BROKEN = still marked. The interaction is never queued.
    //   skiswimstate_force:      an NPC mermaid in EA's sea posture as waterskiing leaves it; trigger is the step after a failed Board Boat.
    //                            BROKEN = swimming updates still off.
    //   signalmermaidhome_force: an NPC mermaid with an empty queue; trigger is the step after a failed Signal Mermaid. BROKEN = nothing queued.
    // undo takes everything back (skiswimstate resets the NPC, which puts it on the shore) and turns the NPC human again.
    public static partial class Handlers
    {
        static void RegisterForceMermaidRescue()
        {
            Dispatcher.Register("mermaidnodrown_force", delegate (Args a) { return MrfRun(a, 0); });
            Dispatcher.Register("rehydrateflag_force", delegate (Args a) { return MrfRun(a, 1); });
            Dispatcher.Register("skiswimstate_force", delegate (Args a) { return MrfRun(a, 2); });
            Dispatcher.Register("signalmermaidhome_force", delegate (Args a) { return MrfRun(a, 3); });
        }

        static readonly string[] kMrfSwitch = { "mermaidnodrown", "rehydrateflag", "skiswimstate", "signalmermaidhome" };
        static readonly int[] kMrfWould = { 59060, 59063, 59066, 59069 };
        const BindingFlags kMrfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sMrfBase;
        static bool sMrfSet;
        // An adult NPC on a lot without an occult; made a mermaid for the test (as a reward, so EA rolls no Evil trait; no outfits are made).
        static Sim MrfPick(bool mermaid, Dictionary<string, object> r)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && !s.SimDescription.TraitManager.HasElement(TraitNames.BotFan) && !s.SimDescription.IsAlien && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsOutfitPending() && !s.IsSleeping
                    && s.Household != null && !s.DoesSimHaveTransformationBuff() && s.SimDescription.DeathStyle == SimDescription.DeathType.None)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (mermaid && !s.OccultManager.AddOccultType(OccultTypes.Mermaid, false, true, false)) continue;
                    r["sim"] = s.FullName;
                    return s;
                }
            throw new McpException("no adult NPC without an occult on a lot (or Island Paradise is not installed)");
        }

        static void MrfDrop(Sim s)
        {
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            if (s.OccultManager.HasOccultType(OccultTypes.Mermaid)) s.OccultManager.RemoveOccultType(OccultTypes.Mermaid);
        }

        delegate void MrfBoard(Sim a, bool skis);
        delegate void MrfSignal(SimDescription d, bool wasHere, bool called);
        delegate void MrfLoop(StateMachineClient smc, InteractionInstance.LoopData ld);
        static readonly FieldInfo sMrfSwims = typeof(SwimmingInPool).GetField("mSwimUpdatesActive", kMrfAll);
        static Sim sMrfSim;
        static bool sMrfBug, sMrfSea;
        static string sMrfWhat;

        static System.Reflection.MethodInfo MrfStep(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                System.Reflection.MethodInfo m = t != null ? t.GetMethod(name, kMrfAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
        }

        static object MrfRun(Args a, int part)
        {
            RequireLive();
            string sw = kMrfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { MrfUndo(); sMrfSet = true; MrfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sMrfSet; MrfUndo(); return r; }
            if (!sMrfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 59071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sMrfBase = (int[])c.Clone(); MrfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sMrfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kMrfWould[part];
            int would = c[ws] - sMrfBase[ws], fixd = c[ws + 1] - sMrfBase[ws + 1], err = c[ws + 2] - sMrfBase[ws + 2];
            bool bug;
            string detail = MrfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void MrfSetup(int part, Dictionary<string, object> r)
        {
            if (part == 2 && Ocean.Singleton == null) throw new McpException("skiswimstate_force: this world has no sea");
            sMrfSim = MrfPick(true, r);
        }

        static void MrfTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                sMrfSim.BuffManager.AddElement(BuffNames.Drowning, Origin.FromSwimming);
                sMrfBug = sMrfSim.BuffManager.HasElement(BuffNames.Drowning);
                sMrfWhat = "mermaid got the Drowning moodlet " + sMrfBug;
            }
            else if (part == 1)
            {
                Type t = typeof(OccultMermaid).GetNestedType("Dehydrate", kMrfAll);
                InteractionDefinition def = (InteractionDefinition)t.GetField("Singleton", kMrfAll).GetValue(null);
                InteractionInstance i = def.CreateInstance(sMrfSim, sMrfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
                FieldInfo mark = t.GetField("IsBeingRehydrated", kMrfAll);
                mark.SetValue(i, true);
                sMrfSim.Motives.SetValue(CommodityKind.MermaidDermalHydration, -95f);  // under EA's -90, above the collapse at -100
                ((MrfLoop)Delegate.CreateDelegate(typeof(MrfLoop), i, t.GetMethod("LoopDel", kMrfAll)))(null, new InteractionInstance.LoopData());  // bind-ok: EA's concrete private method
                sMrfBug = (bool)mark.GetValue(i);
                sMrfWhat = "marked as being helped with nobody there " + sMrfBug;
                sMrfSim.Motives.SetMax(CommodityKind.MermaidDermalHydration);
            }
            else if (part == 2)
            {
                sMrfSea = true;
                SwimmingInPool p = new SwimmingInPool(Ocean.Singleton, sMrfSim);
                p.mMermaidTailDisabled = true;
                sMrfSim.Posture = p;
                p.StopSwimmingUpdates(false);
                ((MrfBoard)Delegate.CreateDelegate(typeof(MrfBoard), MrfStep("MrsAfterBoarding")))(sMrfSim, false);  // bind-ok: ts3fixes' public static method
                sMrfBug = !(bool)sMrfSwims.GetValue(p) || p.mMermaidTailDisabled;
                sMrfWhat = "left in the sea with swimming switched off " + sMrfBug;
            }
            else
            {
                ((MrfSignal)Delegate.CreateDelegate(typeof(MrfSignal), MrfStep("MrsAfterSignal")))(sMrfSim.SimDescription, false, false);  // bind-ok: ts3fixes' public static method
                sMrfBug = sMrfSim.InteractionQueue.Count == 0;
                sMrfWhat = "called mermaid left with nothing to do " + sMrfBug;
            }
        }

        static string MrfRead(int part, out bool bug)
        {
            bug = sMrfBug;
            return sMrfWhat;
        }

        static void MrfUndo()
        {
            if (sMrfSim != null && !sMrfSim.HasBeenDestroyed)
            {
                sMrfSim.BuffManager.RemoveElement(BuffNames.Drowning);
                MrfDrop(sMrfSim);
                if (sMrfSea) sMrfSim.SetObjectToReset();
            }
            sMrfSim = null; sMrfBug = false; sMrfSea = false; sMrfWhat = null;
            sMrfSet = false; sMrfBase = null;
        }
    }
}

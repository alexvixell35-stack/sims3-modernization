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
using Sims3.Gameplay.Objects.Plumbing;

namespace Ts3Agent
{
    // Forced repros for docs/7000 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   mermaidwash_force:    an NPC mermaid with hydration -70 and a working shower; trigger asks EA's Take a Shower test as free will does.
    //                         BROKEN = refused.
    //   mermaidseaplay_force: an NPC mermaid with hydration -50; trigger runs one 30-minute pass of EA's Play in Ocean loop.
    //                         BROKEN = the hydration did not rise.
    // undo turns the NPC human again.
    public static partial class Handlers
    {
        static void RegisterForceMermaidWash()
        {
            Dispatcher.Register("mermaidwash_force", delegate (Args a) { return MwafRun(a, 0); });
            Dispatcher.Register("mermaidseaplay_force", delegate (Args a) { return MwafRun(a, 1); });
        }

        static readonly string[] kMwfSwitch = { "mermaidwash", "mermaidseaplay" };
        static readonly int[] kMwfWould = { 59000, 59003 };
        const BindingFlags kMwshAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sMwfBase;
        static bool sMwfSet;
        // An adult NPC on a lot without an occult; made a mermaid for the test (as a reward, so EA rolls no Evil trait; no outfits are made).
        static Sim MwafPick(bool mermaid, Dictionary<string, object> r)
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

        static void MwafDrop(Sim s)
        {
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            if (s.OccultManager.HasOccultType(OccultTypes.Mermaid)) s.OccultManager.RemoveOccultType(OccultTypes.Mermaid);
        }

        delegate bool MwafTest(Sim a, IShowerable target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        delegate void MwafLoop(StateMachineClient smc, InteractionInstance.LoopData ld);
        static Sim sMwfSim;
        static Shower sMwfShower;
        static bool sMwfBug;
        static float sMwfFrom, sMwfTo;

        static object MwafRun(Args a, int part)
        {
            RequireLive();
            string sw = kMwfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { MwafUndo(); sMwfSet = true; MwafSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sMwfSet; MwafUndo(); return r; }
            if (!sMwfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 59005) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sMwfBase = (int[])c.Clone(); MwafTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sMwfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kMwfWould[part];
            int would = c[ws] - sMwfBase[ws], fixd = c[ws + 1] - sMwfBase[ws + 1], err = c[ws + 2] - sMwfBase[ws + 2];
            bool bug;
            string detail = MwafRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void MwafSetup(int part, Dictionary<string, object> r)
        {
            sMwfSim = MwafPick(true, r);
            if (part != 0) return;
            foreach (Shower s in Sims3.Gameplay.Queries.GetObjects<Shower>()) if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.Repairable.Broken) { sMwfShower = s; break; }
            if (sMwfShower == null) throw new McpException("mermaidwash_force: no working shower in this world");
        }

        static void MwafTrigger(int part, Dictionary<string, object> r)
        {
            Motives m = sMwfSim.Motives;
            if (part == 0)
            {
                m.SetValue(CommodityKind.MermaidDermalHydration, -70f);
                object def = Shower.TakeShower.Singleton;
                System.Reflection.MethodInfo t = def.GetType().GetMethod("Test", kMwshAll, null, new Type[] { typeof(Sim), typeof(IShowerable), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
                if (t == null) throw new McpException("mermaidwash_force: TakeShower.Definition.Test not found");
                GreyedOutTooltipCallback cb = null;
                sMwfBug = !((MwafTest)Delegate.CreateDelegate(typeof(MwafTest), def, t))(sMwfSim, sMwfShower, true, ref cb);  // bind-ok: EA's concrete method
                return;
            }
            m.SetValue(CommodityKind.MermaidDermalHydration, -50f);
            sMwfFrom = m.GetValue(CommodityKind.MermaidDermalHydration);
            InteractionInstance i = Terrain.PlayInOcean.Singleton.CreateInstance(Terrain.Singleton, sMwfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            InteractionInstance.LoopData ld = new InteractionInstance.LoopData();
            ld.mDeltaTime = 30f;
            ((MwafLoop)Delegate.CreateDelegate(typeof(MwafLoop), i, typeof(Terrain.PlayInOcean).GetMethod("PlaySoloDelegate", kMwshAll)))(null, ld);  // bind-ok: EA's concrete method
            sMwfTo = m.GetValue(CommodityKind.MermaidDermalHydration);
            sMwfBug = sMwfTo <= sMwfFrom;
        }

        static string MwafRead(int part, out bool bug)
        {
            bug = sMwfBug;
            if (part == 0) return "dry mermaid refused by the shower's own free-will test " + bug;
            return "hydration " + sMwfFrom + ", after half an hour of playing in the sea " + sMwfTo;
        }

        static void MwafUndo()
        {
            MwafDrop(sMwfSim);
            sMwfSim = null; sMwfShower = null; sMwfBug = false;
            sMwfSet = false; sMwfBase = null;
        }
    }
}

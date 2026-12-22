using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // technophobegame_force (docs/2600 forced repro): one tick of EA's Computer.PlayComputerGames.LoopDel for a Technophobe,
    // between EA's two limits (game 20 < lifetime < chat 50). Test only.
    //   {op: "setup"}    picks an instantiated human Sim with the Technophobe (AntiTV) trait (adds it to the first Sim that
    //                    takes it, NPCs first, and remembers that), and any Computer in the world; snapshots the counters.
    //   {op: "trigger"}  builds a PlayComputerGames instance with EA's own definition (CreateInstance, not pushed), calls its
    //                    LoopDel (our hook when installed) with a tick that passes the game limit (lifetime game+1, delta 2),
    //                    reads whether the Sim got ExitReason.Finished, then takes that exit reason off again.
    //   {op: "read"}     line "technophobegame force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //   {op: "cleanup"}  removes the trait if setup added it.
    // BROKEN = EA's chat limit kept the session going past the game limit; FIXED = the session ended at the game limit.
    public static partial class Handlers
    {
        static void RegisterForceTechnophobeGame() { Dispatcher.Register("technophobegame_force", ForceTechnophobeGame); }

        static Sim sFtgSim, sFtgTraitSim;  // sFtgTraitSim: the Sim setup gave the trait (kept across arms for cleanup)
        static Computer sFtgComputer;
        static bool sFtgAddedTrait, sFtgTriggered, sFtgFinished;
        static float sFtgLife;
        static int[] sFtgBase;
        static readonly int[] kFtgSlots = { 14320, 13700, 13701, 13702 };
        static readonly string[] kFtgNames = { "would", "fixed_npc", "fixed_hh", "errors" };

        static int[] FtgCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFtgSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFtgSlots[i] ? c[kFtgSlots[i]] : 0;
            return r;
        }

        delegate void FtgLoopFn(StateMachineClient smc, InteractionInstance.LoopData loopData);
        static object ForceTechnophobeGame(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                sFtgSim = null; sFtgAddedTrait = false; sFtgTriggered = false; sFtgComputer = null;
                foreach (Computer c in Sims3.Gameplay.Queries.GetObjects<Computer>())
                    if (c != null && !c.HasBeenDestroyed && c.InWorld) { sFtgComputer = c; break; }
                if (sFtgComputer == null) throw new McpException("technophobegame_force: no Computer in the world");
                List<Sim> npcs = new List<Sim>(), hh = new List<Sim>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsHuman || s.TraitManager == null) continue;
                    if (!s.SimDescription.TeenOrAbove) continue;
                    if (s.HasTrait(TraitNames.AntiTV)) { sFtgSim = s; break; }
                    (s.Household != null && s.Household == Sims3.Gameplay.CAS.Household.ActiveHousehold ? hh : npcs).Add(s);
                }
                if (sFtgSim == null)
                {
                    npcs.AddRange(hh);
                    foreach (Sim s in npcs)
                        if (s.TraitManager.AddElement(TraitNames.AntiTV)) { sFtgSim = s; sFtgTraitSim = s; sFtgAddedTrait = true; break; }
                }
                if (sFtgSim == null) throw new McpException("technophobegame_force: no teen+ human Sim has or takes the Technophobe trait");
                sFtgBase = FtgCounters();
                r["sim"] = sFtgSim.FullName; r["added_trait"] = sFtgAddedTrait; r["computer"] = sFtgComputer.ObjectId.Value;
                return r;
            }
            if (op == "cleanup")
            {
                bool rm = sFtgTraitSim != null && !sFtgTraitSim.HasBeenDestroyed && sFtgTraitSim.TraitManager != null;
                if (rm) sFtgTraitSim.TraitManager.RemoveElement(TraitNames.AntiTV);
                r["removed_trait"] = rm; sFtgTraitSim = null;
                return r;
            }
            if (sFtgSim == null || sFtgBase == null) throw new McpException("technophobegame_force: run op setup first");
            if (op == "trigger")
            {
                InteractionInstance ii = Computer.PlayComputerGames.Singleton.CreateInstance(sFtgComputer, sFtgSim,
                    new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                MethodInfo loop = typeof(Computer.PlayComputerGames).GetMethod("LoopDel", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (ii == null || loop == null) throw new McpException("technophobegame_force: no PlayComputerGames instance or LoopDel");
                bool had = sFtgSim.HasExitReason(ExitReason.Finished);
                if (had) sFtgSim.RemoveExitReason(ExitReason.Finished);
                InteractionInstance.LoopData d = new InteractionInstance.LoopData();
                d.mLifeTime = Computer.kTechnophobeTraitMaximumGameTime + 1f;
                d.mDeltaTime = 2f;
                sFtgLife = d.mLifeTime;
                ((FtgLoopFn)Delegate.CreateDelegate(typeof(FtgLoopFn), ii, loop))(null, d);  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                sFtgFinished = sFtgSim.HasExitReason(ExitReason.Finished);
                if (!had) sFtgSim.RemoveExitReason(ExitReason.Finished);
                sFtgTriggered = true;
                r["finished"] = sFtgFinished; r["lifetime"] = sFtgLife;
                return r;
            }
            bool? on = ModOn("technophobegame");
            int[] now = FtgCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFtgBase[i];
                r[kFtgNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFtgNames[i] + " " + kFtgSlots[i] + " +" + dv;
            }
            float game = Computer.kTechnophobeTraitMaximumGameTime, chat = Computer.kTechnophobeTraitMaximumChatTime;
            string verdict = !sFtgTriggered || game >= chat ? "NOBUG" : sFtgFinished ? "FIXED" : "BROKEN";
            r["line"] = "technophobegame force (switch " + (on == true ? "on" : "off") + "): Technophobe " + sFtgSim.FullName
                + ", game tick at " + sFtgLife + " min (game limit " + game + ", chat limit " + chat + "): session "
                + (sFtgFinished ? "ended" : "went on") + "; " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}

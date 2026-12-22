using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Gardening;

namespace Ts3Agent
{
    // Forced repros for docs/6700 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   graaiinsdummy_force: a plant attack that got as far as EA's CreateStateMachine (the hidden soil is made); trigger runs its Cleanup.
    //                        BROKEN = the soil is still in the world.
    //   graaiinssweep_force: one hidden soil nobody uses and one held by an attack in an NPC's queue; trigger runs EA's soil cleanup, as
    //                        a world load does. BROKEN = the unused one is still there. The held one must stay in both arms.
    // undo destroys the soils and takes the attack out of the queue. No plant is attacked.
    public static partial class Handlers
    {
        static void RegisterForceZombieGarden()
        {
            Dispatcher.Register("graaiinsdummy_force", delegate (Args a) { return ZgfRun(a, 0); });
            Dispatcher.Register("graaiinssweep_force", delegate (Args a) { return ZgfRun(a, 1); });
        }

        static readonly string[] kZgfSwitch = { "graaiinsdummy", "graaiinssweep" };
        static readonly int[] kZgfWould = { 56000, 56003 };
        const BindingFlags kZgfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sZgfBase;
        static bool sZgfSet;
        static readonly Type sZgfType = typeof(Plant).GetNestedType("Graaiins", BindingFlags.Public | BindingFlags.NonPublic);
        static Sim sZgfSim;
        static Plant sZgfPlant;
        static Soil sZgfFree, sZgfHeld;  // the soil the bug leaves; the one an attack still holds
        static InteractionInstance sZgfAttack;

        static bool ZgfThere(Soil s) { return s != null && !s.HasBeenDestroyed; }

        static Soil ZgfMakeSoil()
        {
            Soil d;
            sZgfPlant.CreateStateMachine(sZgfSim, out d).Dispose();
            if (d == null || !d.IsDummyIk) throw new McpException("force: EA's CreateStateMachine gave no hidden soil");
            return d;
        }

        static object ZgfRun(Args a, int part)
        {
            RequireLive();
            string sw = kZgfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { ZgfUndo(); sZgfSet = true; ZgfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sZgfSet; ZgfUndo(); return r; }
            if (!sZgfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 56005) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sZgfBase = (int[])c.Clone(); ZgfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sZgfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kZgfWould[part];
            int would = c[ws] - sZgfBase[ws], fixd = c[ws + 1] - sZgfBase[ws + 1], err = c[ws + 2] - sZgfBase[ws + 2];
            bool bug;
            string detail = ZgfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void ZgfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kZgfSwitch[part];
            if (sZgfType == null) throw new McpException(sw + "_force: Plant.Graaiins not found");
            foreach (Plant p in Sims3.Gameplay.Queries.GetObjects<Plant>())
                if (p != null && p.InWorld && !p.InUse && p.GetSoil() != null) { sZgfPlant = p; break; }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.InteractionQueue != null) { sZgfSim = s; break; }
            if (sZgfPlant == null || sZgfSim == null) throw new McpException(sw + "_force: no free plant in a soil, or no adult NPC");
            r["sim"] = sZgfSim.FullName; r["plant"] = sZgfPlant.GetLocalizedName();
            sZgfAttack = ((InteractionDefinition)sZgfType.GetField("Singleton", kZgfAll).GetValue(null)).CreateInstance(sZgfPlant, sZgfSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            sZgfFree = ZgfMakeSoil();
            if (part == 1) sZgfHeld = ZgfMakeSoil();
            sZgfType.GetField("mDummyIk", kZgfAll).SetValue(sZgfAttack, part == 1 ? sZgfHeld : sZgfFree);
        }

        static void ZgfTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0) { sZgfAttack.Cleanup(); return; }
            // the unused soil stands apart: the sweep keeps everything at the plant of a queued attack
            sZgfFree.SetPosition(sZgfPlant.GetSoil().Position + new Vector3(5f, 0f, 0f));
            // EA's queue may refuse the attack (its Test fails for this NPC); then it goes on the running stack, where the sweep looks too
            Stack<InteractionInstance> running = typeof(Sims3.Gameplay.ActorSystems.InteractionQueue).GetField("mRunningInteractions", kZgfAll).GetValue(sZgfSim.InteractionQueue) as Stack<InteractionInstance>;
            bool queued = sZgfSim.InteractionQueue.Add(sZgfAttack);
            r["queued"] = queued ? "queue" : "running stack";
            if (!queued)
            {
                if (running == null) throw new McpException("graaiinssweep_force: the attack was not queued");
                running.Push(sZgfAttack);
            }
            Plant.CleanupGardeningObjects();
            r["held_kept"] = ZgfThere(sZgfHeld);
            if (queued) sZgfSim.InteractionQueue.CancelInteraction(sZgfAttack.Id, ExitReason.CanceledByScript);
            else if (running.Count > 0 && running.Peek() == sZgfAttack) running.Pop();
            if (r["held_kept"].Equals(false)) throw new McpException("graaiinssweep_force: the soil of a queued attack was destroyed");
        }

        static string ZgfRead(int part, out bool bug)
        {
            bug = ZgfThere(sZgfFree);
            return part == 0 ? "hidden soil still in the world after the attack ended " + bug : "unused hidden soil still in the world after the load cleanup " + bug + ", soil of a queued attack kept true";
        }

        static void ZgfUndo()
        {
            foreach (Soil s in new Soil[] { sZgfFree, sZgfHeld }) if (ZgfThere(s)) s.Destroy();
            sZgfSim = null; sZgfPlant = null; sZgfFree = null; sZgfHeld = null; sZgfAttack = null;
            sZgfSet = false; sZgfBase = null;
        }
    }
}

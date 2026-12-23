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
using Sims3.Gameplay.Utilities;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/6703 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   skittishdoganim_force:  22:00, moon forced to full, a grown dog; trigger queues EA's skittish action. BROKEN = EA's body chose the
    //                           clip (the puppy's). The clip that plays cannot be read back: look at the dog, or trust the counter.
    //   skittishmoononly_force: 10:00, a grown dog; trigger asks the action's Test. BROKEN = it passes in daylight.
    // EA's tuning has CC,AC,EC,CD,AD,ED for the action: no grown little dog, which job r22-rt3a took. So the dog is one of the big kind, the
    // same one on the same spot in both arms. op done: the run was counted.
    // undo puts the moon cycle back.
    public static partial class Handlers
    {
        static void RegisterForceMoonPets()
        {
            Dispatcher.Register("skittishdoganim_force", delegate (Args a) { return MpfRun(a, 0); });
            Dispatcher.Register("skittishmoononly_force", delegate (Args a) { return MpfRun(a, 1); });
        }

        static readonly string[] kMpfSwitch = { "skittishdoganim", "skittishmoononly" };
        static readonly int[] kMpfWould = { 56060, 56063 };
        const BindingFlags kMpfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sMpfBase;
        static bool sMpfSet;
        static Sim sMpfDog;
        static bool sMpfMoon, sMpfPassed;
        static int sMpfCycle;
        static ulong sMpfKeep;     // the dog of the last arm and its spot; an id that is not in this world is just not found
        static Vector3 sMpfAt;
        static InteractionInstance sMpfAct;

        static object MpfRun(Args a, int part)
        {
            RequireLive();
            string sw = kMpfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { MpfUndo(); sMpfSet = true; MpfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sMpfSet; MpfUndo(); return r; }
            if (!sMpfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 56065) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sMpfBase = (int[])c.Clone(); MpfTrigger(part, r); return r; }
            if (op == "done" && sMpfBase != null) { MpfAgain(part, r); int first = kMpfWould[part]; r["done"] = c[first] + c[first + 1] + c[first + 2] > sMpfBase[first] + sMpfBase[first + 1] + sMpfBase[first + 2]; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|done|read|undo");
            if (sMpfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kMpfWould[part];
            int would = c[ws] - sMpfBase[ws], fixd = c[ws + 1] - sMpfBase[ws + 1], err = c[ws + 2] - sMpfBase[ws + 2];
            bool bug;
            string detail = MpfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void MpfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kMpfSwitch[part];
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsADogSpecies && !s.IsLittleDog && !s.SimDescription.Child && !s.IsSelectable && s.InteractionQueue != null && ForceHelp.Unfog(s))
                {
                    bool same = s.SimDescription.SimDescriptionId == sMpfKeep;
                    if (sMpfDog == null || same) sMpfDog = s;
                    if (same) break;
                }
            if (sMpfDog == null) throw new McpException(sw + "_force: no grown big NPC dog (the repro's spawn_sims steps make two; Pets needed)");
            if (sMpfDog.SimDescription.SimDescriptionId == sMpfKeep) sMpfDog.SetPosition(sMpfAt);
            else { sMpfKeep = sMpfDog.SimDescription.SimDescriptionId; sMpfAt = sMpfDog.Position; }
            r["dog"] = sMpfDog.FullName;
            int hour = part == 0 ? 22 : 10;
            for (int n = 0; SimClock.Hours24 != hour && n < 24; n++) SimClock.AddOneHour();
            if (part == 1) return;
            sMpfCycle = World.GetLunarCycle(); sMpfMoon = true;
            MpfNight();
            sMpfDog.InteractionQueue.CancelAllInteractions();
        }

        // simler90's core lets the action pass on a full-moon night only, and asks again when it starts: hold the moon until then.
        static void MpfNight()
        {
            World.ForceLunarPhase(0);
            if (!SimClock.IsNightTime() || !SimClock.IsFullMoon()) throw new McpException("skittishdoganim_force: it is no full-moon night (hour " + SimClock.Hours24 + ", moon phase " + World.GetLunarPhase() + ")");
        }

        // While nothing was counted: the moon again, and the order again when the dog has none.
        static void MpfAgain(int part, Dictionary<string, object> r)
        {
            if (part != 0) return;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c[56060] + c[56061] + c[56062] > sMpfBase[56060] + sMpfBase[56061] + sMpfBase[56062]) return;
            r["hour"] = SimClock.Hours24; r["phase"] = World.GetLunarPhase();  // as it was before this step sets it
            World.ForceLunarPhase(0);
            if (sMpfDog.InteractionQueue.GetHeadInteraction() != null) return;
            sMpfAct = ((InteractionDefinition)Sim.BeSkittishAboutFullMoon.Singleton).CreateInstance(sMpfDog, sMpfDog, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), true, true);
            string no = ForceHelp.Refused(sMpfAct);
            r["refused"] = no;
            if (no == null) sMpfDog.InteractionQueue.AddNext(sMpfAct);
        }

        static void MpfTrigger(int part, Dictionary<string, object> r)
        {
            sMpfAct = ((InteractionDefinition)Sim.BeSkittishAboutFullMoon.Singleton).CreateInstance(sMpfDog, sMpfDog, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), true, true);
            if (part == 1) { r["refused"] = ForceHelp.Refused(sMpfAct); sMpfPassed = r["refused"] == null; return; }
            MpfNight();
            ForceHelp.Push("skittishdoganim", sMpfDog, sMpfAct);
        }

        static string MpfRead(int part, out bool bug)
        {
            if (part == 1)
            {
                bug = sMpfPassed;
                return "offered at " + SimClock.Hours24 + ":00 without a full-moon night " + bug;
            }
            // would counts a run of EA's body, fixed a run with the right clip
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            bug = c[56060] > sMpfBase[56060];
            return "dog plays the puppy's clip " + bug;
        }

        static void MpfUndo()
        {
            if (sMpfMoon) World.ForceLunarCycle(sMpfCycle);
            sMpfMoon = false; sMpfPassed = false; sMpfDog = null; sMpfAct = null;
            sMpfSet = false; sMpfBase = null;
        }
    }
}

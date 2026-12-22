using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // hold_stair_wait: test only (repro stairwaitendhh-hold). No real stair walk stays asleep in OnPortalStart for 5 sim-minutes
    // (docs/612: no stuck-on-stairs case in any log), so the jam is made directly: a sleeping wait entry for the Sim in the
    // nearest staircase's wait list (the dictionary EA's OnPortalStart fills), and ts3fixes' own household alarm armed on it
    // (Fixes.SweArmHh, the call StartHook makes). The Sim itself is not moved or touched: only the wait list holds the entry,
    // removed again by release. Counters 9549 / 9550 then count the real SweHhFire path; the entry is never woken by EA.
    public static partial class Handlers
    {
        static void RegisterStairHold() { Dispatcher.Register("hold_stair_wait", HoldStairWait); }

        sealed class StairHeld { public object Pc; public ObjectGuid Key; public object Handle; }
        static readonly List<StairHeld> sStairHeld = new List<StairHeld>();

        // hold_stair_wait {sim, release?: false}: arms (returns armed, stairs id, distance) or releases every held entry.
        static object HoldStairWait(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            Type fixes = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { fixes = asm.GetType("Ts3Fixes.Fixes", false); if (fixes != null) break; }
            if (fixes == null) throw new McpException("hold_stair_wait: ts3fixes is not loaded");
            const BindingFlags kS = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
            MethodInfo arm = fixes.GetMethod("SweArmHh", kS), disarm = fixes.GetMethod("SweDisarm", kS);
            if (arm == null || disarm == null) throw new McpException("hold_stair_wait: SweArmHh / SweDisarm not found in ts3fixes");
            Type pcType = typeof(Stairs.StairsPortalComponent);
            FieldInfo tasks = pcType.GetField("mSleepingTasks", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            Type entryType = pcType.GetNestedType("ActiveUserEntry", BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo sleeping = entryType == null ? null : entryType.GetField("mbSleeping", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            if (tasks == null || entryType == null || sleeping == null) throw new McpException("hold_stair_wait: StairsPortalComponent wait list not found");
            if (a.Bool("release", false))
            {
                int n = 0;
                foreach (StairHeld h in sStairHeld)
                {
                    disarm.Invoke(null, new object[] { h.Handle });
                    IDictionary d = tasks.GetValue(h.Pc) as IDictionary;
                    if (d != null && d.Contains(h.Key)) d.Remove(h.Key);
                    n++;
                }
                sStairHeld.Clear();
                r["released"] = n;
                return r;
            }
            Sim s = Util.FindSim(a, "sim");
            Stairs best = null;
            double bd = double.MaxValue;
            foreach (Stairs st in Sims3.Gameplay.Queries.GetObjects<Stairs>())
            {
                if (st == null || !(st.PortalComponent is Stairs.StairsPortalComponent)) continue;
                double d = Math.Sqrt((st.Position - s.Position).LengthSqr());
                if (d < bd) { bd = d; best = st; }
            }
            if (best == null) throw new McpException("hold_stair_wait: no staircase in the world");
            object pc = best.PortalComponent;
            IDictionary dict = tasks.GetValue(pc) as IDictionary;
            if (dict == null) throw new McpException("hold_stair_wait: the staircase has no wait list");
            object handle = arm.Invoke(null, new object[] { pc, s });
            if (handle == null || handle.Equals(AlarmHandle.kInvalidHandle))
            { r["armed"] = false; r["why"] = "SweArmHh returned the invalid handle (stairwaitend off, or the Sim is not household scope)"; return r; }
            object entry = Activator.CreateInstance(entryType, true);
            sleeping.SetValue(entry, true);
            dict[s.ObjectId] = entry;
            StairHeld hold = new StairHeld(); hold.Pc = pc; hold.Key = s.ObjectId; hold.Handle = handle;
            sStairHeld.Add(hold);
            r["armed"] = true;
            r["sim"] = s.FullName;
            r["stairs"] = Util.Id(best.ObjectId);
            r["distance"] = Math.Round(bd, 1);
            return r;
        }
    }
}

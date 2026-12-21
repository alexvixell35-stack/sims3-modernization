using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;

namespace Ts3Agent
{
    // shortoutalone_force (docs/2560 forced repro): adds EA's ShortOut buff (BuffManager.AddElement -> BuffShortOut.OnAddition,
    // our hook when installed) to a Sim who is the only human of a household that also holds a pet, and reads the buff's
    // timeout. Test only.
    //   {op: "setup"}    picks an instantiated human whose non-active household is one human plus pets; else an instantiated
    //                    human living alone (non-active household) and a grown pet description, not in the world, of another
    //                    non-active household that keeps a human (borrowed only during trigger). Snapshots the counters.
    //   {op: "trigger"}  (borrow: Household.RemoveTemporary / AddTemporary, EA's travel calls) AddElement(ShortOut), read
    //                    mTimeoutCount, RemoveElement(ShortOut) (EA's ShortOutRemoval undoes the freeze), stop the SimBot
    //                    sound loop on a non-SimBot, clear the exit reason it set, give the pet back.
    //   {op: "read"}     line "shortoutalone force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    // BROKEN = EA's long XML timeout; FIXED = EA's kTimeOutLengthIfAlone; NOBUG = the buff did not go on.
    public static partial class Handlers
    {
        static void RegisterForceShortOutAlone() { Dispatcher.Register("shortoutalone_force", ForceShortOutAlone); }

        static readonly int[] kFsoSlots = { 14360, 13500, 13501, 13502 };
        static readonly string[] kFsoNames = { "would", "fixed_npc", "fixed_hh", "errors" };
        static int[] sFsoBase;
        static Sim sFsoSim;
        static SimDescription sFsoPet;
        static Household sFsoDonor;
        static float sFsoTimeout = -1f;
        static bool sFsoTriggered;

        static int[] FsoCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFsoSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFsoSlots[i] ? c[kFsoSlots[i]] : 0;
            return r;
        }

        static bool FsoUsable(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove
                && s.BuffManager != null && s.Household != null && s.Household != Household.ActiveHousehold
                && !s.BuffManager.HasElement(BuffNames.ShortOut);
        }

        static object ForceShortOutAlone(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                sFsoSim = null; sFsoPet = null; sFsoDonor = null; sFsoTriggered = false; sFsoTimeout = -1f;
                Sim single = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!FsoUsable(s)) continue;
                    Household h = s.Household;
                    if (h.SimDescriptions.Count == 1 && h.AllSimDescriptions.Count > 1) { sFsoSim = s; break; }
                    if (single == null && h.AllSimDescriptions.Count == 1) single = s;
                }
                if (sFsoSim == null && single != null)
                {
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h == single.Household || h == Household.ActiveHousehold || h.SimDescriptions.Count == 0) continue;
                        foreach (SimDescription d in h.AllSimDescriptions)
                            if (d != null && d.IsPet && d.CreatedSim == null && !d.IsPuppy && !d.IsKitten) { sFsoPet = d; sFsoDonor = h; break; }
                        if (sFsoPet != null) break;
                    }
                    if (sFsoPet != null) sFsoSim = single;
                }
                if (sFsoSim == null) throw new McpException("shortoutalone_force: no human alone but for pets, and no single human plus a pet to borrow");
                sFsoBase = FsoCounters();
                r["sim"] = sFsoSim.FullName; r["borrowed_pet"] = sFsoPet == null ? "" : sFsoPet.FullName;
                return r;
            }
            if (sFsoSim == null || sFsoBase == null) throw new McpException("shortoutalone_force: run op setup first");
            if (op == "trigger")
            {
                Household h = sFsoSim.Household;
                if (sFsoPet != null) { sFsoDonor.RemoveTemporary(sFsoPet); h.AddTemporary(sFsoPet); }
                bool hadExit = sFsoSim.HasExitReason(ExitReason.Finished);
                try
                {
                    r["members"] = h.NumMembers; r["humans"] = h.SimDescriptions.Count;
                    sFsoSim.BuffManager.AddElement(BuffNames.ShortOut, Origin.None);
                    BuffInstance bi = sFsoSim.BuffManager.GetElement(BuffNames.ShortOut);
                    sFsoTimeout = bi == null ? -1f : bi.mTimeoutCount;
                    if (bi != null) sFsoSim.BuffManager.RemoveElement(BuffNames.ShortOut);
                    if (!sFsoSim.SimDescription.IsFrankenstein) OccultFrankenstein.StopSimBotLoop(sFsoSim);
                    if (!hadExit) sFsoSim.RemoveExitReason(ExitReason.Finished);
                }
                finally
                {
                    if (sFsoPet != null) { h.RemoveTemporary(sFsoPet); sFsoDonor.AddTemporary(sFsoPet); }
                }
                sFsoTriggered = true;
                r["timeout"] = sFsoTimeout;
                return r;
            }
            bool? on = ModOn("shortoutalone");
            int[] now = FsoCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFsoBase[i];
                r[kFsoNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFsoNames[i] + " " + kFsoSlots[i] + " +" + dv;
            }
            float alone = BuffShortOut.kTimeOutLengthIfAlone;
            string verdict = !sFsoTriggered || sFsoTimeout < 0f ? "NOBUG" : sFsoTimeout <= alone ? "FIXED" : "BROKEN";
            r["line"] = "shortoutalone force (switch " + (on == true ? "on" : "off") + "): " + sFsoSim.FullName + " alone but for "
                + (sFsoPet == null ? "own pets" : "borrowed pet " + sFsoPet.FullName) + ": ShortOut timeout " + sFsoTimeout + " min (alone "
                + alone + "); " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}

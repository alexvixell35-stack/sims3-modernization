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

        static readonly int[] kFsoqSlots = { 14360, 13500, 13501, 13502 };
        static readonly string[] kFsoqNames = { "would", "fixed_npc", "fixed_hh", "errors" };
        static int[] sFsoqBase;
        static Sim sFsoqSim;
        static SimDescription sFsoqPet;
        static Household sFsoqDonor;
        static float sFsoqTimeout = -1f;
        static bool sFsoqTriggered;

        static int[] FsoqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFsoqSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFsoqSlots[i] ? c[kFsoqSlots[i]] : 0;
            return r;
        }

        static bool FsoqUsable(Sim s)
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
                sFsoqSim = null; sFsoqPet = null; sFsoqDonor = null; sFsoqTriggered = false; sFsoqTimeout = -1f;
                Sim single = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!FsoqUsable(s)) continue;
                    Household h = s.Household;
                    if (h.SimDescriptions.Count == 1 && h.AllSimDescriptions.Count > 1) { sFsoqSim = s; break; }
                    if (single == null && h.AllSimDescriptions.Count == 1) single = s;
                }
                if (sFsoqSim == null && single != null)
                {
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h == single.Household || h == Household.ActiveHousehold || h.SimDescriptions.Count == 0) continue;
                        foreach (SimDescription d in h.AllSimDescriptions)
                            if (d != null && d.IsPet && d.CreatedSim == null && !d.IsPuppy && !d.IsKitten) { sFsoqPet = d; sFsoqDonor = h; break; }
                        if (sFsoqPet != null) break;
                    }
                    if (sFsoqPet != null) sFsoqSim = single;
                }
                if (sFsoqSim == null) throw new McpException("shortoutalone_force: no human alone but for pets, and no single human plus a pet to borrow");
                sFsoqBase = FsoqCounters();
                r["sim"] = sFsoqSim.FullName; r["borrowed_pet"] = sFsoqPet == null ? "" : sFsoqPet.FullName;
                return r;
            }
            if (sFsoqSim == null || sFsoqBase == null) throw new McpException("shortoutalone_force: run op setup first");
            if (op == "trigger")
            {
                Household h = sFsoqSim.Household;
                if (sFsoqPet != null) { sFsoqDonor.RemoveTemporary(sFsoqPet); h.AddTemporary(sFsoqPet); }
                bool hadExit = sFsoqSim.HasExitReason(ExitReason.Finished);
                try
                {
                    r["members"] = h.NumMembers; r["humans"] = h.SimDescriptions.Count;
                    sFsoqSim.BuffManager.AddElement(BuffNames.ShortOut, Origin.None);
                    BuffInstance bi = sFsoqSim.BuffManager.GetElement(BuffNames.ShortOut);
                    sFsoqTimeout = bi == null ? -1f : bi.mTimeoutCount;
                    if (bi != null) sFsoqSim.BuffManager.RemoveElement(BuffNames.ShortOut);
                    if (!sFsoqSim.SimDescription.IsFrankenstein) OccultFrankenstein.StopSimBotLoop(sFsoqSim);
                    if (!hadExit) sFsoqSim.RemoveExitReason(ExitReason.Finished);
                }
                finally
                {
                    if (sFsoqPet != null) { h.RemoveTemporary(sFsoqPet); sFsoqDonor.AddTemporary(sFsoqPet); }
                }
                sFsoqTriggered = true;
                r["timeout"] = sFsoqTimeout;
                return r;
            }
            bool? on = ModOn("shortoutalone");
            int[] now = FsoqCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFsoqBase[i];
                r[kFsoqNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFsoqNames[i] + " " + kFsoqSlots[i] + " +" + dv;
            }
            float alone = BuffShortOut.kTimeOutLengthIfAlone;
            string verdict = !sFsoqTriggered || sFsoqTimeout < 0f ? "NOBUG" : sFsoqTimeout <= alone ? "FIXED" : "BROKEN";
            r["line"] = "shortoutalone force (switch " + (on == true ? "on" : "off") + "): " + sFsoqSim.FullName + " alone but for "
                + (sFsoqPet == null ? "own pets" : "borrowed pet " + sFsoqPet.FullName) + ": ShortOut timeout " + sFsoqTimeout + " min (alone "
                + alone + "); " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}

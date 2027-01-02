using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // romancestate / romancestatehh (tunings kRomanceState, kRomanceStateHh, default off; docs/2083). EA bug [verified,
    // decompiled]: a romantic relationship (Partner, Fiancee, Spouse, Romantic Interest) needs a RomanceVisibilityState.
    // Relationship.AreRomantic() and WasRomantic() read only that state (70 call sites: heartbroken on a partner's death,
    // cheating detection, wishes, challenges), and Clean Slate calls Cleanup() on it unguarded. EA makes it only in
    // LongTermRelationship.ChangeState into a romantic LTR (skipped while travelling, except to the future world), on load
    // only when the saved child exists (Relationship.ImportContent), and on vacation for imported couples. EA wrote the
    // repair, RomanceVisibilityState.EnsureRomanceVisibilityStatesForRomanticLtrs, and never calls it (no caller in any
    // decompiled assembly).
    // Census (read-only, both switches off too): one sim-minute after each world load, the romantic pairs with no state
    // are counted and one line is logged.
    // romancestate: the same pass then calls EA's own Relationship.UpdateRomanceVisibilityForBrandNewRomance (what EA's
    //   repair calls) for each such pair with no household, selected or unknown-scope Sim in it.
    // romancestatehh: EA's whole repair, EnsureRomanceVisibilityStatesForRomanticLtrs (household couples included); and
    //   Clean Slate first makes EA's state on a spouse relationship that has none, so EA's Cleanup() does not throw.
    // Reputation notices raised by these repairs are suppressed (UpdateSimReputation is asked with notify false while our
    // pass runs; everything else passes through unchanged, simler90's body included).
    // Counters 9940-9949 (fixes-9940): [9940] passes, [9941] romantic pairs, [9942] of them without a state, [9943] of those
    // with a household Sim, [9944] states made (romancestate), [9945] EA whole-pass calls, [9946] Clean Slate states made,
    // [9947] errors, [9948] notices suppressed, [9949] would make (switches off; summed over passes).
    // [16000] would (romancestatehh off): pairs with a household Sim and no state, left to EA (summed over passes; repro-1221).
    public static partial class Fixes
    {
        const int kRsRuns = 9940, kRsRomantic = 9941, kRsNoState = 9942, kRsNoStateHh = 9943, kRsMade = 9944, kRsEnsure = 9945,
            kRsSlate = 9946, kRsErrors = 9947, kRsQuieted = 9948, kRsWould = 9949, kRsWouldHh = 16000;
        static FieldInfo sRsState;      // Relationship.RomanceVisibilityState (internal field)
        static MethodInfo sRsBrandNew;  // Relationship.UpdateRomanceVisibilityForBrandNewRomance() (internal)
        static bool sRsQuiet;
        static string sRomStLast = "";

        static void ApplyRomanceState()
        {
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            sRsState = typeof(Relationship).GetField("RomanceVisibilityState", inst);
            sRsBrandNew = typeof(Relationship).GetMethod("UpdateRomanceVisibilityForBrandNewRomance", inst, null, Type.EmptyTypes, null);
            if (sRsState == null || sRsBrandNew == null) { AppliedLog().Add("romancestate: Relationship.RomanceVisibilityState or UpdateRomanceVisibilityForBrandNewRomance not found, not patched"); return; }
            Patch(typeof(RomanceVisibilityState), "UpdateSimReputation", new Type[] { typeof(SimDescription), typeof(bool) }, typeof(RsRepHook), "RepHook", "RepOrig");
            Patch(typeof(RomanceVisibilityState), "ExecuteCleanSlateBehavior", new Type[] { typeof(Sim) }, typeof(RsSlateHook), "SlateHook", "SlateOrig");
            World.OnWorldLoadFinishedEventHandler -= RsWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += RsWorldLoaded;
        }

        public static string RomanceStateCheck(string what)
        {
            int[] c = PatchCounters();
            return "romancestate " + what + ": rep=" + EpSwapCount(typeof(RsRepHook)) + "/1 slate=" + EpSwapCount(typeof(RsSlateHook)) + "/1 switch="
                + (ShortcutOn("romancestate") ? 1 : 0) + " hh=" + (ShortcutOn("romancestatehh") ? 1 : 0) + " passes=" + c[kRsRuns] + " romantic=" + c[kRsRomantic]
                + " nostate=" + c[kRsNoState] + " nostatehh=" + c[kRsNoStateHh] + " made=" + c[kRsMade] + " ea=" + c[kRsEnsure] + " slate=" + c[kRsSlate]
                + " would=" + c[kRsWould] + " wouldhh=" + c[kRsWouldHh] + " quieted=" + c[kRsQuieted] + " errors=" + c[kRsErrors] + " last=" + sRomStLast;
        }

        // Forced repro / status: runs the pass now (the census line and, with a switch on, the repair).
        public static string RomanceStatePassNow(string what)
        {
            RsPass();
            return RomanceStateCheck(what);
        }

        static void RsWorldLoaded(object sender, EventArgs e)
        {
            // one sim-minute later: the active household is known then (IsPlayerDesc counts every Sim as household before)
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, RsPass, "ts3fixes romancestate", AlarmType.NeverPersisted, null); }
            catch (Exception) { PatchCounters()[kRsErrors]++; }
        }

        static void RsPass()
        {
            int[] c = PatchCounters();
            try
            {
                c[kRsRuns]++;
                int mode = RomanceStateCore.Mode(ShortcutOn("romancestate"), ShortcutOn("romancestatehh"));
                List<Relationship> make = new List<Relationship>();
                int romantic = 0, none = 0, noneHh = 0, would = 0, wouldHh = 0;
                foreach (KeyValuePair<SimDescription, Dictionary<SimDescription, Relationship>> kv in Relationship.sAllRelationships)
                {
                    if (kv.Value == null) continue;
                    foreach (Relationship r in kv.Value.Values)
                    {
                        if (r == null || !object.ReferenceEquals(r.SimDescriptionA, kv.Key)) continue;  // each pair once (A's table)
                        LTRData d = LTRData.Get(r.LTR.CurrentLTR);
                        bool rom = d != null && d.IsRomantic;
                        if (!rom) continue;
                        romantic++;
                        bool has = sRsState.GetValue(r) != null;
                        bool player = !has && (IsPlayerDesc(r.SimDescriptionA) || IsPlayerDesc(r.SimDescriptionB));
                        if (!has) { none++; if (player) { noneHh++; if (mode != RomanceStateCore.kAll) wouldHh++; } }
                        int v = RomanceStateCore.Decide(rom, has, player, mode);
                        if (v == RomanceStateCore.kMake) make.Add(r);
                        else if (v == RomanceStateCore.kWould) would++;
                    }
                }
                c[kRsRomantic] = romantic; c[kRsNoState] = none; c[kRsNoStateHh] = noneHh; c[kRsWould] += would; c[kRsWouldHh] += wouldHh;
                int made = 0;
                if (mode == RomanceStateCore.kAll)
                {
                    sRsQuiet = true;
                    try { RomanceVisibilityState.EnsureRomanceVisibilityStatesForRomanticLtrs(); c[kRsEnsure]++; }
                    catch (Exception) { c[kRsErrors]++; }
                    finally { sRsQuiet = false; }
                }
                else if (make.Count > 0)
                {
                    sRsQuiet = true;
                    try
                    {
                        foreach (Relationship r in make)
                        {
                            try
                            {
                                if (sRsState.GetValue(r) != null) continue;  // made meanwhile (a cheating mark on a shared Sim)
                                sRsBrandNew.Invoke(r, null);
                                made++; c[kRsMade]++;
                            }
                            catch (Exception) { c[kRsErrors]++; }
                        }
                    }
                    finally { sRsQuiet = false; }
                }
                sRomStLast = "romantic " + romantic + " nostate " + none + " hh " + noneHh + " mode " + mode + " made " + made + " would " + would;
                string line = "romancestate census: romantic pairs " + romantic + ", without a romance state " + none + " (" + noneHh
                    + " with a household Sim); mode " + (mode == RomanceStateCore.kAll ? "EA whole pass" : mode == RomanceStateCore.kNpc ? "NPC pairs, made " + made : "count only, would make " + would);
                ShortcutLog(line);
                DiagLine(line);
            }
            catch (Exception) { c[kRsErrors]++; sRsQuiet = false; }
        }

        public static class RsRepHook
        {
            // RomanceVisibilityState.UpdateSimReputation(sim, notify): notify is false only while our repair runs
            public static void RepHook(SimDescription sim, bool bTriggerReputationNotification)
            {
                if (sRsQuiet && bTriggerReputationNotification) { PatchCounters()[kRsQuieted]++; bTriggerReputationNotification = false; }
                RepOrig(sim, bTriggerReputationNotification);
            }
            public static void RepOrig(SimDescription sim, bool bTriggerReputationNotification) { } // receives RomanceVisibilityState.UpdateSimReputation
        }

        public static class RsSlateHook
        {
            // RomanceVisibilityState.ExecuteCleanSlateBehavior(activeSim): EA ends with spouseRel.RomanceVisibilityState.Cleanup()
            // unguarded; with romancestatehh a spouse relationship without a state gets EA's state first, then EA's body runs.
            public static void SlateHook(Sim activeSim)
            {
                try
                {
                    SimDescription me = activeSim != null ? activeSim.SimDescription : null;
                    Genealogy g = me != null ? me.Genealogy : null;
                    SimDescription spouse = g != null && g.Spouse != null ? g.Spouse.SimDescription : null;
                    Relationship r = spouse != null ? Relationship.Get(me, spouse, false) : null;
                    bool has = r != null && sRsState.GetValue(r) != null;
                    if (RomanceStateCore.SlateNeedsState(r != null, has, ShortcutOn("romancestatehh")))
                    {
                        sRsQuiet = true;
                        try { sRsBrandNew.Invoke(r, null); PatchCounters()[kRsSlate]++; }
                        finally { sRsQuiet = false; }
                    }
                }
                catch (Exception) { PatchCounters()[kRsErrors]++; }
                SlateOrig(activeSim);
            }
            public static void SlateOrig(Sim activeSim) { } // receives RomanceVisibilityState.ExecuteCleanSlateBehavior
        }
    }
}

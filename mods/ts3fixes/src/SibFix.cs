using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Sibling fixes of the docs/905 leads (docs/950): the same defects as proven fixes, in other EA classes. Every switch
    // turnrealwalk ON since v0.3.5 (s1351/s1352). Counters 5600-5659 (5602-5604 used, 5650 repro errors; the rest spare). Forced repros: SibFixCheck (SibFixCheck.cs), repro sibfix-force.
    //
    // turnrealwalk [verified, decompiled; forced repro docs/950 §2]: OccultImaginaryFriend+AcceptOfferToTurnReal.Run requests
    //   the Run walk style for its route to the jig (RequestWalkStyle, the interaction's helper) and takes it back only after
    //   DoRoute returns. Its Cleanup override never calls base.Cleanup, whose CleanupWalkStyleRequests releases what the helper
    //   holds; a reset during that route runs only Cleanup (InteractionQueue.OnReset), and Sim.DoReset leaves the walk-style
    //   counts alone, so the Sim runs on every route until something clears its walk-style requests [inferred]. Fix: after that Cleanup,
    //   EA's CleanupWalkStyleRequests (a no-op after a normal end). Every Sim: nothing but the leaked request changes.
    //   [5602] walk styles released, [5603] left requested with the switch off, [5604] errors.
    public static partial class Fixes
    {
        const int kSfWalkOff = 5602, kSfWalkLeft = 5603, kSfWalkErrors = 5604;

        static readonly FieldInfo sSfWalkHelper = typeof(InteractionInstance).GetField("mWalkStyleRequestHelper", kInstAll);
        static readonly MethodInfo sSfWalkCleanup = typeof(InteractionInstance).GetMethod("CleanupWalkStyleRequests", kInstAll, null, Type.EmptyTypes, null);

        static void ApplySibFix()
        {
            string miss = SpNames("InteractionInstance.mWalkStyleRequestHelper", sSfWalkHelper, "InteractionInstance.CleanupWalkStyleRequests", sSfWalkCleanup);
            if (miss.Length > 0) { AppliedLog().Add("sibfix: not found: " + miss); return; }
            Patch(typeof(OccultImaginaryFriend).GetNestedType("AcceptOfferToTurnReal", BindingFlags.Public | BindingFlags.NonPublic), "Cleanup", Type.EmptyTypes, typeof(SfCuTurnReal), "CleanupHook", "CleanupOrig");
        }

        // ---- turnrealwalk ----
        // The walk styles the interaction's helper still holds (EA's base Cleanup releases them).
        static bool SfWalkPending(InteractionInstance ii)
        {
            object h = sSfWalkHelper.GetValue(ii);
            if (h == null) return false;
            FieldInfo f = h.GetType().GetField("mWalkStyleRequests", kInstAll);
            IEnumerable<KeyValuePair<Sim, List<Sim.WalkStyle>>> d = f == null ? null : f.GetValue(h) as IEnumerable<KeyValuePair<Sim, List<Sim.WalkStyle>>>;
            if (d == null) return false;
            foreach (KeyValuePair<Sim, List<Sim.WalkStyle>> kv in d) if (kv.Value != null && kv.Value.Count > 0) return true;
            return false;
        }

        static void SfCleanupAfter(object self)
        {
            int[] c = PatchCounters();
            try
            {
                InteractionInstance ii = self as InteractionInstance;
                if (ii == null || ii.InstanceActor == null || !SfWalkPending(ii)) return;
                if (ShortcutOn("turnrealwalk")) { sSfWalkCleanup.Invoke(ii, null); c[kSfWalkOff]++; } else c[kSfWalkLeft]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSfWalkErrors]++; }
        }

        public class SfCuTurnReal { public void CleanupHook() { CleanupOrig(); SfCleanupAfter(this); } public void CleanupOrig() { } } // OccultImaginaryFriend+AcceptOfferToTurnReal.Cleanup

        static string SfResult()
        {
            int[] c = PatchCounters();
            return "sibfix " + SfSwitches() + ": walk styles released " + c[kSfWalkOff] + " (left, switch off " + c[kSfWalkLeft] + "), errors " + c[kSfWalkErrors] + "; repro errors " + c[kSfReproErrors] + "; last: " + sSfLast;
        }

        static string SfSwitches()
        {
            string s = "";
            foreach (string n in new string[] { "turnrealwalk" })
                s += (s.Length > 0 ? " " : "") + n + (ShortcutOn(n) ? "=on" : "=off");
            return "(" + s + ")";
        }
    }
}

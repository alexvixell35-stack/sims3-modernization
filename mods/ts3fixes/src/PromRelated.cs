using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // promrelated (tuning kPromRelated, ON by default, EA bug fix; docs/3601). The root cause behind phonecallrearm (docs/573 §3).
    //
    // [verified, decompiled Phone.FindCallParticipants / Sim.IsRelated / PromSituation.IsGoingToProm] While a prom exists,
    // the ask-to-prom branch tests sim.IsRelated(callerDescription.CreatedSim). Sim.IsRelated dereferences
    // other.SimDescription, so it throws for every teen caller who is not instantiated (homeless townie teens, Sims away at
    // boarding school or on a trip). IsGoingToProm(SimDescription) is true for any teen while a prom exists, so the throw comes
    // as soon as one such teen has enough liking with a household teen. With the shipped kChanceToAskToPromWhenChatting
    // (0.75) about three in four chat attempts throw: phonecallrearm (docs/573 §3) re-arms the alarm, but each such attempt
    // still loses its chat, its invitation and its prom call, and a prom call can never come from a teen who is not
    // instantiated, who is the usual caller.
    // Fix: for the prom call type only, the same selection with EA's own relatedness rule read from the two descriptions
    // (Genealogy.IsBloodRelated || IsStepRelated, which is what Sim.IsRelated does with the Sims' descriptions), so an
    // uninstantiated teen is tested instead of throwing. Every other call type runs EA's method unchanged. No tuning changes.
    // phonecallrearm stays as the safety net for anything else that throws.
    // Beside a widely used gameplay core mod (simler90's), whose body lets only teens call who suit each other's gender
    // preference, the same EA test (SimDescription.CheckAutonomousGenderPreference) is asked here too. On a body that is
    // neither EA's nor that mod's the fix is not installed (BodyOwner.cs, docs/11900).
    //
    // Counters: [35210] would (EA's prom branch threw on an uninstantiated caller, runtime switch off; the exception goes on as
    // in EA's code), [35211] uninstantiated prom callers tested instead of throwing, [35212] prom selections run by the fix,
    // [35213] errors. Check: PromRelatedCheck below.
    public static partial class Fixes
    {
        const int kPrWould = 35210, kPrFixed = 35211, kPrRuns = 35212, kPrErrors = 35213;
        const int kPrAskToProm = 4;  // Phone.RandomCallType.kAskToProm (a private enum, passed as an int)

        static BodyOf sPrBody = BodyOf.Other;

        static void ApplyPromRelated()
        {
            if (!ShortcutOn("promrelated")) return;
            sPrBody = BodyOwner(typeof(Phone), "FindCallParticipants", null);
            if (sPrBody == BodyOf.Other) { AppliedLog().Add("promrelated: stood down, not a body it knows"); return; }
            Patch(typeof(Phone), "FindCallParticipants", typeof(PromRelHook), "FindHook", "FindOrig");
        }

        // Pure (also used by the check): EA's Sim.IsRelated on two genealogies, without needing a Sim.
        internal static bool PrRelated(bool blood, bool step) { return blood || step; }

        static bool PrRelatedDesc(SimDescription a, SimDescription b)
        {
            Genealogy ga = a == null ? null : a.Genealogy, gb = b == null ? null : b.Genealogy;
            if (ga == null || gb == null) return false;
            return PrRelated(ga.IsBloodRelated(gb), ga.IsStepRelated(gb));
        }

        // The prom branch of FindCallParticipants, every test EA's has, relatedness on descriptions.
        static bool PrFind(float minLtr, out Sim callee, out SimDescription caller)
        {
            callee = null; caller = null;
            Sim active = Sim.ActiveActor;
            if (active == null || active.Household == null) return false;
            List<Sim> callees = new List<Sim>();
            List<SimDescription> callers = new List<SimDescription>();
            List<float> weights = new List<float>();
            int[] c = PatchCounters();
            foreach (Sim sim in active.Household.Sims)
            {
                SimDescription sd = sim.SimDescription;
                ArrayList list = Phone.Call.GetAppropriateCallers(sim, minLtr, false);
                foreach (object o in list)
                {
                    SimDescription d = (SimDescription)o;
                    int hours; float ltrHit;
                    if (Phone.Call.IsSimAvailableForCall(d, out hours, out ltrHit) != Phone.Call.SimAvailability.Available) continue;
                    if (!PromSituation.IsGoingToProm(sim) || !PromSituation.IsGoingToProm(d)) continue;
                    if (d.CreatedSim == null) c[kPrFixed]++;  // EA's test throws here
                    if (PrRelatedDesc(sd, d) || PromSituation.HasPromDate(sim) || PromSituation.HasPromDate(d)) continue;
                    if (sPrBody == BodyOf.CoreMod && !d.CheckAutonomousGenderPreference(sd)) continue;  // the core mod's own condition
                    callees.Add(sim); callers.Add(d); weights.Add(RomanceVisibilityState.GetWeightToPlaceCallOrInviteOver(sd, d));
                }
            }
            if (callees.Count == 0) return false;
            int i = RandomUtil.GetWeightedIndex(weights.ToArray());
            if (i < 0 || i >= callees.Count) i = 0;
            callee = callees[i]; caller = callers[i];
            return true;
        }

        public class PromRelHook
        {
            public static bool FindHook(float minLtr, out Sim callee, out SimDescription caller, int callType)
            {
                if (callType != kPrAskToProm) return FindOrig(minLtr, out callee, out caller, callType);
                int[] c = PatchCounters();
                if (!ShortcutOn("promrelated"))
                {
                    try { return FindOrig(minLtr, out callee, out caller, callType); }
                    catch (NullReferenceException) { c[kPrWould]++; throw; }  // EA's throw goes on (phonecallrearm re-arms)
                }
                try
                {
                    c[kPrRuns]++;
                    return PrFind(minLtr, out callee, out caller);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kPrErrors]++; }
                callee = null; caller = null;
                return false;  // no prom call this time, as when EA finds no candidate
            }
            public static bool FindOrig(float minLtr, out Sim callee, out SimDescription caller, int callType) { callee = null; caller = null; return false; } // the original
        }

        // PromRelatedCheck run: the pure rows plus the live teens a prom call could come from; result: the counter line.
        public static object PromRelatedCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "promrelated result (switch " + (ShortcutOn("promrelated") ? "on" : "off") + "): would 35210=" + c[kPrWould]
                    + ", fixed 35211=" + c[kPrFixed] + ", runs 35212=" + c[kPrRuns] + ", errors 35213=" + c[kPrErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "promrelated <run|result>";
            bool on = ShortcutOn("promrelated");
            bool rows = PrRelated(true, false) && PrRelated(false, true) && !PrRelated(false, false);
            int teens = 0, uninst = 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.SimDescriptions == null) continue;
                foreach (SimDescription d in h.SimDescriptions)
                    if (d != null && d.Teen) { teens++; if (d.CreatedSim == null) uninst++; }
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "promrelated check (switch " + (on ? "on" : "off") + ", body " + BodyWord(sPrBody) + "): rows=" + rows + "; live: " + teens + " teens, " + uninst
                + " not instantiated (EA's prom branch throws on these); verdict: " + verdict + "; would 35210=" + c[kPrWould]
                + ", fixed 35211=" + c[kPrFixed] + ", runs 35212=" + c[kPrRuns] + ", errors 35213=" + c[kPrErrors];
        }
    }
}

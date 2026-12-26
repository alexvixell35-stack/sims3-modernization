using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // storefoodshout_force (repro storefoodshout-force, docs/2112): the store ice cream maker's batch-done callback and the
    // chocolate fountain refill push GetIceCream / HaveSome on every hungry actor of the lot. The store objects are not in
    // the repro saves, so the step runs the swapped dish Tests themselves (Ts3Fixes.Fixes.StoreFoodShoutProbe: EA's
    // Definition.Test called inside a shout scope for the active Sim's lot) on bare dish instances.
    // EA fills the dish before it shouts (IceCreamMadeCallback: AvailableServings = kInitialNumberOfServings; ChangeChocolate:
    // Flavor and ServingsRemaining = kTotalServings), and both Tests refuse an empty dish, so the bare dishes get servings and
    // a flavor here (their fields: the setters touch the object's model, which a bare instance does not have).
    //   {op: "probe"} cook = the active Sim; outsider = an instantiated human of another household who is not greeted on the
    //                 cook's lot (or, on a community lot, any human of another household); insider = another human of the
    //                 cook's household when there is one. For both dishes: the outsider's Test, then the insider's.
    //                 line "storefoodshout force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                 BROKEN = the outsider's push was let through and would 29600 went up for each dish; FIXED = both
    //                 outsider pushes refused (fixed 29601 +2), the insider's (if any) not refused. errors 29603 must stay 0.
    //                 "ea threw" = EA's own Test threw; the verdict is then NOBUG (the push was not shown to get through).
    public static partial class Handlers
    {
        static void RegisterForceStoreFoodShout() { Dispatcher.Register("storefoodshout_force", ForceStoreFoodShout); }

        const int kSfsWould = 29600, kSfsFixed = 29601, kSfsKept = 29602, kSfsErr = 29603;

        static int[] SfsCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSfsErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // "refused", "allowed" or "ea threw" for one probe.
        static string SfsProbe(MethodInfo probe, object dish, Sim cook, Sim sim)
        {
            try { return (bool)probe.Invoke(null, new object[] { dish, cook, sim }) ? "allowed" : "refused"; }
            catch (TargetInvocationException) { return "ea threw"; }
        }

        // A bare dish in the state EA's shout leaves it in: filled, with a flavor, not charred.
        static object SfsDish(Type t, string servings, string flavor)
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
            object dish = FormatterServices.GetUninitializedObject(t);
            FieldInfo s = t.GetField(servings, f), fl = flavor == null ? null : t.GetField(flavor, f);
            if (s == null || (flavor != null && fl == null)) throw new McpException("storefoodshout_force: " + t.Name + " fields not found");
            s.SetValue(dish, 6);
            if (fl != null) fl.SetValue(dish, ChocolateFountain.FountainFlavor.MilkChocolate);
            return dish;
        }

        static object ForceStoreFoodShout(Args a)
        {
            RequireLive();
            string op = a.Str("op", "probe");
            if (op != "probe") throw new McpException("storefoodshout_force: op probe");
            Sim cook = Sim.ActiveActor;
            if (cook == null || cook.HasBeenDestroyed || cook.LotCurrent == null) throw new McpException("storefoodshout_force: no active Sim on a lot");
            Type fixes = FindType("Ts3Fixes.Fixes");
            MethodInfo probe = fixes == null ? null : fixes.GetMethod("StoreFoodShoutProbe", BindingFlags.Static | BindingFlags.Public);
            if (probe == null) throw new McpException("storefoodshout_force: Ts3Fixes.Fixes.StoreFoodShoutProbe missing (older package)");
            Sim outsider = null, insider = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s == cook || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsHuman || s.SimDescription.IsGhost) continue;
                if (s.Household == cook.Household) { if (insider == null) insider = s; continue; }
                if (outsider == null && s.Household != null && (!cook.LotCurrent.IsResidentialLot || !s.IsGreetedOnLot(cook.LotCurrent))) outsider = s;
            }
            if (outsider == null) throw new McpException("storefoodshout_force: no human of another household who is ungreeted on the cook's lot");
            object[] dishes = { SfsDish(typeof(IceCreamMaker), "mAvailableServings", null), SfsDish(typeof(ChocolateFountain), "mServings", "mCurrentFlavor") };
            int[] b = (int[])SfsCounters().Clone();
            List<string> parts = new List<string>();
            int outRefused = 0, outAllowed = 0, inRefused = 0;
            foreach (object d in dishes)
            {
                string o = SfsProbe(probe, d, cook, outsider), i = insider != null ? SfsProbe(probe, d, cook, insider) : "none";
                if (o == "refused") outRefused++; else if (o == "allowed") outAllowed++;
                if (i == "refused") inRefused++;
                parts.Add(d.GetType().Name + ": outsider " + o + ", insider " + i);
            }
            int[] c = SfsCounters();
            int would = c[kSfsWould] - b[kSfsWould], fixedN = c[kSfsFixed] - b[kSfsFixed], kept = c[kSfsKept] - b[kSfsKept], err = c[kSfsErr] - b[kSfsErr];
            bool? on = ModOn("storefoodshout");
            string verdict = err > 0 || inRefused > 0 ? "NOBUG" : would >= 2 && fixedN == 0 && outAllowed == 2 ? "BROKEN" : fixedN >= 2 && would == 0 && outRefused == 2 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "storefoodshout force (switch " + (on == true ? "on" : "off") + "): " + (insider != null ? "cook, outsider, insider" : "cook, outsider, no insider") + "; " + string.Join("; ", parts.ToArray())
                + "; would " + would + ", refused " + fixedN + ", kept " + kept + ", errors " + err + "; verdict: " + verdict;
            res["would_29600"] = would; res["fixed_29601"] = fixedN; res["kept_29602"] = kept; res["errors_29603"] = err;
            return res;
        }
    }
}

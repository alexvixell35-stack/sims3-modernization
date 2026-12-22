using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // woohoopost_force (repro woohoopost-force, docs/5005): a WooHoo in an underwater cave or on the hover train never runs
    // EA's SocialCallback.RunPostWoohoo (no kWooHooed, no WooHoo LTR bit, no first WooHoo).
    // Harness saves have neither object (EP11), so the step drives the part after EA's Run: ts3fixes' after-step
    // (Fixes.WoohooPostAfterRun, the code both Run hooks run after EA's body) on an NPC couple.
    //   {op: "setup"}   an NPC young adult or adult couple, neither selectable; their LTR WooHoo bit cleared (restored by undo).
    //   {op: "trigger"} the after-step as for a finished cave WooHoo (kind 0; kind 1 = train).
    //   {op: "read"}    line "woohoopost force (switch off|on): ...; verdict: BROKEN|FIXED|NOCASE". BROKEN = no WooHoo bit and
    //                   would up; FIXED = the WooHoo bit set by EA's RunPostWoohoo, fixed up.
    //   {op: "undo"}    the WooHoo / Kissed bits back as they were.
    public static partial class Handlers
    {
        static void RegisterForceWoohooPost() { Dispatcher.Register("woohoopost_force", ForceWoohooPost); }

        const int kWpfFixed = 43650, kWpfWould = 43651, kWpfErr = 43652;
        static Sim sWpfA, sWpfB;
        static int[] sWpfBase;
        static bool sWpfHadWoo, sWpfHadKiss;
        static string sWpfAfter = "not run";

        static int[] WpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kWpfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool WpfNpc(Sim s, bool female)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && s.SimDescription.IsFemale == female && (s.SimDescription.YoungAdult || s.SimDescription.Adult) && s.Household != null
                && s.Household != Household.ActiveHousehold && s.Service == null && s.LotHome != null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                && !s.SimDescription.IsPregnant;  // a resident: a service Sim can be taken away between two steps
        }

        static LongTermRelationship WpfLtr()
        {
            Relationship r = Relationship.Get(sWpfA, sWpfB, true);
            return r != null ? r.LTR : null;
        }

        static object ForceWoohooPost(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                WpfUndo();
                sWpfA = sWpfB = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (sWpfA == null && WpfNpc(s, false)) sWpfA = s;
                    else if (sWpfB == null && WpfNpc(s, true)) sWpfB = s;
                }
                if (sWpfA == null || sWpfB == null) throw new McpException("woohoopost_force: need an NPC young adult or adult man and woman");
                LongTermRelationship l = WpfLtr();
                if (l == null) throw new McpException("woohoopost_force: no relationship");
                sWpfHadWoo = l.HasInteractionBit(LongTermRelationship.InteractionBits.WooHoo);
                sWpfHadKiss = l.HasInteractionBit(LongTermRelationship.InteractionBits.Kissed);
                l.RemoveInteractionBit(LongTermRelationship.InteractionBits.WooHoo);
                sWpfBase = (int[])WpfCounters().Clone();
                sWpfAfter = "not run";
                Dictionary<string, object> r = Util.Obj(); r["a"] = sWpfA.FullName; r["b"] = sWpfB.FullName; return r;
            }
            if (op == "undo") { bool had = WpfUndo(); Dictionary<string, object> u = Util.Obj(); u["restored"] = had; return u; }
            if (sWpfA == null || sWpfBase == null) throw new McpException("woohoopost_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = null;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type t = asm.GetType("Ts3Fixes.Fixes", false);
                    m = t != null ? t.GetMethod("WoohooPostAfterRun", BindingFlags.Public | BindingFlags.Static) : null;
                    if (m != null) break;
                }
                if (m == null) throw new McpException("woohoopost_force: Fixes.WoohooPostAfterRun not found (older ts3fixes)");
                sWpfAfter = m.Invoke(null, new object[] { sWpfA, sWpfB, (int)a.Long("kind", 0) }) as string;
                Dictionary<string, object> t2 = Util.Obj(); t2["after"] = sWpfAfter; return t2;
            }
            if (op != "read") throw new McpException("woohoopost_force: op setup|trigger|read|undo");
            int[] c = WpfCounters();
            int would = c[kWpfWould] - sWpfBase[kWpfWould], fixd = c[kWpfFixed] - sWpfBase[kWpfFixed], err = c[kWpfErr] - sWpfBase[kWpfErr];
            LongTermRelationship ltr = WpfLtr();
            bool woo = ltr != null && ltr.HasInteractionBit(LongTermRelationship.InteractionBits.WooHoo);
            bool? on = ModOn("woohoopost");
            string verdict = err > 0 ? "NOCASE" : !woo && would >= 1 && fixd == 0 ? "BROKEN" : woo && fixd >= 1 && would == 0 ? "FIXED" : "NOCASE";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "woohoopost force (switch " + (on == true ? "on" : "off") + "): " + sWpfA.FullName + " + " + sWpfB.FullName + "; after-step " + sWpfAfter
                + "; WooHoo bit " + woo + "; skipped seen " + would + ", run " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_43651"] = would; res["fixed_43650"] = fixd; res["errors_43652"] = err;
            return res;
        }

        static bool WpfUndo()
        {
            if (sWpfA == null || sWpfB == null || sWpfA.HasBeenDestroyed || sWpfB.HasBeenDestroyed) return false;
            LongTermRelationship l = WpfLtr();
            if (l == null) return false;
            if (sWpfHadWoo) l.AddInteractionBit(LongTermRelationship.InteractionBits.WooHoo); else l.RemoveInteractionBit(LongTermRelationship.InteractionBits.WooHoo);
            if (sWpfHadKiss) l.AddInteractionBit(LongTermRelationship.InteractionBits.Kissed); else l.RemoveInteractionBit(LongTermRelationship.InteractionBits.Kissed);
            return true;
        }
    }
}

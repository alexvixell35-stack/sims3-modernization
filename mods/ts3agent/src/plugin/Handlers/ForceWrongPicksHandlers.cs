using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // wrongpicks_force (repro wrongpicks-force, docs/2204): two EA picks that take any Sim on the lot.
    //   {op: "setup"}   the active Sim (A, awake, not at work, on its home lot, a human child or older) and two new Sims of a
    //                   non-active household made on A's lot (as spawn_sims makes them; remove_sims takes them away): S (a guest,
    //                   the wrong shooer) and P (the peeper). S and P are valid hug partners, so no second household Sim is needed.
    //   {op: "trigger"} (1) the store cauldron's Warm Fuzzy callback for A: a new BuffInstanceCurioslyCompulsive with A and
    //                   WarmFuzzy, EA's PotionCallback called; (2) EA's shoo push from Windows.LookInWindow.Run with S as list[0]:
    //                   RunTowardsPeepingSimAndShooAway(P) added to S's queue at user-directed priority. Records who holds
    //                   CauldronWaitForHug (the hug partner) right after (1), before (2): the shoo is user-directed and EA's
    //                   InteractionQueue.RemoveLowerPriorityInteractions drops the wait at once when the shoo lands on the hug
    //                   partner (with peepshoopick on it goes to the nearest household member, who may be that partner; the
    //                   first run read "partner none" for that reason). Then records who holds the shoo.
    //   {op: "read"}    line "wrongpicks force (hug off|on, peep off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = hug would up and the shoo stays on S (peep would up); FIXED = hug fixed up with a human child or
    //                   older partner other than A, and the shoo moved from S to a teen or older member of A's household.
    //   {op: "undo"}    cancels the hug, wait and shoo interactions the trigger queued (the Sims stay; remove_sims removes S, P).
    public static partial class Handlers
    {
        static void RegisterForceWrongPicks() { Dispatcher.Register("wrongpicks_force", ForceWrongPicks); }

        static Sim sWpA, sWpS, sWpP, sWpPartner, sWpShooer;
        static int[] sWpBase, sWpAfter;
        const int kWpHugWould = 29672, kWpHugFixed = 29673, kWpHugNone = 29674, kWpPeepWould = 29675, kWpPeepFixed = 29676, kWpErr = 29678;
        const BindingFlags kWpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] WpCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kWpErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Sim WpMakeGuest(Lot lot, List<Household> homes)
        {
            Household h = RandomUtil.GetRandomObjectFromList(homes);
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.YoungAdult | CASAgeGenderFlags.Adult;
            spec.Normalize();
            SimDescription sd = spec.Instantiate();
            h.Add(sd);
            SpawnedSims().Add(sd.SimDescriptionId);
            Vector3 at;
            if (!RrSpot(lot, null, false, out at)) throw new McpException("wrongpicks_force: no free ground on the lot of the active Sim");
            Sim s = sd.Instantiate(at);
            if (s == null) throw new McpException("wrongpicks_force: a new Sim was not instantiated");
            return s;
        }

        // The Sim on A's lot whose queue holds an interaction of this type name (the first found), else null.
        static Sim WpHolder(Lot lot, string typeName)
        {
            foreach (Sim s in lot.GetSims())
                if (s != null && s.InteractionQueue != null)
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                        if (i != null && i.GetType().Name == typeName) return s;
            return null;
        }

        static int WpCancel(Lot lot)
        {
            int n = 0;
            if (lot == null) return 0;
            foreach (Sim s in lot.GetSims())
            {
                if (s == null || s.InteractionQueue == null) continue;
                List<InteractionInstance> drop = new List<InteractionInstance>();
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                {
                    if (i == null) continue;
                    string t = i.GetType().Name;
                    SocialInteractionA soc = i as SocialInteractionA;
                    if (t == "CauldronWaitForHug" || t == "RunTowardsPeepingSimAndShooAway" || (soc != null && s == sWpA && i.InteractionDefinition is SocialInteractionA.Definition
                        && ((SocialInteractionA.Definition)i.InteractionDefinition).ActionKey == "Friendly Hug")) drop.Add(i);
                }
                foreach (InteractionInstance i in drop) { s.InteractionQueue.CancelInteraction(i, false); n++; }
            }
            return n;
        }

        delegate void WpVoidFn();
        static object ForceWrongPicks(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim act = Sim.ActiveActor;
                if (act == null || act.Household == null || !act.InWorld || act.LotCurrent == null || act.LotCurrent != act.LotHome)
                    throw new McpException("wrongpicks_force: needs the active Sim on its home lot");
                if (act.IsSleeping || act.IsAtWork || !act.SimDescription.IsHuman || !act.SimDescription.TeenOrAbove)
                    throw new McpException("wrongpicks_force: the active Sim must be an awake human teen or older, not at work");
                List<Household> homes = new List<Household>();
                foreach (Household h in Household.sHouseholdList)
                    if (!h.IsActive && !h.IsSpecialHousehold && h.LotHome != null && h.LotHome != act.LotHome) homes.Add(h);
                if (homes.Count == 0) throw new McpException("wrongpicks_force: no non-active household with a home lot");
                sWpA = act;
                sWpS = WpMakeGuest(act.LotCurrent, homes);
                sWpP = WpMakeGuest(act.LotCurrent, homes);
                sWpBase = null; sWpAfter = null; sWpPartner = null; sWpShooer = null;
                Dictionary<string, object> r = Util.Obj();
                r["a"] = act.FullName; r["s"] = sWpS.FullName; r["p"] = sWpP.FullName;
                return r;
            }
            if (sWpA == null || sWpS == null || sWpP == null || sWpA.HasBeenDestroyed || sWpS.HasBeenDestroyed || sWpP.HasBeenDestroyed)
                throw new McpException("wrongpicks_force: run op setup first");
            Lot lot = sWpA.LotCurrent;
            if (op == "undo") { Dictionary<string, object> u = Util.Obj(); u["cancelled"] = WpCancel(lot); return u; }
            if (op == "trigger")
            {
                if (lot == null || sWpS.LotCurrent != lot) throw new McpException("wrongpicks_force: the guest " + sWpS.FullName + " is not on the active Sim's lot (setup gate)");
                if (sWpA.IsSleeping || sWpA.IsAtWork) throw new McpException("wrongpicks_force: the active Sim fell asleep or is at work");
                WpCancel(lot);
                sWpBase = (int[])WpCounters().Clone();
                MagicCauldronRegency.CurioslyCompulsiveStore.BuffInstanceCurioslyCompulsive b = new MagicCauldronRegency.CurioslyCompulsiveStore.BuffInstanceCurioslyCompulsive();
                b.mAffectedSim = sWpA;
                b.SetPotionType(MagicCauldronRegency.PotionType.WarmFuzzy);
                MethodInfo cb = b.GetType().GetMethod("PotionCallback", kWpAll);
                if (cb == null) throw new McpException("wrongpicks_force: no PotionCallback");
                ((WpVoidFn)Delegate.CreateDelegate(typeof(WpVoidFn), b, cb))();  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                sWpPartner = WpHolder(lot, "CauldronWaitForHug");  // before the shoo push, which may cancel the wait (see above)
                Type shoo = typeof(Windows).GetNestedType("RunTowardsPeepingSimAndShooAway", kWpAll);
                InteractionDefinition def = shoo == null ? null : shoo.GetField("Singleton", BindingFlags.Static | BindingFlags.Public).GetValue(null) as InteractionDefinition;
                if (def == null) throw new McpException("wrongpicks_force: no RunTowardsPeepingSimAndShooAway.Singleton");
                bool added = sWpS.InteractionQueue.Add(def.CreateInstance(sWpP, sWpS, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                sWpAfter = (int[])WpCounters().Clone();
                sWpShooer = WpHolder(lot, "RunTowardsPeepingSimAndShooAway");
                Dictionary<string, object> t = Util.Obj();
                t["hug_partner"] = sWpPartner == null ? "none" : sWpPartner.FullName;
                t["shooer"] = sWpShooer == null ? "none" : sWpShooer.FullName;
                t["ea_push_added"] = added;
                return t;
            }
            if (op != "read") throw new McpException("wrongpicks_force: op setup|trigger|read|undo");
            if (sWpAfter == null) throw new McpException("wrongpicks_force: run op trigger before read");
            int hw = sWpAfter[kWpHugWould] - sWpBase[kWpHugWould], hf = sWpAfter[kWpHugFixed] - sWpBase[kWpHugFixed];
            int pw = sWpAfter[kWpPeepWould] - sWpBase[kWpPeepWould], pf = sWpAfter[kWpPeepFixed] - sWpBase[kWpPeepFixed];
            int err = sWpAfter[kWpErr] - sWpBase[kWpErr], hn = sWpAfter[kWpHugNone] - sWpBase[kWpHugNone];
            bool partnerOk = sWpPartner != null && sWpPartner != sWpA && sWpPartner.SimDescription.IsHuman && sWpPartner.SimDescription.ChildOrAbove;
            bool shooerOk = sWpShooer != null && sWpShooer.Household == sWpA.Household && sWpShooer.SimDescription.IsHuman && sWpShooer.SimDescription.TeenOrAbove;
            bool? hugOn = ModOn("hugpotionpartner"), peepOn = ModOn("peepshoopick");
            string verdict = err > 0 ? "NOBUG"
                : hw > 0 && hf == 0 && pw > 0 && pf == 0 && sWpShooer == sWpS ? "BROKEN"
                : hf > 0 && hw == 0 && hn == 0 && partnerOk && pf > 0 && pw == 0 && shooerOk ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "wrongpicks force (hug " + (hugOn == true ? "on" : "off") + ", peep " + (peepOn == true ? "on" : "off") + "): drinker " + sWpA.FullName
                + ", hug partner " + (sWpPartner == null ? "none" : sWpPartner.FullName) + " (valid " + partnerOk + "; would " + hw + ", fixed " + hf + ", nobody left " + hn + "); guest "
                + sWpS.FullName + " pushed to shoo, shooer " + (sWpShooer == null ? "none" : sWpShooer.FullName) + " (household " + shooerOk + "; would " + pw
                + ", replaced " + pf + "); errors " + err + "; verdict: " + verdict;
            res["hug_would_29672"] = hw; res["hug_fixed_29673"] = hf; res["hug_none_29674"] = hn; res["peep_would_29675"] = pw; res["peep_fixed_29676"] = pf; res["errors_29678"] = err;
            return res;
        }
    }
}

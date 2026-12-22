using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // feastlateguest_force (repro feastlateguest-force, docs/2117): EA's FeastParty.OnGuestHasArrived freezes a guest's hunger
    // at full even when the party has already been called to eat, so a late guest never eats.
    //   {op: "setup"}   picks an NPC Sim (not selectable, not in the active household, in no feast party, hunger not frozen),
    //                   at home or on a community lot (so EA's greeting in OnGuestHasArrived changes nothing that matters).
    //                   Remembers the hunger value, the greeted state and the counters.
    //   {op: "trigger"} builds a FeastParty object that is in no list (no constructor run: not registered, never saved) with
    //                   the Sim's lot and "already eating" set, and calls EA's own OnGuestHasArrived(sim) on it: the call
    //                   HouseParty.OnRouteToPartySucceeded makes for a guest who arrives after the call to eat.
    //                   The counters are taken right around this synchronous call.
    //   {op: "read"}    line "feastlateguest force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = hunger frozen after the arrival and the would counter up; FIXED = hunger running, set to EA's
    //                   hungry value (below 0) and the fixed counter up.
    //   {op: "undo"}    hunger running again at its old value, the greeting removed if the trigger added it.
    public static partial class Handlers
    {
        static void RegisterForceFeastLateGuest() { Dispatcher.Register("feastlateguest_force", ForceFeastLateGuest); }

        static Sim sFlfSim;
        static Lot sFlfLot;
        static bool sFlfWasGreeted, sFlfTriggered, sFlfDisabledAfter;
        static float sFlfOldValue, sFlfValueAfter;
        static int[] sFlfBase, sFlfAfter;
        const int kFlfWould = 27404, kFlfNpc = 27405, kFlfHh = 27406, kFlfErr = 27407;
        const BindingFlags kFlfInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] FlfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFlfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo FlfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kFlfInst);
            if (f == null) throw new McpException("feastlateguest_force: field " + t.Name + "." + name + " not found");
            return f;
        }

        static bool FlfDisabled(Motive m) { return (bool)FlfField(typeof(Motive), "mInstanceDisabled").GetValue(m); }

        static Motive FlfHunger(Sim s) { return s.Motives == null ? null : s.Motives.GetMotive(CommodityKind.Hunger); }

        static object ForceFeastLateGuest(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                FlfUndo();
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || s.SimDescription.ChildOrBelow || s.Household == null || s.Household == Household.ActiveHousehold || s.LotCurrent == null) continue;
                    if (!(s.LotCurrent == s.LotHome || s.LotCurrent.IsCommunityLot)) continue;
                    Motive m = FlfHunger(s);
                    if (m == null || FlfDisabled(m) || s.GetSituationOfType<FeastParty>() != null) continue;
                    pick = s;
                    if (s.LotCurrent == s.LotHome) break; // at home is the best case; a community lot is the fallback
                }
                if (pick == null) throw new McpException("feastlateguest_force: no NPC Sim at home or on a community lot with a running hunger motive");
                sFlfSim = pick;
                sFlfLot = pick.LotCurrent;
                sFlfWasGreeted = pick.IsGreetedOnLot(sFlfLot);
                sFlfOldValue = FlfHunger(pick).Value;
                sFlfBase = (int[])FlfCounters().Clone();
                sFlfAfter = null;
                sFlfTriggered = false;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["lot"] = sFlfLot.Name; r["hunger"] = sFlfOldValue;
                return r;
            }
            if (op == "undo") { bool had = sFlfTriggered; FlfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sFlfSim == null || sFlfBase == null || sFlfSim.HasBeenDestroyed) throw new McpException("feastlateguest_force: run op setup first");
            if (op == "trigger")
            {
                Motive m = FlfHunger(sFlfSim);
                if (m == null) throw new McpException("feastlateguest_force: the Sim lost its hunger motive");
                FeastParty party = (FeastParty)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(FeastParty));
                FlfField(typeof(RootSituation), "mLot").SetValue(party, sFlfLot);
                party.SomeGuestsHaveArrived = true; // EA's "party began" event (which needs a host) is not sent
                FlfField(typeof(FeastParty), "mStartedEating").SetValue(party, true);
                sFlfTriggered = true;
                sFlfBase = (int[])FlfCounters().Clone(); // deltas of this one synchronous call only
                party.OnGuestHasArrived(sFlfSim);
                sFlfAfter = (int[])FlfCounters().Clone();
                sFlfDisabledAfter = FlfDisabled(m);
                sFlfValueAfter = m.Value;
                Dictionary<string, object> t = Util.Obj();
                t["hunger_frozen"] = sFlfDisabledAfter; t["hunger"] = sFlfValueAfter;
                return t;
            }
            if (op != "read") throw new McpException("feastlateguest_force: op setup|trigger|read|undo");
            if (sFlfAfter == null) throw new McpException("feastlateguest_force: run op trigger before read");
            int[] c = sFlfAfter;
            int would = c[kFlfWould] - sFlfBase[kFlfWould], npc = c[kFlfNpc] - sFlfBase[kFlfNpc], hh = c[kFlfHh] - sFlfBase[kFlfHh], err = c[kFlfErr] - sFlfBase[kFlfErr];
            bool? on = ModOn("feastlateguest");
            string verdict = err > 0 ? "NOBUG" : sFlfDisabledAfter && would > 0 && npc + hh == 0 ? "BROKEN"
                : !sFlfDisabledAfter && sFlfValueAfter < 0f && npc + hh > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "feastlateguest force (switch " + (on == true ? "on" : "off") + "): " + sFlfSim.FullName + " arrived at a feast already eating, hunger "
                + (sFlfDisabledAfter ? "frozen" : "running") + " at " + Math.Round(sFlfValueAfter) + " (was " + Math.Round(sFlfOldValue) + "); late arrival seen and EA's freeze kept "
                + would + ", hunger released " + (npc + hh) + ", errors " + err + "; verdict: " + verdict;
            res["would_27404"] = would; res["fixed_npc_27405"] = npc; res["fixed_hh_27406"] = hh; res["errors_27407"] = err;
            return res;
        }

        static void FlfUndo()
        {
            if (sFlfTriggered && sFlfSim != null && !sFlfSim.HasBeenDestroyed)
            {
                Motive m = FlfHunger(sFlfSim);
                if (m != null) { m.EnableMotive(); m.Value = sFlfOldValue; }
                if (!sFlfWasGreeted && sFlfLot != null) sFlfSim.RemoveSimGreetedOnLot(sFlfLot);
            }
            sFlfTriggered = false;
        }
    }
}

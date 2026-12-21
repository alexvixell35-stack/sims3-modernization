using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // butlercookpath_force (repro butlercookpath-force, docs/2493): test set-up only.
    //   {op: "request"}: EA's Butler.MakeServiceRequest for the active household's home lot (a player's hire), unless one works there.
    //   {op: "status"}: ready = a ButlerSituation on that lot with its butler on the lot.
    //   {op: "setup"}: the household's teen-or-older Sims at home get hunger -30 (below Butler.MinHungerBeforeStartCooking),
    //     the butler's cooldown (mTimeLastCooked) is moved back, a running ButlerCook ends (EA's ParentsReturn) and the counters
    //     are noted. Fails when no Sim would be cooked for or the lot already has as many servings.
    //   {op: "trigger"}: EA's Babysitting.CheckForChild once for that butler (a fresh Babysitting step on EA's situation; the
    //     10 sim-minute alarm runs the same body).
    //   {op: "read"}: the line with the butler's state and the counter deltas since setup.
    public static partial class Handlers
    {
        static void RegisterForceButlerCookPath() { Dispatcher.Register("butlercookpath_force", ForceButlerCookPath); }

        static int[] sBcpBase;
        static string sBcpState = "";
        static bool sBcpRan;
        static readonly int[] kBcpSlots = { 14080, 13151, 13150, 13154 };
        static readonly string[] kBcpNames = { "would", "fixed", "checks", "errors" };

        static ButlerSituation BcpButler(Lot lot)
        {
            foreach (ButlerSituation b in Situation.GetSituations<ButlerSituation>())
                if (b != null && !b.SituationExited && b.Lot == lot && b.Worker != null) return b;
            return null;
        }

        static object ForceButlerCookPath(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Household hh = Household.ActiveHousehold;
            Lot lot = hh == null ? null : hh.LotHome;
            if (lot == null) throw new McpException("butlercookpath_force: the active household has no home lot");
            Dictionary<string, object> r = Util.Obj();
            ButlerSituation b = BcpButler(lot);
            if (op == "request")
            {
                if (b == null)
                {
                    if (Butler.Instance == null) throw new McpException("butlercookpath_force request: no Butler service in this game (Late Night not loaded)");
                    Sim req = Util.ActiveSim();
                    Butler.Instance.MakeServiceRequest(lot, true, req == null ? Sims3.SimIFace.ObjectGuid.InvalidObjectGuid : req.ObjectId, true);
                }
                r["requested"] = b == null;
                return r;
            }
            if (op == "status")
            {
                r["ready"] = b != null && b.Worker.LotCurrent == lot && b.Child != null;
                r["state"] = b == null || b.Child == null ? "none" : b.Child.GetType().Name;
                return r;
            }
            if (b == null || b.Worker.LotCurrent != lot) throw new McpException("butlercookpath_force " + op + ": no butler working on " + lot.Name);
            if (op == "setup")
            {
                if (b.Child is ButlerSituation.ButlerCook) b.ParentsReturn();
                int n = 0;
                foreach (Sim s in Babysitter.GetExtendedHouseholdSims(lot))
                {
                    if (s == null || s.IsPet || s.SimDescription.ChildOrBelow || !s.IsAtHome) continue;
                    s.Motives.SetValue(CommodityKind.Hunger, -30f);
                    n++;
                }
                if (n == 0) throw new McpException("butlercookpath_force setup: no teen or older Sim of the household at home");
                FieldInfo last = typeof(ButlerSituation).GetField("mTimeLastCooked", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (last == null) throw new McpException("butlercookpath_force setup: ButlerSituation.mTimeLastCooked not found");
                last.SetValue(b, SimClock.ElapsedTime(TimeUnit.Minutes) - 10000f);
                int food = Babysitter.NumFoodOnLot(b.Worker, Quality.Neutral);
                if (food >= n) throw new McpException("butlercookpath_force setup: " + food + " servings on the lot for " + n + " hungry Sims");
                b.Worker.InteractionQueue.CancelAllInteractions();
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 14080) throw new McpException("butlercookpath_force setup: ts3fixes counters missing or too short");
                sBcpBase = new int[kBcpSlots.Length];
                for (int i = 0; i < kBcpSlots.Length; i++) sBcpBase[i] = c[kBcpSlots[i]];
                sBcpRan = false;
                r["hungry"] = n;
                r["food"] = food;
                return r;
            }
            if (op == "trigger")
            {
                if (sBcpBase == null) throw new McpException("butlercookpath_force trigger: no setup");
                new BabysitterSituationBase.Babysitting(b).CheckForChild();
                sBcpState = b.Child == null ? "none" : b.Child.GetType().Name;
                sBcpRan = true;
                r["state"] = sBcpState;
                return r;
            }
            if (op != "read") throw new McpException("butlercookpath_force: op must be request, status, setup, trigger or read");
            if (!sBcpRan) throw new McpException("butlercookpath_force read: no trigger since setup");
            bool? on = ModOn("butlercookpath");
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            int[] d = new int[kBcpSlots.Length];
            for (int i = 0; i < kBcpSlots.Length; i++)
            {
                d[i] = cc[kBcpSlots[i]] - sBcpBase[i];
                r[kBcpNames[i]] = d[i];
                deltas += (i == 0 ? "" : ", ") + kBcpNames[i] + " +" + d[i];
            }
            bool cooking = sBcpState == "ButlerCook";
            // BROKEN: hungry adults, no meal started (EA's static path only feeds children); FIXED: the butler's own meal.
            string verdict = cooking && d[1] > 0 ? "FIXED" : !cooking && (d[0] > 0 || d[2] > 0) ? "BROKEN" : "NOBUG";
            r["line"] = "butlercookpath force (switch " + (on == true ? "on" : "off") + "): butler state " + sBcpState + " after the check, " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}

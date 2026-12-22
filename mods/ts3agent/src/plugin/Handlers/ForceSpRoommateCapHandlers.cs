using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.StoryProgression;

namespace Ts3Agent
{
    // sproommatecap_force (repro sproommatecap-force, docs/4002): EA's AddRoommate.IsValid only checks that a spec and a lot
    // are set, so an action aimed at the active household's apartment (the constructor's precedence slip) or at a household
    // already at EA's cap is valid.
    //   {op: "setup"}   builds an AddRoommate with EA's constructor (its own pick is replaced) and points it at the active
    //                   household and its home lot, the state the constructor's "|| IsApartmentLot" branch produces for a
    //                   player living in an apartment. Nothing in the world changes; the action is never executed.
    //   {op: "trigger"} EA's AddRoommate.IsValid once (the test TryOneAction makes while scoring and before Execute).
    //   {op: "read"}    line "sproommatecap force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = IsValid true, would counter up; FIXED = IsValid false, "active or travel" counter up.
    //   {op: "undo"}    drops the action.
    public static partial class Handlers
    {
        static void RegisterForceSpRoommateCap() { Dispatcher.Register("sproommatecap_force", ForceSpRoommateCap); }

        static StoryAction sRcpAct;
        static int[] sRcpBase, sRcpAfter;
        static bool sRcpValid;
        const int kRcpWould = 37620, kRcpPlayed = 37621, kRcpCap = 37622, kRcpLot = 37623, kRcpErr = 37624;

        static int[] RcpCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRcpErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceSpRoommateCap(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sRcpAct = null;
                Household act = Household.ActiveHousehold;
                if (act == null || act.LotHome == null) throw new McpException("sproommatecap_force: no active household with a home lot");
                const BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                Type t = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.AddRoommate");
                FieldInfo fh = t == null ? null : t.GetField("mHousehold", all), fl = t == null ? null : t.GetField("mLot", all), fs = t == null ? null : t.GetField("mSimCreationSpec", all);
                if (fh == null || fl == null || fs == null) throw new McpException("sproommatecap_force: AddRoommate or its fields not found");
                StoryAction x = (StoryAction)Activator.CreateInstance(t, new object[] { new ActionTuning("AddRoommate", 1f, -1) });
                fh.SetValue(x, act);
                fl.SetValue(x, act.LotHome);
                if (fs.GetValue(x) == null) fs.SetValue(x, new SimUtils.SimCreationSpec());
                sRcpAct = x;
                sRcpBase = (int[])RcpCounters().Clone(); sRcpAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["household"] = act.Name; r["apartment"] = act.LotHome.IsApartmentLot;
                return r;
            }
            if (op == "undo") { bool had = sRcpAct != null; sRcpAct = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sRcpAct == null || sRcpBase == null) throw new McpException("sproommatecap_force: run op setup first");
            if (op == "trigger")
            {
                sRcpBase = (int[])RcpCounters().Clone();
                sRcpValid = sRcpAct.IsValid();
                sRcpAfter = (int[])RcpCounters().Clone();
                Dictionary<string, object> t2 = Util.Obj();
                t2["valid"] = sRcpValid;
                return t2;
            }
            if (op != "read") throw new McpException("sproommatecap_force: op setup|trigger|read|undo");
            if (sRcpAfter == null) throw new McpException("sproommatecap_force: run op trigger before read");
            int would = sRcpAfter[kRcpWould] - sRcpBase[kRcpWould], played = sRcpAfter[kRcpPlayed] - sRcpBase[kRcpPlayed], err = sRcpAfter[kRcpErr] - sRcpBase[kRcpErr];
            int other = sRcpAfter[kRcpCap] - sRcpBase[kRcpCap] + sRcpAfter[kRcpLot] - sRcpBase[kRcpLot];
            bool? on = ModOn("sproommatecap");
            string verdict = err > 0 ? "NOBUG" : sRcpValid && would > 0 && played == 0 ? "BROKEN" : !sRcpValid && played > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "sproommatecap force (switch " + (on == true ? "on" : "off") + "): AddRoommate aimed at the active household, IsValid = " + sRcpValid
                + "; would " + would + ", refused active " + played + ", refused other " + other + ", errors " + err + "; verdict: " + verdict;
            res["would_37620"] = would; res["fixed_37621"] = played; res["errors_37624"] = err;
            return res;
        }
    }
}

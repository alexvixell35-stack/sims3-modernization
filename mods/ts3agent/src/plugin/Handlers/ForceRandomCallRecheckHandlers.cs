using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Objects.Electronics;

namespace Ts3Agent
{
    // randomcallrecheck_force (repro randomcallrecheck-force, docs/3604): a random chat call whose caller is gone when it is picked up.
    //   {op: "setup"}   builds EA's Phone.RandomChatCall (callee the active Sim) with a stand-alone caller record that is dead and
    //                   has no household (a SimDescription made without its constructor: never added to a household, a
    //                   relationship or the world). The call is not placed on any phone, so nothing rings and nothing changes.
    //   {op: "trigger"} EA's PhoneCall.Pickup on it, the step Phone.AnswerCall runs when the phone is picked up.
    //   {op: "read"}    line "randomcallrecheck force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = picked up (Pickup true) and would counted; FIXED = hung up (Pickup false, call no longer
    //                   pending) and fixed counted.
    public static partial class Handlers
    {
        static void RegisterForceRandomCallRecheck() { Dispatcher.Register("randomcallrecheck_force", ForceRandomCallRecheck); }

        static PhoneCall sRcfCall;
        static bool sRcfResult, sRcfPending;
        static int[] sRcfBase, sRcfAfter;
        const int kRcfWould = 35240, kRcfFixed = 35241, kRcfErr = 35242;
        const BindingFlags kRcfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] RcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRcfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceRandomCallRecheck(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim active = Sim.ActiveActor;
                if (active == null || active.SimDescription == null) throw new McpException("randomcallrecheck_force: no active Sim");
                SimDescription caller = (SimDescription)FormatterServices.GetUninitializedObject(typeof(SimDescription));
                FieldInfo death = typeof(SimDescription).GetField("mDeathStyle", kRcfAll);
                FieldInfo valid = typeof(SimDescription).GetField("mIsValidDescription", kRcfAll);
                if (death == null || valid == null) throw new McpException("randomcallrecheck_force: SimDescription.mDeathStyle / mIsValidDescription not found");
                SimDescription.DeathType dt = SimDescription.DeathType.None;
                foreach (SimDescription.DeathType v in Enum.GetValues(typeof(SimDescription.DeathType))) if (v != SimDescription.DeathType.None) { dt = v; break; }
                death.SetValue(caller, dt);
                valid.SetValue(caller, true);
                Type chat = typeof(Phone).GetNestedType("RandomChatCall", kRcfAll);
                if (chat == null) throw new McpException("randomcallrecheck_force: Phone.RandomChatCall not found");
                ConstructorInfo ctor = chat.GetConstructor(kRcfAll, null, new Type[] { typeof(Sim), typeof(SimDescription) }, null);
                if (ctor == null) throw new McpException("randomcallrecheck_force: RandomChatCall(Sim, SimDescription) not found");
                sRcfCall = (PhoneCall)ctor.Invoke(new object[] { active, caller });
                sRcfBase = null; sRcfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["callee"] = active.FullName; r["callerDead"] = caller.IsDead; r["callerHousehold"] = caller.Household != null; r["pending"] = sRcfCall.IsPending;
                return r;
            }
            if (sRcfCall == null) throw new McpException("randomcallrecheck_force: run op setup first");
            if (op == "trigger")
            {
                sRcfBase = (int[])RcfCounters().Clone();
                sRcfResult = sRcfCall.Pickup();
                sRcfPending = sRcfCall.IsPending;
                sRcfAfter = (int[])RcfCounters().Clone();
                sRcfCall.Abort(false);  // never left half-done: the call is on no phone, so this only sets its status
                Dictionary<string, object> t = Util.Obj(); t["pickedUp"] = sRcfResult; return t;
            }
            if (op != "read") throw new McpException("randomcallrecheck_force: op setup|trigger|read");
            if (sRcfAfter == null) throw new McpException("randomcallrecheck_force: run op trigger before read");
            int[] c = sRcfAfter;
            int would = c[kRcfWould] - sRcfBase[kRcfWould], fix = c[kRcfFixed] - sRcfBase[kRcfFixed], err = c[kRcfErr] - sRcfBase[kRcfErr];
            bool? on = ModOn("randomcallrecheck");
            string verdict = err > 0 ? "NOBUG" : sRcfResult && would > 0 ? "BROKEN" : !sRcfResult && !sRcfPending && fix > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "randomcallrecheck force (switch " + (on == true ? "on" : "off") + "): random chat call, caller dead with no household; Pickup = "
                + sRcfResult + "; would " + would + ", hung up " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_35240"] = would; res["fixed_35241"] = fix; res["errors_35242"] = err;
            return res;
        }
    }
}

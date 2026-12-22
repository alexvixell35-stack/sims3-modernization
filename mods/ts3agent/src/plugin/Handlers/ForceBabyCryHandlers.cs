using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // babycry_force (repro babycry-force, docs/4101): EA's crying alarm keeps the lot-wide cry after the last lot cause clears
    // (IdleManager.StopCrying), and the store baby swing's own alarm survives StopChildCrying when another cause is set.
    //   {op: "setup"}   picks a baby or toddler in the world (else the Sim make_sim made, "@made"); clears its crying state.
    //   {op: "trigger"} EA's own calls, synchronously, on that Sim:
    //                   room case: StartCrying(HungryWarning), StartCrying(Hungry) (Lot alarm), StopCrying(Hungry);
    //                   swing case: StartCrying(Smelly), new BabySwing.InSwingPosture(child), StartGenericCrying (the swing's
    //                   nauseous cry: Hungry + StolenCandy, swing alarm), StopChildCrying (what its OnExitPosture runs).
    //                   Then the crying state is cleared again (causes none, alarm removed, Cry parameter no).
    //   {op: "read"}    line "babycry force (room on|off, swing on|off): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceBabyCry() { Dispatcher.Register("babycry_force", ForceBabyCry); }

        static Sim sBcfSim;
        static int[] sBcfBase, sBcfAfter;
        static string sBcfLeft = "";
        const int kBcfRoom = 38210, kBcfSwing = 38211, kBcfWouldRoom = 38212, kBcfWouldSwing = 38213, kBcfErr = 38214;

        static int[] BcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kBcfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void BcfClear(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.IdleManager == null) return;
            s.IdleManager.cryingCauses = IdleManager.CryingReasons.None;
            if (s.CryingAlarm != AlarmHandle.kInvalidHandle) { s.RemoveAlarm(s.CryingAlarm); s.CryingAlarm = AlarmHandle.kInvalidHandle; }
            s.IdleManager.StopCrying(IdleManager.CryingReasons.None); // EA's own "no cause left" path: Cry parameter no
        }

        static object ForceBabyCry(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.ToddlerOrBelow && s.IdleManager != null) { pick = s; break; }
                if (pick == null && sMade != null && !sMade.HasBeenDestroyed && sMade.SimDescription.ToddlerOrBelow) pick = sMade;
                if (pick == null) throw new McpException("babycry_force: no baby or toddler in the world (make_sim {age: Toddler} first)");
                sBcfSim = pick;
                BcfClear(pick);
                sBcfBase = (int[])BcfCounters().Clone(); sBcfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["age"] = pick.SimDescription.Age.ToString();
                return r;
            }
            if (sBcfSim == null || sBcfBase == null) throw new McpException("babycry_force: run op setup first");
            if (op == "trigger")
            {
                Sim t = sBcfSim;
                IdleManager im = t.IdleManager;
                sBcfBase = (int[])BcfCounters().Clone();
                try
                {
                    im.StartCrying(IdleManager.CryingReasons.HungryWarning);
                    im.StartCrying(IdleManager.CryingReasons.Hungry);
                    im.StopCrying(IdleManager.CryingReasons.Hungry);
                    string room = im.cryingCauses + (t.CryingAlarm != AlarmHandle.kInvalidHandle ? " alarm" : " no alarm");
                    BcfClear(t);
                    im.StartCrying(IdleManager.CryingReasons.Smelly);
                    BabySwing.InSwingPosture swing = new BabySwing.InSwingPosture(t, null, null);
                    swing.StartGenericCrying(t);
                    swing.StopChildCrying();
                    sBcfLeft = "room case left " + room + ", swing case left " + im.cryingCauses + (t.CryingAlarm != AlarmHandle.kInvalidHandle ? " alarm" : " no alarm");
                }
                finally
                {
                    sBcfAfter = (int[])BcfCounters().Clone();
                    BcfClear(t);
                }
                Dictionary<string, object> tr = Util.Obj();
                tr["left"] = sBcfLeft;
                return tr;
            }
            if (op != "read") throw new McpException("babycry_force: op setup|trigger|read");
            if (sBcfAfter == null) throw new McpException("babycry_force: run op trigger before read");
            int[] c = sBcfAfter, b = sBcfBase;
            int wr = c[kBcfWouldRoom] - b[kBcfWouldRoom], ws = c[kBcfWouldSwing] - b[kBcfWouldSwing], fr = c[kBcfRoom] - b[kBcfRoom], fs = c[kBcfSwing] - b[kBcfSwing], err = c[kBcfErr] - b[kBcfErr];
            bool? onRoom = ModOn("cryroomdrop"), onSwing = ModOn("swingcryalarm");
            string verdict = err > 0 ? "NOBUG" : wr >= 1 && ws >= 1 && fr + fs == 0 ? "BROKEN" : fr >= 1 && fs >= 1 && wr + ws == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "babycry force (room " + (onRoom == true ? "on" : "off") + ", swing " + (onSwing == true ? "on" : "off") + "): " + sBcfSim.FullName
                + "; " + sBcfLeft + "; would room " + wr + ", would swing " + ws + ", fixed room " + fr + ", fixed swing " + fs + ", errors " + err + "; verdict: " + verdict;
            res["would_room_38212"] = wr; res["would_swing_38213"] = ws; res["fixed_room_38210"] = fr; res["fixed_swing_38211"] = fs; res["errors_38214"] = err;
            return res;
        }
    }
}

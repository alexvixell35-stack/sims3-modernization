using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Agent
{
    // relookup_force (repro relookup-force, docs/2974): four questions that EA works out again each time. Every part asks EA's own method, so the
    // same call runs with and without the fixes. The answers with the switches off are kept, and the answers with them on must be the same.
    //   tomb       "in a tomb or fogged room?" for up to 3000 objects, 3 times; the forbidden doors of every lot, 20 times
    //   home       a script object of one class made 400 times
    //   household  "is a Sim of the household there or on the way?" for every lot and rabbit hole, 5 times
    //   panel      200 changes of the needs of one household Sim in one tick, and one more a second later, which must arrive
    //   {op: "run"}    run it with the switches off first
    //   {op: "read"}   the result
    public static partial class Handlers
    {
        delegate void RlForbid(Route r, Lot lot, RoomConnectionObject door, Stairs stairs);
        delegate IScriptLogic RlLogic(string name);
        delegate bool RlHere(IMetaObject venue);
        static Dictionary<string, object> sRl;
        static readonly float[] sRlOffMs = new float[4];
        static readonly Dictionary<ulong, bool> sRlOff = new Dictionary<ulong, bool>();
        static int sRlSame, sRlOther;

        static void RegisterForceRepeatedLookup() { Dispatcher.Register("relookup_force", ForceRepeatedLookup); }

        // key: which question about which object
        static void RlAnswer(bool on, ulong key, bool yes)
        {
            bool was;
            if (!on) sRlOff[key] = yes;
            else if (sRlOff.TryGetValue(key, out was)) { if (was == yes) sRlSame++; else sRlOther++; }
        }

        static float RlTomb(bool on)
        {
            RlForbid forbid = (RlForbid)Delegate.CreateDelegate(typeof(RlForbid), typeof(TombRoomManager).GetMethod("AddForbiddenPortalsToRouteForLot", BindingFlags.Static | BindingFlags.NonPublic));  // bind-ok: EA's method, swapped or not
            List<GameObject> obj = new List<GameObject>();
            foreach (GameObject o in Queries.GetObjects<GameObject>()) if (!(o is Sim) && !(o is Lot) && o.LotCurrent != null && !o.LotCurrent.IsWorldLot && obj.Count < 3000) obj.Add(o);
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int round = 0; round < 3; round++)
                foreach (GameObject o in obj)
                {
                    bool tomb = TombRoomManager.IsObjectInATombOrHiddenRoom(o, false), fog = TombRoomManager.IsObjectInAFoggedRoom(o, true);
                    if (round != 2) continue;
                    RlAnswer(on, o.ObjectId.Value * 4 + 1, tomb);
                    RlAnswer(on, o.ObjectId.Value * 4 + 2, fog);
                }
            Route r = Sim.ActiveActor.CreateRoute();
            foreach (Lot l in LotManager.AllLots) for (int i = 0; i < 20; i++) forbid(r, l, null, null);
            float ms = w.GetElapsedTimeFloat() / 1000f;
            w.Dispose();
            return ms;
        }

        static float RlHome()
        {
            object proxy = Simulator.GetTask(Sim.ActiveActor.ObjectId);
            RlLogic make = (RlLogic)Delegate.CreateDelegate(typeof(RlLogic), proxy, typeof(ScriptCore.ScriptProxy).GetMethod("TryCreateLogic", BindingFlags.Instance | BindingFlags.NonPublic));  // bind-ok: EA's method, swapped or not
            string name = typeof(Sims3.Gameplay.Objects.Decorations.Rug).FullName;
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int i = 0; i < 400; i++)
            {
                IScriptLogic made = make(name);
                if (made == null || made.GetType().FullName != name) throw new McpException("no object of the class " + name);
            }
            float ms = w.GetElapsedTimeFloat() / 1000f;
            w.Dispose();
            return ms;
        }

        static float RlHousehold(bool on)
        {
            RlHere here = (RlHere)Delegate.CreateDelegate(typeof(RlHere), typeof(MetaAutonomyTuning).GetMethod("IsSomeActiveHouseholdSimAtTheVenueInternal", BindingFlags.Static | BindingFlags.NonPublic));  // bind-ok: EA's method, swapped or not
            List<IMetaObject> at = new List<IMetaObject>();
            foreach (Lot l in LotManager.AllLots) at.Add(l);
            foreach (RabbitHole h in Queries.GetObjects<RabbitHole>()) at.Add(h);
            bool[] yes = new bool[at.Count];
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int round = 0; round < 5; round++) for (int i = 0; i < yes.Length; i++) yes[i] = here(at[i]);
            float ms = w.GetElapsedTimeFloat() / 1000f;
            w.Dispose();
            // Sims move between the two runs: the answer is checked against EA's own two tests here and now
            for (int i = 0; i < yes.Length; i++)
            {
                bool ea = false;
                foreach (Sim s in Household.ActiveHousehold.AllActors) ea |= at[i].IsActorHereOrComingHere(s);
                if (ea == yes[i]) sRlSame++; else sRlOther++;
            }
            return ms;
        }

        static string sRlFun = "";
        static float RlPanel(out bool arrived)
        {
            SimInfo info = null;
            foreach (SimInfo i in Sims3.UI.Responder.Instance.HudModel.GetHouseholdSims()) if (i.mIsCurrent) info = i;
            if (info == null) throw new McpException("no panel data of the active Sim");
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int i = 0; i < 200; i++) info.OnMotivesChanged();
            float ms = w.GetElapsedTimeFloat() / 1000f;
            w.Dispose();
            // the panel shows the bar's own scale (UIValue), not the need's value
            Motives m = Sim.ActiveActor.Motives;
            Motive fun = m.GetMotive(CommodityKind.Fun);
            if (fun == null) throw new McpException("the active Sim has no fun");
            float before = fun.UIValue;
            m.SetValue(CommodityKind.Fun, m.GetValue(CommodityKind.Fun) > 0f ? -40f : 40f);
            for (int i = 0; i < 3; i++) { Ticks(40); info.OnMotivesChanged(); }
            float shown = info.mMotives[(int)MotiveID.Fun].mValue;
            arrived = Math.Abs(shown - fun.UIValue) < 15f && Math.Abs(shown - before) > 15f;
            sRlFun = "fun " + before.ToString("F0") + " to " + fun.UIValue.ToString("F0") + " (value " + fun.Value.ToString("F0") + "), panel " + shown.ToString("F0") + ", " + info.mName;
            return ms;
        }

        static void RlRun(Dictionary<string, object> r)
        {
            bool on = ModOn("tombskip") == true;
            sRlSame = sRlOther = 0;
            if (!on) sRlOff.Clear();
            float[] ms = new float[4];
            ms[0] = RlTomb(on); Simulator.Sleep(0u);
            ms[1] = RlHome(); Simulator.Sleep(0u);
            ms[2] = RlHousehold(on); Simulator.Sleep(0u);
            bool arrived;
            ms[3] = RlPanel(out arrived);
            string[] name = { "tomb", "home", "household", "panel" };
            StringBuilder b = new StringBuilder();
            bool fast = true;
            for (int i = 0; i < 4; i++)
            {
                b.Append(name[i]).Append(' ').Append(ms[i].ToString("F1")).Append(" ms");
                if (!on) sRlOffMs[i] = ms[i];
                else { b.Append(" (off ").Append(sRlOffMs[i].ToString("F1")).Append(")"); fast &= ms[i] < sRlOffMs[i] * 0.7f; }
                b.Append("; ");
            }
            r["line"] = b.ToString() + "answers the same " + sRlSame + ", others " + sRlOther + "; the last change of the needs reached the panel: " + (arrived ? "yes" : "NO") + " (" + sRlFun + ")";
            if (on && sRlOff.Count == 0) throw new McpException("run it with the switches off first");
            r["ok"] = on && fast && sRlOther == 0 && arrived;
        }

        static object ForceRepeatedLookup(Args a)
        {
            if (a.Str("op", "read") == "run")
            {
                RequireLive();
                if (sRl != null && !sRl.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sRl = Util.Obj();
                RunAsync("relookup_force", delegate
                {
                    try { RlRun(r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sRl == null) throw new McpException("not started");
            if (!sRl.ContainsKey("done")) throw new McpException("still running");
            if (sRl.ContainsKey("error")) throw new McpException((string)sRl["error"]);
            return "repeated look-ups force (switch " + (ModOn("tombskip") == true ? "on" : "off") + "): " + sRl["line"] + "; verdict: " + ((bool)sRl["ok"] ? "FIXED" : "BROKEN");
        }
    }
}

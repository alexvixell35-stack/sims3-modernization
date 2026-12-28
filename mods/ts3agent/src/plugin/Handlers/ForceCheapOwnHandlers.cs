using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Interfaces;

namespace Ts3Agent
{
    // Repro for docs/960 §4.2-4.3 (our own watchdog and horseshoe passes without a search over every object of the world).
    // cheapown_force: the pass's own list of Sims and courts against the full world search, and the time of both. The court is read three times:
    //   a Sim has "Join" in the queue, a Sim is in the court's player queue with no interaction left, nobody plays. All is put back.
    // Line: "cheapown force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        static void RegisterForceCheapOwn() { Dispatcher.Register("cheapown_force", ForceCheapOwn); }

        // op make: a court from the catalog, placed near the Sim when the town has none. It stays: a second make finds it.
        static object FcoMake(Sim me)
        {
            Dictionary<string, object> r = Util.Obj();
            if (Sims3.Gameplay.Queries.GetObjects<HorseshoeCourt>().Length > 0) { r["court"] = "the town has one"; return r; }
            string seen = "";
            foreach (BuildBuyProduct p in SortedCatalog())
            {
                string n = p.CatalogName ?? "";
                if (n.ToLowerInvariant().IndexOf("horseshoe", StringComparison.Ordinal) < 0) continue;
                seen += n + "; ";
                IGameObject o = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey);
                if (o == null) continue;
                if (!(o is HorseshoeCourt)) { o.Destroy(); continue; }
                o.SetPosition(me.Position + new Vector3(4f, 0f, 4f));
                o.AddToWorld();
                r["court"] = "made from " + n;
                return r;
            }
            throw new McpException("setup: no horseshoe court in the catalog (" + seen + ")");
        }

        static bool FcoHas(MethodInfo courts, HorseshoeCourt court)
        {
            foreach (object o in (IEnumerable)courts.Invoke(null, null)) if (ReferenceEquals(o, court)) return true;  // our own method, not a hooked one
            return false;
        }

        static object ForceCheapOwn(Args a)
        {
            RequireLive();
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Sim me = PlumbBob.SelectedActor;
            if (me == null) throw new McpException("setup: no selected Sim");
            string op = a.Str("op", "run");
            if (op == "make") return FcoMake(me);
            if (op != "run") throw new McpException("op: make | run");
            Type f = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { Type t = asm.GetType("Ts3Fixes.Fixes", false); if (t != null) f = t; }
            if (f == null) throw new McpException("setup: ts3fixes is not loaded");
            MethodInfo sims = f.GetMethod("WatchdogSims", all), courts = f.GetMethod("HsCourts", all);
            HorseshoeCourt[] full = Sims3.Gameplay.Queries.GetObjects<HorseshoeCourt>();
            if (full.Length == 0) throw new McpException("setup: this town has no horseshoe court");
            HorseshoeCourt court = full[0];
            Queue<Sim> q = (Queue<Sim>)typeof(HorseshoeCourt).GetField("mPlayerQueue", all).GetValue(court);
            if (q.Count != 0) throw new McpException("setup: somebody plays at the court");
            bool on = ModOn("watchdogactors") == true && ModOn("horseshoeactors") == true;

            List<Sim> got = new List<Sim>((Sim[])sims.Invoke(null, null));
            int missed = 0, extra = 0, town = 0;
            List<Sim> real = new List<Sim>(Sims3.Gameplay.Queries.GetObjects<Sim>());
            foreach (Sim s in real) if (s.LotCurrent != null && s.InWorld && !s.HasBeenDestroyed) { town++; if (!got.Contains(s)) missed++; }
            foreach (Sim s in got) if (s == null || !real.Contains(s)) extra++;

            Type join = typeof(HorseshoeCourt).GetNestedType("Join", all);
            InteractionDefinition def = (InteractionDefinition)join.GetField("Singleton", all).GetValue(null);
            InteractionInstance i = def.CreateInstance(court, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            bool coming, left, gone;
            me.InteractionQueue.CancelAllInteractions();
            bool queued = me.InteractionQueue.Add(i);
            coming = FcoHas(courts, court);
            q.Enqueue(me);
            FcoHas(courts, court);              // the pass that sees the player
            me.InteractionQueue.CancelAllInteractions();
            left = FcoHas(courts, court);       // the player has no interaction left or only a cancelled one
            q.Clear();
            FcoHas(courts, court);
            FcoHas(courts, court);
            gone = true;
            foreach (InteractionInstance x in me.InteractionQueue.InteractionList) if (x.Target == court) gone = false;
            bool idle = FcoHas(courts, court);

            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int k = 0; k < 50; k++) sims.Invoke(null, null);
            float usSims = w.GetElapsedTimeFloat() / 50f;
            w.Restart();
            for (int k = 0; k < 50; k++) courts.Invoke(null, null);
            float usCourts = w.GetElapsedTimeFloat() / 50f;
            w.Dispose();
            bool same = missed == 0 && extra == 0 && queued && coming && left;
            bool fast = usSims < 500f && usCourts < 500f;
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "cheapown force (switch " + (on ? "on" : "off") + "): Sims missed " + missed + " of " + town + ", extra " + extra + "; court found: player coming " + (coming ? "yes" : "no") + ", player gone " + (left ? "yes" : "no")
                + ", nobody " + (idle ? "yes" : "no") + (gone ? "" : " (the cancelled order is still in the queue)") + "; Sims " + usSims.ToString("0") + " us, courts " + usCourts.ToString("0") + " us; verdict: " + (!same ? "NOBUG" : on ? (fast ? "FIXED" : "NOBUG") : (fast ? "NOBUG" : "BROKEN"));
            return r;
        }
    }
}

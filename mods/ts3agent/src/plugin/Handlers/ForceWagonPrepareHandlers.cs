using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // wagonprepare_force (repro wagonprepare-force, docs/2502): EA's Welcome Wagon Prepare state turns the wagoners'
    // AllowedToRunMetaAutonomy off and forces WelcomeWagonVisitLot with an empty OnRouteFailure and no alarm; when every
    // visit fails the situation stays in Prepare for good and the neighbours never run meta-autonomy again.
    //   {op: "setup"}   EA's WelcomeWagonSituation.Create(active household's home lot), then EA's own (private) WaitToStart.Start
    //                   (Prepare.Init picks 2-3 NPC neighbours of non-player households and forces their visits), then EA's
    //                   Prepare.RemoveAllInteractionsFromThisSituation: every visit is gone, the failure case.
    //   {op: "trigger"} one pass of the fix's poll (Ts3Fixes.Fixes.WwpPass, the NeverPersisted 5-minute alarm's body).
    //   {op: "read"}    line "wagonprepare force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + deltas since setup.
    //                   BROKEN = still in Prepare with no visit left and the wagoners' meta-autonomy off; FIXED = the situation
    //                   exited and every wagoner's AllowedToRunMetaAutonomy is back on.
    //   {op: "undo"}    exits the situation if still there (EA's CleanUp gives the flag back).
    public static partial class Handlers
    {
        static void RegisterForceWagonPrepare() { Dispatcher.Register("wagonprepare_force", ForceWagonPrepare); }

        static WelcomeWagonSituation sWpfSit;
        static List<Sim> sWpfWagon;
        static int[] sWpfBase;
        const int kWpfFixed = 13200, kWpfErr = 13204, kWpfWould = 14030;
        const BindingFlags kWpfAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] WpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kWpfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static string WpfChild() { return sWpfSit == null || sWpfSit.Child == null ? "none" : sWpfSit.Child.GetType().Name; }

        static int WpfVisits()
        {
            int n = 0;
            foreach (Sim s in sWpfWagon)
                if (s != null && !s.HasBeenDestroyed && s.InteractionQueue != null && s.InteractionQueue.HasInteractionOfType(typeof(WelcomeWagonSituation.WelcomeWagonVisitLot))) n++;
            return n;
        }

        static object ForceWagonPrepare(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                WpfUndo();
                Household hh = Household.ActiveHousehold;
                Lot lot = hh != null ? hh.LotHome : null;
                if (lot == null) throw new McpException("wagonprepare_force: the active household has no home lot");
                WelcomeWagonSituation w = WelcomeWagonSituation.Create(lot);
                if (w == null) throw new McpException("wagonprepare_force: EA's WelcomeWagonSituation.Create returned null (Welcome Wagon disabled or edit-in-game)");
                sWpfSit = w;
                MethodInfo start = typeof(WelcomeWagonSituation.WaitToStart).GetMethod("Start", kWpfAny);
                if (start == null || !(w.Child is WelcomeWagonSituation.WaitToStart)) { WpfUndo(); throw new McpException("wagonprepare_force: no WaitToStart.Start to fire"); }
                start.Invoke(w.Child, null);
                if (w.SituationExited || WpfChild() != "Prepare") { string st = WpfChild(); WpfUndo(); throw new McpException("wagonprepare_force: Prepare did not start (state " + st + "; too few NPC neighbours at home near the lot)"); }
                sWpfWagon = new List<Sim>(w.Wagon);
                w.Child.RemoveAllInteractionsFromThisSituation();  // EA's own cancel: every forced visit is gone
                int pending = WpfVisits();
                if (pending > 0) { WpfUndo(); throw new McpException("wagonprepare_force: " + pending + " visit(s) still queued after EA's cancel"); }
                foreach (Sim s in sWpfWagon)
                    if (s != null && s.LotCurrent == lot) { WpfUndo(); throw new McpException("wagonprepare_force: wagoner " + s.FullName + " is already on the lot"); }
                sWpfBase = (int[])WpfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["lot"] = lot.Name; r["wagoners"] = sWpfWagon.Count; r["state"] = WpfChild();
                return r;
            }
            if (op == "undo") { bool had = sWpfSit != null; WpfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sWpfSit == null || sWpfBase == null) throw new McpException("wagonprepare_force: run op setup first");
            if (op == "trigger")
            {
                Type fx = null;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { fx = asm.GetType("Ts3Fixes.Fixes", false); if (fx != null) break; }
                MethodInfo pass = fx != null ? fx.GetMethod("WwpPass", kWpfAny) : null;
                if (pass == null) throw new McpException("wagonprepare_force: Ts3Fixes.Fixes.WwpPass not found");
                pass.Invoke(null, null);
                Dictionary<string, object> t = Util.Obj();
                t["exited"] = sWpfSit.SituationExited; t["state"] = WpfChild();
                return t;
            }
            if (op != "read") throw new McpException("wagonprepare_force: op setup|trigger|read|undo");
            int[] c = WpfCounters();
            int would = c[kWpfWould] - sWpfBase[kWpfWould], fixedN = c[kWpfFixed] - sWpfBase[kWpfFixed], err = c[kWpfErr] - sWpfBase[kWpfErr];
            int metaOff = 0;
            foreach (Sim s in sWpfWagon) if (s != null && !s.HasBeenDestroyed && s.Autonomy != null && !s.Autonomy.AllowedToRunMetaAutonomy) metaOff++;
            bool exited = sWpfSit.SituationExited;
            bool? on = ModOn("wagonprepare");
            string verdict = err > 0 ? "NOBUG"
                : !exited && WpfChild() == "Prepare" && metaOff > 0 && would > 0 && fixedN == 0 ? "BROKEN"
                : exited && metaOff == 0 && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "wagonprepare force (switch " + (on == true ? "on" : "off") + "): " + sWpfWagon.Count + " wagoners, visits left " + WpfVisits()
                + ", situation " + (exited ? "exited" : "in " + WpfChild()) + ", meta-autonomy off " + metaOff + "; every visit failed but kept " + would
                + ", exited by the fix " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_14030"] = would; res["fixed_13200"] = fixedN; res["errors_13204"] = err;
            return res;
        }

        static void WpfUndo()
        {
            if (sWpfSit != null && !sWpfSit.SituationExited) sWpfSit.Exit();  // EA's CleanUp gives AllowedToRunMetaAutonomy back
            sWpfSit = null;
        }
    }
}

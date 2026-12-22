using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Toys;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // invusereturn_force (repro invusereturn-force, docs/2170): EA's MagicFateBall ask interaction takes the ball out of
    // the Sim's inventory first and returns false without adding it back when PickResponse finds no answer row. The same
    // helper (Fixes.IurAfter) handles that false return and the reset cases of the other three hooked methods.
    //   {op: "setup"}   creates a fate ball from the catalog (EP7), puts it in the active Sim's inventory, remembers the counters.
    //   {op: "trigger"} builds EA's own ask interaction from the ball's inventory interactions, points its question name at a
    //                   row that does not exist (the state EA's `questionResponse == null` test is for) and calls EA's
    //                   RunFromInventory. That path does not yield: TryToRemove, PickResponse, return false.
    //                   The counters are taken right before the call, so "read" shows only its deltas.
    //   {op: "read"}    line "invusereturn force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = the ball is in no inventory and the would counter went up; FIXED = the ball is back in the
    //                   Sim's inventory and the fixed counter went up.
    //   {op: "undo"}    destroys the ball.
    public static partial class Handlers
    {
        static void RegisterForceInvUseReturn() { Dispatcher.Register("invusereturn_force", ForceInvUseReturn); }

        static Sim sIufSim;
        static MagicFateBall sIufBall;
        static int[] sIufBase, sIufAfter;
        static string sIufRun = "";
        const int kIufWould = 28768, kIufFixed = 28769, kIufErr = 28770, kIufBall = 28772, kIufItems = 28775;
        const BindingFlags kIufAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] IufCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kIufItems) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MagicFateBall IufTry(BuildBuyProduct p)
        {
            GameObject g = null;
            try { g = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
            MagicFateBall b = g as MagicFateBall;
            if (b == null && g != null && !g.HasBeenDestroyed) g.Destroy();
            return b;
        }

        static bool IufHint(BuildBuyProduct p)
        {
            string s = ((p.CatalogName ?? "") + " " + (p.ObjectInstanceName ?? "")).ToLowerInvariant();
            return s.IndexOf("fate") >= 0 || s.IndexOf("orb") >= 0 || s.IndexOf("answer") >= 0 || s.IndexOf("ball") >= 0 || s.IndexOf("fortune") >= 0;
        }

        static MagicFateBall IufMakeBall()
        {
            List<BuildBuyProduct> all = SortedCatalog();
            foreach (BuildBuyProduct p in all) { if (!IufHint(p)) continue; MagicFateBall b = IufTry(p); if (b != null) return b; }
            foreach (BuildBuyProduct p in all) { if (IufHint(p)) continue; MagicFateBall b = IufTry(p); if (b != null) return b; }
            return null;
        }

        static bool IufInSimInventory() { return sIufBall != null && !sIufBall.HasBeenDestroyed && sIufSim != null && sIufSim.Inventory != null && sIufBall.ItemComp != null && sIufBall.ItemComp.InventoryParent == sIufSim.Inventory; }

        delegate bool IufRunFn();
        static object ForceInvUseReturn(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sIufBall != null; IufUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                IufUndo();
                Sim s = Sim.ActiveActor;
                if (s == null || s.HasBeenDestroyed || s.Inventory == null)
                {
                    s = null;
                    Household hh = Household.ActiveHousehold;
                    if (hh != null) foreach (Sim m in hh.Sims) if (m != null && !m.HasBeenDestroyed && m.Inventory != null && m.SimDescription != null && m.SimDescription.IsHuman) { s = m; break; }
                }
                if (s == null) throw new McpException("invusereturn_force: no active Sim with an inventory");
                MagicFateBall b = IufMakeBall();
                if (b == null) throw new McpException("invusereturn_force: no catalog product makes a MagicFateBall (Supernatural not installed?)");
                if (!s.Inventory.TryToAdd(b)) { b.Destroy(); throw new McpException("invusereturn_force: " + s.FullName + "'s inventory refused the fate ball"); }
                sIufSim = s; sIufBall = b; sIufAfter = null; sIufRun = "";
                sIufBase = (int[])IufCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["ball_in_inventory"] = IufInSimInventory();
                return r;
            }
            if (sIufSim == null || sIufBall == null || sIufBase == null) throw new McpException("invusereturn_force: run op setup first");
            if (op == "trigger")
            {
                if (!IufInSimInventory()) throw new McpException("invusereturn_force: the ball is not in the Sim's inventory (run op setup again)");
                InteractionDefinition def = null;
                foreach (InteractionObjectPair iop in sIufBall.GetAllInventoryInteractionsForActor(sIufSim))
                {
                    Type dt = iop == null || iop.InteractionDefinition == null ? null : iop.InteractionDefinition.GetType();
                    if (dt != null && dt.DeclaringType != null && dt.DeclaringType.Name == "QuestionBase") { def = iop.InteractionDefinition; break; }
                }
                if (def == null) throw new McpException("invusereturn_force: the ball has no QuestionBase inventory interaction");
                InteractionInstance ii = def.CreateInstance(sIufBall, sIufSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                FieldInfo name = ii.GetType().GetField("mQuestionName", kIufAll);
                MethodInfo run = ii.GetType().GetMethod("RunFromInventory", kIufAll, null, Type.EmptyTypes, null);
                if (name == null || run == null) throw new McpException("invusereturn_force: QuestionBase.mQuestionName / RunFromInventory not found");
                name.SetValue(ii, "ts3agent_no_such_question");
                sIufBase = (int[])IufCounters().Clone(); // deltas of this one synchronous call only
                try { sIufRun = "returned " + ((IufRunFn)Delegate.CreateDelegate(typeof(IufRunFn), ii, run))(); }  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                catch (Exception e) { sIufRun = "threw " + e.GetType().Name; }
                sIufAfter = (int[])IufCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["run"] = sIufRun; t["ball_in_inventory"] = IufInSimInventory();
                return t;
            }
            if (op != "read") throw new McpException("invusereturn_force: op setup|trigger|read|undo");
            if (sIufAfter == null) throw new McpException("invusereturn_force: run op trigger before read");
            int[] c = sIufAfter;
            int would = c[kIufWould] - sIufBase[kIufWould], fix = c[kIufFixed] - sIufBase[kIufFixed], err = c[kIufErr] - sIufBase[kIufErr],
                ball = c[kIufBall] - sIufBase[kIufBall], items = c[kIufItems] - sIufBase[kIufItems];
            bool back = IufInSimInventory();
            bool nowhere = !sIufBall.HasBeenDestroyed && !back && !sIufBall.InInventory && !sIufBall.InWorld && sIufBall.Parent == null;
            bool? on = ModOn("invusereturn");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && nowhere ? "BROKEN" : fix > 0 && would == 0 && back ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "invusereturn force (switch " + (on == true ? "on" : "off") + "): " + sIufSim.FullName + ", fate ball ask with no answer row, EA's RunFromInventory "
                + sIufRun + "; ball in the Sim's inventory " + (back ? 1 : 0) + ", in no inventory and not in the world " + (nowhere ? 1 : 0) + "; would " + would
                + ", put right " + fix + " (fate ball " + ball + ", objects " + items + "), errors " + err + "; verdict: " + verdict;
            res["would_28768"] = would; res["fixed_28769"] = fix; res["errors_28770"] = err; res["ball_28772"] = ball; res["items_28775"] = items;
            return res;
        }

        static void IufUndo()
        {
            try
            {
                if (sIufBall != null && !sIufBall.HasBeenDestroyed)
                {
                    if (sIufSim != null && sIufSim.Inventory != null && IufInSimInventory()) sIufSim.Inventory.TryToRemove(sIufBall);
                    sIufBall.Destroy();
                }
            }
            catch (Exception) { }
            sIufBall = null; sIufSim = null; sIufBase = null; sIufAfter = null; sIufRun = "";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // singagrampick_force (repro singagrampick-force, docs/3607): the phone sing-a-gram picker lists a Sim SingAGram's own Test refuses.
    //   {op: "setup"}   picks an instantiated Sim the active Sim has a relationship with (or makes one with an instantiated
    //                   adult on the lot) and turns its ShowSocialsOnSim off, one of SingAGram.Definition.Test's target rules.
    //   {op: "trigger"} EA's CallForSingAGram.Definition.PopulatePieMenuPicker (Celebration) on the active Sim's phone, then
    //                   restores ShowSocialsOnSim.
    //   {op: "read"}    "singagrampick force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG": BROKEN = the Sim is listed and
    //                   would counted; FIXED = left out and fixed counted.
    // singagramrefund_force (repro singagramrefund-force): a phone-ordered sing-a-gram that ends before it is performed.
    //   {op: "setup"}   EA's SingerCareer.SingAGram instance (Celebration) with OrderingSim = the active Sim, as
    //                   CallForSingAGram.OnCallConnected builds it; nothing is charged here.
    //   {op: "trigger"} queues it on the active Sim and removes it before it starts (EA's CleanupInteraction -> Cleanup, the
    //                   path a cancelled, reset or deleted singer's gram takes); the funds change is recorded.
    //   {op: "read"}    BROKEN = no refund and would counted; FIXED = EA's price refunded once and fixed counted.
    public static partial class Handlers
    {
        delegate void SgfPopFn(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int numSelectableRows);
        static void RegisterForceSingAGram()
        {
            Dispatcher.Register("singagrampick_force", ForceSingAGramPick);
            Dispatcher.Register("singagramrefund_force", ForceSingAGramRefund);
        }

        const BindingFlags kSgfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static Sim sSgfTarget;
        static int sSgfRows = -1, sSgfFunds, sSgfPrice;
        static bool sSgfRefundDone;
        static int[] sSgfBase, sSgfAfter;

        static int[] SgfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 35276) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Type SgfCallType()
        {
            Type t = typeof(Phone).GetNestedType("CallForSingAGram", kSgfAll);
            if (t == null) throw new McpException("singagram_force: Phone.CallForSingAGram not found");
            return t;
        }

        static object ForceSingAGramPick(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Sim active = Sim.ActiveActor;
            if (active == null || active.SimDescription == null) throw new McpException("singagrampick_force: no active Sim");
            if (op == "setup")
            {
                sSgfTarget = null; sSgfRows = -1; sSgfBase = null;
                foreach (Relationship r in active.SocialComponent.Relationships)
                {
                    Sim o = r.GetOtherSim(active);
                    if (o != null && o != active && !o.SimDescription.IsPet && o.SimDescription.TeenOrAbove) { sSgfTarget = o; break; }
                }
                if (sSgfTarget == null)
                    foreach (Sim o in active.LotCurrent.GetSims())
                        if (o != active && !o.SimDescription.IsPet && o.SimDescription.TeenOrAbove) { Relationship.Get(active, o, true); sSgfTarget = o; break; }
                Dictionary<string, object> res = Util.Obj();
                res["case"] = sSgfTarget != null;
                if (sSgfTarget != null) { sSgfTarget.SimDescription.ShowSocialsOnSim = false; res["target"] = sSgfTarget.FullName; }
                return res;
            }
            if (sSgfTarget == null) throw new McpException("singagrampick_force: run op setup first");
            if (op == "trigger")
            {
                try
                {
                    Phone phone = active.Inventory.Find<IPhone>() as Phone;
                    if (phone == null) throw new McpException("singagrampick_force: the active Sim has no phone");
                    Type def = SgfCallType().GetNestedType("Definition", kSgfAll);
                    InteractionDefinition d = (InteractionDefinition)def.GetConstructor(kSgfAll, null, new Type[] { typeof(string), typeof(SingerCareer.SingAGrams) }, null)
                        .Invoke(new object[] { "Celebration", SingerCareer.SingAGrams.Celebration });
                    InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, phone), active, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    List<ObjectPicker.TabInfo> tabs; List<ObjectPicker.HeaderInfo> heads; int nrows;
                    sSgfBase = (int[])SgfCounters().Clone();
                    ((SgfPopFn)Delegate.CreateDelegate(typeof(SgfPopFn), d, def.GetMethod("PopulatePieMenuPicker", kSgfAll)))(ref p, out tabs, out heads, out nrows);  // bind-ok: EA's concrete PopulatePieMenuPicker (hooked: Invoke threw TargetException in the 12-22 load)
                    sSgfAfter = (int[])SgfCounters().Clone();
                    sSgfRows = 0;
                    
                    if (tabs != null) foreach (ObjectPicker.TabInfo t in tabs) if (t != null && t.RowInfo != null) foreach (ObjectPicker.RowInfo row in t.RowInfo) if (row != null && row.Item == sSgfTarget) sSgfRows++;
                }
                finally { sSgfTarget.SimDescription.ShowSocialsOnSim = true; }
                Dictionary<string, object> t2 = Util.Obj(); t2["rows"] = sSgfRows; return t2;
            }
            if (op != "read") throw new McpException("singagrampick_force: op setup|trigger|read");
            if (sSgfBase == null) throw new McpException("singagrampick_force: run op trigger before read");
            int would = sSgfAfter[35270] - sSgfBase[35270], fix = sSgfAfter[35271] - sSgfBase[35271], err = sSgfAfter[35272] - sSgfBase[35272];
            bool? on = ModOn("singagrampick");
            string verdict = err > 0 ? "NOBUG" : sSgfRows > 0 && would > 0 ? "BROKEN" : sSgfRows == 0 && fix > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res2 = Util.Obj();
            res2["line"] = "singagrampick force (switch " + (on == true ? "on" : "off") + "): " + sSgfTarget.FullName + " with ShowSocialsOnSim off; rows listed "
                + sSgfRows + "; would " + would + ", left out " + fix + ", errors " + err + "; verdict: " + verdict;
            return res2;
        }

        static object ForceSingAGramRefund(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Sim active = Sim.ActiveActor;
            if (active == null || active.SimDescription == null) throw new McpException("singagramrefund_force: no active Sim");
            if (op == "setup")
            {
                FieldInfo f = SgfCallType().GetField("kPriceOfCelebration", kSgfAll);
                sSgfPrice = f != null ? (int)f.GetValue(null) : 0;
                sSgfRefundDone = false; sSgfBase = null;
                Dictionary<string, object> r = Util.Obj(); r["price"] = sSgfPrice; r["sim"] = active.FullName; return r;
            }
            if (op == "trigger")
            {
                Sim singer = null;  // a gram ordered by phone is sung by an NPC; EA's Test lets any NPC sing
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.IsNPC && s.SimDescription.YoungAdultOrAbove && s.SimDescription.AssignedRole == null && s.InteractionQueue != null) { singer = s; break; }
                if (singer == null) throw new McpException("singagramrefund_force: no NPC to sing");
                SingerCareer.SingAGram g = SingerCareer.SingAGram.Singleton.CreateInstance(active, singer, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SingerCareer.SingAGram;
                if (g == null) throw new McpException("singagramrefund_force: SingAGram not created");
                g.SingAGramToPerform = SingerCareer.SingAGrams.Celebration;
                g.OrderingSim = active;
                g.LTRIncrease = 0f;
                sSgfFunds = active.FamilyFunds;
                sSgfBase = (int[])SgfCounters().Clone();
                if (!singer.InteractionQueue.Add(g)) throw new McpException("singagramrefund_force: queue refused the gram");
                singer.InteractionQueue.RemoveInteractionByRef(g);  // ends before it runs: EA's CleanupInteraction -> Cleanup
                sSgfAfter = (int[])SgfCounters().Clone();
                sSgfFunds = active.FamilyFunds - sSgfFunds;
                sSgfRefundDone = true;
                Dictionary<string, object> t = Util.Obj(); t["fundsDelta"] = sSgfFunds; return t;
            }
            if (op != "read") throw new McpException("singagramrefund_force: op setup|trigger|read");
            if (!sSgfRefundDone) throw new McpException("singagramrefund_force: run op trigger before read");
            int would = sSgfAfter[35273] - sSgfBase[35273], fix = sSgfAfter[35274] - sSgfBase[35274], err = sSgfAfter[35276] - sSgfBase[35276];
            bool? on = ModOn("singagramrefund");
            string verdict = err > 0 ? "NOBUG" : sSgfFunds == 0 && would > 0 ? "BROKEN" : sSgfFunds == sSgfPrice && fix > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "singagramrefund force (switch " + (on == true ? "on" : "off") + "): phone-ordered Celebration gram ended before it ran; funds change "
                + sSgfFunds + " of price " + sSgfPrice + "; would " + would + ", refunded " + fix + ", errors " + err + "; verdict: " + verdict;
            return res;
        }
    }
}

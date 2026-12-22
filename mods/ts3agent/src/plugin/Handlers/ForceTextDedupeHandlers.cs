using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;

namespace Ts3Agent
{
    // textdedupe_force (repro textdedupe-force, docs/3609): two identical chat texts to the active Sim.
    //   {op: "trigger"} another instantiated Sim's EA SendChatText to the active Sim (who must own a smart phone) runs its
    //                   OnCallFinished twice, as two sent texts do; then every ViewText from that sender still waiting is
    //                   counted and removed again.
    //   {op: "read"}    "textdedupe force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG": BROKEN = two waiting copies and
    //                   would counted; FIXED = one waiting copy and fixed counted.
    public static partial class Handlers
    {
        delegate void TdfFinFn();
        static void RegisterForceTextDedupe()
        {
            Dispatcher.Register("textdedupe_force", ForceTextDedupe);
        }

        static int sTdfViews = -1;
        static int[] sTdfBase, sTdfAfter;
        static string sTdfSender;

        static int[] TdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 35302) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceTextDedupe(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "trigger")
            {
                Sim active = Sim.ActiveActor;
                if (active == null || active.SimDescription == null) throw new McpException("textdedupe_force: no active Sim");
                Sim sender = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != active && s.SimDescription != null && s.SimDescription.TeenOrAbove && !s.SimDescription.IsPet && s.InteractionQueue != null) { sender = s; break; }
                Phone phone = active.Inventory.Find<PhoneSmart>();
                Dictionary<string, object> r = Util.Obj();
                if (sender == null || phone == null) { r["case"] = false; return r; }
                Phone.SendChatText t = Phone.SendChatText.Singleton.CreateInstance(phone, sender, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Phone.SendChatText;
                if (t == null) throw new McpException("textdedupe_force: SendChatText not created");
                t.mOtherSimDesc = active.SimDescription;
                MethodInfo fin = typeof(Phone.SendTextBase).GetMethod("OnCallFinished", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                sTdfBase = (int[])TdfCounters().Clone();
                TdfFinFn finish = (TdfFinFn)Delegate.CreateDelegate(typeof(TdfFinFn), t, fin);  // bind-ok: EA's concrete OnCallFinished (hooked: Invoke threw TargetException in the 12-22 load)
                finish();
                finish();
                sTdfAfter = (int[])TdfCounters().Clone();
                sTdfViews = 0;
                List<InteractionInstance> mine = new List<InteractionInstance>();
                foreach (InteractionInstance ii in active.InteractionQueue.InteractionList)
                {
                    Phone.ViewText vt = ii as Phone.ViewText;
                    if (vt != null && vt.mOtherSimDesc == sender.SimDescription && !active.InteractionQueue.IsRunning(vt, true)) { sTdfViews++; mine.Add(vt); }
                }
                foreach (InteractionInstance ii in mine) active.InteractionQueue.RemoveInteractionByRef(ii);
                sTdfSender = sender.FullName;
                r["case"] = true; r["views"] = sTdfViews; return r;
            }
            if (op != "read") throw new McpException("textdedupe_force: op trigger|read");
            if (sTdfBase == null) throw new McpException("textdedupe_force: run op trigger before read");
            int would = sTdfAfter[35300] - sTdfBase[35300], fix = sTdfAfter[35301] - sTdfBase[35301], err = sTdfAfter[35302] - sTdfBase[35302];
            bool? on = ModOn("textdedupe");
            string verdict = err > 0 ? "NOBUG" : sTdfViews >= 2 && would > 0 ? "BROKEN" : sTdfViews == 1 && fix > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "textdedupe force (switch " + (on == true ? "on" : "off") + "): two identical chat texts from " + sTdfSender + "; waiting views "
                + sTdfViews + "; would " + would + ", removed " + fix + ", errors " + err + "; verdict: " + verdict;
            return res;
        }
    }
}

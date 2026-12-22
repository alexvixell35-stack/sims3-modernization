using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // groupinvitedialog_force (repro groupinvitedialog-force, docs/3606): a group invitation at a bad hour opens one modal
    // availability dialog per invitee.
    //   {op: "setup"}   at 23:00 (the repro sets the clock): the active Sim, a phone, an EA CallInviteOver instance on it, and 3
    //                   adult human non-vampire Sims outside the active household (all "too late" to call).
    //   {op: "trigger"} EA's DetermineOutcomeForMultipleSims("InviteOver", ...) for the 3, the group answer CallInviteOver
    //                   asks, on its own script task (EA's dialogs are modal; the repro's auto_dialog steps close them).
    //                   EA's own liking hit for calling too late applies, as in play. Remembers the counters.
    //   {op: "read"}    line "groupinvitedialog force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = repeat availability dialogs shown (would up); FIXED = left out (fixed up, would 0).
    public static partial class Handlers
    {
        // a Phone.Call subclass only to name EA's protected CustomAcceptanceTestDelegate in the bound delegate's signature
        abstract class GdfCall : Phone.Call
        {
            protected delegate ConversationBehavior OutcomeFn(string p, float a, float b, float c, float d, float e, CustomAcceptanceTestDelegate t, List<SimDescription> sims, SimDescription direct, out bool proceed);
            internal static void Run(InteractionInstance call, MethodInfo m, List<SimDescription> sims)
            {
                bool go;
                ((OutcomeFn)Delegate.CreateDelegate(typeof(OutcomeFn), call, m))("InviteOver", -100f, 100f, 100f, 100f, 0f, null, sims, null, out go);  // bind-ok: EA's concrete method
            }
        }
        static void RegisterForceGroupInviteDialog() { Dispatcher.Register("groupinvitedialog_force", ForceGroupInviteDialog); }

        static InteractionInstance sGdfCall;
        static List<SimDescription> sGdfSims;
        static int[] sGdfBase;
        static bool sGdfDone;
        static string sGdfErr;
        const int kGdfWould = 35260, kGdfFixed = 35261, kGdfErr = 35262;
        const BindingFlags kGdfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] GdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kGdfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceGroupInviteDialog(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim s = Sim.ActiveActor;
                if (s == null || s.LotHome == null) throw new McpException("groupinvitedialog_force: the active Sim needs a home lot");
                Phone phone = s.Inventory == null ? null : s.Inventory.Find<Phone>();
                if (phone == null) foreach (Phone p in s.LotHome.GetObjects<Phone>()) { phone = p; break; }
                if (phone == null) throw new McpException("groupinvitedialog_force: no phone in the inventory or on the home lot");
                Type t = typeof(Phone).GetNestedType("CallInviteOver", kGdfAll);
                InteractionDefinition def = t == null ? null : t.GetField("Singleton", kGdfAll).GetValue(null) as InteractionDefinition;
                if (def == null) throw new McpException("groupinvitedialog_force: CallInviteOver.Singleton not found");
                sGdfCall = def.CreateInstance(phone, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sGdfSims = new List<SimDescription>();
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h == s.Household || h.SimDescriptions == null) continue;
                    foreach (SimDescription d in h.SimDescriptions)
                        if (d != null && d.IsHuman && d.YoungAdultOrAdult && !d.IsVampire && !d.IsDead && sGdfSims.Count < 3) sGdfSims.Add(d);
                    if (sGdfSims.Count >= 3) break;
                }
                if (sGdfSims.Count < 3) throw new McpException("groupinvitedialog_force: fewer than 3 adult Sims outside the active household");
                sGdfBase = null;
                Dictionary<string, object> r = Util.Obj(); r["sim"] = s.FullName; r["hour"] = SimClock.Hours24; r["invitees"] = sGdfSims.Count; return r;
            }
            if (sGdfCall == null) throw new McpException("groupinvitedialog_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = typeof(Phone.Call).GetMethod("DetermineOutcomeForMultipleSims", kGdfAll);
                if (m == null) throw new McpException("groupinvitedialog_force: DetermineOutcomeForMultipleSims not found");
                sGdfBase = (int[])GdfCounters().Clone();
                sGdfDone = false; sGdfErr = null;
                InteractionInstance call = sGdfCall;
                List<SimDescription> sims = new List<SimDescription>(sGdfSims);
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    // bind-ok: EA's concrete DetermineOutcomeForMultipleSims through a bound delegate; Invoke on the hooked method threw TargetException (12-22 load)
                    try { GdfCall.Run(call, m, sims); }
                    catch (Exception e) { sGdfErr = (e.InnerException ?? e).GetType().Name; }
                    sGdfDone = true;
                }));
                Dictionary<string, object> t = Util.Obj(); t["started"] = true; return t;
            }
            if (op != "read") throw new McpException("groupinvitedialog_force: op setup|trigger|read");
            if (sGdfBase == null) throw new McpException("groupinvitedialog_force: run op trigger before read");
            if (!sGdfDone) throw new McpException("groupinvitedialog_force: the group answer has not returned yet (a dialog still open?)");
            int[] c = GdfCounters();
            int would = c[kGdfWould] - sGdfBase[kGdfWould], fix = c[kGdfFixed] - sGdfBase[kGdfFixed], err = c[kGdfErr] - sGdfBase[kGdfErr];
            bool? on = ModOn("groupinvitedialog");
            string verdict = err > 0 || sGdfErr != null ? "NOBUG" : would > 0 && fix == 0 ? "BROKEN" : fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "groupinvitedialog force (switch " + (on == true ? "on" : "off") + "): 3 invitees at " + SimClock.Hours24 + ":00" + (sGdfErr != null ? " (" + sGdfErr + ")" : "")
                + "; repeat availability dialogs shown " + would + ", left out " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_35260"] = would; res["fixed_35261"] = fix; res["errors_35262"] = err;
            return res;
        }
    }
}

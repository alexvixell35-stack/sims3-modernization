using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;
using Sims3.Store.Objects;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // botcopyrules_force (repro botcopyrules-force, docs/2203): two EA copies that miss the Plumbot rule of their original.
    //   {op: "setup"}   picks the active Sim (A) and one other human of the active household (B), neither a Plumbot nor
    //                   in an academic career.
    //   {op: "trigger"} for the length of this one synchronous call marks A and B as Plumbots (the Robot bit of their
    //                   OccultManager, what IsEP11Bot reads; neither has the Capacity To Love chip), then calls EA's
    //                   SaunaClassic.StartSaunaSeatedCuddleA.Definition.CanCuddle(A, B) and EA's
    //                   Computer.LeaveUniversity.Definition.PopulatePieMenuPicker for A, and puts the bits back (finally).
    //   {op: "read"}    line "botcopyrules force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = sauna would up and the picker lists no Plumbot (would up); FIXED = sauna refused up and
    //                   answered false, and the picker lists both Plumbots (rebuilt up).
    //   {op: "undo"}    puts the Robot bits back if a trigger was cut off.
    public static partial class Handlers
    {
        static void RegisterForceBotCopyRules() { Dispatcher.Register("botcopyrules_force", ForceBotCopyRules); }

        static Sim sBcrA, sBcrB;
        static int[] sBcrBase, sBcrAfter;
        static bool sBcrSauna;
        static int sBcrRows, sBcrBotRows;
        static readonly FieldInfo sBcrOccField = typeof(OccultManager).GetField("mCurrentOccultTypes", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly Dictionary<OccultManager, OccultTypes> sBcrSaved = new Dictionary<OccultManager, OccultTypes>();
        const int kBcrSaunaWould = 29664, kBcrSaunaFixed = 29665, kBcrPickWould = 29667, kBcrPickFixed = 29668, kBcrErr = 29670;

        static int[] BcrCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kBcrErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void BcrMarkBot(Sim s)
        {
            OccultManager om = s.SimDescription.OccultManager;
            if (om == null || sBcrOccField == null) throw new McpException("botcopyrules_force: no OccultManager field for " + s.FullName);
            OccultTypes old = (OccultTypes)sBcrOccField.GetValue(om);
            if (!sBcrSaved.ContainsKey(om)) sBcrSaved[om] = old;
            sBcrOccField.SetValue(om, old | OccultTypes.Robot);
        }

        static void BcrRestore()
        {
            foreach (KeyValuePair<OccultManager, OccultTypes> kv in sBcrSaved) sBcrOccField.SetValue(kv.Key, kv.Value);
            sBcrSaved.Clear();
        }

        static object ForceBotCopyRules(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sBcrSaved.Count > 0; BcrRestore(); Dictionary<string, object> u = Util.Obj(); u["restored"] = had; return u; }
            if (op == "setup")
            {
                BcrRestore();
                Sim act = Sim.ActiveActor;
                if (act == null || act.Household == null || !act.InWorld) throw new McpException("botcopyrules_force: no active Sim in the world");
                Sim other = null;
                foreach (Sim s in act.Household.AllActors)
                    if (s != act && s != null && s.SimDescription != null && s.SimDescription.IsHuman && !s.IsEP11Bot && s.OccupationAsAcademicCareer == null) { other = s; break; }
                if (act.IsEP11Bot || act.OccupationAsAcademicCareer != null || other == null)
                    throw new McpException("botcopyrules_force: needs an active Sim and one more human household Sim, neither a Plumbot nor a university student");
                sBcrA = act; sBcrB = other; sBcrBase = null; sBcrAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["a"] = act.FullName; r["b"] = other.FullName;
                return r;
            }
            if (sBcrA == null || sBcrB == null || sBcrA.HasBeenDestroyed || sBcrB.HasBeenDestroyed) throw new McpException("botcopyrules_force: run op setup first");
            if (op == "trigger")
            {
                sBcrBase = (int[])BcrCounters().Clone();
                List<ObjectPicker.TabInfo> tabs = null;
                try
                {
                    BcrMarkBot(sBcrA); BcrMarkBot(sBcrB);
                    if (!sBcrB.IsEP11Bot) throw new McpException("botcopyrules_force: the Robot bit did not make " + sBcrB.FullName + " a Plumbot");
                    GreyedOutTooltipCallback cb = null;
                    sBcrSauna = SaunaClassic.StartSaunaSeatedCuddleA.Definition.CanCuddle(sBcrA, sBcrB, ref cb, true);
                    InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(Computer.LeaveUniversity.Singleton, sBcrA), sBcrA,
                        new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    List<ObjectPicker.HeaderInfo> headers; int n;
                    Computer.LeaveUniversity.Singleton.PopulatePieMenuPicker(ref p, out tabs, out headers, out n);
                }
                finally { BcrRestore(); }
                sBcrAfter = (int[])BcrCounters().Clone();
                sBcrRows = 0; sBcrBotRows = 0;
                if (tabs != null && tabs.Count > 0 && tabs[0].RowInfo != null)
                    foreach (ObjectPicker.RowInfo row in tabs[0].RowInfo)
                    {
                        sBcrRows++;
                        if (row.Item == sBcrA || row.Item == sBcrB) sBcrBotRows++;
                    }
                Dictionary<string, object> t = Util.Obj();
                t["sauna_answer"] = sBcrSauna; t["picker_rows"] = sBcrRows; t["picker_bot_rows"] = sBcrBotRows;
                return t;
            }
            if (op != "read") throw new McpException("botcopyrules_force: op setup|trigger|read|undo");
            if (sBcrAfter == null) throw new McpException("botcopyrules_force: run op trigger before read");
            int sw = sBcrAfter[kBcrSaunaWould] - sBcrBase[kBcrSaunaWould], sf = sBcrAfter[kBcrSaunaFixed] - sBcrBase[kBcrSaunaFixed];
            int pw = sBcrAfter[kBcrPickWould] - sBcrBase[kBcrPickWould], pf = sBcrAfter[kBcrPickFixed] - sBcrBase[kBcrPickFixed];
            int err = sBcrAfter[kBcrErr] - sBcrBase[kBcrErr];
            bool? on = ModOn("botcopyrules");
            string verdict = err > 0 ? "NOBUG"
                : sw > 0 && sf == 0 && pw > 0 && pf == 0 && sBcrBotRows == 0 ? "BROKEN"
                : sf > 0 && sw == 0 && !sBcrSauna && pf > 0 && pw == 0 && sBcrBotRows == 2 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "botcopyrules force (switch " + (on == true ? "on" : "off") + "): " + sBcrA.FullName + " and " + sBcrB.FullName + " marked Plumbots; sauna CanCuddle "
                + sBcrSauna + " (would " + sw + ", refused " + sf + "); computer Leave University picker rows " + sBcrRows + ", Plumbots listed " + sBcrBotRows
                + " (would " + pw + ", rebuilt " + pf + "); errors " + err + "; verdict: " + verdict;
            res["sauna_would_29664"] = sw; res["sauna_refused_29665"] = sf; res["picker_would_29667"] = pw; res["picker_rebuilt_29668"] = pf; res["errors_29670"] = err;
            return res;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.DreamsAndPromises;

namespace Ts3Agent
{
    // Forced repros for docs/12214 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sim's count or promise is set for the test; the game is not saved except by the save test, into a scratch save.
    public static partial class Handlers
    {
        static void RegisterForceWishSwitch()
        {
            Dispatcher.Register("wishswitch_save", FwkSave);
            Dispatcher.Register("wishswitchkeep_force", delegate (Args a) { return FwkRun(a, 0); });
            Dispatcher.Register("wishswitchpromises_force", delegate (Args a) { return FwkRun(a, 1); });
        }

        static readonly string[] kFwkSwitch = { "wishswitchkeep", "wishswitchpromises" };
        static readonly int[] kFwkWould = { 113300, 113303 };
        const BindingFlags kFwkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFwkBase;
        static bool sFwkSet;
        const float kFwkCount = 2f;
        const ulong kFwkA = 0x7E57000000000001, kFwkB = 0x7E57000000000002;  // the two "already counted" marks
        static Sim sFwkSim;
        static bool sFwkBug;
        static string sFwkWhat;
        static ulong sFwkSimId, sFwkHome;  // for the save test: ids, because a load replaces the objects

        // A grown-up of the played household with an open lifetime wish; not the selected one if there is another.
        static Sim FwkFamily()
        {
            Sim best = null;
            foreach (Sim s in Household.ActiveHousehold.AllActors)
            {
                DreamsAndPromisesManager m = s == null ? null : s.DreamsAndPromisesManager;
                if (m == null || m.LifetimeWishNode == null || s.SimDescription.HasCompletedLifetimeWish || !s.SimDescription.YoungAdultOrAbove) continue;
                if (best == null || best == Sim.ActiveActor) best = s;
            }
            if (best == null) throw new McpException("nobody in the played household has an open lifetime wish");
            return best;
        }

        static void FwkMark(Sim s)
        {
            ActiveDreamNode n = s.DreamsAndPromisesManager.LifetimeWishNode;
            n.InternalCount = kFwkCount;
            n.DataListNew.Clear();
            n.DataListNew.Add(new ActiveDreamNode.DataListEntry(kFwkA));
            n.DataListNew.Add(new ActiveDreamNode.DataListEntry(kFwkB));
        }

        static string FwkNow(Sim s, out bool bug)
        {
            DreamsAndPromisesManager m = s.DreamsAndPromisesManager;
            ActiveDreamNode n = m == null ? null : m.LifetimeWishNode;
            if (n == null) throw new McpException("no lifetime wish after the switch");
            bool list = n.DataListNew.Contains(new ActiveDreamNode.DataListEntry(kFwkA)) && n.DataListNew.Contains(new ActiveDreamNode.DataListEntry(kFwkB));
            bug = n.InternalCount != kFwkCount || !list;
            return "count " + n.InternalCount + ", both still listed " + list;
        }

        static object FwkSwitchTo(Household h)
        {
            Dictionary<string, object> v = Util.Obj();
            v["household"] = Util.Id(h.HouseholdId);
            return SwitchHousehold(new Args(v));
        }

        static int FwkPromises(DreamsAndPromisesManager m)
        {
            int k = 0;
            foreach (ActiveDreamNode n in m.GetPromisedNodes()) if (n != null && n != m.LifetimeWishNode) k++;
            return k;
        }

        // EA's own two calls for each Sim at a household switch.
        static void FwkSwitch(Sim s)
        {
            s.OnBecameUnselectable();
            if (s.DreamsAndPromisesManager != null) throw new McpException("the wish manager was not thrown away (another mod keeps it)");
            s.OnBecameSelectable();
        }

        // wishswitch_save: the steps of the save test. mark = the count is set; leave / back = another household is played, then this one
        // again (switch_household); census = what is left of the count; cansave = EA would write a save without asking first.
        static object FwkSave(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "census");
            if (op == "cansave")
            {
                string why = null;
                Sims3.UI.IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
                bool asks = Sims3.Gameplay.UI.Responder.Instance.HudModel.CheckForEmergency(ref why);
                r["cansave"] = !asks && om.CanSaveGame() && !om.SaveGameInProgress && Sims3.UI.UIManager.GetModalWindow() == null;
                return r;
            }
            if (op == "mark")
            {
                Sim s = FwkFamily();
                FwkMark(s);
                sFwkSimId = s.SimDescription.SimDescriptionId;
                sFwkHome = s.Household.HouseholdId;
                r["marked"] = true;
                return r;
            }
            if (sFwkSimId == 0) throw new McpException("wishswitch_save: run op mark first");
            if (op == "leave" || op == "back")
            {
                Household to = null;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h.LotHome == null || h.IsSpecialHousehold || (h.HouseholdId == sFwkHome) != (op == "back")) continue;
                    if (h.GetRandomNonRoommateSim() != null) { to = h; break; }
                }
                if (to == null) throw new McpException("no household to play");
                return FwkSwitchTo(to);  // the agent's own household switch (switch_household), the way Edit Town does it
            }
            if (op == "where")
            {
                r["home"] = Household.ActiveHousehold != null && Household.ActiveHousehold.HouseholdId == sFwkHome;
                return r;
            }
            if (op != "census") throw new McpException("wishswitch_save: op cansave|mark|leave|back|where|census");
            SimDescription d = SimDescription.Find(sFwkSimId);
            if (d == null || d.CreatedSim == null) throw new McpException("the marked Sim is not in the world");
            bool bug;
            string now = FwkNow(d.CreatedSim, out bug);
            r["line"] = "wishswitch_save census (switch " + (ModOn("wishswitchkeep") == true ? "on" : "off") + "): " + now + "; verdict: " + (bug ? "BROKEN" : "FIXED");
            return r;
        }

        static object FwkRun(Args a, int part)
        {
            RequireLive();
            string sw = kFwkSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FwkUndo(); sFwkSet = true; FwkSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFwkSet; FwkUndo(); return r; }
            if (!sFwkSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 113305) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFwkBase = (int[])c.Clone(); FwkTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFwkBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFwkWould[part];
            int would = c[ws] - sFwkBase[ws], fixd = c[ws + 1] - sFwkBase[ws + 1], err = c[ws + 2] - sFwkBase[ws + 2];
            bool bug;
            string detail = FwkRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FwkSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFwkSwitch[part];
            switch (sw)
            {
                case "wishswitchkeep":
                {
                    sFwkSim = FwkFamily();
                    FwkMark(sFwkSim);
                    r["wish"] = sFwkSim.DreamsAndPromisesManager.LifetimeWishNode.PrimitiveId;
                    break;
                }
                case "wishswitchpromises":
                {
                    sFwkSim = FwkFamily();
                    DreamsAndPromisesManager m = sFwkSim.DreamsAndPromisesManager;
                    if (FwkPromises(m) == 0)
                    {
                        ActiveDreamNode pick = null;
                        foreach (ActiveNodeBase b in m.ActiveNodes)
                        {
                            ActiveDreamNode n = b as ActiveDreamNode;
                            if (n == null || n == m.LifetimeWishNode || n.IsPromised || n.NodeInstance.IsRootNode || n.Subject != null && n.Subject.mType == DreamNodePrimitive.InputSubjectType.Object) continue;
                            if (n.Test() == ActiveNodeBase.CheckResult.kBecomeActive) { pick = n; break; }
                        }
                        if (pick == null || !m.PromiseDream(pick, false)) throw new McpException("no wish to promise for " + sFwkSim.SimDescription.SimDescriptionId + "; let the game run for a sim-hour and try again");
                    }
                    r["promised"] = FwkPromises(m);
                    break;
                }
            }
        }

        static void FwkTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFwkSwitch[part];
            switch (sw)
            {
                case "wishswitchkeep":
                {
                    FwkSwitch(sFwkSim);
                    sFwkWhat = "lifetime wish with count " + kFwkCount + " and 2 listed, Sim left and played again: " + FwkNow(sFwkSim, out sFwkBug);
                    break;
                }
                case "wishswitchpromises":
                {
                    int before = FwkPromises(sFwkSim.DreamsAndPromisesManager);
                    FwkSwitch(sFwkSim);
                    int after = FwkPromises(sFwkSim.DreamsAndPromisesManager);
                    sFwkBug = after < before;
                    sFwkWhat = "promised wishes before " + before + ", after the Sim was left and played again " + after;
                    break;
                }
            }
        }

        static string FwkRead(int part, out bool bug)
        {
            bug = sFwkBug;
            return sFwkWhat;
        }

        static void FwkUndo()
        {
            sFwkSim = null; sFwkBug = false; sFwkWhat = null;
            sFwkSet = false; sFwkBase = null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.UI;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/10500 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The messages are real ones; the food goes into the family fridge and is taken out again.
    public static partial class Handlers
    {
        static void RegisterForceUiMessages()
        {
            Dispatcher.Register("tnsqueue_force", delegate (Args a) { return FumRun(a, 0); });
            Dispatcher.Register("tnsclickinv_force", delegate (Args a) { return FumRun(a, 1); });
        }

        static readonly string[] kFumSwitch = { "tnsqueue", "tnsclickinv" };
        static readonly int[] kFumWould = { 92000, 92003 };
        const BindingFlags kFumAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFumBase;
        static bool sFumSet;
        static bool sFumBug;
        static string sFumWhat;
        static Ingredient sFumFood;
        static readonly List<StyledNotification> sFumSent = new List<StyledNotification>();

        // One message with a time of 6 s; while it is open, one more in its tab and one in another tab. Then looks who gets a turn.
        static bool sFumDone;
        static void FumMessages()
        {
            int[] seen = new int[3];
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Seconds);
            w.Start();
            FieldInfo open = typeof(NotificationManager).GetField("mOpen", kFumAll);
            while (w.GetElapsedTimeFloat() < 30f && (bool)open.GetValue(NotificationManager.Instance)) Simulator.Sleep(0u);  // the game's own messages first
            sFumWhat = "the messages of the test are not through yet (waited " + (int)w.GetElapsedTimeFloat() + " s for the game's own)";
            w.Restart();
            FumSend(NotificationManager.TNSCategory.Information);
            while (w.GetElapsedTimeFloat() < 40f && sFumSent.Count > 0)
            {
                for (int i = 0; i < sFumSent.Count && i < 3; i++) if (sFumSent[i].Visible) seen[i]++;
                if (sFumSent.Count == 1 && seen[0] > 5) { FumSend(NotificationManager.TNSCategory.Information); FumSend(NotificationManager.TNSCategory.Chatty); }
                Simulator.Sleep(0u);
            }
            w.Dispose();
            if (seen[0] == 0 || sFumSent.Count < 3) { sFumWhat = "the first message was on screen for " + seen[0] + " frames, sent " + sFumSent.Count; return; }
            sFumBug = seen[1] == 0 || seen[2] == 0;
            sFumWhat = "a message that came while another was open was never on screen " + sFumBug;
            sFumDone = true;
        }

        static void FumSend(NotificationManager.TNSCategory tab)
        {
            StyledNotification.Format f = new StyledNotification.Format("ts3 test message " + (sFumSent.Count + 1), StyledNotification.NotificationStyle.kGameMessagePositive);
            f.mTNSCategory = tab;
            StyledNotification n = new StyledNotification(f, 6f, null, null);
            sFumSent.Add(n);
            NotificationManager.Instance.Add(n, tab);
        }

        static object FumRun(Args a, int part)
        {
            RequireLive();
            string sw = kFumSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FumUndo(); sFumSet = true; FumSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFumSet; FumUndo(); return r; }
            if (!sFumSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 92005) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFumBase = (int[])c.Clone(); FumTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFumBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFumWould[part];
            int would = c[ws] - sFumBase[ws], fixd = c[ws + 1] - sFumBase[ws + 1], err = c[ws + 2] - sFumBase[ws + 2];
            bool bug;
            string detail = FumRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FumSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFumSwitch[part];
            switch (sw)
            {
                case "tnsclickinv":
                {
                    SharedFridgeInventory f = Household.ActiveHousehold.SharedFridgeInventory;
                    if (f == null || f.Inventory == null) throw new McpException("no fridge inventory");
                    foreach (IngredientData d in IngredientData.IngredientDataList) if (!d.IsAbstract) { sFumFood = Ingredient.Create(d); if (sFumFood != null) break; }
                    if (sFumFood == null || !f.Inventory.TryToAdd(sFumFood)) throw new McpException("the fridge refused the food");
                    break;
                }
            }
        }

        static void FumTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFumSwitch[part];
            switch (sw)
            {
                case "tnsqueue":
                {
                    sFumWhat = "no message was shown";
                    sFumDone = false;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(FumMessages));
                    break;
                }
                case "tnsclickinv":
                {
                    FieldInfo at = typeof(LotManager).GetField("sActiveLot", kFumAll);
                    object had = at.GetValue(null);
                    Lot park = null;
                    foreach (Lot l in LotManager.AllLots) if (l.Household == null && !l.IsWorldLot && Household.ActiveHousehold.RealEstateManager.FindProperty(l) == null) { park = l; break; }
                    if (park == null) throw new McpException("no lot without a household");
                    bool opened = false;
                    string how = "nothing";
                    try
                    {
                        at.SetValue(null, park);  // the camera is over a park
                        opened = ((HudModel)Sims3.Gameplay.UI.Responder.Instance.HudModel).OpenInventoryContainingObject(sFumFood.ObjectId);
                    }
                    catch (NullReferenceException) { how = "a script error"; }
                    finally { at.SetValue(null, had); }
                    sFumBug = !opened;
                    sFumWhat = "over a park, a click on a message about food in the fridge gives nothing " + sFumBug;
                    r["how"] = how;
                    break;
                }
            }
        }

        static string FumRead(int part, out bool bug)
        {
            if (kFumSwitch[part] == "tnsqueue" && !sFumDone) throw new McpException("tnsqueue_force: " + sFumWhat);  // the repro asks again
            bug = sFumBug;
            return sFumWhat;
        }

        static void FumUndo()
        {
            foreach (StyledNotification n in sFumSent) if (n != null && NotificationManager.Instance != null) NotificationManager.Instance.Remove(n);
            sFumSent.Clear();
            if (sFumFood != null)
            {
                HudModel.OpenObjectInventoryForOwner(null);
                if (sFumFood.InInventory) Household.ActiveHousehold.SharedFridgeInventory.Inventory.RemoveByForce(sFumFood);
                sFumFood.Destroy();
                sFumFood = null;
            }
            sFumWhat = null; sFumBug = false; sFumDone = false;
            sFumSet = false; sFumBase = null;
        }
    }
}

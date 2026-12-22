using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Opportunities;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/10704 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Both on a real trip: the board of the base camp, and coins in a tomb room without a trap.
    public static partial class Handlers
    {
        static void RegisterForceTripQuest()
        {
            Dispatcher.Register("boardnext_force", delegate (Args a) { return FtqRun(a, 0); });
            Dispatcher.Register("treasuresweep_force", delegate (Args a) { return FtqRun(a, 1); });
        }

        static readonly string[] kFtqSwitch = { "boardnext", "treasuresweep" };
        static readonly int[] kFtqWould = { 94120, 94123 };
        const BindingFlags kFtqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtqBase;
        static bool sFtqSet;
        delegate void FtqVoidFn();
        static bool sFtqBug;
        static string sFtqWhat;
        static PostBoxJobBoard sFtqBoard;
        static readonly List<AncientCoinPile> sFtqCoins = new List<AncientCoinPile>();

        static Sim FtqMe()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null || me.OpportunityManager == null) throw new McpException("no played Sim with a home");
            return me;
        }

        static List<OpportunityNames> FtqField(PostBoxJobBoard b, string f) { return (List<OpportunityNames>)typeof(PostBoxJobBoard).GetField(f, kFtqAll).GetValue(b); }

        static object FtqDo(string what, Dictionary<string, object> r)
        {
            OpportunityDialog w = typeof(OpportunityDialog).GetField("sDialog", kFtqAll).GetValue(null) as OpportunityDialog;
            r["open"] = w != null;
            if (what == "open") return r;
            if (what != "look") throw new McpException("op do: what is open or look");
            sFtqBug = w == null;
            sFtqWhat = "the first offer was refused; the board shows no other one " + sFtqBug + ", offers so far " + FtqField(sFtqBoard, "mAvailableJobs").Count;
            if (w != null) ((FtqVoidFn)Delegate.CreateDelegate(typeof(FtqVoidFn), w, typeof(ModalDialog).GetMethod("OnTriggerCancel", kFtqAll)))();  // bind-ok: as Esc, which ends it
            return r;
        }

        static object FtqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtqUndo(); sFtqSet = true; FtqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtqSet; FtqUndo(); return r; }
            if (!sFtqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 94125) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtqBase = (int[])c.Clone(); FtqTrigger(part, r); return r; }
            if (op == "do") return FtqDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFtqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtqWould[part];
            int would = c[ws] - sFtqBase[ws], fixd = c[ws + 1] - sFtqBase[ws + 1], err = c[ws + 2] - sFtqBase[ws + 2];
            bool bug;
            string detail = FtqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtqSwitch[part];
            Sim me = FtqMe();
            switch (sw)
            {
                case "boardnext":
                {
                    if (!GameUtils.IsOnVacation()) throw new McpException("only on a World Adventures trip");
                    PostBoxJobBoard board = me.LotHome.FindPostBox();
                    if (board == null) throw new McpException("no board at the base camp");
                    foreach (Opportunity o in new List<Opportunity>(me.OpportunityManager.List)) me.OpportunityManager.CancelOpportunity(o.Guid);
                    FtqField(board, "mAvailableJobs").Clear();
                    FtqField(board, "mTakenJobs").Clear();
                    sFtqBoard = board;
                    break;
                }
                case "treasuresweep":
                {
                    if (!GameUtils.IsOnVacation()) throw new McpException("only on a World Adventures trip");
                    Vector3 at = Vector3.Invalid;
                    foreach (TreasureSpawnPoint p in Sims3.Gameplay.Queries.GetObjects<TreasureSpawnPoint>())
                    {
                        if (at != Vector3.Invalid || !TombRoomManager.IsObjectInATombRoom(p) || p.HasActiveSpawnedObject) continue;
                        bool trap = false;
                        foreach (TombTrap t in p.LotCurrent.GetObjectsInRoom<TombTrap>(p.RoomId)) trap |= t.IsArmed();
                        foreach (TreasureSpawnPoint o in p.LotCurrent.GetObjectsInRoom<TreasureSpawnPoint>(p.RoomId)) trap |= o.HasActiveSpawnedObject;
                        if (!trap) at = p.Position;
                    }
                    if (at == Vector3.Invalid) throw new McpException("no quiet tomb room without a trap");
                    me.InteractionQueue.CancelAllInteractions();
                    for (int i = 0; i < 3; i++)
                    {
                        AncientCoinPile c = GlobalFunctions.CreateObjectOutOfWorld("AncientCoinPile", ProductVersion.EP1) as AncientCoinPile;
                        if (c == null) throw new McpException("no coin pile (World Adventures not installed?)");
                        Vector3 pos = at, fwd = Vector3.UnitZ;
                        if (!GlobalFunctions.FindGoodLocationNearby(c, ref pos, ref fwd)) { c.Destroy(); throw new McpException("no room for the coins"); }
                        c.SetPosition(pos);
                        c.AddToWorld();
                        sFtqCoins.Add(c);
                        if (sFtqCoins[0].RoomId != c.RoomId) throw new McpException("the coins lie in two rooms");
                    }
                    Vector3 to = sFtqCoins[0].Position, look = Vector3.UnitZ;
                    if (!GlobalFunctions.FindGoodLocationNearby(me, ref to, ref look)) throw new McpException("no room for the Sim");
                    me.SetPosition(to);
                    break;
                }
            }
        }

        static void FtqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtqSwitch[part];
            Sim me = FtqMe();
            switch (sw)
            {
                case "boardnext":
                {
                    Type t = typeof(PostBoxJobBoard).GetNestedType("CheckTheBoard", kFtqAll);
                    InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFtqAll).GetValue(null);
                    me.InteractionQueue.CancelAllInteractions();
                    me.InteractionQueue.Add(d.CreateInstance(sFtqBoard, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                    break;
                }
                case "treasuresweep":
                {
                    me.InteractionQueue.Add(AncientCoinPile.Collect.Singleton.CreateInstance(sFtqCoins[0], me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                    break;
                }
            }
        }

        static string FtqRead(int part, out bool bug)
        {
            if (kFtqSwitch[part] == "treasuresweep")
            {
                int left = 0;
                foreach (AncientCoinPile c in sFtqCoins) if (c != null && !c.HasBeenDestroyed && c.InWorld && !c.InInventory) left++;
                sFtqBug = left == 2;
                sFtqWhat = "one order to collect in a room with three piles of coins; " + left + " are still there";
            }
            bug = sFtqBug;
            return sFtqWhat;
        }

        static void FtqUndo()
        {
            foreach (AncientCoinPile c in sFtqCoins) if (c != null && !c.HasBeenDestroyed) c.Destroy();
            sFtqCoins.Clear();
            sFtqBoard = null; sFtqWhat = null; sFtqBug = false;
            sFtqSet = false; sFtqBase = null;
        }
    }
}

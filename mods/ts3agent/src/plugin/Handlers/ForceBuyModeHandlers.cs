using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // docs/12495: forced repros of barndoorproxy (trigger, read, undo) and phoneslotreg (one command: set-up, EA's calls, reading, clean-up), and
    // handtool_log, the order in which the game's own hand tool calls the scripts.
    public static partial class Handlers
    {
        static void RegisterForceBuyMode()
        {
            Dispatcher.Register("barndoorproxy_force", FbmDoor);
            Dispatcher.Register("phoneslotreg_force", delegate (Args a) { return FbmRun("phoneslotreg", 120324, FbmPhone); });
            Dispatcher.Register("handtool_log", FbmLog);
        }

        delegate string FbmFn(out bool bug, out bool good);

        static object FbmRun(string sw, int would, FbmFn fn)
        {
            if (Household.ActiveHousehold == null) throw new McpException("no active household");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120326) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int[] b = (int[])c.Clone();
            bool on = ModOn(sw) == true, bug, good;
            string what = fn(out bug, out good);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): SIMULATED: " + what + "; would " + (c[would] - b[would]) + ", fixed " + (c[would + 1] - b[would + 1])
                + ", errors " + (c[would + 2] - b[would + 2]) + "; verdict: " + (bug ? "BROKEN" : good ? "FIXED" : "UNEXPECTED");
            return r;
        }

        static GameObject FbmThing(List<GameObject> made)
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("Bowl") as GameObject;
            if (g == null) throw new McpException("no stand-in object");
            made.Add(g);
            return g;
        }

        // EA's three calls with stand-ins (a bowl for the door, bowls for the upstairs halves): put down elsewhere, sold, and grabbed only.
        // A destroyed object is gone only at the game's next step: op trigger makes the calls, op read looks, op undo clears away.
        static readonly List<GameObject> sFbmDoorMade = new List<GameObject>();  // door, probe, moved, sold, kept (and what EA's own code made)
        static bool sFbmDoorKnown;
        static int[] sFbmDoorCounts;

        static object FbmDoor(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FbmDoorUndo(); r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120326) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                FbmDoorUndo();
                int w = c[120321], f = c[120322], e = c[120323];
                GameObject door = FbmThing(sFbmDoorMade), probe = FbmThing(sFbmDoorMade), moved = FbmThing(sFbmDoorMade), sold = FbmThing(sFbmDoorMade), kept = FbmThing(sFbmDoorMade);
                probe.Destroy();
                GameObject half = moved;
                BarnDoorHelper.SharedOnHandToolPickup(door, ref half);
                BarnDoorHelper.SharedOnHandToolPlacement(door, ref half);
                if (half != null && half != moved) sFbmDoorMade.Add(half);
                half = sold;
                BarnDoorHelper.DestroyProxyObject(ref half);
                half = kept;
                BarnDoorHelper.SharedOnHandToolPickup(door, ref half);
                sFbmDoorKnown = half == kept;
                sFbmDoorCounts = new int[] { c[120321] - w, c[120322] - f, c[120323] - e };
                r["triggered"] = true;
                return r;
            }
            if (sFbmDoorCounts == null) throw new McpException("setup: no trigger ran");
            if (!sFbmDoorMade[1].HasBeenDestroyed) throw new McpException("setup: the destroyed control object still counts as there");
            bool left = !sFbmDoorMade[2].HasBeenDestroyed, leftSold = !sFbmDoorMade[3].HasBeenDestroyed, there = !sFbmDoorMade[4].HasBeenDestroyed;
            r["line"] = "barndoorproxy force (switch " + (ModOn("barndoorproxy") == true ? "on" : "off") + "): SIMULATED: upstairs half left behind after a move " + left + ", after a sale " + leftSold
                + "; after a cancelled grab the half stands " + there + " and the door knows it " + sFbmDoorKnown
                + "; would " + sFbmDoorCounts[0] + ", fixed " + sFbmDoorCounts[1] + ", errors " + sFbmDoorCounts[2]
                + "; verdict: " + (left && leftSold && there ? "BROKEN" : !left && !leftSold && there && sFbmDoorKnown ? "FIXED" : "UNEXPECTED");
            return r;
        }

        static void FbmDoorUndo()
        {
            foreach (GameObject g in sFbmDoorMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFbmDoorMade.Clear();
            sFbmDoorCounts = null;
        }

        // EA's callbacks of the hand tool on a table phone: grabbed, put on a table; control: put on the ground.
        static string FbmPhone(out bool bug, out bool good)
        {
            List<GameObject> made = new List<GameObject>();
            PhoneTable phone = null;
            bool was = false;
            try
            {
                foreach (PhoneTable p in Sims3.Gameplay.Queries.GetObjects<PhoneTable>()) if (phone == null && !p.HasBeenDestroyed && !p.InUse) phone = p;
                if (phone == null) throw new McpException("no free table phone in town: put one on a lot");
                GameObject table = FbmThing(made);
                was = FbmListed(phone);
                ulong id = phone.ObjectId.Value;
                World.HandToolPickupEventArgs grab = new World.HandToolPickupEventArgs(id, ePickupTypeHandTool.kPickupTypeGrabbed, phone.GetResourceKey());
                LotManager.OnHandToolPickup(null, grab);
                bool off = !FbmListed(phone);
                LotManager.OnHandToolPlacementInSlot(null, new World.HandToolSlotEventArgs(id, table.ObjectId.Value, 0u));
                bool slot = FbmListed(phone);
                LotManager.OnHandToolPickup(null, grab);
                LotManager.OnHandToolEdit(null, new World.HandToolEditEventArgs(id, World.eEditTypeHandTool.kEditTypePlaced));
                bool ground = FbmListed(phone);
                if (!off || !ground) throw new McpException("control failed: off the list when grabbed " + off + ", on it when put on the ground " + ground);
                bug = !slot;
                good = slot;
                return "a table phone grabbed and put on a table gets calls " + slot + " (control, put on the ground: " + ground + ")";
            }
            finally
            {
                if (phone != null && was) PhoneService.RegisterPhone(phone);
                foreach (GameObject g in made) if (!g.HasBeenDestroyed) g.Destroy();
            }
        }

        static bool FbmListed(IPhone phone)
        {
            object s = typeof(PhoneService).GetField("sPhoneService", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).GetValue(null);
            if (s == null) throw new McpException("no phone service");
            return ((List<IPhone>)typeof(PhoneService).GetField("mPhones", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(s)).Contains(phone);
        }

        // ---- handtool_log ------------------------------------------------------------------------------------------------
        // {op: on|off|read}: off by default. Lines "<ms> <call> <class>#<id> ..." in the order the game sends them; "gone" = the object was
        // destroyed (seen at the next tick). For a run by hand: on, sell / Undo / grab / Esc in Buy mode, leave the mode, read.
        // {op: aim, target}: camera close to the object. {op: grab, target}: a left click on it, sent the way EA's own scene window sends
        // it to the hand tool (as tool_drag does); answers what is held. {op: sell}: delete what is held. {op: cancel}, {op: undo},
        // {op: redo}: EA's Undo button (cancel is what it does while something is held).
        static readonly List<string> sFbmLines = new List<string>();
        static readonly Dictionary<ulong, string> sFbmSeen = new Dictionary<ulong, string>();
        static FbmTask sFbmTask;
        static int sFbmT0;
        static uint sFbmUndo;

        class FbmTask : Task
        {
            internal bool Running = true;
            public override void Simulate()
            {
                while (Running) { FbmGone(); Simulator.Sleep(0u); }
            }
        }

        static void FbmLine(string s) { if (sFbmLines.Count < 2000) sFbmLines.Add((System.Environment.TickCount - sFbmT0) + " " + s); }

        static void FbmGone()
        {
            foreach (ulong id in new List<ulong>(sFbmSeen.Keys))
                if (GameObject.GetObject(new ObjectGuid(id)) == null) { FbmLine("gone " + sFbmSeen[id]); sFbmSeen.Remove(id); }
        }

        // class, id, in the world or not, how many things stand in its slots, whether a phone is on the list, the family's money, undo steps
        static void FbmNote(string call, ulong id)
        {
            try
            {
                FbmGone();
                GameObject g = GameObject.GetObject(new ObjectGuid(id));
                if (g == null) { FbmLine(call + " #" + id.ToString("X") + " (no object)"); return; }
                string name = g.GetType().Name + "#" + id.ToString("X");
                sFbmSeen[id] = name;
                int held = 0;
                Slot[] slots = g.GetContainmentSlots();
                if (slots != null) foreach (Slot s in slots) if (g.GetContainedObject(s) != null) held++;
                Phone phone = g as Phone;
                FbmLine(call + " " + name + " world=" + g.InWorld + " contained=" + held + (phone != null ? " listed=" + FbmListed(phone) : "")
                    + " funds=" + (Household.ActiveHousehold != null ? Household.ActiveHousehold.FamilyFunds : 0) + " undo=" + sFbmUndo);
            }
            catch (Exception e) { FbmLine(call + " error " + e.GetType().Name); }
        }

        static void FbmOnPickup(object o, World.HandToolEventArgs e) { World.HandToolPickupEventArgs p = e as World.HandToolPickupEventArgs; FbmNote("Pickup " + (p != null ? p.PickupType.ToString() : "?"), e.ObjectId.Value); }
        static void FbmOnEdit(object o, World.HandToolEventArgs e) { World.HandToolEditEventArgs p = e as World.HandToolEditEventArgs; FbmNote("Edit " + (p != null ? p.EditType.ToString() : "?"), e.ObjectId.Value); }
        static void FbmOnSlot(object o, World.HandToolEventArgs e) { FbmNote("PlacementInSlot", e.ObjectId.Value); }
        static void FbmOnUnslot(object o, World.HandToolEventArgs e) { FbmNote("Unslotted", e.ObjectId.Value); }
        static void FbmOnSold(object o, World.HandToolEventArgs e) { FbmNote("Sold", e.ObjectId.Value); }
        static void FbmOnUndo(object o, EventArgs e) { World.UndoRedoStateChangeEventArgs u = e as World.UndoRedoStateChangeEventArgs; if (u != null) { sFbmUndo = u.UndoListLen; FbmLine("UndoList undo=" + u.UndoListLen + " redo=" + u.RedoListLen); } }
        static void FbmOnExit() { FbmGone(); FbmLine("ExitBuildBuyMode"); }

        static void FbmHook(bool on)
        {
            World.OnHandToolPickupCallback -= FbmOnPickup; World.OnHandToolEditCallback -= FbmOnEdit; World.OnHandToolPlacementInSlotCallback -= FbmOnSlot;
            World.OnHandToolUnslottedCallback -= FbmOnUnslot; World.OnHandToolSoldCallback -= FbmOnSold; World.OnUndoRedoStateChangeCallback -= FbmOnUndo;
            LotManager.ExitingBuildBuyMode -= FbmOnExit;
            if (sFbmTask != null) { sFbmTask.Running = false; sFbmTask = null; }
            sFbmSeen.Clear();
            if (!on) return;
            sFbmLines.Clear(); sFbmT0 = System.Environment.TickCount; sFbmUndo = 0;
            World.OnHandToolPickupCallback += FbmOnPickup; World.OnHandToolEditCallback += FbmOnEdit; World.OnHandToolPlacementInSlotCallback += FbmOnSlot;
            World.OnHandToolUnslottedCallback += FbmOnUnslot; World.OnHandToolSoldCallback += FbmOnSold; World.OnUndoRedoStateChangeCallback += FbmOnUndo;
            LotManager.ExitingBuildBuyMode += FbmOnExit;
            sFbmTask = new FbmTask();
            Simulator.AddObject(sFbmTask);
        }

        static object FbmLog(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "on" || op == "off") FbmHook(op == "on");
            else if (op != "read")
            {
                if (SubState() != "BuyModeState") throw new McpException("handtool_log " + op + ": only in Buy mode");
                if (op == "aim" || op == "grab")
                {
                    GameObject g = FindTarget(a, "target");
                    if (op == "aim") CameraController.SetPositionAndTarget(g.Position + new Vector3(0f, 6f, -4f), g.Position);
                    else
                    {
                        Vector2 sp;
                        if (!World.GetScreenSpacePos(g.Position + new Vector3(0f, 0.1f, 0f), out sp)) throw new McpException("the object is not on the screen: op aim first");
                        double[] at = new double[] { sp.x, sp.y };
                        UIManager.GetSceneWindow().StartForwardingEventsToUserTools();
                        Drag(at, at, 2);
                        sFbmSeen[g.ObjectId.Value] = g.GetType().Name + "#" + g.ObjectId.Value.ToString("X");
                    }
                }
                else if (op == "sell") UserToolUtils.ToolInputGeneric(UserToolUtils.ToolInputID.DeleteHandToolObject, 0f, 0f, 0, 0);
                else if (op == "cancel") UserToolUtils.ForwardUserToolTriggerEvent(UserToolUtils.TriggerAction.kTypeTriggerDown, 39129091u);
                else if (op == "undo") UserToolUtils.UserToolGeneric(100u, new ResourceKey(0uL, 0u, 0u));
                else if (op == "redo") UserToolUtils.UserToolGeneric(101u, new ResourceKey(0uL, 0u, 0u));
                else throw new McpException("op: on|off|read|aim|grab|sell|cancel|undo|redo");
                FbmLine("-- " + op);
            }
            ObjectGuid held = World.HandToolGetObjectHeld();
            GameObject h = held == ObjectGuid.InvalidObjectGuid ? null : GameObject.GetObject(held);
            r["op"] = op;
            r["logging"] = sFbmTask != null;
            r["held"] = h != null ? h.GetType().Name : "nothing";
            if (op == "read") r["lines"] = new List<object>(sFbmLines.ToArray());
            return r;
        }
    }
}

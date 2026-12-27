using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Door;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // hiddendoor_force (repro hiddendoorfind-force, docs/4602): a successful Inspect of a hidden rotating wall in a World
    // Adventures tomb (Al Simhara after profile.travel egypt) and the kFoundHiddenDoor events it sends.
    //   {op: "setup"}   picks the undiscovered, discoverable RotatingWallDoor nearest the selected Sim and moves the selected
    //                   Sim next to it with EA's teleport (AGENTS.md "Repro Sim setup") into a room the door connects (the
    //                   condition of EA's second event); remembers the Sim's spot for undo.
    //   {op: "trigger"} on a gameplay task (the unhide fades in and yields): Ts3Fixes.Fixes.HdfInspectFind(selected, door),
    //                   which is what Inspect.Run does on success (event for the finder, then UnHide with the door marked as
    //                   inside that Inspect). A listener counts the kFoundHiddenDoor events for the door.
    //   {op: "read"}    line "hiddendoorfind force (switch off|on): ... events n ...; verdict: BROKEN|FIXED|NOBUG".
    //   {op: "undo"}    hides the door again (discovered flag off, EA's SetVisibilityStates(false), UpdateTombMusic) and puts
    //                   the selected Sim back where setup found it.
    public static partial class Handlers
    {
        static void RegisterForceHiddenDoorFind() { Dispatcher.Register("hiddendoor_force", ForceHiddenDoorFind); }

        const BindingFlags kHdffAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static RotatingWallDoor sHdffDoor;
        static Sim sHdffSim;
        static Vector3 sHdffHome;
        static bool sHdffMoved, sHdffConnected, sHdffDone, sHdffTouched;
        static int sHdffEvents;
        static string sHdffErr;
        static int[] sHdffBase, sHdffAfter;

        delegate void HdffFindFn(Sim finder, RotatingWallDoor door);

        static int[] HdffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 41254) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo HdffFind()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes");
                if (t == null) continue;
                MethodInfo m = t.GetMethod("HdfInspectFind", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(Sim), typeof(RotatingWallDoor) }, null);
                if (m != null) return m;
            }
            throw new McpException("hiddendoor_force: Ts3Fixes.Fixes.HdfInspectFind not found (older ts3fixes package)");
        }

        // Now on one side of the door, now on the other, a little further each time.
        static int sHdffSide;
        static void HdffBeside()
        {
            float d = 0.8f + 0.4f * (sHdffSide / 2);
            Vector3 spot = sHdffDoor.Position + sHdffDoor.ForwardVector * (sHdffSide++ % 2 == 0 ? d : -d);
            SetupSimsAt(new List<Sim> { sHdffSim }, sHdffDoor.LotCurrent, spot, true, false, false, false);
        }

        static object ForceHiddenDoorFind(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                HdffUndo();
                Sim sel = PlumbBob.SelectedActor;
                if (sel == null) throw new McpException("hiddendoor_force: no selected Sim");
                RotatingWallDoor best = null;
                float bestD = float.MaxValue;
                foreach (RotatingWallDoor d in Sims3.Gameplay.Queries.GetObjects<RotatingWallDoor>())
                {
                    if (d == null || d.HasBeenDestroyed || !d.InWorld || d.IsDiscovered || !d.IsDiscoverable) continue;
                    float dist = (d.Position - sel.Position).LengthSqr();
                    if (dist < bestD) { bestD = dist; best = d; }
                }
                if (best == null) throw new McpException("hiddendoor_force: no undiscovered rotating wall door (needs a World Adventures tomb world: profile.travel egypt)");
                sHdffDoor = best; sHdffSim = sel; sHdffHome = sel.Position; sHdffMoved = true;
                sHdffConnected = false;
                sHdffSide = 0;
                HdffBeside();  // the room of the Sim is known only after the teleport: the trigger asks for it
                sHdffDone = false; sHdffAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["door"] = best.ObjectId.Value; r["lot"] = best.LotCurrent != null ? best.LotCurrent.LotId : 0UL; r["room"] = sel.RoomId; r["connected"] = sHdffConnected;
                return r;
            }
            if (op == "undo") { HdffUndo(); return Util.Obj(); }
            if (sHdffDoor == null || sHdffSim == null) throw new McpException("hiddendoor_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo find = HdffFind();
                sHdffConnected = sHdffDoor.ConnectsToRoom(sHdffSim.RoomId);
                if (!sHdffConnected)
                {
                    int room = sHdffSim.RoomId;
                    if (sHdffSim.InteractionQueue.Count == 0) HdffBeside();
                    throw new McpException("hiddendoor_force: the Sim does not stand in a room of the door yet (room " + room + ")");
                }
                sHdffBase = (int[])HdffCounters().Clone();
                sHdffEvents = 0; sHdffDone = false; sHdffErr = null; sHdffTouched = true;
                RotatingWallDoor door = sHdffDoor;
                Sim sim = sHdffSim;
                EventListener l = EventTracker.AddListener(EventTypeId.kFoundHiddenDoor, delegate (Event e)
                {
                    if (e != null && ReferenceEquals(e.TargetObject, door)) sHdffEvents++;
                    return ListenerAction.Keep;
                });
                HdffFindFn go = (HdffFindFn)Delegate.CreateDelegate(typeof(HdffFindFn), find);  // bind-ok: our own static method; Invoke cannot carry the fade's sleep
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                {
                    try { go(sim, door); }
                    catch (Exception ex) { sHdffErr = (ex.InnerException ?? ex).GetType().Name; }
                    finally { EventTracker.RemoveListener(l); sHdffAfter = (int[])HdffCounters().Clone(); sHdffDone = true; }
                }));
                Dictionary<string, object> t = Util.Obj();
                t["queued"] = true; t["connected"] = sHdffConnected;
                return t;
            }
            if (op != "read") throw new McpException("hiddendoor_force: op setup|trigger|read|undo");
            if (!sHdffDone || sHdffAfter == null) throw new McpException("hiddendoor_force: trigger has not finished (the door fades in over 2 Sim minutes; unpause)");
            int[] c = sHdffAfter, z = sHdffBase;
            int fixedN = c[41250] - z[41250], would = c[41251] - z[41251], err = c[41254] - z[41254] + (sHdffErr != null ? 1 : 0);
            bool? sw = ModOn("hiddendoorfind");
            bool discovered = sHdffDoor.IsDiscovered;
            string verdict = err > 0 || !discovered || !sHdffConnected ? "NOBUG"
                : sw == false && would > 0 && fixedN == 0 && sHdffEvents == 2 ? "BROKEN"
                : sw == true && fixedN > 0 && would == 0 && sHdffEvents == 1 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r2 = Util.Obj();
            r2["line"] = "hiddendoorfind force (switch " + (sw == true ? "on" : sw == false ? "off" : "unknown") + "): door " + sHdffDoor.ObjectId.Value
                + ", selected Sim in a connected room " + (sHdffConnected ? "yes" : "no") + ", events " + sHdffEvents + " (one per find expected), would " + would
                + " fixed " + fixedN + ", door " + (discovered ? "uncovered" : "still hidden") + "; errors " + err + (sHdffErr != null ? " (" + sHdffErr + ")" : "") + "; verdict: " + verdict;
            return r2;
        }

        static void HdffUndo()
        {
            try
            {
                if (sHdffTouched && sHdffDoor != null && !sHdffDoor.HasBeenDestroyed)
                {
                    FieldInfo f = typeof(SecretDoor).GetField("mIsDiscovered", kHdffAny);
                    MethodInfo vis = typeof(RotatingWallDoor).GetMethod("SetVisibilityStates", kHdffAny, null, new Type[] { typeof(bool) }, null);
                    if (f != null) f.SetValue(sHdffDoor, false);
                    if (vis != null) vis.Invoke(sHdffDoor, new object[] { false });
                    TombRoomManager.UpdateTombMusic();
                }
                if (sHdffMoved && sHdffSim != null && !sHdffSim.HasBeenDestroyed)
                    SetupSimsAt(new List<Sim> { sHdffSim }, null, sHdffHome, true, false, false, false);
            }
            finally { sHdffTouched = false; sHdffMoved = false; }
        }
    }
}

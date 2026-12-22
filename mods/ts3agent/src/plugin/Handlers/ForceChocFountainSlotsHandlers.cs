using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // chocfountainslots_force (repro chocfountainslots-force, docs/4900): EA's ChocolateFountain.OnPlacedInWorldHandler clears the
    // fountain's table-slot reservations when ANY object is placed anywhere.
    //   {op: "setup"}   takes a ChocolateFountain and a dining table / counter (ISurface) on the active lot (the repro buys both
    //                   with buy_object first), puts the fountain on a free surface slot of the table if it is not on one yet
    //                   (ParentToSlot, as the hand tool does), runs EA's SetupRoutingSlots and picks a bystander object on the
    //                   same lot (not the fountain, not its table).
    //   {op: "trigger"} reserves one table slot the way EA's RouteToFountain does (adds it to mTableSlotsInUse), then raises
    //                   the engine's own placed-in-lot callback (World.OnObjectPlacedInLot, private static) for the bystander.
    //                   Counters are taken around that one synchronous call.
    //   {op: "read"}    line "chocfountainslots force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = the
    //                   reservation was cleared (would 43000 up); FIXED = it stayed (fixed 43001 up).
    //   {op: "dispose"} clears the reservation and destroys the fountain (EA's Destroy, as selling it does).
    //   {op: "gone"}    line "chocfountainslots gone: handler left N" (handlers on the static list whose target is the destroyed
    //                   fountain; 0 with the switch on, 1 with EA's Dispose).
    public static partial class Handlers
    {
        static void RegisterForceChocFountainSlots() { Dispatcher.Register("chocfountainslots_force", ForceChocFountainSlots); }

        static ChocolateFountain sCfsF;
        static GameObject sCfsBy;
        static int[] sCfsBase, sCfsAfter;
        static int sCfsHeldAfter = -1;
        const int kCfsWouldA = 43000, kCfsFixedA = 43001, kCfsErrA = 43002, kCfsRemovedA = 43003;
        const BindingFlags kCfsInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags kCfsStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] CfsCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCfsRemovedA) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static List<Slot> CfsInUse(ChocolateFountain f)
        {
            FieldInfo fi = typeof(ChocolateFountain).GetField("mTableSlotsInUse", kCfsInst);
            if (fi == null) throw new McpException("chocfountainslots_force: ChocolateFountain.mTableSlotsInUse not found");
            return fi.GetValue(f) as List<Slot>;
        }

        static Slot[] CfsSlots(ChocolateFountain f)
        {
            FieldInfo fi = typeof(ChocolateFountain).GetField("mTableSlots", kCfsInst);
            return fi == null ? null : fi.GetValue(f) as Slot[];
        }

        static int CfsHandlersFor(object target)
        {
            FieldInfo fi = typeof(World).GetField("sOnObjectPlacedInLotEventHandler", kCfsStatic);
            Delegate d = fi == null ? null : fi.GetValue(null) as Delegate;
            int n = 0;
            if (d != null) foreach (Delegate x in d.GetInvocationList()) if (ReferenceEquals(x.Target, target)) n++;
            return n;
        }

        static object ForceChocFountainSlots(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Lot lot = LotManager.ActiveLot;
                if (lot == null) throw new McpException("chocfountainslots_force: no active lot");
                ChocolateFountain f = null;
                foreach (ChocolateFountain x in lot.GetObjects<ChocolateFountain>()) if (x != null && !x.HasBeenDestroyed) { f = x; if (x.Parent is ISurface) break; }
                if (f == null) throw new McpException("chocfountainslots_force: no ChocolateFountain on the active lot (buy_object type ChocolateFountain first; store content installed?)");
                if (!(f.Parent is ISurface))
                {
                    bool placed = false;
                    foreach (GameObject g in lot.GetObjects<GameObject>())
                    {
                        ISurface s = g as ISurface;
                        if (s == null || g.HasBeenDestroyed || g.InInventory || s.Surface.AddOn == null) continue;
                        foreach (SurfaceSlot ss in s.Surface.AddOn.SurfaceSlots)
                        {
                            if (g.GetContainedObject(ss.ContainmentSlot) != null) continue;
                            if (f.ParentToSlot(g, ss.ContainmentSlot) && s.Surface.GetSurfaceSlotFromContainedObject(f) != null) { placed = true; break; }
                        }
                        if (placed) break;
                    }
                    if (!placed) throw new McpException("chocfountainslots_force: no free surface slot on the active lot (buy_object type TableDining first)");
                }
                f.SetupRoutingSlots();
                Slot[] slots = CfsSlots(f);
                if (slots == null || slots.Length == 0) throw new McpException("chocfountainslots_force: EA's SetupRoutingSlots found no table slots");
                GameObject by = null;
                foreach (GameObject g in lot.GetObjects<GameObject>())
                    if (g != null && !g.HasBeenDestroyed && !g.InInventory && !ReferenceEquals(g, f) && !ReferenceEquals(g, f.Parent) && !(g is Sims3.Gameplay.Actors.Sim)) { by = g; break; }
                if (by == null) throw new McpException("chocfountainslots_force: no bystander object on the active lot");
                sCfsF = f; sCfsBy = by; sCfsBase = (int[])CfsCounters().Clone(); sCfsAfter = null; sCfsHeldAfter = -1;
                Dictionary<string, object> r = Util.Obj();
                r["fountain"] = f.ObjectId.Value.ToString("X"); r["table"] = f.Parent == null ? "" : f.Parent.GetType().Name; r["slots"] = slots.Length;
                r["bystander"] = by.GetType().Name; r["handlers"] = CfsHandlersFor(f);
                return r;
            }
            if (sCfsF == null) throw new McpException("chocfountainslots_force: run op setup first");
            if (op == "trigger")
            {
                List<Slot> inUse = CfsInUse(sCfsF);
                inUse.Clear();
                inUse.Add(CfsSlots(sCfsF)[0]);
                MethodInfo raise = typeof(World).GetMethod("OnObjectPlacedInLot", kCfsStatic, null, new Type[] { typeof(ulong), typeof(ulong) }, null);
                if (raise == null) throw new McpException("chocfountainslots_force: World.OnObjectPlacedInLot not found");
                sCfsBase = (int[])CfsCounters().Clone();
                raise.Invoke(null, new object[] { sCfsBy.ObjectId.Value, sCfsBy.LotCurrent == null ? 0UL : sCfsBy.LotCurrent.LotId });
                sCfsAfter = (int[])CfsCounters().Clone();
                sCfsHeldAfter = CfsInUse(sCfsF).Count;
                Dictionary<string, object> t = Util.Obj();
                t["held_after"] = sCfsHeldAfter;
                return t;
            }
            if (op == "read")
            {
                if (sCfsAfter == null) throw new McpException("chocfountainslots_force: run op trigger before read");
                int[] c = sCfsAfter;
                int would = c[kCfsWouldA] - sCfsBase[kCfsWouldA], fixd = c[kCfsFixedA] - sCfsBase[kCfsFixedA], err = c[kCfsErrA] - sCfsBase[kCfsErrA];
                bool? on = ModOn("chocfountainslots");
                string verdict = err > 0 ? "NOBUG" : sCfsHeldAfter == 0 && would > 0 && fixd == 0 ? "BROKEN" : sCfsHeldAfter == 1 && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
                Dictionary<string, object> res = Util.Obj();
                res["line"] = "chocfountainslots force (switch " + (on == true ? "on" : "off") + "): fountain on " + (sCfsF.Parent == null ? "nothing" : sCfsF.Parent.GetType().Name)
                    + ", 1 slot reserved, " + sCfsBy.GetType().Name + " placed; reservations after " + sCfsHeldAfter + ", would " + would + ", kept " + fixd
                    + ", errors " + err + "; verdict: " + verdict;
                res["would_43000"] = would; res["fixed_43001"] = fixd; res["errors_43002"] = err;
                return res;
            }
            if (op == "dispose")
            {
                CfsInUse(sCfsF).Clear();
                sCfsBase = (int[])CfsCounters().Clone();
                sCfsF.Destroy();
                Dictionary<string, object> d = Util.Obj();
                d["destroyed"] = true;
                return d;
            }
            if (op == "gone")
            {
                int left = CfsHandlersFor(sCfsF);
                int removed = CfsCounters()[kCfsRemovedA] - sCfsBase[kCfsRemovedA];
                Dictionary<string, object> g = Util.Obj();
                g["line"] = "chocfountainslots gone: destroyed " + sCfsF.HasBeenDestroyed + ", handler left " + left + ", removed " + removed;
                return g;
            }
            throw new McpException("chocfountainslots_force: op setup|trigger|read|dispose|gone");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // playpenpickup_force (repro playpenpickup-force, docs/4102): the playpen's saved "toddler being picked up" id that
    // PlaypenClassic+TakeOut.Run leaves when the adult is reset after StandardEntry. State replay: a live TakeOut needs a toddler in
    // the pen and a reset at the right instant, so the step writes exactly what TakeOut writes and runs the hook's end-of-Run path.
    //   {op: "setup"}   picks a PlaypenClassic in the world with both slots clear (the repro buys one), a toddler (else another
    //                   Sim: only its SimDescriptionId is used) and an NPC teen-or-older adult. Remembers the counters.
    //   {op: "trigger"} slot 1 = toddler id (TakeOut's write after StandardEntry; it was clear at Run start), then
    //                   Ts3Fixes.Fixes.PlaypenPickupAfter (the hook's finally when the Run ends by a reset), then EA's private
    //                   PlaypenClassic.IsBeingPickedUp(toddler), the test the toddler's BeingPickedUp loops on. The slot is set back
    //                   to 0 afterwards.
    //   {op: "read"}    line "playpenpickup force (npc on|off, hh on|off): ...; stuck after Run end: True|False; ...; verdict:
    //                   BROKEN|FIXED|NOBUG". BROKEN = still "being picked up" (would 38223 rose); FIXED = released (cleared 38220 rose).
    public static partial class Handlers
    {
        static void RegisterForcePlaypenPickup() { Dispatcher.Register("playpenpickup_force", ForcePlaypenPickup); }

        const BindingFlags kPpfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static PlaypenClassic sPpfPen;
        static Sim sPpfToddler, sPpfAdult;
        static int[] sPpfBase, sPpfAfter;
        static bool sPpfStuck;
        const int kPpfFreed = 38220, kPpfFreedHh = 38221, kPpfHhLeft = 38222, kPpfWould = 38223, kPpfErr = 38224;
        static readonly FieldInfo sPpfSlot1 = typeof(PlaypenClassic).GetField("mToddlerBeingPickedUp1", kPpfAll);
        static readonly FieldInfo sPpfSlot2 = typeof(PlaypenClassic).GetField("mToddlerBeingPickedUp2", kPpfAll);

        static int[] PpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPpfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo PpfAfterMethod()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t != null ? t.GetMethod("PlaypenPickupAfter", BindingFlags.Public | BindingFlags.Static) : null;
                if (m != null) return m;
            }
            throw new McpException("playpenpickup_force: Ts3Fixes.Fixes.PlaypenPickupAfter not found (older ts3fixes package)");
        }

        static object ForcePlaypenPickup(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (sPpfSlot1 == null || sPpfSlot2 == null) throw new McpException("playpenpickup_force: PlaypenClassic slots not found");
            if (op == "setup")
            {
                PlaypenClassic pen = null;
                foreach (PlaypenClassic p in Sims3.Gameplay.Queries.GetObjects<PlaypenClassic>())
                    if (p != null && !p.HasBeenDestroyed && p.InWorld && (ulong)sPpfSlot1.GetValue(p) == 0 && (ulong)sPpfSlot2.GetValue(p) == 0) { pen = p; break; }
                if (pen == null) throw new McpException("playpenpickup_force: no PlaypenClassic with clear slots in the world (buy one first)");
                Sim toddler = null, adult = null, spare = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.SimDescription.IsHuman) continue;
                    SimDescription sd = s.SimDescription;
                    if (toddler == null && sd.Toddler) { toddler = s; continue; }
                    if (adult == null && sd.TeenOrAbove && !s.IsSelectable && (s.Household == null || s.Household != Household.ActiveHousehold)) { adult = s; continue; }
                    if (spare == null) spare = s;
                }
                if (adult == null) throw new McpException("playpenpickup_force: no NPC teen-or-older human in the world");
                sPpfPen = pen; sPpfToddler = toddler ?? spare; sPpfAdult = adult;
                if (sPpfToddler == null) throw new McpException("playpenpickup_force: need a second human Sim");
                sPpfBase = (int[])PpfCounters().Clone(); sPpfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["playpen"] = pen.ObjectId.Value; r["toddler"] = sPpfToddler.FullName; r["is_toddler"] = sPpfToddler.SimDescription.Toddler; r["adult"] = adult.FullName;
                return r;
            }
            if (sPpfPen == null || sPpfBase == null) throw new McpException("playpenpickup_force: run op setup first");
            if (op == "trigger")
            {
                ulong id = sPpfToddler.SimDescription.SimDescriptionId;
                MethodInfo after = PpfAfterMethod();
                MethodInfo isPicked = typeof(PlaypenClassic).GetMethod("IsBeingPickedUp", kPpfAll, null, new Type[] { typeof(Sim) }, null);
                if (isPicked == null) throw new McpException("playpenpickup_force: PlaypenClassic.IsBeingPickedUp not found");
                sPpfBase = (int[])PpfCounters().Clone();
                try
                {
                    sPpfSlot1.SetValue(sPpfPen, id);  // TakeOut.Run after StandardEntry (slot 1 was clear at Run start)
                    after.Invoke(null, new object[] { sPpfPen, sPpfAdult, id, 0 });  // the Run ended by a reset: the hook's finally
                    sPpfStuck = (bool)isPicked.Invoke(sPpfPen, new object[] { sPpfToddler });
                }
                finally
                {
                    sPpfAfter = (int[])PpfCounters().Clone();
                    sPpfSlot1.SetValue(sPpfPen, 0UL);
                }
                Dictionary<string, object> t = Util.Obj();
                t["stuck"] = sPpfStuck;
                return t;
            }
            if (op != "read") throw new McpException("playpenpickup_force: op setup|trigger|read");
            if (sPpfAfter == null) throw new McpException("playpenpickup_force: run op trigger before read");
            int[] c = sPpfAfter, b = sPpfBase;
            int w = c[kPpfWould] - b[kPpfWould], f = c[kPpfFreed] - b[kPpfFreed], fh = c[kPpfFreedHh] - b[kPpfFreedHh];
            int hl = c[kPpfHhLeft] - b[kPpfHhLeft], err = c[kPpfErr] - b[kPpfErr];
            bool? on = ModOn("playpenpickup"), onHh = ModOn("playpenpickuphh");
            string verdict = err > 0 ? "NOBUG" : sPpfStuck && w >= 1 && f + fh == 0 ? "BROKEN" : !sPpfStuck && f + fh >= 1 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "playpenpickup force (npc " + (on == true ? "on" : "off") + ", hh " + (onHh == true ? "on" : "off") + "): " + sPpfAdult.FullName
                + " taking out " + sPpfToddler.FullName + "; stuck after Run end: " + sPpfStuck + "; would " + w + ", cleared " + f + ", cleared hh " + fh
                + ", hh left " + hl + ", errors " + err + "; verdict: " + verdict;
            res["would_38223"] = w; res["cleared_38220"] = f; res["cleared_hh_38221"] = fh; res["hh_left_38222"] = hl; res["errors_38224"] = err;
            return res;
        }
    }
}

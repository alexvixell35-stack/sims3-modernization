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

        const BindingFlags kPpfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static PlaypenClassic sPpfqPen;
        static Sim sPpfqToddler, sPpfqAdult;
        static int[] sPpfqBase, sPpfqAfter;
        static bool sPpfqStuck;
        const int kPpfqFreed = 38220, kPpfqFreedHh = 38221, kPpfqHhLeft = 38222, kPpfqWould = 38223, kPpfqErr = 38224;
        static readonly FieldInfo sPpfqSlot1 = typeof(PlaypenClassic).GetField("mToddlerBeingPickedUp1", kPpfqAll);
        static readonly FieldInfo sPpfqSlot2 = typeof(PlaypenClassic).GetField("mToddlerBeingPickedUp2", kPpfqAll);

        static int[] PpfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPpfqErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo PpfqAfterMethod()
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
            if (sPpfqSlot1 == null || sPpfqSlot2 == null) throw new McpException("playpenpickup_force: PlaypenClassic slots not found");
            if (op == "setup")
            {
                PlaypenClassic pen = null;
                foreach (PlaypenClassic p in Sims3.Gameplay.Queries.GetObjects<PlaypenClassic>())
                    if (p != null && !p.HasBeenDestroyed && p.InWorld && (ulong)sPpfqSlot1.GetValue(p) == 0 && (ulong)sPpfqSlot2.GetValue(p) == 0) { pen = p; break; }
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
                sPpfqPen = pen; sPpfqToddler = toddler ?? spare; sPpfqAdult = adult;
                if (sPpfqToddler == null) throw new McpException("playpenpickup_force: need a second human Sim");
                sPpfqBase = (int[])PpfqCounters().Clone(); sPpfqAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["playpen"] = pen.ObjectId.Value; r["toddler"] = sPpfqToddler.FullName; r["is_toddler"] = sPpfqToddler.SimDescription.Toddler; r["adult"] = adult.FullName;
                return r;
            }
            if (sPpfqPen == null || sPpfqBase == null) throw new McpException("playpenpickup_force: run op setup first");
            if (op == "trigger")
            {
                ulong id = sPpfqToddler.SimDescription.SimDescriptionId;
                MethodInfo after = PpfqAfterMethod();
                MethodInfo isPicked = typeof(PlaypenClassic).GetMethod("IsBeingPickedUp", kPpfqAll, null, new Type[] { typeof(Sim) }, null);
                if (isPicked == null) throw new McpException("playpenpickup_force: PlaypenClassic.IsBeingPickedUp not found");
                sPpfqBase = (int[])PpfqCounters().Clone();
                try
                {
                    sPpfqSlot1.SetValue(sPpfqPen, id);  // TakeOut.Run after StandardEntry (slot 1 was clear at Run start)
                    after.Invoke(null, new object[] { sPpfqPen, sPpfqAdult, id, 0 });  // the Run ended by a reset: the hook's finally
                    sPpfqStuck = (bool)isPicked.Invoke(sPpfqPen, new object[] { sPpfqToddler });
                }
                finally
                {
                    sPpfqAfter = (int[])PpfqCounters().Clone();
                    sPpfqSlot1.SetValue(sPpfqPen, 0UL);
                }
                Dictionary<string, object> t = Util.Obj();
                t["stuck"] = sPpfqStuck;
                return t;
            }
            if (op != "read") throw new McpException("playpenpickup_force: op setup|trigger|read");
            if (sPpfqAfter == null) throw new McpException("playpenpickup_force: run op trigger before read");
            int[] c = sPpfqAfter, b = sPpfqBase;
            int w = c[kPpfqWould] - b[kPpfqWould], f = c[kPpfqFreed] - b[kPpfqFreed], fh = c[kPpfqFreedHh] - b[kPpfqFreedHh];
            int hl = c[kPpfqHhLeft] - b[kPpfqHhLeft], err = c[kPpfqErr] - b[kPpfqErr];
            bool? on = ModOn("playpenpickup"), onHh = ModOn("playpenpickuphh");
            string verdict = err > 0 ? "NOBUG" : sPpfqStuck && w >= 1 && f + fh == 0 ? "BROKEN" : !sPpfqStuck && f + fh >= 1 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "playpenpickup force (npc " + (on == true ? "on" : "off") + ", hh " + (onHh == true ? "on" : "off") + "): " + sPpfqAdult.FullName
                + " taking out " + sPpfqToddler.FullName + "; stuck after Run end: " + sPpfqStuck + "; would " + w + ", cleared " + f + ", cleared hh " + fh
                + ", hh left " + hl + ", errors " + err + "; verdict: " + verdict;
            res["would_38223"] = w; res["cleared_38220"] = f; res["cleared_hh_38221"] = fh; res["hh_left_38222"] = hl; res["errors_38224"] = err;
            return res;
        }
    }
}

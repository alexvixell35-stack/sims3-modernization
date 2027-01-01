using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ObjectComponents;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Stands in for a Sim's routing component in HookedCallerCheck: where the game makes the route, it asks our two lists of callers who is
    // planning and stops the game's method there, so nobody walks. The name starts as the counting helpers' do (RouteSrcCore.IsPassThrough):
    // the lists skip it as they skip the plan hooks.
    public class RouteSrcHkn : SimRoutingComponent
    {
        public class Stop : Exception { }
        public bool Foot, Boat, Asked;
        public string Caller;
        public RouteSrcHkn(GameObject o) : base(o) { }
        public override Route CreateRoute()
        {
            Foot = Boat = Asked = false;
            Fixes.UfHknAsk(this);
            Asked = true;
            throw new Stop();
        }
        public override bool DoRoute(Route r) { return false; }
    }

    // Harness checks of docs/12736. Both do all in one step and put everything back.
    public static partial class Fixes
    {
        delegate string HknForce(Sim me);
        delegate void HknCall();

        static object HknCheck(string sw, string what, int slot, HknForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what != "force") line += "unknown word";
                else
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        // Called from RouteSrcHkn.CreateRoute. GameObject.CreateRoute may lie between it and the planning method (RabbitHole.RouteOutside
        // asks the Sim for the route); in a real plan that frame is gone, so the lists start above it.
        internal static void UfHknAsk(RouteSrcHkn p)
        {
            int from = 1;
            for (int i = 1; i < 6; i++)
            {
                MethodBase m = new System.Diagnostics.StackFrame(i, false).GetMethod();
                if (m != null && m.Name == "CreateRoute" && m.DeclaringType == typeof(GameObject)) from = i + 1;
            }
            p.Foot = UfFollows(from + 1);
            p.Boat = RouteBackoffHook.UbFollows(out p.Caller, from + 1);
        }

        static string HknTry(RouteSrcHkn p, string name, HknCall call)
        {
            p.Asked = false;
            p.Caller = null;
            try { call(); }
            catch (RouteSrcHkn.Stop) { }
            return p.Asked ? null : name + " made no route; ";
        }

        static string HknForceCaller(Sim me)
        {
            if (me == null || me.LotHome == null || me.Posture == null) return "no selected Sim with a home; verdict: SETUP";
            if (me.IsInRidingPosture) return "the selected Sim rides; verdict: SETUP";
            string miss = "";
            if (EpSwapCount(typeof(VfwLotHook)) == 0) miss += "RouteToLot is not swapped (vhomefadewalk off at load); ";
            if (EpSwapCount(typeof(SlrSlotsHook)) == 0) miss += "RouteToSlot is not swapped; ";
            if (EpSwapCount(typeof(RabbitHoleHook)) == 0) miss += "RouteOutside is not swapped; ";
            RabbitHole hole = null;
            foreach (RabbitHole r in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                if (r != null && !r.HasBeenDestroyed && r.LotCurrent != null && r.LotCurrent != me.LotCurrent && r.RabbitHoleProxy != null && r.RabbitHoleProxy.EnterSlots != null && r.RabbitHoleProxy.EnterSlots.Count > 0) { hole = r; break; }
            if (hole == null) miss += "no rabbit hole with a door in this town; ";
            FieldInfo f = typeof(GameObject).GetField("mObjComponents", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            List<ObjectComponent> parts = f != null ? f.GetValue(me) as List<ObjectComponent> : null;
            RoutingComponent own = me.RoutingComponent;
            int at = parts != null && own != null ? parts.IndexOf(own) : -1;
            if (at < 0) miss += "the Sim's routing component was not found; ";
            if (miss.Length > 0) return miss + "verdict: SETUP";

            RouteSrcHkn p = new RouteSrcHkn(me);
            int slotAt;
            ulong home = me.LotHome.LotId;
            Slot door = hole.RabbitHoleProxy.EnterSlots[0];
            miss += HknTry(p, "RouteToLot", delegate { p.RouteToLot(home); });
            bool lot = p.Foot;
            miss += HknTry(p, "RouteToSlot", delegate { p.RouteToSlot(hole, new Slot[] { door }, Slot.None, out slotAt, false, ObjectGuid.InvalidObjectGuid); });
            bool slots = p.Foot;
            miss += HknTry(p, "RouteToPointRadius", delegate { p.RouteToPointRadius(me.Position, 1f); });
            bool point = p.Foot;
            bool holeFoot, holeBoat;
            string caller;
            parts[at] = p;
            try
            {
                miss += HknTry(p, "RouteOutside", delegate { hole.RouteOutside(me, null, door, false, true, true, false); });
                holeFoot = p.Foot; holeBoat = p.Boat; caller = p.Caller;
            }
            finally { parts[at] = own; }
            if (miss.Length > 0) return miss + "verdict: SETUP";
            bool none = !lot && !slots && !holeBoat, all = lot && slots && holeBoat, rest = point && !holeFoot;
            return "the lists know a walk to a lot " + lot + ", to one of several places " + slots + ", a boat trip out of a rabbit hole " + holeBoat
                + "; to a point, never swapped, " + point + ", out of a rabbit hole on foot, refused on purpose, " + holeFoot
                + "; verdict: " + (!rest ? "WRONG" : all ? "FIXED" : none ? "BROKEN" : "WRONG") + " (last caller " + caller + ")";
        }

        static readonly int[] kGnmKeep = { 123, 124, 125, 602, 603, 604, 605, 2024, 2025 };
        // Runs the mod check of the second-thread scoring itself, but not what follows from it: its counters, its list of kinds to skip and
        // its log lines are put back, so the scoring stays as the load left it in both arms.
        static string HknForceGuard(Sim me)
        {
            int twice = 0;
            string first = null;
            foreach (KeyValuePair<IntPtr, string> e in AutShadowCore.FirstNames)
            {
                string last;
                if (!AutShadowCore.SwapNames.TryGetValue(e.Key, out last) || last == e.Value || Array.IndexOf(AutShadowLists.Methods, e.Value) < 0) continue;
                twice++;
                if (first == null) first = e.Value;
            }
            if (twice == 0) return "no method of the scoring is swapped by two fixes; verdict: SETUP";
            int[] c = PatchCounters(), was = new int[kGnmKeep.Length];
            for (int i = 0; i < was.Length; i++) was[i] = c[kGnmKeep[i]];
            int mask = sIlOwnerMask, now, found, hashed, bad;
            bool names = AutShadowCore.UseFirstNames;
            List<object> log = AppliedLog();
            int lines = log.Count;
            try
            {
                ClosureSweep();
                found = c[123]; hashed = c[602]; bad = c[603]; now = sIlOwnerMask;
            }
            finally
            {
                for (int i = 0; i < was.Length; i++) c[kGnmKeep[i]] = was[i];
                sIlOwnerMask = mask;
                AutShadowCore.UseFirstNames = names;
                if (log.Count > lines) log.RemoveRange(lines, log.Count - lines);
            }
            if (found == 0 || hashed == 0) return "the check found no methods; verdict: SETUP";
            int reads = AutShadowCore.FirstNameReads;
            return "a scoring method is swapped by two fixes True, the mod check takes that for a foreign mod " + (bad > 0) + "; verdict: "
                + (reads == 0 ? "WRONG" : bad > 0 ? "BROKEN" : "FIXED") + " (" + twice + " such methods, first " + first + "; read " + reads + " times; " + bad + " of " + hashed + " hashes differ, kinds of trip mask " + now
                + "; at load: differ " + was[4] + ", ignored " + was[6] + ", kinds skipped " + c[606] + ")";
        }

        public static object HookedCallerCheck(string what) { return HknCheck("hookedcaller", what, kHkn, HknForceCaller); }
        public static object GuardNameCheck(string what) { return HknCheck("guardname", what, kGnm, HknForceGuard); }
    }
}

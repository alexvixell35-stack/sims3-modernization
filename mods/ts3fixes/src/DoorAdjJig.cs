using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // dooradjjig / dooradjjighh (docs/914 §5, default off): the door keep-clear siblings of doorseat among the use-time
    // placement tests (tools/static/dooradj-siblings.semgrep.yml, rule dooradj-usetime-placement-test).
    //
    // [verified, decompiled] World.TestObjectPlacement refuses a spot in front of a door unless the caller passes EA's own
    // flag TestObjectPlacementBooleans.AllowInFrontOfDoors (0x200), which EA sets where it wants that (tomb trap crossing
    // slots, pushable statues, outdoor trash cans). Two use-time callers place a temporary jig without it and end the
    // action when it is refused, with no other spot tried:
    //   Umbrella.RouteToUpgradeJig: the upgrade jig on the umbrella's own spot (the Sim's working area round it); refused =
    //     the route-fail balloon, the upgrade does not start. An umbrella placed legally beside a door cannot be upgraded.
    //   SocialJigTwoPersonHorseKick.PlaceJig: the kick jig behind the horse; refused = route-fail balloon and the
    //     "not enough space" notice.
    // The other leads keep the game's answer on purpose: GardenGnome.RouteToGnome and the pool lounger's drift test move
    // the object itself (it must not land in a doorway); Terrarium / RidingSkill / the store dance floor fall back to
    // FindGoodLocation; the tomb trap already passes the flag; the platform portal lane checks already allow tunnel
    // portals and try another lane.
    //
    // Fix: inside those two methods only (a scope set by a swap of each), a refused placement test without the flag and
    // with a door or arch within kDaJigReach of the tested spot is made again with AllowInFrontOfDoors. The jig is
    // temporary; Sims walking through the doorway clip past it (clipping at portals is allowed). Door locks are not a
    // placement question: a locked door stays locked. Scope: dooradjjig = the action of Sims the player does not
    // control, dooradjjighh = household and selected Sims (either participant of the kick). Off = compare mode: the
    // retry is made and counted as "would pass", the game's answer is returned. Counters 5939-5947; household split
    // 26074 allowed / 26077 would (DoorAdj.cs).
    public static partial class Fixes
    {
        const int kDjUmbrella = 5939, kDjKick = 5940, kDjCases = 5941, kDjAllowed = 5942, kDjStill = 5943, kDjWould = 5944,
            kDjExempt = 5945, kDjErrors = 5946, kDjNoDoor = 5947;
        const float kDaJigReach = 2.5f;   // a door or arch this close (flat, metres) to the jig's spot

        sealed class DaJigScope { public int Mode; public Lot Lot; public string Who; public ulong Task; public bool Player; }
        static DaJigScope sDaJigScope;
        static string sDjMiss = "";

        static void ApplyDoorAdjJig()
        {
            sDjMiss = "";
            Type og = typeof(ObjectGuid), ob = typeof(TestObjectPlacementBooleans), v3 = typeof(Vector3), q = typeof(Quaternion);
            if (!Patch(typeof(World), "TestObjectPlacement", new Type[] { og, ob, v3, q }, typeof(DaWorldHook), "TopQHook", "TopQOrig"))
                sDjMiss += "World.TestObjectPlacement(pos, rot) ";
            if (!Patch(typeof(World), "TestObjectPlacement", new Type[] { og, ob, typeof(ObjectGuid[]), v3, q, typeof(uint), typeof(uint).MakeByRefType(), typeof(ObjectPlacementError[]).MakeByRefType() },
                typeof(DaWorldHook), "TopIgnErrHook", "TopIgnErrOrig")) sDjMiss += "World.TestObjectPlacement(ignore, errors) ";
            if (!Patch(typeof(Umbrella), "RouteToUpgradeJig", new Type[] { typeof(Sim), typeof(Jig).MakeByRefType() }, typeof(DaUmbrellaHook), "UpHook", "UpOrig"))
                sDjMiss += "Umbrella.RouteToUpgradeJig ";
            if (!Patch(typeof(SocialJigTwoPersonHorseKick), "PlaceJig", new Type[] { typeof(Sim), typeof(Sim) }, typeof(DaKickHook), "KickHook", "KickOrig"))
                sDjMiss += "SocialJigTwoPersonHorseKick.PlaceJig ";
            sDjMiss = sDjMiss.Trim();
            if (sDjMiss.Length > 0) AppliedLog().Add("dooradjjig: not found: " + sDjMiss);
        }

        public static class DaWorldHook
        {
            public static bool TopQHook(ObjectGuid objectGuid, TestObjectPlacementBooleans options, Vector3 position, Quaternion orientation)
            {
                bool r = TopQOrig(objectGuid, options, position, orientation);
                if (r || sDaJigScope == null || sDaJigScope.Task != Simulator.CurrentTask.Value) return r;  // the scope's own task only (the method may yield)
                int w = DaJigWant(options, position);
                if (w == 0) return false;
                bool r2 = TopQOrig(objectGuid, (TestObjectPlacementBooleans)DoorAdjCore.WithDoorsAllowed((uint)options), position, orientation);
                return DaJigDone(w, r2);
            }
            public static bool TopQOrig(ObjectGuid objectGuid, TestObjectPlacementBooleans options, Vector3 position, Quaternion orientation) { return false; }  // receives World.TestObjectPlacement's original header

            public static bool TopIgnErrHook(ObjectGuid objectGuid, TestObjectPlacementBooleans options, ObjectGuid[] objIdsToIgnore, Vector3 position, Quaternion orientation,
                uint maxErrors, ref uint numErrors, ref ObjectPlacementError[] errors)
            {
                bool r = TopIgnErrOrig(objectGuid, options, objIdsToIgnore, position, orientation, maxErrors, ref numErrors, ref errors);
                if (r || sDaJigScope == null || sDaJigScope.Task != Simulator.CurrentTask.Value) return r;  // the scope's own task only (the method may yield)
                int w = DaJigWant(options, position);
                if (w == 0) return false;
                uint n2 = 0;
                ObjectPlacementError[] e2 = new ObjectPlacementError[maxErrors > 0 ? maxErrors : 1];
                bool r2 = TopIgnErrOrig(objectGuid, (TestObjectPlacementBooleans)DoorAdjCore.WithDoorsAllowed((uint)options), objIdsToIgnore, position, orientation, maxErrors, ref n2, ref e2);
                if (!DaJigDone(w, r2)) return false;  // the first answer's errors stay for the caller's balloon
                numErrors = 0;
                return true;
            }
            public static bool TopIgnErrOrig(ObjectGuid objectGuid, TestObjectPlacementBooleans options, ObjectGuid[] objIdsToIgnore, Vector3 position, Quaternion orientation,
                uint maxErrors, ref uint numErrors, ref ObjectPlacementError[] errors) { return false; }
        }

        public abstract class DaUmbrellaHook : Umbrella
        {
            public bool UpHook(Sim sim, out Jig upgradeJig)
            {
                long prev = SaveHold.Put(sDaJigScope);  // only the number: EA's method waits, and a save cannot write the scope itself
                sDaJigScope = DaJigEnter(sim, null, this, kDjUmbrella);
                try { return UpOrig(sim, out upgradeJig); }
                finally { sDaJigScope = SaveHold.Get<DaJigScope>(prev); SaveHold.Drop(prev); }
            }
            public bool UpOrig(Sim sim, out Jig upgradeJig) { upgradeJig = null; return false; }
        }

        public abstract class DaKickHook : SocialJigTwoPersonHorseKick
        {
            public bool KickHook(Sim actorA, Sim actorB)
            {
                long prev = SaveHold.Put(sDaJigScope);  // only the number: EA's method waits, and a save cannot write the scope itself
                sDaJigScope = DaJigEnter(actorA, actorB, actorB, kDjKick);
                try { return KickOrig(actorA, actorB); }
                finally { sDaJigScope = SaveHold.Get<DaJigScope>(prev); SaveHold.Drop(prev); }
            }
            public bool KickOrig(Sim actorA, Sim actorB) { return false; }
        }

        // The scope of one call of the two methods; null = no retry inside it (nothing known, or an error).
        static DaJigScope DaJigEnter(Sim a, Sim b, GameObject at, int site)
        {
            try
            {
                if (a == null || at == null) return null;
                PatchCounters()[site]++;
                bool player = IsPlayerSim(a) || (b != null && IsPlayerSim(b));
                DaJigScope s = new DaJigScope();
                s.Mode = DoorSeatCore.Decide(true, true, player, ShortcutOn("dooradjjig"), ShortcutOn("dooradjjighh"));
                s.Player = player;
                s.Lot = at.LotCurrent ?? a.LotCurrent;
                s.Task = Simulator.CurrentTask.Value;
                s.Who = (site == kDjUmbrella ? "umbrella upgrade" : "horse kick") + " " + BuWho(a) + " " + a.FullName;
                return s.Lot == null || s.Lot.IsWorldLot ? null : s;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { DjError(e); return null; }
        }

        // A refused test inside a scope: 0 = keep the game's answer, 1 = retry and use it, 2 = retry and only count it.
        static int DaJigWant(TestObjectPlacementBooleans options, Vector3 position)
        {
            try
            {
                DaJigScope s = sDaJigScope;
                int near = 0;
                foreach (CommonDoor d in s.Lot.GetObjects<CommonDoor>())
                    if (d != null && d.InWorld && DoorAdjCore.PortalNear(BuFlat(d.Position, position), d.Position.y - position.y, kDaJigReach)) near++;
                int[] c = PatchCounters();
                if (!DoorAdjCore.JigCase(true, true, (uint)options, near)) { if (near == 0) c[kDjNoDoor]++; return 0; }
                c[kDjCases]++;
                if (s.Mode == DoorSeatCore.kExempt) { c[kDjExempt]++; return 0; }
                return s.Mode == DoorSeatCore.kGo ? 1 : 2;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { DjError(e); return 0; }
        }

        static bool DaJigDone(int want, bool passed)
        {
            int[] c = PatchCounters();
            DaJigScope s = sDaJigScope;
            if (want == 2) { if (passed) { c[kDjWould]++; if (s.Player) c[kDjWouldHh]++; } DaLine(s.Who + ": jig refused by a door's keep-clear area, " + (passed ? "would pass" : "refused by more than the door") + " (off)"); return false; }
            c[passed ? kDjAllowed : kDjStill]++;
            if (passed && s.Player) c[kDjAllowedHh]++;
            DaLine(s.Who + ": jig refused by a door's keep-clear area, " + (passed ? "allowed in front of the door" : "still refused (not only the door)"));
            return passed;
        }

        static void DjError(Exception e)
        {
            int[] c = PatchCounters();
            c[kDjErrors]++;
            if (c[kDjErrors] <= 3) DiagLine("dooradjjig: error: " + e.GetType().Name + ": " + e.Message);
        }

        // DoorAdjCheck jig: the umbrella upgrade jig (EP8) is made out of the world and tested on the spot of every object of
        // the lot within 3 m of a door (DaList), the way Umbrella.RouteToUpgradeJig tests it (routable, that object and the
        // selected Sim ignored), with and without AllowInFrontOfDoors; and on every Umbrella of the lot. Read-only: the jig
        // is destroyed. A spot refused without the flag and passed with it is the door keep-clear cause.
        static string DjProbe()
        {
            Sim sel = PlumbBob.SelectedActor;
            if (sel == null || sel.LotCurrent == null) return "dooradjjig probe: no selected Sim on a lot";
            Jig jig = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("umbrellaUpgrade_jig", ProductVersion.EP8) as Jig;
            if (jig == null) return "dooradjjig probe: no umbrella upgrade jig (EP8 not installed)";
            try
            {
                if (sDaObjs.Count == 0) DaList(sel.LotCurrent);
                System.Collections.Generic.List<GameObject> spots = new System.Collections.Generic.List<GameObject>(sDaObjs);
                foreach (Umbrella u in sel.LotCurrent.GetObjects<Umbrella>()) if (u.InWorld && !spots.Contains(u)) spots.Add(u);
                System.Text.StringBuilder b = new System.Text.StringBuilder("dooradjjig probe:");
                int refused = 0, doorOnly = 0;
                foreach (GameObject o in spots)
                {
                    Quaternion q = Quaternion.MakeFromForwardVector(o.ForwardVector);
                    ObjectGuid[] ign = new ObjectGuid[] { o.ObjectId, sel.ObjectId };
                    bool ea = World.TestObjectPlacement(jig.ObjectId, TestObjectPlacementBooleans.Routable, ign, o.Position, q);
                    bool fl = !ea && World.TestObjectPlacement(jig.ObjectId, (TestObjectPlacementBooleans)DoorAdjCore.WithDoorsAllowed((uint)TestObjectPlacementBooleans.Routable), ign, o.Position, q);
                    if (!ea) refused++;
                    if (fl) doorOnly++;
                    b.Append(" " + o.GetType().Name + " 0x" + o.ObjectId.Value.ToString("X") + ": " + (ea ? "ok" : fl ? "REFUSED, passes with doors allowed" : "REFUSED, also with doors allowed") + ";");
                }
                return b.Append(" | spots " + spots.Count + ", refused " + refused + ", door keep-clear only " + doorOnly + "; " + DjCounters()).ToString();
            }
            finally { jig.Destroy(); }
        }

        static string DjCounters()
        {
            int[] c = PatchCounters();
            return "dooradjjig: scopes umbrella " + c[kDjUmbrella] + ", horse kick " + c[kDjKick] + "; refused with a door near " + c[kDjCases] + " (allowed " + c[kDjAllowed]
                + ", still refused " + c[kDjStill] + ", off would pass " + c[kDjWould] + ", out of scope " + c[kDjExempt] + "), refused, no door near " + c[kDjNoDoor]
                + ", errors " + c[kDjErrors] + (sDjMiss.Length > 0 ? "; missing: " + sDjMiss : "");
        }
    }
}

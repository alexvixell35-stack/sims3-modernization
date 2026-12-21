using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // boatgone / boatgonehh (tuning kBoatGone / kBoatGoneHh, default off; docs/974 §2). A Sim left seated in a destroyed boat.
    //
    // [verified, ErrorTrap + logs] two natural hits, both NPC drivers of an NPC-generated BoatSpeedBoat: 2026-12-02 (phase run,
    // Bella Bachelor) and 2026-12-04 (player game, Isla Paradiso, Lora La Rosa, GoHome queued): NullReferenceException at
    // Boat.RouteBoatToLandOnWayToPosition+0x1f (route.SetOption2 on the null Route of boat.CreateRoute()) from
    // Boat.GetOutOfBoat.Run. boatroutenull's detector line names the boat: HasBeenDestroyed True, ObjectId 0, InWorld True,
    // driver = the Sim. [verified, decompiled] every way out of a boat works through the boat: GetOutOfBoat.Run plans with
    // boat.CreateRoute(), Boat.GetOut(Sim) reads the boat's shoreline spots and calls ReleaseSim / Release on it, and a
    // reset runs SittingInBoat.OnReset -> Vehicle.GetOut(sim, bOnReset: true) on the same dead boat. So the Sim stays in
    // the dead seat: EA throws each time an interaction needs it on land, boatroutenull's false only turns that into a
    // failure, and boatlandstuck's GetOut runs on the dead boat. Who destroyed the boat with its driver aboard is not in the
    // logs (candidates in docs/974 §2: GetInBoatRouteAction's catch destroys a DestroyOnRelease boat after PutInDriver).
    //
    // Fix (at the first EA reader, BoatRouteNullHook): when the seated Sim's boat HasBeenDestroyed, the Sim is unparented
    // from the dead seat, its posture set to Standing (what Boat.GetOut ends with: UnParent + PopPosture), and it is reset
    // with SetObjectToReset (EA's own last resort in Boat.GetOut when a Sim cannot get out anywhere); the reset's
    // AttemptToPutInSafeLocation then puts it on land. The call returns false (EA's "no way to land"). No live boat is
    // touched; a boat that only lost its RoutingComponent keeps boatroutenull's answer.
    // Scope: boatgone = NPCs, boatgonehh = household, selected and unknown-scope Sims too. Off = compare mode (would).
    // Counters 6500-6504: freed / would (off) / exempt (household) / errors / seen. Check: BoatGoneCheck run|result (result also
    // writes "boatgone result (switch on|off): would 6501=n, fixed 6500=n, errors 6503=n, ..." to the log). Forced repro boatgone-force.
    // No new swap: BoatRouteNullHook (already patched for boatroutenull) calls it.
    public static partial class Fixes
    {
        const int kBgFreed = 6500, kBgWould = 6501, kBgExempt = 6502, kBgErrors = 6503, kBgSeen = 6504;
        static string sBgLast = "";

        // true = the Sim was freed and reset (the caller returns false)
        static bool BgSeatedInDeadBoat(Sim a, Boat b)
        {
            int[] c = PatchCounters();
            try
            {
                SittingInBoat sib = a.Posture as SittingInBoat;
                bool seated = sib != null && sib.Container == b;
                bool hh = IsPlayerSim(a);
                int d = BoatGoneCore.Decide(seated, b.HasBeenDestroyed, ShortcutOn("boatgone"), hh, ShortcutOn("boatgonehh"));
                if (d == BoatGoneCore.kNone) return false;
                c[kBgSeen]++;
                string who = a.FullName + " (" + (hh ? "household" : "npc") + ") seated in destroyed " + b.GetType().Name;
                if (d == BoatGoneCore.kWould) { c[kBgWould]++; sBgLast = who + ": would free and reset"; VlLog("boatgone", "boatgone: " + sBgLast); return false; }
                if (d == BoatGoneCore.kExempt) { c[kBgExempt]++; sBgLast = who + ": exempt (household without boatgonehh)"; VlLog("boatgone", "boatgone: " + sBgLast); return false; }
                try { a.UnParent(); } catch (ResetException) { throw; } catch (Exception) { c[kBgErrors]++; }
                try { a.Posture = a.Standing; } catch (ResetException) { throw; } catch (Exception) { c[kBgErrors]++; }
                a.SetObjectToReset();
                c[kBgFreed]++;
                sBgLast = who + ": freed and reset";
                VlLog("boatgone", "boatgone: " + sBgLast);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBgErrors]++; }
            return false;
        }

        public static object BoatGoneCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "boatgone: seen " + c[kBgSeen] + "; on: freed " + c[kBgFreed] + ", exempt " + c[kBgExempt] + "; off: would " + c[kBgWould] + "; errors " + c[kBgErrors];
            if (what == "result")
            {
                // one log line per ask (queue logRequire reads ts3native.log); "would" = seen with boatgone off (EA's path ran),
                // "fixed" = freed and reset, "exempt" = household Sim seen with boatgone on and boatgonehh off (EA's path ran)
                string line = "boatgone result (switch " + (ShortcutOn("boatgone") ? "on" : "off") + "): would " + kBgWould + "=" + c[kBgWould]
                    + ", fixed " + kBgFreed + "=" + c[kBgFreed] + ", errors " + kBgErrors + "=" + c[kBgErrors] + ", exempt " + kBgExempt + "=" + c[kBgExempt]
                    + ", seen " + kBgSeen + "=" + c[kBgSeen] + "; hh " + (ShortcutOn("boatgonehh") ? "on" : "off") + (sBgLast.Length > 0 ? "; last: " + sBgLast : "");
                DiagLine(line);
                return line;
            }
            if (what != "run") return "boatgone <run|result>";
            bool ok = BoatGoneCore.Decide(true, true, true, false, false) == BoatGoneCore.kFree
                && BoatGoneCore.Decide(true, false, true, false, false) == BoatGoneCore.kNone
                && BoatGoneCore.Decide(false, true, true, false, false) == BoatGoneCore.kNone
                && BoatGoneCore.Decide(true, true, false, false, false) == BoatGoneCore.kWould
                && BoatGoneCore.Decide(true, true, true, true, false) == BoatGoneCore.kExempt
                && BoatGoneCore.Decide(true, true, true, true, true) == BoatGoneCore.kFree;
            return "boatgone: rules " + (ok ? "ok" : "FAILED") + ", switch " + (ShortcutOn("boatgone") ? "on" : "off") + (ShortcutOn("boatgonehh") ? " (+hh)" : "") + "; " + counters;
        }
    }
}

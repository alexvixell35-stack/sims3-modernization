using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // horsedigjig (tuning kHorseDigJig, ON by default, restores EA intent; docs/5602).
    //
    // [verified, decompiled Sim+HorseDig::Run] the autonomous dig (HorseDigAutonomy pushes HorseDig with no hit point) makes
    // a SocialJigOnePerson out of world to search a grass spot near the horse (FindGoodLocationNearby, PreferEmptyTiles |
    // Routable | LocatorMustBeOnGrass) and destroys it only when the search succeeds: `if (!FindGoodLocationNearby(...))
    // return false;` leaves the jig behind. Every failed dig (no free grass near the horse: paved, built-up or cramped lot)
    // leaks one object that nothing ever removes.
    // Fix: with no destination, the same search runs first here with a jig that is always destroyed. Found: the spot is
    // handed to EA through MountedTerrainInteraction.SetDestination, so EA's Run skips its own search and digs there. Not
    // found: the dig ends (false) as EA's would, before EA makes its jig. A dig with a destination (player click) is EA's.
    // Hook installed only when the switch is on at load. All horses (an EA leak fix; nothing else changes).
    //
    // Counters: [47220] fixed (failed search, no jig left), [47221] would (switch off, EA leaks a jig), [47222] errors.
    public static partial class Fixes
    {
        const int kHdjFixed = 47220, kHdjWould = 47221, kHdjErrors = 47222;
        const FindGoodLocationBooleans kHdjBools = FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.LocatorMustBeOnGrass;

        static void ApplyHorseDigJig()
        {
            if (!ShortcutOn("horsedigjig")) return;
            Patch(typeof(Sim.HorseDig), "Run", Type.EmptyTypes, typeof(HdjHook), "RunHook", "RunOrig");
        }

        // Pure (also used by the check): EA searches only when the destination is unset (Invalid or Zero).
        internal static bool HdjSearches(Vector3 dest)
        {
            return dest == Vector3.Invalid || dest == Vector3.Zero;
        }

        // EA's search with a jig that is always destroyed; pos = the spot when found.
        static bool HdjFind(Sim actor, out Vector3 pos)
        {
            pos = actor.Position;
            Vector3 fwd = actor.ForwardVector;
            SocialJigOnePerson jig = SocialJigOnePerson.CreateOutOfWorld();
            try
            {
                return GlobalFunctions.FindGoodLocationNearby(jig, ref pos, ref fwd, 0f, GlobalFunctions.FindGoodLocationStrategies.All, kHdjBools);
            }
            finally { jig.Destroy(); }
        }

        public class HdjHook
        {
            public bool RunHook()
            {
                Sim.HorseDig self = (object)this as Sim.HorseDig;
                try
                {
                    Sim actor = self != null ? self.Actor : null;
                    if (actor != null && HdjSearches(self.GetTargetPosition()))
                    {
                        Vector3 pos;
                        bool found = HdjFind(actor, out pos);
                        if (ShortcutOn("horsedigjig"))
                        {
                            if (!found) { PatchCounters()[kHdjFixed]++; return false; }  // EA: return false, here without its leaked jig
                            self.SetDestination(pos);  // EA's own search would give this spot; its Run now skips the search
                        }
                        else if (!found) PatchCounters()[kHdjWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHdjErrors]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives Sim+HorseDig.Run
        }

        // HorseDigJigCheck run|result (read-only). Rows: an unset destination (Invalid, Zero) searches, a set one does not.
        public static object HorseDigJigCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "horsedigjig result (switch " + (ShortcutOn("horsedigjig") ? "on" : "off") + "): would " + kHdjWould + "=" + c[kHdjWould]
                    + ", fixed " + kHdjFixed + "=" + c[kHdjFixed] + ", errors " + kHdjErrors + "=" + c[kHdjErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "horsedigjig <run|result>";
            bool on = ShortcutOn("horsedigjig");
            bool rows = HdjSearches(Vector3.Invalid) && HdjSearches(Vector3.Zero) && !HdjSearches(new Vector3(1f, 0f, 1f));
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "horsedigjig check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; hooks=" + EpSwapCount(typeof(HdjHook)) + "/1; verdict: " + verdict
                + "; would " + kHdjWould + "=" + c[kHdjWould] + ", fixed " + kHdjFixed + "=" + c[kHdjFixed] + ", errors " + kHdjErrors + "=" + c[kHdjErrors];
        }
    }
}

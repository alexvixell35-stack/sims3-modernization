using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // peopledoorlist (tuning kPeopleDoorList, ON, docs/12792): a person whose walk ends at a locked door goes to that door and reacts, as the
    // game means it, also when our own asyncroute searched the way.
    // [verified, decompiled] SimRoutingComponent.AboutToPlanRouteCallback empties LockedDoorsDuringPlan, the search fills it
    // (Sim.OnPortalPathPlan), DoRouteFailureBehavior takes the door from it. asyncroute searches first and the callback comes after: the
    // list is empty and the Sim turns on the spot (docs/185 §2, §5). preplancb repairs it for every plan but is off; preplancbgreet
    // only where the game bans doors, so not at home, for a greeted guest or in an open venue.
    // Here only the callback's first step is done early: the list is emptied before the search, and RestoreDoors (RouteBackoff.cs) puts the
    // doors of the search back after the callback. No second callback, no changed route option, no lock passed. Animals: petdoorreact (docs/12782).
    // The game has no limit on repeats. A Sim the player does not control goes up to a shut door once per game hour; a second
    // failed walk within it, for another interaction, stays as it was before this fix. The hour starts when the game has found the way to
    // the door, not when a search fails: several callers only ask, or switch the show off after the search (Route.DoRouteFail).
    // Counters: [126160] searches of people that lose the list (off), [126161] that keep it (on), [126162] errors,
    // [126163] failed walks that kept their doors, [126164] repeats of townspeople left without.
    public static partial class Fixes
    {
        const int kPdl = 126160;
        const float kPdlAgainMin = 60f;

        sealed class PdlTown
        {
            public ulong Route;  // the route whose list this fix keeps now, 0 = none
            public ulong Failed; // the route that failed at a locked door and kept its doors; the game plans the walk to the door on the same one
            public int FailedIa; // serial of the interaction it failed for
            public bool Went;
            public DateAndTime At;
            public int Ia;       // serial of the interaction that went to the door
        }
        static readonly Dictionary<ulong, PdlTown> sPdlTowns = new Dictionary<ulong, PdlTown>();

        // For the check only (PeopleDoorsChecks.cs): the route it looks at, and whether this fix put that route's doors back.
        static ulong sPdlWatch;
        static bool sPdlWatchAsked, sPdlWatchKept;
        static void PdlPut(ulong route) { if (sPdlWatchAsked && route == sPdlWatch) sPdlWatchKept = true; }

        static bool PdlRecent(PdlTown t)
        {
            float gone = t.Went ? SimClock.ElapsedTime(TimeUnit.Minutes, t.At) : -1f;  // below 0 too when another save was loaded
            return gone >= 0f && gone < kPdlAgainMin;
        }

        static Sim PdlPerson(ScriptCore.Route r)
        {
            IScriptProxy f = r.Follower;
            Sim sim = f != null ? f.Target as Sim : null;
            return sim != null && sim.SimDescription != null && !sim.SimDescription.IsPet && sim.SimRoutingComponent != null ? sim : null;
        }

        // Before the search. pre: preplancb or preplancbgreet made its early call, so the list is theirs. True: the caller keeps the doors the search finds.
        static bool PdlKeep(ScriptCore.Route r, bool on, bool pre)
        {
            int[] c = PatchCounters();
            try
            {
                Sim sim = PdlPerson(r);
                if (sim == null) return pre;
                PdlTown t;
                if (pre)
                {
                    if (sPdlTowns.TryGetValue(sim.ObjectId.Value, out t)) t.Route = 0uL;  // left by a search the worker turned down
                    return true;
                }
                if (!on) { c[kPdl]++; return false; }
                if (!sim.IsSelectable)
                {
                    if (!sPdlTowns.TryGetValue(sim.ObjectId.Value, out t))
                    {
                        if (sPdlTowns.Count >= 512) sPdlTowns.Clear();
                        sPdlTowns[sim.ObjectId.Value] = t = new PdlTown();
                    }
                    t.Route = r.Handle;
                }
                sim.SimRoutingComponent.LockedDoorsDuringPlan.Clear();
                c[kPdl + 1]++;
                if (r.Handle == sPdlWatch) sPdlWatchAsked = true;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPdl + 2]++; return pre; }
        }

        // After the search and the game's callback. True: leave the list empty (a repeat of a townsperson). Lists kept by preplancb or preplancbgreet are not judged.
        static bool PdlHold(ScriptCore.Route r, List<Door> doors)
        {
            if (!ShortcutOn("peopledoorlist")) return false;
            int[] c = PatchCounters();
            try
            {
                Sim sim = PdlPerson(r);
                if (sim == null) return false;
                PdlTown t = null;
                bool mine = false;
                if (!sim.IsSelectable && sPdlTowns.TryGetValue(sim.ObjectId.Value, out t))
                {
                    mine = t.Route == r.Handle;
                    t.Route = 0uL;
                    if (!r.DoRouteFail && t.Failed == r.Handle && r.PlanResult.mType == RoutePlanResultType.Succeeded)
                    {
                        // the walk to the door (SimRoutingComponent.DoRouteFailForDoor: DoRouteFail off, same route, same interaction)
                        t.Failed = 0uL;
                        if (sRcInst.Of(sim.CurrentInteraction) == t.FailedIa && !PdlRecent(t)) { t.Went = true; t.At = SimClock.CurrentTime(); t.Ia = t.FailedIa; }
                        return false;
                    }
                }
                if (doors == null || !r.DoRouteFail || !sim.CheckPlayRouteFailFrequency() || r.PlanResult.mType != RoutePlanResultType.FailedBecauseDestinationPortalLocked) return false;
                if (mine)
                {
                    int ia = sRcInst.Of(sim.CurrentInteraction);
                    if (PdlRecent(t) && ia != t.Ia) { c[kPdl + 4]++; return true; }
                    t.Failed = r.Handle;
                    t.FailedIa = ia;
                }
                c[kPdl + 3]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPdl + 2]++; return false; }
        }
    }
}

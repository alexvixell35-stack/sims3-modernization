using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12795: forced checks of FirePeople.cs, on the machinery of PetsAndFireChecks.cs (own task for each step, a quiet flame that calls nobody, clean puts all back).
    // A test woman stands 16 m from a flame. The repros turn fireclip off, which would send her out of the 65 m instead. The fire's call is the game's own method; only its moments and the time gone by are set here.
    public static partial class Fixes
    {
        static void FpFiresOut(Lot l)
        {
            if (l == null) return;
            foreach (Fire f in l.GetObjects<Fire>()) if (f != null && !f.HasBeenDestroyed) f.ExtinguishFireNow(true);
        }

        static object FpCheck(string sw, string what, int slot, PafStep step)
        {
            if (what == "clean" && !sPafBusy) { sFpTestHome = null; sFpeOldTurn = false; FpFiresOut(sPafLot); FpeUnlock(); }
            return PafCheck(sw, what, slot, step);
        }

        static string FpMake()
        {
            sFpTestHome = null;
            foreach (Lot l in PafLots(false))
            {
                if (sPafStop) return "stopped, ready False";
                if (!PafEmpty(l)) continue;
                FpFiresOut(l);
                Simulator.Sleep(5);
                if (PafSim(0) == null)
                {
                    Sim made = PafBorn(CASAgeGenderFlags.Human, l.GetCenterPosition());
                    if (made == null) return "no test Sim, ready False";
                    made.TraitManager.RemoveAllElements();  // neither brave nor a coward
                    Simulator.Sleep(5);  // the lot lists her only after that; the log line about the start looks there for the nearest person
                }
                Sim s = PafSim(0);
                for (int k = 0; k < 9; k++)
                {
                    Vector3 p = PafAround(l.GetCenterPosition(), k == 0 ? 0f : 6f, k);
                    p.y = World.GetTerrainHeight(p.x, p.z);
                    if (!World.IsPositionOutside(p)) continue;
                    sPafFlame = PafLight(l, p, 0);
                    if (sPafFlame == null) continue;
                    sPafLot = l;
                    string far = PafMove(s, sPafFlame, 16f);
                    if (far != null && s.LotCurrent == l) return "flame on '" + l.Name + "', test Sim " + far + " m away, outside " + s.IsOutside + ", ready True";
                    FpFiresOut(l);
                    Simulator.Sleep(5);
                }
            }
            return "no lot with room, ready False";
        }

        // One call of the fire at her, the game's own way. Does the panic stand in her queue now?
        static bool FpCall(Sim s)
        {
            FireSource src = sPafFlame.LotCurrent.FireManager.FireSource;
            ReactionBroadcasterParams p = (ReactionBroadcasterParams)typeof(FireSource).GetField("kFireReactionBroadcastParams", kStaticAll).GetValue(null);
            ReactionBroadcaster b = new ReactionBroadcaster(src, p, new ReactionBroadcaster.BroadcastCallback(PafNobody));
            try { ((PafCallFn)Bind(typeof(PafCallFn), src, typeof(FireSource).GetMethod("FireReaction", kInstAll)))(s, b); }
            finally { b.Dispose(); }
            return FpHeld(s);
        }

        // She is at 16 m with an empty queue and the fire has just begun for her; null = all right.
        static string FpReady(Sim s)
        {
            if (s == null || sPafFlame == null || sPafFlame.HasBeenDestroyed) return "no set-up, run make first; verdict: WRONG";
            s.InteractionQueue.CancelAllInteractions();
            if (!FpOver(s, 120)) return "an earlier panic does not end; verdict: WRONG";
            if (PafMove(s, sPafFlame, 16f) == null) return "no place 16 m from the flame; verdict: WRONG";
            sFpBlazes.Remove(sPafLot.LotId);
            return null;
        }

        // Waits until she has walked to the flame and the panic itself plays (ReactToFire.RunPanicAnimation), still on the lot.
        static bool FpPanics(Sim s)
        {
            for (int i = 0; i < 200 && !sPafStop; i++)
            {
                InteractionInstance now = s.InteractionQueue.GetCurrentInteraction();
                if (now != null && now.InteractionDefinition == FireSource.ReactToFire.Singleton && now.mCurrentStateMachine != null && !s.IsRouting) return s.LotCurrent == sPafLot;
                Simulator.Sleep(10);
            }
            return false;
        }

        // Waits for the end of the panic without touching her queue.
        static bool FpOver(Sim s, int tries)
        {
            for (int i = 0; i < tries && !sPafStop; i++)
            {
                InteractionInstance now = s.InteractionQueue.GetCurrentInteraction();
                if (!FpHeld(s) && (now == null || now.InteractionDefinition != FireSource.ReactToFire.Singleton)) return true;
                Simulator.Sleep(10);
            }
            return false;
        }

        static DateAndTime FpAgo(float minutes) { return SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Minutes, minutes); }

        static bool FpQueued(Sim s, InteractionInstance order)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i == order) return true;
            return false;
        }

        // The game's answer to our order to change, by name; only for the report.
        static string FpCoatAllowed(Sim s)
        {
            InteractionInstanceParameters p = FpCoatOrder(s).GetInteractionParameters();
            GreyedOutTooltipCallback grey = null;
            return sFpCoatOrder.Test(ref p, ref grey).ToString();
        }

        static string FpCoatStep(string what)
        {
            if (what == "make") return FpMake();
            Sim s = PafSim(0);
            string no = FpReady(s);
            if (no != null) return no;
            if (!SeasonsManager.Enabled) return "needs Seasons (EP8); verdict: WRONG";
            FieldInfo cold = typeof(Sim).GetField("kTemperatureToSwitchToOuterwear", kStaticAll);
            object was = cold.GetValue(null);
            try
            {
                cold.SetValue(null, 1000f);  // any weather counts as cold for the time of this step; put back below
                if (s.CurrentOutfitCategory != OutfitCategories.Everyday) s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
                string before = s.CurrentOutfitCategory.ToString();
                bool held = FpCall(s) && FpPanics(s);
                // An order that waits behind the panic with the priority of the player's Go Home.
                InteractionInstance order = FireSource.WatchFire.Singleton.CreateInstance(sPafFlame.LotCurrent.FireManager.FireSource, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                bool kept = s.InteractionQueue.Add(order);
                FpCall(s);
                kept = kept && !order.Cancelled && FpQueued(s, order) && !s.InteractionQueue.HasInteractionOfType(sFpCoatOrder);
                s.InteractionQueue.CancelInteraction(order.Id);
                string allowed = FpCoatAllowed(s);
                bool again = FpCall(s);
                bool sent = s.InteractionQueue.HasInteractionOfType(sFpCoatOrder);
                for (int i = 0; i < 120 && !sPafStop && s.CurrentOutfitCategory != OutfitCategories.Outerwear && (sent || i < 20); i++) Simulator.Sleep(10);
                bool dressed = s.CurrentOutfitCategory == OutfitCategories.Outerwear;
                return "panics " + held + "/" + again + ", waiting order kept " + kept + ", the game's test of the order " + allowed + ", wears " + before + ", order to change " + sent + ", wears " + s.CurrentOutfitCategory
                    + PafVerdict("firecoat", kFpCoat, held && kept && !sent && !dressed, held && kept && sent && dressed);
            }
            finally { cold.SetValue(null, was); s.InteractionQueue.CancelAllInteractions(); }
        }

        static string FpEndStep(string what)
        {
            if (what == "make") return FpMake();
            Sim s = PafSim(0);
            string no = FpReady(s);
            if (no != null) return no;
            bool held = FpCall(s) && FpPanics(s);
            bool far = PafMove(s, sPafFlame, 16f) != null;  // the walk of the reaction ends beside the flame; she is put back while the panic plays
            FpMan m = sFpBlazes[sPafLot.LotId].People[s.SimDescription.SimDescriptionId];
            m.Coat = m.Safe = true;  // the coat is not part of this check
            m.Since = FpAgo(kFpSafeMin - 5f);
            bool still = FpCall(s), early = m.Free;
            m.Since = FpAgo(kFpSafeMin + 1f);
            FpCall(s);
            bool free = m.Free, over = FpOver(s, free ? 120 : 30);  // nothing else empties her queue
            bool later = FpCall(s);
            bool moved = PafMove(s, sPafFlame, 5f) != null, close = FpCall(s);
            s.InteractionQueue.CancelAllInteractions();
            return "panics " + held + ", at 16 m " + far + ", let out after 10 min " + early + ", after 16 min " + free + ", panic over " + over + ", called again at 16 m " + later + ", called at 5 m " + close
                + PafVerdict("firepanicend", kFpEnd, held && far && still && !free && !over && later, held && far && still && !early && free && over && !later && moved && close);
        }

        // The fire holds her and is this old at the next call. Is she sent to the flame then?
        static bool FpSentAt(Sim s, float minutes)
        {
            FpBlaze b = sFpBlazes[sPafLot.LotId];
            b.People[s.SimDescription.SimDescriptionId].Coat = true;
            b.Start = FpAgo(minutes);
            FpCall(s);
            return FpPutsOut(s);
        }

        static string FpFightStep(string what)
        {
            if (what == "make") return FpMake();
            Sim s = PafSim(0);
            string no = FpReady(s);
            if (no != null) return no;
            sFpTestHome = sPafLot;
            try
            {
                bool held = FpCall(s) && FpPanics(s);
                bool early = FpSentAt(s, kFpFightMin - 5f), sent = FpSentAt(s, kFpFightMin + 1f), stays = false;
                if (sent)
                {
                    // As when the player cancels the order: she is not sent a second time.
                    s.InteractionQueue.CancelInteraction(sFpBlazes[sPafLot.LotId].People[s.SimDescription.SimDescriptionId].Order.Id);
                    for (int k = 0; k < 120 && !sPafStop && FpPutsOut(s); k++) Simulator.Sleep(10);
                    stays = !FpPutsOut(s) && FpOver(s, 120) && FpCall(s) && FpPanics(s) && !FpSentAt(s, kFpFightMin + 4f);
                    no = FpReady(s);  // a new fire for her memory
                    if (no != null) return no;
                    held = held && FpCall(s) && FpPanics(s);
                    sent = FpSentAt(s, kFpFightMin + 1f);
                }
                int i = 0;
                for (; i < 400 && !sPafStop && !sPafFlame.HasBeenDestroyed && (sent || i < 20); i++) Simulator.Sleep(10);
                bool gone = sPafFlame.HasBeenDestroyed;
                return "held by the fire " + held + ", sent after 25 min " + early + ", after 31 min " + sent + ", not again after a cancel " + stays + ", flame out " + gone
                    + PafVerdict("firefamilyfight", kFpFight, held && !sent && !gone, held && !early && sent && stays && gone);
            }
            finally { sFpTestHome = null; s.InteractionQueue.CancelAllInteractions(); }
        }

        // ---- firefamilyfight: an order of somebody else that waits for ever ----

        static bool FpeIsNow(Sim s, InteractionInstance order) { return order != null && s.InteractionQueue.GetCurrentInteraction() == order; }

        static string FpeTurnStep(string what)
        {
            if (what == "make")
            {
                string said = FpMake();
                if (!said.EndsWith("ready True", StringComparison.Ordinal)) return said;
                Sim second = PafBorn(CASAgeGenderFlags.Human, PafSim(0).Position);
                if (second == null) return "no second test Sim, ready False";
                second.TraitManager.RemoveAllElements();
                return said;
            }
            Sim s = PafSim(0), busy = PafSim(1);
            string no = FpReady(s);
            if (no != null) return no;
            busy.InteractionQueue.CancelAllInteractions();
            if (!FpOver(busy, 120)) return "an earlier panic of the second Sim does not end; verdict: WRONG";
            sFpTestHome = sPafLot;
            sFpeOldTurn = what == "old";
            try
            {
                // Her panic has a higher priority than the order behind it, so the order waits until the fire is out.
                InteractionInstance hold = FireSource.ReactToFire.Singleton.CreateInstance(sPafLot.FireManager.FireSource, busy, new InteractionPriority(InteractionPriorityLevel.Fire, 9f), false, true);
                InteractionInstance wait = Fire.Extinguish.Singleton.CreateInstance(sPafFlame, busy, new InteractionPriority(InteractionPriorityLevel.Fire, 5f), false, true);
                bool stuck = busy.InteractionQueue.Add(hold) && FpPanics(busy) && busy.InteractionQueue.Add(wait);
                bool held = FpCall(s) && FpPanics(s);
                bool fresh = FpSentAt(s, kFpFightMin + 1f);
                FpBlaze b = sFpBlazes[sPafLot.LotId];
                b.Turns[wait.Id] = FpAgo(kFpeTurnMin - 5f);
                bool mid = FpSentAt(s, kFpFightMin + 1f);
                b.Turns[wait.Id] = FpAgo(kFpeTurnMin + 1f);
                bool late = FpSentAt(s, kFpFightMin + 1f);
                stuck = stuck && FpQueued(busy, wait) && !FpeIsNow(busy, wait);
                InteractionInstance mine = b.People[s.SimDescription.SimDescriptionId].Order;
                for (int k = 0; k < 120 && late && !sPafStop && !FpeIsNow(s, mine); k++) Simulator.Sleep(5);
                bool counts = false;
                if (FpeIsNow(s, mine)) { b.Turns[mine.Id] = FpAgo(kFpeTurnMin + 20f); counts = FpeAtWork(b, s); }  // who is at it counts, however long it takes
                for (int k = 0; k < 600 && !sPafStop && !sPafFlame.HasBeenDestroyed && (late || k < 20); k++) Simulator.Sleep(10);
                bool gone = sPafFlame.HasBeenDestroyed;
                int[] c = PatchCounters();
                bool all = ShortcutOn("firefamilyfight") && held && stuck && !fresh && !mid && c[kFpFight + 2] == 0;
                return "held by the fire " + held + ", the other's order waits " + stuck + ", sent when it is new " + fresh + ", after 5 min " + mid + ", after 11 min " + late + ", at work counts " + counts + ", flame out " + gone
                    + "; verdict: " + (all && sFpeOldTurn && !late && !gone ? "BROKEN" : all && !sFpeOldTurn && late && counts && gone ? "FIXED" : "WRONG");
            }
            finally { sFpTestHome = null; sFpeOldTurn = false; busy.InteractionQueue.CancelAllInteractions(); s.InteractionQueue.CancelAllInteractions(); }
        }

        // ---- firefamilyfight: four flames in a yard, one of two adults shut in ----

        static readonly List<CommonDoor> sFpeDoors = new List<CommonDoor>();  // locked by the check
        static Vector3 sFpeRoomSpot;  // a tile in his room where a flame could be lit

        static void FpeUnlock()
        {
            foreach (CommonDoor d in sFpeDoors) if (d != null && !d.HasBeenDestroyed) d.SetLockType(CommonDoor.tLock.Anybody);
            sFpeDoors.Clear();
        }

        // Four flames on open ground of the lot, 2 m apart; the first is sPafFlame.
        static bool FpeFour(Lot l)
        {
            for (int n = 0; n < 24 && !sPafStop; n++)
            {
                Vector3 mid = PafAround(l.GetCenterPosition(), 8f + 4f * (n / 8), n);
                List<Fire> lit = new List<Fire>();
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p = mid + new Vector3(i % 2 * 2f, 0f, i / 2 * 2f);
                    p.y = World.GetTerrainHeight(p.x, p.z);
                    Fire f = World.IsPositionOutside(p) ? PafLight(l, p, 0) : null;
                    if (f == null) break;
                    lit.Add(f);
                }
                if (lit.Count == 4) { sPafFlame = lit[0]; sPafLot = l; return true; }
                foreach (Fire f in lit) { f.ExtinguishFireNow(true); sPafThings.Remove(f); }
                if (lit.Count > 0) Simulator.Sleep(5);
            }
            return false;
        }

        // Puts him into a room of the house behind one of its doors.
        static bool FpeInside(Lot l, Sim him)
        {
            int n = 0;
            foreach (Door door in l.GetObjects<Door>())
                for (int side = -2; side <= 2; side += 4)
                {
                    if (sPafStop || ++n > 6) return false;
                    Vector3 p = door.Position + door.ForwardVector * side;
                    if (World.IsPositionOutside(p)) continue;
                    Fire f = PafLight(l, p, -1);  // only to know the room
                    if (f == null) continue;
                    Simulator.Sleep(10);
                    bool there = !f.HasBeenDestroyed && !f.IsOutside && PafEnter(him, f);
                    f.ExtinguishFireNow(true);
                    sPafThings.Remove(f);
                    Simulator.Sleep(10);
                    if (there) { sFpeRoomSpot = p; return true; }
                }
            return false;
        }

        static bool FpeWay(Sim s) { return FpReach(sPafLot, new FpBlaze(), s, new FpMan()) != null; }

        // A way to every flame, not only to one of the nearest three: in multi-29u and 29w one of the four could not be reached at all.
        static bool FpeWayAll(Sim s)
        {
            foreach (Fire f in sPafLot.GetObjects<Fire>())
            {
                if (f == null || f.HasBeenDestroyed) continue;
                Route way = s.CreateRoute();
                way.PlanToPointRadialRange(f.Position, 0.5f, 3f, RouteDistancePreference.NoPreference, RouteOrientationPreference.TowardsObject, sPafLot.LotId, new int[] { f.RoomId });
                if (!way.PlanResult.Succeeded()) return false;
            }
            return true;
        }

        static string FpeManyMake()
        {
            sFpTestHome = null;
            int houses = 0, room = 0, open = 0;
            foreach (Lot l in PafLots(true))
            {
                if (sPafStop) return "stopped, ready False";
                if (!PafEmpty(l) || l.GetObjects<Door>().Length == 0) continue;
                while (PafSim(1) == null)
                {
                    Sim made = PafBorn(CASAgeGenderFlags.Human, l.GetCenterPosition());
                    if (made == null) return "no test Sim, ready False";
                    made.TraitManager.RemoveAllElements();
                }
                Sim her = PafSim(0), him = PafSim(1);
                houses++;
                FpFiresOut(l);
                Simulator.Sleep(5);
                if (FpeInside(l, him) && FpeFour(l) && PafMove(her, sPafFlame, 16f) != null)
                {
                    room++;
                    if (FpeWay(him) && FpeWay(her))  // with the doors open both can come
                    {
                        open++;
                        foreach (CommonDoor d in l.GetObjects<CommonDoor>()) if (d.LockType == CommonDoor.tLock.Anybody) { sFpeDoors.Add(d); d.SetLockType(CommonDoor.tLock.Nobody); }
                        Simulator.Sleep(10);
                        if (!FpeWay(him) && FpeWayAll(her)) return "four flames at '" + l.Name + "', " + sFpeDoors.Count + " doors locked, a way before for both, now only for her, to every flame, ready True";
                        FpeUnlock();
                    }
                }
                FpFiresOut(l);
                Simulator.Sleep(5);
            }
            return "no empty house fits: " + houses + " houses, " + room + " with room for all, " + open + " with a way for both, ready False";
        }

        static Fire FpeBurning()
        {
            foreach (Fire f in sPafLot.GetObjects<Fire>()) if (f != null && !f.HasBeenDestroyed) return f;
            return null;
        }

        // His panic ends at once when his walk to a flame fails, and only who panics is asked for a way. So he panics at a flame in his own room,
        // which is taken away before the question.
        static bool FpeHoldHim(Sim him)
        {
            him.InteractionQueue.CancelAllInteractions();
            if (!FpOver(him, 120)) return false;
            Fire f = null;
            for (int k = 0; k < 9 && f == null && !sPafStop; k++)  // the tile of the set-up, or one beside him when something stands there now
            {
                f = PafLight(sPafLot, k == 0 ? sFpeRoomSpot : PafAround(him.Position, 2f, k), -1);
                if (f == null) continue;
                Simulator.Sleep(10);
                if (PafInRoom(him, f)) break;
                f.ExtinguishFireNow(true);
                sPafThings.Remove(f);
                f = null;
            }
            if (f == null) return false;
            bool held = FpCall(him) && FpPanics(him);
            f.ExtinguishFireNow(true);
            sPafThings.Remove(f);
            Simulator.Sleep(10);
            InteractionInstance now = him.InteractionQueue.GetCurrentInteraction();
            return held && f.HasBeenDestroyed && now != null && now.InteractionDefinition == FireSource.ReactToFire.Singleton;
        }

        static string FpeManyStep(string what)
        {
            if (what == "make") return FpeManyMake();
            Sim her = PafSim(0), him = PafSim(1);
            string no = FpReady(her);
            if (no != null) return no;
            sFpTestHome = sPafLot;
            try
            {
                bool held = FpCall(her) && FpPanics(her);
                bool shut = !him.IsOutside && !FpeWay(him);
                bool himHeld = FpeHoldHim(him);
                int plans = sFpBlazes[sPafLot.LotId].Plans;
                bool himSent = himHeld && FpSentAt(him, kFpFightMin + 1f);
                bool asked = himHeld && sFpBlazes[sPafLot.LotId].Plans > plans;  // ways to the flames were planned for him, so a locked door and nothing else kept him
                him.InteractionQueue.CancelAllInteractions();
                bool sent = FpSentAt(her, kFpFightMin + 1f);
                DateAndTime start = SimClock.CurrentTime(), called = start;
                string gone = "";
                Fire left = FpeBurning();
                while (left != null && !sPafStop && FpMinutes(start) < (sent ? 240f : 20f))
                {
                    Simulator.Sleep(10);
                    left = FpeBurning();
                    if (left == null || FpMinutes(called) < 3f) continue;
                    called = SimClock.CurrentTime();
                    sPafFlame = left;
                    // the game or another mod (NRaas Overwatch) may make a Sim new in the middle: take who is there now
                    if (!FpeHere(her)) { her = PafSim(0); gone += " her after " + FpMinutes(start).ToString("0"); }
                    if (!FpeHere(him)) { him = PafSim(1); gone += " him after " + FpMinutes(start).ToString("0"); }
                    if (FpeHere(her)) FpCall(her);  // as the fire does every 3 minutes
                    if (!FpeHere(him)) continue;
                    FpCall(him);
                    himSent |= FpPutsOut(him);
                    shut = shut && !him.IsOutside;
                }
                float took = FpMinutes(start);
                if (gone != "") DiagLine("firefamilyfightmany: not there any more:" + gone);
                int n = 0;
                string rest = "";
                foreach (Fire f in sPafLot.GetObjects<Fire>()) if (f != null && !f.HasBeenDestroyed) { n++; rest += " " + FpAt(f.Position) + " room " + f.RoomId; }
                if (sent && n > 0 && FpeHere(her)) DiagLine("firefamilyfightmany: left:" + rest + "; she is at " + FpAt(her.Position) + ", way now " + FpeWay(her) + ", ways planned " + sFpBlazes[sPafLot.LotId].Plans + ", her current order " + (her.InteractionQueue.GetCurrentInteraction() == null ? "none" : her.InteractionQueue.GetCurrentInteraction().GetType().Name));
                return "held by the fire " + held + ", he is shut in " + shut + ", held too " + himHeld + ", his way was asked " + asked + ", he is sent " + himSent + ", she is sent " + sent + ", flames left " + n + " after " + took.ToString("0") + " min"
                    + PafVerdict("firefamilyfight", kFpFight, held && shut && asked && !himSent && !sent && n == 4, held && shut && asked && !himSent && sent && n == 0);
            }
            finally { sFpTestHome = null; if (FpeHere(her)) her.InteractionQueue.CancelAllInteractions(); if (FpeHere(him)) him.InteractionQueue.CancelAllInteractions(); }
        }

        static bool FpeHere(Sim s) { return s != null && !s.HasBeenDestroyed && s.InteractionQueue != null; }

        static string FpeManyRun(string what)
        {
            try { return FpeManyStep(what); }
            finally { if (sPafStop) FpeUnlock(); }  // clean was asked in the middle
        }

        // ---- the lines about a start ----

        static GameObject FpeCopy<T>(Vector3 at) where T : GameObject
        {
            foreach (Lot l in LotManager.AllLots)
            {
                T[] there = l.IsWorldLot ? null : l.GetObjects<T>();
                if (there == null || there.Length == 0) continue;
                GameObject o = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(there[0].GetResourceKey()) as T;
                if (o == null) continue;
                o.AddToWorld();
                sPafThings.Add(o);
                at.y = World.GetTerrainHeight(at.x, at.z);
                o.SetPosition(at);
                return o;
            }
            return null;
        }

        // The texts for a flame with a chair beside it and a grill behind the chair: the grill must come first.
        static string FpeStartStep(string what)
        {
            if (what == "make")
            {
                string said = FpMake();
                if (!said.EndsWith("ready True", StringComparison.Ordinal)) return said;
                Vector3 at = sPafFlame.Position;
                GameObject chair = FpeCopy<Sims3.Gameplay.Objects.Seating.ChairDining>(at + new Vector3(0.5f, 0f, 0f)), grill = FpeCopy<Sims3.Gameplay.Objects.Appliances.Grill>(at + new Vector3(1.2f, 0f, 0f));
                Simulator.Sleep(5);
                return chair == null || grill == null ? "no dining chair or no grill in town to copy, ready False" : said;
            }
            if (sPafFlame == null || PafMove(PafSim(0), sPafFlame, 5f) == null) return "no set-up, run make first; verdict: WRONG";
            List<string> near = FpeThings(sPafLot, sPafFlame), people = FpePeople(sPafLot, sPafFlame);
            FpeStartLines(sPafLot, sPafFlame);
            string first = near[0], all = string.Join(", ", near.ToArray()), who = string.Join(", ", people.ToArray());
            GameObject copied = sPafThings.Find(delegate(GameObject o) { return o is Sims3.Gameplay.Objects.Appliances.Grill; });  // most grills of the game are a Barbeque... class
            bool grilled = copied != null && first.StartsWith("can start a fire: " + copied.GetType().Name + " ", StringComparison.Ordinal) && first.Contains("(used by 0, no food)"), chaired = all.Contains("Chair"), her = who.Contains(PafSim(0).FullName);
            return "grill first " + grilled + ", chair named " + chaired + ", person named " + her + "; " + all + "; " + who + "; verdict: " + (grilled && chaired && her && PatchCounters()[kFpLog] == 0 ? "FIXED" : "WRONG");
        }

        public static object FireFamilyFightTurnCheck(string what) { return FpCheck("firefamilyfight", what, kFpFight, FpeTurnStep); }
        public static object FireFamilyFightManyCheck(string what) { return FpCheck("firefamilyfight", what, kFpFight, FpeManyRun); }
        public static object FireStartLinesCheck(string what) { return FpCheck("firefamilyfight", what, kFpFight, FpeStartStep); }
        public static object FireCoatCheck(string what) { return FpCheck("firecoat", what, kFpCoat, FpCoatStep); }
        public static object FirePanicEndCheck(string what) { return FpCheck("firepanicend", what, kFpEnd, FpEndStep); }
        public static object FireFamilyFightCheck(string what) { return FpCheck("firefamilyfight", what, kFpFight, FpFightStep); }
    }
}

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
            if (what == "clean" && !sPafBusy) { sFpTestHome = null; FpFiresOut(sPafLot); }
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

        public static object FireCoatCheck(string what) { return FpCheck("firecoat", what, kFpCoat, FpCoatStep); }
        public static object FirePanicEndCheck(string what) { return FpCheck("firepanicend", what, kFpEnd, FpEndStep); }
        public static object FireFamilyFightCheck(string what) { return FpCheck("firefamilyfight", what, kFpFight, FpFightStep); }
    }
}

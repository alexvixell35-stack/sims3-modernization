using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two script errors from a player's log (docs/12520), each with its own switch, both ON by default.
    //
    // fightslotlost (kFightSlotLost): SnowWaterFightWait.IdleLoop moves a waiting player to a neighbouring place. A player who is on the
    // move list but has no place any more gives slot -1, and PlayerSlots[-1] = null throws IndexOutOfRangeException. He loses the place
    // when another player's move writes over it: IdleLoop never looks whether the new place was taken since the move was planned
    // [verified, decompiled]. Now both moves are dropped before EA's body: without a place, and onto a place somebody else holds.
    // fightorphanwait (FightOrphan.cs) then ends the wait of a player without a place.
    //
    // toddlercareempty (kToddlerCareEmpty): InsertBabyOrToddlerTransition reads mInteractionList[0] and only then asks for null. The
    // list can be empty by then: TryLocalToddlerCareRules plans a route first. Now the step in between is dropped with the order it was
    // for; ProcessOneInteraction asks for an empty list right after and ends as after any cancelled order.
    //
    // simler90's core changes neither method (docs/data/mod-method-diff.csv). Counters: [120421] fightslotlost would (switch off),
    // [120422] moves dropped, no place, [120423] moves dropped, place taken, [120424] errors; [120425] toddlercareempty would (switch
    // off), [120426] steps dropped, [120427] errors.
    public static partial class Fixes
    {
        const int kFslWould = 120421, kFslNoPlace = 120422, kFslTaken = 120423, kFslErrors = 120424;
        const int kTceWould = 120425, kTceDropped = 120426, kTceErrors = 120427;
        const BindingFlags kPl26 = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly FieldInfo sFslSlots = typeof(SnowWaterFight).GetField("PlayerSlots", kPl26);
        static readonly FieldInfo sFslMoves = typeof(SnowWaterFight).GetField("PlayersWhoShouldMove", kPl26);
        static readonly FieldInfo sTceList = typeof(InteractionQueue).GetField("mInteractionList", kPl26);
        static readonly FieldInfo sTceTarget = typeof(InteractionQueue).GetField("mBabyOrToddlerTransitionTargetInteraction", kPl26);
        static bool sFslHooked, sTceHooked;

        static void ApplyPlayerLogs1226()
        {
            if (sFslSlots != null && sFslMoves != null)
                sFslHooked = Patch(typeof(SnowWaterFight.SnowWaterFightWait), "IdleLoop", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(FslHook), "IdleHook", "IdleOrig");
            else AppliedLog().Add("fightslotlost: SnowWaterFight fields not found, not patched");
            if (sTceList != null && sTceTarget != null)
                sTceHooked = Patch(typeof(InteractionQueue), "InsertBabyOrToddlerTransition", new Type[] { typeof(InteractionInstance) }, typeof(TceHook), "InsertHook", "InsertOrig");
            else AppliedLog().Add("toddlercareempty: InteractionQueue fields not found, not patched");
        }

        // Pure: 0 = EA's move, 1 = the player has no place, 2 = somebody else holds the new one.
        internal static int FslRule(int from, bool taken) { return from < 0 ? 1 : taken ? 2 : 0; }

        // True: the move is dropped.
        static bool FslDrop(Sim player, SnowWaterFight fight)
        {
            if (player == null || fight == null) return false;
            PairedListDictionary<Sim, int> moves = sFslMoves.GetValue(fight) as PairedListDictionary<Sim, int>;
            if (moves == null || !moves.ContainsKey(player)) return false;
            Sim[] slots = sFslSlots.GetValue(fight) as Sim[];
            int to = moves[player];
            if (slots == null || to < 0 || to >= slots.Length) return false;
            int rule = FslRule(Array.IndexOf(slots, player), slots[to] != null && slots[to] != player);
            if (rule == 0) return false;
            if (!ShortcutOn("fightslotlost")) { PatchCounters()[kFslWould]++; return false; }
            moves.Remove(player);
            PatchCounters()[rule == 1 ? kFslNoPlace : kFslTaken]++;
            return true;
        }

        // True: no order left, nothing to put the step in front of.
        static bool TceDrop(InteractionQueue queue)
        {
            ICollection list = sTceList.GetValue(queue) as ICollection;
            if (list == null || list.Count > 0) return false;
            if (!ShortcutOn("toddlercareempty")) { PatchCounters()[kTceWould]++; return false; }
            sTceTarget.SetValue(queue, null);  // as EA after a step that could not be put in
            PatchCounters()[kTceDropped]++;
            return true;
        }

        static void Pl26Fail(string name, int slot, Exception e)
        {
            if (PatchCounters()[slot]++ < 5) DiagLine(name + ": error " + e.GetType().Name);
        }

        public class FslHook : SnowWaterFight.SnowWaterFightWait
        {
            public void IdleHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                bool drop = false;
                try { drop = FslDrop(Actor, Target); }
                catch (ResetException) { throw; }
                catch (Exception e) { Pl26Fail("fightslotlost", kFslErrors, e); }
                if (!drop) IdleOrig(smc, loopData);
            }
            public void IdleOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }  // receives EA's body
        }

        public class TceHook
        {
            public void InsertHook(InteractionInstance ii)
            {
                bool drop = false;
                try { drop = TceDrop((InteractionQueue)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception e) { Pl26Fail("toddlercareempty", kTceErrors, e); }
                if (!drop) InsertOrig(ii);
            }
            public void InsertOrig(InteractionInstance ii) { }  // receives EA's body
        }

        // Harness check (docs/12520). Read-only.
        public static object PlayerLogs1226Check(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string f = "fightslotlost result (switch " + (ShortcutOn("fightslotlost") ? "on" : "off") + "): would " + kFslWould + "=" + c[kFslWould]
                    + ", fixed " + kFslNoPlace + "=" + c[kFslNoPlace] + ", taken " + kFslTaken + "=" + c[kFslTaken] + ", errors " + kFslErrors + "=" + c[kFslErrors];
                string t = "toddlercareempty result (switch " + (ShortcutOn("toddlercareempty") ? "on" : "off") + "): would " + kTceWould + "=" + c[kTceWould]
                    + ", fixed " + kTceDropped + "=" + c[kTceDropped] + ", errors " + kTceErrors + "=" + c[kTceErrors];
                DiagLine(f);
                DiagLine(t);
                return f + "; " + t;
            }
            if (what != "run") return "playerlogs1226 <run|result>";
            bool rules = FslRule(-1, false) == 1 && FslRule(-1, true) == 1 && FslRule(2, true) == 2 && FslRule(2, false) == 0;
            return "playerlogs1226 check: rules " + rules + ", hooks " + sFslHooked + "/" + sTceHooked + "; verdict: " + (rules && sFslHooked && sTceHooked ? "OK" : "UNEXPECTED");
        }
    }
}

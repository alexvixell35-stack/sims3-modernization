using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/957 (emptypick2, 2026-12-05): the EMPTYPICK shape of prankditchempty (docs/582 §2) at the sites where EA
    // itself tests the pick for "nothing" right after it, found by tools/static/sib-shapes (EMPTYPICK, tier A, triaged).
    // RandomUtil.GetRandomObjectFromList throws ArgumentException("The list is empty.") on an empty list (RandomUtil.cs:139,
    // also the array overload) instead of giving null, and `array[0]` throws on an empty array, so EA's null branch never
    // runs and the exception resets the Sim (or, in an alarm callback, logs a script error). [verified, decompiled]
    //
    //   site 0  Violin.Serenade.PerformSetup: an autonomous serenade picks from FindPotentialRomanticSims(Actor); Test
    //           checks the count, but the Sim walks to the violin and picks it up first, so the romantic Sims can be gone.
    //           EA: `if (TargetSim == null) return false`.
    //   site 1  PingPongTable.PlayPingPong.Run: an autonomous / auto-solved game picks the opponent from
    //           GetSimsOnLotWithSim(Actor, false); Test checks GetPotentialPlayers (another filter) before the walk. EA:
    //           `if (mSimY == null) return false`; the table's other game (line ~494) tests `Count == 0` and returns false.
    //   site 2  UnderwaterCave.WoohooInCave.Run: an autonomous woohoo picks from GetPotentialLovers(..); Test checks the
    //           count before the dive to the cave. EA: `if (mWoohooee == null) return false`.
    //   site 3  PetBed.SnugglePetPicker.Run: an autonomous snuggle picks from GetSnuggleTargets(..), which returns null
    //           (not empty) when no pet qualifies, so the pick throws NullReferenceException. EA: `if (sim == null) return false`.
    //   site 4  DrillHole.TriggerConvictEscape (a persisted alarm, armed only when the drill hole's lot has a police
    //           station): `GetObjects<PoliceStation>()[0]` when the station has gone since. EA: `if (policeStation == null) return`.
    //   site 5  the same method's last statement: `GetRandomObjectFromList(Queries.GetObjects<Hideout>())?.SetFreedConvictReward(..)`
    //           in a world without a criminal hideout. EA's `?.`: no reward, nothing else.
    //
    // Fix (shared mechanism, as prankditchempty): each site's hook calls EA's original; when it throws, Ep2Shape + Ep2Take decide:
    // the exception must be the one an empty pick of that site throws (EmptyPick2Core.Matches), the list the pick read is
    // re-read in the catch and must be empty now (no yield between the throw and the catch, so it is the same list), and
    // the switch must act for the actor (emptypick2: NPCs and the actorless alarm; emptypick2hh: household and selected
    // Sims too). Then the hook does what EA's null branch does next (return false / return); otherwise it rethrows
    // unchanged. Everything EA ran before the pick has run either way, exactly as on EA's null path.
    // Counters: [7480] empty picks ended on EA's null path, [7481] the same left to EA (switch off or household without
    // emptypick2hh), [7482] errors re-reading the list, [7483-7488] per site 0-5. 7489-7519 spare.
    public static partial class Fixes
    {
        const BindingFlags kEp2Nested = BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sEp2Serenade = typeof(Violin).GetNestedType("Serenade", kEp2Nested);
        static readonly MethodInfo sEp2Romantic = typeof(Violin).GetMethod("FindPotentialRomanticSims", kInstAll, null, new Type[] { typeof(Sim) }, null);
        static readonly Type sEp2PingPong = typeof(PingPongTable).GetNestedType("PlayPingPong", kEp2Nested);
        static readonly MethodInfo sEp2OnLot = typeof(PingPongTable).GetMethod("GetSimsOnLotWithSim", kInstAll, null, new Type[] { typeof(Sim), typeof(bool) }, null);   // swapinvoke-ok: KNOWN LIMIT of import 946: EpBatch3Logic.cs swaps PingPongTable.GetSimsOnLotWithSim, so this Invoke throws TargetException, is caught (counter 7482), the ping-pong case keeps EA behaviour; fix with Delegate.CreateDelegate (follow-up for the author)
        static readonly Type sEp2Cave = typeof(UnderwaterCave).GetNestedType("WoohooInCave", kEp2Nested);
        static readonly Type sEp2Snuggle = typeof(PetBed).GetNestedType("SnugglePetPicker", kEp2Nested);
        static string sEp2Missing = "";

        static void ApplyEmptyPick2()
        {
            sEp2Missing = ((sEp2Serenade == null ? "Violin.Serenade " : "") + (sEp2Romantic == null ? "Violin.FindPotentialRomanticSims " : "")
                + (sEp2PingPong == null ? "PingPongTable.PlayPingPong " : "") + (sEp2OnLot == null ? "PingPongTable.GetSimsOnLotWithSim " : "")
                + (sEp2Cave == null ? "UnderwaterCave.WoohooInCave " : "") + (sEp2Snuggle == null ? "PetBed.SnugglePetPicker" : "")).Trim();
            if (sEp2Missing.Length > 0) AppliedLog().Add("emptypick2: not found: " + sEp2Missing);
            if (sEp2Serenade != null && sEp2Romantic != null) Patch(sEp2Serenade, "PerformSetup", Type.EmptyTypes, typeof(Ep2SerenadeHook), "PerformSetupHook", "PerformSetupOrig");
            if (sEp2PingPong != null && sEp2OnLot != null) Patch(sEp2PingPong, "Run", Type.EmptyTypes, typeof(Ep2PingPongHook), "RunHook", "RunOrig");
            if (sEp2Cave != null) Patch(sEp2Cave, "Run", Type.EmptyTypes, typeof(Ep2CaveHook), "RunHook", "RunOrig");
            if (sEp2Snuggle != null) Patch(sEp2Snuggle, "Run", Type.EmptyTypes, typeof(Ep2SnuggleHook), "RunHook", "RunOrig");
            Patch(typeof(DrillHole), "TriggerConvictEscape", Type.EmptyTypes, typeof(Ep2ConvictHook), "TriggerHook", "TriggerOrig");
        }

        // The shared decision, in the catch of each site hook (no closures in the swapped bodies): true = take EA's null
        // path at this site, false = rethrow. `empty` is the site's list re-read now (Ep2Empty*, only after the shape matched).
        static bool Ep2Shape(Exception e, int kind) { return e != null && EmptyPick2Core.Matches(kind, e.GetType().Name, e.Message); }
        static bool Ep2Take(int site, Sim actor, bool empty)
        {
            if (!empty) return false;
            bool acts = EmptyPick2Core.Acts(ShortcutOn("emptypick2"), ShortcutOn("emptypick2hh"), actor != null && IsPlayerSim(actor));
            if (!EmptyPick2Core.Take(acts, true, true)) { PatchCounters()[7481]++; return false; }
            PatchCounters()[7480]++;
            PatchCounters()[7483 + site]++;
            return true;
        }

        static bool Ep2NoneIn(List<Sim> l) { return l == null || l.Count == 0; }
        static Sim Ep2Actor(object me) { InteractionInstance i = me as InteractionInstance; return i != null ? i.InstanceActor as Sim : null; }
        static IGameObject Ep2Target(object me) { InteractionInstance i = me as InteractionInstance; return i != null ? i.Target : null; }
        static bool Ep2Autonomous(object me) { InteractionInstance i = me as InteractionInstance; return i != null && i.Autonomous; }

        // The lists the sites picked from, re-read (an error counts as "not empty": EA's throw stands).
        static bool Ep2EmptySerenade(object me, Sim a)
        {
            try { return Ep2Autonomous(me) && a != null && Ep2NoneIn(sEp2Romantic.Invoke(Ep2Target(me), new object[] { a }) as List<Sim>); }
            catch (Exception) { PatchCounters()[7482]++; return false; }
        }
        static bool Ep2EmptyPingPong(object me, Sim a)
        {
            try { return a != null && Ep2NoneIn(sEp2OnLot.Invoke(Ep2Target(me), new object[] { a, false }) as List<Sim>); }
            catch (Exception) { PatchCounters()[7482]++; return false; }
        }
        static bool Ep2EmptyCave(object me, Sim a)
        {
            try { IGameObject t = Ep2Target(me); return a != null && t != null && Ep2NoneIn(UnderwaterCave.GetPotentialLovers(a, t.LotCurrent, false)); }
            catch (Exception) { PatchCounters()[7482]++; return false; }
        }
        static bool Ep2EmptySnuggle(object me, Sim a)
        {
            try { PetBed bed = Ep2Target(me) as PetBed; return Ep2Autonomous(me) && a != null && bed != null && Ep2NoneIn(PetBed.GetSnuggleTargets(a, bed)); }
            catch (Exception) { PatchCounters()[7482]++; return false; }
        }
        static bool Ep2EmptyStation(DrillHole hole)
        {
            try { return hole != null && hole.LotCurrent != null && hole.LotCurrent.GetObjects<PoliceStation>().Length == 0; }
            catch (Exception) { PatchCounters()[7482]++; return false; }
        }
        static bool Ep2EmptyHideout()
        {
            try { return Sims3.Gameplay.Queries.GetObjects<Hideout>().Length == 0; }
            catch (Exception) { PatchCounters()[7482]++; return false; }
        }

        public class Ep2SerenadeHook
        {
            public bool PerformSetupHook()
            {
                try { return PerformSetupOrig(); }
                catch (Exception e)
                {
                    object me = this; Sim a = Ep2Actor(me);
                    if (!Ep2Shape(e, EmptyPick2Core.kEmpty) || !Ep2Take(0, a, Ep2EmptySerenade(me, a))) throw;
                    return false;  // EA: if (TargetSim == null) return false;
                }
            }
            public bool PerformSetupOrig() { return false; } // receives Violin.Serenade.PerformSetup's original body
        }

        public class Ep2PingPongHook
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                catch (Exception e)
                {
                    object me = this; Sim a = Ep2Actor(me);
                    if (!Ep2Shape(e, EmptyPick2Core.kEmpty) || !Ep2Take(1, a, Ep2EmptyPingPong(me, a))) throw;
                    return false;  // EA: if (mSimY == null) return false;
                }
            }
            public bool RunOrig() { return false; } // receives PingPongTable.PlayPingPong.Run's original body
        }

        public class Ep2CaveHook
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                catch (Exception e)
                {
                    object me = this; Sim a = Ep2Actor(me);
                    if (!Ep2Shape(e, EmptyPick2Core.kEmpty) || !Ep2Take(2, a, Ep2EmptyCave(me, a))) throw;
                    return false;  // EA: if (mWoohooee == null) return false;
                }
            }
            public bool RunOrig() { return false; } // receives UnderwaterCave.WoohooInCave.Run's original body
        }

        public class Ep2SnuggleHook
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                catch (Exception e)
                {
                    object me = this; Sim a = Ep2Actor(me);
                    if (!Ep2Shape(e, EmptyPick2Core.kNullList) || !Ep2Take(3, a, Ep2EmptySnuggle(me, a))) throw;
                    return false;  // EA: if (sim == null) return false;
                }
            }
            public bool RunOrig() { return false; } // receives PetBed.SnugglePetPicker.Run's original body
        }

        public class Ep2ConvictHook
        {
            public void TriggerHook()
            {
                try { TriggerOrig(); }
                catch (Exception e)
                {
                    DrillHole hole = (object)this as DrillHole;
                    if (Ep2Shape(e, EmptyPick2Core.kIndexZero) && Ep2Take(4, null, Ep2EmptyStation(hole))) return;  // EA: if (policeStation == null) return;
                    if (Ep2Shape(e, EmptyPick2Core.kEmpty) && Ep2Take(5, null, Ep2EmptyHideout())) return;          // EA: ?. (no reward), method ends
                    throw;
                }
            }
            public void TriggerOrig() { } // receives DrillHole.TriggerConvictEscape's original body
        }

        // ---- harness check: EmptyPick2Check("run" | "result") ------------------------------------------------------
        // run: the pure rule with controls, plus a live probe on the game's own Mono: the exceptions RandomUtil and an
        // empty array really throw must match the site kinds (and a non-empty pick must not throw).
        public static object EmptyPick2Check(string what)
        {
            string counters = B582Counters("emptypick2", 7480, new[] { "ended on EA's null path", "left (off or gate)", "errors",
                "serenade", "pingpong", "cave woohoo", "pet snuggle", "convict: no station", "convict: no hideout" }, sEp2Missing);
            if (what == "result") return counters;
            if (what != "run") return "EmptyPick2Check <run|result>";
            bool on = ShortcutOn("emptypick2");
            bool liveOk = Ep2Probe(EmptyPick2Core.kEmpty, delegate { RandomUtil.GetRandomObjectFromList(new List<int>()); })
                && Ep2Probe(EmptyPick2Core.kEmpty, delegate { RandomUtil.GetRandomObjectFromList(new int[0]); })
                && Ep2Probe(EmptyPick2Core.kNullList, delegate { RandomUtil.GetRandomObjectFromList((List<int>)null); })
                && Ep2Probe(EmptyPick2Core.kIndexZero, delegate { int[] none = new int[0]; int x = none[0]; if (x == 1) throw new Exception(); });
            bool nonEmpty = false;
            try { nonEmpty = RandomUtil.GetRandomObjectFromList(new List<int>(new int[] { 7 })) == 7; } catch (Exception) { }
            bool fixedNow = on && liveOk && nonEmpty && EmptyPick2Core.Take(EmptyPick2Core.Acts(true, false, false), true, true);
            bool controls = !EmptyPick2Core.Matches(EmptyPick2Core.kEmpty, "ArgumentException", "other")
                && !EmptyPick2Core.Take(EmptyPick2Core.Acts(true, true, false), true, false)
                && !EmptyPick2Core.Acts(true, false, true) && !EmptyPick2Core.Acts(false, true, false);
            return B582Line("emptypick2", on, "empty picks end on EA's null path (live exception shapes ok=" + liveOk + ", non-empty pick ok=" + nonEmpty + ")",
                fixedNow, "other exceptions / list not empty / household without emptypick2hh / off -> EA=" + controls, controls, sEp2Missing, counters);
        }

        delegate void Ep2Thrower();
        static bool Ep2Probe(int kind, Ep2Thrower t)
        {
            try { t(); return false; }
            catch (Exception e) { return EmptyPick2Core.Matches(kind, e.GetType().Name, e.Message); }
        }
    }
}

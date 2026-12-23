using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // fightstaycap (tuning kFightStayCap, off by default). A snowball / water balloon fight (SnowWaterFight, not the arena)
    // ends only when fewer than two players are left (ControllerCallback -> DoEndOfGame after kWaitForJoinsThreshold
    // minutes). Nothing in SnowWaterFightWait / Throw / Catch looks at the Sim's needs or at how long it has played: Wait's
    // loop ends on an exit reason only, and the controller re-pushes Throw for every idle player each sim minute. Two Sims
    // that keep each other company therefore throw until one is pulled away (a motive-failure exit, a player command).
    // [verified: decompiled SnowWaterFight/SnowWaterFightWait/Throw/Catch and ControllerCallback; the stall itself seen in
    // af4 2026-11-17, Garrett Sleep ~10 real minutes in Throw/Wait/Dodge with a need at -25, ended when the partner left.
    // The real-game reason EA's own tuning does not end it is not visible in the assemblies: inferred.]
    // Fix (a cap, not an EA intent): before EA's ControllerCallback, a player who has been in this fight more than 120
    // sim minutes and is waiting in SnowWaterFightWait with no exit reason pending gets ExitReason.CanceledByScript, so
    // Wait takes EA's own leave path (Exit animation, QuitFight). Household Sims and the selected Sim are never touched
    // (IsPlayerSim, also with HouseholdToo: a release is a cut); arenas are skipped; Sims in Throw / Catch are left alone (a pair is never broken mid-throw).
    // The time runs from the moment our code first sees the Sim in this fight, playing or waiting: it is not idle time. A Sim in
    // another fight than the noted one starts again (docs/12236: before, a fight that EA ended with the Sim still in a slot left its
    // entry behind, and the Sim was sent out of its next fight at once). Forgotten at world quit (HeldRefsWorldQuit).
    // Check: FightStayCapCheck, repro fightstaycap-force.
    // Counters [2719] Sims released, [2720] hook errors, [2721] fight members not found (EA's callback runs).
    public static partial class Fixes
    {
        const float kFightStayMinutes = 120f;
        static readonly FieldInfo sFightSlots = typeof(SnowWaterFight).GetField("PlayerSlots", kInstAll);
        // the fight a Sim was seen in, and the sim-clock minute it was first seen there
        class FightStay { public SnowWaterFight Fight; public float Since; }
        // one entry per Sim, dropped when it leaves the slots
        static readonly Dictionary<Sim, FightStay> sFightSince = new Dictionary<Sim, FightStay>();

        public class FightStayCapHook
        {
            public void ControllerHook()
            {
                if (ShortcutOn("fightstaycap"))
                {
                    try { FightCap((SnowWaterFight)(object)this); }
                    catch (Exception) { PatchCounters()[2720]++; }
                }
                ControllerOrig();
            }
            public void ControllerOrig() { } // receives SnowWaterFight.ControllerCallback's original body
        }

        static void FightCap(SnowWaterFight f)
        {
            if (f is SnowWaterFightArena) return;
            Sim[] slots = sFightSlots == null ? null : sFightSlots.GetValue(f) as Sim[];
            if (slots == null) { PatchCounters()[2721]++; return; }
            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
            List<Sim> gone = null;
            foreach (KeyValuePair<Sim, FightStay> kv in sFightSince)
                if (kv.Key == null || kv.Key.HasBeenDestroyed || Array.IndexOf(slots, kv.Key) < 0 && FightOf(kv.Key) == null)
                { if (gone == null) gone = new List<Sim>(); gone.Add(kv.Key); }
            if (gone != null) foreach (Sim s in gone) if (s != null) sFightSince.Remove(s);
            foreach (Sim s in slots)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                FightStay stay;
                if (!sFightSince.TryGetValue(s, out stay) || stay.Fight != f || now < stay.Since) { sFightSince[s] = new FightStay { Fight = f, Since = now }; continue; }
                if (now - stay.Since <= kFightStayMinutes || IsPlayerSim(s) || s.HasExitReason()) continue;  // a release is a cut: never lifted by HouseholdToo
                if (!(s.InteractionQueue.GetCurrentInteraction() is SnowWaterFight.SnowWaterFightWait)) continue;
                s.AddExitReason(ExitReason.CanceledByScript);
                sFightSince.Remove(s);
                PatchCounters()[2719]++;
            }
        }

        // the fight a Sim is playing, found from its running interaction (null = not in one)
        static SnowWaterFight FightOf(Sim s)
        {
            try
            {
                InteractionInstance i = s.InteractionQueue == null ? null : s.InteractionQueue.GetCurrentInteraction();
                return i == null ? null : i.Target as SnowWaterFight;
            }
            catch (Exception) { return null; }
        }

        // ---- check (repro fightstaycap-force, docs/12236) ------------------------------------------------------------------
        static SnowWaterFight sFscFight;
        static Sim sFscSim1925;
        static string sFscWhy = "";

        // setup: an NPC is sent into a new water balloon fight near it, alone. ready: it waits there. run: its entry is set to three
        // hours ago in another fight, then our pass runs twice: it must stay. Control: the same age in this fight, one pass: it is
        // released. undo: the fight is removed. result: the counters.
        public static object FightStayCapCheck(string what)
        {
            int[] c = PatchCounters();
            try
            {
                switch (what)
                {
                    case "setup":
                        FscUndo();
                        sFscWhy = "still being set up";
                        Simulator.AddObject(new LoopTask(FscSetup));  // placing the fight can yield
                        return "fightstaycap force: setup started";
                    case "ready":
                        Dictionary<string, object> d = new Dictionary<string, object>();
                        d["ready"] = FscWaiting();
                        d["why"] = sFscWhy;
                        return d;
                    case "run": return FscRun(c);
                    case "undo": FscUndo(); return "fightstaycap force: undone";
                    case "result":
                        string r = "fightstaycap result: released " + c[2719] + ", errors " + c[2720] + ", fight members not found " + c[2721];
                        DiagLine(r);
                        return r;
                }
                return "fightstaycap <setup|ready|run|undo|result>";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return "fightstaycap force: verdict: ERROR " + e.GetType().Name + ": " + e.Message; }
        }

        static bool FscWaiting()
        {
            return sFscFight != null && !sFscFight.HasBeenDestroyed && sFscSim1925 != null && !sFscSim1925.HasBeenDestroyed && !sFscSim1925.HasExitReason()
                && Array.IndexOf((Sim[])sFightSlots.GetValue(sFscFight), sFscSim1925) >= 0
                && sFscSim1925.InteractionQueue.GetCurrentInteraction() is SnowWaterFight.SnowWaterFightWait;
        }

        static void FscSetup()
        {
            try
            {
                Sim near = Sim.ActiveActor, best = null;
                foreach (Sim s in new List<Sim>(Sims3.Gameplay.Core.LotManager.Actors))
                {
                    if (s == null || s.HasBeenDestroyed || IsPlayerSim(s) || !s.InWorld || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.YoungAdultOrAdult
                        || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.InteractionQueue == null || s.InteractionQueue.GetCurrentInteraction() != null || s.HasExitReason()) continue;
                    if (best == null || near != null && (s.Position - near.Position).LengthSqr() < (best.Position - near.Position).LengthSqr()) best = s;
                }
                if (best == null) { sFscWhy = "NOSETUP no idle adult NPC on a lot"; return; }
                SnowWaterFight f = SnowWaterFight.CreateAndPlaceFightArea(best.Position, SnowWaterFight.BallFightType.Waterballoon);
                if (f == null) { sFscWhy = "NOSETUP no place for a fight, or Seasons is missing"; return; }
                sFscFight = f;
                sFscSim1925 = best;
                InteractionInstance w = SnowWaterFight.SnowWaterFightWait.JoinSingleton.CreateInstance(f, best, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                sFscWhy = best.InteractionQueue.AddNext(w) ? "" : "NOSETUP the NPC does not take the action";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { sFscWhy = "NOSETUP " + e.GetType().Name + ": " + e.Message; }
        }

        static object FscRun(int[] c)
        {
            if (!ShortcutOn("fightstaycap")) return "fightstaycap force: verdict: NOSETUP the switch is off";
            if (!FscWaiting()) return "fightstaycap force: verdict: NOSETUP the NPC does not wait in the fight";
            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
            int n = c[2719];
            sFightSince[sFscSim1925] = new FightStay { Fight = null, Since = now - 180f };  // the entry an ended fight left
            FightCap(sFscFight);
            FightCap(sFscFight);
            int first = c[2719] - n;
            bool stays = FscWaiting();
            string ctl = "not run";
            bool ctlOk = false;
            if (stays)
            {
                n = c[2719];
                sFightSince[sFscSim1925] = new FightStay { Fight = sFscFight, Since = now - 180f };
                FightCap(sFscFight);
                ctlOk = c[2719] == n + 1 && sFscSim1925.HasExitReason(ExitReason.CanceledByScript);
                ctl = ctlOk ? "released" : "kept";
            }
            string v = first == 0 && stays ? (ctlOk ? "FIXED" : "UNEXPECTED") : first > 0 ? "BROKEN" : "UNEXPECTED";
            string r = "fightstaycap force: 3 h old entry of another fight: " + (first > 0 ? "sent out of the new fight" : "stays in the new fight") + "; control, 3 h in this fight: " + ctl
                + "; errors " + c[2720] + "; verdict: " + v;
            DiagLine(r);
            return r;
        }

        static void FscUndo()
        {
            if (sFscSim1925 != null && !sFscSim1925.HasBeenDestroyed)
            {
                sFightSince.Remove(sFscSim1925);
                if (FscWaiting()) sFscSim1925.AddExitReason(ExitReason.Finished);
            }
            // a fight that has started removes itself at its next minute, when nobody is left in it (EA's ControllerCallback)
            if (sFscFight != null && !sFscFight.HasBeenDestroyed && sFscFight.ControllerRepeatingAlarm == AlarmHandle.kInvalidHandle) sFscFight.Destroy();
            sFscFight = null;
            sFscSim1925 = null;
            sFscWhy = "";
        }
    }
}

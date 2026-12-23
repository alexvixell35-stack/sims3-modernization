using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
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
        static string sFscWhy = "", sFscTried = "", sFscResult;
        static int sFscRunNo;  // the task of an older setup ends itself
        const int kFscTries = 6;       // NPCs asked, one after the other
        const float kFscWaitMin = 15f;  // sim-minutes for each of them to get into the fight

        // setup: an NPC is put beside a new water balloon fight and sent into it, alone. EA ends a fight with one player at the
        // fight's next sim-minute, so a task looks every tick and runs the check in the tick in which the NPC waits there: its entry
        // is set to three hours ago in another fight, then our pass runs twice: it must stay. Control: the same age in this fight,
        // one pass: it is released. ready: the check has run; "why" says what the NPC does instead. run: the check's line.
        // undo: the fight is removed. result: the counters.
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
                        int no = ++sFscRunNo;
                        Simulator.AddObject(new LoopTask(delegate { FscSetup(no); }));  // placing the fight can yield
                        return "fightstaycap force: setup started";
                    case "ready":
                        Dictionary<string, object> d = new Dictionary<string, object>();
                        d["ready"] = sFscResult != null;
                        d["why"] = sFscResult != null ? "" : sFscWhy + sFscTried;
                        return d;
                    case "run": return sFscResult ?? "fightstaycap force: verdict: NOSETUP " + sFscWhy + sFscTried;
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

        // What the asked NPC does instead of waiting in the fight.
        static string FscDoes(Sim s)
        {
            if (s.HasBeenDestroyed) return "the NPC is gone";
            InteractionInstance now = s.InteractionQueue.GetCurrentInteraction();
            return "NPC does " + (now == null ? "nothing" : now.GetType().Name) + ", " + (sFscFight.HasBeenDestroyed ? "the fight is gone" : (s.Position - sFscFight.Position).Length().ToString("0.0") + " m from the fight, in a slot "
                + (Array.IndexOf((Sim[])sFightSlots.GetValue(sFscFight), s) >= 0)) + ", walking " + s.IsRouting + ", exit reason " + s.ExitReason;
        }

        static void FscSetup(int no)
        {
            try
            {
                Sim near = Sim.ActiveActor;
                List<Sim> all = new List<Sim>();
                foreach (Sim s in new List<Sim>(Sims3.Gameplay.Core.LotManager.Actors))
                {
                    if (s == null || s.HasBeenDestroyed || IsPlayerSim(s) || !s.InWorld || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.YoungAdultOrAdult || s.SimDescription.IsPregnant
                        || s.Service != null || s.SimDescription.AssignedRole != null || s.IsSleeping || s.Parent != null || s.Posture != s.Standing || s.IsRouting
                        || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.InteractionQueue == null || s.InteractionQueue.GetCurrentInteraction() != null || s.HasExitReason()) continue;
                    all.Add(s);
                }
                if (near != null) { Vector3 at = near.Position; all.Sort(delegate(Sim x, Sim y) { return (x.Position - at).LengthSqr().CompareTo((y.Position - at).LengthSqr()); }); }
                if (all.Count == 0) { sFscWhy = "NOSETUP no idle adult NPC on a lot"; return; }
                for (int n = 0; n < all.Count && n < kFscTries && no == sFscRunNo; n++) if (FscAsk(all[n], no)) return;
                if (no == sFscRunNo) sFscWhy = "NOSETUP no NPC left to ask";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { sFscWhy = "NOSETUP " + e.GetType().Name + ": " + e.Message; }
        }

        // One NPC, one new fight. He is put beside it, so that no locked door and no lift lies between: the walk to it is not what
        // is tested. true: the check has run.
        static bool FscAsk(Sim s, int no)
        {
            if (s == null || s.HasBeenDestroyed || !s.InWorld || s.InteractionQueue.GetCurrentInteraction() != null || s.HasExitReason()) return false;
            FscFightAway();
            sFscFight = SnowWaterFight.CreateAndPlaceFightArea(s.Position, SnowWaterFight.BallFightType.Waterballoon);
            if (sFscFight == null) { sFscTried += "; before: no place for a fight, or Seasons is missing"; return false; }
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(sFscFight.Position), out pos, out fwd)) { sFscTried += "; before: no spot beside the fight"; return false; }
            s.SetPosition(pos);
            InteractionInstance w = SnowWaterFight.SnowWaterFightWait.JoinSingleton.CreateInstance(sFscFight, s, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            if (!s.InteractionQueue.AddNext(w)) { sFscTried += "; before: the NPC does not take the action"; return false; }
            sFscSim1925 = s;
            float asked = SimClock.ElapsedTime(TimeUnit.Minutes);
            while (no == sFscRunNo && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(w) && SimClock.ElapsedTime(TimeUnit.Minutes) - asked < kFscWaitMin)
            {
                if (FscWaiting()) { sFscResult = FscRun(PatchCounters()); return true; }
                sFscWhy = FscDoes(s);
                Simulator.Sleep(0u);
            }
            if (no != sFscRunNo) return true;
            sFscTried += "; before: " + sFscWhy;
            DiagLine("fightstaycap force: " + sFscWhy);
            return false;
        }

        // a fight that has started removes itself at its next minute, when nobody is left in it (EA's ControllerCallback)
        static void FscFightAway()
        {
            if (sFscFight != null && !sFscFight.HasBeenDestroyed && sFscFight.ControllerRepeatingAlarm == AlarmHandle.kInvalidHandle) sFscFight.Destroy();
            sFscFight = null;
        }

        static string FscRun(int[] c)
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
            FscFightAway();
            sFscRunNo++;
            sFscResult = null;
            sFscSim1925 = null;
            sFscWhy = sFscTried = "";
        }
    }
}

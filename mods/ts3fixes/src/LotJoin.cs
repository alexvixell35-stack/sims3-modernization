using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // Watching and joining on lots (docs/12393). Both ON by default, no tuning value changes. [verified, decompiled].
    //   watchjoin   [119391-119393] EA scores every order on an object in use at a fifth (GameObject.GetInUseAutonomyMultiplier), except on
    //               TV, stereo, chess and about ten more, where its rule for doing things together counts (1.2, or 0.1 with somebody
    //               disliked there). The orders below only exist while others play or sit there and get that rule too.
    //   venueorphan [119394-119396] VenueFlowUtility.OnClose runs again every half hour while a bachelor party keeps the venue open and
    //               starts one more "please leave" alarm each time; OnOpen stops only the last one. The one before is stopped first.
    // Counters: would (switch off) / fixed / errors.
    // The score is corrected one level above the multiplier, per order: EA multiplies by it last, so score * rule / fifth is exactly EA's
    // own sum with the other number, orders that would only wait for the object keep the fifth, and facilityplan / nextplan (hooks on
    // GetInUseAutonomyMultiplier) stay in the chain. EA has already asked the order's own test (InteractionObjectPair.TestAndCalculateScore),
    // so a full or finished game never gets here. The background scorer (AutShadow) runs the same swapped body: reads only, no state.
    public static partial class Fixes
    {
        const int kLjnJoin = 119391, kLjnVenue = 119394;
        const int kLjnWatch = 1, kLjnGame = 2, kLjnTub = 3;
        const string kLjnO = "Sims3.Gameplay.Objects.", kLjnH = kLjnO + "HobbiesSkills.", kLjnE = kLjnO + "Entertainment.", kLjnM = kLjnO + "Miscellaneous.", kLjnS = "Sims3.Store.Objects.";
        static readonly string[] kLjnWatches =
        {
            kLjnH + "PoolTable+WatchPool", kLjnH + "PoolTable+WatchPoolPerformForTips", kLjnE + "KaraokeMachine+WatchKaraokeMachine", kLjnE + "KaraokeMachine+DanceKaraokeMachine",
            kLjnH + "BowlingLane+WatchBowling", "Sims3.Gameplay.Actors.Sim+GenericWatch" /* only the ping pong table offers it */, kLjnH + "Dartboard+Watch", kLjnH + "HorseshoeCourt+Watch",
            kLjnO + "Electronics.SkeeBall+WatchSkeeBall", kLjnM + "BubbleBar+Watch", kLjnH + "SoccerGoal+Watch", kLjnO + "PerformanceObjects.DJTurntable+WatchDJForTips",
            kLjnE + "ElectroDanceSphere+Watch", kLjnE + "MechanicalBull+WatchBull", kLjnO + "FoodObjects.JuiceKeg+Watch", kLjnH + "ArcadeMachineBase+WatchArcadeMachine",
            kLjnH + "Piano+Watch", kLjnH + "Drums+Watch", kLjnH + "Guitar+Watch", kLjnH + "BassGuitar+Watch", kLjnH + "LaserHarp+Watch", kLjnH + "SnakeCharmingBasket+Watch",
            kLjnM + "FirewalkPit+Watch", kLjnO + "Environment.HalfPipe+Watch", kLjnH + "WhackASupernatural+Watch", kLjnH + "DrivingRangeGolfTee+WatchGolfer", kLjnH + "BoardBreaker+Watch",
            kLjnH + "GraffitiSurface+WatchStreetArt", kLjnO + "Academic.Whiteboard+WatchPresentation",
            kLjnS + "PokerTable+WatchTable", kLjnS + "BlackjackTable+WatchTable", kLjnS + "RouletteTable+WatchTable", kLjnS + "SlotMachine+WatchMachine",
            kLjnS + "DanceFloorStore+Watch", kLjnS + "Violin+WatchViolin", kLjnS + "SurfArea+WatchSurfer",
        };
        static readonly string[] kLjnGames =
        {
            kLjnH + "PoolTable+JoinPoolGame", kLjnH + "BowlingLane+AskToJoinBowlingGame", kLjnH + "Dartboard+Join", kLjnH + "HorseshoeCourt+Join", kLjnH + "HopscotchCourt+Join", kLjnM + "BubbleBar+BlowBubbles",
        };
        static readonly string[] kLjnTubs = { kLjnO + "Plumbing.HotTubBase+GetIn" };  // not its SkinnyDipDefinition

        static Dictionary<Type, int> sLjnOrders = new Dictionary<Type, int>();  // replaced as a whole, never changed: read by the background scorer
        static string sLjnMissing = "";
        static readonly FieldInfo sLjnRemind = typeof(VenueFlowUtility).GetField("mRemindVenueGuestsToLeave", BindingFlags.Instance | BindingFlags.NonPublic),
            sLjnTimers = typeof(AlarmManager).GetField("mTimers", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyLotJoin()
        {
            LjnFind();
            AutonomyT.GetJoiningInAutonomyMultiplier(null, new List<Sim>());  // prepared here, not first on the background scorer
            Patch(typeof(AutonomyT), "CalculateScoreForObjectInteraction", new Type[] { typeof(InteractionObjectPair), typeof(ScoreDebugInfo).MakeByRefType() }, typeof(LjnScoreHook), "ScoreHook", "ScoreOrig");
            if (sLjnRemind == null || sLjnTimers == null) AppliedLog().Add("venueorphan: VenueFlowUtility.mRemindVenueGuestsToLeave or AlarmManager.mTimers was not found, not patched");
            else Patch(typeof(VenueFlowUtility), "OnClose", Type.EmptyTypes, typeof(LjnCloseHook), "CloseHook", "CloseOrig");
            World.OnWorldLoadFinishedEventHandler -= LjnWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += LjnWorldLoaded;
        }

        // The store objects' assembly may come after ours.
        static void LjnWorldLoaded(object sender, EventArgs e) { if (sLjnMissing.Length > 0) LjnFind(); }

        static void LjnFind()
        {
            Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
            Dictionary<Type, int> d = new Dictionary<Type, int>();
            string missing = LjnAdd(d, all, kLjnWatches, kLjnWatch) + LjnAdd(d, all, kLjnGames, kLjnGame) + LjnAdd(d, all, kLjnTubs, kLjnTub);
            sLjnMissing = missing;
            sLjnOrders = d;
        }

        static string LjnAdd(Dictionary<Type, int> d, Assembly[] all, string[] names, int kind)
        {
            string missing = "";
            foreach (string n in names)
            {
                Type t = null;
                for (int i = 0; i < all.Length && t == null; i++) t = all[i].GetType(n + "+Definition", false);
                if (t == null) missing += " " + n; else d[t] = kind;
            }
            return missing;
        }

        // Pure: the corrected score.
        internal static float LjnSum(float score, float fifth, float rule) { return fifth > 0f ? score / fifth * rule : score; }

        // A played Sim's game or tub: others wait until they are asked. Two bathers in love want to be alone.
        static bool LjnPrivate(int kind, Sim actor, List<Sim> users)
        {
            if (kind == kLjnWatch) return false;
            if (!IsPlayerSim(actor))
                for (int i = 0; i < users.Count; i++) if (IsPlayerSim(users[i])) return true;
            if (kind == kLjnTub)
                for (int i = 0; i < users.Count; i++)
                    for (int k = i + 1; k < users.Count; k++)
                    {
                        Relationship r = users[i] == null || users[k] == null ? null : Relationship.Get(users[i], users[k], false);
                        if (r != null && r.AreRomantic()) return true;
                    }
            return false;
        }

        static float LjnScore(Sim actor, InteractionObjectPair iop, float score)
        {
            try
            {
                if (!(score > 0f) || actor == null) return score;
                GameObject o = iop.Target as GameObject;
                List<Sim> users = o == null ? null : o.ActorsUsingMe;
                int kind;
                if (users == null || users.Count == 0 || !sLjnOrders.TryGetValue(iop.InteractionDefinition.GetType(), out kind)) return score;
                if (users.Contains(actor) || LjnPrivate(kind, actor, users)) return score;
                bool on = ShortcutOn("watchjoin");
                PatchCounters()[on ? kLjnJoin + 1 : kLjnJoin]++;
                return on ? LjnSum(score, GameObject.kAutonomyMultiplierForObjectSelectionWhenInUse, AutonomyT.GetJoiningInAutonomyMultiplier(actor, users)) : score;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLjnJoin + 2]++; return score; }
        }

        public class LjnScoreHook
        {
            public float ScoreHook(InteractionObjectPair iop, out ScoreDebugInfo tradeoffScore)
            {
                float s = ScoreOrig(iop, out tradeoffScore);
                return LjnScore(((AutonomyT)(object)this).Actor, iop, s);
            }
            public float ScoreOrig(InteractionObjectPair iop, out ScoreDebugInfo tradeoffScore) { tradeoffScore = null; return 0f; } // receives Autonomy.CalculateScoreForObjectInteraction's body
        }

        // ---- venueorphan -------------------------------------------------------------------------------------------------

        static void LjnStopReminder(VenueFlowUtility v)
        {
            try
            {
                AlarmHandle h = (AlarmHandle)sLjnRemind.GetValue(v);
                System.Collections.IDictionary t = sLjnTimers.GetValue(AlarmManager.Global) as System.Collections.IDictionary;
                if (t == null || !t.Contains(h)) return;  // none, or already stopped
                bool on = ShortcutOn("venueorphan");
                PatchCounters()[on ? kLjnVenue + 1 : kLjnVenue]++;
                if (!on) return;
                AlarmManager.Global.RemoveAlarm(h);
                sLjnRemind.SetValue(v, AlarmHandle.kInvalidHandle);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLjnVenue + 2]++; }
        }

        public class LjnCloseHook
        {
            public void CloseHook()
            {
                LjnStopReminder((VenueFlowUtility)(object)this);
                CloseOrig();
            }
            public void CloseOrig() { } // receives VenueFlowUtility.OnClose's body
        }

        // ---- checks ------------------------------------------------------------------------------------------------------

        public static object WatchjoinCheck(string what) { return LjnCheck("watchjoin", what, kLjnJoin, typeof(LjnScoreHook)); }
        public static object VenueorphanCheck(string what) { return LjnCheck("venueorphan", what, kLjnVenue, typeof(LjnCloseHook)); }

        static object LjnCheck(string sw, string what, int w, Type hook)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            if (what != "result")
            {
                bool ok = EpSwapCount(hook) == 1 && (w == kLjnVenue || LjnSum(2f, 0.2f, 1.2f) > 11.99f && sLjnOrders.Count > 0);
                return sw + " check " + on + ": rows " + ok + (w == kLjnVenue ? "" : "; orders " + sLjnOrders.Count + " of " + (kLjnWatches.Length + kLjnGames.Length + kLjnTubs.Length) + ", not found:" + (sLjnMissing.Length == 0 ? " none" : sLjnMissing))
                    + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
            }
            DiagLine(line);
            return line;
        }
    }
}

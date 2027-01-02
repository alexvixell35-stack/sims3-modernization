using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of LegPause.cs (docs/12766), with the horse and the words of GallopTurnChecks.cs. EA's own calls, CreateRoamingPath as in the gallop order and
    // CreateGoForARidePath as in the ride order, are made for her until each has given a way of at least three legs. The stretches are measured where every plan of a Sim
    // ends (RouteFailLog), in the same way in both arms: a new stretch begins when a tick passed or the fix let one pass. Gallop and ride are judged apart: each has to be
    // too long in the off arm and to pause by itself in the on arm. Both are asked with EA's own lengths first. Stand-ins, printed when used: a longer gallop, and shorter
    // and more legs for a place where EA's do not fit. She does not walk.
    public static partial class Fixes
    {
        static int sLpzPlans, sLpzBad, sLpzSpan, sLpzSlow, sLpzStops;
        static int sLpzWaits, sLpzSeenWaits, sLpzPaused;  // pauses of the fix for the watched horse / seen at the last plan / pauses with another plan after them
        static uint sLpzFirst, sLpzLast;
        static long sLpzTick;

        public static object LegPauseCheck(string what) { return GtnCheck("legpause", what, kLpz); }

        static void LpzBegin(Sim s)
        {
            sLpzPlans = sLpzBad = sLpzSpan = sLpzSlow = sLpzStops = sLpzWaits = sLpzSeenWaits = sLpzPaused = 0;
            sGtnWatched = 0;
            sGtnFirstOk = false;
            sGtnWatch = s;
        }

        // GtnPlan: a plan of the watched horse has ended. The first plan of a stretch is not in its span.
        static void LpzSeen(bool ok)
        {
            uint now = SrcNowUs();
            long tick = Simulator.TicksElapsed();
            if (!ok) sLpzBad++;
            bool paused = sLpzWaits != sLpzSeenWaits;
            if (sLpzPlans++ == 0 || tick != sLpzTick || paused)
            {
                if (sLpzPlans > 1) sLpzStops++;
                if (paused) sLpzPaused++;
                sLpzFirst = now;
            }
            else
            {
                sLpzSlow = Math.Max(sLpzSlow, unchecked((int)(now - sLpzLast)));
                sLpzSpan = Math.Max(sLpzSpan, unchecked((int)(now - sLpzFirst)));
            }
            sLpzLast = now;
            sLpzTick = tick;
            sLpzSeenWaits = sLpzWaits;
        }

        // More legs in one go than 10 ms and the one that was being planned then.
        static bool LpzTooLong() { return sLpzSpan > (int)kLpzLong + sLpzSlow; }

        static GameObject.RunAroundPathLengthTuning LpzTuning(float total, float min, float max, float cone)
        {
            GameObject.RunAroundPathLengthTuning t = new GameObject.RunAroundPathLengthTuning();
            t.fTotalLengthTarget = total;
            t.fSubPathLengthMin = min;
            t.fSubPathLengthMax = max;
            t.fSubPathDirectionChangeConeAngleDegrees = cone;
            return t;
        }

        static Route LpzAsk(Sim s, bool ride, GameObject.RunAroundPathLengthTuning t)
        {
            LpzBegin(s);
            try
            {
                if (ride) return s.CreateGoForARidePath(s, t, 70368744177664uL, s.PositionOnFloor, Vector3.Invalid, Vector3.Invalid);  // as in GoForRide.Run
                return s.CreateRoamingPath(t, null, 0uL, 0uL, s.PositionOnFloor, Vector3.Invalid, s.ForwardVector, Vector3.Invalid);    // as in GallopAround.Run
            }
            finally { sGtnWatch = null; }
        }

        // Up to eight tries, each in another direction. False = no way of three legs; what was seen last is in say. Smoothing and EA's split of a way that crosses itself
        // come after the last plan, so a gallop without a failed plan has as many legs as plans; a ride keeps one path per leg.
        static bool LpzTry8(Sim s, bool ride, GameObject.RunAroundPathLengthTuning t, out string say)
        {
            say = "";
            Vector3 way = sGtnWay;
            for (int i = 0; i < 8; i++, way = MathHelpers.RotateVectorNinetyDegrees(way, true))
            {
                s.SetPosition(sGtnAt);
                s.SetForward(way);
                Simulator.Sleep(2);
                Route r = LpzAsk(s, ride, t);
                bool found = GtnFound(r);
                int legs = !found ? 0 : ride ? (int)r.GetNumPaths() : sLpzPlans - sLpzBad, metres = found ? (int)r.GetDistanceRemaining() : 0;
                say = "legs " + legs + ", plans " + sLpzPlans + ", failed " + sLpzBad + ", metres " + metres + ", stops between plans " + sLpzStops + ", pauses " + sLpzPaused
                    + ", longest run of plans " + (sLpzSpan / 1000) + " ms, slowest plan " + (sLpzSlow / 1000) + " ms";
                if (legs >= 3 && metres > 0 && (ride || sLpzBad == 0)) return true;
            }
            return false;
        }

        static GameObject.RunAroundPathLengthTuning LpzEa(Type order)
        {
            FieldInfo f = order.GetField("kPathLengthTuning", kStaticAll);
            return f != null ? f.GetValue(null) as GameObject.RunAroundPathLengthTuning : null;
        }

        static string LpzName(int i) { return i == 0 ? "the game's lengths: " : i == 1 ? "a way of 300 m: " : "short legs: "; }

        // The game's lengths, then a longer way with the game's legs, then short legs, until one answers: "long" = planned in one go for too long, "paused" = the fix let a
        // tick pass between two plans, "quick" = neither, with three legs at least, "none" = nowhere three legs.
        static string LpzHalf(Sim s, bool ride, out string say)
        {
            GameObject.RunAroundPathLengthTuning ea = LpzEa(ride ? typeof(Sim.GoForRide) : typeof(Sim.GallopAround));
            string answer = "none", one;
            say = ea == null ? "the game's lengths not found; " : "";
            for (int i = 0; i < 3; i++)
            {
                if (i < 2 && ea == null || i == 1 && ride) continue;  // a ride is 500 m long already
                bool good = LpzTry8(s, ride, i == 0 ? ea : i == 1 ? LpzTuning(300f, ea.fSubPathLengthMin, ea.fSubPathLengthMax, ea.fSubPathDirectionChangeConeAngleDegrees) : LpzTuning(80f, kGtnMin, kGtnMax, 60f), out one);
                say += (i > 0 && say.Length > 0 ? " / " : "") + LpzName(i) + one;
                if (!good) continue;
                if (LpzTooLong()) return "long";
                if (sLpzPaused > 0) return "paused";
                answer = "quick";
            }
            return answer;
        }

        static string LpzVerdict(bool on, string gallop, string ride)
        {
            if (gallop == "none" || ride == "none") return "SETUP, no way of three legs";
            if (on && (gallop == "long" || ride == "long")) return "WRONG";
            string want = on ? "paused" : "long";
            if (gallop == want && ride == want) return on ? "FIXED" : "BROKEN";
            return gallop == want ? "RIDE-QUICK" : ride == want ? "GALLOP-QUICK" : on ? "QUICK" : "NOBUG";
        }

        static string LpzForce(bool on)
        {
            Sim s = GtnHorse();
            if (s == null) return "make first; verdict: SETUP";
            string one, two, gallop = LpzHalf(s, false, out one), ride = LpzHalf(s, true, out two);
            s.SetPosition(sGtnAt);
            int[] c = PatchCounters();
            return "gallopturn " + ShortcutOn("gallopturn") + "; gallop " + gallop + ", " + one + "; ride " + ride + ", " + two + "; longest stretch by the counter "
                + (c[kLpz + 4] / 1000) + " ms; verdict: " + LpzVerdict(on, gallop, ride);
        }
    }
}

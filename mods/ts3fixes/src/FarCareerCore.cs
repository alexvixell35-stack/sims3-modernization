namespace Ts3Fixes
{
    // Pure rules of the far-Sim career step (docs/406 §8.8, switch farcareer). No game types: tools/selftest/farcareer
    // compiles this file alone. FarCareer.cs is the game side.
    //   Detach (L1): a far Sim (FS-16 T4 record: description, no Sim) with a job loses its work-day alarms; this model then
    //   owns its hours, pay, performance and level. Reattach: settle to now, apply the pending level change through EA's
    //   PromoteSim / DemoteSim (the Sim exists by then: docs/349 C-b), re-arm EA's work-day alarms.
    //   Plausible, not exact (memory far-sim-plausible-not-accurate): every scheduled shift is worked (no holidays, sick
    //   days or vacations), pay = EA's FinishWorking formula for a full shift, performance moves by a seeded draw per shift.
    //   A far Sim never loses its job: a demotion stops at level 1 (EA's DemoteSim fires at level 1, Career.cs:4155).
    public static class FarCareerCore
    {
        // Detach refusals; order = test order, so a household / selected / unknown-scope Sim is always counted as player.
        public const int ROk = 0, RPlayer = 1, ROff = 2, RNoCareer = 3, RHasSim = 4, RAtWork = 5, kR = 6;
        public static readonly string[] kRName = { "ok", "player", "off", "noCareer", "hasSim", "atWork" };

        public static int DetachRule(bool playerOrUnknown, bool on, bool career, bool hasSim, bool atWork)
        {
            if (playerOrUnknown) return RPlayer;
            if (!on) return ROff;
            if (!career) return RNoCareer;
            if (hasSim) return RHasSim;
            if (atWork) return RAtWork;
            return ROk;
        }

        // Reattach reasons for a detached record (0 = stays far).
        public const int AStay = 0, AGone = 1, APlayer = 2, ALive = 3, AReleased = 4, AOff = 5, AHanded = 6, kA = 7;
        public static readonly string[] kAName = { "stay", "gone", "player", "live", "released", "off", "handback" };

        // gone: the description or its job is no longer there (death, quit, another job): nothing to re-arm.
        public static int ReattachRule(bool descValid, bool sameJob, bool playerOrUnknown, bool hasSim, bool held, bool on)
        {
            return ReattachRule(descValid, sameJob, playerOrUnknown, hasSim, held, on, false);
        }

        // handed: a Sim.OnCreation already settled the record and ended far ownership (CreationRule); it wins over every
        // later state (the Sim may be gone again by the next pass): never settled twice, never back to far without a detach
        public static int ReattachRule(bool descValid, bool sameJob, bool playerOrUnknown, bool hasSim, bool held, bool on, bool handed)
        {
            if (!descValid || !sameJob) return AGone;
            if (playerOrUnknown) return APlayer;
            if (handed) return AHanded;
            if (hasSim) return ALive;
            if (!held) return AReleased;
            if (!on) return AOff;
            return AStay;
        }

        public sealed class Tune
        {
            public float PerfLo = -6f, PerfHi = 12f;   // per worked shift; mean +3: one promotion in about 33 shifts [inferred plausible]
            public float Max = 100f, Min = -100f;      // Career.cMaxPerformance / cMinPerformance; EA promotes at >= 100 (PromoteIfShould)
            public int MaxDays = 3650;                 // bound of one settle; a longer stretch is cut (Cut = true)
            public HolidayProbe Holiday;               // Seasons holiday on that sim day, read live at every settle (null = none); EA gives a paid day off
            public int HandWaitMax = 30;               // frames a hand-back waits for a fully set-up Sim before it applies anyway (logged)
        }

        // The job as EA reads it now (CurLevel getters): start hour, shift length in hours, pay per hour incl. extras and
        // the salary multiplier, DaysOfTheWeek mask (Sunday = bit 0, EA SimClock.IntToDay), level headroom.
        public struct Job { public float Start, Length, Pay, PtoPay; public int Days, MaxUp, MaxDown; }

        // One far Sim. Hours are absolute sim hours (SimClock ticks / ticks per hour); day d has weekday d % 7.
        public sealed class Rec
        {
            public ulong Id;
            public double FromH;   // shifts starting before this are settled (or started before the detach)
            public float Perf;     // the model's performance, written back into Career.mPerformance after each settle
            public int Pending;    // level change to apply at reattach (+ promotions, - demotions), within [-MaxDown, MaxUp]
            public long Paid;      // simoleons paid by the model in this stretch
            public int Shifts;     // shifts worked in this stretch
            public bool Handed;    // a creation settled it to its hour and ended far ownership (docs/406 §9.7 hand-back)
            public long DuePay;    // hand-back: settled at the creation, paid in the next frame's apply (TakeDue, once)
            public int Wait;       // hand-back: frames waited for a fully set-up Sim
            public bool Late;      // hand-back: applied after HandWaitMax frames without a set-up Sim
        }

        // Creation hand-back (docs/406 §9.7): every Sim.OnCreation runs Career.OnLoadFixup (Sim.cs:51953-51955), which re-arms
        // EA's work-day alarms (Career.cs:2716-2719), whoever creates the Sim (EA, NRaas Instantiation, story mods). A recorded
        // far Sim is then handed back at once: settle to the creation hour, model stopped. A player / selected / unknown-scope
        // Sim is never detached, so it has no record (HNone); a record for one is a bug (HMust0: model stopped, no pay).
        public const int HNone = 0, HBack = 1, HMust0 = 2;
        public static int CreationRule(bool recorded, bool handed, bool playerOrUnknown)
        {
            if (!recorded || handed) return HNone;   // handed already (a second creation before the next pass): settled once
            if (playerOrUnknown) return HMust0;
            return HBack;
        }

        // Hand-back apply (docs/406 §9.8 pre-mortem 8, decision 12-10): at the creation only the amounts are computed (HandCompute) and
        // the model stops; nothing is paid there: EA's PayOwnerSim sends GotPaidEvent(CreatedSim) and its listeners would read a
        // half-created Sim. The next frame applies pay, performance, levels and the re-arm together once the Sim is fully set up
        // (HApply); not set up after HandWaitMax frames: applied anyway and logged (HLate); no Sim by then: nothing paid, logged (HGone).
        public const int HWait = 0, HApply = 1, HLate = 2, HGone = 3;
        public static int HandRule(bool hasSim, bool ready, int waited, int maxWait)
        {
            if (!hasSim) return HGone;
            if (ready) return HApply;
            if (waited < maxWait) return HWait;
            return HLate;
        }

        // the creation side: settle to the creation hour (a running shift pro rata), keep the pay for the apply, model stopped
        public static Settle HandCompute(Rec r, Job j, Tune t, double now)
        {
            Settle s = Accrue(r, j, t, now, true);
            r.Handed = true;
            return s;
        }

        // a settle whose pay waits in the record: a throw before EA's call keeps the amount for the next settle
        public static Settle Accrue(Rec r, Job j, Tune t, double now, bool close)
        {
            Settle s = Run(r, j, t, now, close);
            r.DuePay += s.Pay;
            return s;
        }

        // the apply side: the settled pay leaves the record exactly once
        public static long TakeDue(Rec r)
        {
            long p = r.DuePay;
            r.DuePay = 0;
            return p;
        }

        public delegate void PayStep(long pay);
        public delegate void Step();
        public delegate void IdStep(ulong id);
        public delegate void StepErr(string what, System.Exception e);

        // taken before the call: a throw inside EA's pay may lose the amount, but no retry can pay it twice
        public static long PayDue(Rec r, PayStep pay)
        {
            long p = TakeDue(r);
            if (p > 0) pay(p);
            return p;
        }

        public static bool Guard(string what, Step s, StepErr err)
        {
            try { s(); return true; }
            catch (System.Exception e) { err(what, e); return false; }
        }

        // one id that throws does not stop the later ids
        public static void Each(System.Collections.Generic.IEnumerable<ulong> ids, IdStep one, StepErr err)
        {
            foreach (ulong id in ids)
            {
                ulong x = id;
                Guard("id=0x" + x.ToString("X16"), delegate { one(x); }, err);
            }
        }

        // detach order: the record exists before the first alarm goes; a strip that throws half way is finished and undone at once,
        // so EA and the model never both run the job, and never neither. True = the Sim is detached.
        public static bool Detach(Step store, Step strip, Step clear, Step reattach, StepErr err)
        {
            store();
            if (Guard("strip", strip, err)) return true;
            Guard("clear", clear, err);
            Guard("reattach", reattach, err);
            return false;
        }

        // reattach order: the record is always dropped and the alarms are always armed again, whatever throws before
        public static void Reattach(Step settle, Step drop, Step levels, Step arm, StepErr err)
        {
            Guard("settle", settle, err);
            drop();
            Guard("levels", levels, err);
            Guard("rearm", arm, err);
        }

        // the reattach's OnSetupWorkDayAlarms(false) only when none of that kind is armed: EA's re-arm at creation set the end
        // handle (Occupation.CleanUpAlarmHandles clears it at the detach), so EA's set stands and none is added
        public static bool SetupNeeded(bool endArmed) { return !endArmed; }

        // harness / selftest: who runs the job after a creation. EA runs it when its work-day set is armed; the far model when a
        // record is held and not handed. Exactly one is right for a far Sim with a job; more is the double job (I-786-6).
        public static int Runners(bool eaArmed, bool recorded, bool handed) { return (eaArmed ? 1 : 0) + (recorded && !handed ? 1 : 0); }

        // No Func<> in the game's .NET 2.0 profile. day = absolute sim day (0 = Sunday).
        public delegate bool HolidayProbe(long day);

        public struct Settle { public int Holidays, Shifts, Promotes, Demotes; public long Pay; public bool Partial, Cut; }

        // splitmix64 of (id, day): the same Sim on the same day always draws the same, independent of settle timing
        public static double U(ulong id, long day)
        {
            ulong z = id ^ (ulong)day * 0x9E3779B97F4A7C15UL;
            z += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (z >> 11) * (1.0 / 9007199254740992.0);
        }

        public static bool WorksOn(int daysMask, long day) { return (daysMask & (1 << (int)(day % 7))) != 0; }

        // Settles the shifts that start at or after r.FromH and end by toH. A shift running at toH: with close (go-live mid
        // shift) it is ended now, pay pro rata and no performance step; else it waits for the next settle (FromH = its start).
        public static Settle Run(Rec r, Job j, Tune t, double toH, bool close)
        {
            Settle s = new Settle();
            if (r == null || j.Length <= 0f || j.Days == 0 || toH <= r.FromH) return s;
            long d0 = (long)System.Math.Floor(r.FromH / 24.0);   // a shift of an earlier day started before FromH (settled or EA's)
            long d1 = (long)System.Math.Floor(toH / 24.0);
            if (d1 - d0 > t.MaxDays) { d1 = d0 + t.MaxDays; s.Cut = true; }
            double next = s.Cut ? (d1 + 1) * 24.0 : toH;
            for (long d = d0; d <= d1; d++)
            {
                if (d < 0 || !WorksOn(j.Days, d)) continue;
                double st = d * 24.0 + j.Start, en = st + j.Length;
                if (st < r.FromH) continue;          // settled already, or started before the detach (EA's shift)
                if (st >= toH) break;
                if (t.Holiday != null && t.Holiday(d))
                {
                    // Occupation.TryGiveDayOffForHoliday -> TakePaidTimeOff(1): the day is paid at GetPayForPto = PayPerHourOrStipend x
                    // DayLength (Career.cs:2172; NOT x SalaryMultiplier, unlike FinishWorking), no shift worked, no performance step; due at the shift start
                    s.Holidays++;
                    s.Pay += (long)(int)(j.PtoPay * j.Length);   // EA: (int)(PPH x DayLength), no SalaryMultiplier
                    continue;
                }
                if (en > toH)
                {
                    if (!close) { next = st; break; }
                    s.Pay += (long)(j.Pay * (toH - st));
                    s.Partial = true;
                    break;
                }
                s.Shifts++;
                s.Pay += (long)(j.Pay * j.Length);
                float p = r.Perf + (float)(t.PerfLo + (t.PerfHi - t.PerfLo) * U(r.Id, d));
                if (p >= t.Max)
                {
                    if (r.Pending < j.MaxUp) { r.Pending++; s.Promotes++; p = 0f; }   // EA's SetLevel resets performance
                    else p = t.Max;
                }
                else if (p <= t.Min)
                {
                    if (r.Pending > -j.MaxDown) { r.Pending--; s.Demotes++; p = 0f; }
                    else p = t.Min;   // level 1: never fired while far
                }
                r.Perf = p;
            }
            r.FromH = next;
            r.Shifts += s.Shifts;
            r.Paid += s.Pay;
            return s;
        }

        public static string Line(Rec r)
        {
            return "id=0x" + r.Id.ToString("X16") + " perf=" + r.Perf.ToString("0.0") + " pending=" + r.Pending + " shifts=" + r.Shifts + " paid=" + r.Paid;
        }
    }
}

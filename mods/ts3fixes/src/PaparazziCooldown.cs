using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // paparazzicooldown (tuning kPaparazziCooldown, default off; docs/648). RolePaparazzi.FollowCelebrity runs DoLoop with its
    // callback every kPaparazziRouteCheckTime (1 sim-minute): each call Wanders (a route plan), and when the celebrity is out
    // of sight or past kRefollowCelebrityRange it re-routes close (FindGoodLocation + plan) [verified, decompiled
    // RolePaparazzi]. A follow lasts 30-45 sim-minutes; at its end the callback calls ResetSimToFollow (mFollowingSimId = 0),
    // so the role's next SimulateRole pulse can push a new follow of the same celebrity at once. Logs: Patrick Patel
    // (phase-20261119-0746) made 14 plans in one follow; Becca Bijou (phase-20261115-1617) restarted it 9 times.
    // Fix, only for a paparazzo following a celebrity outside the household scope:
    // (a) while the paparazzo (TownieUnseen) and the celebrity (not on screen, FarFromViewers) are both unseen, the callback
    //     runs EA's body at most once per kPaparazziCooldownCheckMinutes (10) of loop lifetime; the other calls return at
    //     once. A due exit (follow time over, celebrity left the lot) always runs EA's body, which ends the follow as before.
    // (b) after a follow ends, the same paparazzo's next FollowCelebrity Run on the same celebrity within
    //     kPaparazziCooldownHours (2) returns false before doing anything (no jig, no route). EA's mFollowingSimId still names
    //     that celebrity, so the role's next pulses pick another celebrity on the lot or none. A follow the celebrity asked
    //     for (CalledToFollow, CallOverPaparazzi) is never refused.
    //     The asker is mostly the paparazzo's own autonomy, which may ask again at once. So a refused follow does what EA's failed follow
    //     does before it gives up (a few steps, an idle, 7-20 sim-minutes of waiting) and ends early when something else is queued.
    // (c) a follow whose first route to the celebrity failed starts no cooldown (docs/12249): EA gave nothing for it.
    // Household rule (docs/12249, which takes this one switch out of docs/1024's rule): a household (or selected, or unknown-scope,
    // IsPlayerSim) celebrity keeps EA's paparazzi completely: every follow gives points and In The Limelight, for the player
    // they are a feature, and a household Sim never counts as unseen.
    // Counters [4094] callbacks skipped (stretched checks), [4095] follows refused by the cooldown, [4096] follows left to EA
    // for an exempt Sim, [4097] errors. Log "paparazzicooldown: ...", at most 10 a real minute.
    public static partial class Fixes
    {
        static readonly PaparazziCooldownCore sPpc = new PaparazziCooldownCore();
        static readonly IdentitySerialCore sPpcInst = new IdentitySerialCore();  // the follow token: a serial per instance, not its hash code
        static FieldInfo sPpcLoopTime;
        static int sPpcMinute = -1, sPpcLogged;
        static ulong sPpcRefused;   // the follow PpcBeforeRun refused last; nothing yields between that and the look at it in RunHook
        static long sPpcWaited;     // for the check: the sim ticks the last refused follow of the check waited

        static void ApplyPaparazziCooldown()
        {
            Type fc = typeof(RolePaparazzi.FollowCelebrity);
            sPpcLoopTime = fc.GetField("mLoopTime", kInstAll);
            if (sPpcLoopTime == null) { AppliedLog().Add("paparazzicooldown: FollowCelebrity.mLoopTime not found, not patched"); return; }
            Patch(fc, "Run", Type.EmptyTypes, typeof(PpcHook), "RunHook", "RunOrig");
            Patch(fc, "PaparazziLoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(PpcHook), "LoopHook", "LoopOrig");
        }

        static void PpcLog(string s)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sPpcMinute) { sPpcMinute = minute; sPpcLogged = 0; }
            if (sPpcLogged++ < 10) DiagLine("paparazzicooldown: " + s);
        }

        static bool PpcExempt(Sim pap, Sim celeb)
        {
            // docs/12249: not docs/1024's "a throttle applies to every Sim": each follow gives the celebrity points and In The
            // Limelight, so a refused one takes a reward from the player's own celebrity
            return IsPlayerSim(celeb);
        }

        static long PpcCooldownTicks()
        {
            float h = Instantiator.kPaparazziCooldownHours;
            return h > 0f ? SimClock.ConvertToTicks(h, TimeUnit.Hours) : 0;
        }

        // world load (Instantiator): follows and cooldowns of the old world
        public static void PaparazziCooldownWorldLoad() { sPpc.Clear(); }

        // true = refuse this follow
        static bool PpcBeforeRun(RolePaparazzi.FollowCelebrity fc)
        {
            Sim pap = fc != null ? fc.Actor : null, celeb = fc != null ? fc.Target : null;
            if (pap == null || celeb == null || pap.SimDescription == null || celeb.SimDescription == null) return false;
            if (PpcExempt(pap, celeb)) { PatchCounters()[4096]++; return false; }
            if (fc.CalledToFollow || sPpc.EndedCount == 0) return false;
            long now = SimClock.CurrentTicks, cd = PpcCooldownTicks();
            if (!sPpc.Cooling(pap.ObjectId.Value, celeb.ObjectId.Value, now, cd)) return false;
            PatchCounters()[4095]++;
            sPpcRefused = fc.Id;
            if (fc == sPpgFirst || fc == sPpgSecond) sPpgRefused++;
            float left = (float)sPpc.Left(pap.ObjectId.Value, celeb.ObjectId.Value, now, cd) / Math.Max(1L, SimClock.ConvertToTicks(1f, TimeUnit.Minutes));
            PpcLog(pap.FullName + " does not follow " + celeb.FullName + " again yet (" + left.ToString("0") + " sim-min of the cooldown left)");
            return true;
        }

        // A refused follow waits like EA's own failed one (FollowCelebrity.Run), so the same Sim is not asked for several times a second.
        // The wait is cut short by an exit reason or by the next order in the queue, for example a call by another celebrity.
        // The celebrity he was refused for cannot call him meanwhile (CallOverPaparazzi.Definition.Test), as in EA's own wait.
        static void PpcWaitABit(RolePaparazzi.FollowCelebrity fc)
        {
            Sim pap = fc.Actor;
            long start = SimClock.CurrentTicks;
            if (pap.InteractionQueue.Count <= 1)
            {
                float[] near = RolePaparazzi.FollowCelebrity.kPaparazziWanderRange;
                pap.Wander(near[0], near[1], false, RouteDistancePreference.NoPreference, false);
                pap.LoopIdle();
            }
            int left = RandomUtil.GetInt(RolePaparazzi.FollowCelebrity.kPaparazziFailedIdleTicks[0], RolePaparazzi.FollowCelebrity.kPaparazziFailedIdleTicks[1]);
            for (; left > 0 && pap.InteractionQueue.Count <= 1 && !pap.HasExitReason(ExitReason.Default); left -= 25) Simulator.Sleep(25u);
            if (fc == sPpgFirst || fc == sPpgSecond) sPpcWaited = SimClock.CurrentTicks - start;
        }

        static void PpcAfterRun(RolePaparazzi.FollowCelebrity fc)
        {
            Sim pap = fc != null ? fc.Actor : null, celeb = fc != null ? fc.Target : null;
            if (pap == null || celeb == null || PpcExempt(pap, celeb)) return;
            // EA sets mLoopTime only after the paparazzo has reached the celebrity; a follow that failed on its way there never began
            if (!PaparazziCooldownCore.Began((float)sPpcLoopTime.GetValue(fc))) return;
            sPpc.Ended(pap.ObjectId.Value, celeb.ObjectId.Value, SimClock.CurrentTicks);
        }

        // true = skip EA's callback body this time
        static bool PpcSkipCallback(RolePaparazzi.FollowCelebrity fc, InteractionInstance.LoopData ld)
        {
            Sim pap = fc != null ? fc.Actor : null, celeb = fc != null ? fc.Target : null;
            if (pap == null || celeb == null) return false;
            float stretch = Instantiator.kPaparazziCooldownCheckMinutes;
            if (stretch <= 0f) return false;
            bool exitDue = ld.mLifeTime > (float)sPpcLoopTime.GetValue(fc) || pap.LotCurrent != celeb.LotCurrent;
            // exempt Sims are never eligible: IsPlayerSim inside TownieUnseen for the paparazzo, PpcExempt for the celebrity
            bool eligible = !exitDue && !PpcExempt(pap, celeb) && TownieUnseen(pap, null)
                && !UcOnScreen(celeb) && FarFromViewers(celeb.Position);
            bool first;
            int v = sPpc.Callback(pap.ObjectId.Value, sPpcInst.Of(fc), ld.mLifeTime, eligible, exitDue, stretch, out first);
            if (v != PaparazziCooldownCore.kSkip) return false;
            PatchCounters()[4094]++;
            if (first) PpcLog(pap.FullName + " following " + celeb.FullName + ": both unseen, route checks every " + stretch + " sim-min");
            return true;
        }

        // Test only (docs/12249): asks our own two questions about follows that are never run. No points, no moodlet, no route.
        // again, againlook, called, againclean: the repair of 1 Jan 2027, see PaparazziAgainChecks.cs.
        public static object PaparazziCooldownCheck(string what)
        {
            if (what != null && (what.StartsWith("again") || what == "called")) return PpgCheck(what);
            Sim me = PlumbBob.SelectedActor, pap = null, star = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || IsPlayerSim(s) || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsPet) continue;
                if (pap == null) pap = s; else { star = s; break; }
            }
            if (me == null || star == null) return "paparazzicooldown check: no selected Sim or fewer than two adult townspeople verdict: SETUP";
            if (!ShortcutOn("paparazzicooldown")) return "paparazzicooldown check: switch off verdict: SETUP";
            try
            {
                bool own = PpcAsk(pap, me, 30f), other = PpcAsk(pap, star, 30f), failed = PpcAsk(pap, star, 0f);
                return "paparazzicooldown check: a second follow is refused: own celebrity " + own + ", other celebrity (control, must be True) " + other
                    + ", other celebrity after a failed route " + failed + (!other ? " verdict: SETUP" : own || failed ? " verdict: BROKEN" : " verdict: FIXED");
            }
            finally { sPpc.Forget(pap.ObjectId.Value, me.ObjectId.Value); sPpc.Forget(pap.ObjectId.Value, star.ObjectId.Value); }
        }

        // a follow of celeb by pap ends (loopTime: EA's mLoopTime, 0 = it never got there); is the next one refused?
        static bool PpcAsk(Sim pap, Sim celeb, float loopTime)
        {
            sPpc.Forget(pap.ObjectId.Value, celeb.ObjectId.Value);
            RolePaparazzi.FollowCelebrity fc = (RolePaparazzi.FollowCelebrity)RolePaparazzi.FollowCelebrity.Singleton.CreateInstance(celeb, pap,
                new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            sPpcLoopTime.SetValue(fc, loopTime);
            PpcAfterRun(fc);
            bool refused = PpcBeforeRun(fc);
            sPpcRefused = 0;
            return refused;
        }

        public class PpcHook
        {
            public bool RunHook()
            {
                bool r = RunHook_v037();
                RolePaparazzi.FollowCelebrity fc = (object)this as RolePaparazzi.FollowCelebrity;
                if (!r && fc != null && sPpcRefused == fc.Id)
                {
                    sPpcRefused = 0;
                    PpcWaitABit(fc);
                }
                return r;
            }

            public bool RunHook_v037()
            {
                bool on = ShortcutOn("paparazzicooldown");
                RolePaparazzi.FollowCelebrity fc = on ? (object)this as RolePaparazzi.FollowCelebrity : null;
                if (on)
                {
                    bool refuse = false;
                    try { refuse = PpcBeforeRun(fc); }
                    catch (Exception ex) { PatchCounters()[4097]++; PpcLog("error " + ex.GetType().Name); }
                    if (refuse) return false;  // nothing done yet; EA's mFollowingSimId keeps the role off this celebrity
                }
                bool r = RunOrig();
                if (on)
                {
                    try { PpcAfterRun(fc); }
                    catch (Exception ex) { PatchCounters()[4097]++; PpcLog("error after Run " + ex.GetType().Name); }
                }
                return r;
            }
            public bool RunOrig() { return false; } // receives RolePaparazzi+FollowCelebrity.Run's original body

            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                if (ShortcutOn("paparazzicooldown"))
                {
                    bool skip = false;
                    try { skip = PpcSkipCallback((object)this as RolePaparazzi.FollowCelebrity, ld); }
                    catch (Exception ex) { PatchCounters()[4097]++; PpcLog("error in the loop " + ex.GetType().Name); }
                    if (skip) return;
                }
                LoopOrig(smc, ld);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { } // receives FollowCelebrity.PaparazziLoopCallback's original body
        }
    }
}

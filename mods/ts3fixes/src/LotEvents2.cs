using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Events on lots work for everybody (docs/12392). Four switches, ON by default. No tuning value changes. Counters are would / fixed / errors.
    //
    //   gigcrowd      [119351-119353] a played performer's gig calls in no Sim on duty, no service Sim and no pet, as EA's stage already does
    //   contestloser  [119354-119356] who still eats at the buzzer of the pie or hot dog contest gets what the other losers get
    //   applealone    [119357-119359] the apple contest needs two Sims at its start, as the eating contest does
    //   promtownies   [119360-119362] now and then one of EA's prom events happens to two townie teens (beyond an EA fault)
    //
    // Whatever body is installed is called. Nothing of ours is saved.
    public static partial class Fixes
    {
        const int kLe2Gig = 119351, kLe2Loser = 119354, kLe2Apple = 119357, kLe2Prom = 119360;
        // OUR numbers, not EA's: how often the draw for a gig is repeated, events per prom, Sim minutes between two of them
        const int kLe2Draws = 4, kLe2PromEvents = 3;
        const float kLe2PromPause = 60f;
        const int kLe2Active = 3, kLe2Ended = 4;  // EatingContestStand.ContestState
        const BindingFlags kLe2All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string kLe2Obj = "Sims3.Gameplay.Objects.Miscellaneous.";

        static readonly Type sLe2Stand = Le2Type("EatingContestStand"), sLe2Tank = Le2Type("AppleBobbingContestTank"),
            sLe2Eat = sLe2Stand == null ? null : sLe2Stand.GetNestedType("ParticipateInContest", kLe2All),
            sLe2Event = typeof(PromSituation).GetNestedType("PromEvent", kLe2All);
        static readonly FieldInfo sLe2State = Le2Field(sLe2Stand, "CurrentContestState"), sLe2Last = Le2Field(sLe2Eat, "mLastContestState"),
            sLe2End = Le2Field(sLe2Eat, "ContestFinishState"), sLe2Time = Le2Field(sLe2Eat, "mTimeSinceContestStarted"), sLe2Need = Le2Field(sLe2Eat, "TimeForAction"),
            sLe2Prom = typeof(PromSituation).GetField("sInstance", kLe2All), sLe2Guests = typeof(PromSituation).GetField("mParticipants", kLe2All);
        static readonly MethodInfo sLe2Count = Le2Method(sLe2Tank, "NumContestants"), sLe2Reset = Le2Method(sLe2Tank, "ResetContest"),
            sLe2Weight = Le2Method(typeof(PromSituation), "GetEventWeightForActor"), sLe2Pick = Le2Method(typeof(PromSituation), "GetDateOrRandomRomanticInterestForSim"),
            sLe2Do = Le2Method(typeof(PromSituation), "ExecuteEventForActor"),
            sLe2Undate = typeof(PromSituation).GetMethod("RemoveDate", kLe2All, null, new Type[] { typeof(SimDescription) }, null);

        static Type Le2Type(string name) { return typeof(Sims3.Gameplay.Objects.Appliances.Fridge).Assembly.GetType(kLe2Obj + name); }  // Sims3GameplayObjects, where both stands are
        static FieldInfo Le2Field(Type t, string name) { return t == null ? null : t.GetField(name, kLe2All); }
        static MethodInfo Le2Method(Type t, string name) { return t == null ? null : t.GetMethod(name, kLe2All); }
        static bool Le2EatOk { get { return sLe2State != null && sLe2Last != null && sLe2End != null && sLe2Time != null && sLe2Need != null; } }
        static bool Le2AppleOk { get { return sLe2Count != null && sLe2Reset != null; } }
        static bool Le2PromOk { get { return sLe2Event != null && sLe2Prom != null && sLe2Guests != null && sLe2Weight != null && sLe2Pick != null && sLe2Do != null && sLe2Undate != null; } }

        static void ApplyLotEvents2()
        {
            Patch(typeof(Gig), "BringRandomSimTest", new Type[] { typeof(Sim), typeof(Lot) }, typeof(Le2GuestHook), "GuestHook", "GuestOrig");
            Patch(typeof(Lot), "RouteRandomNPCSimsHere", new Type[] { typeof(int), typeof(Lot.RouteRandomNPCSimsToLotTest), typeof(Sims3.Gameplay.Autonomy.Callback) }, typeof(Le2DrawHook), "DrawHook", "DrawOrig");
            Type[] loop = { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) };
            if (Le2EatOk) Patch(sLe2Eat, "Loop", loop, typeof(Le2EatHook), "EatHook", "EatOrig"); else AppliedLog().Add("contestloser: a member of EatingContestStand was not found");
            if (Le2AppleOk) Patch(sLe2Tank, "StartContest", Type.EmptyTypes, typeof(Le2AppleHook), "StartHook", "StartOrig"); else AppliedLog().Add("applealone: a member of AppleBobbingContestTank was not found");
            if (Le2PromOk) Patch(typeof(PromSituation.GoToProm), "Update", loop, typeof(Le2PromHook), "PromHook", "PromOrig"); else AppliedLog().Add("promtownies: a member of PromSituation was not found");
        }

        static bool Le2On(string sw, int w)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? w + 1 : w]++;
            return on;
        }

        // ---- gigcrowd ----------------------------------------------------------------------------------------------------

        static int sLe2Refused;    // during one draw for a gig only: Sims EA would have called away from their duty
        static bool sLe2Again;     // during our repeated draws only
        static bool sLe2Tourists;  // the last of them: a Sim whose role has no post (tourist) may come after all

        // What EA's own stage refuses (ShowStage) and its gig forgot.
        static bool Le2OnDuty(Sim s)
        {
            if (!s.IsHuman || s.IsPerformingAService || Sims3.Gameplay.Passport.Passport.IsPassportSim(s)) return true;
            return s.SimDescription.HasActiveRole && !(sLe2Tourists && s.SimDescription.AssignedRole.RoleGivingObject == null);
        }

        static bool Le2Called(Sim s, Lot lot)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is GoToCommunityLot && i.Target == lot) return true;
            return false;
        }

        public class Le2GuestHook
        {
            public bool GuestHook(Sim sim, Lot lot)
            {
                bool duty = false, greeted = false;
                try
                {
                    if (sLe2Again && Le2Called(sim, lot)) return false;  // called by the draw before this one
                    duty = Le2OnDuty(sim);
                    greeted = duty && sim.IsGreetedOnLot(lot);
                }
                catch (Exception) { PatchCounters()[kLe2Gig + 2]++; }
                if (!GuestOrig(sim, lot)) return false;
                if (!duty || !Le2On("gigcrowd", kLe2Gig)) return true;
                sLe2Refused++;
                if (!greeted) sim.RemoveSimGreetedOnLot(lot);  // EA's test greets whom it takes
                return false;
            }
            public bool GuestOrig(Sim sim, Lot lot) { return false; }
        }

        // EA draws at most 50 Sims. The places of those we refuse are drawn again, so the audience does not shrink.
        public class Le2DrawHook
        {
            public int DrawHook(int n, Lot.RouteRandomNPCSimsToLotTest test, Sims3.Gameplay.Autonomy.Callback failed)
            {
                sLe2Refused = 0;
                int got = DrawOrig(n, test, failed);
                int open = Math.Min(n - got, sLe2Refused);
                if (open <= 0) return got;
                try
                {
                    sLe2Again = true;
                    for (int i = 0; i < kLe2Draws && open > 0; i++)
                    {
                        sLe2Tourists = i >= kLe2Draws / 2;
                        int more = DrawOrig(open, test, failed);
                        got += more;
                        open -= more;
                    }
                }
                catch (Exception) { PatchCounters()[kLe2Gig + 2]++; }
                finally { sLe2Again = sLe2Tourists = false; sLe2Refused = 0; }
                return got;
            }
            public int DrawOrig(int n, Lot.RouteRandomNPCSimsToLotTest test, Sims3.Gameplay.Autonomy.Callback failed) { return 0; }
        }

        // ---- contestloser ------------------------------------------------------------------------------------------------

        // His own clock starts at his first loop step after the start, so the buzzer always comes before his 60 minutes are full and EA's
        // reward code, which asks for them, skips him. At the buzzer we fill them up: EA's code then gives the tickets.
        public class Le2EatHook
        {
            public void EatHook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    if (Convert.ToInt32(sLe2State.GetValue(i.Target)) == kLe2Ended && Convert.ToInt32(sLe2Last.GetValue(i)) == kLe2Active && Convert.ToInt32(sLe2End.GetValue(i)) == 0)  // NotFinishByTimer
                    {
                        float need = (float)sLe2Need.GetValue(i);
                        if ((float)sLe2Time.GetValue(i) < need && Le2On("contestloser", kLe2Loser))
                        {
                            sLe2Time.SetValue(i, need);
                            i.InstanceActor.SimDescription.NumberOfEatingContestsParticpatedIn++;
                        }
                    }
                }
                catch (Exception) { PatchCounters()[kLe2Loser + 2]++; }
                EatOrig(smc, data);
            }
            public void EatOrig(StateMachineClient smc, InteractionInstance.LoopData data) { }
        }

        // ---- applealone --------------------------------------------------------------------------------------------------

        delegate int Le2CountCall();
        delegate void Le2Call();

        public class Le2AppleHook
        {
            public void StartHook()
            {
                bool alone = false;
                try
                {
                    alone = ((Le2CountCall)Bind(typeof(Le2CountCall), this, sLe2Count))() <= 1 && Le2On("applealone", kLe2Apple);
                    if (alone) ((Le2Call)Bind(typeof(Le2Call), this, sLe2Reset))();
                }
                catch (Exception) { PatchCounters()[kLe2Apple + 2]++; }
                if (!alone) StartOrig();
            }
            public void StartOrig() { }
        }

        // ---- promtownies -------------------------------------------------------------------------------------------------

        static WeakReference sLe2Party;  // the prom the two values below belong to: another prom or another save starts anew
        static int sLe2Events;
        static float sLe2When;

        public class Le2PromHook
        {
            public void PromHook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                PromOrig(smc, data);
                try
                {
                    Sim a = ((InteractionInstance)(object)this).InstanceActor;
                    if (a == null || !Le2Townie(a) || a.HasExitReason(ExitReason.Finished)) return;  // EA serves the played teens
                    PromSituation p = sLe2Prom.GetValue(null) as PromSituation;
                    if (p != null) Le2PromEvent(p, a);
                }
                catch (Exception) { PatchCounters()[kLe2Prom + 2]++; }
            }
            public void PromOrig(StateMachineClient smc, InteractionInstance.LoopData data) { }
        }

        static bool Le2Townie(Sim s) { return s.SimDescription != null && s.SimDescription.Teen && !s.IsSelectable && s.Household != null && !s.Household.IsActive; }

        // The one other Sim he is romantic with, if there is exactly one.
        static SimDescription Le2Sweetheart(SimDescription a)
        {
            SimDescription only = null;
            foreach (Relationship r in Relationship.Get(a))
            {
                if (!r.AreRomantic()) continue;
                if (only != null) return null;
                only = r.GetOtherSimDescription(a);
            }
            return only;
        }

        static float Le2WeightOf(PromSituation p, string ev, Sim a) { return Math.Max(0f, (float)sLe2Weight.Invoke(p, new object[] { Enum.Parse(sLe2Event, ev), a })); }

        static void Le2PromEvent(PromSituation p, Sim a)
        {
            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
            if (sLe2Party == null || !ReferenceEquals(sLe2Party.Target, p)) { sLe2Party = new WeakReference(p); sLe2Events = 0; sLe2When = now - kLe2PromPause; }
            if (sLe2Events >= kLe2PromEvents || now - sLe2When < kLe2PromPause && now >= sLe2When) return;
            SimDescription me = a.SimDescription;
            if (PromSituation.HasPromDate(me)) return;  // perhaps a played teen's date

            List<Sim> all = (List<Sim>)sLe2Guests.GetValue(p), town = new List<Sim>();
            foreach (Sim s in all) if (s != null && s != a && !s.HasBeenDestroyed && Le2Townie(s) && !PromSituation.HasPromDate(s.SimDescription)) town.Add(s);

            // A first kiss needs a date by EA's rule: here the one he is together with, if both have nobody else and that one is here.
            SimDescription love = Le2Sweetheart(me);
            if (love != null && (love.CreatedSim == null || !town.Contains(love.CreatedSim) || Le2Sweetheart(love) != me || !me.CanHaveRomanceWith(love)
                || me.Partner != null && me.Partner != love || love.Partner != null && love.Partner != me || love.HadFirstKiss)) love = null;
            // A fight needs somebody he does not like (ours: EA's own fight names no opponent).
            List<Sim> foes = new List<Sim>();
            foreach (Sim s in town)
            {
                Relationship r = Relationship.Get(me, s.SimDescription, false);
                if (r != null && r.LTR.Liking < 0f) foes.Add(s);
            }

            float kiss = 0f, romance = Le2WeightOf(p, "NewRomance", a), fight = foes.Count == 0 ? 0f : Le2WeightOf(p, "Fight", a);
            if (love != null)
            {
                try { PromSituation.AddPromDate(me, love); kiss = Le2WeightOf(p, "FirstKiss", a); }
                finally { sLe2Undate.Invoke(null, new object[] { me }); }
            }
            float nothing = Le2WeightOf(p, "Denied", a) + Le2WeightOf(p, "Various", a);  // EA's evenings where nothing happens between two
            float roll = RandomUtil.GetFloat(0f, kiss + romance + fight + nothing);
            string ev = roll < kiss ? "FirstKiss" : roll < kiss + romance ? "NewRomance" : roll < kiss + romance + fight ? "Fight" : null;
            if (ev == null) return;

            SimDescription other = ev == "FirstKiss" ? love : null;
            if (ev == "NewRomance")
            {
                // EA's own choice of the partner, with only townies to choose from
                try { sLe2Guests.SetValue(p, town); other = (SimDescription)sLe2Pick.Invoke(p, new object[] { me }); }
                finally { sLe2Guests.SetValue(p, all); }
            }
            if (ev == "Fight") other = foes[RandomUtil.GetInt(foes.Count - 1)].SimDescription;
            if (other == null || other.CreatedSim == null) return;

            sLe2Events++;
            sLe2When = now;
            if (!Le2On("promtownies", kLe2Prom)) return;
            object what = Enum.Parse(sLe2Event, ev);
            if (ev == "Fight")
            {
                sLe2Do.Invoke(p, new object[] { what, a });
                sLe2Do.Invoke(p, new object[] { what, other.CreatedSim });
                return;
            }
            try { PromSituation.AddPromDate(me, other); sLe2Do.Invoke(p, new object[] { what, a }); }
            finally { sLe2Undate.Invoke(null, new object[] { me }); }
        }

        // ---- harness checks: "run" the hooks, "result" the counters (also to ts3native.log) -------------------------------

        public static object GigcrowdCheck(string what) { return Le2Check("gigcrowd", what, kLe2Gig, EpSwapCount(typeof(Le2GuestHook)) == 1 && EpSwapCount(typeof(Le2DrawHook)) == 1); }
        public static object ContestloserCheck(string what) { return Le2Check("contestloser", what, kLe2Loser, Le2EatOk && EpSwapCount(typeof(Le2EatHook)) == 1); }
        public static object ApplealoneCheck(string what) { return Le2Check("applealone", what, kLe2Apple, Le2AppleOk && EpSwapCount(typeof(Le2AppleHook)) == 1); }
        public static object PromtowniesCheck(string what) { return Le2Check("promtownies", what, kLe2Prom, Le2PromOk && EpSwapCount(typeof(Le2PromHook)) == 1); }

        static object Le2Check(string sw, string what, int w, bool rows)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            if (what != "result") return sw + " check " + on + ": rows " + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            DiagLine(line);
            return line;
        }
    }
}

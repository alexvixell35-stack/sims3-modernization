using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of LeftOvers22.cs (docs/12684). A world can't be left in a check: what the game drops when it leaves is dropped by hand, then the quit or
    // load step itself is called, then EA's own next step. Everything is put back. Test game only, never saved.
    public static partial class Fixes
    {
        delegate string Lo22Step(string what, Sim me);

        static object Lo22Check(string sw, string what, int slot, Lo22Step step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Lo22Who();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null) line += "no grown Sim in the selected family; verdict: SETUP";
                else line += step(what, me);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        // The selected Sim may be a child.
        static Sim Lo22Who()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null) return null;
            if (a.IsHuman && a.SimDescription.YoungAdultOrAbove) return a;
            foreach (Sim s in a.Household.Sims)
                if (s != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove) return s;
            return null;
        }

        static void Lo22Zero(int slot) { for (int i = 0; i < 3; i++) PatchCounters()[slot + i] = 0; }

        // ---- stereorank ----------------------------------------------------------------------------------------------------
        static Stereo sSrkOne;

        // What placing a stereo does: it comes from no lot to this one.
        static void SrkPlace(Stereo s, Lot lot)
        {
            s.InternalOnSetLotCurrent(null);
            s.InternalOnSetLotCurrent(lot);
        }

        static bool SrkLed(Lot lot)
        {
            foreach (Stereo s in Sims3.Gameplay.Queries.GetObjects<Stereo>())
                if (SrkPlaced(s) && s.LotCurrent == lot && s.CurrentLotStereoRanking == 0) return true;
            return false;
        }

        static string SrkStep(string what, Sim me)
        {
            if (what == "quit" || what == "load")
            {
                sSrkOne = null;
                foreach (Stereo s in Sims3.Gameplay.Queries.GetObjects<Stereo>())
                    if (s != null && !s.HasBeenDestroyed && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && (sSrkOne == null || s.LotCurrent == me.LotHome)) sSrkOne = s;
                if (sSrkOne == null) return "no stereo on a lot; verdict: SETUP";
                Lot lot = sSrkOne.LotCurrent;
                Lo22Zero(kSrk);
                SrkClear();
                SrkPlace(sSrkOne, lot);
                bool armed = SrkWaits(SrkHandle());
                AlarmManager.Global.RemoveAlarm(SrkHandle());  // the alarms go with the world, the statics stay
                bool dead = SrkHandle() != AlarmHandle.kInvalidHandle && !SrkWaits(SrkHandle());
                if (what == "quit")
                {
                    SrkQuit();
                    SrkPlace(sSrkOne, lot);  // the next game: a stereo is placed
                }
                else SrkLoaded();
                return "ready " + (armed && dead && sSrkOne.LotCurrent == lot && sSrkOne.CurrentLotStereoRanking == int.MaxValue) + ": alarm set " + armed + ", lost with the world " + dead
                    + "; set again " + SrkWaits(SrkHandle());
            }
            if (what == "quitlook" || what == "loadlook")
            {
                if (sSrkOne == null || sSrkOne.HasBeenDestroyed) return "no stereo; verdict: SETUP";
                int n = sSrkOne.CurrentLotStereoRanking;
                bool waits = SrkWaits(SrkHandle());
                return "stereo has a rank " + (n != int.MaxValue) + ", alarm still waits " + waits + "; verdict: " + (waits ? "SETUP" : n == int.MaxValue ? "BROKEN" : "FIXED");
            }
            if (what == "sold")
            {
                // A lot saved right after its best stereo was sold: the others keep ranks from 1 on, no alarm was saved, and the list is empty after the load.
                int n = 0;
                if (sSrkOne == null || sSrkOne.HasBeenDestroyed) return "no stereo; verdict: SETUP";
                Lo22Zero(kSrk);
                SrkClear();
                foreach (Stereo s in Sims3.Gameplay.Queries.GetObjects<Stereo>())
                    if (SrkPlaced(s) && s.LotCurrent == sSrkOne.LotCurrent) s.CurrentLotStereoRanking = ++n;
                bool ready = n > 0 && !SrkLed(sSrkOne.LotCurrent) && SrkHandle() == AlarmHandle.kInvalidHandle;
                SrkLoaded();
                return "sold ready " + ready + ": a stereo of the lot leads " + SrkLed(sSrkOne.LotCurrent) + "; alarm set " + SrkWaits(SrkHandle());
            }
            if (what == "soldlook")
            {
                if (sSrkOne == null || sSrkOne.HasBeenDestroyed) return "no stereo; verdict: SETUP";
                bool leads = SrkLed(sSrkOne.LotCurrent), waits = SrkWaits(SrkHandle());
                return "after the sale a stereo of the lot leads " + leads + ", alarm still waits " + waits + "; verdict: " + (waits ? "SETUP" : leads ? "FIXED" : "BROKEN");
            }
            // clean: EA's own ranking, also when the switch is off
            SrkClear();
            if (sSrkOne != null && !sSrkOne.HasBeenDestroyed) SrkPlace(sSrkOne, sSrkOne.LotCurrent);
            sSrkOne = null;
            return "cleaned";
        }

        public static object StereoRankCheck(string what) { return Lo22Check("stereorank", what, kSrk, SrkStep); }

        // ---- allergytrip ---------------------------------------------------------------------------------------------------
        // Does the game notice where the Sim is? The cold's own "indoors" is set to both values; EA puts the true one in when it hears the event.
        static bool AgtHears(Sim me, BuffGermy.BuffInstanceGermy b, FieldInfo inside)
        {
            bool[] after = new bool[2];
            for (int i = 0; i < 2; i++)
            {
                inside.SetValue(b, i == 1);
                sSfxIoLast.Remove(me.ObjectId.Value);  // insideoutsidespam leaves out an event without a change
                EventTracker.SendEvent(EventTypeId.kChangedInsideOutsideStatus, me);
                after[i] = (bool)inside.GetValue(b);
            }
            return after[0] == after[1];
        }

        static string AgtStep(string what, Sim me)
        {
            FieldInfo inside = typeof(BuffGermy.BuffInstanceGermy).GetField("mIsIndoors", kInstAll);
            EventListener l = (EventListener)sAgtListener.GetValue(null);
            if (l == null || me.SimDescription.HealthManager == null) return "listener " + (l != null) + ", health manager " + (me.SimDescription.HealthManager != null) + "; verdict: SETUP";
            bool had = me.BuffManager.HasElement(BuffNames.Germy);
            if (!had) me.BuffManager.AddElement(BuffNames.Germy, Origin.None);
            BuffGermy.BuffInstanceGermy b = me.BuffManager.GetElement(BuffNames.Germy) as BuffGermy.BuffInstanceGermy;
            if (b == null) return "the Sim can't be given a cold; verdict: SETUP";
            try
            {
                Lo22Zero(kAgt);
                if (!EventTracker.ContainsListener(l)) EventTracker.AddListener(l);
                bool before = AgtHears(me, b, inside);
                EventTracker.RemoveListener(l);  // a trip makes a new, empty tracker
                me.SimDescription.HealthManager.Startup();  // what EA runs for every Sim after it
                bool ea = AgtHears(me, b, inside);
                AgtLoaded();
                bool now = AgtHears(me, b, inside);
                AgtLoaded();  // a second load step adds nothing
                return "the game notices a Sim going in or out: before " + before + ", after a trip by itself " + ea + ", after the load step " + now + "; registered " + PatchCounters()[kAgt + 1]
                    + "; verdict: " + (!before || ea ? "SETUP" : now ? "FIXED" : "BROKEN");
            }
            finally
            {
                if (!EventTracker.ContainsListener(l)) EventTracker.AddListener(l);
                if (!had) me.BuffManager.RemoveElement(BuffNames.Germy);
            }
        }

        public static object AllergyTripCheck(string what) { return Lo22Check("allergytrip", what, kAgt, AgtStep); }

        // ---- gardencount ---------------------------------------------------------------------------------------------------
        static string GdcStep(string what, Sim me)
        {
            object time = sGdcTime.GetValue(null), count = sGdcCount.GetValue(null);
            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
            if (now < 60f) return "the save's clock is at " + now.ToString("0") + " minutes, 60 needed; verdict: SETUP";
            try
            {
                Lo22Zero(kGdc);
                sGdcTime.SetValue(null, 0f);
                int real = Sim.NumSimsDoingGardening;
                sGdcCount.SetValue(null, real + 50);
                sGdcTime.SetValue(null, now + 10000f);  // a save a week ahead was played before
                bool stuck = Sim.NumSimsDoingGardening == real + 50;
                GdcQuit();
                int next = Sim.NumSimsDoingGardening;
                return "gardeners too many in the next save " + (next - real) + ", old count held before " + stuck + "; verdict: " + (!stuck ? "SETUP" : next == real ? "FIXED" : "BROKEN");
            }
            finally
            {
                sGdcTime.SetValue(null, time);
                sGdcCount.SetValue(null, count);
            }
        }

        public static object GardenCountCheck(string what) { return Lo22Check("gardencount", what, kGdc, GdcStep); }

        // ---- onescandal ----------------------------------------------------------------------------------------------------
        static int OslQueued(CelebrityManager m)
        {
            ICollection q = (ICollection)sOslQueue.GetValue(m);
            return q == null ? 0 : q.Count;
        }

        // One WooHoo in bed as EA reports it: from the action of the one who asked, from the other's action, and at its end. chance[i]: the draw at report i.
        // Returns how many scandals wait afterwards (0 or 1).
        static int OslWooHoo(CelebrityManager m, Sim asks, Sim asked, object row, FieldInfo chance, float first, float later)
        {
            FieldInfo run = typeof(InteractionQueue).GetField("mRunningInteractions", kInstAll);
            Stack<InteractionInstance> a = (Stack<InteractionInstance>)run.GetValue(asks.InteractionQueue), b = (Stack<InteractionInstance>)run.GetValue(asked.InteractionQueue);
            sOslQueue.SetValue(m, null);
            a.Push(new Sims3.Gameplay.Objects.Beds.WooHoo());
            b.Push(new Sims3.Gameplay.Objects.Beds.WooHoo());
            try
            {
                chance.SetValue(row, first);
                SocialComponent.SendCheatingEvents(asks, asked, true);
                chance.SetValue(row, later);
                SocialComponent.SendCheatingEvents(asked, asks, true);
                SocialComponent.SendCheatingEvents(asks, asked, true);
                return OslQueued(m);
            }
            finally { a.Pop(); b.Pop(); }
        }

        // One report as EA sends it, while the two Sims are in these actions.
        static void OslReport(Sim from, Sim to, InteractionInstance his, InteractionInstance hers)
        {
            FieldInfo run = typeof(InteractionQueue).GetField("mRunningInteractions", kInstAll);
            Stack<InteractionInstance> a = (Stack<InteractionInstance>)run.GetValue(from.InteractionQueue), b = (Stack<InteractionInstance>)run.GetValue(to.InteractionQueue);
            a.Push(his);
            if (hers != null) b.Push(hers);
            try { SocialComponent.SendCheatingEvents(from, to, true); }
            finally { a.Pop(); if (hers != null) b.Pop(); }
        }

        // A cuddle on a bed with a kiss in between: the start reports once, the cuddle from both sides, the kiss from both sides, then the same cuddle again.
        // Returns the scandals that wait after: the cuddle itself, the resumed cuddle, the next kiss, the next cuddle.
        static int[] OslCuddle(CelebrityManager m, Sim asks, Sim asked, object row, FieldInfo chance)
        {
            int[] r = new int[4];
            InteractionInstance x = new Sims3.Gameplay.Objects.Beds.CuddleRelaxing(), y = new Sims3.Gameplay.Objects.Beds.CuddleRelaxing();
            InteractionInstance kx = new Sims3.Gameplay.Objects.Beds.CuddleRelaxingKiss(), ky = new Sims3.Gameplay.Objects.Beds.CuddleRelaxingKiss();
            sOslQueue.SetValue(m, null);
            chance.SetValue(row, 0f);  // lost
            OslReport(asks, asked, new Sims3.Gameplay.Objects.Beds.StartBedCuddleA(), null);
            chance.SetValue(row, 1f);  // every further draw would be won
            OslReport(asks, asked, x, y);
            OslReport(asked, asks, y, x);
            r[0] = OslQueued(m);
            sOslQueue.SetValue(m, null);
            chance.SetValue(row, 0f);
            OslReport(asks, asked, kx, ky);
            OslReport(asked, asks, ky, kx);
            chance.SetValue(row, 1f);
            OslReport(asks, asked, x, y);
            OslReport(asked, asks, y, x);
            r[1] = OslQueued(m);
            sOslQueue.SetValue(m, null);
            OslReport(asks, asked, new Sims3.Gameplay.Objects.Beds.CuddleRelaxingKiss(), new Sims3.Gameplay.Objects.Beds.CuddleRelaxingKiss());
            r[2] = OslQueued(m);
            sOslQueue.SetValue(m, null);
            OslReport(asks, asked, new Sims3.Gameplay.Objects.Beds.StartBedCuddleA(), null);
            r[3] = OslQueued(m);
            return r;
        }

        static string OslCuddles(CelebrityManager m, Sim me, Sim other, object row, FieldInfo chance)
        {
            int[] a = OslCuddle(m, me, other, row, chance), b = OslCuddle(m, other, me, row, chance);
            bool fresh = a[2] == 1 && a[3] == 1 && b[2] == 1 && b[3] == 1;
            int n = a[0] + a[1] + b[0] + b[1];
            return "scandals after a lost draw (asks/asked): the cuddle that was started " + a[0] + "/" + b[0] + ", the same cuddle after a kiss " + a[1] + "/" + b[1]
                + "; draw won at the next kiss " + a[2] + "/" + b[2] + ", at the next cuddle " + a[3] + "/" + b[3] + "; drawn again " + PatchCounters()[kOsl]
                + "; verdict: " + (!fresh ? "SETUP" : n == 4 ? "BROKEN" : n == 0 ? "FIXED" : "WRONG");
        }

        static string OslStep(string what, Sim me)
        {
            CelebrityManager m = me.CelebrityManager;
            Sim other = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != me && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.InteractionQueue != null && s.SimDescription.IsValidDescription) { other = s; break; }
            FieldInfo tf = typeof(CelebrityManager).Assembly.GetType("Sims3.Gameplay.CelebritySystem.CelebrityUtil").GetField("sCelebrityDisgracefulActionData", kStaticAll);
            object table = tf == null ? null : tf.GetValue(null);
            object[] args = { DisgracefulActionType.Cheating, null };
            object row = table != null && (bool)table.GetType().GetMethod("TryGetValue").Invoke(table, args) ? args[1] : null;
            if (m == null || other == null || row == null || !me.IsSelectable || me.SimInRabbitHolePosture)
                return "celebrity manager " + (m != null) + ", a second grown Sim " + (other != null) + ", scandal table " + (row != null) + ", played " + me.IsSelectable
                    + ", in a building " + me.SimInRabbitHolePosture + "; verdict: SETUP";
            FieldInfo chance = row.GetType().GetField("Chance"), partner = typeof(SimDescription).GetField("mPartner", kInstAll), level = typeof(CelebrityManager).GetField("mLevel", kInstAll),
                cleared = typeof(CelebrityManager).GetField("mClearNameCooldown", kInstAll), ear = typeof(CelebrityManager).GetField("mDisgracefulActionEventListener", kInstAll);
            object p1 = partner.GetValue(me.SimDescription), p2 = partner.GetValue(other.SimDescription), lv = level.GetValue(m), cl = cleared.GetValue(m), q = sOslQueue.GetValue(m), ch = chance.GetValue(row);
            try
            {
                if (ear.GetValue(m) == null || !EventTracker.ContainsListener((EventListener)ear.GetValue(m)))
                    ((AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), m, typeof(CelebrityManager).GetMethod("RegisterForCelebrityEvents", kInstAll)))();
                partner.SetValue(me.SimDescription, me.SimDescription);  // any partner who is not the other Sim
                partner.SetValue(other.SimDescription, null);
                level.SetValue(m, (uint)1);
                cleared.SetValue(m, -1f);
                Lo22Zero(kOsl);
                if (what == "cuddle") return OslCuddles(m, me, other, row, chance);
                int won = OslWooHoo(m, me, other, row, chance, 1f, 0f);    // the first draw is won
                int asks = OslWooHoo(m, me, other, row, chance, 0f, 1f);   // the first is lost, every later one would be won
                int asked = OslWooHoo(m, other, me, row, chance, 0f, 1f);
                int next = OslWooHoo(m, me, other, row, chance, 1f, 1f);   // the next act draws again
                return "scandals: first draw won " + won + "; first draw lost, as the one who asks " + asks + ", as the one asked " + asked + "; next act, draw won " + next
                    + "; drawn again " + PatchCounters()[kOsl] + "; verdict: " + (won != 1 || next != 1 ? "SETUP" : asks == 1 && asked == 1 ? "BROKEN" : asks == 0 && asked == 0 ? "FIXED" : "WRONG");
            }
            finally
            {
                chance.SetValue(row, ch);
                partner.SetValue(me.SimDescription, p1);
                partner.SetValue(other.SimDescription, p2);
                level.SetValue(m, lv);
                cleared.SetValue(m, cl);
                sOslQueue.SetValue(m, q);
                sOslActs.Clear();
            }
        }

        public static object OneScandalCheck(string what) { return Lo22Check("onescandal", what, kOsl, OslStep); }
    }
}

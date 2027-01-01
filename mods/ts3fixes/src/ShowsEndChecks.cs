using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of ShowsEnd.cs (docs/12711). Real: EA's theatre and stadium, the lamps of the home lot, EA's methods that hold the bug. Forced: test Sims of our own,
    // who are given EA's order as their running one, a stage, a contest stand and a job of our own. Nobody of the family is touched; a venue with a show on is left alone.
    public static partial class Fixes
    {
        delegate string ShwCase(Sim me);
        delegate void ShwConv(ShowVenue.ShowTypes type);
        delegate bool ShwAsk(ref GreyedOutTooltipCallback tip);

        static readonly List<Sim> sShwSims = new List<Sim>();
        static readonly List<SimDescription> sShwDescs = new List<SimDescription>();
        static readonly List<GameObject> sShwThings = new List<GameObject>();
        static readonly List<Situation> sShwSits = new List<Situation>();
        static readonly List<Urnstone> sShwGraves = new List<Urnstone>();
        static readonly List<GrimReaperSituation.ReapSoul> sShwReaps = new List<GrimReaperSituation.ReapSoul>();
        static readonly Dictionary<LightGameObject, bool[]> sShwLit = new Dictionary<LightGameObject, bool[]>();
        static ShowStage sShwStage;
        static Lot sShwLot;
        static Household sShwHome;  // the elder's own

        static Sim ShwNpc(Service service, Vector3 where)
        {
            SimDescription d = Service.CreateSimDescription(service, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            Sim s = d == null ? null : service.CreateNpcSim(d, where);
            if (d != null) sShwDescs.Add(d);
            if (s != null) sShwSims.Add(s);
            return s;
        }

        static Stack<InteractionInstance> ShwRunning(Sim s) { return (Stack<InteractionInstance>)typeof(InteractionQueue).GetField("mRunningInteractions", kInstAll).GetValue(s.InteractionQueue); }

        // The Sim does this order now: Sim.CurrentInteraction is the head of the queue, and only while the head is active. Before the next wait ShwOut puts it back.
        static readonly Dictionary<Sim, bool> sShwActive = new Dictionary<Sim, bool>();
        static FieldInfo ShwQueue(string field) { return typeof(InteractionQueue).GetField(field, kInstAll); }

        static void ShwIn(Sim s, InteractionInstance i)
        {
            InteractionQueue q = s.InteractionQueue;
            sShwActive[s] = (bool)ShwQueue("mIsHeadInteractionActive").GetValue(q);
            ((List<InteractionInstance>)ShwQueue("mInteractionList").GetValue(q)).Insert(0, i);
            ShwQueue("mIsHeadInteractionActive").SetValue(q, true);
            ShwRunning(s).Push(i);
        }

        static void ShwOut(Sim s, InteractionInstance i)
        {
            if (!sShwActive.ContainsKey(s)) return;
            InteractionQueue q = s.InteractionQueue;
            ShwRunning(s).Pop();
            ((List<InteractionInstance>)ShwQueue("mInteractionList").GetValue(q)).Remove(i);
            ShwQueue("mIsHeadInteractionActive").SetValue(q, sShwActive[s]);
            sShwActive.Remove(s);
        }

        static void ShwEntered(InteractionInstance i)
        {
            FieldInfo f = typeof(InteractionInstance).GetField("mInteractionState", kInstAll);
            f.SetValue(i, Enum.Parse(f.FieldType, "StandardEntry"));
        }

        static object ShwCheck(string sw, string what, int slot, params object[] words)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                ShwCase run = null;
                for (int i = 0; i + 1 < words.Length; i += 2) if ((string)words[i] == what) run = (ShwCase)words[i + 1];
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += ShwClean();
                else if (run == null) line += "unknown word; verdict: SETUP";
                else if (me == null || me.Household == null || me.LotHome == null || PizzaDelivery.Instance == null) line += "no selected Sim with a home, or no pizza service; verdict: SETUP";
                else
                {
                    if (what == "force") for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += run(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static string ShwClean()
        {
            int n = 0, bad = 0;
            foreach (KeyValuePair<LightGameObject, bool[]> p in sShwLit) try { if (!p.Key.HasBeenDestroyed) { p.Key.SwitchLight(p.Value[1], false); p.Key.UserControlled = p.Value[0]; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (Situation s in sShwSits) try { if (!s.SituationExited) s.Exit(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            try { foreach (SimDescription d in sShwDescs) if (sShwHome != null && d.Household == sShwHome) { sShwHome.Remove(d); break; } } catch (ResetException) { throw; } catch (Exception) { bad++; }  // empty, it goes
            foreach (GameObject o in sShwThings) try { if (!o.HasBeenDestroyed) { o.Destroy(); n++; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (Sim s in sShwSims) try { if (!s.HasBeenDestroyed) { s.Destroy(); n++; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (SimDescription d in sShwDescs) try { MiniSimDescription.RemoveMSD(d.SimDescriptionId); if (d.IsValidDescription) { d.Dispose(); n++; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sShwLit.Clear(); sShwSits.Clear(); sShwThings.Clear(); sShwSims.Clear(); sShwDescs.Clear(); sShwGraves.Clear(); sShwReaps.Clear();
            sShwStage = null; sShwLot = null; sShwHome = null;
            return "taken away " + n + ", failed " + bad;
        }

        // ---- showends ------------------------------------------------------------------------------------------------

        static bool ShwMay(ShowVenue v)
        {
            GreyedOutTooltipCallback tip = null;
            return ((ShwAsk)Bind(typeof(ShwAsk), v, v.GetType().GetMethod("PerformConcertAllowed", kInstAll)))(ref tip);  // bind-ok
        }

        // 0 busy, 1 hangs, 2 set free, 3 a running show was ended (or something else went wrong)
        static int ShwVenueCase(ShowVenue v, Sim performer, List<string> say)
        {
            string name = v is Theatre ? "theatre" : "stadium";
            ShowVenue.ShowTypes was = ShwType(v);
            if (ShwPlayers(was)) { say.Add(name + " busy with " + was + ", left alone"); return 0; }
            if (v is Stadium && Sims3.Gameplay.Careers.ProSports.IsTodayGameDay()) { say.Add(name + ": game day, left alone"); return 0; }
            ShowVenue.PerformConcert order = new ShowVenue.PerformConcert();
            order.Actor = performer;
            order.Target = v;
            bool kept, onTheWay, free;
            try
            {
                ((ShwVoid)Bind(typeof(ShwVoid), v, v.GetType().GetMethod("StartPlayerConcert", kInstAll)))();
                if (ShwType(v) != ShowVenue.ShowTypes.kPlayerConcert) { say.Add(name + ": the concert did not start"); return 3; }
                ShwIn(performer, order);
                try
                {
                    ShwEntered(order);
                    ShwMay(v);
                    kept = ShwType(v) == ShowVenue.ShowTypes.kPlayerConcert;
                }
                finally { ShwOut(performer, order); }
                if (!kept) { say.Add(name + ": a running concert was ended"); return 3; }
                // the performer was reset: EA's End call never comes. The next one has his order and is on his way.
                FieldInfo f = typeof(InteractionInstance).GetField("mInteractionState", kInstAll);
                f.SetValue(order, Enum.ToObject(f.FieldType, 0));
                ShwIn(performer, order);
                try { ShwMay(v); onTheWay = ShwType(v) == ShowVenue.ShowTypes.kNoShow; } finally { ShwOut(performer, order); }
                ShwMay(v);
                free = ShwType(v) == ShowVenue.ShowTypes.kNoShow;
            }
            finally { if (ShwPlayers(ShwType(v))) ((ShwVoid)Bind(typeof(ShwVoid), v, v is Stadium ? sShwEndS : sShwEndT))(); }
            say.Add(name + ": running concert kept " + kept + ", free again for the next performer " + onTheWay + ", after that " + free);
            return !onTheWay && !free ? 1 : onTheWay && free ? 2 : 3;
        }

        // The same for a psychic convention, with the performer's job: it is put in only for this step and nobody else reads it.
        static int ShwConventionCase(Theatre v, Sim performer, List<string> say)
        {
            if (ShwType(v) != ShowVenue.ShowTypes.kNoShow || performer.CareerManager == null) { say.Add("convention: theatre busy or performer without a career manager, left alone"); return 0; }
            FieldInfo job = typeof(CareerManager).GetField("mJob", kInstAll);
            object before = job.GetValue(performer.CareerManager);
            FortuneTellerCareer career = (FortuneTellerCareer)FormatterServices.GetUninitializedObject(typeof(FortuneTellerCareer));
            ShowVenue.HoldPsychicConvention order = new ShowVenue.HoldPsychicConvention();
            order.Actor = performer;
            order.Target = v;
            bool kept, free, work;
            try
            {
                job.SetValue(performer.CareerManager, career);
                ((ShwConv)Bind(typeof(ShwConv), v, typeof(Theatre).GetMethod("StartPlayerConvention", kInstAll)))(ShowVenue.ShowTypes.kPsychicConvention);  // bind-ok
                career.IsHostingConvention = true;
                if (ShwType(v) != ShowVenue.ShowTypes.kPsychicConvention || !ReferenceEquals(performer.OccupationAsCareer, career)) { say.Add("convention: it did not start"); return 3; }
                ShwIn(performer, order);
                try { ShwEntered(order); ShwMay(v); kept = ShwType(v) == ShowVenue.ShowTypes.kPsychicConvention && career.IsHostingConvention; } finally { ShwOut(performer, order); }
                if (!kept) { say.Add("convention: a running one was ended"); return 3; }
                ShwMay(v);  // the performer was reset
                free = ShwType(v) == ShowVenue.ShowTypes.kNoShow;
                work = !career.IsHostingConvention;
            }
            finally
            {
                job.SetValue(performer.CareerManager, before);
                if (ShwPlayers(ShwType(v))) ((ShwVoid)Bind(typeof(ShwVoid), v, sShwEndC))();
            }
            say.Add("convention: running one kept " + kept + ", free again " + free + ", performer's job goes on " + work);
            return !free && !work ? 1 : free && work ? 2 : 3;
        }

        // A film, play or show of the town that is on is only a mark here: it is taken away for the check and put back in the same call.
        static void ShwVenue(ShowVenue v, Sim performer, int[] n, List<string> say)
        {
            FieldInfo f = v is Theatre ? sShwTheatre : sShwStadium;
            object was = f.GetValue(v);
            bool own = ShwPlayers((ShowVenue.ShowTypes)was);
            try
            {
                if (!own) f.SetValue(v, ShowVenue.ShowTypes.kNoShow);
                n[ShwVenueCase(v, performer, say)]++;
                if (v is Theatre) n[ShwConventionCase((Theatre)v, performer, say)]++;
            }
            finally { if (!own) f.SetValue(v, was); }
        }

        static string ShwMake(Sim me) { Sim s = ShwNpc(PizzaDelivery.Instance, me.LotHome.EntryPoint()); return "performer " + (s != null) + ", ready " + (s != null); }

        static string ShwForce(Sim me)
        {
            if (sShwSims.Count == 0 || sShwSims[0].HasBeenDestroyed) return "no test performer (run make first); verdict: SETUP";
            List<string> say = new List<string>();
            int[] n = new int[4];
            foreach (Theatre v in Sims3.Gameplay.Queries.GetObjects<Theatre>()) ShwVenue(v, sShwSims[0], n, say);
            foreach (Stadium v in Sims3.Gameplay.Queries.GetObjects<Stadium>()) ShwVenue(v, sShwSims[0], n, say);
            return (say.Count == 0 ? "no theatre and no stadium in this town" : string.Join("; ", say.ToArray())) + "; verdict: " + (n[3] > 0 || (n[1] > 0 && n[2] > 0) ? "WRONG" : n[1] > 0 ? "BROKEN" : n[2] > 0 ? "FIXED" : "SETUP");
        }

        public static object ShowEndsCheck(string what) { return ShwCheck("showends", what, kShw, "make", new ShwCase(ShwMake), "force", new ShwCase(ShwForce)); }

        // ---- filmseen ------------------------------------------------------------------------------------------------

        // EA's line after the show, for a Sim with this reason to leave. Did she get one of the two film moodlets?
        static bool FlsFilm(Sim s, ExitReason why)
        {
            ShowVenue.AttendShow order = new ShowVenue.AttendShow();
            order.Actor = s;
            s.BuffManager.RemoveElement(BuffNames.SawAGreatGenreMovie);
            s.BuffManager.RemoveElement(BuffNames.SawATerribleGenreMovie);
            s.ClearExitReasons();
            ShwIn(s, order);
            try
            {
                s.AddExitReason(why);
                ShowVenue.ApplyMovieBuff(ShowVenue.MovieGenres.Comedy, s);
                return s.BuffManager.HasElement(BuffNames.SawAGreatGenreMovie) || s.BuffManager.HasElement(BuffNames.SawATerribleGenreMovie);
            }
            finally { ShwOut(s, order); s.ClearExitReasons(); }
        }

        static string FlsForce(Sim me)
        {
            if (sShwSims.Count == 0 || sShwSims[0].HasBeenDestroyed) return "no test Sim (run make first); verdict: SETUP";
            Sim s = sShwSims[0];
            bool seen = FlsFilm(s, ExitReason.StageComplete), ended = FlsFilm(s, ExitReason.Finished), left = FlsFilm(s, ExitReason.UserCanceled);
            return "moodlet of the film: seen to the end " + seen + ", sent home at the end " + ended + ", called out of the cinema " + left
                + "; verdict: " + (!seen ? "SETUP" : !ended ? "WRONG" : left ? "BROKEN" : "FIXED") + (seen ? "" : " (University Life is needed for the moodlet)");
        }

        public static object FilmSeenCheck(string what) { return ShwCheck("filmseen", what, kFls, "make", new ShwCase(ShwMake), "force", new ShwCase(FlsForce)); }

        // ---- contestbuzzer ------------------------------------------------------------------------------------------

        static string CbzMake(Sim me)
        {
            for (int i = 0; i < 4; i++) ShwNpc(PizzaDelivery.Instance, me.LotHome.EntryPoint());
            // any model will do: nobody walks to it
            GameObject stand = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, sCbzStand.FullName, null) as GameObject;
            if (stand != null && stand.GetType() != sCbzStand) { stand.Destroy(); stand = null; }
            if (stand != null) { sShwThings.Add(stand); stand.SetPosition(me.LotHome.EntryPoint()); stand.AddToWorld(); }
            return "eaters " + sShwSims.Count + ", stand " + (stand != null) + ", ready " + (stand != null && sShwSims.Count == 4);
        }

        static string CbzForce(Sim me)
        {
            GameObject stand = sShwThings.Count == 0 ? null : sShwThings[0];
            FieldInfo state = sCbzStand.GetField("CurrentContestState", kInstAll);
            if (stand == null || stand.HasBeenDestroyed || sShwSims.Count < 4) return "stand " + (stand != null) + ", eaters " + sShwSims.Count + " (run make first); verdict: SETUP";
            // the last moment before the buzzer: 1 has eaten all the time, 2 has won, 3 was sick and is done, 4 has just been called away by the player
            string[] end = new string[] { "NotFinishByTimer", "Winner", "Vomit", "NotFinishByTimer" };
            float[] whole = new float[] { 60f, 30f, 50f, 60f }, passed = new float[] { 59.7f, 59.7f, 50.2f, 59.7f };
            object[] order = new object[4];
            int[] before = new int[4];
            bool[] tickets = new bool[4];
            Sim[] table = new Sim[4];
            try
            {
                for (int i = 0; i < 4; i++)
                {
                    Sim s = table[i] = sShwSims[i];
                    order[i] = Activator.CreateInstance(sCbzEat, true);
                    sCbzState.SetValue(order[i], Enum.Parse(sCbzState.FieldType, end[i]));
                    sCbzFor.SetValue(order[i], whole[i]);
                    sCbzPassed.SetValue(order[i], passed[i]);
                    s.ClearExitReasons();
                    if (i == 3) s.AddExitReason(ExitReason.UserCanceled);
                    before[i] = s.SimDescription.NumberOfEatingContestsParticpatedIn;
                    ShwIn(s, (InteractionInstance)order[i]);
                }
                sCbzEaters.SetValue(stand, table);
                state.SetValue(stand, Enum.Parse(state.FieldType, "Active"));
                ((ShwVoid)Bind(typeof(ShwVoid), stand, sCbzStand.GetMethod("EndContest", kInstAll)))();  // bind-ok
                // EA's own question before it gives tickets to a Sim at the end of ParticipateInContest.Run
                for (int i = 0; i < 4; i++) tickets[i] = (float)sCbzPassed.GetValue(order[i]) >= (float)sCbzFor.GetValue(order[i]);
            }
            finally { for (int i = 0; i < 4; i++) if (order[i] != null) { ShwOut(sShwSims[i], (InteractionInstance)order[i]); sShwSims[i].ClearExitReasons(); } }
            bool ended = state.GetValue(stand).ToString() == "Ended";
            int more = sShwSims[0].SimDescription.NumberOfEatingContestsParticpatedIn - before[0];
            return "buzzer " + ended + "; tickets: ate until the buzzer " + tickets[0] + ", winner " + tickets[1] + ", was sick " + tickets[2] + ", called away " + tickets[3] + "; contests counted for the first " + more
                + "; verdict: " + (!ended ? "SETUP" : !tickets[1] || !tickets[2] || tickets[3] ? "WRONG" : !tickets[0] && more == 0 ? "BROKEN" : tickets[0] && more == 1 ? "FIXED" : "WRONG");
        }

        public static object ContestBuzzerCheck(string what) { return ShwCheck("contestbuzzer", what, kCbz, "make", new ShwCase(CbzMake), "force", new ShwCase(CbzForce)); }

        // ---- showlamps ----------------------------------------------------------------------------------------------

        static string SlpMake(Sim me)
        {
            sShwStage = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98D191, 0x319E4F1D, 0x58000000)) as ShowStage;  // Showtime's small stage
            if (sShwStage == null) return "no stage (Showtime is not installed), ready False";
            sShwThings.Add(sShwStage);
            Vector3 pos = me.LotHome.GetCenterPosition(), fwd = Vector3.UnitZ;
            bool room = GlobalFunctions.FindGoodLocationNearby(sShwStage, ref pos, ref fwd) && LotManager.GetLotAtPoint(pos) == me.LotHome;
            if (!room) pos = me.LotHome.GetCenterPosition();  // only its lot counts here
            sShwStage.SetPosition(pos);
            sShwStage.AddToWorld();
            return "stage True, room for it " + room + ", ready " + (sShwStage.LotCurrent == me.LotHome);
        }

        // EA's lamp lines of a show (ShowStage.PerformShow and the DJ's show) around EA's own events
        static void SlpShow(LightGameObject[] lamps, bool brokenOff)
        {
            sShwStage.PostEvent(ShowEventType.kShowStart);
            foreach (LightGameObject l in lamps) l.SwitchLight(false, true);
            if (brokenOff) { sShwStage.PostEvent(ShowEventType.kShowErrorReset); return; }
            sShwStage.PostEvent(ShowEventType.kShowEnd);
            foreach (LightGameObject l in lamps) l.SwitchLight(true, false);
            sShwStage.PostEvent(ShowEventType.kShowCleanup);
        }

        // A lamp that listens to the switch. Fireplaces and fire pits are lamps for EA too, but most of them do nothing at SwitchLight, and the others would be lit.
        static LightGameObject[] SlpLamps(Lot lot)
        {
            List<LightGameObject> m = new List<LightGameObject>();
            foreach (LightGameObject l in Sims3.Gameplay.Queries.GetObjects<LightGameObject>(lot))
            {
                if (l is Sims3.Gameplay.Objects.Fireplaces.Fireplace) continue;
                if (!sShwLit.ContainsKey(l)) sShwLit[l] = new bool[] { l.UserControlled, l.IsLightOn() };
                l.UserControlled = false;
                l.SwitchLight(false, true);
                if (l.CurrentlyBeingControlled()) m.Add(l);
            }
            return m.ToArray();
        }

        static string SlpForce(Sim me)
        {
            if (sShwStage == null || sShwStage.HasBeenDestroyed || sShwStage.LotCurrent != me.LotHome) return "no stage on the home lot (run make first); verdict: SETUP";
            LightGameObject[] lamps = SlpLamps(me.LotHome);
            if (lamps.Length < 2) return "lamps on the home lot that can be switched: " + lamps.Length + ", two are needed; verdict: SETUP";
            bool[] auto = new bool[2];
            bool hand = true;
            for (int i = 0; i < 2; i++)
            {
                foreach (LightGameObject l in lamps) l.UserControlled = false;
                lamps[1].SwitchLight(true, true);  // the one the player has set
                SlpShow(lamps, i == 1);
                auto[i] = !lamps[0].CurrentlyBeingControlled();
                hand &= lamps[1].CurrentlyBeingControlled();
            }
            return "automatic lamp: automatic after a show " + auto[0] + ", after a show that was broken off " + auto[1] + "; lamp set by hand still so " + hand + "; lamps " + lamps.Length
                + "; verdict: " + (!hand || auto[0] != auto[1] ? "WRONG" : auto[0] ? "FIXED" : "BROKEN");
        }

        public static object ShowLampsCheck(string what) { return ShwCheck("showlamps", what, kSlp, "make", new ShwCase(SlpMake), "force", new ShwCase(SlpForce)); }

        // ---- firebystander ------------------------------------------------------------------------------------------

        static string FbyMake(Sim me)
        {
            sShwLot = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == me.LotHome || l.IsWorldLot || l.IsDivingLot || LotManager.GetLotAtPoint(l.EntryPoint()) != l || l.IsFireOnLot() || GrimReaper.Instance == null || GrimReaper.Instance.IsServiceRequested(l) || GrimReaper.Instance.IsAnySimAssignedToLot(l)) continue;
                bool dead = false;
                foreach (Sim s in LotManager.Actors) if (s != null && s.LotCurrent == l && s.SimDescription != null && s.SimDescription.DeathStyle != SimDescription.DeathType.None) dead = true;
                if (!dead) { sShwLot = l; break; }
            }
            Sim by = sShwLot == null ? null : ShwNpc(PizzaDelivery.Instance, sShwLot.EntryPoint());
            if (by != null) by.SetPosition(sShwLot.EntryPoint());
            return "another quiet lot " + (sShwLot != null) + ", bystander " + (by != null) + ", ready " + (by != null && by.LotCurrent == sShwLot);
        }

        // EA's end of a job on this lot. Is Death on his way afterwards?
        static bool FbyJob(Lot lot, bool trappedDied)
        {
            FireFightingJob job = (FireFightingJob)FormatterServices.GetUninitializedObject(typeof(FireFightingJob));
            GC.SuppressFinalize(job);
            JobCreationSpec spec = (JobCreationSpec)FormatterServices.GetUninitializedObject(typeof(JobCreationSpec));
            spec.mLot = lot;
            typeof(Job).GetField("Specification", kInstAll).SetValue(job, spec);
            foreach (string a in new string[] { "mEarthquakeAlarm", "mSendCompletedFireTaskAlarm" }) typeof(FireFightingJob).GetField(a, kInstAll).SetValue(job, AlarmHandle.kInvalidHandle);
            typeof(FireFightingJob).GetField("bSimHasDied", kInstAll).SetValue(job, trappedDied);
            try
            {
                ((ShwVoid)Bind(typeof(ShwVoid), job, typeof(FireFightingJob).GetMethod("CleanUpJob", kInstAll)))();  // bind-ok
                return GrimReaper.Instance.IsServiceRequested(lot);
            }
            finally { GrimReaper.Instance.ClearServiceForLot(lot); }  // in the same step: Death does not set out
        }

        static string FbyForce(Sim me)
        {
            if (sShwLot == null || sShwSims.Count == 0 || sShwSims[0].HasBeenDestroyed || GrimReaper.Instance == null) return "no lot, no test Sim or no Death (run make first); verdict: SETUP";
            if (ActiveFireFighter.sActiveJob != null) return "a real firefighter job is on; verdict: SETUP";
            Sim by = sShwSims[0];
            by.SetPosition(sShwLot.EntryPoint());
            if (by.LotCurrent != sShwLot) return "the test Sim is not on the lot; verdict: SETUP";
            bool nobody = FbyJob(sShwLot, false), bystander, trapped;
            by.SimDescription.SetDeathStyle(SimDescription.DeathType.Burn, false);
            try { bystander = FbyJob(sShwLot, false); trapped = FbyJob(sShwLot, true); }
            finally { by.SimDescription.SetDeathStyle(SimDescription.DeathType.None, false); }
            return "Death comes after the job: nobody died " + nobody + ", a trapped Sim died " + trapped + ", a bystander died " + bystander
                + "; verdict: " + (nobody || !trapped ? "WRONG" : bystander ? "FIXED" : "BROKEN");
        }

        public static object FireBystanderCheck(string what) { return ShwCheck("firebystander", what, kFby, "make", new ShwCase(FbyMake), "force", new ShwCase(FbyForce)); }

        // ---- deathwaits ---------------------------------------------------------------------------------------------

        // Graves 1 and 2: two strangers, reaped and gone. Grave 3: an elder under water, still there. Then Death and a challenger.
        static string DwtMake(Sim me)
        {
            sShwGraves.Clear(); sShwReaps.Clear();
            Vector3 at = me.LotHome.EntryPoint();
            for (int i = 0; i < 3; i++)
            {
                Sim s = ShwNpc(PizzaDelivery.Instance, at);
                if (s == null) return "no test Sim, ready False";
                s.SimDescription.SetDeathStyle(i == 2 ? SimDescription.DeathType.OldAge : SimDescription.DeathType.Starve, false);
                if (i == 2)
                {
                    // a household of her own: EA looks there for children who are left alone
                    if (s.SimDescription.Household != null) s.SimDescription.Household.Remove(s.SimDescription);
                    sShwHome = Household.Create();
                    sShwHome.Add(s.SimDescription);
                }
                Urnstone u = Urnstone.CreateGrave(s.SimDescription, false, true);
                if (u == null) return "no grave, ready False";
                sShwThings.Add(u);
                sShwGraves.Add(u);
                u.SetPosition(at);
                u.AddToWorld();
                GrimReaperSituation.ReapSoul r = i == 2 ? new GrimReaperSituation.ReapSoulDiving() : new GrimReaperSituation.ReapSoul();
                r.Target = s;
                sDwtGrave.SetValue(r, u);
                typeof(GrimReaperSituation.ReapSoul).GetField("mWasMemberOfActiveHousehold", kInstAll).SetValue(r, false);  // strangers, as EA's Run finds out
                sShwReaps.Add(r);
                if (i < 2) s.Destroy();
            }
            return "graves " + sShwGraves.Count + ", Death's service " + (GrimReaper.Instance != null) + ", ready " + (GrimReaper.Instance != null);
        }

        static void DwtTime(int i) { ((ShwVoid)Bind(typeof(ShwVoid), sShwReaps[i], sDwtHandle))(); }  // bind-ok. EA's alarm five minutes after a reaping

        static string DwtForce(Sim me)
        {
            if (sShwGraves.Count < 3 || GrimReaper.Instance == null) return "graves " + sShwGraves.Count + " (run make first); verdict: SETUP";
            Sim death = ShwNpc(GrimReaper.Instance, me.LotHome.EntryPoint()), rival = ShwNpc(PizzaDelivery.Instance, me.LotHome.EntryPoint()), elder = sShwReaps[2].Target;
            if (death == null || rival == null || elder == null || elder.HasBeenDestroyed) return "no Death, no challenger or no elder; verdict: SETUP";
            GrimReaperSituation s = new GrimReaperSituation(GrimReaper.Instance, me.LotHome, death, 0);
            sShwSits.Add(s);
            // this Death stays away: without the alarm EA's scene with him never begins
            GrimReaperSituation.WaitToAppear wait = s.Child as GrimReaperSituation.WaitToAppear;
            if (wait == null) { s.Exit(); return "Death is not waiting to appear; verdict: SETUP"; }
            FieldInfo alarm = typeof(GrimReaperSituation.WaitToAppear).GetField("mAlarmHandle", kInstAll);
            AlarmManager.Global.RemoveAlarm((AlarmHandle)alarm.GetValue(wait));
            alarm.SetValue(wait, AlarmHandle.kInvalidHandle);
            for (int i = 0; i < 3; i++) { sDwtSit.SetValue(sShwReaps[i], s); sShwReaps[i].Actor = death; }
            // the elder: EA's end of the reaping, then EA's own question "is this a dead Sim to reap?"
            Lot lot = elder.LotCurrent;
            SimDescription last = lot == null ? null : lot.LastDiedSim;
            int deaths = lot == null ? 0 : lot.NumDeathsOnLot;
            float score = 0f;
            bool first = s.VerifyDeadSim(elder, ref score), again;
            try
            {
                ((ShwVoid)Bind(typeof(ShwVoid), sShwReaps[2], typeof(GrimReaperSituation.ReapSoul).GetMethod("FinalizeDeath", kInstAll)))();  // bind-ok
                again = s.VerifyDeadSim(elder, ref score);
            }
            finally { if (lot != null) { lot.LastDiedSim = last; lot.NumDeathsOnLot = deaths; } }
            // the strangers: a match is on for the first, nothing for the second
            s.LastGraveCreated = sShwGraves[0];
            s.ChessOpponent = rival;
            DwtTime(0);
            DwtTime(1);
            return "elder under water: to be reaped before " + first + ", afterwards again " + again + "; the two graves' time is over, a match is on for the first; verdict: " + (!first ? "SETUP" : again ? "BROKEN" : "FIXED");
        }

        static string DwtLook(Sim me)
        {
            if (sShwGraves.Count < 3 || sShwSits.Count == 0) return "no graves (run make and force first); verdict: SETUP";
            bool kept = !sShwGraves[0].HasBeenDestroyed && sShwGraves[0].DeadSimsDescription != null && sShwGraves[0].DeadSimsDescription.IsValidDescription, other = !sShwGraves[1].HasBeenDestroyed;
            if (kept)
            {
                // the match is lost: EA's time once to fade, once to go
                GrimReaperSituation s = (GrimReaperSituation)sShwSits[0];
                s.ChessOpponent = null;
                s.LastGraveCreated = null;
                DwtTime(0);
                DwtTime(0);
            }
            return "grave of the one a match is played for: still there " + kept + "; other stranger's grave " + other + "; verdict: " + (other ? "WRONG" : kept ? "FIXED" : "BROKEN");
        }

        static string DwtEnd(Sim me) { return sShwGraves.Count < 3 ? "no graves; verdict: SETUP" : "match over: first grave gone " + sShwGraves[0].HasBeenDestroyed; }

        public static object DeathWaitsCheck(string what) { return ShwCheck("deathwaits", what, kDwt, "make", new ShwCase(DwtMake), "force", new ShwCase(DwtForce), "look", new ShwCase(DwtLook), "end", new ShwCase(DwtEnd)); }
    }
}

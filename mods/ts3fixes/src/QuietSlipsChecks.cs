using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.MinorPets;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;
using Sims3.UI.CAS;
using ActiveCareer = Sims3.Gameplay.ActiveCareer.ActiveCareer;

namespace Ts3Fixes
{
    // Harness checks of QuietSlips.cs (docs/12681). Real: EA's own methods make every outcome. Forced: no real save and load (EA's step of a load for a sound
    // is called), the career, the letter's three Sims, the line at the dartboard, and the place a Sim cannot walk to. Test game only, never saved.
    public static partial class Fixes
    {
        delegate string QsStep(string what, Sim me);
        delegate void QsSpeak(StateMachineClient smc, IEvent e);
        delegate void QsThrow(Sim thrower, Dartboard.ThrowResult r);
        delegate bool QsAnswer(out IMiniSimDescription writer, out IMiniSimDescription receiver);
        delegate void QsStates(Sim actor, StateMachineClient smc, WatchReactions r);

        sealed class QsEvent : IEvent
        {
            public uint EventType { get { return 0; } }
            public uint EventSubType { get { return 0; } }
            public uint EventId { get { return 1014; } }  // the bird squawks while it idles
            public string EventMessage { get { return ""; } }
        }

        static readonly List<GameObject> sQsMade = new List<GameObject>();
        static Sim sQsWho, sQsMean, sQsParty, sQsComic;
        static bool sQsStill;
        static MinorPetBirdLarge sQsBird;
        static Dartboard sQsBoard;
        static InteractionInstance sQsAsked;
        static int sQsPhase, sQsTries;
        static bool sQsCut, sQsFull, sQsReached;
        static string sQsText = "", sQsAt = "";
        static Vector3 sQsFar, sQsNear;

        static Sim QsWho()
        {
            if (sQsWho != null && !sQsWho.HasBeenDestroyed) return sQsWho;
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null) return null;
            sQsWho = a.IsHuman && a.SimDescription.YoungAdultOrAbove && a.LotCurrent == a.LotHome ? a : null;
            if (sQsWho == null)
                foreach (Sim s in a.Household.Sims)
                    if (s != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotCurrent == s.LotHome) { sQsWho = s; break; }
            return sQsWho;
        }

        static object QsCheck(string sw, string what, int slot, QsStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = QsWho();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") { line += QsClean(me); sQsWho = null; }
                else if (me == null || me.LotHome == null) line += "no grown Sim of the family at home; verdict: SETUP";
                else line += step(what, me);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + ", at " + sQsAt + QsTrace(ex) + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        // The two innermost methods of an error.
        static string QsTrace(Exception ex)
        {
            string s = ex.StackTrace;
            if (s == null) return "";
            string[] a = s.Replace("\r", "").Split('\n');
            return " [" + a[0].Trim() + (a.Length > 1 ? " | " + a[1].Trim() : "") + "]";
        }

        // Why the game does not let an order into the queue.
        static string QsWhy(InteractionInstance i, Sim s)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult r = i.InteractionDefinition.Test(ref p, ref tip);
            return " (" + r + (tip == null ? "" : ", " + tip()) + ", orders " + s.InteractionQueue.Count + ")";
        }

        static void QsZero(int slot) { int[] c = PatchCounters(); for (int i = 0; i < 3; i++) c[slot + i] = 0; }

        static string QsClean(Sim me)
        {
            int n = 0;
            if (sQsAsked != null && me != null && me.InteractionQueue != null && me.InteractionQueue.HasInteraction(sQsAsked)) me.InteractionQueue.CancelAllInteractions();
            sQsAsked = null;
            foreach (GameObject o in sQsMade) if (o != null && !o.HasBeenDestroyed) { o.Destroy(); n++; }
            sQsMade.Clear();
            sQsMean = sQsParty = sQsComic = null;
            sQsBird = null;
            sQsBoard = null;
            sQsPhase = 0;
            if (sQsStill && me != null && !me.HasBeenDestroyed) me.Autonomy.DecrementAutonomyDisabled();
            sQsStill = false;
            return "objects taken away " + n;
        }

        static void QsHold(Sim me)
        {
            if (sQsStill) return;
            me.Autonomy.IncrementAutonomyDisabled();
            sQsStill = true;
        }

        // A stranger with one trait or none, who does nothing by herself.
        static Sim QsNpc(Sim near, TraitNames trait)
        {
            if (PizzaDelivery.Instance == null) return null;
            SimDescription d = Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            d.TraitManager.RemoveAllElements();
            if (trait != TraitNames.Unknown) d.TraitManager.AddElement(trait);
            Sim s = PizzaDelivery.Instance.CreateNpcSim(d, near.Position);
            if (s == null) return null;
            sQsMade.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        // ---- onceding

        static string QsDingStep(string what, Sim me)
        {
            if (what == "make")
            {
                QsClean(me);
                sQsBird = MinorPet.Make(MinorPetSpecies.BirdCockatoo, false, false) as MinorPetBirdLarge;  // Pets
                if (sQsBird != null)
                {
                    sQsMade.Add(sQsBird);
                    sQsBird.SetPosition(me.Position);
                    sQsBird.AddToWorld();
                }
                return "bird made " + (sQsBird != null);
            }
            if (what == "near")  // a sound is given a number only within earshot
            {
                foreach (StoveExpensiveV2 s in Sims3.Gameplay.Queries.GetObjects<StoveExpensiveV2>()) if (s.InWorld && s.ActorsUsingMe.Count == 0) { s.SetPosition(sQsBird == null ? me.Position : sQsBird.Position); return "stove near the bird True"; }
                return "no free expensive stove; verdict: SETUP";
            }
            StoveExpensiveV2 stove = null;
            foreach (StoveExpensiveV2 s in Sims3.Gameplay.Queries.GetObjects<StoveExpensiveV2>()) if (s.InWorld && s.ActorsUsingMe.Count == 0) { stove = s; break; }
            if (stove == null) return "no free expensive stove; verdict: SETUP";
            QsZero(kQsDing);
            stove.FoodDone(null);
            Sound ding = (Sound)sQsDing.GetValue(stove), phrase = null;
            if (sQsBird != null)
            {
                FieldInfo talk = typeof(MinorPetBirdLarge).GetField("mCurrentSpeechType", kInstAll);
                talk.SetValue(sQsBird, MinorPetBirdLarge.SpeechType.Squawk);  // a new bird has not said anything yet
                ((QsSpeak)Bind(typeof(QsSpeak), sQsBird, typeof(MinorPetBirdLarge).GetMethod("SpeechEventHandler", kInstAll)))(null, new QsEvent());
                phrase = (Sound)sQsPhrase.GetValue(sQsBird);
            }
            if (ding == null || !ding.IsPlaying() || sQsBird != null && (phrase == null || !phrase.IsPlaying())) return "the game gave no sound number: stove " + (ding == null ? "no sound" : ding.IsPlaying().ToString()) + ", bird " + (sQsBird == null ? "none" : phrase == null ? "no sound" : phrase.IsPlaying().ToString())
                    + ", distance " + (me.Position - stove.Position).Length().ToString("0") + "; verdict: SETUP";
            // what a load leaves: the sounds are gone, the numbers are there, and the game's own step starts both again.
            Audio.StopObjectSound(stove.ObjectId, (uint)typeof(Sound).GetField("mHandle", kInstAll).GetValue(ding));
            ding.PersistPostLoad();
            bool again = ding.IsPlaying(), again2 = false;
            if (phrase != null)
            {
                Audio.StopObjectSound(sQsBird.ObjectId, (uint)typeof(Sound).GetField("mHandle", kInstAll).GetValue(phrase));
                phrase.PersistPostLoad();
                again2 = phrase.IsPlaying();
            }
            QsLoaded(null, null);
            bool d1 = ding.IsPlaying(), d2 = phrase != null && phrase.IsPlaying(), well = again && (phrase == null || again2);
            ding.Stop();
            if (phrase != null) phrase.Stop();
            return "the game's load starts them again: stove " + again + ", bird " + (phrase == null ? "none in this game" : again2.ToString()) + "; still heard after the step: stove " + d1 + ", bird " + d2
                + "; verdict: " + (!well ? "SETUP" : d1 && (phrase == null || d2) ? "BROKEN" : !d1 && !d2 ? "FIXED" : "WRONG");
        }

        // ---- admiredone

        static string QsAskMirror(Sim me)
        {
            Mirror m = null;
            foreach (Mirror x in Sims3.Gameplay.Queries.GetObjects<Mirror>()) if (x.LotCurrent == me.LotCurrent && !x.InUse && !(x is MagicMirror)) { m = x; if (!x.FaceMirror) break; }
            if (m == null) return "False (no free mirror)";
            InteractionDefinition d = (InteractionDefinition)typeof(Mirror).GetNestedType("AdmireSelf", kQsNest).GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
            me.BuffManager.RemoveElement(BuffNames.IAmBeautiful);
            sQsAsked = d.CreateInstance(m, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            return me.InteractionQueue.Add(sQsAsked) ? "True" : "False" + QsWhy(sQsAsked, me);
        }

        static string QsAdmireStep(string what, Sim me)
        {
            if (what == "make")
            {
                QsClean(me);
                QsZero(kQsAdmire);
                sQsTries = 0;
                sQsCut = sQsFull = false;
                sQsParty = QsNpc(me, TraitNames.Snob);  // the game offers it to snobs only
                if (sQsParty != null) sQsParty.GreetSimOnLot(me.LotHome);
                return "ready " + (sQsParty != null && sQsParty.HasTrait(TraitNames.Snob));
            }
            me = sQsParty;
            if (me == null || me.HasBeenDestroyed) return "nothing was set up; verdict: SETUP";
            if (sQsPhase == 0)
            {
                me.InteractionQueue.CancelAllInteractions();
                string asked = QsAskMirror(me);
                if (asked == "True") sQsPhase = 1;
                return "sent to the mirror " + asked;
            }
            bool gone = !me.InteractionQueue.HasInteraction(sQsAsked), has = me.BuffManager.HasElement(BuffNames.IAmBeautiful), stood = sQsAsked.StandardEntryCalled;
            if (sQsPhase == 1)
            {
                if (!gone && !stood) return "on the way to the mirror";
                if (gone)
                {
                    sQsReached = stood;
                    if (++sQsTries > 3) return "the order ended by itself, reached the mirror " + stood + "; verdict: SETUP";
                    return "ended before it could be cancelled, asked again " + QsAskMirror(me);
                }
                if (has) return "the moodlet is there already; verdict: SETUP";
                me.InteractionQueue.CancelInteraction(sQsAsked, false);
                sQsPhase = 2;
                return "cancelled at the mirror";
            }
            if (!gone) return sQsPhase == 2 ? "stepping away" : "admiring to the end";
            if (sQsPhase == 2)
            {
                sQsCut = has;
                sQsPhase = 3;
                return "first one over, second one asked " + QsAskMirror(me);
            }
            if (sQsPhase == 3) { sQsFull = has; sQsReached = stood; sQsPhase = 4; }
            return "moodlet after a cancelled look " + sQsCut + ", after a whole one " + sQsFull + ", reached the mirror " + sQsReached + "; verdict: " + (!sQsReached ? "SETUP" : !sQsFull ? "WRONG" : sQsCut ? "BROKEN" : "FIXED");
        }

        // ---- overmaxpay

        static string QsPayStep(string what, Sim me)
        {
            QsZero(kQsPay);
            ActiveCareer job = null;
            uint id = 0;
            foreach (Occupation o in CareerManager.OccupationList)
            {
                ActiveCareer a = o as ActiveCareer;
                OccupationStaticData data = a == null ? null : a.GetOccupationStaticData();
                if (data == null) continue;
                System.Collections.IDictionary jobs = (System.Collections.IDictionary)typeof(OccupationStaticData).GetField("JobStaticDataMap", kInstAll).GetValue(data);
                foreach (object k in jobs.Keys) if (((JobStaticData)jobs[k]).PayoutCash >= 100) { id = (uint)k; break; }
                if (id == 0) continue;
                job = a.Clone() as ActiveCareer;
                if (job != null) break;
            }
            if (job == null) return "no active career with a paid job (Ambitions); verdict: SETUP";
            job.OwnerDescription = me.SimDescription;  // a copy nobody has: the Sim keeps his own job
            typeof(XpBasedCareer).GetField("mLevel", kInstAll).SetValue(job, job.HighestLevel);
            float step = 1f + (float)typeof(ActiveCareerStaticData).GetField("OvermaxPercentagePayIncrease", kInstAll).GetValue(job.GetOccupationStaticData());
            int[] pay = new int[4];
            for (int n = 0; n < 4; n++)
            {
                float xp;
                sQsOver.SetValue(job, n - 1);
                if (!job.TryGetXpAndCash((JobId)id, out xp, out pay[n])) return "the game knows no pay for job " + id + "; verdict: SETUP";
                if (job.OvermaxLevel != n - 1) return "the level was changed; verdict: WRONG";
            }
            int b = pay[1];
            bool well = step > 1f && b > 20 && pay[0] == b, late = pay[2] == b && Math.Abs(pay[3] - b * step) <= 2f, right = Math.Abs(pay[2] - b * step) <= 2f && Math.Abs(pay[3] - b * step * step) <= 3f;
            return job.GetType().Name + " at level " + job.CareerLevel + ", pay goes up by " + step.ToString("0.00") + ": top level " + b + ", one beyond " + pay[2] + ", two beyond " + pay[3] + "; one beyond pays more " + (pay[2] > b)
                + "; verdict: " + (!well ? "SETUP" : late ? "BROKEN" : right ? "FIXED" : "WRONG");
        }

        // ---- dartcheer

        static bool QsTook(Sim s)
        {
            bool r = s.InteractionQueue.HasInteractionOfType(ReactionInteraction.Singleton);
            s.InteractionQueue.CancelAllInteractionsByType(ReactionInteraction.Singleton);
            return r;
        }

        static readonly FieldInfo sQsIdle = typeof(Sim).GetField("mIsAlreadyIdling", kInstAll);

        // A Sim who stands and idles takes the reaction as an order, which can be counted; one in between plays it at once or not at all.
        static void QsStand(Sim s)
        {
            if (s.Posture != s.Standing) s.Posture = s.Standing;
            sQsIdle.SetValue(s, true);
        }

        static string QsState(Sim s)
        {
            InteractionInstance i = ReactionInteraction.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            return " [stands idle " + s.IsStandingIdle + ", posture " + (s.Posture == null ? "none" : s.Posture.GetType().Name) + ", asleep " + s.IsSleeping + ", current " + (s.CurrentInteraction == null ? "none" : s.CurrentInteraction.GetType().Name) + QsWhy(i, s) + "]";
        }

        static string QsDartStep(string what, Sim me)
        {
            if (what == "make")
            {
                QsClean(me);
                sQsMean = QsNpc(me, TraitNames.Evil);
                sQsParty = QsNpc(me, TraitNames.PartyAnimal);
                sQsBoard = GlobalFunctions.CreateObjectOutOfWorld("DartboardCheap", ProductVersion.EP3) as Dartboard;
                if (sQsBoard != null) sQsMade.Add(sQsBoard);
                return "two Sims " + (sQsMean != null && sQsParty != null) + ", a dartboard " + (sQsBoard != null) + ", evil " + (sQsMean != null && sQsMean.HasTrait(TraitNames.Evil)) + ", party animal " + (sQsParty != null && sQsParty.HasTrait(TraitNames.PartyAnimal));
            }
            if (sQsBoard == null || sQsMean == null || sQsParty == null) return "nothing was set up; verdict: SETUP";
            QsZero(kQsDart);
            Dartboard.Team team = new Dartboard.Team();
            team.TeamPlayers.Add(me);
            QsThrow react = (QsThrow)Bind(typeof(QsThrow), sQsBoard, typeof(Dartboard).GetMethod("DoReactionsToThrow", kInstAll));
            int alone = 0, mean = 0, party = 0;
            try
            {
                sQsBoard.CurrentTeam = team;
                sQsBoard.ReferenceList.Clear();
                sQsBoard.ReferenceList.Add(sQsParty);
                QsTook(sQsParty);
                QsTook(sQsMean);
                for (int i = 0; i < 5; i++) { QsStand(sQsParty); react(me, Dartboard.ThrowResult.Good); if (QsTook(sQsParty)) alone++; }
                if (alone < 5) return "the party animal can't react now (" + alone + " of 5 alone at the board)" + QsState(sQsParty) + "; not yet";
                sQsBoard.ReferenceList.Clear();
                sQsBoard.ReferenceList.Add(me);
                sQsBoard.ReferenceList.Add(sQsMean);
                sQsBoard.ReferenceList.Add(sQsParty);
                for (int i = 0; i < 60; i++)
                {
                    QsStand(sQsMean);
                    QsStand(sQsParty);
                    react(me, Dartboard.ThrowResult.Good);
                    if (QsTook(sQsMean)) mean++;
                    if (QsTook(sQsParty)) party++;
                }
            }
            finally
            {
                sQsBoard.ReferenceList.Clear();
                sQsBoard.CurrentTeam = null;
            }
            if (mean == 0) return "the evil Sim can't react now" + QsState(sQsMean) + "; not yet";
            return "60 throws: the evil Sim reacts " + mean + " times, the party animal " + party + " times, always " + (party == 60) + "; verdict: " + (party == 60 ? "FIXED" : "BROKEN");
        }

        // ---- letterpartner

        static bool QsLetterTo(SimDescription writer, SimDescription receiver, float liking)
        {
            Relationship r = Relationship.Get(writer, receiver, true);
            typeof(LongTermRelationship).GetField("mLiking", kInstAll).SetValue(r.LTR, liking);
            r.AttractionScore = float.PositiveInfinity;
            LoveLetter l = GlobalFunctions.CreateObjectOutOfWorld("LoveLetter", ProductVersion.EP8) as LoveLetter;
            try
            {
                l.ActorSimID = writer.SimDescriptionId;
                l.TargetSimID = receiver.SimDescriptionId;
                l.IsResponse = true;
                IMiniSimDescription a, b;
                return ((QsAnswer)Bind(typeof(QsAnswer), l, typeof(LoveLetter).GetMethod("DecideAcceptReject", kInstAll)))(out a, out b);
            }
            finally { l.Destroy(); }
        }

        static string QsLetterStep(string what, Sim me)
        {
            QsZero(kQsLetter);
            if (PizzaDelivery.Instance == null) return "no pizza service; verdict: SETUP";
            SimDescription[] d = new SimDescription[3];
            try
            {
                for (int i = 0; i < 3; i++)
                {
                    d[i] = Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, i == 1 ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female);
                    d[i].TraitManager.RemoveAllElements();
                }
                sQsAt = "partners";
                FieldInfo p = typeof(SimDescription).GetField("mPartner", kInstAll);  // set as a save holds it: the way over a wedding wants bodies
                Relationship r = Relationship.Get(d[0], d[1], true);
                sQsAt = "the change to partners";
                typeof(LongTermRelationship).GetField("mCurrentLtr", kInstAll).SetValue(r.LTR, LongTermRelationshipTypes.Partner);
                sQsAt = "the romance";
                FieldInfo rv = typeof(Relationship).GetField("RomanceVisibilityState", kInstAll);
                if (rv.GetValue(r) == null) rv.SetValue(r, Activator.CreateInstance(rv.FieldType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { r }, null));
                sQsAt = "letters";
                // last: the steps for the romance above take the partners away again
                p.SetValue(d[0], d[1]);
                p.SetValue(d[1], d[0]);
                bool away = d[0].CreatedSim == null && d[1].CreatedSim == null, love = r.AreRomantic(), couple = d[1].PartnerId == d[0].SimDescriptionId;
                bool low = QsLetterTo(d[0], d[1], 15f), high = QsLetterTo(d[0], d[1], 60f), hate = QsLetterTo(d[0], d[1], -20f);
                p.SetValue(d[1], d[2]);
                bool other = QsLetterTo(d[0], d[1], 15f);
                p.SetValue(d[1], d[0]);
                string line = "both away " + away + ", a couple " + couple + ", in love " + love + "; the partner says yes at liking 60 " + high + ", at 15 " + low + ", at -20 " + hate + "; somebody else's partner at 15 " + other;
                return line + "; verdict: " + (!away || !love || !couple ? "SETUP" : !high || hate || other ? "WRONG" : low ? "FIXED" : "BROKEN");
            }
            finally
            {
                foreach (SimDescription x in d) if (x != null) { try { x.Dispose(); } catch (ResetException) { throw; } catch (Exception) { } }
            }
        }

        // ---- comedytip

        static bool QsSpot(Sim me, bool reach, out Vector3 spot)
        {
            spot = me.Position;
            for (int i = 0; i < 40; i++)
            {
                double w = i * 0.785398;
                float far = reach ? 3f + i / 8 : 100f + 60f * (i / 8);
                Vector3 v = new Vector3(me.Position.x + far * (float)Math.Cos(w), 0f, me.Position.z + far * (float)Math.Sin(w));
                v.y = reach ? me.Position.y : World.GetTerrainHeight(v.x, v.z);
                if (me.CreateRoute().PlanToPointRadius(v, 0.5f).Succeeded() != reach) continue;
                spot = v;
                return true;
            }
            return false;
        }

        // EA's own state "give a tip" of a Sim who watches; returns what he paid.
        static int QsTipOnce(Sim me, Vector3 spot, out bool tipped)
        {
            InteractionDefinition d = (InteractionDefinition)sQsWatch.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
            InteractionInstance i = d.CreateInstance(sQsComic, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sQsTipSpot.SetValue(i, spot);
            int had = me.FamilyFunds;
            ((QsStates)Bind(typeof(QsStates), i, sQsWatch.GetMethod("SetWatchStates", kInstAll)))(me, null, WatchReactions.GiveTip);
            tipped = (bool)sQsWatch.GetField("mHasTipped", kInstAll).GetValue(i);
            return had - me.FamilyFunds;
        }

        // In the Sim's own task, where it may walk.
        static void QsTipRun(Sim me, float x)
        {
            try
            {
                bool t1, t2;
                me.ClearExitReasons();  // what he did before was cancelled; EA clears this only after this call
                int near = QsTipOnce(me, sQsNear, out t1);
                me.ClearExitReasons();
                int far = QsTipOnce(me, sQsFar, out t2), b = PatchCounters()[kQsTip], d = PatchCounters()[kQsTip + 1];
                bool well = near > 0 && t1;  // the tuning file sets the smallest tip, not the number in the code
                sQsText = "a tip at a spot he reaches is paid " + well + "; no way to the spot: paid " + (far > 0) + ", counts as tipped " + t2 + "; verdict: "
                    + (!well || far < 0 ? "WRONG" : far > 0 && t2 && b == 1 ? "BROKEN" : far == 0 && !t2 && d == 1 ? "FIXED" : "WRONG");
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { sQsText = "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
        }

        static string QsTipStep(string what, Sim me)
        {
            if (what == "make")
            {
                QsClean(me);
                sQsComic = QsNpc(me, TraitNames.Unknown);
                return "a comedian of another household " + (sQsComic != null && sQsComic.Household != me.Household);
            }
            if (what == "start")
            {
                QsZero(kQsTip);
                sQsText = "";
                if (sQsComic == null) return "nothing was set up";
                if (me.FamilyFunds < 500) return "the family has too little money";
                if (!QsSpot(me, false, out sQsFar)) return "every place can be reached";
                if (!QsSpot(me, true, out sQsNear)) return "no place can be reached";
                QsHold(me);
                me.InteractionQueue.CancelAllInteractions();
                sQsAsked = ReactionInteraction.Singleton.CreateInstanceWithCallbacks(me, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true, QsTipRun, null, null);
                return "asked " + (me.InteractionQueue.Add(sQsAsked) ? "True" : "False" + QsWhy(sQsAsked, me));
            }
            return sQsText.Length == 0 ? "not over yet" : sQsText;
        }

        public static object OnceDingCheck(string what) { return QsCheck("onceding", what, kQsDing, QsDingStep); }
        public static object AdmireDoneCheck(string what) { return QsCheck("admiredone", what, kQsAdmire, QsAdmireStep); }
        public static object OvermaxPayCheck(string what) { return QsCheck("overmaxpay", what, kQsPay, QsPayStep); }
        public static object DartCheerCheck(string what) { return QsCheck("dartcheer", what, kQsDart, QsDartStep); }
        public static object LetterPartnerCheck(string what) { return QsCheck("letterpartner", what, kQsLetter, QsLetterStep); }
        public static object ComedyTipCheck(string what) { return QsCheck("comedytip", what, kQsTip, QsTipStep); }
    }
}

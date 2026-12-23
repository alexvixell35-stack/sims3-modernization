using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12392 (ops run | undo; run prints "<switch> force (switch off|on): ...; control ...; would N, fixed N,
    // errors N; verdict: BROKEN|FIXED|NOBUG"). They call the installed code, EA's or a core mod's. The prom uses teens made here only.
    public static partial class Handlers
    {
        const BindingFlags kFleAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly List<SimDescription> sFleSims = new List<SimDescription>();
        static bool sFleBug, sFleCtl;
        static string sFleWhat;
        delegate void FleBody();
        delegate void FleLoop(StateMachineClient smc, InteractionInstance.LoopData data);

        static void RegisterForceLotEvents2()
        {
            Dispatcher.Register("gigcrowd_force", delegate (Args a) { return FleRun(a, "gigcrowd", 119351, FleGig); });
            Dispatcher.Register("contestloser_force", delegate (Args a) { return FleRun(a, "contestloser", 119354, FleLoser); });
            Dispatcher.Register("applealone_force", delegate (Args a) { return FleRun(a, "applealone", 119357, FleApple); });
            Dispatcher.Register("promtownies_force", delegate (Args a) { return FleRun(a, "promtownies", 119360, FleProm); });
        }

        static object FleRun(Args a, string sw, int w, FleBody body)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "run") == "undo") { FleUndo(); r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int would = c[w], fix = c[w + 1], err = c[w + 2];
            sFleBug = sFleCtl = false; sFleWhat = null;
            try { body(); would = c[w] - would; fix = c[w + 1] - fix; err = c[w + 2] - err; }
            finally { FleUndo(); }
            string v = err > 0 || !sFleCtl ? "NOBUG" : would > 0 && fix == 0 && sFleBug ? "BROKEN" : fix > 0 && would == 0 && !sFleBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFleWhat + "; control " + (sFleCtl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        static void FleUndo()
        {
            foreach (SimDescription d in sFleSims)
            {
                try { if (d.CreatedSim != null) d.CreatedSim.Destroy(); } catch (Exception) { }
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sFleSims.Clear();
        }

        static T FleNeed<T>(T o, string what) where T : class
        {
            if (o == null) throw new McpException("setup: " + what);
            return o;
        }

        static Type FleType(string name) { return FleNeed(typeof(Sims3.Gameplay.Objects.Appliances.Fridge).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous." + name), name + " not found"); }
        static FieldInfo FleField(Type t, string name) { return FleNeed(t.GetField(name, kFleAll), t.Name + "." + name + " not found"); }
        static object FleMake(Type t) { return FleNeed(FleNeed(t.GetConstructor(kFleAll, null, Type.EmptyTypes, null), t.Name + "() not found").Invoke(null), t.Name + " not made"); }

        // ---- gigcrowd: EA's question for the audience, then a real draw of eight for a community lot whose orders are taken back ----

        static bool FlePost(Sim s) { return !s.IsHuman || s.IsPerformingAService || s.SimDescription.HasActiveRole && s.SimDescription.AssignedRole.RoleGivingObject != null; }

        static bool FleFar(Sim s, Lot lot)
        {
            return s.IsNPC && s.LotCurrent != lot && !s.SimDescription.ChildOrBelow && !s.IsAtWork && !World.IsObjectOnScreen(s.ObjectId) && s.InteractionQueue != null;
        }

        static bool FleTaken(Lot.RouteRandomNPCSimsToLotTest test, Sim s, Lot lot)
        {
            bool was = s.IsGreetedOnLot(lot), yes = test(s, lot);
            if (!was) s.RemoveSimGreetedOnLot(lot);
            return yes;
        }

        static InteractionInstance FleOrder(Sim s, Lot lot)
        {
            if (s.InteractionQueue != null) foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is GoToCommunityLot && i.Target == lot) return i;
            return null;
        }

        static void FleGig()
        {
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && l != Sim.ActiveActor.LotCurrent) { lot = l; break; }
            FleNeed(lot, "no other community lot in town");
            MethodInfo m = FleNeed(typeof(Gig).GetMethod("BringRandomSimTest", kFleAll), "Gig.BringRandomSimTest not found");
            Lot.RouteRandomNPCSimsToLotTest test = (Lot.RouteRandomNPCSimsToLotTest)Delegate.CreateDelegate(typeof(Lot.RouteRandomNPCSimsToLotTest), new Gig(), m); // bind-ok
            Sim duty = null, free = null, pet = null;
            List<Sim> before = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
            {
                if (FleOrder(s, lot) != null) before.Add(s);
                if (!FleFar(s, lot)) continue;
                if (!s.IsHuman) pet = pet ?? s;
                else if (FlePost(s)) duty = duty ?? s;
                else if (!s.SimDescription.HasActiveRole && s.SimDescription.YoungAdultOrAbove) free = free ?? s;
            }
            FleNeed(duty, "nobody in town is on duty (try between 10 and 20 o'clock)");
            FleNeed(free, "no free neighbour out of sight");
            bool dutyIn = FleTaken(test, duty, lot), freeIn = FleTaken(test, free, lot);
            string petIn = pet == null ? "none here" : FleTaken(test, pet, lot).ToString();
            int called = 0, posts = 0, twice = 0, got = lot.RouteRandomNPCSimsHere(8, test, null);
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (before.Contains(s)) continue;
                InteractionInstance i = FleOrder(s, lot);
                if (i == null) continue;
                called++;
                if (FlePost(s)) posts++;
                s.InteractionQueue.CancelInteraction(i.Id, ExitReason.CanceledByScript);
                if (FleOrder(s, lot) != null && FleOrder(s, lot) != i) twice++;
                s.RemoveSimGreetedOnLot(lot);
            }
            sFleBug = dutyIn || posts > 0;
            sFleCtl = freeIn && got > 0 && called == got && twice == 0;
            sFleWhat = "called in: on duty " + dutyIn + ", free neighbour " + freeIn + ", pet " + petIn + "; a draw of 8 called " + called + ", on duty or pets " + posts + ", called twice " + twice;
        }

        // ---- contestloser: the step of the order right after the buzzer; no contest is held, so EA's last animation cannot start ----

        static int FleBuzzer(Type eat, object stand, Sim s, int end, float time, float need, out bool full)
        {
            InteractionDefinition def = (InteractionDefinition)FleField(eat, "Singleton").GetValue(null);
            InteractionInstance i = def.CreateInstance((IGameObject)stand, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            FieldInfo fin = FleField(eat, "ContestFinishState"), last = FleField(eat, "mLastContestState"), t = FleField(eat, "mTimeSinceContestStarted"), n = FleField(eat, "TimeForAction");
            fin.SetValue(i, Enum.ToObject(fin.FieldType, end));
            last.SetValue(i, Enum.ToObject(last.FieldType, 3));  // Active
            t.SetValue(i, time);
            n.SetValue(i, need);
            FleLoop loop = (FleLoop)Delegate.CreateDelegate(typeof(FleLoop), i, FleNeed(eat.GetMethod("Loop", kFleAll), "Loop not found")); // bind-ok
            int was = s.SimDescription.NumberOfEatingContestsParticpatedIn;
            bool ended = s.HasExitReason(ExitReason.Finished);
            try { loop(null, default(InteractionInstance.LoopData)); }
            catch (NullReferenceException) { }  // EA's "Exit" animation
            if (!ended) s.RemoveExitReason(ExitReason.Finished);
            int marks = s.SimDescription.NumberOfEatingContestsParticpatedIn - was;
            s.SimDescription.NumberOfEatingContestsParticpatedIn = was;
            full = (float)t.GetValue(i) >= need;
            return marks;
        }

        static void FleLoser()
        {
            Type st = FleType("EatingContestStand"), eat = FleNeed(st.GetNestedType("ParticipateInContest", kFleAll), "ParticipateInContest not found");
            object stand = FleMake(FleType("HotdogEatingContestStand"));
            FieldInfo state = FleField(st, "CurrentContestState");
            state.SetValue(stand, Enum.ToObject(state.FieldType, 4));  // Ended
            float len = (float)FleField(st, "kContestLengthTime").GetValue(null);
            // EA's clock: from his first step after the start to his last one before the buzzer, one step a Sim minute. Longest possible sum:
            float most = 0f;
            for (float first = 0.05f; first < 1f; first += 0.05f) { float sum = 0f; for (float now = first + 1f; now < len; now += 1f) sum += 1f; most = Math.Max(most, sum); }
            bool slow, done;
            int marks = FleBuzzer(eat, stand, Sim.ActiveActor, 0, most, len, out slow), other = FleBuzzer(eat, stand, Sim.ActiveActor, 1, 50f, 45f, out done);
            sFleBug = !slow && marks == 0;
            sFleCtl = most < len && done && other == 0 && slow == (marks == 1);
            sFleWhat = "still eating at the buzzer after " + (int)most + " of " + (int)len + " minutes: gets the losers' tickets " + slow + ", took part +" + marks + "; done before: tickets " + done + ", took part +" + other;
        }

        // ---- applealone ----

        static int FleStart(Type tank, params Sim[] who)
        {
            object o = FleMake(tank);
            Sim[] eaters = new Sim[4];
            who.CopyTo(eaters, 0);
            FleField(tank, "mEaters").SetValue(o, eaters);
            FieldInfo state = FleField(tank, "CurrentContestState");
            state.SetValue(o, Enum.ToObject(state.FieldType, 2));  // GetReady
            List<Sim> clean = new List<Sim>();
            foreach (Sim s in who) if (!s.HasExitReason(ExitReason.Finished)) clean.Add(s);
            ((FleBody)Delegate.CreateDelegate(typeof(FleBody), o, FleNeed(tank.GetMethod("StartContest", kFleAll), "StartContest not found")))(); // bind-ok
            foreach (Sim s in clean) s.RemoveExitReason(ExitReason.Finished);
            return Convert.ToInt32(state.GetValue(o));
        }

        static void FleApple()
        {
            Type tank = FleType("AppleBobbingContestTank");
            Sim me = Sim.ActiveActor, other = null;
            foreach (Sim s in LotManager.Actors) if (s != me && s.IsHuman) { other = s; break; }
            FleNeed(other, "no second Sim in town");
            int alone = FleStart(tank, me), two = FleStart(tank, me, other);
            sFleBug = alone == 3;
            sFleCtl = two == 3 && (alone == 3 || alone == 0);
            sFleWhat = "contest starts with one Sim " + (alone == 3) + ", with two " + (two == 3);
        }

        // ---- promtownies: many proms without a planned one, each with the same five made teens ----

        static Sim FleTeen(Household home, CASAgeGenderFlags gender, string name)
        {
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.Teen; spec.Gender = gender; spec.GivenName = name; spec.FamilyName = "Ptn";
            SimDescription d = FleNeed(spec.Instantiate(), "the game made no teen");
            sFleSims.Add(d);
            home.Add(d);
            return FleNeed(d.Instantiate(home.LotHome), "a made teen got no body");
        }

        static bool FleRomantic(Sim a, Sim b)
        {
            Relationship r = Relationship.Get(a.SimDescription, b.SimDescription, false);
            return r != null && r.AreRomantic();
        }

        static void FleProm()
        {
            const int kProms = 120;  // a chance per prom of about 1 in 6
            Type t = typeof(PromSituation);
            FieldInfo inst = FleField(t, "sInstance"), guests = FleField(t, "mParticipants"), dates = FleField(t, "mDates"), where = FleField(t, "mLocation");
            if (inst.GetValue(null) != null) throw new McpException("setup: a prom is planned in this save");
            RabbitHole school = FleNeed(PromSituation.FindValidLocation(), "no school in town");
            Household home = null;
            foreach (Household h in Household.sHouseholdList) if (!h.IsActive && !h.IsSpecialHousehold && h.LotHome != null && h.NumMembers < 4) { home = h; break; }
            FleNeed(home, "no townie household with room");
            Sim boy = FleTeen(home, CASAgeGenderFlags.Male, "Boy"), girl = FleTeen(home, CASAgeGenderFlags.Female, "Girl"), taken = FleTeen(home, CASAgeGenderFlags.Female, "Taken"),
                away = FleTeen(home, CASAgeGenderFlags.Male, "Away"), foe = FleTeen(home, CASAgeGenderFlags.Male, "Foe");
            // The control: steady partner of somebody who is not at the prom
            LongTermRelationship.ForceIncreaseState(taken.SimDescription, away.SimDescription, LongTermRelationshipTypes.RomanticInterest);
            taken.SimDescription.SetPartner(away.SimDescription);
            LongTermRelationship.UpdateLiking(boy.SimDescription, foe.SimDescription, -60f);
            foreach (Sim s in new Sim[] { boy, girl, foe }) if (s.SimDescription.HadFirstKiss || s.SimDescription.Partner != null) throw new McpException("setup: a made teen already had somebody");

            MethodInfo up = FleNeed(typeof(PromSituation.GoToProm).GetMethod("Update", kFleAll), "GoToProm.Update not found");
            int events = 0, most = 0;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            bool fought = false, betrayed = false, crown = false;
            try
            {
                List<FleLoop> steps = new List<FleLoop>();
                foreach (Sim s in new Sim[] { boy, girl, taken, foe })
                {
                    InteractionInstance i = PromSituation.GoToProm.Singleton.CreateInstance(school, s, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, true);
                    TimedStage stage = new TimedStage("prom", 600f, false, true, true);  // also outside the prom's hours
                    i.Stages = new List<Stage>(new Stage[] { stage });
                    i.ActiveStage = stage;
                    i.StartStages();
                    steps.Add((FleLoop)Delegate.CreateDelegate(typeof(FleLoop), i, up)); // bind-ok
                }
                for (int n = 0; n < kProms; n++)
                {
                    object p = FleMake(t);
                    guests.SetValue(p, new List<Sim>(new Sim[] { boy, girl, taken, foe }));
                    dates.SetValue(p, Activator.CreateInstance(dates.FieldType));
                    where.SetValue(p, school);
                    inst.SetValue(null, p);
                    int was = c[119360] + c[119361];
                    for (int k = 0; k < 4; k++) foreach (FleLoop step in steps) step(null, default(InteractionInstance.LoopData));
                    int now = c[119360] + c[119361] - was;
                    events += now;
                    most = Math.Max(most, now);
                    crown |= (bool)FleField(t, "mHasPromKing").GetValue(p) || (bool)FleField(t, "mHasPromQueen").GetValue(p);
                    ((IDisposable)p).Dispose();  // off EA's list of situations
                }
            }
            finally { inst.SetValue(null, null); }
            foreach (Sim s in new Sim[] { boy, girl, foe }) fought |= s.BuffManager.HasElement(BuffNames.GotInAFight);
            betrayed = FleRomantic(taken, boy) || FleRomantic(taken, foe) || taken.SimDescription.Partner != away.SimDescription;
            bool couple = FleRomantic(boy, girl) || FleRomantic(foe, girl), kiss = girl.SimDescription.HadFirstKiss;
            sFleBug = !couple && !kiss && !fought;
            sFleCtl = !betrayed && !crown && most == 1 && events > 0 && (sFleBug || couple && kiss && fought);
            sFleWhat = kProms + " proms at one moment: new couple " + couple + ", first kiss " + kiss + ", fight " + fought + "; events " + events + ", most in one prom " + most + "; steady partner touched " + betrayed + ", crown " + crown;
        }
    }
}

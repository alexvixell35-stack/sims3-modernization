using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/12389 (ops setup | trigger | read | undo; read prints "<switch> force (switch off|on): ...;
    // control ...; would N, fixed N, errors N; verdict: BROKEN|FIXED|NOBUG|WAIT"). The judgement is made here from the game's
    // state, not with the fix's own functions.
    public static partial class Handlers
    {
        const BindingFlags kFlvAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFlvBase;
        static List<Sim> sFlvCast = new List<Sim>();
        static List<Vector3> sFlvHome = new List<Vector3>();  // where the performers stood indoors
        static Sim sFlvSim;
        static Lot sFlvLot;
        static Vector3 sFlvPos;  // where the child stood before setup
        static string sFlvWhat;
        static bool sFlvBug, sFlvGood, sFlvCtl;

        static void RegisterForceLotEvents()
        {
            Dispatcher.Register("tipsperformer_force", delegate (Args a) { return FlvRun(a, "tipsperformer", 119251); });
            Dispatcher.Register("tipslot_force", delegate (Args a) { return FlvRun(a, "tipslot", 119255); });
            Dispatcher.Register("protestnews_force", delegate (Args a) { return FlvRun(a, "protestnews", 119259); });
            Dispatcher.Register("protestwork_force", delegate (Args a) { return FlvRun(a, "protestwork", 119262); });
            Dispatcher.Register("icecreamlot_force", delegate (Args a) { return FlvRun(a, "icecreamlot", 119267); });
        }

        static object FlvRun(Args a, string sw, int w)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FlvUndo(); r["undone"] = true; return r; }
            if (op == "pet") { r["line"] = FlvPetCase(); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 4) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FlvUndo();
                if (sw == "tipsperformer" || sw == "tipslot") FlvPerformers(); else if (sw == "icecreamlot") FlvChild();
                r["cast"] = sFlvCast.Count; return r;
            }
            if (op == "trigger")
            {
                sFlvBase = (int[])c.Clone(); sFlvBug = sFlvGood = sFlvCtl = false; sFlvWhat = "";
                if (sw == "tipsperformer") FlvTipsTrigger(); else if (sw == "tipslot") FlvLotTrigger(); else if (sw == "protestnews") FlvNewsTrigger(c); else if (sw == "protestwork") FlvWorkTrigger(); else FlvIceTrigger();
                r["done"] = sFlvWhat; return r;
            }
            if (sFlvBase == null) throw new McpException("setup: run op trigger before read");
            bool wait = false;
            string more = "";
            if (sw == "tipsperformer" && !sFlvBug)
            {
                PerformanceCareer.PerformerPerformForTips now = sFlvSim.CurrentInteraction as PerformanceCareer.PerformerPerformForTips;
                sFlvGood = now != null && now.IsPerforming() && sFlvSim.LotCurrent != null && sFlvSim.LotCurrent.IsCommunityLot;
                wait = !sFlvGood && FlvOrder<PerformanceCareer.PerformerPerformForTips>(sFlvSim) != null;
                more = sFlvGood ? ", performs on a community lot" : ", not performing yet";
            }
            Dictionary<string, bool> d = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            bool on; if (d == null || !d.TryGetValue(sw, out on)) on = true;
            int would = c[w] - sFlvBase[w], fix = c[w + 1] - sFlvBase[w + 1], err = c[w + 2] - sFlvBase[w + 2];
            string v = wait ? "WAIT" : err > 0 || !sFlvCtl ? "NOBUG" : sFlvBug && would > 0 && fix == 0 ? "BROKEN" : sFlvGood && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + sFlvWhat + more + "; control " + (sFlvCtl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        static T FlvOrder<T>(Sim s) where T : InteractionInstance
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) { T t = i as T; if (t != null) return t; }
            return null;
        }

        static void FlvDrop<T>(Sim s) where T : InteractionInstance
        {
            foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList)) if (i is T) s.InteractionQueue.RemoveInteractionByRef(i);
        }

        static bool FlvNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.Service == null && s.SimDescription.AssignedRole == null && !s.SimDescription.IsGhost && s.InteractionQueue != null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot;
        }

        static Function FlvCall(Type t, object target, string m)
        {
            MethodInfo mi = t.GetMethod(m, kFlvAll, null, Type.EmptyTypes, null);
            return (Function)(target == null ? Delegate.CreateDelegate(typeof(Function), mi) : Delegate.CreateDelegate(typeof(Function), target, mi));  // bind-ok: plain methods with a body; the fix hooks them, Invoke would refuse the target
        }

        // One indoor resident for each of EA's three stage careers, at the level EA wants for tips.
        static void FlvPerformers()
        {
            OccupationNames[] jobs = { OccupationNames.SingerCareer, OccupationNames.MagicianCareer, OccupationNames.PerformanceArtistCareer };
            // Residents without a job first, so that as few as possible lose one.
            List<Sim> all = new List<Sim>(), employed = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (FlvNpc(s)) (s.Occupation == null ? all : employed).Add(s);
            all.AddRange(employed);
            foreach (Sim s in all)
            {
                if (sFlvCast.Count == jobs.Length) break;
                if ( !s.SimDescription.YoungAdultOrAbove || s.LotCurrent != s.LotHome || s.IsOutside || s.OccupationAsPerformanceCareer != null || s.SimDescription.IsEP11Bot) continue;
                if (s.Occupation != null) s.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit);
                if (!s.AcquireOccupation(new AcquireOccupationParameters(jobs[sFlvCast.Count], false, false)) || s.OccupationAsPerformanceCareer == null) continue;
                for (int i = 1; i < s.OccupationAsPerformanceCareer.Tuning.PerformForTipsMinCareerLevel; i++) s.Occupation.PromoteSim();
                if (!s.OccupationAsPerformanceCareer.CanPerformTips()) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.Autonomy.IncrementAutonomyDisabled();  // else they can be out of the house a second later
                sFlvCast.Add(s); sFlvHome.Add(s.Position);
            }
            if (sFlvCast.Count < jobs.Length) throw new McpException("setup: fewer than three residents indoors at home (Showtime needed)");
        }

        // EA's daily start; the Sim it chose (null: none), other Sims' orders of an earlier call are gone.
        static Sim FlvStart()
        {
            // an order that runs already is not gone at once after a cancel: only a new one tells whom EA chose now
            List<InteractionInstance> old = new List<InteractionInstance>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.InteractionQueue != null) old.AddRange(s.InteractionQueue.InteractionList);
            FlvCall(typeof(NPCShowManager), null, "CreateNPCTipsPerformer")();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.IsSelectable && s.InteractionQueue != null && s.OccupationAsPerformanceCareer != null && FlvNew(s, old)) return s;
            return null;
        }
        static bool FlvNew(Sim s, List<InteractionInstance> old)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if ((i is PerformanceCareer.PerformerPerformForTips || i is GoToLot) && !old.Contains(i)) return true;
            return false;
        }
        static void FlvClear(Sim s) { FlvDrop<PerformanceCareer.PerformerPerformForTips>(s); FlvDrop<GoToLot>(s); }

        static void FlvTipsTrigger()
        {
            string away = "";
            for (int i = 0; i < sFlvCast.Count; i++)
            {
                Sim s = sFlvCast[i];
                FlvClear(s);
                if (!s.IsOutside && s.LotCurrent == s.LotHome) continue;
                away += " " + s.FullName + " (" + (s.CurrentInteraction == null ? "idle" : s.CurrentInteraction.GetType().Name) + ")";
                s.InteractionQueue.CancelAllInteractions();
                s.SetPosition(sFlvHome[i]);  // the room of a Sim changes with the next tick, so ask again
                Vector3 other = s.LotHome.GetRandomPosition(true, false);  // the next try from elsewhere: a spot in a doorway can count as outside
                if (other != Vector3.OutOfWorld) sFlvHome[i] = other;
            }
            if (away.Length > 0) throw new McpException("setup: still not indoors at home:" + away);
            string why = "";
            for (int i = 0; i < 20; i++)
            {
                Sim s = FlvStart();
                if (s == null) { why += "; nobody"; continue; }
                if (!sFlvCast.Contains(s) || s.IsOutside || s.LotCurrent.IsCommunityLot || FlvOrder<GoToLot>(s) == null)
                {
                    why += "; " + s.FullName + " " + (sFlvCast.Contains(s) ? "" : "not ours, ") + (s.IsOutside ? "outside, " : "") + (FlvOrder<GoToLot>(s) == null ? "no trip" : "trip");
                    FlvClear(s); continue;
                }
                sFlvSim = s;
                // Control, same in both arms: outside EA's daily start the order is still refused indoors at home.
                sFlvCtl = !PerformanceCareer.PerformerPerformForTips.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false).Test();
                sFlvBug = FlvOrder<PerformanceCareer.PerformerPerformForTips>(s) == null;
                sFlvWhat = "start " + (i + 1) + ", indoors at home, trip ordered, performance " + (sFlvBug ? "lost" : "ordered");
                return;
            }
            foreach (Sim s in sFlvCast) why += "; ours: " + s.FullName + " " + s.Occupation.Guid + " can " + s.OccupationAsPerformanceCareer.CanPerformTips() + ", listed " + Sims3.Gameplay.CAS.Household.AllSimsLivingInWorld().Contains(s.SimDescription);
            throw new McpException("setup: EA's start never chose an indoor performer in 20 tries" + why);
        }

        static bool FlvVisited(Lot l, Sim not)
        {
            foreach (Sim s in l.GetSims()) if (s != not && FlvNpc(s) && !s.IsAtWork && !s.SimInRabbitHolePosture) return true;
            foreach (Sim s in l.GetSims()) if (s != null && s.IsSelectable && s.IsHuman && !s.IsAtWork && !s.SimInRabbitHolePosture) return true;
            return false;
        }

        static bool FlvEmpty(Lot l, Sim not) { foreach (Sim s in l.GetSims()) if (s != null && s != not && s.IsHuman) return false; return true; }

        static void FlvLotTrigger()
        {
            int n = 0, shut = 0, empty = 0;
            bool community = true;
            for (int i = 0; i < 20; i++)
            {
                Sim s = FlvStart();
                GoToLot g = s == null ? null : FlvOrder<GoToLot>(s);
                if (g != null)
                {
                    Lot l = g.Target;
                    n++;
                    community &= l.IsCommunityLot;
                    string kind = typeof(Lot).GetField("mCommercialSubType", kFlvAll).GetValue(l).ToString();
                    if (!l.IsOpenVenue() || kind.Contains("Tomb") || kind.Contains("BaseCamp") || kind.Contains("NoVisitors") || kind.Contains("Diving") || kind.Contains("Port")) shut++;
                    else if (FlvEmpty(l, s))
                    {
                        foreach (Lot o in LotManager.AllLots) if (o.IsCommunityLot && o.IsOpenVenue() && (o.CommercialLotSubType == CommercialLotSubType.kSmallPark || o.CommercialLotSubType == CommercialLotSubType.kBigPark) && FlvVisited(o, s)) { empty++; break; }
                    }
                }
                if (s != null) FlvClear(s);
            }
            sFlvCtl = n >= 10 && community;
            sFlvBug = shut + empty > 0; sFlvGood = !sFlvBug;
            sFlvWhat = n + " trips, " + shut + " to closed or unfit lots, " + empty + " to empty ones while a park had visitors";
        }

        static ImprovedProtestSituation FlvProtest(Sim boss)
        {
            FieldInfo lastF = typeof(ImprovedProtestSituation).GetField("mLastDayHadProtest", kFlvAll);
            object last = lastF.GetValue(null);
            try
            {
                foreach (Lot l in LotManager.AllLots)
                    if (l.IsCommunityLot && ImprovedProtestSituation.FindProtest(l) == null && !string.IsNullOrEmpty(l.Name))
                        return ImprovedProtestSituation.Create(boss, l, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 5f), 100, ImprovedProtestSituationType.StandardProtest, ImprovedProtestCauses.WorldResourcesTooLow);
            }
            finally { lastF.SetValue(null, last); }  // EA's pause between protests stays as it was
            throw new McpException("setup: no community lot for a protest");
        }

        static void FlvNewsTrigger(int[] c)
        {
            Sim npc = null, own = Sim.ActiveActor;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (FlvNpc(s) && s.SimDescription.YoungAdultOrAbove) { npc = s; break; }
            if (npc == null || own == null) throw new McpException("setup: no NPC or no active Sim");
            FieldInfo eas = typeof(ImprovedProtestSituation).GetField("mProtestAboutToBeginTNS", kFlvAll);
            // Control first: the player's own protest shows EA's reminder and nothing of ours.
            ImprovedProtestSituation p = FlvProtest(own);
            FlvCall(typeof(ImprovedProtestSituation), p, "ProtestTNSCallback")();
            sFlvCtl = eas.GetValue(p) != null && c[119259] == sFlvBase[119259] && c[119260] == sFlvBase[119260];
            p.Exit();
            p = FlvProtest(npc);
            FlvCall(typeof(ImprovedProtestSituation), p, "ProtestTNSCallback")();
            int shown = c[119260] - sFlvBase[119260];
            sFlvCtl &= eas.GetValue(p) == null;
            p.Exit();
            sFlvBug = shown == 0; sFlvGood = shown == 1;
            sFlvWhat = "townie protest, messages " + shown;
        }

        static bool FlvBusyAt(Sim s, DateAndTime t)
        {
            CareerManager m = s.CareerManager;
            return s.SimDescription.AssignedRole != null || m != null && m.Occupation != null && m.Occupation.IsWorkHour(t);
        }

        // protestwork when EA's daily choice has fallen on a pet. The choice itself is a draw, so the test makes it: a neighbour's pet goes
        // through EA's Create, marked as the daily choice is. All in one step; the protest and a pet made here are gone afterwards.
        static string FlvPetCase()
        {
            Type fix = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { fix = a.GetType("Ts3Fixes.Fixes", false); if (fix != null) break; }
            FieldInfo task = fix == null ? null : fix.GetField("sLvtTask", kFlvAll), scope = fix == null ? null : fix.GetField("sLvtProtestScope", kFlvAll);
            if (task == null || scope == null) throw new McpException("setup: protestwork's marks not found (ts3fixes not loaded, or an older package)");
            foreach (Situation s in new List<Situation>(Situation.sAllSituations)) if (s is ImprovedProtestSituation) s.Exit();  // EA holds one at a time
            Sim pet = null;
            SimDescription made = null;
            Household home = null;
            string line;
            try
            {
                List<SimDescription> town = Household.AllSimsLivingInWorld();
                foreach (SimDescription d in town)
                    if (!d.IsHuman && !d.IsServicePerson && d.YoungAdultOrAbove && d.AssignedRole == null && d.CreatedSim != null && !d.CreatedSim.IsSelectable) { pet = d.CreatedSim; break; }
                bool lives = pet != null;
                if (!lives)
                {
                    made = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog);
                    if (made == null) throw new McpException("setup: no neighbour's pet, and the game made none (Pets is not installed)");
                    home = Household.Create(); home.Add(made);
                    pet = made.Instantiate(Sim.ActiveActor != null ? Sim.ActiveActor.Position : Vector3.OutOfWorld);
                    if (pet == null || pet.IsSelectable) throw new McpException("setup: the test pet has no body or belongs to the player");
                }
                ImprovedProtestSituation p;
                task.SetValue(null, Simulator.CurrentTask.Value);
                scope.SetValue(null, true);
                try { p = FlvProtest(pet); }
                finally { scope.SetValue(null, false); }
                Sim boss = p == null ? null : p.OrganizerAsSim();
                if (p != null) p.Exit();
                bool? on = ModOn("protestwork");
                line = "protestwork pet case (switch " + (on == false ? "off" : "on") + "): drawn is " + (lives ? "a neighbour's pet" : "a pet made for the test") + " " + pet.FullName + " (human " + pet.IsHuman
                    + "), organiser is " + (p == null ? "nobody, no protest" : boss == null ? "nobody" : boss.FullName + " (human " + boss.IsHuman + ")")
                    + "; verdict: " + (boss == pet ? "BROKEN" : boss != null && boss.IsHuman ? "FIXED" : "NOBUG");
            }
            finally
            {
                if (made != null)
                {
                    if (made.CreatedSim != null) made.CreatedSim.Destroy();
                    if (made.Household != null) made.Household.Remove(made);
                    made.Dispose();
                }
            }
            return line;
        }

        static void FlvWorkTrigger()
        {
            Type t = typeof(ImprovedProtestSituation);
            // One left by the town or an earlier test would be taken for EA's new one, and it has to go for good: EA holds one at a time.
            foreach (Situation s in new List<Situation>(Situation.sAllSituations)) if (s is ImprovedProtestSituation) s.Exit();
            FieldInfo chanceF = t.GetField("kChanceOfProtestForDaysOfWeek", kFlvAll), timesF = t.GetField("kprotestTimes", kFlvAll), lastF = t.GetField("mLastDayHadProtest", kFlvAll);
            object last = lastF.GetValue(null);
            int day = SimClock.DayToInt(SimClock.CurrentDayOfWeek);
            float[] chance = (float[])chanceF.GetValue(null), times = ((float[][])timesF.GetValue(null))[day], was = (float[])times.Clone();
            float chanceWas = chance[day];
            int n = 0, bad = 0, pets = 0;
            try
            {
                // EA's own choice, 20 times, for 10:00 on the next Monday to Thursday: hours at which people work.
                float at = 34f; for (int d = day + 1; d % 7 < 1 || d % 7 > 4; d++) at += 24f;
                chance[day] = 1f; times[0] = times[1] = times[2] = at;
                for (int i = 0; i < 20; i++)
                {
                    lastF.SetValue(null, -100f);
                    FlvCall(t, null, "ScheduleTodaysprotest")();
                    ImprovedProtestSituation p = null;
                    foreach (Situation s in Situation.sAllSituations) if (s is ImprovedProtestSituation) { p = (ImprovedProtestSituation)s; break; }
                    if (p == null) continue;
                    n++;
                    if (FlvBusyAt(p.OrganizerAsSim(), p.ProtestTime)) bad++;
                    if (!p.OrganizerAsSim().IsHuman) pets++;
                    p.Exit();
                }
            }
            finally { chance[day] = chanceWas; was.CopyTo(times, 0); lastF.SetValue(null, last); }
            // EA's call for helpers: one NPC on duty, and as control a free one, who is called in both arms.
            Sim duty = null, free = null, boss = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Service != null || s.InteractionQueue == null || s.LotCurrent == null || s.IsSimInSituationWhichRulesOutMetaAutonomy) continue;
                if (s.SimDescription.HasActiveRole || s.IsAtWork) { if (duty == null) duty = s; }
                else if (FlvNpc(s) && s.SimDescription.YoungAdultOrAbove && !FlvBusyAt(s, SimClock.CurrentTime())) { if (boss == null) boss = s; else if (free == null) free = s; }
            }
            if (free == null) throw new McpException("setup: fewer than two free NPCs");
            ImprovedProtestSituation q = FlvProtest(boss);
            t.GetField("mProtestAttendanceMax", kFlvAll).SetValue(q, 5);
            bool taken = false;
            if (duty != null) { q.GatherBroadcastCallback(duty, null); taken = FlvOrder<ImprovedProtestSituation.GoToImprovedProtest>(duty) != null; FlvDrop<ImprovedProtestSituation.GoToImprovedProtest>(duty); }
            q.GatherBroadcastCallback(free, null);
            sFlvCtl = n >= 15 && FlvOrder<ImprovedProtestSituation.GoToImprovedProtest>(free) != null;
            FlvDrop<ImprovedProtestSituation.GoToImprovedProtest>(free);
            q.Exit();
            sFlvBug = bad > 0 && (duty == null || taken); sFlvGood = bad == 0 && pets == 0 && !taken;
            sFlvWhat = n + " protests planned, " + bad + " organisers at work, " + pets + " pets, helper on duty " + (duty == null ? "none in town" : taken ? "called away" : "left alone");
        }

        static void FlvChild()
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (!l.IsCommunityLot || l.CommercialLotSubType != CommercialLotSubType.kSmallPark && l.CommercialLotSubType != CommercialLotSubType.kBigPark || FlvKids(l) > 0) continue;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!FlvNpc(s) || !s.SimDescription.Child || s.SimInRabbitHolePosture || s.LotCurrent == l) continue;
                    Vector3 pos, fwd;
                    if (!World.FindGoodLocation(s.ObjectId, new World.FindGoodLocationParams(l.EntryPoint()), out pos, out fwd)) break;
                    sFlvPos = s.Position;
                    TstgHold(s, true);  // or he goes home before the look
                    s.SetPosition(pos);
                    s.SetForward(fwd);
                    sFlvLot = l; sFlvCast.Add(s);
                    return;
                }
            }
            throw new McpException("setup: no park without children, or no NPC child in town");
        }

        static int FlvKids(Lot l) { int n = 0; foreach (Sim s in l.GetSims()) if (s.IsHuman && s.SimDescription.ChildOrBelow && !s.SimInRabbitHolePosture) n++; return n; }

        static void FlvIceTrigger()
        {
            if (IceCreamTruckManager.Singleton == null) throw new McpException("setup: no ice cream truck in this world");
            if (sFlvCast.Count > 0 && !sFlvCast[0].HasBeenDestroyed && sFlvCast[0].LotCurrent != sFlvLot) TstgPlace(sFlvCast[0], sFlvLot);
            int kids = FlvKids(sFlvLot);
            if (kids == 0) throw new McpException("setup: the child has left the park");
            List<IceCreamTruckManager.LotData> data = new List<IceCreamTruckManager.LotData>();
            IceCreamTruckManager.Singleton.PopulateLotList(data);
            float extra = -1f;
            bool homes = true;
            foreach (IceCreamTruckManager.LotData d in data)
            {
                if (d.mLot == sFlvLot) extra = d.mDistanceReduction - IceCreamTruckManager.kParkLotDistanceReduction;
                if (d.mLot.Household != null && d.mLot.IsResidentialLot)
                    homes &= d.mDistanceReduction == d.mLot.Household.GetNumberOfKids() * IceCreamTruckManager.kKidsLotDistanceReduction + (d.mLot.Household.IsActive ? IceCreamTruckManager.kSelectableSimLotDistanceReduction : 0);
            }
            sFlvCtl = homes;
            sFlvBug = extra == 0f; sFlvGood = extra == kids * IceCreamTruckManager.kKidsLotDistanceReduction;
            sFlvWhat = kids + " children in the park count " + extra + " m";
        }

        static void FlvUndo()
        {
            TstgBack();
            if (sFlvLot != null) foreach (Sim s in sFlvCast) if (s != null && !s.HasBeenDestroyed && s.InWorld) { s.InteractionQueue.CancelAllInteractions(); s.SetPosition(sFlvPos); }
            if (sFlvHome.Count > 0) foreach (Sim s in sFlvCast) if (s != null && !s.HasBeenDestroyed && s.Autonomy != null) s.Autonomy.DecrementAutonomyDisabled();
            sFlvHome.Clear();
            foreach (Sim s in sFlvCast) if (s != null && !s.HasBeenDestroyed && s.InteractionQueue != null && s.OccupationAsPerformanceCareer != null) { FlvClear(s); s.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit); }
            sFlvCast.Clear(); sFlvSim = null; sFlvLot = null; sFlvBase = null; sFlvWhat = null; sFlvBug = sFlvGood = sFlvCtl = false;
        }
    }
}

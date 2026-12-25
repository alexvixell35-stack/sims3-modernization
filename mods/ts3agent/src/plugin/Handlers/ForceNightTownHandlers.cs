using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // Forced repros for docs/11501 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // npcgrouphome: EA's 15-minute check of a group of two townies at a closed bar. nightlifestay: EA's score to go home for a townie
    // without a job who stands in an open bar at 23:00. nightlifevisit (switch nightlifestay): what EA's search for another place asks a
    // lone guest first, with five controls.
    public static partial class Handlers
    {
        static void RegisterForceNightTown()
        {
            Dispatcher.Register("npcgrouphome_force", delegate (Args a) { return FntRun(a, 0); });
            Dispatcher.Register("nightlifestay_force", delegate (Args a) { return FntRun(a, 1); });
            Dispatcher.Register("nightlifevisit_force", delegate (Args a) { return FntRun(a, 2); });
        }

        static readonly string[] kFntSwitch = { "npcgrouphome", "nightlifestay", "nightlifestay" };
        static readonly int[] kFntWould = { 102010, 102013, 102013 };
        const BindingFlags kFntAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFntBase;
        static bool sFntSet;
        static Sim sFntA, sFntB;
        static Vector3 sFntAtA, sFntAtB;
        static GroupingSituation sFntGroup;
        static string sFntText;
        static bool sFntBug;

        static bool FntNight(Lot l, bool open)
        {
            float a = 0f, b = 0f;
            return l != null && l.IsCommunityLot && !l.IsWorldLot && l.GetHoursOfOperation(ref a, ref b) && b < a && l.IsOpenVenue() == open;
        }

        // SIMULATED: runs f while this place counts as closed: EA's opening hours (the bar's own, else the table for its kind of place) lie
        // one hour ahead for the call, then they are as before. Opening hours are shared by all places of that kind.
        static void FntShut(Lot l, FntVoidFn f)
        {
            FntHours(l, (SimClock.HoursPassedOfDay + 1f) % 24f, (SimClock.HoursPassedOfDay + 2f) % 24f, false, f);
        }

        // The other way round: open now, and until after midnight.
        static void FntOpen(Lot l, FntVoidFn f)
        {
            float now = SimClock.HoursPassedOfDay;
            FntHours(l, now >= 2f ? now - 1f : 12f, now >= 2f ? now - 1.5f : now + 1f, true, f);
        }

        static void FntHours(Lot l, float from, float to, bool open, FntVoidFn f)
        {
            object hours = MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType());
            Type t = typeof(MetaAutonomyTuning);
            string opens = "HourOpen", closes = "HourClose";
            Bartending.BarData bar;
            if (Bartending.TryGetBarData(l.GetMetaAutonomyType, out bar) && bar.HasHours()) { hours = bar; t = typeof(Bartending.BarData); opens = "mHourOpen"; closes = "mHourClose"; }
            object a = FntGet(hours, t, opens), b = FntGet(hours, t, closes);
            try
            {
                FntSet(hours, t, opens, from);
                FntSet(hours, t, closes, to);
                if (l.IsOpenVenue() != open) throw new McpException("setup: the place still counts as " + (open ? "closed" : "open") + " (a party or a show there?)");
                f();
            }
            finally
            {
                FntSet(hours, t, opens, a);
                FntSet(hours, t, closes, b);
            }
        }

        static void FntPut(Sim s, Lot l)
        {
            if (s == sFntB) sFntAtB = s.Position; else sFntAtA = s.Position;
            s.InteractionQueue.CancelAllInteractions();
            s.SetPosition(l.GetCenterPosition());
            if (s.LotCurrent != l) throw new McpException("the Sim did not get to " + l.Name);
        }

        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FntPick(params Sim[] not) { return FntPick(false, not); }

        // Fit for the group test: EA's check has no reason of its own to end a group with him, and he and the others do not know each other (no quarrel).
        static bool FntStays(Sim s, Sim[] others)
        {
            if (FntLeaves(s) != null) return false;
            foreach (Sim o in others) if (Sims3.Gameplay.Socializing.Relationship.Get(s, o, false) != null) return false;
            return true;
        }

        static Sim FntPick(bool inGroup, params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && (!inGroup || FntStays(s, not)))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot" + (inGroup ? " whom EA's own check would leave in a group (work soon, tired, bad mood, or they know each other)" : ""));
        }

        // Why EA's own check would send this Sim out of the group at once (GroupingSituation.ValidateGroupCallback, its shipped limits), else null.
        static string FntLeaves(Sim s)
        {
            Type g = typeof(GroupingSituation);
            Sims3.Gameplay.Careers.Occupation o = s.Occupation;
            if (o != null && o.HoursUntilWork <= (float)FntGet(null, g, "kNumHoursBeforeWorkToLeaveGroup") + 1f) return "work soon";
            if (s.Motives == null || s.Motives.GetValue(CommodityKind.Energy) <= (float)FntGet(null, g, "kMinEnergyBeforeLeavingGroup") + 5f) return "tired";
            if (s.MoodManager == null || s.MoodManager.MoodValue <= Math.Max((float)FntGet(null, g, "kMinMoodLevelForUnHappyExit"), (float)FntGet(null, g, "kMinDateMoodLevelForUnHappyExit")) + 5f) return "bad mood";
            return null;
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FntObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFntMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFntMade = new List<GameObject>();
        delegate void FntVoidFn();
        static object FntGet(object o, Type t, string f) { return t.GetField(f, kFntAll).GetValue(o); }
        static void FntSet(object o, Type t, string f, object v) { t.GetField(f, kFntAll).SetValue(o, v); }
        static Delegate FntFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFntAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FntMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFntAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // Calls f while the Sim has nothing to do: his real action queue is laid aside and put back in the same command.
        static readonly string[] kFntQueue = { "mInteractionList", "mRunningInteractions", "mCurrentTransitionInteraction", "mBabyOrToddlerTransitionTargetInteraction", "mInteractionTimerRunning", "mIsHeadInteractionLocked", "mIsHeadInteractionActive" };
        static void FntFree(Sim s, FntVoidFn f)
        {
            InteractionQueue q = s.InteractionQueue;
            object[] had = new object[kFntQueue.Length];
            for (int i = 0; i < had.Length; i++) had[i] = FntGet(q, typeof(InteractionQueue), kFntQueue[i]);
            try
            {
                for (int i = 0; i < had.Length; i++) FntSet(q, typeof(InteractionQueue), kFntQueue[i], i < 2 ? Activator.CreateInstance(had[i].GetType()) : i < 4 ? null : (object)false);
                if (s.CurrentInteraction != null) throw new McpException("setup: the Sim still counts as busy");
                f();
            }
            finally
            {
                for (int i = 0; i < had.Length; i++) FntSet(q, typeof(InteractionQueue), kFntQueue[i], had[i]);
                q.FireQueueChanged();
            }
        }

        static object FntRun(Args a, int part)
        {
            RequireLive();
            string sw = kFntSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FntUndo(); sFntSet = true; if (part < 2) FntSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFntSet; FntUndo(); return r; }
            if (!sFntSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 102015) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFntBase = (int[])c.Clone(); if (part < 2) FntTrigger(part, r); else FntVisit(c); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFntBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFntWould[part];
            int would = c[ws] - sFntBase[ws], fixd = c[ws + 1] - sFntBase[ws + 1], err = c[ws + 2] - sFntBase[ws + 2];
            bool bug;
            string detail = FntRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FntSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFntSwitch[part];
            switch (sw)
            {
                case "npcgrouphome":
                {
                    sFntA = FntPick(true);
                    sFntB = FntPick(true, sFntA);
                    r["sims"] = sFntA.FullName + ", " + sFntB.FullName;
                    break;
                }
                case "nightlifestay":
                {
                    sFntA = FntPick();
                    break;
                }
            }
        }

        static void FntTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFntSwitch[part];
            switch (sw)
            {
                case "npcgrouphome":
                {
                    Lot shut = null;
                    foreach (Lot l in LotManager.AllLots) if (shut == null && FntNight(l, false)) shut = l;
                    foreach (Lot l in LotManager.AllLots) if (shut == null && FntNight(l, true)) shut = l;  // all are open now: FntShut closes it for the call
                    if (shut == null) throw new McpException("this town has no bar or club with opening hours at night");
                    FntPut(sFntA, shut);
                    FntPut(sFntB, shut);
                    GroupingSituation.RemoveSimFromGroupSituation(sFntA);
                    GroupingSituation.RemoveSimFromGroupSituation(sFntB);
                    sFntGroup = new GroupingSituation(sFntA, sFntB, false);
                    string own = FntLeaves(sFntA) ?? FntLeaves(sFntB);
                    if (own != null) throw new McpException("npcgrouphome_force trigger: EA's own check would end this group (" + own + "), no result");
                    sFntText = "SIMULATED: two townies in a group at the closed " + shut.GetMetaAutonomyVenueType();
                    // An action that is still ending has its target on the lot he came from: he counts as on his way, and the group goes on until its next check.
                    FntShut(shut, delegate
                    {
                        FntFree(sFntA, delegate
                        {
                            FntFree(sFntB, delegate
                            {
                                ((FntVoidFn)FntFn(typeof(FntVoidFn), sFntGroup, typeof(GroupingSituation), "ValidateGroupCallback"))();
                                sFntBug = sFntGroup.Participants != null && sFntA.IsSimInSituationWhichRulesOutMetaAutonomy;
                            });
                        });
                    });
                    sFntText += ", may choose a place again " + !sFntBug + ", group ended " + (sFntGroup.Participants == null);
                    break;
                }
                case "nightlifestay":
                {
                    sFntText = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (sFntText != null) break;
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || !s.IsHuman || s.LotHome == null || s.Parent != null || s.Service != null || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsVampire
                            || s.SimDescription.HasActiveRole || s.OccupationOrSchool != null || s.Autonomy.SituationComponent.Situations.Count > 0) continue;
                        foreach (Lot l in LotManager.AllLots)
                        {
                            if (!FntNight(l, true) || l == s.LotCurrent || !(l.HowMuchItWantsSimToCome(s, SimClock.HoursPassedOfDay) > 0f)) continue;
                            sFntA = s;
                            FntPut(s, l);
                            GoHome.Definition d = (GoHome.Definition)GoHome.Singleton;
                            float push = MetaAutonomyManager.GetTuning(MetaAutonomyVenueType.GoHomeWhenItsLate).Intensity;
                            float score = d.CalculateScore(new InteractionObjectPair(d, s.LotHome), s.Autonomy);
                            sFntBug = score >= push;
                            sFntText = s.FullName + ", no job, late in an open " + l.GetMetaAutonomyVenueType() + " that wants guests: score to go home " + score + ", bed time " + s.IsTimeForBed;
                            break;
                        }
                    }
                    if (sFntText == null) throw new McpException("no townie without a job, or no open bar that wants one now");
                    break;
                }
            }
        }

        // EA's table wants this many Sims in every place of the kind for the call, whoever is there and at any hour.
        static void FntWants(MetaAutonomyTuning t, float n, FntVoidFn f)
        {
            FieldInfo fc = typeof(MetaAutonomyTuning).GetField("Curve", kFntAll), fd = typeof(MetaAutonomyTuning).GetField("DesiredSimFunction", kFntAll);
            Array had = (Array)fc.GetValue(t), all = Array.CreateInstance(typeof(DesireCurve), had.Length);
            object fn = fd.GetValue(t);
            for (int i = 0; i < all.Length; i++) all.SetValue(new DesireCurve(0f, n, 24f, n), i);
            try { fc.SetValue(t, all); fd.SetValue(t, null); f(); }
            finally { fc.SetValue(t, had); fd.SetValue(t, fn); }
        }

        // The question EA's own far search asks first, inside a search. True = he does not look for another place and is not sent home.
        // acted: did our rule answer (its counters moved), or EA?
        static bool FntAsk(Sim s, int[] c, out bool acted)
        {
            Type t = typeof(Autonomy);
            object had = FntGet(s.Autonomy, t, "mCurrentSearchType");
            int n = c[102013] + c[102014];
            try
            {
                FntSet(s.Autonomy, t, "mCurrentSearchType", AutonomySearchType.Autonomy);
                bool r = s.IsSimInSituationWhichRulesOutMetaAutonomy;
                acted = c[102013] + c[102014] != n;
                return r;
            }
            finally { FntSet(s.Autonomy, t, "mCurrentSearchType", had); }
        }

        // The same question while he counts as a neighbour of the player whose house is empty: EA adds the push to go home at any hour then.
        static string FntNeighbour(Sim s, bool stays, int[] c)
        {
            if (s.LotHome == null || s.LotHome.GetSimsCount() != 0) return ", neighbour with an empty house not asked (somebody is at home)";
            bool had = Lot.PlayerNeighbors.Contains(s.LotHome.LotId), acted, r;
            float score;
            if (!had) Lot.PlayerNeighbors.Add(s.LotHome.LotId);
            try
            {
                GoHome.Definition d = (GoHome.Definition)GoHome.Singleton;
                score = d.CalculateScore(new InteractionObjectPair(d, s.LotHome), s.Autonomy);
                r = FntAsk(s, c, out acted);
            }
            finally { if (!had) Lot.PlayerNeighbors.Remove(s.LotHome.LotId); }
            if (r != stays) throw new McpException("control failed: a neighbour with an empty house gets another answer");
            return ", also as a neighbour with an empty house (EA's score to go home " + score + ")";
        }

        static void FntControl(string what, Sim s, int[] c)
        {
            bool acted;
            FntAsk(s, c, out acted);
            if (acted) throw new McpException("control failed: our rule keeps a Sim although " + what);
            sFntText += (sFntText.EndsWith("controls") ? ": " : ", ") + what + " - he may leave";
        }

        // A day job whose next shift begins at 9 after this night, and only then: a copy of a career with a copy of its level. The careers
        // of the town and EA's shared levels stay as they are. Today is a day off for it unless it is after midnight already.
        static Sims3.Gameplay.Careers.Occupation FntDayJob(Sim owner)
        {
            // the night in question ends today when it is after midnight already
            DateAndTime day = SimClock.HoursPassedOfDay < 6f ? SimClock.CurrentTime() : SimClock.Add(SimClock.CurrentTime(), TimeUnit.Days, 1f);
            Sims3.Gameplay.Careers.Career from = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                Sims3.Gameplay.Careers.Career o = s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.YoungAdultOrAbove ? null : s.Occupation as Sims3.Gameplay.Careers.Career;
                if (o != null && o.CurLevel != null && !o.HasVacationOrLeave) { from = o; break; }
            }
            if (from == null) throw new McpException("setup: nobody in town has a career to copy");
            MethodInfo copy = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
            object job = copy.Invoke(from, null), level = copy.Invoke(from.CurLevel, null);
            Type t = typeof(Sims3.Gameplay.Careers.CareerLevel);
            FntSet(level, t, "StartTime", 9f); FntSet(level, t, "DowntownStartTime", 9f); FntSet(level, t, "DaysToWork", day.DayOfWeek);
            FntSet(job, typeof(Sims3.Gameplay.Careers.Career), "mCurLevel", level);
            Sims3.Gameplay.Careers.Occupation made = (Sims3.Gameplay.Careers.Occupation)job;
            made.OwnerDescription = owner.SimDescription;
            if (made.StartTime != 9f || made.DaysOfWeekToWork != day.DayOfWeek) throw new McpException("setup: the copied job did not take the shift");
            return made;
        }

        // The visit our rule has drawn for him began this many hours earlier.
        static void FntVisitAge(Sim s, float hours)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                FieldInfo f = t == null ? null : t.GetField("sNtnVisits", kFntAll);
                if (f == null) continue;
                object v = ((System.Collections.IDictionary)f.GetValue(null))[s];
                if (v == null) throw new McpException("setup: no visit was drawn for him");
                DateAndTime since = (DateAndTime)FntGet(v, v.GetType(), "Since");
                since.Ticks -= SimClock.ConvertToTicks(hours, TimeUnit.Hours);
                FntSet(v, v.GetType(), "Since", since);
                return;
            }
            throw new McpException("setup: ts3fixes has no visits (older package)");
        }

        // SIMULATED, all in this one command: a townie without work is set down in a bar, lounge or club; opening hours and EA's table are
        // laid for the call, then everything is put back.
        static void FntVisit(int[] c)
        {
            Lot l = null;
            foreach (Lot x in LotManager.AllLots)
                if (x != null && x.IsCommunityLot && !x.IsWorldLot && Bartending.IsVenueNightlifeVenue(x.GetMetaAutonomyType) && x.GetScheduledGigForToday() == null && (l == null || x.GetAllActors().Count < l.GetAllActors().Count)) l = x;
            if (l == null) throw new McpException("setup: this town has no bar, lounge or club");
            Sim s = null;
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (x != null && !x.HasBeenDestroyed && x.InWorld && x.IsHuman && !x.IsSelectable && !x.IsSleeping && x.Parent == null && x.Conversation == null && x.Service == null && x.SimDescription.AssignedRole == null && x.SimDescription.YoungAdultOrAbove
                    && !x.SimDescription.IsVampire && x.LotCurrent != null && x.LotCurrent != l && x.OccupationOrSchool == null && x.Autonomy.SituationComponent.Situations.Count == 0 && !x.Motives.InMotiveDistress) { s = x; if (x.LotHome != null && x.LotHome.GetSimsCount() <= (x.LotCurrent == x.LotHome ? 1 : 0)) break; }  // best: nobody else is at home
            if (s == null) throw new McpException("setup: no free townie without work");
            MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType());
            Sims3.Gameplay.Careers.Occupation job = FntDayJob(s);
            Sim me = PlumbBob.SelectedActor;
            Vector3 at = s.Position, mine = me == null ? Vector3.Zero : me.Position;
            try
            {
                s.SetPosition(l.GetCenterPosition());
                if (s.LotCurrent != l) throw new McpException("setup: the Sim did not get to the place");
                FntOpen(l, delegate
                {
                    FntWants(t, 40f, delegate
                    {
                        bool acted, r = FntAsk(s, c, out acted);
                        if (!acted && r) throw new McpException("setup: EA itself keeps him there");
                        if (!acted) throw new McpException("setup: our rule was not asked or did not want him (" + l.GetAllActors().Count + " Sims there, wanted "
                            + Autonomy.GetDesiredNumSimsForMetaObject(l, t, SimClock.HoursPassedOfDay, true).ToString("0.0") + ")");
                        sFntBug = !r;
                        sFntText = "SIMULATED: a townie without work alone in an open " + l.GetMetaAutonomyVenueType() + " that wants guests " + (r ? "stays" : "looks for another place or goes home") + FntNeighbour(s, r, c) + "; controls";
                        object own = FntGet(s.CareerManager, typeof(Sims3.Gameplay.Careers.CareerManager), "mJob");
                        try { FntSet(s.CareerManager, typeof(Sims3.Gameplay.Careers.CareerManager), "mJob", job); FntControl("he has a shift next day", s, c); }
                        finally { FntSet(s.CareerManager, typeof(Sims3.Gameplay.Careers.CareerManager), "mJob", own); }
                        if (me != null) { me.SetPosition(l.GetCenterPosition()); FntControl("the played Sim is asked", me, c); }
                    });
                    FntWants(t, 0f, delegate { FntControl("the place is full", s, c); });
                });
                FntWants(t, 40f, delegate
                {
                    FntShut(l, delegate { FntControl("the place is closed", s, c); });
                    FntOpen(l, delegate
                    {
                        FntVisitAge(s, t.MaxLength * 3f + 24f);
                        FntControl("his visit is over", s, c);
                    });
                });
            }
            finally
            {
                s.SetPosition(at);
                if (me != null && me.Position != mine) me.SetPosition(mine);
            }
        }

        static string FntRead(int part, out bool bug)
        {
            bug = sFntBug;
            return sFntText;
        }

        static void FntUndo()
        {
            if (sFntGroup != null && sFntGroup.Participants != null) sFntGroup.Exit();
            sFntGroup = null;
            if (sFntA != null && sFntAtA != Vector3.Zero) sFntA.SetPosition(sFntAtA);
            if (sFntB != null && sFntAtB != Vector3.Zero) sFntB.SetPosition(sFntAtB);
            sFntA = sFntB = null;
            sFntAtA = sFntAtB = Vector3.Zero;
            foreach (GameObject g in sFntMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFntMade.Clear();
            sFntSet = false; sFntBase = null;
        }
    }
}

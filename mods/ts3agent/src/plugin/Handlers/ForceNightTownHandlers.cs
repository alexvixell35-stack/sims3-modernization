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
    // without a job who stands in an open bar at 23:00.
    public static partial class Handlers
    {
        static void RegisterForceNightTown()
        {
            Dispatcher.Register("npcgrouphome_force", delegate (Args a) { return FntRun(a, 0); });
            Dispatcher.Register("nightlifestay_force", delegate (Args a) { return FntRun(a, 1); });
        }

        static readonly string[] kFntSwitch = { "npcgrouphome", "nightlifestay" };
        static readonly int[] kFntWould = { 102010, 102013 };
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
            object hours = MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType());
            Type t = typeof(MetaAutonomyTuning);
            string opens = "HourOpen", closes = "HourClose";
            Bartending.BarData bar;
            if (Bartending.TryGetBarData(l.GetMetaAutonomyType, out bar) && bar.HasHours()) { hours = bar; t = typeof(Bartending.BarData); opens = "mHourOpen"; closes = "mHourClose"; }
            object a = FntGet(hours, t, opens), b = FntGet(hours, t, closes);
            try
            {
                FntSet(hours, t, opens, (SimClock.HoursPassedOfDay + 1f) % 24f);
                FntSet(hours, t, closes, (SimClock.HoursPassedOfDay + 2f) % 24f);
                if (l.IsOpenVenue()) throw new McpException("setup: the place still counts as open (a bachelor party there?)");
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
            if (op == "setup") { FntUndo(); sFntSet = true; FntSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFntSet; FntUndo(); return r; }
            if (!sFntSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 102015) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFntBase = (int[])c.Clone(); FntTrigger(part, r); return r; }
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

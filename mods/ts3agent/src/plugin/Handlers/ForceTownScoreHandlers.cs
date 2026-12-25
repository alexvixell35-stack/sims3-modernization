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
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;

namespace Ts3Agent
{
    // Forced repros for docs/11503 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Each step asks EA's own method once per arm; see the line it prints.
    public static partial class Handlers
    {
        static void RegisterForceTownScore()
        {
            Dispatcher.Register("laundryleave_force", delegate (Args a) { return FtsqRun(a, 0); });
            Dispatcher.Register("venuelastplace_force", delegate (Args a) { return FtsqRun(a, 1); });
            Dispatcher.Register("nightday_force", delegate (Args a) { return FtsqRun(a, 2); });
            Dispatcher.Register("venuenowant_force", delegate (Args a) { return FtsqRun(a, 3); });
            Dispatcher.Register("familyfits_force", delegate (Args a) { return FtsqRun(a, 4); });
            Dispatcher.Register("staffguests_force", delegate (Args a) { return FtsqRun(a, 5); });
        }

        static readonly string[] kFtsqSwitch = { "laundryleave", "venuelastplace", "nightday", "venuenowant", "familyfits", "staffguests" };
        static readonly int[] kFtsqWould = { 102040, 102043, 102046, 102049, 102052, 102055 };
        const BindingFlags kFtsqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtsqBase;
        static bool sFtsqSet;
        static Sim sFtsqA;
        static WashingMachine sFtsqWasher;
        static string sFtsqText;
        static bool sFtsqBug;
        delegate void FtsqMetaFn(IMetaObject o, CommodityKind c);
        delegate List<Sim> FtsqWithFn(Sim s);
        delegate int FtsqIntFn();

        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FtsqPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FtsqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n, ProductVersion.EP2) as GameObject;
                T t = g as T;
                if (t != null) { sFtsqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFtsqMade = new List<GameObject>();
        delegate void FtsqVoidFn();
        static object FtsqGet(object o, Type t, string f) { return t.GetField(f, kFtsqAll).GetValue(o); }
        static void FtsqSet(object o, Type t, string f, object v) { t.GetField(f, kFtsqAll).SetValue(o, v); }
        static Delegate FtsqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFtsqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FtsqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFtsqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static object FtsqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtsqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FtsqUndo(); sFtsqSet = true;
                FtsqSetup(part, r);
                return r;
            }
            if (op == "undo") { r["undone"] = sFtsqSet; FtsqUndo(); return r; }
            if (!sFtsqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 102057) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtsqBase = (int[])c.Clone(); FtsqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtsqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtsqWould[part];
            int would = c[ws] - sFtsqBase[ws], fixd = c[ws + 1] - sFtsqBase[ws + 1], err = c[ws + 2] - sFtsqBase[ws + 2];
            bool bug;
            string detail = FtsqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtsqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtsqSwitch[part];
            switch (sw)
            {
                case "laundryleave":
                {
                    Lot at = null;
                    foreach (Lot l in LotManager.AllLots) if (at == null && l != null && l.IsCommunityLot && !l.IsWorldLot && !Household.ActiveHousehold.AllActors.Exists(delegate (Sim m) { return m.LotCurrent == l; }) && l.IsOpenVenue()) at = l;
                    if (at == null) throw new McpException("no open community lot without the household");
                    sFtsqWasher = FtsqObj<WashingMachine>("washerCheap", "washerExpensive");
                    if (!sFtsqMade.Contains(sFtsqWasher)) throw new McpException("no new washer could be made");  // never somebody's own
                    sFtsqWasher.SetPosition(at.GetCenterPosition());
                    sFtsqWasher.AddToWorld();
                    if (sFtsqWasher.LotCurrent != at) throw new McpException("the washer is not on the lot");
                    break;
                }
                case "nightday":
                {
                    sFtsqA = FtsqPick();
                    break;
                }
                case "venuenowant":
                {
                    sFtsqA = FtsqPick();
                    break;
                }
            }
        }

        static void FtsqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtsqSwitch[part];
            switch (sw)
            {
                case "laundryleave":
                {
                    FtsqLaundry();
                    break;
                }
                case "venuelastplace":
                {
                    float empty = Autonomy.ScoreMetaObject(0f, 0f, 5.6f, 30f), four = Autonomy.ScoreMetaObject(0f, 4f, 5.6f, 30f), five = Autonomy.ScoreMetaObject(0f, 5f, 5.6f, 30f), quiet = Autonomy.ScoreMetaObject(0f, 0f, 0.5f, 30f);
                    sFtsqBug = five > four;
                    sFtsqText = "a park that wants 5.6 pulls " + empty + " empty, " + four + " with four, " + five + " with five visitors; a quiet place that wants half a Sim " + quiet;
                    break;
                }
                case "nightday":
                {
                    MetaAutonomyTuning t = new MetaAutonomyTuning(MetaAutonomyVenueType.DanceClubRave);
                    t.Intensity = t.Intensity_Downtown = 60f;
                    t.HourOpen = 17f; t.HourClose = 4f;
                    t.EncouragedDays = new PairedListDictionary<DaysOfTheWeek, float>();
                    t.EncouragedDays.Add(SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, 1f).DayOfWeek, 5f);
                    float pull = t.GetIntensity(null, sFtsqA);
                    sFtsqBug = pull < 299f;
                    sFtsqText = "a club that is open from 17 to 4, five times the pull on the day it opened: at " + SimClock.HoursPassedOfDay.ToString("0.0") + " it pulls " + pull;
                    break;
                }
                case "venuenowant":
                {
                    Lot none = null;
                    foreach (Lot l in LotManager.AllLots)
                        if (none == null && l != null && l.IsCommunityLot && !l.IsWorldLot && l != sFtsqA.LotCurrent && l.GetMetaAutonomyType != Lot.MetaAutonomyType.FestivalLot && l.MetaAds.Count > 0 && l.GetScheduledGigForToday() == null
                            && !(Autonomy.GetDesiredNumSimsForMetaObject(l, MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType()), SimClock.HoursPassedOfDay, true) > 0f)) none = l;
                    if (none == null) throw new McpException("every lot wants somebody now");
                    Autonomy a = sFtsqA.Autonomy;
                    if (a.ShouldRunLocalAutonomy) throw new McpException("the townie is watched");
                    FieldInfo f = typeof(Autonomy).GetField("mHasBeenScored", kFtsqAll);
                    f.SetValue(a, null);
                    ((FtsqMetaFn)FtsqFn(typeof(FtsqMetaFn), a, typeof(Autonomy), "ScoreInteractionsForMetaObject"))(none, CommodityKind.None);
                    sFtsqBug = f.GetValue(a) != null;  // EA notes there what it has scored
                    f.SetValue(a, null);
                    float most = 0f;
                    foreach (object o in none.MetaAds) most = Math.Max(most, a.CalculateScore((InteractionObjectPair)o));
                    f.SetValue(a, null);
                    sFtsqText = none.GetMetaAutonomyVenueType() + " wants nobody now: its visits were tested and scored " + sFtsqBug + ", their scores are " + most;
                    if (most > 0f) throw new McpException("a visit there has a score: " + sFtsqText);
                    break;
                }
                case "familyfits":
                {
                    Lot none = null;
                    foreach (Lot l in LotManager.AllLots)
                        if (none == null && l != null && l.IsCommunityLot && !l.IsWorldLot && !(Autonomy.GetDesiredNumSimsForMetaObject(l, MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType()), SimClock.HoursPassedOfDay, true) > 0f)) none = l;
                    if (none == null) throw new McpException("every lot wants somebody now");
                    sFtsqText = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (sFtsqText != null) break;
                        if (s == null || s.HasBeenDestroyed || s.IsSelectable || !s.IsHuman || s.LotHome == null || s.LotCurrent != s.LotHome || s.Household == null) continue;
                        int could = 0;
                        foreach (Sim o in s.Household.Sims) if (o.SimDescription.YoungAdultOrAbove && o.IsAvailableAsFollowerForMetaAutonomy(s)) could++;
                        if (could == 0) continue;
                        VisitCommunityLot v = (VisitCommunityLot)VisitCommunityLot.Singleton.CreateInstance(none, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                        List<Sim> with = null;
                        int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                        int was = c[102052] + c[102053];
                        for (int i = 0; i < 40 && (with == null || with.Count == 0 && c[102052] + c[102053] == was); i++) with = ((FtsqWithFn)FtsqFn(typeof(FtsqWithFn), v, typeof(VisitCommunityLot), "GetFollowers"))(s);
                        sFtsqBug = with.Count > 0;
                        sFtsqText = s.FullName + " goes to a " + none.GetMetaAutonomyVenueType() + " that wants nobody more and takes " + with.Count + " of " + could + " along";
                    }
                    if (sFtsqText == null) throw new McpException("no townie at home with a free adult of the family");
                    break;
                }
                case "staffguests":
                {
                    if (!FtsqHooked("TscStaffHook")) throw new McpException("staffguests_force trigger: no result: the hook is not in this game; staffguests is off by default and goes in only when it is on at load (package with --on kStaffguests)");
                    sFtsqText = null;
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (sFtsqText != null || l == null || !l.IsCommunityLot || l.IsWorldLot) continue;
                        int staff = 0, all = 0;
                        foreach (Sim s in l.GetSims()) { all++; if (s.SimDescription.HasActiveRole) staff++; }
                        if (staff == 0) continue;
                        int n = ((FtsqIntFn)FtsqFn(typeof(FtsqIntFn), l, typeof(Lot), "get_NumSimsGoingToOrAtThisLot"))();
                        sFtsqBug = n >= all;
                        sFtsqText = l.GetMetaAutonomyVenueType() + " with " + all + " Sims, " + staff + " of them staff: EA's count " + n;
                    }
                    if (sFtsqText == null) throw new McpException("no staff at work now");
                    break;
                }
            }
        }

        // Is this hook of ts3fixes in place (its own count of swaps)?
        static bool FtsqHooked(string hook)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                Type h = t == null ? null : t.GetNestedType(hook, BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo m = t == null ? null : t.GetMethod("EpSwapCount", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Type) }, null);
                if (h != null && m != null) return (int)m.Invoke(null, new object[] { h }) > 0;
            }
            throw new McpException("ts3fixes hook " + hook + " not found (ts3fixes not loaded, or an older package)");
        }

        // SIMULATED, all in this one command so that he cannot leave in between: a townie is set down on the washer's lot, counts as idle and
        // unwatched for the call, the washer is made his and done, and EA's own question is asked. Then he is put back.
        static void FtsqLaundry()
        {
            Lot at = sFtsqWasher.LotCurrent;
            FieldInfo head = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kFtsqAll), high = typeof(Autonomy).GetField("mbHighLOD", kFtsqAll);
            FieldInfo tick = typeof(Autonomy).GetField("mLODCheckTick", kFtsqAll), state = typeof(WashingMachine).GetField("mWashState", kFtsqAll);
            if (head == null || high == null || tick == null || state == null) throw new McpException("a field of EA was not found");
            List<Sim> not = new List<Sim>();
            for (int i = 0; i < 12; i++)
            {
                Sim s = FtsqPick(not.ToArray());
                not.Add(s);
                Vector3 from = s.Position;
                object busy = head.GetValue(s.InteractionQueue);
                bool topic = ActiveTopic.HasTopic(s, "Did Laundry");
                ulong id = s.SimDescription.SimDescriptionId;
                try
                {
                    s.SetPosition(at.GetCenterPosition());
                    head.SetValue(s.InteractionQueue, false);
                    high.SetValue(s.Autonomy, false);
                    tick.SetValue(s.Autonomy, Simulator.TicksElapsed());  // EA keeps this answer for the next ticks
                    // without a washer of his own nothing may keep him: else another reason of EA is measured
                    if (s.LotCurrent != at || s.CurrentInteraction != null || s.Autonomy.ShouldRunLocalAutonomy || s.IsSimInSituationWhichRulesOutMetaAutonomy) continue;
                    FtsqSet(sFtsqWasher, typeof(WashingMachine), "mWashCycleOwnerId", id);
                    state.SetValue(sFtsqWasher, Enum.Parse(state.FieldType, "HasCleanLaundry"));
                    bool kept = s.IsSimInSituationWhichRulesOutMetaAutonomy, his = sFtsqWasher.LaundryOwnerId == id;
                    sFtsqBug = kept && his;
                    sFtsqText = "simulated, an unwatched townie whose washer is done: may not leave " + kept + ", washer still his " + his + ", on the washer's lot " + (s.LotCurrent == at);
                    return;
                }
                finally
                {
                    FtsqSet(sFtsqWasher, typeof(WashingMachine), "mWashCycleOwnerId", 0UL);
                    s.SetPosition(from);
                    head.SetValue(s.InteractionQueue, busy);
                    tick.SetValue(s.Autonomy, long.MinValue);  // EA looks anew
                    if (!topic && ActiveTopic.HasTopic(s, "Did Laundry")) ActiveTopic.RemoveTopicFromSim(s, "Did Laundry");
                }
            }
            throw new McpException("no townie whom only the washer would keep on the lot");
        }

        static string FtsqRead(int part, out bool bug)
        {
            bug = sFtsqBug;
            return sFtsqText;
        }

        static void FtsqUndo()
        {
            sFtsqWasher = null;
            sFtsqA = null;
            foreach (GameObject g in sFtsqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFtsqMade.Clear();
            sFtsqSet = false; sFtsqBase = null;
        }
    }
}

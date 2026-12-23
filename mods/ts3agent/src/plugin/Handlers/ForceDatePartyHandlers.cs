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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12230 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Dates and parties are made with EA's own constructors and ended again; undo takes the moodlets away and puts the liking back.
    public static partial class Handlers
    {
        static void RegisterForceDateParty()
        {
            Dispatcher.Register("partybuffstay_force", delegate (Args a) { return FdtRun(a, 0); });
            Dispatcher.Register("dateownleave_force", delegate (Args a) { return FdtRun(a, 1); });
            Dispatcher.Register("datehalfresult_force", delegate (Args a) { return FdtRun(a, 2); });
            Dispatcher.Register("dateageup_force", delegate (Args a) { return FdtRun(a, 3); });
            Dispatcher.Register("partyswitchlot_force", delegate (Args a) { return FdtRun(a, 4); });
        }

        static readonly string[] kFdtSwitch = { "partybuffstay", "dateownleave", "datehalfresult", "dateageup", "partyswitchlot" };
        static readonly int[] kFdtWould = { 114550, 114553, 114556, 114559, 114562 };
        const BindingFlags kFdtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFdtBase;
        static bool sFdtSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FdtPick(params Sim[] not)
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

        static readonly CommodityKind[] kFdtMotives = { CommodityKind.Fun, CommodityKind.Social, CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Hygiene, CommodityKind.Bladder };
        delegate GroupingSituation.HappinessLevel FdtLevel(Sim s, bool date);
        delegate void FdtState(Situation s);
        delegate void FdtVoid();
        static Sim sFdtSim, sFdtOther, sFdtThird;
        static HouseParty sFdtParty;
        static float sFdtLiking;
        static bool sFdtRel, sFdtBug;
        static string sFdtWhat;

        static object FdtGet(object o, Type t, string f) { return t.GetField(f, kFdtAll).GetValue(o); }
        static void FdtSet(object o, Type t, string f, object v) { t.GetField(f, kFdtAll).SetValue(o, v); }
        static Delegate FdtFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFdtAll)); }  // bind-ok: EA's concrete methods
        static float FdtLiking() { return Relationship.Get(sFdtSim, sFdtOther, true).LTR.Liking; }
        static bool FdtStopped(Sim s) { BuffInstance b = s.BuffManager.GetElement(BuffNames.AwesomeParty); return b != null && b.mTimeoutPaused; }

        // A date of the active Sim with the NPC, made by EA's constructor. Liking is put to 0, so that it can go both ways.
        static void FdtDate()
        {
            GroupingSituation old = sFdtSim.GetSituationOfType<GroupingSituation>();
            if (old != null || sFdtOther.GetSituationOfType<GroupingSituation>() != null) throw new McpException("one of the two is in a group already");
            foreach (BuffNames b in new BuffNames[] { BuffNames.GreatDate, BuffNames.BadDate }) sFdtSim.BuffManager.RemoveElement(b);
            Relationship r = Relationship.Get(sFdtSim, sFdtOther, true);
            if (!sFdtRel) { sFdtRel = true; sFdtLiking = r.LTR.Liking; }
            new GroupingSituation(sFdtSim, sFdtOther, true);
            GroupingSituation g = sFdtSim.GetSituationOfType<GroupingSituation>();
            if (g == null || !g.RomanticGrouping || !g.AreBothSimsInDate(sFdtSim, sFdtOther)) throw new McpException("no date came about");
        }

        // What Sim.SetIsSleeping does to the group, without its other effects (a burglar may come).
        static void FdtFallAsleep(bool was)
        {
            FdtSet(sFdtSim, typeof(Sim), "mIsSleeping", true);
            try { GroupingSituation.RemoveSimFromGroupSituation(sFdtSim); }
            finally { FdtSet(sFdtSim, typeof(Sim), "mIsSleeping", was); }
            if (sFdtSim.GetSituationOfType<GroupingSituation>() != null) throw new McpException("the date did not end");
        }

        static void FdtParty(Sim host, Sim guest)
        {
            sFdtParty = new HouseParty(host.LotHome, host, new List<SimDescription>(new SimDescription[] { guest.SimDescription }), Sims3.SimIFace.CAS.OutfitCategories.Everyday, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 12f));
        }

        // The field behind SimDescription.Age, found by its value.
        static FieldInfo FdtAge(SimDescription d, CASAgeGenderFlags age)
        {
            for (Type t = d.GetType(); t != null; t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(kFdtAll | BindingFlags.DeclaredOnly))
                    if (!f.IsStatic && f.FieldType == typeof(CASAgeGenderFlags) && ((CASAgeGenderFlags)f.GetValue(d) & CASAgeGenderFlags.AgeMask) == age && f.Name == "mSimFlags") return f;
            throw new McpException("no field for the age");
        }

        static int FdtNotices()
        {
            int n = 0;
            System.Collections.IDictionary d = (System.Collections.IDictionary)FdtGet(Sims3.UI.NotificationManager.Instance, typeof(Sims3.UI.NotificationManager), "mNotifications");
            foreach (System.Collections.IList l in d.Values) n += l.Count;
            return n;
        }

        // The pass of the fix, without the wait of one minute after a load.
        static void FdtSweep()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("DatSweep");
                if (m == null) continue;
                ((FdtVoid)Delegate.CreateDelegate(typeof(FdtVoid), m))();  // bind-ok: our own static method
                return;
            }
            throw new McpException("Fixes.DatSweep not found (older ts3fixes package)");
        }

        static object FdtRun(Args a, int part)
        {
            RequireLive();
            string sw = kFdtSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FdtUndo(); sFdtSet = true; FdtSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFdtSet; FdtUndo(); return r; }
            if (!sFdtSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114564) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFdtBase = (int[])c.Clone(); FdtTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFdtBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFdtWould[part];
            int would = c[ws] - sFdtBase[ws], fixd = c[ws + 1] - sFdtBase[ws + 1], err = c[ws + 2] - sFdtBase[ws + 2];
            bool bug;
            string detail = FdtRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FdtSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFdtSwitch[part];
            switch (sw)
            {
                case "partybuffstay":
                {
                    sFdtSim = Sim.ActiveActor;
                    if (sFdtSim == null || sFdtSim.LotHome == null) throw new McpException("no active Sim with a home");
                    if (Party.IsGuestOrHostAtAParty(sFdtSim)) throw new McpException("the active Sim is at a party already");
                    sFdtOther = FdtPick(sFdtSim);
                    sFdtThird = FdtPick(sFdtSim, sFdtOther);
                    if (Party.IsGuestOrHostAtAParty(sFdtOther) || Party.IsGuestOrHostAtAParty(sFdtThird)) throw new McpException("a picked NPC is at a party already");
                    sFdtOther.BuffManager.RemoveElement(BuffNames.AwesomeParty);
                    sFdtThird.BuffManager.RemoveElement(BuffNames.AwesomeParty);
                    break;
                }
                case "dateownleave":
                {
                    sFdtSim = Sim.ActiveActor;
                    if (sFdtSim == null) throw new McpException("no active Sim");
                    sFdtOther = FdtPick(sFdtSim);
                    FdtDate();
                    break;
                }
                case "datehalfresult":
                {
                    sFdtSim = Sim.ActiveActor;
                    if (sFdtSim == null) throw new McpException("no active Sim");
                    sFdtOther = FdtPick(sFdtSim);
                    FdtDate();
                    break;
                }
                case "dateageup":
                {
                    sFdtSim = Sim.ActiveActor;
                    if (sFdtSim == null) throw new McpException("no active Sim");
                    sFdtOther = FdtPick(sFdtSim);
                    FdtDate();
                    break;
                }
                case "partyswitchlot":
                {
                    sFdtOther = FdtPick();
                    sFdtThird = FdtPick(sFdtOther);
                    if (sFdtOther.LotHome == null || Party.IsGuestOrHostAtAParty(sFdtOther)) throw new McpException("the picked host has no home or a party");
                    break;
                }
            }
        }

        static void FdtTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFdtSwitch[part];
            switch (sw)
            {
                case "partybuffstay":
                {
                    FdtParty(sFdtSim, sFdtOther);
                    sFdtParty.Guests.Add(sFdtOther);
                    SocialCallback.AddAwesomeParty(sFdtSim, sFdtOther, "Woo", null, null);
                    if (!FdtStopped(sFdtOther)) throw new McpException("the cheer gave no moodlet with a stopped timer");
                    sFdtParty.Exit();
                    sFdtParty = null;
                    bool stays = FdtStopped(sFdtOther);
                    sFdtThird.BuffManager.AddElementPaused(BuffNames.AwesomeParty, Origin.FromPartyAnimal);
                    if (!FdtStopped(sFdtThird)) throw new McpException("no moodlet for the second NPC");
                    FdtSweep();
                    bool old = FdtStopped(sFdtThird);
                    sFdtBug = stays && old;
                    sFdtWhat = "a guest was cheered and the party was cut off: moodlet with a stopped timer " + stays + "; one left over from an earlier party, after the pass that follows a load: still there " + old;
                    if (stays != old) throw new McpException("only one of the two parts changed: " + sFdtWhat);
                    break;
                }
                case "dateownleave":
                {
                    bool asleep = (bool)FdtGet(sFdtSim, typeof(Sim), "mIsSleeping");
                    // The partner's motives and mood are set only for this step. The mood value follows moodlets over game minutes, so a
                    // moodlet added here would not count yet: the value itself is set, a little above EA's own limit for a good date.
                    float[] had = new float[kFdtMotives.Length];
                    for (int k = 0; k < had.Length; k++) had[k] = sFdtOther.Motives.GetValue(kFdtMotives[k]);
                    MoodManager mm = sFdtOther.MoodManager;
                    object mood = FdtGet(mm, typeof(MoodManager), "mMoodValue");
                    try
                    {
                        // a bad date first: it has to end without any result in both arms
                        sFdtOther.Motives.SetValue(CommodityKind.Fun, -100f);
                        FdtFallAsleep(asleep);
                        if (sFdtSim.BuffManager.HasElement(BuffNames.BadDate) || sFdtSim.BuffManager.HasElement(BuffNames.GreatDate) || FdtLiking() != sFdtLiking) throw new McpException("the bad date gave a result");
                        FdtDate();
                        foreach (CommodityKind k in kFdtMotives) sFdtOther.Motives.SetMax(k);
                        FdtSet(mm, typeof(MoodManager), "mMoodValue", (int)(float)FdtGet(null, typeof(GroupingSituation), "kMinDateMoodLevelForHappyExit") + 5);
                        GroupingSituation g = sFdtSim.GetSituationOfType<GroupingSituation>();
                        FdtSet(g, typeof(GroupingSituation), "mTimeSinceRomanticGroup", SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Hours, GroupingSituation.kMinimumTimeForSuccessfulDate + 1f));
                        FdtLevel level = (FdtLevel)FdtFn(typeof(FdtLevel), g, typeof(GroupingSituation), "GetLeavingHappiness");
                        if (level(sFdtOther, true) != GroupingSituation.HappinessLevel.Happy) throw new McpException("setup: the partner is not happy enough for a good date (mood " + sFdtOther.MoodManager.MoodValue + ")");
                        FdtFallAsleep(asleep);
                    }
                    finally
                    {
                        FdtSet(mm, typeof(MoodManager), "mMoodValue", mood);
                        for (int k = 0; k < had.Length; k++) sFdtOther.Motives.SetValue(kFdtMotives[k], had[k]);
                    }
                    bool great = sFdtSim.BuffManager.HasElement(BuffNames.GreatDate);
                    float gain = FdtLiking() - sFdtLiking;
                    sFdtBug = !great && gain == 0f;
                    sFdtWhat = "a good date of four hours ends because the own Sim falls asleep: Great Date moodlet " + great + ", liking changed " + (gain != 0f) + "; a bad date before it ended without a result";
                    if (great != (gain != 0f)) throw new McpException("half a result: " + sFdtWhat);
                    break;
                }
                case "datehalfresult":
                {
                    sFdtSim.GetSituationOfType<GroupingSituation>().LeaveGroup(sFdtSim, GroupingSituation.LeavingReasons.PdaWithOther);
                    bool lost = FdtLiking() < sFdtLiking, bad = sFdtSim.BuffManager.HasElement(BuffNames.BadDate);
                    if (!lost) throw new McpException("no liking was lost (was " + sFdtLiking + ")");
                    sFdtBug = !bad;
                    sFdtWhat = "the own Sim sees the partner kiss somebody else: liking lost True, Bad Date moodlet " + bad;
                    break;
                }
                case "dateageup":
                {
                    GroupingSituation g = sFdtSim.GetSituationOfType<GroupingSituation>();
                    SimDescription d = sFdtOther.SimDescription;
                    CASAgeGenderFlags age = d.Age;
                    FieldInfo f = FdtAge(d, age);
                    try
                    {
                        f.SetValue(d, (CASAgeGenderFlags)f.GetValue(d) & ~CASAgeGenderFlags.AgeMask | CASAgeGenderFlags.Teen);
                        if (!d.Teen) throw new McpException("the age field did not take");
                        EventTracker.SendEvent(new SimDescriptionEvent(EventTypeId.kSimAgeTransition, d));
                    }
                    finally { f.SetValue(d, (CASAgeGenderFlags)f.GetValue(d) & ~CASAgeGenderFlags.AgeMask | age); }
                    bool on = sFdtSim.GetSituationOfType<GroupingSituation>() == g;
                    if (FdtLiking() != sFdtLiking || sFdtSim.BuffManager.HasElement(BuffNames.BadDate)) throw new McpException("the date was scored");
                    sFdtBug = on;
                    sFdtWhat = "EA reports the age-up of one of the two, who is now of another age group: date goes on " + on + ", result given False";
                    break;
                }
                case "partyswitchlot":
                {
                    FdtParty(sFdtOther, sFdtThird);
                    sFdtParty.Guests.Add(sFdtThird);
                    int before = FdtNotices();
                    ((FdtState)FdtFn(typeof(FdtState), sFdtParty, typeof(Situation), "SetState"))(new HouseParty.Happening(sFdtParty));
                    int begin = FdtNotices() - before;
                    if (!(sFdtParty.Child is HouseParty.Happening)) throw new McpException("the party did not begin");
                    ((FdtVoid)FdtFn(typeof(FdtVoid), sFdtParty, typeof(HouseParty), "OnStartedPartyFinishes"))();
                    int end = FdtNotices() - before - begin;
                    sFdtBug = begin > 0 && end > 0;
                    sFdtWhat = "party of a family that isn't played: notices at the beginning " + begin + ", at the end " + end + "; the party began True";
                    if ((begin > 0) != (end > 0)) throw new McpException("only one of the two notices changed: " + sFdtWhat);
                    break;
                }
            }
        }

        static string FdtRead(int part, out bool bug)
        {
            bug = sFdtBug;
            return sFdtWhat;
        }

        static void FdtUndo()
        {
            if (sFdtParty != null) sFdtParty.Exit();
            if (sFdtRel)
            {
                GroupingSituation g = sFdtSim.GetSituationOfType<GroupingSituation>();
                if (g != null) g.Exit();
                Relationship.Get(sFdtSim, sFdtOther, true).LTR.SetLiking(sFdtLiking);
            }
            foreach (Sim s in new Sim[] { sFdtSim, sFdtOther, sFdtThird })
                if (s != null && !s.HasBeenDestroyed)
                    foreach (BuffNames b in new BuffNames[] { BuffNames.AwesomeParty, BuffNames.GreatDate, BuffNames.BadDate, BuffNames.ThrewLameParty, BuffNames.ThrewAGreatParty }) s.BuffManager.RemoveElement(b);
            sFdtSim = null; sFdtOther = null; sFdtThird = null; sFdtParty = null; sFdtRel = false; sFdtWhat = null; sFdtBug = false;
            sFdtSet = false; sFdtBase = null;
        }
    }
}

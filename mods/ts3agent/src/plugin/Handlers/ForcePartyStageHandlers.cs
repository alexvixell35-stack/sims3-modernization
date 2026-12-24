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
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12218 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // costumeguest asks a party object of the test's own. simfestnostars gives a townie the job of a performer, as EA's code does; never
    // save afterwards.
    public static partial class Handlers
    {
        static void RegisterForcePartyStage()
        {
            Dispatcher.Register("costumeguest_force", delegate (Args a) { return FpsqRun(a, 0); });
            Dispatcher.Register("simfestnostars_force", delegate (Args a) { return FpsqRun(a, 1); });
        }

        static readonly string[] kFpsqSwitch = { "costumeguest", "simfestnostars" };
        static readonly int[] kFpsqWould = { 114030, 114033 };
        const BindingFlags kFpsqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpsqBase;
        static bool sFpsqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpsqPick(params Sim[] not)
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

        delegate void FpsqWait();
        static readonly List<Sim> sFpsqCame = new List<Sim>();
        static Sim sFpsqGuest, sFpsqHost;
        static ShowStage sFpsqStage;
        static bool sFpsqBug, sFpsqMade;
        static string sFpsqWhat;

        static void FpsqSet(object o, Type t, string f, object v) { t.GetField(f, kFpsqAll).SetValue(o, v); }
        static Delegate FpsqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFpsqAll)); }  // bind-ok: EA's concrete method

        // A SimFest that waits for its first performer, this many hours before closing. The alarm of the test never comes due.
        static void FpsqBegin(Proprietor p, float hours)
        {
            FpsqAlarm();
            p.InitSimFest(SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, hours).Hour);
            sFpsqStage.InSimFest = true;
            sFpsqStage.mSimFestStartAlarm = sFpsqStage.AddAlarm(1000f, TimeUnit.Hours, delegate { }, "simfestnostars_force", AlarmType.NeverPersisted);
        }

        static void FpsqAlarm()
        {
            if (sFpsqStage.mSimFestStartAlarm != AlarmHandle.kInvalidHandle) sFpsqStage.RemoveAlarm(sFpsqStage.mSimFestStartAlarm);
            sFpsqStage.mSimFestStartAlarm = AlarmHandle.kInvalidHandle;
        }

        static void FpsqEnd()
        {
            FpsqAlarm();
            sFpsqStage.InSimFest = false;
            sFpsqStage.OwnerProprietor = null;
            if (sFpsqHost.InteractionQueue != null) sFpsqHost.InteractionQueue.CancelAllInteractions();
        }

        // Sims with "watch the show" at this stage in their queue.
        static List<Sim> FpsqWatchers()
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.InteractionQueue == null) continue;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is ShowStage.WatchTheShow && i.Target == sFpsqStage) { l.Add(s); break; }
            }
            return l;
        }

        static object FpsqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpsqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpsqUndo(); sFpsqSet = true; FpsqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpsqSet; FpsqUndo(); return r; }
            if (!sFpsqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114035) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpsqBase = (int[])c.Clone(); FpsqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpsqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpsqWould[part];
            int would = c[ws] - sFpsqBase[ws], fixd = c[ws + 1] - sFpsqBase[ws + 1], err = c[ws + 2] - sFpsqBase[ws + 2];
            bool bug;
            string detail = FpsqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // The small stage of Showtime by its key: it is not among the products the buy catalogue lists, so buy_object finds none.
        // It goes on a community lot that is open now and has no performer (on a home lot EA may refuse the order of a townie who is not asked in),
        // else on the home lot; undo removes it.
        static void FpsqMake(Dictionary<string, object> r)
        {
            sFpsqStage = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98D191, 0x319E4F1D, 0x58000000)) as ShowStage;
            if (sFpsqStage == null) throw new McpException("setup: the game makes no show stage (Showtime is not installed)");
            sFpsqMade = true;
            List<Lot> lots = new List<Lot>();
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            foreach (Lot l in LotManager.AllLots) if (l != home && !l.IsWorldLot && l.IsCommunityLot) lots.Add(l);
            if (home != null) lots.Add(home);
            foreach (Lot l in LotManager.AllLots) if (l != home && !l.IsWorldLot && !l.IsCommunityLot) lots.Add(l);
            foreach (Lot l in lots)
            {
                Vector3 pos = l.GetCenterPosition(), fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(sFpsqStage, ref pos, ref fwd) && !NearLotCorner(sFpsqStage, l, ref pos, ref fwd)) continue;
                if (LotManager.GetLotAtPoint(pos) != l) continue;
                sFpsqStage.SetPosition(pos);
                sFpsqStage.SetForward(fwd);
                sFpsqStage.AddToWorld();
                r["stage"] = "made on lot " + l.LotId.ToString("X") + (l == home ? " (home)" : "");
                if (sFpsqStage.LotCurrent != l) throw new McpException("setup: the new show stage is not on its lot");
                float from, to;
                sFpsqStage.GetRoleTimes(out from, out to);
                if (!SimClock.IsTimeBetweenTimes(from, to)) continue;
                if (l.GetSims(delegate (Sim s) { return s.IsNPC && s.OccupationAsPerformanceCareer != null; }).Count > 0) continue;
                return;
            }
            throw new McpException("setup: no lot that is open now and has no performer has room for a show stage");
        }

        static void FpsqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpsqSwitch[part];
            switch (sw)
            {
                case "costumeguest":
                {
                    sFpsqGuest = FpsqPick();
                    break;
                }
                case "simfestnostars":
                {
                    foreach (ShowStage t in Sims3.Gameplay.Queries.GetObjects<ShowStage>()) if (t.InWorld && t.LotCurrent != null && !t.LotCurrent.IsWorldLot && !t.InUse && !t.ShowInProgress && !t.InSimFest && t.OwnerProprietor == null) { sFpsqStage = t; break; }
                    if (sFpsqStage == null) FpsqMake(r);
                    float from, to;
                    sFpsqStage.GetRoleTimes(out from, out to);
                    if (!SimClock.IsTimeBetweenTimes(from, to)) throw new McpException("the venue is closed now, open from " + from + " to " + to);
                    sFpsqHost = FpsqPick();
                    break;
                }
            }
        }

        static void FpsqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFpsqSwitch[part];
            switch (sw)
            {
                case "costumeguest":
                {
                    foreach (Type t in typeof(Party).Assembly.GetTypes())
                        if (t.Name == "Other" && t.GetMethod("PartyOutfitIsInappropriate", kFpsqAll) != null)
                            throw new McpException("setup: simler90's core is in this game and lets costumes pass itself, so EA's rule is not here and the fix stands down: run this case without the core");
                    CostumeParty party = new CostumeParty();  // never started, no guests: only its dress code is asked
                    FpsqSet(party, typeof(Party), "ClothingStyle", OutfitCategories.Everyday);  // as the phone sets it for "Costume"
                    bool costume = party.IsClothingStyleInappropriate(sFpsqGuest, OutfitCategories.Special);
                    bool own = party.IsClothingStyleInappropriate(sFpsqGuest, OutfitCategories.Everyday), swim = party.IsClothingStyleInappropriate(sFpsqGuest, OutfitCategories.Swimwear);
                    if (own || !swim) throw new McpException("everyday wear or swimwear is judged differently than by EA: " + own + ", " + swim);
                    sFpsqBug = costume;
                    sFpsqWhat = "guest at a costume party: costume is wrong " + costume + ", everyday wear is wrong False, swimwear is wrong True";
                    break;
                }
                case "simfestnostars":
                {
                    Lot lot = sFpsqStage.LotCurrent;
                    Role had = sFpsqHost.SimDescription.AssignedRole;
                    Proprietor p = new Proprietor();  // the host stands in for the proprietor during this one call
                    FpsqWait wait = (FpsqWait)FpsqFn(typeof(FpsqWait), sFpsqStage, typeof(ShowStage), "SimFestWaitForPerformers");
                    sFpsqHost.SimDescription.AssignedRole = p;
                    sFpsqStage.OwnerProprietor = sFpsqHost;
                    bool waiting;
                    int asked = 0;
                    string control = "not checked";
                    try
                    {
                        if (lot.GetSims(sFpsqStage.BasicNPCPerformerTest).Count > 0) throw new McpException("a performer is on the lot already");
                        // Two hours before closing: too late for a performer, too late for a new SimFest.
                        FpsqBegin(p, 2f);
                        wait();
                        waiting = sFpsqStage.InSimFest;
                        // Eight hours before closing: a performer can still come.
                        FpsqBegin(p, 8f);
                        List<Sim> before = FpsqWatchers();
                        wait();
                        foreach (Sim s in FpsqWatchers()) if (!before.Contains(s)) { asked++; sFpsqCame.Add(s); }
                        // The same performer still on the way when it gets too late: the SimFest must go on waiting.
                        foreach (Sim s in sFpsqCame)
                        {
                            if (s.LotCurrent == lot || !sFpsqStage.BasicNPCPerformerTest(s) || !sFpsqStage.InSimFest) continue;
                            FpsqBegin(p, 2f);
                            wait();
                            if (!sFpsqStage.InSimFest) throw new McpException("the SimFest was ended while a performer was on the way");
                            control = "still waiting for a performer on the way";
                            break;
                        }
                    }
                    finally { FpsqEnd(); sFpsqHost.SimDescription.AssignedRole = had; }
                    r["control"] = control;
                    if (waiting != (asked == 0)) throw new McpException("only one of the two: too late and nobody coming, still waiting " + waiting + "; time left, performers asked " + asked + ", townies fit to perform " + Household.AllTownieSimDescriptions(delegate (SimDescription d) { return d.IsHuman && d.YoungAdultOrAbove && !d.HasActiveRole; }).Count
                        + ", orders to watch refused (errors) " + ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[kFpsqWould[1] + 2] + ", before " + sFpsqBase[kFpsqWould[1] + 2]);
                    sFpsqBug = waiting;
                    sFpsqWhat = "SimFest without a performer: too late for one, still waiting " + waiting + "; time left, performers asked " + asked;
                    break;
                }
            }
        }

        static string FpsqRead(int part, out bool bug)
        {
            bug = sFpsqBug;
            return sFpsqWhat;
        }

        static void FpsqUndo()
        {
            foreach (Sim s in sFpsqCame) if (s != null && !s.HasBeenDestroyed && s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();
            sFpsqCame.Clear();
            if (sFpsqMade && sFpsqStage != null && !sFpsqStage.HasBeenDestroyed) sFpsqStage.Destroy();
            sFpsqMade = false;
            sFpsqGuest = null; sFpsqHost = null; sFpsqStage = null; sFpsqWhat = null; sFpsqBug = false;
            sFpsqSet = false; sFpsqBase = null;
        }
    }
}

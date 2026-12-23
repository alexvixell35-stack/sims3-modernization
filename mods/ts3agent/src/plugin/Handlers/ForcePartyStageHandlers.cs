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
            Dispatcher.Register("costumeguest_force", delegate (Args a) { return FpsRun(a, 0); });
            Dispatcher.Register("simfestnostars_force", delegate (Args a) { return FpsRun(a, 1); });
        }

        static readonly string[] kFpsSwitch = { "costumeguest", "simfestnostars" };
        static readonly int[] kFpsWould = { 114030, 114033 };
        const BindingFlags kFpsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpsBase;
        static bool sFpsSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpsPick(params Sim[] not)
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

        delegate void FpsWait();
        static readonly List<Sim> sFpsCame = new List<Sim>();
        static Sim sFpsGuest, sFpsHost;
        static ShowStage sFpsStage;
        static bool sFpsBug;
        static string sFpsWhat;

        static void FpsSet(object o, Type t, string f, object v) { t.GetField(f, kFpsAll).SetValue(o, v); }
        static Delegate FpsFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFpsAll)); }  // bind-ok: EA's concrete method

        // A SimFest that waits for its first performer, this many hours before closing. The alarm of the test never comes due.
        static void FpsBegin(Proprietor p, float hours)
        {
            FpsAlarm();
            p.InitSimFest(SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, hours).Hour);
            sFpsStage.InSimFest = true;
            sFpsStage.mSimFestStartAlarm = sFpsStage.AddAlarm(1000f, TimeUnit.Hours, delegate { }, "simfestnostars_force", AlarmType.NeverPersisted);
        }

        static void FpsAlarm()
        {
            if (sFpsStage.mSimFestStartAlarm != AlarmHandle.kInvalidHandle) sFpsStage.RemoveAlarm(sFpsStage.mSimFestStartAlarm);
            sFpsStage.mSimFestStartAlarm = AlarmHandle.kInvalidHandle;
        }

        static void FpsEnd()
        {
            FpsAlarm();
            sFpsStage.InSimFest = false;
            sFpsStage.OwnerProprietor = null;
            if (sFpsHost.InteractionQueue != null) sFpsHost.InteractionQueue.CancelAllInteractions();
        }

        // Sims with "watch the show" at this stage in their queue.
        static List<Sim> FpsWatchers()
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.InteractionQueue == null) continue;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is ShowStage.WatchTheShow && i.Target == sFpsStage) { l.Add(s); break; }
            }
            return l;
        }

        static object FpsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpsUndo(); sFpsSet = true; FpsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpsSet; FpsUndo(); return r; }
            if (!sFpsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114035) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpsBase = (int[])c.Clone(); FpsTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpsWould[part];
            int would = c[ws] - sFpsBase[ws], fixd = c[ws + 1] - sFpsBase[ws + 1], err = c[ws + 2] - sFpsBase[ws + 2];
            bool bug;
            string detail = FpsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpsSwitch[part];
            switch (sw)
            {
                case "costumeguest":
                {
                    sFpsGuest = FpsPick();
                    break;
                }
                case "simfestnostars":
                {
                    foreach (ShowStage t in Sims3.Gameplay.Queries.GetObjects<ShowStage>()) if (t.InWorld && t.LotCurrent != null && !t.LotCurrent.IsWorldLot && !t.InUse && !t.ShowInProgress && !t.InSimFest && t.OwnerProprietor == null) { sFpsStage = t; break; }
                    if (sFpsStage == null) throw new McpException("no free show stage (the repro's buy_object step buys one)");
                    float from, to;
                    sFpsStage.GetRoleTimes(out from, out to);
                    if (!SimClock.IsTimeBetweenTimes(from, to)) throw new McpException("the venue is closed now, open from " + from + " to " + to);
                    sFpsHost = FpsPick();
                    break;
                }
            }
        }

        static void FpsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFpsSwitch[part];
            switch (sw)
            {
                case "costumeguest":
                {
                    CostumeParty party = new CostumeParty();  // never started, no guests: only its dress code is asked
                    FpsSet(party, typeof(Party), "ClothingStyle", OutfitCategories.Everyday);  // as the phone sets it for "Costume"
                    bool costume = party.IsClothingStyleInappropriate(sFpsGuest, OutfitCategories.Special);
                    bool own = party.IsClothingStyleInappropriate(sFpsGuest, OutfitCategories.Everyday), swim = party.IsClothingStyleInappropriate(sFpsGuest, OutfitCategories.Swimwear);
                    if (own || !swim) throw new McpException("everyday wear or swimwear is judged differently than by EA: " + own + ", " + swim);
                    sFpsBug = costume;
                    sFpsWhat = "guest at a costume party: costume is wrong " + costume + ", everyday wear is wrong False, swimwear is wrong True";
                    break;
                }
                case "simfestnostars":
                {
                    Lot lot = sFpsStage.LotCurrent;
                    Role had = sFpsHost.SimDescription.AssignedRole;
                    Proprietor p = new Proprietor();  // the host stands in for the proprietor during this one call
                    FpsWait wait = (FpsWait)FpsFn(typeof(FpsWait), sFpsStage, typeof(ShowStage), "SimFestWaitForPerformers");
                    sFpsHost.SimDescription.AssignedRole = p;
                    sFpsStage.OwnerProprietor = sFpsHost;
                    bool waiting;
                    int asked = 0;
                    string control = "not checked";
                    try
                    {
                        if (lot.GetSims(sFpsStage.BasicNPCPerformerTest).Count > 0) throw new McpException("a performer is on the lot already");
                        // Two hours before closing: too late for a performer, too late for a new SimFest.
                        FpsBegin(p, 2f);
                        wait();
                        waiting = sFpsStage.InSimFest;
                        // Eight hours before closing: a performer can still come.
                        FpsBegin(p, 8f);
                        List<Sim> before = FpsWatchers();
                        wait();
                        foreach (Sim s in FpsWatchers()) if (!before.Contains(s)) { asked++; sFpsCame.Add(s); }
                        // The same performer still on the way when it gets too late: the SimFest must go on waiting.
                        foreach (Sim s in sFpsCame)
                        {
                            if (s.LotCurrent == lot || !sFpsStage.BasicNPCPerformerTest(s) || !sFpsStage.InSimFest) continue;
                            FpsBegin(p, 2f);
                            wait();
                            if (!sFpsStage.InSimFest) throw new McpException("the SimFest was ended while a performer was on the way");
                            control = "still waiting for a performer on the way";
                            break;
                        }
                    }
                    finally { FpsEnd(); sFpsHost.SimDescription.AssignedRole = had; }
                    r["control"] = control;
                    if (waiting != (asked == 0)) throw new McpException("only one of the two: too late and nobody coming, still waiting " + waiting + "; time left, performers asked " + asked);
                    sFpsBug = waiting;
                    sFpsWhat = "SimFest without a performer: too late for one, still waiting " + waiting + "; time left, performers asked " + asked;
                    break;
                }
            }
        }

        static string FpsRead(int part, out bool bug)
        {
            bug = sFpsBug;
            return sFpsWhat;
        }

        static void FpsUndo()
        {
            foreach (Sim s in sFpsCame) if (s != null && !s.HasBeenDestroyed && s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();
            sFpsCame.Clear();
            sFpsGuest = null; sFpsHost = null; sFpsStage = null; sFpsWhat = null; sFpsBug = false;
            sFpsSet = false; sFpsBase = null;
        }
    }
}

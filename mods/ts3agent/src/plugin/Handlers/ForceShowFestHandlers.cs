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
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.PerformanceObjects;

namespace Ts3Agent
{
    // Forced repros for docs/8605 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs. performerjobs makes real performers of some townies; the harness does not save.
    public static partial class Handlers
    {
        static void RegisterForceShowFest()
        {
            Dispatcher.Register("proprietorjuice_force", delegate (Args a) { return FsfRun(a, 0); });
            Dispatcher.Register("grouptickets_force", delegate (Args a) { return FsfRun(a, 1); });
            Dispatcher.Register("simfestcrowd_force", delegate (Args a) { return FsfRun(a, 2); });
            Dispatcher.Register("performerjobs_force", delegate (Args a) { return FsfRun(a, 3); });
        }

        static readonly string[] kFsfSwitch = { "proprietorjuice", "grouptickets", "simfestcrowd", "performerjobs" };
        static readonly int[] kFsfWould = { 73150, 73153, 73156, 73159 };
        const BindingFlags kFsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsfBase;
        static bool sFsfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsfPick(params Sim[] not)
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
        static T FsfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsfMade = new List<GameObject>();
        delegate void FsfVoidFn();
        static object FsfGet(object o, Type t, string f) { return t.GetField(f, kFsfAll).GetValue(o); }
        static void FsfSet(object o, Type t, string f, object v) { t.GetField(f, kFsfAll).SetValue(o, v); }
        static Delegate FsfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsfAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFsfSims = new Sim[2];
        static ShowVenue sFsfVenue;
        static ShowStage sFsfStage;
        static Sim sFsfHost;
        static bool sFsfBug;
        static string sFsfWhat;
        delegate string FsfNameFn(Sim a, ShowVenue v, Sims3.Gameplay.Autonomy.InteractionObjectPair i);

        static object FsfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsfUndo(); sFsfSet = true; FsfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsfSet; FsfUndo(); return r; }
            if (!sFsfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 73161) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsfBase = (int[])c.Clone(); FsfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsfWould[part];
            int would = c[ws] - sFsfBase[ws], fixd = c[ws + 1] - sFsfBase[ws + 1], err = c[ws + 2] - sFsfBase[ws + 2];
            bool bug;
            string detail = FsfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsfSwitch[part];
            switch (sw)
            {
                case "grouptickets":
                {
                    foreach (ShowVenue v in Sims3.Gameplay.Queries.GetObjects<ShowVenue>()) { sFsfVenue = v; break; }
                    if (sFsfVenue == null) throw new McpException("grouptickets_force: no theatre or stadium");
                    foreach (Household h in Household.GetHouseholdsLivingInWorld())
                    {
                        if (h.IsActive) continue;
                        int n = 0;
                        foreach (Sim s in h.Sims) if (s.IsHuman && s.InWorld && s.SimDescription.YoungAdultOrAbove && !s.HasTrait(TraitNames.ComplimentaryEntertainment) && sFsfVenue.CalculateShowPrice(s) > 0 && s.GetSituationOfType<Sims3.Gameplay.Situations.GroupingSituation>() == null) { sFsfSims[n++] = s; if (n == 2) break; }
                        if (n == 2) break;
                        sFsfSims[0] = null;
                    }
                    if (sFsfSims[1] == null) throw new McpException("grouptickets_force: no NPC household with two adults who pay");
                    break;
                }
                case "simfestcrowd":
                {
                    foreach (ShowStage t in Sims3.Gameplay.Queries.GetObjects<ShowStage>()) if (t.InWorld && !t.InUse && !t.ShowInProgress && !t.InSimFest) { sFsfStage = t; break; }
                    if (sFsfStage == null) throw new McpException("simfestcrowd_force: no free show stage (the repro's buy_object step buys one)");
                    foreach (Sim s in sFsfStage.LotCurrent.GetSims()) { sFsfSims[0] = s; break; }
                    if (sFsfSims[0] == null) throw new McpException("simfestcrowd_force: nobody is on the lot of the stage");
                    sFsfHost = sFsfStage.OwnerProprietor;
                    break;
                }
                case "performerjobs":
                {
                    foreach (ShowStage t in Sims3.Gameplay.Queries.GetObjects<ShowStage>()) if (t.InWorld) { sFsfStage = t; break; }
                    if (sFsfStage == null) throw new McpException("performerjobs_force: no show stage (the repro's buy_object step buys one)");
                    int jobs = 0, free = 0;
                    foreach (SimDescription d in Household.AllTownieSimDescriptions()) if (d.IsHuman && d.YoungAdultOrAbove && !d.HasActiveRole) { if (d.Occupation == null) free++; else if (!(d.Occupation is PerformanceCareer)) jobs++; }
                    if (jobs == 0 || free == 0) throw new McpException("performerjobs_force: townies with a job " + jobs + ", without " + free);
                    break;
                }
            }
        }

        static void FsfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsfSwitch[part];
            switch (sw)
            {
                case "proprietorjuice":
                {
                    throw new McpException("no forced repro: it needs a venue with a proprietor on duty who serves drinks");
                    break;
                }
                case "grouptickets":
                {
                    Sim lead = sFsfSims[0], other = sFsfSims[1];
                    lead.TraitManager.AddHiddenElement(TraitNames.ComplimentaryEntertainment);  // the leader has free entry
                    Type t = typeof(ShowVenue).GetNestedType("AttendShowWithGroup", kFsfAll);
                    Sims3.Gameplay.Situations.GroupingSituation g = new Sims3.Gameplay.Situations.GroupingSituation(lead, other, false);
                    string name = ((FsfNameFn)Delegate.CreateDelegate(typeof(FsfNameFn), t.GetMethod("GetInteractionNameShared", kFsfAll)))(lead, sFsfVenue, null);  // bind-ok: static
                    g.Exit();
                    lead.TraitManager.RemoveElement(TraitNames.ComplimentaryEntertainment);
                    sFsfBug = name.IndexOf(sFsfVenue.CalculateShowPrice(other).ToString()) < 0;
                    sFsfWhat = "a leader with free entry takes the other one in for nothing " + sFsfBug;
                    break;
                }
                case "simfestcrowd":
                {
                    Lot lot = sFsfStage.LotCurrent;
                    List<Sim> had = new List<Sim>();
                    foreach (Sim s in LotManager.Actors) if (s.LotCurrent != lot && s.IsGreetedOnLot(lot)) had.Add(s);
                    sFsfStage.OwnerProprietor = sFsfSims[0];  // the host stands on the lot
                    sFsfStage.InSimFest = true;
                    object alarm = FsfGet(sFsfStage, typeof(ShowStage), "mSimFestStartAlarm");
                    FsfSet(sFsfStage, typeof(ShowStage), "mSimFestStartAlarm", new AlarmHandle(1uL, 1u));  // the wait for performers has begun
                    int came = 0;
                    try
                    {
                        sFsfStage.PullAudienceToLot(lot.GetSimsCount());  // one guest more than there are, not counting the host
                        foreach (Sim s in LotManager.Actors) if (s.LotCurrent != lot && s.IsGreetedOnLot(lot) && !had.Contains(s)) { came++; s.RemoveSimGreetedOnLot(lot); s.InteractionQueue.CancelAllInteractions(); }
                    }
                    finally { sFsfStage.InSimFest = false; sFsfStage.OwnerProprietor = sFsfHost; FsfSet(sFsfStage, typeof(ShowStage), "mSimFestStartAlarm", alarm); }
                    sFsfBug = came == 0;
                    sFsfWhat = "one more guest was wanted and nobody was called " + sFsfBug;
                    break;
                }
                case "performerjobs":
                {
                    Dictionary<SimDescription, Occupation> had = new Dictionary<SimDescription, Occupation>();
                    foreach (SimDescription d in Household.AllTownieSimDescriptions()) if (d.Occupation != null && !(d.Occupation is PerformanceCareer)) had[d] = d.Occupation;
                    int lost = 0, made = 0;
                    for (int n = 0; n < 25 && lost == 0; n++)
                    {
                        sFsfStage.CreateAnNPCPerformer();
                        made++;
                        foreach (KeyValuePair<SimDescription, Occupation> p in had) if (p.Key.Occupation != p.Value) lost++;
                    }
                    sFsfBug = lost > 0;
                    sFsfWhat = "a townie lost a job because a performer was needed " + sFsfBug;
                    r["made"] = made;
                    break;
                }
            }
        }

        static string FsfRead(int part, out bool bug)
        {
            bug = sFsfBug;
            return sFsfWhat;
        }

        static void FsfUndo()
        {
            foreach (GameObject g in sFsfMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFsfMade.Clear();
            sFsfSims[0] = null; sFsfSims[1] = null; sFsfVenue = null; sFsfStage = null; sFsfHost = null; sFsfWhat = null; sFsfBug = false;
            sFsfSet = false; sFsfBase = null;
        }
    }
}

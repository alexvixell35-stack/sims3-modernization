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
            Dispatcher.Register("proprietorjuice_force", delegate (Args a) { return FsfwRun(a, 0); });
            Dispatcher.Register("grouptickets_force", delegate (Args a) { return FsfwRun(a, 1); });
            Dispatcher.Register("simfestcrowd_force", delegate (Args a) { return FsfwRun(a, 2); });
            Dispatcher.Register("performerjobs_force", delegate (Args a) { return FsfwRun(a, 3); });
        }

        static readonly string[] kFsfwSwitch = { "proprietorjuice", "grouptickets", "simfestcrowd", "performerjobs" };
        static readonly int[] kFsfwWould = { 73150, 73153, 73156, 73159 };
        const BindingFlags kFsfwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsfwBase;
        static bool sFsfwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsfwPick(params Sim[] not)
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
        static T FsfwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsfwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsfwMade = new List<GameObject>();
        delegate void FsfwVoidFn();
        static object FsfwGet(object o, Type t, string f) { return t.GetField(f, kFsfwAll).GetValue(o); }
        static void FsfwSet(object o, Type t, string f, object v) { t.GetField(f, kFsfwAll).SetValue(o, v); }
        static Delegate FsfwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsfwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsfwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsfwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFsfwSims = new Sim[2];
        static ShowVenue sFsfwVenue;
        static ShowStage sFsfwStage;
        static Sim sFsfwHost;
        static bool sFsfwBug;
        static string sFsfwWhat;
        delegate string FsfwNameFn(Sim a, ShowVenue v, Sims3.Gameplay.Autonomy.InteractionObjectPair i);

        static object FsfwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsfwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsfwUndo(); sFsfwSet = true; FsfwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsfwSet; FsfwUndo(); return r; }
            if (!sFsfwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 73161) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsfwBase = (int[])c.Clone(); FsfwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsfwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsfwWould[part];
            int would = c[ws] - sFsfwBase[ws], fixd = c[ws + 1] - sFsfwBase[ws + 1], err = c[ws + 2] - sFsfwBase[ws + 2];
            bool bug;
            string detail = FsfwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsfwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsfwSwitch[part];
            switch (sw)
            {
                case "grouptickets":
                {
                    foreach (ShowVenue v in Sims3.Gameplay.Queries.GetObjects<ShowVenue>()) if (FsfwShow(v) != null) { sFsfwVenue = v; break; }
                    if (sFsfwVenue == null) throw new McpException("setup: no venue whose show can be set");
                    foreach (Household h in Household.GetHouseholdsLivingInWorld())
                    {
                        if (h.IsActive) continue;
                        int n = 0;
                        foreach (Sim s in h.Sims) if (s.IsHuman && s.InWorld && s.SimDescription.YoungAdultOrAbove && !(s.Occupation is Journalism) && !s.HasTrait(TraitNames.ComplimentaryEntertainment) && sFsfwVenue.CalculateShowPrice(s) > 0 && s.GetSituationOfType<Sims3.Gameplay.Situations.GroupingSituation>() == null) { sFsfwSims[n++] = s; if (n == 2) break; }
                        if (n == 2) break;
                        sFsfwSims[0] = null;
                    }
                    if (sFsfwSims[1] == null) throw new McpException("grouptickets_force: no NPC household with two adults who pay");
                    break;
                }
                case "simfestcrowd":
                {
                    foreach (ShowStage t in Sims3.Gameplay.Queries.GetObjects<ShowStage>()) if (t.InWorld && !t.InUse && !t.ShowInProgress && !t.InSimFest) { sFsfwStage = t; break; }
                    if (sFsfwStage == null) sFsfwStage = ForceShowStageMake(sFsfwMade, false, r);
                    foreach (Sim s in sFsfwStage.LotCurrent.GetSims()) { sFsfwSims[0] = s; break; }
                    if (sFsfwSims[0] == null) throw new McpException("simfestcrowd_force: nobody is on the lot of the stage");
                    sFsfwHost = sFsfwStage.OwnerProprietor;
                    break;
                }
                case "performerjobs":
                {
                    foreach (ShowStage t in Sims3.Gameplay.Queries.GetObjects<ShowStage>()) if (t.InWorld) { sFsfwStage = t; break; }
                    if (sFsfwStage == null) sFsfwStage = ForceShowStageMake(sFsfwMade, false, r);
                    int jobs = 0, free = 0, acts = 0;
                    foreach (SimDescription d in Household.AllTownieSimDescriptions()) if (d.IsHuman && d.YoungAdultOrAbove && !d.HasActiveRole) { if (d.Occupation == null) free++; else if (d.Occupation is PerformanceCareer) acts++; else jobs++; }
                    // EA is asked with a small pool: these four in work and one without. Our numbers: 4 and 5 calls, so that chance misses them once in 3,000 runs.
                    int own = 0;
                    {
                        foreach (SimDescription d in Household.AllTownieSimDescriptions())
                        {
                            if (own >= 4 || free <= kFsfwCalls) break;
                            if (!d.IsHuman || !d.YoungAdultOrAbove || d.HasActiveRole || d.Occupation != null) continue;
                            if (d.CreatedSim == null)  // a townie without a body: EA gives him no job. He gets one on the lot of the stage until undo
                            {
                                if (d.Instantiate(sFsfwStage.LotCurrent) == null) continue;
                                sFsfwBodies.Add(d);
                            }
                            if (FsfwHire(d)) { own++; free--; }
                        }
                    }
                    if (own < 4 || free < kFsfwCalls) throw new McpException("setup: townies given a job " + own + " of 4 wanted, without " + free + " of " + kFsfwCalls + " wanted");
                    r["pool"] = "with a job " + jobs + ", given one " + own + ", without " + free + ", performers " + acts;
                    break;
                }
            }
        }

        // Where a venue keeps the show that is on: Theatre and StellarObservatory, Stadium and the others. Null: a venue without it.
        static FieldInfo FsfwShow(ShowVenue v) { return v.GetType().GetField("mCurShowType", kFsfwAll) ?? v.GetType().GetField("mShowType", kFsfwAll); }

        static readonly Dictionary<SimDescription, Occupation> sFsfwHired = new Dictionary<SimDescription, Occupation>();  // jobs given by op setup
        static readonly List<SimDescription> sFsfwBodies = new List<SimDescription>();  // townies who had no body before the test
        static readonly List<SimDescription> sFsfwNew = new List<SimDescription>();  // townies without a job of their own before the test

        const int kFsfwCalls = 5;

        // Only marks a townie as "has a role" for EA's ValidPerformer.
        sealed class FsfwRole : Sims3.Gameplay.Roles.Role { public FsfwRole() { mIsActive = true; } }

        // EA's own pick among the townies hired by op setup and this one: all others have a role as long as the call runs.
        static Sim FsfwAsk(SimDescription idle)
        {
            Dictionary<SimDescription, Sims3.Gameplay.Roles.Role> marked = new Dictionary<SimDescription, Sims3.Gameplay.Roles.Role>();
            try
            {
                foreach (SimDescription d in Household.AllTownieSimDescriptions())
                    if (d != idle && !sFsfwHired.ContainsKey(d) && !d.HasActiveRole) { marked[d] = d.AssignedRole; d.AssignedRole = new FsfwRole(); }
                return sFsfwStage.CreateAnNPCPerformer();
            }
            finally { foreach (KeyValuePair<SimDescription, Sims3.Gameplay.Roles.Role> p in marked) p.Key.AssignedRole = p.Value; }
        }

        static bool FsfwHire(SimDescription d)
        {
            foreach (Career c in CareerManager.CareerList)
            {
                if (c is School || c.IsPartTime || c.Locations == null || c.Locations.Count == 0) continue;
                AcquireOccupationParameters p = new AcquireOccupationParameters(c.Locations[0], false, false);
                if (!d.AcquireOccupation(p) || d.Occupation == null) continue;
                sFsfwHired[d] = d.Occupation;
                return true;
            }
            return false;
        }

        static void FsfwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsfwSwitch[part];
            switch (sw)
            {
                case "proprietorjuice":
                {
                    throw new McpException("no forced repro: it needs a venue with a proprietor on duty who serves drinks");
                    break;
                }
                case "grouptickets":
                {
                    Sim lead = sFsfwSims[0], other = sFsfwSims[1];
                    if (!lead.TraitManager.AddElement(TraitNames.ComplimentaryEntertainment)) throw new McpException("setup: the reward was refused");  // the leader has free entry
                    Type t = typeof(ShowVenue).GetNestedType("AttendShowWithGroup", kFsfwAll);
                    Sims3.Gameplay.Situations.GroupingSituation g = new Sims3.Gameplay.Situations.GroupingSituation(lead, other, false);
                    FsfwNameFn ask = (FsfwNameFn)Delegate.CreateDelegate(typeof(FsfwNameFn), t.GetMethod("GetInteractionNameShared", kFsfwAll));  // bind-ok: static
                    string name, free, paid;
                    FieldInfo show = FsfwShow(sFsfwVenue);
                    object was = show.GetValue(sFsfwVenue);
                    try
                    {
                        show.SetValue(sFsfwVenue, Enum.Parse(show.FieldType, "kMovie"));  // with no show on, the order's name says only when the next one is
                        name = ask(lead, sFsfwVenue, null);
                        // what EA calls the order when both are free, and when both pay (the fix has nothing to do in either)
                        if (!other.TraitManager.AddElement(TraitNames.ComplimentaryEntertainment)) throw new McpException("setup: the reward was refused");
                        free = ask(lead, sFsfwVenue, null);
                        other.TraitManager.RemoveElement(TraitNames.ComplimentaryEntertainment);
                        lead.TraitManager.RemoveElement(TraitNames.ComplimentaryEntertainment);
                        paid = ask(lead, sFsfwVenue, null);
                    }
                    finally
                    {
                        show.SetValue(sFsfwVenue, was);
                        other.TraitManager.RemoveElement(TraitNames.ComplimentaryEntertainment);
                        lead.TraitManager.RemoveElement(TraitNames.ComplimentaryEntertainment);
                        g.Exit();
                    }
                    if (free == paid) throw new McpException("setup: the order's name does not show whether it is free: " + free);
                    sFsfwBug = name == free;
                    sFsfwWhat = "a leader with free entry takes the other one in for nothing " + sFsfwBug + " (\"" + name + "\", both free \"" + free + "\", both pay \"" + paid + "\")";
                    break;
                }
                case "simfestcrowd":
                {
                    Lot lot = sFsfwStage.LotCurrent;
                    List<Sim> had = new List<Sim>();
                    foreach (Sim s in LotManager.Actors) if (s.LotCurrent != lot && s.IsGreetedOnLot(lot)) had.Add(s);
                    sFsfwStage.OwnerProprietor = sFsfwSims[0];  // the host stands on the lot
                    sFsfwStage.InSimFest = true;
                    object alarm = FsfwGet(sFsfwStage, typeof(ShowStage), "mSimFestStartAlarm");
                    FsfwSet(sFsfwStage, typeof(ShowStage), "mSimFestStartAlarm", new AlarmHandle(1uL, 1u));  // the wait for performers has begun
                    int came = 0;
                    try
                    {
                        sFsfwStage.PullAudienceToLot(lot.GetSimsCount());  // one guest more than there are, not counting the host
                        foreach (Sim s in LotManager.Actors) if (s.LotCurrent != lot && s.IsGreetedOnLot(lot) && !had.Contains(s)) { came++; s.RemoveSimGreetedOnLot(lot); s.InteractionQueue.CancelAllInteractions(); }
                    }
                    finally { sFsfwStage.InSimFest = false; sFsfwStage.OwnerProprietor = sFsfwHost; FsfwSet(sFsfwStage, typeof(ShowStage), "mSimFestStartAlarm", alarm); }
                    sFsfwBug = came == 0;
                    sFsfwWhat = "one more guest was wanted and nobody was called " + sFsfwBug;
                    break;
                }
                case "performerjobs":
                {
                    foreach (SimDescription d in Household.AllTownieSimDescriptions()) { if (d.CreatedSim == null) sFsfwBodies.Add(d); if (d.Occupation == null || sFsfwHired.ContainsKey(d)) sFsfwNew.Add(d); }
                    int lost = 0, made = 0, inWork = 0;
                    List<SimDescription> idle = new List<SimDescription>();
                    foreach (SimDescription d in Household.AllTownieSimDescriptions()) if (d.IsHuman && d.YoungAdultOrAbove && !d.HasActiveRole && d.Occupation == null) idle.Add(d);
                    for (int n = 0; n < kFsfwCalls && n < idle.Count && lost == 0; n++)
                    {
                        Sim came = FsfwAsk(idle[n]);
                        made++;
                        if (came != null && sFsfwHired.ContainsKey(came.SimDescription)) inWork++;
                        foreach (KeyValuePair<SimDescription, Occupation> p in sFsfwHired) if (p.Key.Occupation != p.Value) lost++;
                    }
                    r["taken_from_work"] = inWork;
                    if (made == 0 || (inWork > 0 && lost == 0)) throw new McpException("control: EA was asked " + made + " times and took " + inWork + " townies from work, but none of them lost the job");
                    sFsfwBug = lost > 0;
                    sFsfwWhat = "a townie lost a job because a performer was needed " + sFsfwBug;
                    r["made"] = made;
                    break;
                }
            }
        }

        static string FsfwRead(int part, out bool bug)
        {
            bug = sFsfwBug;
            return sFsfwWhat;
        }

        static void FsfwUndo()
        {
            foreach (SimDescription d in sFsfwNew) if (d.Occupation is PerformanceCareer) d.Occupation.LeaveJob(false, Career.LeaveJobReason.kDebug);
            sFsfwNew.Clear();
            foreach (KeyValuePair<SimDescription, Occupation> p in sFsfwHired) if (p.Key.Occupation == p.Value) p.Value.LeaveJob(false, Career.LeaveJobReason.kDebug);
            sFsfwHired.Clear();
            foreach (SimDescription d in sFsfwBodies) if (d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) d.CreatedSim.Destroy();
            sFsfwBodies.Clear();
            foreach (GameObject g in sFsfwMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFsfwMade.Clear();
            sFsfwSims[0] = null; sFsfwSims[1] = null; sFsfwVenue = null; sFsfwStage = null; sFsfwHost = null; sFsfwWhat = null; sFsfwBug = false;
            sFsfwSet = false; sFsfwBase = null;
        }
    }
}

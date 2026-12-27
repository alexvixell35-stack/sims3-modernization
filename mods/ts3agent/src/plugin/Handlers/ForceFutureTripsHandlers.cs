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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Opportunities;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/11401 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // tripquestlater and portalcells give the active Sim a quest and take it away again. Nobody travels in any of them.
    public static partial class Handlers
    {
        static void RegisterForceFutureTrips()
        {
            Dispatcher.Register("tripquestlater_force", delegate (Args a) { return FtfqRun(a, 0); });
            Dispatcher.Register("futurehomefallback_force", delegate (Args a) { return FtfqRun(a, 1); });
            Dispatcher.Register("ridemodecarry_force", delegate (Args a) { return FtfqRun(a, 2); });
            Dispatcher.Register("portalcells_force", delegate (Args a) { return FtfqRun(a, 3); });
            Dispatcher.Register("portalon_force", delegate (Args a) { return FtfqRun(a, 4); });
        }

        static readonly string[] kFtfqSwitch = { "tripquestlater", "futurehomefallback", "ridemodecarry", "portalcells", "portalon" };
        static readonly int[] kFtfqWould = { 101060, 101063, 101066, 101069, 101072 };
        const BindingFlags kFtfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtfqBase;
        static bool sFtfqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FtfqPick(params Sim[] not)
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

        delegate bool FtfqTravelFn(Sim a, TimePortal target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        const OpportunityNames kFtfqQuest = OpportunityNames.EP11_Trigger_UtopiaFuture;
        static Sim sFtfqSim;
        static Hoverboard sFtfqRide, sFtfqCopy;
        static TimePortal sFtfqPortal;
        static readonly List<PowerCell> sFtfqMade = new List<PowerCell>();
        static int sFtfqCount;
        static bool sFtfqBug, sFtfqGave, sFtfqNoQuest, sFtfqMet, sFtfqSwap;
        static string sFtfqWhat;

        static MethodInfo FtfqMod(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFtfqAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
        }

        static Opportunity sFtfqOther;
        static Dictionary<ulong, Opportunity> FtfqQuests(Sim s)
        {
            return (Dictionary<ulong, Opportunity>)typeof(GenericManager<OpportunityNames, Opportunity, Opportunity>).GetField("mValues", kFtfqAll).GetValue(s.OpportunityManager);
        }

        // EA refuses the quest while its own conditions are not met (another one of its kind, asked before): put a copy into his list
        static bool FtfqGive(Sim s, OpportunityNames quest)
        {
            Opportunity v;
            Dictionary<ulong, Opportunity> known = (Dictionary<ulong, Opportunity>)typeof(GenericManager<OpportunityNames, Opportunity, Opportunity>).GetField("sDictionary", kFtfqAll).GetValue(null);
            if (!known.TryGetValue((ulong)quest, out v) || v == null) return false;
            Opportunity o = v.Clone();
            o.Actor = s;
            o.WorldStartedIn = GameUtils.GetCurrentWorld();
            // else the time is up at once: the quest fails, and that destroys all power cells
            o.SetTime(SimClock.Add(SimClock.CurrentTime(), TimeUnit.Days, 3f), true);
            o.SetTime(SimClock.Add(SimClock.CurrentTime(), TimeUnit.Days, 3f), false);
            // a quest that waits for nothing counts as done at the next look, and that destroys the power cells too
            o.AddListener(EventTracker.AddListener(EventTypeId.kCollectedPowerCells, delegate (Event e) { return ListenerAction.Keep; }, s));
            Dictionary<ulong, Opportunity> all = FtfqQuests(s);
            ulong slot = (ulong)o.OpportunityCategory;
            Opportunity other;
            if (all.TryGetValue(slot, out other) && other != null) sFtfqOther = other;  // his other one of this kind comes back in undo
            all[slot] = o;
            return true;
        }

        static string FtfqWhy(InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            return i.InteractionDefinition.Test(ref p, ref tip).ToString();
        }

        static object FtfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtfqUndo(); sFtfqSet = true; FtfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtfqSet; FtfqUndo(); return r; }
            if (!sFtfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 101074) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtfqBase = (int[])c.Clone(); FtfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtfqWould[part];
            int would = c[ws] - sFtfqBase[ws], fixd = c[ws + 1] - sFtfqBase[ws + 1], err = c[ws + 2] - sFtfqBase[ws + 2];
            bool bug;
            string detail = FtfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtfqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtfqSwitch[part];
            switch (sw)
            {
                case "tripquestlater":
                {
                    sFtfqSim = Sim.ActiveActor;
                    if (sFtfqSim == null || sFtfqSim.OpportunityManager == null) throw new McpException("no active Sim");
                    if (sFtfqSim.OpportunityManager.HasOpportunity(kFtfqQuest)) throw new McpException("tripquestlater_force: the Sim has the quest already");
                    if (!sFtfqSim.OpportunityManager.AddOpportunityNow(kFtfqQuest, false, false) && !FtfqGive(sFtfqSim, kFtfqQuest))
                        throw new McpException("tripquestlater_force: the game does not know the quest (Into the Future is missing)");
                    sFtfqGave = true;
                    break;
                }
                case "futurehomefallback":
                {
                    sFtfqSim = FtfqPick();
                    if (sFtfqSim.LotCurrent != sFtfqSim.LotHome) { sFtfqSim.SetPosition(sFtfqSim.LotHome.EntryPoint()); }
                    break;
                }
                case "ridemodecarry":
                {
                    Hoverboard h = GlobalFunctions.CreateObjectOutOfWorld("hoverboard", ProductVersion.EP11) as Hoverboard;
                    if (h == null) foreach (Hoverboard o in Sims3.Gameplay.Queries.GetObjects<Hoverboard>()) { h = o; break; }
                    sFtfqSim = FtfqPick();
                    if (h == null) throw new McpException("ridemodecarry_force: no hoverboard (Into the Future missing?)");
                    sFtfqRide = h;
                    if (!h.InInventory && !sFtfqSim.Inventory.TryToAdd(h)) throw new McpException("ridemodecarry_force: the board does not fit in the pocket");
                    break;
                }
                case "portalcells":
                {
                    sFtfqSim = Sim.ActiveActor;
                    if (sFtfqSim == null || sFtfqSim.OpportunityManager == null) throw new McpException("no active Sim");
                    if (sFtfqSim.LotCurrent == null || sFtfqSim.LotCurrent.IsWorldLot) throw new McpException("portalcells_force: the active Sim must be on a lot");
                    sFtfqCount = PowerCell.CollectPowerCell.PowerCellsCollected;
                    PowerCell.CollectPowerCell.PowerCellsCollected = 0;
                    // Not by EA's own call: in a town without a time portal it drops the quest again, and destroys all power cells.
                    sFtfqNoQuest = !sFtfqSim.OpportunityManager.HasOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01);
                    if (sFtfqNoQuest && !FtfqGive(sFtfqSim, OpportunityNames.EP11_HelpingTheTimeTraveler01)) throw new McpException("portalcells_force: the Sim does not get the quest of the time traveler");
                    for (int n = 0; n < 3; n++)
                    {
                        PowerCell p = GlobalFunctions.CreateObjectOutOfWorld("powerCell", ProductVersion.EP11) as PowerCell;
                        if (p == null) throw new McpException("portalcells_force: no power cell (Into the Future missing?)");
                        sFtfqMade.Add(p);
                        Vector3 at = sFtfqSim.Position, to = Vector3.UnitZ;
                        if (!GlobalFunctions.FindGoodLocationNearby(p, ref at, ref to)) throw new McpException("portalcells_force: no room for the power cells");
                        p.SetPosition(at); p.SetForward(to); p.AddToWorld();
                    }
                    break;
                }
                case "portalon":
                {
                    Lot home = Sim.ActiveActor.LotHome;
                    foreach (TimePortal p in home.GetObjects<TimePortal>()) if (p != null && !p.InUse) { sFtfqPortal = p; break; }
                    if (sFtfqPortal == null) throw new McpException("portalon_force: no free time portal on the home lot (the repro buys one first)");
                    FieldInfo met = typeof(TimePortal).GetField("sTimeTravelerHasBeenSummoned", kFtfqAll);
                    sFtfqMet = (bool)met.GetValue(null); sFtfqSwap = true;
                    met.SetValue(null, true);  // the time traveler has been here
                    break;
                }
            }
        }

        static void FtfqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtfqSwitch[part];
            switch (sw)
            {
                case "tripquestlater":
                {
                    if (!sFtfqSim.OpportunityManager.HasOpportunity(kFtfqQuest) && !FtfqGive(sFtfqSim, kFtfqQuest)) throw new McpException("tripquestlater_force: the Sim has no quest");  // the game can end a quest that does not suit this world
                    object trip = FtfqMod("FtpIn").Invoke(null, new object[] { sFtfqSim, null });  // a trip that ends before the last check, as when there is no way to the portal
                    try { sFtfqSim.OpportunityManager.CancelOpportunity(kFtfqQuest); }  // EA's call before the walk
                    finally { FtfqMod("FtpOut").Invoke(null, new object[] { trip }); }
                    sFtfqBug = !sFtfqSim.OpportunityManager.HasOpportunity(kFtfqQuest);
                    sFtfqWhat = "nobody travelled: the quest is gone " + sFtfqBug;
                    break;
                }
                case "futurehomefallback":
                {
                    sFtfqSim.SetOpacity(0f, 0f);  // as he left through the portal
                    List<SimDescription> back = new List<SimDescription>();
                    back.Add(sFtfqSim.SimDescription);
                    int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                    FtfqMod("FtpBring").Invoke(null, new object[] { back });  // the step after EA's method, when no portal brings the family
                    bool shown = c[101064] > sFtfqBase[101064];  // a script cannot read how visible an object is, so the step that brings him back counts
                    sFtfqBug = !shown;
                    sFtfqWhat = "no portal at home: the traveller is brought back into view " + shown;
                    break;
                }
                case "ridemodecarry":
                {
                    Hoverboard h = sFtfqRide;
                    bool was = h.UsingHoverboardAlways;
                    h.UsingHoverboardAlways = true;
                    sFtfqCopy = h.Clone() as Hoverboard;  // writes the board out and reads it into another one, as a trip does
                    h.UsingHoverboardAlways = was;
                    if (sFtfqCopy == null) throw new McpException("ridemodecarry_force: the board could not be written out and read back");
                    if (!sFtfqSim.Inventory.TryToAdd(sFtfqCopy)) throw new McpException("ridemodecarry_force: the second board does not fit in the pocket");
                    sFtfqBug = !sFtfqCopy.UsingHoverboardAlways;
                    sFtfqWhat = "a board in use, carried over: still in use " + sFtfqCopy.UsingHoverboardAlways;
                    break;
                }
                case "portalcells":
                {
                    Sim s = sFtfqSim;
                    s.Motives.MaxEverything();
                    s.InteractionQueue.CancelAllInteractions();
                    if (!s.OpportunityManager.HasOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01)) FtfqGive(s, OpportunityNames.EP11_HelpingTheTimeTraveler01);  // the game can end a quest that does not suit this world
                    if (sFtfqMade[0].HasBeenDestroyed) throw new McpException("portalcells_force: the game took the power cells away before the order, quest " + s.OpportunityManager.HasOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01));
                    InteractionInstance i = PowerCell.CollectPowerCell.PickUpSingleton.CreateInstance(sFtfqMade[0], s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (!s.InteractionQueue.AddNext(i)) throw new McpException("portalcells_force: the order was refused: " + FtfqWhy(i) + ", quest " + s.OpportunityManager.HasOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01));
                    sFtfqWhat = "the first power cell has not been picked up";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        string ends = "";
                        for (int again = 0; again < 4 && sFtfqMade.Count > 0 && !sFtfqMade[0].InInventory; again++)
                        {
                            if (again > 0)  // the game can end the quest, or the Sim's own wishes can come first
                            {
                                PowerCell c = sFtfqMade[0];
                                ends += " " + s.ExitReason + " (" + (c.HasBeenDestroyed ? "the cell is gone" : "in the world " + c.InWorld + ", " + s.GetDistanceToObject(c).ToString("F1") + " m away, held by " + c.Parent + ", used by " + c.UseCount + ", fits the pocket " + s.Inventory.CanAdd(c) + ", same lot " + (c.LotCurrent == s.LotCurrent)) + ")";
                                if (!s.OpportunityManager.HasOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01)) { ends += " no quest"; FtfqGive(s, OpportunityNames.EP11_HelpingTheTimeTraveler01); }
                                i = PowerCell.CollectPowerCell.PickUpSingleton.CreateInstance(sFtfqMade[0], s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                                if (!s.InteractionQueue.AddNext(i)) { ends += " refused " + FtfqWhy(i); break; }
                            }
                            for (int n = 0; n < 300 && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
                        }
                        bool got = sFtfqMade.Count > 0 && sFtfqMade[0].InInventory, on = false;
                        foreach (InteractionInstance q in s.InteractionQueue.InteractionList) on |= q != i && q is PowerCell.CollectPowerCell;
                        sFtfqBug = got && !on;
                        sFtfqWhat = "first power cell in the pocket " + got + ", on the way to the next one " + on + (ends.Length > 0 ? "; earlier orders ended:" + ends : "");
                    }));
                    break;
                }
                case "portalon":
                {
                    if (sFtfqPortal.Active) sFtfqPortal.Active = false;
                    Type t = typeof(TimePortal).GetNestedType("Travel", kFtfqAll);
                    object def = t.GetField("Singleton", kFtfqAll).GetValue(null);
                    GreyedOutTooltipCallback tip = null;
                    FtfqTravelFn ask = (FtfqTravelFn)Delegate.CreateDelegate(typeof(FtfqTravelFn), def, def.GetType().GetMethod("Test", kFtfqAll | BindingFlags.DeclaredOnly));  // bind-ok: EA's concrete method
                    bool off = ask(Sim.ActiveActor, sFtfqPortal, false, ref tip);
                    sFtfqPortal.Active = true;
                    bool on = ask(Sim.ActiveActor, sFtfqPortal, false, ref tip);
                    sFtfqPortal.Active = false;
                    if (!on) throw new McpException("portalon_force: this Sim could not travel through a portal that is on either");
                    sFtfqBug = !off;
                    sFtfqWhat = "the portal is off: the menu offers to travel " + off;
                    break;
                }
            }
        }

        static string FtfqRead(int part, out bool bug)
        {
            bug = sFtfqBug;
            return sFtfqWhat;
        }

        static void FtfqUndo()
        {
            if (sFtfqSim != null && !sFtfqSim.HasBeenDestroyed)
            {
                if (sFtfqGave && sFtfqSim.OpportunityManager.HasOpportunity(kFtfqQuest)) sFtfqSim.OpportunityManager.CancelOpportunity(kFtfqQuest);
                if (sFtfqMade.Count > 0)
                {
                    sFtfqSim.InteractionQueue.CancelAllInteractions();
                    if (sFtfqNoQuest && sFtfqSim.OpportunityManager.HasOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01)) sFtfqSim.OpportunityManager.CancelOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01);
                    PowerCell.CollectPowerCell.PowerCellsCollected = sFtfqCount;
                }
                if (sFtfqOther != null) { FtfqQuests(sFtfqSim)[(ulong)sFtfqOther.OpportunityCategory] = sFtfqOther; sFtfqOther = null; }
                sFtfqSim.SetOpacity(1f, 0f);
            }
            foreach (PowerCell p in sFtfqMade) if (p != null && !p.HasBeenDestroyed) p.Destroy();
            sFtfqMade.Clear();
            foreach (Hoverboard h in new Hoverboard[] { sFtfqCopy, sFtfqRide }) if (h != null && !h.HasBeenDestroyed) h.Destroy();
            if (sFtfqSwap) typeof(TimePortal).GetField("sTimeTravelerHasBeenSummoned", kFtfqAll).SetValue(null, sFtfqMet);
            sFtfqSim = null; sFtfqRide = null; sFtfqCopy = null; sFtfqPortal = null; sFtfqBug = false; sFtfqGave = false; sFtfqNoQuest = false; sFtfqSwap = false; sFtfqWhat = null;
            sFtfqSet = false; sFtfqBase = null;
        }
    }
}

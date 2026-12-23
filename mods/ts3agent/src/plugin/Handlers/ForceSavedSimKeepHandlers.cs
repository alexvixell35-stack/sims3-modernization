using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12224 (one agent step per switch; ops setup|trigger|back|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // A married townsperson with a job dies by EA's own steps and comes back by EA's own callback. When the callback, called at once,
    // leaves him dead, op back queues EA's interaction itself and is asked until he lives; it says what it found. He keeps the name of the test:
    // no save is written, except by savedsimkeep-saveload, which checks him again after the load (op loaded).
    public static partial class Handlers
    {
        static void RegisterForceSavedSimKeep()
        {
            Dispatcher.Register("savedsimkeep_force", delegate (Args a) { return FskRun(a, 0); });
        }

        static readonly string[] kFskSwitch = { "savedsimkeep" };
        static readonly int[] kFskWould = { 114200 };
        const BindingFlags kFskAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFskBase;
        static bool sFskSet;
        delegate void FskBack(StateMachineClient sender, IEvent evt);
        const string kFskMark = "Ts3keepforce";
        static readonly List<SimDescription> sFskUsed = new List<SimDescription>();
        static SimDescription sFskSim1920;
        static bool sFskBug;
        static string sFskWhat, sFskHow;
        static int sFskLevel;
        static Urnstone.ResurrectSim sFskOrder;

        static string FskState(SimDescription d, int level, out bool bug)
        {
            SimDescription p = d.Partner;
            Relationship l = p == null ? null : Relationship.Get(d, p, false);
            bool wed = l != null && p.Partner == d && l.LTR.CurrentLTR == LongTermRelationshipTypes.Spouse;
            Career c = d.Occupation as Career;
            int now = c == null ? 0 : c.CareerLevel;
            bool place = c != null && c.CareerLoc != null && c.CareerLoc.Workers.Contains(d);
            bug = !wed || now != level || !place;
            return "married " + wed + ", job level " + now + " of " + level + ", known at the workplace " + place;
        }

        // After a load: the Sim is found by the name the trigger gave.
        static object FskLoaded(Dictionary<string, object> r)
        {
            foreach (Household h in Household.sHouseholdList)
                foreach (SimDescription d in h.AllSimDescriptions)
                {
                    if (d.LastName != kFskMark) continue;
                    bool bug;
                    string t = FskState(d, int.Parse(d.FirstName.Substring(4)), out bug);
                    r["line"] = "savedsimkeep after the load: " + t + "; verdict: " + (bug ? "BROKEN" : "KEPT");
                    return r;
                }
            throw new McpException("the Sim of the test is not in this save");
        }

        static object FskRun(Args a, int part)
        {
            RequireLive();
            string sw = kFskSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "loaded") return FskLoaded(r);
            if (op == "setup") { FskUndo(); sFskSet = true; FskSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFskSet; FskUndo(); return r; }
            if (!sFskSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114202) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFskBase = (int[])c.Clone(); FskTrigger(part, r); return r; }
            if (op == "back") return FskComeBack(r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|back|read|undo|loaded");
            if (sFskBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (sFskWhat == null) throw new McpException(sw + "_force: the Sim is not back yet (op back)");
            int ws = kFskWould[part];
            int would = c[ws] - sFskBase[ws], fixd = c[ws + 1] - sFskBase[ws + 1], err = c[ws + 2] - sFskBase[ws + 2];
            bool bug;
            string detail = FskRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FskSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFskSwitch[part];
            switch (sw)
            {
                case "savedsimkeep":
                {
                    if (sFskSim1920 != null) sFskUsed.Add(sFskSim1920);
                    sFskSim1920 = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        SimDescription d = s == null ? null : s.SimDescription;
                        if (d == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.SimInRabbitHolePosture || d.IsGhost || d.DeathStyle != SimDescription.DeathType.None || sFskUsed.Contains(d)) continue;
                        SimDescription p = d.Partner;
                        if (p == null || p.DeathStyle != SimDescription.DeathType.None || d.Household == null || d.Household.IsSpecialHousehold || d.Household != p.Household || s.Service != null || d.AssignedRole != null) continue;
                        Relationship l = Relationship.Get(d, p, false);
                        Career c = d.Occupation as Career;
                        if (l == null || !l.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.Marry) || c == null || c.CareerLoc == null || c.CareerLevel < 2) continue;
                        if (sFskSim1920 == null || c.CareerLevel > sFskSim1920.Occupation.CareerLevel) sFskSim1920 = d;
                    }
                    if (sFskSim1920 == null) throw new McpException("no married townsperson with a job at level 2 or above");
                    break;
                }
            }
        }

        static void FskTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFskSwitch[part];
            switch (sw)
            {
                case "savedsimkeep":
                {
                    SimDescription d = sFskSim1920, p = d.Partner;
                    Sim s = d.CreatedSim;
                    Occupation job = d.Occupation;
                    int level = job.CareerLevel;
                    Household home = d.Household;
                    s.InteractionQueue.CancelAllInteractions();
                    d.SetDeathStyle(SimDescription.DeathType.Burn, false);
                    Urnstone grave = Urnstone.CreateGrave(d, false, true);
                    if (grave == null || !GlobalFunctions.PlaceAtGoodLocation(grave, new World.FindGoodLocationParams(s.Position), false)) throw new McpException("no place for the grave");
                    grave.GhostSetup(s, false);
                    Urnstone.FinalizeSimDeath(d, home, false);
                    if (d.Partner != null || d.Occupation != null) throw new McpException("the death did not end marriage and job");
                    sFskLevel = level;
                    sFskHow = "grave found at once " + (Urnstone.FindGhostsGrave(d) != null);
                    // The interaction Death queues for a Sim who is won back, at the moment of its animation event.
                    Urnstone.ResurrectSim i = FskOrder(s);
                    ((FskBack)Delegate.CreateDelegate(typeof(FskBack), i, typeof(Urnstone.ResurrectSim).GetMethod("EventCallbackGhostToSim", kFskAll)))(null, null);  // bind-ok: EA's concrete method
                    sFskHow += ", target set " + (i.Target == s);
                    FskComeBack(r);
                    break;
                }
            }
        }

        static Urnstone.ResurrectSim FskOrder(Sim s) { return (Urnstone.ResurrectSim)Urnstone.ResurrectSim.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.MaxDeath), false, false); }

        // Is he alive again? If not, EA's interaction is queued once, as Death does it, and its own animation event brings him back.
        static object FskComeBack(Dictionary<string, object> r)
        {
            SimDescription d = sFskSim1920;
            Sim s = d == null ? null : d.CreatedSim;
            if (s == null || s.HasBeenDestroyed) throw new McpException("the Sim of the test is gone; " + sFskHow);
            bool alive = !d.IsGhost && d.DeathStyle == SimDescription.DeathType.None;
            if (alive && sFskWhat == null)
            {
                d.FirstName = "Keep" + sFskLevel; d.LastName = kFskMark;  // for the check after a load
                sFskWhat = "won back from Death (" + (sFskOrder == null ? "callback" : "queued interaction") + "): " + FskState(d, sFskLevel, out sFskBug);
            }
            else if (!alive && sFskOrder == null)
            {
                sFskOrder = FskOrder(s);
                s.InteractionQueue.AddNext(sFskOrder);
            }
            r["alive"] = alive;
            r["how"] = sFskHow + "; now: ghost " + d.IsGhost + ", death " + d.DeathStyle + ", grave found " + (Urnstone.FindGhostsGrave(d) != null)
                + (sFskOrder == null ? "" : ", queued " + s.InteractionQueue.HasInteraction(sFskOrder) + ", does " + (s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name));
            return r;
        }

        static string FskRead(int part, out bool bug)
        {
            bug = sFskBug;
            return sFskWhat;
        }

        static void FskUndo()
        {
            sFskWhat = null; sFskHow = null; sFskOrder = null; sFskBug = false;
            sFskSet = false; sFskBase = null;
        }
    }
}

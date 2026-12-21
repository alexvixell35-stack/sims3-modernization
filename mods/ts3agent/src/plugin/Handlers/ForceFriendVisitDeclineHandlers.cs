using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // friendvisitdecline_force {op: setup|trigger|read} (repro friendvisitdecline-force, docs/2620). Test set-up only.
    // setup: a child with a school (active household first, else any household) not grounded, and an instantiated classmate
    //   from its School.Coworkers whose home lot is another one, is not greeted by the child's household and has no member of
    //   it on it; the classmate is moved beside the child (EA needs both on the same lot). Both schools' visit fields are cleared
    //   (SimToVisit, SimToBringOver, mCheckedForVisitingToday) as at a new day.
    // trigger: on a sim task, School.FriendsAfterSchool() (hooked by friendvisitdecline when on at load) with the school
    //   tuning's BringSomeoneHomeChance -1 and VisitSomeonesHouseChance 101 for the call, so EA takes its visit branch
    //   (GreetSimOnLot, then the VisitFriendsHouse dialog), and Coworkers holding only the picked classmate (an earlier arm's
    //   classmate may still stand there); both restored when the call returns. The next step (auto_dialog) answers
    //   the dialog No (its school rule declines "visit a friend").
    // read: line "friendvisitdecline force (switch off|on): ...; verdict: BROKEN (classmate's home left greeted) | FIXED".
    public static partial class Handlers
    {
        static void RegisterForceFriendVisitDecline() { Dispatcher.Register("friendvisitdecline_force", ForceFriendVisitDecline); }

        static Sim sFvfKid, sFvfMate;
        static List<Lot> sFvfBefore;
        static int[] sFvfC0;
        static string sFvfCall;
        static readonly FieldInfo sFvfChecked = typeof(School).GetField("mCheckedForVisitingToday", BindingFlags.NonPublic | BindingFlags.Instance);

        static object ForceFriendVisitDecline(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            if (op == "setup") return FvfSetup();
            if (sFvfKid == null) throw new McpException("friendvisitdecline_force: run op setup first");
            if (op == "trigger") return FvfTrigger();
            if (op != "read") throw new McpException("op: setup, trigger or read");
            if (sFvfCall != "returned") throw new McpException("FriendsAfterSchool has not returned (" + (sFvfCall ?? "not called") + "): the dialog is still open or the call failed");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            bool on = ModOn("friendvisitdecline") == true;
            School sch = sFvfKid.School;
            Household hh = sFvfKid.Household;
            List<string> fresh = new List<string>();
            foreach (Lot l in hh.GreetedLots)
                if (l != null && !sFvfBefore.Contains(l)) fresh.Add(l.Name);
            bool visit = sch != null && sch.SimToVisit != null;
            bool ran = sch != null && (bool)sFvfChecked.GetValue(sch);
            int fixedD = FvfDelta(c, 13800);
            string verdict = visit || !ran ? "NOBUG" : fresh.Count > 0 ? "BROKEN" : fixedD > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "friendvisitdecline force (switch " + (on ? "on" : "off") + "): child " + sFvfKid.FullName + ", classmate " + sFvfMate.FullName
                + ", visit branch ran " + ran + ", visit set " + visit + ", lots greeted by the call and kept " + fresh.Count
                + (fresh.Count > 0 ? " (" + string.Join(", ", fresh.ToArray()) + ")" : "") + "; verdict: " + verdict;
            r["would"] = FvfDelta(c, 14440); r["fixed"] = fixedD; r["errors"] = FvfDelta(c, 13802);
            return r;
        }

        static int FvfDelta(int[] c, int i) { return c == null || sFvfC0 == null || c.Length <= i ? -1 : c[i] - sFvfC0[i]; }

        static bool FvfMemberOn(Household hh, Lot lot)
        {
            foreach (Sim s in hh.AllActors)
                if (s != null && s.LotCurrent == lot) return true;
            return false;
        }

        static object FvfSetup()
        {
            sFvfKid = null; sFvfMate = null; sFvfCall = null;
            if (sFvfChecked == null) throw new McpException("School.mCheckedForVisitingToday not found");
            Household active = Household.ActiveHousehold;
            Sim kid = null, mate = null;
            for (int pass = 0; pass < 2 && kid == null; pass++)
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.Household == null || s.School == null || s.LotCurrent == null) continue;
                    if ((pass == 0) != (s.Household == active)) continue;
                    if (s.BuffManager.HasElement(BuffNames.Grounded) || s.School.Coworkers == null) continue;
                    foreach (SimDescription sd in s.School.Coworkers)
                    {
                        Sim m = sd == null ? null : sd.CreatedSim;
                        if (m == null || m.HasBeenDestroyed || m.School == null || m.LotHome == null || m.LotHome == s.LotHome) continue;
                        if (m.LotHome == s.LotCurrent || new List<Lot>(s.Household.GreetedLots).Contains(m.LotHome) || FvfMemberOn(s.Household, m.LotHome)) continue;
                        mate = m; break;
                    }
                    if (mate != null) { kid = s; break; }
                }
            }
            if (kid == null) throw new McpException("no child with a school and an instantiated classmate whose home is another, ungreeted lot");
            foreach (School sch in new School[] { kid.School, mate.School })
            {
                sch.SimToVisit = null; sch.SimToBringOver = null; sFvfChecked.SetValue(sch, false);
            }
            if (mate.LotCurrent != kid.LotCurrent) mate.SetPosition(kid.Position + kid.ForwardVector);  // the lot of a moved Sim updates a moment later
            sFvfKid = kid; sFvfMate = mate;
            sFvfBefore = new List<Lot>(kid.Household.GreetedLots);
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            sFvfC0 = c == null ? null : (int[])c.Clone();
            return "child " + kid.FullName + " (" + (kid.Household == active ? "active household" : kid.Household.Name) + ") on " + kid.LotCurrent.Name
                + ", classmate " + mate.FullName + " (home " + mate.LotHome.Name + ") moved beside";
        }

        static object FvfTrigger()
        {
            if (sFvfMate.LotCurrent != sFvfKid.LotCurrent) throw new McpException(sFvfMate.FullName + " is not on " + sFvfKid.FullName + "'s lot: EA lists no classmate, no case");
            School sch = sFvfKid.School;
            School.Tuning t = sch.SchoolTuning;
            if (t == null) throw new McpException("no school tuning");
            sFvfCall = "running";
            RunAsync("friendvisitdecline_force FriendsAfterSchool", delegate
            {
                float bring = t.BringSomeoneHomeChance, visit = t.VisitSomeonesHouseChance;
                List<SimDescription> mates = sch.Coworkers;
                t.BringSomeoneHomeChance = -1f; t.VisitSomeonesHouseChance = 101f;
                sch.Coworkers = new List<SimDescription>(new SimDescription[] { sFvfMate.SimDescription });
                try { sch.FriendsAfterSchool(); sFvfCall = "returned"; }
                catch (Exception e) { sFvfCall = "threw " + e.GetType().Name; throw; }
                finally { t.BringSomeoneHomeChance = bring; t.VisitSomeonesHouseChance = visit; sch.Coworkers = mates; }
            });
            return "FriendsAfterSchool started for " + sFvfKid.FullName + " (visit branch forced); answer the dialog next";
        }
    }
}

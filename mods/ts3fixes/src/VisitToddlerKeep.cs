using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // visittoddlerkeep: a guest's baby or toddler stays when the family he visits goes out. Tuning kVisitToddlerKeep, ON by default;
    // docs/12414.
    //
    // When the last teen or adult of a family nobody plays leaves home, CaregiverRoutingMonitor.DematerializeChildren puts the babies
    // and toddlers away until one of them is back. It takes every Sim on the lot of that age and never asks whose child he is, although
    // the count that leads there looks at the monitor's own family only [verified, decompiled and IL]. So a visiting child vanishes
    // beside his own mother.
    //
    // Now a child of another family stays while a teen or older of his own family is on the lot: the question EA's stand-in asks before
    // it brings a child back (ChildPlaceholder.CheckForCaregiver). Everybody else goes as before. Without such a guest EA's method runs
    // untouched. With one, the others are put away through EA's own RunDematerialize, a task of EA's for each child: this hook then never
    // waits, so no frame of it can be on a saved stack.
    //
    // simler90's core doesn't change this method (docs/data/mod-method-diff.csv). Counters: [120001] would (switch off), [120002] guests
    // who stay, [120003] errors, [120004] children put away beside a guest who stays.
    public static partial class Fixes
    {
        const int kVtkWould = 120001, kVtkKept = 120002, kVtkErrors = 120003, kVtkAway = 120004;
        static readonly FieldInfo sVtkHousehold = typeof(CaregiverRoutingMonitor).GetField("Household", BindingFlags.Instance | BindingFlags.NonPublic);
        static bool sVtkHooked;

        static void ApplyVisitToddlerKeep()
        {
            if (sVtkHousehold == null) { AppliedLog().Add("visittoddlerkeep: CaregiverRoutingMonitor.Household not found, not patched"); return; }
            sVtkHooked = Patch(typeof(CaregiverRoutingMonitor), "DematerializeChildren", Type.EmptyTypes, typeof(VtkHook), "AwayHook", "AwayOrig");
        }

        // Pure: a child of the family that lives here is never kept, a guest is while somebody of his family is there.
        internal static bool VtkStays(bool livesHere, bool familyThere) { return !livesHere && familyThere; }

        static bool VtkFamilyThere(Household family, Lot lot)
        {
            if (family == null) return false;
            foreach (Sim s in lot.GetSims())
                if (s.Household == family && s.SimDescription.TeenOrAbove) return true;
            return false;
        }

        // The children EA would put away now, without those who have a stand-in already (EA's test), and how many of them stay.
        static List<Sim> VtkChildren(Household host, Lot home, out int stay)
        {
            stay = 0;
            List<Sim> go = new List<Sim>();
            Sim.Placeholder[] there = Sims3.Gameplay.Queries.GetObjects<Sim.Placeholder>(home);
            foreach (Sim s in home.GetSims())
            {
                if (s.HasBeenDestroyed || !s.SimDescription.ToddlerOrBelow) continue;
                bool away = false;
                foreach (Sim.Placeholder p in there) if (p.SimDescription == s.SimDescription) { away = true; break; }
                if (away) continue;
                if (VtkStays(s.Household == host, VtkFamilyThere(s.Household, home))) stay++;
                else go.Add(s);
            }
            return go;
        }

        // True: done here. False: EA's method has to run.
        static bool VtkAway(CaregiverRoutingMonitor monitor)
        {
            Household host = sVtkHousehold.GetValue(monitor) as Household;
            Lot home = host == null ? null : host.LotHome;
            if (home == null) return false;
            int stay;
            List<Sim> go = VtkChildren(host, home, out stay);
            if (stay == 0) return false;
            if (!ShortcutOn("visittoddlerkeep")) { PatchCounters()[kVtkWould] += stay; return false; }
            PatchCounters()[kVtkKept] += stay;
            foreach (Sim s in go)
            {
                try
                {
                    Sim.Placeholder p = Sim.Placeholder.CreatePlaceholder(s, "CaregiverRoutingMonitorChildPlaceholder");  // EA's own, with the alarm that brings the child back
                    if (p != null && p.RunDematerialize(s) != null) PatchCounters()[kVtkAway]++;
                }
                catch (Exception e) { VtkFail(e); }
            }
            return true;
        }

        static void VtkFail(Exception e)
        {
            if (PatchCounters()[kVtkErrors]++ < 5) DiagLine("visittoddlerkeep: error " + e.GetType().Name + ": " + e.Message);
        }

        public class VtkHook
        {
            public void AwayHook()
            {
                bool done = false;
                try { done = VtkAway((CaregiverRoutingMonitor)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception e) { VtkFail(e); }
                if (!done) AwayOrig();
            }
            public void AwayOrig() { }  // receives EA's body
        }

        // Harness check (docs/12414). Read-only.
        public static object VisitToddlerKeepCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would " + kVtkWould + "=" + c[kVtkWould] + ", fixed " + kVtkKept + "=" + c[kVtkKept] + ", errors " + kVtkErrors + "=" + c[kVtkErrors];
            string head = "visittoddlerkeep " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn("visittoddlerkeep") ? "on" : "off") + "): ";
            if (what == "result") { DiagLine(head + counters); return head + counters; }
            if (what != "run") return "visittoddlerkeep <run|result>";
            bool rules = VtkStays(false, true) && !VtkStays(false, false) && !VtkStays(true, true) && !VtkStays(true, false);
            return head + "rules " + rules + ", hook " + sVtkHooked + "; verdict: " + (rules && sVtkHooked ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}

using System;
using System.Collections.Generic;

// Offline check of the fertilitybuff hook (SibHits.cs ShFbHook, ShFbListen, ShFbOffspring, docs/967 §6 / §6.1) on the mod source:
// run.ts takes those members and PlayerSims.cs IsPlayerSim / IsPlayerDesc / HouseholdExempt / HouseholdLift as text (Extracted.cs)
// and compiles them with SibHitsCore.cs and the game stand-ins below. EA's OnAddition (AddOrig) is a stand-in that grants the trait
// the way EA does and counts its calls; with buffstate on it stands for BsFertHook (BuffSharedState.cs), which then runs EA's body.
// Nothing here is shipped.
namespace Ts3Fixes
{
    public class ResetException : Exception { }
    public enum TraitNames { FertilityTreatment = 1 }
    public enum EventTypeId { kNewOffspring = 1 }
    public enum ListenerAction { Keep, Remove }
    public delegate ListenerAction ProcessEventDelegate(Event e);
    public class Event { public object Actor; public Event(object a) { Actor = a; } }
    public class EventListener { public ProcessEventDelegate Fn; public object Tracker; }
    public static class EventTracker
    {
        public static object Instance = new object();
        public static List<EventListener> Listeners = new List<EventListener>();
        public static EventListener AddListener(EventTypeId id, ProcessEventDelegate fn)
        {
            EventListener l = new EventListener(); l.Fn = fn; l.Tracker = Instance; Listeners.Add(l); return l;
        }
        // a kNewOffspring sent in the current world: only that world's listeners hear it
        public static void Send(Sim parent)
        {
            foreach (EventListener l in new List<EventListener>(Listeners)) if (l.Tracker == Instance) l.Fn(new Event(parent));
        }
        public static void NewWorld() { Instance = new object(); }
    }
    public class TraitManager
    {
        public bool Has; public int Adds, Removes;
        public bool HasElement(TraitNames t) { return Has; }
        public void AddElement(TraitNames t) { Has = true; Adds++; }
        public void RemoveElement(TraitNames t) { Has = false; Removes++; }
    }
    public class Household { public static Household ActiveHousehold; }
    public static class PlumbBob { public static Sim SelectedActor; }
    public class SimDescription
    {
        public static Dictionary<ulong, SimDescription> All = new Dictionary<ulong, SimDescription>();
        public ulong SimDescriptionId; public Household Household; public Sim CreatedSim;
        public static SimDescription Find(ulong id) { SimDescription d; return All.TryGetValue(id, out d) ? d : null; }
    }
    public class Sim
    {
        public bool HasBeenDestroyed, IsSelectable; public SimDescription SimDescription; public TraitManager TraitManager = new TraitManager();
    }
    public class BuffManager { public Sim Actor; public BuffManager(Sim a) { Actor = a; } }
    public class BuffInstance { }

    public static partial class Fixes
    {
        static readonly int[] sCounters = new int[8000];
        public static int[] PatchCounters() { return sCounters; }
        static readonly Dictionary<string, bool> sSw = new Dictionary<string, bool>();
        public static bool ShortcutOn(string n) { bool v; return sSw.TryGetValue(n, out v) && v; }
        static bool sHhTooFlag;
        public static bool HouseholdTooOn() { return sHhTooFlag; }
        public static int sOrigCalls;
        // EA's OnAddition as far as the trait goes: granted when missing (its shared fields are not modelled)
        public static void EaAdd(BuffManager bm)
        {
            sOrigCalls++;
            if (bm != null && bm.Actor != null && bm.Actor.TraitManager != null && !bm.Actor.TraitManager.HasElement(TraitNames.FertilityTreatment))
                bm.Actor.TraitManager.AddElement(TraitNames.FertilityTreatment);
        }

        static int sFails, sChecks;
        static void Check(bool ok, string what) { sChecks++; if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

        static ulong sNextId = 100;
        static Household sHome = new Household(), sOther = new Household();
        // scopes: 0 NPC of another household, 1 active household, 2 selected, 3 selectable, 4 no household (unknown), 5 no description,
        // 6 destroyed
        static Sim Make(int scope, bool hasTrait)
        {
            Sim s = new Sim();
            s.TraitManager.Has = hasTrait;
            if (scope == 5) return s;
            SimDescription d = new SimDescription();
            d.SimDescriptionId = sNextId++; d.CreatedSim = s;
            d.Household = scope == 1 ? sHome : scope == 4 ? null : sOther;
            s.SimDescription = d;
            SimDescription.All[d.SimDescriptionId] = d;
            if (scope == 2) PlumbBob.SelectedActor = s;
            if (scope == 3) s.IsSelectable = true;
            if (scope == 6) s.HasBeenDestroyed = true;
            return s;
        }
        static void Reset(bool buffstate, bool fb, bool fbhh, bool hhToo)
        {
            Array.Clear(sCounters, 0, sCounters.Length);
            sSw.Clear(); sSw["buffstate"] = buffstate; sSw["fertilitybuff"] = fb; sSw["fertilitybuffhh"] = fbhh;
            sHhTooFlag = hhToo; sOrigCalls = 0;
            PlumbBob.SelectedActor = Make(1, false); Household.ActiveHousehold = sHome;
        }
        static void Add(Sim s) { new ShFbHook().AddHook(new BuffManager(s), new BuffInstance(), false); }
        static bool Rec(Sim s) { return s.SimDescription != null && sFbRec.ContainsKey(s.SimDescription.SimDescriptionId); }
        static int Ours() { return sCounters[kShFbGrant] + sCounters[kShFbHad] + sCounters[kShFbRemoved]; }

        static int Main()
        {
            string[] names = { "NPC", "household", "selected", "selectable", "unknown (no household)", "no description", "destroyed" };

            // 1. buffstate on (shipped): every scope, every switch, HouseholdToo or not, trait or not: AddOrig only (BsFertHook then
            // EA), nothing of ours: no record, no counter, no listener
            for (int m = 0; m < 16; m++)
                for (int scope = 0; scope <= 6; scope++)
                {
                    bool fb = (m & 1) != 0, fbhh = (m & 2) != 0, too = (m & 4) != 0, had = (m & 8) != 0;
                    Reset(true, fb, fbhh, too);
                    sFbRec.Clear(); sFbListener = null; EventTracker.Listeners.Clear();
                    Sim s = Make(scope, had);
                    Add(s);
                    string w = "buffstate on, " + names[scope] + ", fb " + fb + ", fbhh " + fbhh + ", hhtoo " + too + ", had " + had;
                    Check(sOrigCalls == 1, w + ": AddOrig once");
                    Check(!Rec(s) && sFbRec.Count == 0, w + ": no record");
                    Check(Ours() == 0 && sCounters[kShFbPlayerEa] == 0 && sCounters[kShFbErr] == 0 && sCounters[1057] == 0, w + ": no counter of ours");
                    Check(EventTracker.Listeners.Count == 0, w + ": no listener of ours");
                }
            Reset(true, true, true, false); Add(null); Check(sOrigCalls == 1, "buffstate on, no Sim: AddOrig");
            { Reset(true, true, true, false); new ShFbHook().AddHook(null, null, false); Check(sOrigCalls == 1, "buffstate on, no buff manager: AddOrig"); }

            // 2. buffstate off, fertilitybuff on: household, selected, selectable, unknown, description-less, destroyed -> EA's own body,
            // no grant of ours, no record; fertilitybuffhh and HouseholdToo change nothing (the trait is save data)
            for (int m = 0; m < 8; m++)
                for (int scope = 1; scope <= 6; scope++)
                {
                    bool fbhh = (m & 1) != 0, too = (m & 2) != 0, had = (m & 4) != 0;
                    Reset(false, true, fbhh, too);
                    Sim s = Make(scope, had);
                    Add(s);
                    string w = "buffstate off, " + names[scope] + ", fbhh " + fbhh + ", hhtoo " + too + ", had " + had;
                    Check(sOrigCalls == 1, w + ": EA's own body (AddOrig)");
                    Check(!Rec(s), w + ": not recorded");
                    Check(sCounters[kShFbGrant] == 0 && sCounters[kShFbHad] == 0, w + ": no grant of ours");
                    Check(s.TraitManager.Adds == (had ? 0 : 1), w + ": the trait only as EA grants it");
                    bool counted = scope != 5;  // a Sim with a description reaches the scope test; a description-less one fails the hook's first test
                    Check(sCounters[kShFbPlayerEa] == (counted ? 1 : 0), w + ": counted as left to EA");
                    Check(sCounters[1057] == 0, w + ": HouseholdToo never asked to lift (no HouseholdLift)");
                }

            // 3. buffstate off: an NPC takes our path as before (grant + record when missing; counted when it had the trait)
            for (int m = 0; m < 8; m++)
            {
                bool fbhh = (m & 1) != 0, too = (m & 2) != 0, had = (m & 4) != 0;
                Reset(false, true, fbhh, too);
                Sim s = Make(0, had);
                Add(s);
                string w = "buffstate off, NPC, fbhh " + fbhh + ", hhtoo " + too + ", had " + had;
                Check(sOrigCalls == 0, w + ": EA's body not run");
                Check(Rec(s) == !had, w + ": recorded only when we granted");
                Check(sCounters[kShFbGrant] == (had ? 0 : 1) && sCounters[kShFbHad] == (had ? 1 : 0), w + ": grant / had counters");
                Check(s.TraitManager.Has && s.TraitManager.Adds == (had ? 0 : 1), w + ": trait held, granted once at most");
                Check(sCounters[kShFbPlayerEa] == 0, w + ": not counted as left to EA");
            }
            // fertilitybuff off: EA for every Sim, nothing counted
            for (int scope = 0; scope <= 6; scope++)
            {
                Reset(false, false, true, true);
                Sim s = Make(scope, false);
                Add(s);
                Check(sOrigCalls == 1 && !Rec(s) && Ours() == 0 && sCounters[kShFbPlayerEa] == 0, "fertilitybuff off, " + names[scope] + ": EA, nothing of ours");
            }

            // 4. own offspring: an NPC we granted loses the trait at its own baby; another Sim's baby leaves it
            {
                Reset(false, true, false, false);
                sFbRec.Clear(); sFbListener = null; EventTracker.Listeners.Clear(); EventTracker.NewWorld();
                Sim a = Make(0, false), b = Make(0, false);
                Add(a); Add(b);
                EventTracker.Send(b);
                Check(!b.TraitManager.Has && sCounters[kShFbRemoved] == 1 && !Rec(b), "offspring: b's own baby removes b's trait");
                Check(a.TraitManager.Has && Rec(a), "offspring: another Sim's baby leaves a's trait");
                Check(EventTracker.Listeners.Count == 1, "offspring: one listener per world");
                // a recorded NPC that joined the household before its baby: EA's own code decides (trait kept by us), record dropped
                a.SimDescription.Household = sHome;
                EventTracker.Send(a);
                Check(a.TraitManager.Has && a.TraitManager.Removes == 0 && !Rec(a) && sCounters[kShFbPlayerEa] == 1, "offspring: recorded Sim now household: trait left, record dropped, counted");
            }

            // 5. after a load (docs/967 §6.1, open item): the records are not saved. A new world's tracker: the next grant clears the old
            // records; an NPC saved with the granted trait and no record keeps it at its own baby (as in vanilla, whose mPregoSim is not
            // saved either); we never remove a trait we cannot prove we granted (a bought Fertility Treatment reward looks the same)
            {
                Reset(false, true, false, false);
                sFbRec.Clear(); sFbListener = null; EventTracker.Listeners.Clear(); EventTracker.NewWorld();
                Sim saved = Make(0, false);
                Add(saved);
                Check(Rec(saved) && saved.TraitManager.Has, "load: granted and recorded before the save");
                EventTracker.NewWorld();                       // the save is loaded: new tracker, the old listener is gone
                EventTracker.Send(saved);
                Check(saved.TraitManager.Has && sCounters[kShFbRemoved] == 0, "load: the old world's listener does not act in the new world");
                Sim other = Make(0, false);
                Add(other);                                    // first grant in the new world: records of the old world dropped
                Check(!Rec(saved) && Rec(other) && sFbRec.Count == 1 && EventTracker.Listeners.Count == 2, "load: new listener, old records cleared");
                EventTracker.Send(saved);
                Check(saved.TraitManager.Has && saved.TraitManager.Removes == 0 && sCounters[kShFbRemoved] == 0, "load: unrecorded Sim keeps the trait at its own baby (open item, vanilla-equal)");
                Add(saved);                                    // the buff again after the load: had it, not recorded
                Check(!Rec(saved) && sCounters[kShFbHad] == 1, "load: buff again after the load: counted as had, not recorded");
                // a household Sim saved with EA's trait: never ours, at grant or at baby
                Sim hh = Make(1, true);
                Add(hh); EventTracker.Send(hh);
                Check(hh.TraitManager.Has && hh.TraitManager.Removes == 0 && !Rec(hh), "load: household Sim with the trait untouched");
            }

            // 6. the prune of gone descriptions keeps its bound
            {
                Reset(false, true, false, false);
                sFbRec.Clear(); sFbListener = null; EventTracker.Listeners.Clear(); EventTracker.NewWorld();
                Sim first = Make(0, false);
                Add(first);
                for (int i = 0; i < 70; i++) { Sim s = Make(0, false); Add(s); SimDescription.All.Remove(s.SimDescription.SimDescriptionId); }
                Check(sFbRec.Count == 71, "prune: 71 records before a baby");
                EventTracker.Send(first);
                Check(sFbRec.Count == 0 && sCounters[kShFbPruned] == 70, "prune: gone descriptions dropped past 64");
            }

            Console.WriteLine("sibhitssrc: " + (sFails == 0 ? "PASS" : "FAIL") + " (" + sChecks + " checks, " + sFails + " failed)");
            return sFails == 0 ? 0 : 1;
        }
    }
}

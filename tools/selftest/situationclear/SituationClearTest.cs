// Usage: node tools/selftest/situationclear/run.ts. Stand-ins for the game types, then one case per refusal, the exit, poll
// and a throwing exit. Exit code 1 on failure.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;

namespace Sims3.Gameplay.CAS
{
    public class Household { public static Household ActiveHousehold; }
    public class SimDescription { public Household Household; public Sim CreatedSim; }
}
namespace Sims3.Gameplay.Core
{
    public class Lot { public Household Household; public List<Sim> Actors = new List<Sim>(); public List<Sim> GetAllActors() { return Actors; } }
}
namespace Sims3.Gameplay.Actors
{
    public class Sim
    {
        public static Sim ActiveActor;
        public SimDescription SimDescription; public bool IsSelectable; public Lot LotCurrent; public string FullName = "Sim";
        public Household Household { get { return SimDescription == null ? null : SimDescription.Household; } }
    }
}
namespace Sims3.Gameplay.Interactions { public class InteractionInstance { public Sim InstanceActor; public object Target; } }
namespace Sims3.Gameplay.Autonomy
{
    public class Pair { public Sim First; }
    public class Keys { List<Sim> mKeys = new List<Sim>(); public void Add(Sim s) { mKeys.Add(s); } }
    public class Walk { public Keys mWalkStyleRequests = new Keys(); }
    public class Situation
    {
        public static List<Situation> sAllSituations = new List<Situation>();
        public Situation Child; public bool SituationExited, LotThrows; public Lot TheLot;
        public List<InteractionInstance> Interactions = new List<InteractionInstance>();
        public List<Pair> mForcedInteractions; public Walk mWalkStyleRequestHelper = new Walk();
        public Lot Lot { get { if (LotThrows) throw new Exception("lot"); return TheLot; } }
        public int Exits, Disposes; public bool Throws;
        public void Exit() { Exits++; SituationExited = true; if (Throws) throw new Exception("cleanup"); Dispose(); }
        public void Dispose() { Disposes++; sAllSituations.Remove(this); }
    }
}
namespace Sims3.Gameplay.Situations
{
    public class VisitSituation : Situation { public Sim mGuest; public List<Sim> mHosts = new List<Sim>(); public Sim mMostFriendlyHost; public Sim Guest { get { return mGuest; } } }
    public class ChildState : Situation { public Sim mHost; }
    public class NpcParty : Situation { }
    public class NpcHouseParty : NpcParty { }
    public class OtherSituation : Situation { }
}
namespace Ts3Agent
{
    public class McpException : Exception { public McpException(string m) : base(m) { } }
    public delegate object Handler(Args a);
    public static class Dispatcher { public static void Register(string n, Handler h) { } }
    public class Args { public Sim Sim; public bool Poll; public string Str(string k) { return "0x0A"; } public bool Has(string k) { return Sim != null; } public bool Bool(string k, bool d) { return Poll; } }
    public static class Util
    {
        public static Sim FindSim(Args a, string k) { return a.Sim; }
        public static Dictionary<string, object> Obj() { return new Dictionary<string, object>(); }
        public static string LotName(Lot l) { return "lot"; }
    }
    public static partial class Handlers
    {
        static int sFails, sChecks;
        static Lot sLot; static Household sHome, sOther; static Sim sGuest, sHost; static VisitSituation sVisit;
        static void RequireLive() { }
        static Lot FindLot(string q) { Check(q == "10", "a 0x lot id reaches FindLot as decimal"); return sLot; }
        static void Check(bool ok, string what) { sChecks++; if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

        static Sim NewSim(Household h) { Sim s = new Sim(); s.SimDescription = new SimDescription(); s.SimDescription.Household = h; s.SimDescription.CreatedSim = s; return s; }
        static VisitSituation Visit(Sim guest)
        {
            VisitSituation v = new VisitSituation(); v.TheLot = sLot; v.mGuest = guest; v.mHosts.Add(sHost);
            Situation.sAllSituations.Add(v); return v;
        }
        static void Setup()
        {
            Situation.sAllSituations.Clear(); Sim.ActiveActor = null;
            Household.ActiveHousehold = new Household(); sHome = new Household(); sOther = new Household();
            sLot = new Lot(); sLot.Household = sHome;
            sHost = NewSim(sHome); sGuest = NewSim(sOther); sVisit = Visit(sGuest);
        }
        static Dictionary<string, object> Run(Sim sim, bool poll) { Args a = new Args(); a.Sim = sim; a.Poll = poll; return (Dictionary<string, object>)SituationClear(a); }
        static int N(Dictionary<string, object> r, string k) { return (int)r[k]; }

        // the reason shows up, and neither this visit nor a clean one on the same lot was ended
        static void Refuses(string what, string reason)
        {
            VisitSituation clean = Visit(NewSim(sOther));
            Situation.sAllSituations.Remove(clean); Situation.sAllSituations.Insert(0, clean);  // checked first: must still not be ended
            int before = Situation.sAllSituations.Count;
            Dictionary<string, object> r = Run(null, false);
            string all = ""; foreach (object o in (List<object>)r["refused_why"]) all += o + "|";
            Check(N(r, "refused") > 0 && all.Contains(reason), what + ": reason '" + reason + "' in '" + all + "'");
            Check(N(r, "exited") == 0 && clean.Exits == 0 && sVisit.Exits == 0 && Situation.sAllSituations.Count == before, what + ": nothing ended");
        }

        static int Main()
        {
            Dictionary<string, object> r;
            Setup(); sLot.Actors.Add(sHost); sLot.Actors.Add(sGuest); sGuest.LotCurrent = sLot;
            r = Run(null, true);
            Check(N(r, "found") == 1 && N(r, "exited") == 0 && N(r, "listed") == 1 && N(r, "guests_on_lot") == 1 && sVisit.Exits == 0, "poll is read only");
            r = Run(null, false);
            Check(N(r, "found") == 1 && N(r, "exited") == 1 && N(r, "still_listed") == 0 && N(r, "listed") == 0 && N(r, "refused") == 0 && N(r, "errors") == 0, "a clean visit is ended");
            Check(sVisit.Exits == 1 && sVisit.Disposes == 1 && N(r, "guests_on_lot") == 1, "Exit once; the guest still on the lot is reported");

            Setup(); sLot.Household = Household.ActiveHousehold; Refuses("active household's lot", "lot: active household");
            Setup(); sLot.Household = null; Refuses("lot without household", "lot: unknown scope");
            Setup(); sGuest.SimDescription.Household = Household.ActiveHousehold; Refuses("household guest", "active household");
            Setup(); sGuest.IsSelectable = true; Refuses("selectable guest", "selectable");
            Setup(); Sim.ActiveActor = sGuest; Refuses("selected guest", "selectable");
            Setup(); sGuest.SimDescription.Household = null; Refuses("guest without household", "unknown scope (no household)");
            Setup(); sGuest.SimDescription = null; Refuses("guest without description", "no Sim");
            Setup(); sVisit.mGuest = null; Refuses("no guest", "no guest");
            Sim mine;
            Setup(); mine = NewSim(Household.ActiveHousehold); sVisit.mHosts.Add(mine); Refuses("household host", "active household");
            Setup(); sVisit.mMostFriendlyHost = mine = NewSim(Household.ActiveHousehold); Refuses("household friendliest host", "active household");
            Setup(); ChildState c = new ChildState(); c.mHost = NewSim(Household.ActiveHousehold); sVisit.Child = c; Refuses("household Sim in a child state", "active household");
            Setup(); InteractionInstance i = new InteractionInstance(); i.InstanceActor = NewSim(Household.ActiveHousehold); sVisit.Interactions.Add(i); Refuses("household actor", "active household");
            Setup(); i = new InteractionInstance(); i.InstanceActor = sGuest; i.Target = NewSim(Household.ActiveHousehold); sVisit.Interactions.Add(i); Refuses("household target", "active household");
            Setup(); Pair p = new Pair(); p.First = NewSim(Household.ActiveHousehold); sVisit.mForcedInteractions = new List<Pair>(); sVisit.mForcedInteractions.Add(p); Refuses("household forced interaction", "active household");
            Setup(); sVisit.mWalkStyleRequestHelper.mWalkStyleRequests.Add(NewSim(Household.ActiveHousehold)); Refuses("household walk style", "active household");
            Setup(); sVisit.mWalkStyleRequestHelper.mWalkStyleRequests = null; Refuses("unreadable participants", "not readable");
            Setup(); NpcParty party = new NpcHouseParty(); party.TheLot = sLot; Situation.sAllSituations.Add(party); Refuses("NPC party", "party is never ended"); Check(party.Exits == 0, "party not ended");
            Setup(); Situation bad = new OtherSituation(); bad.LotThrows = true; Situation.sAllSituations.Add(bad); Refuses("unreadable lot", "lot is not readable");

            Setup(); sVisit.Throws = true;
            r = Run(null, false);
            Check(N(r, "exited") == 0 && N(r, "errors") == 1 && N(r, "still_listed") == 1 && N(r, "listed") == 1 && sVisit.Disposes == 0, "a throwing Exit is an error, still listed, no Dispose fallback");
            Check(((List<object>)Run(null, true)["listed_types"])[0].Equals("VisitSituation (exited)"), "poll shows the exited entry as listed");

            Setup(); Sim two = NewSim(sOther); VisitSituation second = Visit(two); two.LotCurrent = new Lot();
            r = Run(two, false);
            Check(N(r, "found") == 1 && second.Exits == 1 && sVisit.Exits == 0 && N(r, "listed") == 1 && N(r, "guests_on_lot") == 0, "named Sim: only its visit");

            Setup(); Situation other = new OtherSituation(); other.TheLot = sLot; Situation.sAllSituations.Add(other); VisitSituation away = Visit(sGuest); away.TheLot = new Lot(); Situation.sAllSituations.Add(sVisit);
            r = Run(null, false);
            Check(N(r, "found") == 1 && sVisit.Exits == 1 && other.Exits == 0 && away.Exits == 0, "another type and another lot are left alone, a double entry is ended once");
            Check(N(r, "still_listed") == 1 && N(r, "listed") == 2, "the second entry of a doubled visit counts as listed");
            Console.WriteLine(sFails == 0 ? "situationclear: OK (" + sChecks + " checks)" : "situationclear: " + sFails + " of " + sChecks + " FAILED");
            return sFails == 0 ? 0 : 1;
        }
    }
}

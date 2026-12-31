using System;
using System.Collections.Generic;

class Sim { public ulong ObjectId; public SimDescription SimDescription; public OpportunityManager OpportunityManager; }
class SimDescription { public Sim CreatedSim; public bool ToddlerOrBelow, Player; public Lot LotHome = new Lot(); public string FullName = "x"; public ulong SimDescriptionId; public OpportunityHistory OpportunityHistory; }
class Lot { public ulong LotId; public bool Out; }
class OpportunityHistory
{
    public class OpportunityExportInfo { public ulong TargetSimDescriptionId, SourceSimDescriptionId; }
    public OpportunityExportInfo[] Current = new OpportunityExportInfo[3]; public bool Throws;
    public OpportunityExportInfo[] GetCurrentOpportunities() { if (Throws) throw new InvalidOperationException(); return Current; }
}
enum TimeUnit { Hours }
static class SimClock { public static long CurrentTicks; public static long ConvertToTicks(int n, TimeUnit u) { return n * 100; } }
class Household { public static Household ActiveHousehold; public List<SimDescription> SimDescriptions = new List<SimDescription>(); }
class OpportunityManager { List<Opportunity> list = new List<Opportunity>(); public bool Throws; public List<Opportunity> List { get { if (Throws) throw new InvalidOperationException(); return list; } set { list = value; } } }
class Opportunity
{
    public SimDescription TargetSimDescription; public object TargetObject, SourceObject, CustomTarget; public Sim Resumed; public bool Throws;
    public class SourceOrTargetInfo { public ulong ObjectId; }
    public SourceOrTargetInfo OriginalTarget; private object mTargetDeletedListener;
    public void Listen(object l) { mTargetDeletedListener = l; }
    public bool TryResumeOpportunity(Sim s) { if (Throws) throw new InvalidOperationException(); Resumed = s; return true; }
}

static class OppTest
{
    static int bad;
    static void Ok(bool ok, string what) { if (!ok) { bad++; Console.WriteLine("FAIL " + what); } }
    static int lines;
    static void DiagLine(string s) { lines++; }
    static bool IsPlayerDesc(SimDescription d) { return d.Player; }

    static bool sw;
    static bool ShortcutOn(string n) { return sw && n == "clouddesimopp"; }
    static Lot DsHome(SimDescription d) { return d.LotHome; }
    static bool homeOut;
    static int CbIndex(ulong id) { return homeOut ? 0 : -1; }

    //EXTRACTED

    static void Narrow()
    {
        Opportunity o;
        SimDescription npc = Desc(); Sim s = npc.CreatedSim;
        Household hh = Home(out o);
        o.TargetSimDescription = npc; o.TargetObject = s;
        SimClock.CurrentTicks = 1000; sOppHot.Clear();
        sw = true; sOppHooks = false; Ok(FqOppTie(hh, s), "no hooks: target holds");
        sOppHooks = true; sw = false; Ok(FqOppTie(hh, s), "switch off: target holds");
        sw = true; Ok(!FqOppTie(hh, s), "narrow: target may leave");
        o.SourceObject = s; Ok(FqOppTie(hh, s), "narrow: source holds"); o.SourceObject = null;
        o.CustomTarget = npc; Ok(FqOppTie(hh, s), "narrow: custom target holds"); o.CustomTarget = null;
        Lot home = npc.LotHome; npc.LotHome = null; Ok(FqOppTie(hh, s), "narrow: homeless holds"); npc.LotHome = home;
        npc.Player = true; Ok(FqOppTie(hh, s), "narrow: player Sim holds"); npc.Player = false;
        OppMarkHot(npc.SimDescriptionId); Ok(FqOppTie(hh, s), "hot holds");
        SimClock.CurrentTicks = 1299; Ok(FqOppTie(hh, s), "hot to 3 hours");
        SimClock.CurrentTicks = 1300; Ok(!FqOppTie(hh, s), "cold after 3 hours");
        o.TargetObject = null;   // suspended
        homeOut = true; Ok(!OppWaits(npc), "suspended, cold, home out: waits");
        homeOut = false; Ok(!OppWaits(npc), "home loaded, not hot: no back and forth");
        homeOut = true; sw = false; Ok(OppWaits(npc), "switch off: comes back at once"); sw = true;
        OppResume(npc, s); Ok(OppHot(npc.SimDescriptionId) && OppWaits(npc), "resume marks hot");
        sOppHot.Clear();
        for (ulong i = 1; i <= 70; i++) { SimClock.CurrentTicks = 2000 + (long)i; OppMarkHot(5000 + i); }
        Ok(sOppHot.Count == 64 && OppHot(5070) && !OppHot(5001), "bounded, oldest dropped");
        // the household walk's exception
        sOppHot.Clear(); sOppHooks = true; sw = true;
        SimDescription t = Desc(); Sim ts = t.CreatedSim; ts.ObjectId = 77;
        Opportunity w = new Opportunity { TargetSimDescription = t, TargetObject = ts, OriginalTarget = new Opportunity.SourceOrTargetInfo { ObjectId = 77 } };
        w.Listen(new object());
        object other = new object();
        Func<object[]> walk = () => { List<object> k = new List<object> { ts, w.OriginalTarget, other }; OppWalkDrop(w, k); return k.ToArray(); };
        Ok(walk().Length == 1 && walk()[0] == other, "walk: target and his id copy dropped, the rest kept");
        w.OriginalTarget.ObjectId = 78; Ok(walk().Length == 2 && walk()[0] == w.OriginalTarget, "walk: an id copy of something else holds"); w.OriginalTarget.ObjectId = 77;
        sw = false; Ok(walk().Length == 3, "walk: switch off unchanged"); sw = true;
        sOppWalkKeep = true; Ok(walk().Length == 3, "walk: the save's walk unchanged"); sOppWalkKeep = false;
        w.Listen(null); Ok(walk().Length == 3, "walk: not accepted (no listener) holds"); w.Listen(new object());
        w.SourceObject = ts; Ok(walk().Length == 3, "walk: also the source holds"); w.SourceObject = null;
        t.Player = true; Ok(walk().Length == 3, "walk: a player Sim holds"); t.Player = false;
        OppMarkHot(t.SimDescriptionId); Ok(walk().Length == 3, "walk: hot holds"); sOppHot.Clear();
        List<object> plain = new List<object> { ts }; OppWalkDrop(other, plain); Ok(plain.Count == 1, "walk: only an opportunity's own field");
        sOppHooks = false; sw = false;
    }

    static ulong next;
    static SimDescription Desc() { SimDescription d = new SimDescription(); d.CreatedSim = new Sim(); d.CreatedSim.SimDescription = d; d.SimDescriptionId = ++next; return d; }
    static Household Home(out Opportunity o)
    {
        SimDescription h = Desc(); h.Player = true;
        h.CreatedSim.OpportunityManager = new OpportunityManager();
        o = new Opportunity(); h.CreatedSim.OpportunityManager.List.Add(o);
        Household hh = new Household(); hh.SimDescriptions.Add(h);
        Household.ActiveHousehold = hh;
        return hh;
    }

    static int Main()
    {
        Opportunity o;
        SimDescription npc = Desc(), other = Desc();
        Sim s = npc.CreatedSim;

        Household hh = Home(out o);
        Ok(!FqOppTie(hh, s), "no opportunity on this Sim = may leave");
        o.TargetSimDescription = npc; Ok(FqOppTie(hh, s), "target holds");
        o.TargetSimDescription = null; o.SourceObject = s; Ok(FqOppTie(hh, s), "source holds");
        o.SourceObject = null; o.TargetObject = s; Ok(FqOppTie(hh, s), "custom target holds");
        Ok(Tie(false, false, false, false, false, false, FqOppTie(hh, s), false) == "tie:opportunity", "pregnant released: still tie:opportunity");
        Ok(FqOppTie(null, s), "unknown household holds");

        // boarding school: no body, the history names the Sim
        hh = Home(out o);
        SimDescription m = Desc(); hh.SimDescriptions.Add(m); m.CreatedSim = null; m.OpportunityHistory = new OpportunityHistory();
        OpportunityHistory.OpportunityExportInfo e = new OpportunityHistory.OpportunityExportInfo();
        m.OpportunityHistory.Current[1] = e;
        e.TargetSimDescriptionId = npc.SimDescriptionId; Ok(FqOppTie(hh, s), "boarding school: target holds");
        Ok(!FqOppTie(hh, other.CreatedSim), "boarding school: another Sim may leave");
        e.TargetSimDescriptionId = 0; e.SourceSimDescriptionId = npc.SimDescriptionId; Ok(FqOppTie(hh, s), "boarding school: source holds");
        // away on a trip: no body, nothing accepted
        e.SourceSimDescriptionId = 0; Ok(!FqOppTie(hh, s), "away on a trip with no opportunity: no hold");
        m.OpportunityHistory.Current = null; Ok(!FqOppTie(hh, s), "no current array: no hold");
        m.OpportunityHistory = null; Ok(!FqOppTie(hh, s), "no history: no hold");
        Ok(lines == 0, "a member without a body is no fault");

        // body there, list missing: the history, and one line per sim-hour
        m.CreatedSim = new Sim(); m.OpportunityHistory = new OpportunityHistory(); m.OpportunityHistory.Current[0] = e;
        Ok(!FqOppTie(hh, s), "list missing, nothing recorded: no hold");
        e.TargetSimDescriptionId = npc.SimDescriptionId; Ok(FqOppTie(hh, s), "list missing: recorded target holds");
        Ok(lines == 1, "one line in the hour");
        SimClock.CurrentTicks = 100; FqOppTie(hh, s); Ok(lines == 2, "a new line after a sim-hour");
        SimClock.CurrentTicks = 0; FqOppTie(hh, s); Ok(lines == 3, "clock back does not silence it");
        m.CreatedSim = null; m.ToddlerOrBelow = true; e.TargetSimDescriptionId = 0; sOppNoted = -1; lines = 0;
        m.CreatedSim = new Sim(); FqOppTie(hh, s); Ok(lines == 0, "a toddler has no list: no line");
        m.ToddlerOrBelow = false;

        // throws
        m.CreatedSim.OpportunityManager = new OpportunityManager(); m.CreatedSim.OpportunityManager.List = null; m.OpportunityHistory.Throws = true;
        Ok(FqOppTie(hh, s) && lines == 1, "history throws: hold and say so");
        m.OpportunityHistory.Throws = false; m.CreatedSim = new Sim(); m.CreatedSim.OpportunityManager = new OpportunityManager();
        m.CreatedSim.OpportunityManager.List = new List<Opportunity> { new Opportunity() };
        m.CreatedSim.OpportunityManager.Throws = true; sOppNoted = -1; lines = 0;
        Ok(!FqOppTie(hh, s) && lines == 1, "list throws: history read, no hold for an unnamed Sim");

        Home(out o); o.TargetSimDescription = npc;
        OppResume(npc, s); Ok(o.Resumed == s, "suspended target resumed");
        Ok(OppWaits(npc), "suspended target comes back at once");
        npc.Player = true; Ok(!OppWaits(npc), "household target: no early return"); npc.Player = false;
        o.Resumed = null; o.TargetObject = s; OppResume(npc, s); Ok(o.Resumed == null, "a target that is there is left alone");
        Ok(!OppWaits(npc), "a target that is there does not wait");
        o.TargetObject = null; OppResume(other, other.CreatedSim); Ok(o.Resumed == null, "not called for another Sim");

        hh = Home(out o); o.TargetSimDescription = npc; o.Throws = true;
        Opportunity second = new Opportunity(); second.TargetSimDescription = npc;
        hh.SimDescriptions[0].CreatedSim.OpportunityManager.List.Add(second);
        try { OppResume(npc, s); } catch (Exception) { Ok(false, "a throw leaves the make alone"); }
        Ok(second.Resumed == s, "one throw does not stop the next");

        Household.ActiveHousehold = null; Ok(!OppWaits(npc), "unknown household: no early return");
        Narrow();
        return bad;
    }
}

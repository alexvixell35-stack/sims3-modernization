// The two save holes of a lent career (docs/1016 sec. 20) on fake game types. run.ts puts the real bodies of RhHhLent, RhHhBind, RhHhUnlend,
// RhHhIdBack and RhHhSaveIds (CloudedRabbitHoleHousehold.cs) in place of the marker line; SaveHold.cs is the real file.
using System;
using System.Collections.Generic;
using System.Reflection;
using Ts3Fixes;

struct ObjectGuid
{
    public ulong V; public ObjectGuid(ulong v) { V = v; }
    public static readonly ObjectGuid InvalidObjectGuid = new ObjectGuid(0);
    public static bool operator ==(ObjectGuid a, ObjectGuid b) { return a.V == b.V; }
    public static bool operator !=(ObjectGuid a, ObjectGuid b) { return a.V != b.V; }
    public override bool Equals(object o) { return o is ObjectGuid && ((ObjectGuid)o).V == V; }
    public override int GetHashCode() { return (int)V; }
}
class RabbitHole { public ObjectGuid ObjectId; }
class CareerLocation { public RabbitHole Owner; public List<SimDescription> Workers = new List<SimDescription>(); }
class Occupation { public SimDescription OwnerDescription; }
class Career : Occupation
{
    public CareerLocation mCareerLoc; public ObjectGuid mCareerLocOwnerGuid;
    public List<CareerLocation> Locations = new List<CareerLocation>();
    // EA's setter: a location without a building writes an invalid id
    public void SetLoc(CareerLocation v) { mCareerLoc = v; mCareerLocOwnerGuid = v != null && v.Owner != null ? v.Owner.ObjectId : ObjectGuid.InvalidObjectGuid; }
}
class CareerManager { public Occupation Occupation, School; public Dictionary<int, Occupation> QuitCareers; }
class SimDescription { public string FullName = "Test Sim"; public CareerManager CareerManager = new CareerManager(); }

static class RhLentTest
{
    const BindingFlags kF = BindingFlags.Instance | BindingFlags.Public;
    static readonly FieldInfo sRhLoc = typeof(Career).GetField("mCareerLoc", kF), sRhOwner = typeof(Career).GetField("mCareerLocOwnerGuid", kF);
    static readonly Dictionary<SimDescription, bool> sRhHhParked = new Dictionary<SimDescription, bool>();
    static readonly Dictionary<Career, ulong> sRhParkLot = new Dictionary<Career, ulong>();
    static bool sRhPaging;
    static string sLog = "";
    static void ShortcutLog(string s) { }
    static void DiagLine(string s) { sLog += s + "\n"; }

    //BODIES//

    static int sBad;
    static void Ok(bool ok, string what) { if (!ok) { sBad++; Console.WriteLine("FAIL rhlent: " + what); } }
    static readonly ObjectGuid G = new ObjectGuid(77);
    static SimDescription d; static Career c; static CareerLocation real, stand; static long h;
    // a parked Sim whose job is lent as a stand-in without a building
    static void Lend()
    {
        SaveHold.Clear(); sRhHhParked.Clear(); sLog = "";
        d = new SimDescription(); c = new Career(); c.OwnerDescription = d; d.CareerManager.Occupation = c;
        c.mCareerLocOwnerGuid = G; stand = new CareerLocation(); c.mCareerLoc = stand;
        real = new CareerLocation(); real.Owner = new RabbitHole(); real.Owner.ObjectId = G;
        sRhHhParked[d] = true;
        h = SaveHold.Put(new List<RhHhLent> { new RhHhLent(c, stand, G) });
    }
    static int Main()
    {
        // (a) EA wrote an invalid id while the career is lent, then the game saves
        Lend(); c.SetLoc(stand); Ok(c.mCareerLocOwnerGuid == ObjectGuid.InvalidObjectGuid, "setup a");
        RhHhSaveIds();
        Ok(c.mCareerLocOwnerGuid == G, "(a) the right id is written back before the save");
        Ok(c.mCareerLoc == stand && SaveHold.Count == 1, "(a) the lend goes on");
        // another valid id is not ours: kept and logged, at the save and at the unlend
        Lend(); c.mCareerLocOwnerGuid = new ObjectGuid(5); RhHhSaveIds();
        Ok(c.mCareerLocOwnerGuid.V == 5 && sLog.Contains("kept at save"), "(a) another valid id is kept and logged");
        RhHhUnlend(h); Ok(c.mCareerLocOwnerGuid.V == 5 && c.mCareerLoc == null, "unlend keeps another valid id");
        // EA ended the job during the call: no id comes back
        Lend(); c.SetLoc(null); RhHhSaveIds(); RhHhUnlend(h);
        Ok(c.mCareerLoc == null && c.mCareerLocOwnerGuid == ObjectGuid.InvalidObjectGuid && sLog == "", "a job EA ended stays ended");
        // still parked: back to unbound, the normal rebind does the rest
        Lend(); c.SetLoc(stand); c.Locations.Add(real); RhHhUnlend(h);
        Ok(c.mCareerLoc == null && c.mCareerLocOwnerGuid == G && real.Workers.Count == 0 && SaveHold.Count == 0, "a parked Sim is not bound by the unlend");
        // (b) the lot pages in while the career is lent: the bind skips it and the Sim leaves the parked set
        Lend(); c.Locations.Add(real); Ok(RhHhBind(d), "setup b: the bind reports success"); sRhHhParked.Remove(d);
        Ok(c.mCareerLoc == stand, "setup b: the bind skipped the lent career");
        RhHhUnlend(h);
        Ok(c.mCareerLoc == real && real.Workers.Contains(d) && c.mCareerLocOwnerGuid == G, "(b) the Sim has its work location after the unlend");
        // building not found: nothing is guessed, logged
        Lend(); sRhHhParked.Remove(d); RhHhUnlend(h);
        Ok(c.mCareerLoc == null && c.mCareerLocOwnerGuid == G && sLog.Contains("late bind FAIL"), "(b) no building: id kept, logged");
        // a number without a record (frame saved before a load, or a null list read as 0)
        Lend(); RhHhUnlend(0); RhHhUnlend(12345); Ok(c.mCareerLoc == stand && SaveHold.Count == 1, "0 and an unknown number do nothing");
        if (sBad == 0) Console.WriteLine("rhlent ok");
        return sBad == 0 ? 0 : 1;
    }
}

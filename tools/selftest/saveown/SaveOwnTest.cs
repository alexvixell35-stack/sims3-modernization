// Cases for SaveOwnCore (the queue swap around EA's save write). "E*" entries are EA's, "O*" ours, "S*" stand-ins.
using System;
using System.Collections.Generic;
using Ts3Fixes;

static class SaveOwnTest
{
    static int sFail;
    static List<SaveOwnCore.Taken> sTaken = new List<SaveOwnCore.Taken>();
    static void Eq(string what, string want, string got) { if (want != got) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }
    static List<object> Q(params object[] a) { return new List<object>(a); }
    static string S(List<object> l) { return string.Join(",", l.ConvertAll<string>(delegate(object o) { return (string)o; }).ToArray()); }
    static bool Ours(object o) { return ((string)o)[0] == 'O'; }
    static object Stand(object o) { return "S" + ((string)o).Substring(1); }
    static object None(object o) { return null; }
    static object Out_(object o) { return SaveOwnCore.LeaveOut; }
    static List<string> sKept = new List<string>();
    static void Keep(object o, string why) { sKept.Add((string)o + ":" + (why ?? "-")); }
    static string Kept() { string s = string.Join(",", sKept.ToArray()); sKept.Clear(); return s; }

    static int Out(List<object> l, string busy, Converter<object, object> stand)
    {
        int left = 0;
        SaveOwnCore.Out(l, Ours, delegate(object o) { return (string)o == busy; }, stand, Keep, sTaken, ref left);
        return left;
    }

    // as CloudedSaveBarrier does it; returns what the write saw
    static string Save(List<object> l, Converter<object, object> stand, bool boom)
    {
        string seen = null;
        Out(l, null, stand);
        try
        {
            try { seen = S(l); if (boom) throw new InvalidOperationException(); }
            finally { SaveOwnCore.Back(sTaken); }
        }
        catch (InvalidOperationException) { }
        return seen;
    }

    static int Main()
    {
        List<object> l = Q("E1", "O1", "E2", "O2");
        Eq("swapped for the write", "E1,S1,E2,S2", Save(l, Stand, false));
        Eq("put back in order", "E1,O1,E2,O2", S(l));
        Eq("second save", "E1,S1,E2,S2", Save(l, Stand, false));
        Eq("back after a throwing write (seen)", "E1,S1,E2,S2", Save(l, Stand, true));
        Eq("back after a throwing write", "E1,O1,E2,O2", S(l));
        Eq("nothing left recorded", "0", sTaken.Count.ToString());

        l = Q("O1", "O2", "E1", "O3");
        Eq("clouded lot: left out of the save", "E1", Save(l, Out_, false));
        Eq("left out: back in order", "O1,O2,E1,O3", S(l));
        Kept();
        Eq("no stand-in: ours stays", "O1,O2,E1,O3", Save(l, None, false));
        Eq("no stand-in: counted", "O1:-,O2:-,O3:-", Kept());
        Eq("stand-in throws: ours stays", "O1,O2,E1,O3", Save(l, delegate(object o) { throw new InvalidOperationException(); }, false));
        Eq("stand-in throws: reason", "O1:InvalidOperationException,O2:InvalidOperationException,O3:InvalidOperationException", Kept());
        Eq("stand-in of our own type: ours stays", "O1,O2,E1,O3", Save(l, delegate(object o) { return "O9"; }, false));
        Eq("after those: in order", "O1,O2,E1,O3", S(l));
        Eq("mixed: stand-in, left out, kept", "S1,E1,O3", Save(l, delegate(object o) { return (string)o == "O1" ? "S1" : (string)o == "O2" ? SaveOwnCore.LeaveOut : null; }, false));
        Eq("mixed: back in order", "O1,O2,E1,O3", S(l));
        Kept();

        l = Q("O1", "O2");
        Eq("running entry counted", "1", Out(l, "O1", Stand).ToString());
        Eq("running entry untouched", "O1,S2", S(l));
        SaveOwnCore.Back(sTaken);
        Eq("running: back", "O1,O2", S(l));

        l = Q("E1", null, "E2");
        int left = 0;
        SaveOwnCore.Out(l, delegate(object o) { return false; }, delegate(object o) { return false; }, Stand, Keep, sTaken, ref left);
        Eq("EA entries only: none taken", "0", sTaken.Count.ToString());

        // the stand-in left the queue, moved, or started before the put-back: ours is not put over it
        l = Q("E1", "O1");
        Out(l, null, Stand); l.RemoveAt(1);
        Eq("stand-in gone: counted", "1", SaveOwnCore.Back(sTaken).ToString());
        Eq("stand-in gone: ours stays out", "E1", S(l));
        l = Q("E1", "O1");
        Out(l, null, Stand); l.RemoveAt(0);
        Eq("stand-in moved: counted", "1", SaveOwnCore.Back(sTaken).ToString());
        Eq("stand-in moved: left in place", "S1", S(l));
        l = Q("E1", "O1");
        bool started = false; int n = 0;
        SaveOwnCore.Out(l, Ours, delegate(object o) { return started && (string)o == "S1"; }, Stand, Keep, sTaken, ref n);
        started = true;
        Eq("stand-in running: counted", "1", SaveOwnCore.Back(sTaken).ToString());
        Eq("stand-in running: left in place", "E1,S1", S(l));

        // household Sim (the core has no Sim scope): waiting trip, running trip, clouded lot, failed save
        l = Q("Owork");
        Eq("household waiting trip: EA's in the file", "Swork", Save(l, Stand, false));
        Eq("household waiting trip: live queue unchanged", "Owork", S(l));
        Eq("household failed save: EA's at the write", "Swork", Save(l, Stand, true));
        Eq("household failed save: live queue unchanged", "Owork", S(l));
        Eq("household clouded lot: left out of the file", "", Save(l, Out_, false));
        Eq("household clouded lot: live queue unchanged", "Owork", S(l));
        Eq("household clouded lot, failed save", "", Save(l, Out_, true));
        Eq("household clouded lot, failed save: live queue unchanged", "Owork", S(l));
        Eq("household running trip: counted", "1", Out(l, "Owork", Stand).ToString());
        SaveOwnCore.Back(sTaken);
        Eq("household running trip: live queue unchanged", "Owork", S(l));

        Console.WriteLine(sFail == 0 ? "saveown: all cases pass" : "saveown: " + sFail + " FAILED");
        return sFail == 0 ? 0 : 1;
    }
}

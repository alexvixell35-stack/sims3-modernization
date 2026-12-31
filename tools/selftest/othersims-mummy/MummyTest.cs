using System; using C = Ts3Fixes.OtherSimsMummyCore;
static class T {
  static int bad;
  static void Is(string n, object got, object want) { if (!object.Equals(got, want)) { bad++; Console.WriteLine("FAIL " + n + ": " + got + " want " + want); } }
  // good case is all inputs allowing; each row flips one input
  static string Take(bool ready, bool sarc, bool seen, bool slot, bool busy, bool noTarget, double since) { return C.MuTakePlan(ready, sarc, seen, slot, busy, noTarget, since, 30); }
  static int Give(bool row, bool whole, bool saving, bool sarc, bool fieldNull, bool desc, bool body, bool guard, int tries, bool taken = false) { return C.MuGivePlan(row, whole, saving, sarc, fieldNull, desc, body, taken, guard, tries); }
  // the take against a fake world; fail = the step that throws (late: after its write)
  class Body : C.IMuBody {
    public string Fail, Also; public bool Late, Stays, Stored = true, Reads = true, Row, FieldSet = true, TargetSet = true, Gone;
    void Do(string step, Action write) { bool fails = Fail == step || Also == step; if (!fails || (Late && Fail == step)) write(); if (fails) throw new Exception(step); }
    public bool Put() { bool ok = Stored; Do("put", delegate { Row = ok; }); return ok; }
    public bool ReadBack() { Do("read", delegate { }); return Reads; }
    public void Broadcaster() { Do("broadcaster", delegate { }); }
    public void Target() { Do("target", delegate { TargetSet = false; }); }
    public void Field() { Do("field", delegate { FieldSet = false; }); }
    public void Destroy() { Do("destroy", delegate { Gone = !Stays; }); }
    public bool Destroyed() { Do("destroyed", delegate { }); return Gone; }
    public void Restore() { Do("restore", delegate { FieldSet = true; TargetSet = true; }); }
    public void RemoveRow() { Do("remove", delegate { Row = false; }); }
  }
  static void TakeOrder() {
    Body b = new Body(); Is("run", C.MuTakeRun(b), null); Is("run state", b.Row && b.Gone && !b.FieldSet && !b.TargetSet, true);
    b = new Body(); b.Stored = false; Is("not stored", C.MuTakeRun(b), "row not stored"); Is("not stored state", !b.Row && !b.Gone && b.FieldSet, true);
    b = new Body(); b.Reads = false; Is("read back", C.MuTakeRun(b), "row read back"); Is("read back state", !b.Row && !b.Gone && b.FieldSet, true);
    // one throw, then the same with the destroy failing first (destroyed, restore and remove are only reached after it)
    foreach (string step in new string[] { "put", "read", "broadcaster", "target", "field", "destroy", "destroyed", "restore", "remove" })
      foreach (bool late in new bool[] { false, true }) {
        b = new Body(); b.Fail = step; b.Late = late;
        if (step == "destroyed" || step == "restore" || step == "remove") b.Also = "destroy";
        bool threw = false; try { C.MuTakeRun(b); } catch (Exception) { threw = true; }
        string n = step + (late ? " late" : "");
        Is(n + " threw", threw, true);
        // the complete mummy, or a row
        Is(n + " nothing lost", b.Row || (!b.Gone && b.FieldSet && b.TargetSet), true);
        // a throw before the body is gone: the mummy as it was, and no row left behind
        if (step == "broadcaster" || step == "target" || step == "field" || (step == "destroy" && !late)) Is(n + " undone", !b.Row && !b.Gone && b.FieldSet && b.TargetSet, true);
      }
  }
  // the give against a fake world: Made = a body exists, Named = the sarcophagus names it
  class Back : C.IMuGive {
    public string Fail, Log = ""; public bool Stored = true, Made, Named, Row = true, Desc = true, Accepts = true, Makes = true;
    void Do(string step) { Log += step + " "; if (Fail == step) throw new Exception(step); }
    public bool PutTries(int t) { Do("put" + t); return Stored; }
    public bool Make() { Made = Makes; Do("make"); return Makes; }
    public void Setup() { Named = true; Do("setup"); }
    public bool Push() { Do("push"); return Accepts; }
    public void Undo() { Do("undo"); Made = false; Named = false; }
    public void End() { Do("end"); Desc = false; }
    public void Name() { Do("name"); Named = true; }
    public void RemoveRow() { Do("remove"); Row = false; }
  }
  static void Gives(string n, int plan, int tries, Back g, string why, string log) { Is(n, C.MuGiveRun(plan, tries, g), why); Is(n + " order", g.Log, log); }
  static void GiveOrder() {
    Gives("give", C.kMake, 0, new Back(), null, "put1 make setup push remove ");
    Gives("give none", C.kNone, 0, new Back(), null, "");
    Gives("give wait", C.kWait, 0, new Back(), "wait", "");
    Gives("give drop", C.kDrop, 0, new Back(), null, "remove ");
    Gives("give name", C.kName, 3, new Back(), null, "name remove ");
    Gives("give end", C.kEnd, 3, new Back(), null, "end remove ");
    Back g = new Back(); g.Stored = false; Gives("try not stored", C.kMake, 0, g, "try not stored", "put1 ");
    g = new Back(); g.Makes = false; Gives("no body", C.kMake, 1, g, "no body", "put2 make undo ");
    g = new Back(); g.Accepts = false; Gives("refused", C.kMake, 2, g, "push refused", "put3 make setup push undo ");
    foreach (string step in new string[] { "put1", "make", "setup", "push" }) {
      g = new Back(); g.Fail = step; bool threw = false; try { C.MuGiveRun(C.kMake, 0, g); } catch (Exception) { threw = true; }
      Is(step + " give threw", threw, true); Is(step + " give state", g.Row && g.Desc && !g.Made && !g.Named, true);
    }
    g = new Back(); g.Fail = "end"; try { C.MuGiveRun(C.kEnd, 3, g); } catch (Exception) { } Is("end throws, row stays", g.Row, true);
    g = new Back(); g.Fail = "name"; try { C.MuGiveRun(C.kName, 0, g); } catch (Exception) { } Is("name throws, row stays", g.Row, true);
  }
  static void BodyStays() {
    Body b = new Body(); b.Stays = true; Is("body stays", C.MuTakeRun(b), "body stays");
    Is("body stays state", b.Row && !b.Gone && b.FieldSet && b.TargetSet, true);
  }
  static int Main() {
    TakeOrder();
    GiveOrder();
    BodyStays();
    Is("take", Take(true, true, false, false, false, true, 0), null);
    Is("rows", Take(false, true, false, false, false, true, 0), "rows not ready");
    Is("sarc", Take(true, false, false, false, false, true, 0), "no sarcophagus");
    Is("seen", Take(true, true, true, false, false, true, 0), "seen");
    Is("slot", Take(true, true, false, true, false, true, 0), "slot");
    Is("busy", Take(true, true, false, false, true, true, 99), "return queued");
    Is("chase", Take(true, true, false, false, false, false, 29), "chase");
    Is("chase over", Take(true, true, false, false, false, false, 30), null);
    Is("make", Give(true, true, false, true, true, true, false, false, 0), C.kMake);
    Is("no row", Give(false, true, false, true, true, true, false, false, 0), C.kNone);
    Is("lot not whole", Give(true, false, false, true, true, true, false, false, 0), C.kWait);
    Is("saving", Give(true, true, true, true, true, true, false, false, 0), C.kWait);
    Is("field set", Give(true, true, false, true, false, true, true, false, 0), C.kDrop);
    Is("no desc", Give(true, true, false, true, true, false, false, false, 0), C.kDrop);
    Is("unnamed body", Give(true, true, false, true, true, true, true, false, 0), C.kName);
    Is("unnamed body, tries used", Give(true, true, false, true, true, true, true, false, 3), C.kName);
    Is("body named elsewhere", Give(true, true, false, true, true, true, true, false, 0, true), C.kDrop);
    Is("body, sarc gone", Give(true, true, false, false, false, true, true, false, 0), C.kDrop);
    Is("body, sarc gone, guarded", Give(true, true, false, false, false, true, true, true, 0), C.kWait);
    Is("damaged young", C.MuDamagedOver(C.kDamagedMin - 1), false); Is("damaged old", C.MuDamagedOver(C.kDamagedMin), true);
    Is("sarc gone", Give(true, true, false, false, false, true, false, false, 0), C.kEnd);
    Is("sarc gone, guarded", Give(true, true, false, false, false, true, false, true, 0), C.kWait);
    Is("guard with sarc", Give(true, true, false, true, true, true, false, true, 0), C.kMake);
    Is("third try", Give(true, true, false, true, true, true, false, false, 2), C.kMake);
    Is("tries used", Give(true, true, false, true, true, true, false, false, 3), C.kEnd);
    Is("create", C.MuCreateAllowed(false), true); Is("create with row", C.MuCreateAllowed(true), false);
    ulong d, l; int n;
    Is("round", C.MuUnpack(C.MuPack(ulong.MaxValue, 7, 2), out d, out l, out n) && d == ulong.MaxValue && l == 7 && n == 2, true);
    Is("null", C.MuUnpack(null, out d, out l, out n), false);
    Is("short", C.MuUnpack(new ulong[] { 1, 2 }, out d, out l, out n), false);
    Is("long", C.MuUnpack(new ulong[] { 1, 2, 0, 0 }, out d, out l, out n), false);
    Is("no desc id", C.MuUnpack(C.MuPack(0, 7, 0), out d, out l, out n), false);
    Is("tries range", C.MuUnpack(new ulong[] { 1, 2, ulong.MaxValue }, out d, out l, out n), false);
    return bad == 0 ? 0 : 1; } }

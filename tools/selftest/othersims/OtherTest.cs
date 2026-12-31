using System; using Ts3Fixes; using C = Ts3Fixes.OtherSimsCore;
static class T {
  static int bad;
  static void Is(string n, object got, object want) { if (!got.Equals(want)) { bad++; Console.WriteLine("FAIL " + n + ": " + got + " want " + want); } }
  static int Main() {
    int[] order = { 13, 7, 14, 6, 4, 5, 8, 3, 2, 1, 10, 11, 9, 12, 0 };
    for (int i = 0; i <= 14; i++) { bool[] b = new bool[15]; for (int k = i; k < 14; k++) b[k] = true;   // i and everything after it
      Is("order " + i, C.Type(b[0], b[1], b[2], b[3], b[4], b[5], b[6], b[7], b[8], b[9], b[10], b[11], b[12], b[13]), order[i]); }
    Is("names", C.TypeName(0) + C.TypeName(13) + C.TypeName(15) + C.TypeName(16) + C.TypeName(-1), "nonetiedmummynonenone");
    Is("acts", C.ActName(0) + C.ActName(1) + C.ActName(2), "holdleavepass");
    Is("clear", C.LotMayClear(2, 0, 0), true); Is("one holds", C.LotMayClear(2, 1, 0), false); Is("household", C.LotMayClear(2, 0, 1), false); Is("empty", C.LotMayClear(0, 0, 0), false);
    Is("held", C.HeldBack(6, "service, Genie"), true); Is("not held", C.HeldBack(4, "service,genie"), false); Is("whole name", C.HeldBack(10, "riders"), false); Is("no list", C.HeldBack(6, null), false);
    string d = "genie, service.Butler,vehicle";
    Is("kind held", C.HeldBy(7, "Butler", d), "service.Butler"); Is("other kind goes", C.HeldBy(7, "Maid", d) == null, true); Is("kind of another type", C.HeldBy(1, "Butler", d) == null, true);
    Is("whole type holds every kind", C.HeldBy(7, "Maid", "service"), "service"); Is("kind unknown", C.HeldBy(7, null, d) == null, true); Is("no kind, no dot match", C.HeldBy(7, "", "service.") == null, true); Is("kind needs the kind", C.HeldBack(7, d), false);
    Is("this round", C.LeavingHolds(5, 5), true); Is("next", C.LeavingHolds(5, 6), true); Is("after", C.LeavingHolds(5, 7), false);
    Is("wait", C.Exit(false, true, 29, 30), 0); Is("gone", C.Exit(true, true, 99, 30), 1); Is("off", C.Exit(false, false, 99, 30), 1); Is("timeout", C.Exit(false, true, 30, 30), 2);
    Is("one line", C.OneLine("a\r\nb"), "a  b");
    // every type name is a hold list entry: a renamed type lets its Sims go under the default list
    string all = ""; for (int i = 0; i < C.kTypes; i++) all += C.TypeName(i) + ",";
    Is("all names", all, "none,staff,tourist,paparazzi,deer,raccoon,genie,service,unicorn,vehicle,rider,carrier,homeless,tied,ghost,mummy,");
    Is("tomb mummy", C.Mummy(C.kHomeless, true), C.kMummy); Is("tied mummy stays tied", C.Mummy(C.kTied, true), C.kTied); Is("mummy on duty", C.Mummy(C.kService, true), C.kService); Is("no mummy", C.Mummy(C.kHomeless, false), C.kHomeless);
    string def = "genie,service.butler,vehicle,rider,carrier,homeless";
    foreach (int t in new int[] { 6, 9, 10, 11, 12 }) Is("default holds " + C.TypeName(t), C.HeldBack(t, def), true);
    Is("default holds EA's Butler", C.HeldBy(7, "Butler", def), "service.butler"); Is("default lets a maid go", C.HeldBy(7, "Maid", def) == null, true);
    Is("staff kind any case", C.HeldBy(1, "Bartender", " STAFF.bartender "), "STAFF.bartender"); Is("staff whole type", C.HeldBy(1, "Bartender", "Staff"), "Staff");
    Is("space after the name", C.HeldBack(6, "genie ,service"), true); Is("tabs and spaces", C.HeldBy(7, "Butler", "vehicle,\t service.BUTLER \t"), "service.BUTLER");
    for (int i = 0; i < 14; i++) { bool[] b = new bool[14]; b[i] = true;   // each flag alone gives its own type
      Is("alone " + i, C.Type(b[0], b[1], b[2], b[3], b[4], b[5], b[6], b[7], b[8], b[9], b[10], b[11], b[12], b[13]), order[i]); }
    return bad == 0 ? 0 : 1; } }

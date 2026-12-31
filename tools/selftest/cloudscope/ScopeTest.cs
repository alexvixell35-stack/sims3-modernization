using System; using Ts3Fixes; using C = Ts3Fixes.CloudScopeCore;
static class T {
  static int bad;
  static void Is(string n, object got, object want) { if (!got.Equals(want)) { bad++; Console.WriteLine("FAIL " + n + ": " + got + " want " + want); } }
  // all false but live = readable Sim without a household and without a link
  static int D(string on) { Func<string, bool> h = k => (" " + on + " ").Contains(" " + k + " ");
    return C.Decide(h("gone"), !h("dead-state"), h("noact"), h("sel"), h("nodesc"), h("nohh"), h("same"), h("was"), h("kin"), h("link"), h("rec")); }
  static int Main() {
    Is("gone", D("gone sel"), C.kGone); Is("not live", D("dead-state noact"), C.kNotLive); Is("no active wins over other", D("noact"), C.kNoActive);
    Is("selected guest wins over other", D("sel"), C.kSelected); Is("no desc", D("nodesc nohh"), C.kNoDesc); Is("active", D("same"), C.kActiveHh);
    Is("other wins over kin", D("kin was link rec"), C.kOtherHh); Is("was", D("nohh was kin"), C.kWasHh); Is("kin", D("nohh kin link"), C.kKin);
    Is("linked", D("nohh link rec"), C.kLinked); Is("record", D("nohh rec"), C.kRecord); Is("no hh", D("nohh"), C.kNoHh);
    // each answer alone: a paired flag must not be what holds the Sim (mutants that need both flags let a Sim go)
    Is("gone alone", D("gone"), C.kGone); Is("not live alone", D("dead-state"), C.kNotLive); Is("no desc alone", D("nodesc"), C.kNoDesc);
    Is("was alone", D("nohh was"), C.kWasHh); Is("kin alone", D("nohh kin"), C.kKin); Is("linked alone", D("nohh link"), C.kLinked);
    Is("selected alone, other household", D("sel"), C.kSelected); Is("selected without desc", D("sel nodesc"), C.kSelected);
    Is("negative code is household", C.Household(-1), true); Is("negative code reads threw", C.Name(-1), "threw");
    for (int i = 0; i <= 12; i++) Is("household " + i, C.Household(i), i <= 10);
    Is("household unknown", C.Household(13) && C.Household(99) && C.Household(-1), true);
    Is("names", C.Name(0) + C.Name(1) + C.Name(10) + C.Name(11) + C.Name(12) + C.Name(99), "gonethrewrecordother-hhno-hhthrew");
    Is("npc grave", C.Record(true, true, false, false, false), false); Is("no grave", C.Record(true, false, false, false, false), true);
    Is("moveable", C.Record(true, true, true, false, false), true); Is("own id", C.Record(true, true, false, true, false), true);
    Is("genie", C.Record(false, false, false, false, true), true); Is("alive", C.Record(false, false, false, false, false), false);
    return bad == 0 ? 0 : 1; } }

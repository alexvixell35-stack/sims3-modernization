// The scope walk (OsScopeCore) and the table (OsSituationCore) of CloudedOtherSimsSituations.cs. Called by run.ts
using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using Ts3Fixes;
using S = Ts3Fixes.OsScopeCore; using G = Ts3Fixes.OsSituationCore;
class FakeSim { public bool Hh; public FakeSim(bool hh) { Hh = hh; } }
class FakeDesc { public bool Hh; public FakeDesc(bool hh) { Hh = hh; } }
struct FakePair { public object First, Second; }
class Bag { object mIn; public Bag(object o) { mIn = o; } }
class BadList : ArrayList { public override IEnumerator GetEnumerator() { throw new InvalidOperationException(); } }
class BaseSit { object mHidden; public void Hide(object o) { mHidden = o; } }
class Sit : BaseSit { object mOne; int mN = 3; string mS = "x"; DayOfWeek mE = DayOfWeek.Friday; FakeSim mTyped; public Sit(object o) { mOne = o; mTyped = o as FakeSim; if (mN + (int)mE == 0) mS = ""; } }
class NpcParty { public object mOpportunityPushedSims, mGuest, Host; }
class NpcPoolParty : NpcParty { }
class HouseParty { public object mOpportunityPushedSims; }
class Caller { FakeSim mSim; public Caller(FakeSim s) { mSim = s; } public void Go() { if (mSim == null) return; } }
static class T {
  static int bad;
  static void Is(string n, object got, object want) { if (!Equals(got, want)) { bad++; Console.WriteLine("FAIL " + n + ": " + got + " want " + want); } }
  static int Ask(object o) {
    if (o is FakeSim) return ((FakeSim)o).Hh ? S.kHold : S.kPass;
    if (o is FakeDesc) return ((FakeDesc)o).Hh ? S.kHold : S.kPass;
    if (o is Version) throw new NullReferenceException();
    return S.kWalk; }
  static bool Holds(object field) { return S.Named(new Sit(field), Ask) != null; }
  static object Pair(object a, object b) { FakePair p = new FakePair(); p.First = a; p.Second = b; return p; }
  static object Deep(object o, int n) { for (int i = 0; i < n; i++) o = new Bag(o); return o; }
  static void Scope() {
    object[] hh = { new FakeSim(true), new FakeDesc(true) }, npc = { new FakeSim(false), new FakeDesc(false) };
    for (int i = 0; i < 2; i++) {
      object h = hh[i], n = npc[i]; string w = i == 0 ? " sim" : " desc";
      Func<object, object>[] into = {
        delegate (object o) { return o; }, delegate (object o) { return new List<object>(new object[] { n, null, o }); },
        delegate (object o) { return new object[] { n, o }; }, delegate (object o) { return new List<object>(new object[] { new ArrayList(new object[] { o }) }); },
        delegate (object o) { Hashtable t = new Hashtable(); t[1] = o; return t; }, delegate (object o) { Hashtable t = new Hashtable(); t[o] = 1; return t; },
        delegate (object o) { Dictionary<object, int> t = new Dictionary<object, int>(); t[o] = 1; return t; },
        delegate (object o) { return Pair(n, o); }, delegate (object o) { return new List<object>(new object[] { Pair(o, 7ul) }); }, delegate (object o) { return new Bag(o); } };
      for (int k = 0; k < into.Length; k++) { Is("household holds, shape " + k + w, Holds(into[k](h)), true); Is("npc free, shape " + k + w, Holds(into[k](n)), false); }
      BaseSit b = new Sit(n); b.Hide(h); Is("private field of a base" + w, S.Named(b, Ask) != null, true);
    }
    Action two = new Caller(new FakeSim(false)).Go; Is("callback npc", Holds(two), false);
    two += new Caller(new FakeSim(true)).Go; Is("callback, second target", S.Named(new Sit(two), Ask), "mOne.mSim.household");   // by the call list, not by the runtime's own fields (Mono names them differently)
    Hashtable map = new Hashtable(); map[1] = new FakeSim(true); Is("map read as a map", S.Named(new Sit(map), Ask), "mOne.household");
    Is("empty", S.Named(new Sit(null), Ask), null);
    Is("unreadable list", S.Named(new Sit(new BadList()), Ask), "mOne.unreadable:InvalidOperationException");
    Is("household test throws", S.Named(new Sit(new Version(1, 0)), Ask), "mOne.unreadable:NullReferenceException");
    Is("no event", S.Named(null, Ask), "unreadable:NullReferenceException");
    Is("names the field", S.Named(new Sit(new FakeSim(true)), Ask), "mOne.household");
    Is("deep npc read", Holds(Deep(new FakeSim(false), S.kDepth)), false); Is("deep household found", Holds(Deep(new FakeSim(true), S.kDepth)), true);
    Is("too deep holds", Holds(Deep(new FakeSim(false), S.kDepth + 1)), true);
    object[] many = new object[S.kObjects - 1]; for (int i = 0; i < many.Length; i++) many[i] = npc[0];
    Is("cap not reached", Holds(many), false); many = new object[S.kObjects]; for (int i = 0; i < many.Length; i++) many[i] = npc[0]; Is("too much holds", Holds(many), true);
    Is("unknown answer holds", S.Named(new Sit(npc[0]), delegate (object o) { return 9; }) != null, true);
    Is("list: household in it", S.SimHolds(true, true, true), true); Is("list: household elsewhere", S.SimHolds(true, true, false), false);
    Is("list: household unread", S.SimHolds(true, false, false), true); Is("list: npc", S.SimHolds(false, true, true) || S.SimHolds(false, false, false), false);
  }
  class IdSit { public object BroughtOverPetId, mRelationshipDictionary, mExcellentGroupieId, mNPCLeavingResult, mFailureHandledSims, mOpportunityPushedSims, mTimeForSimToLeave; }
  static void Numbers() {
    // 7 resolves to an NPC, everything else does not pass
    S.Ask ask = delegate (object o) { S.IdRef r = o as S.IdRef; return r == null ? Ask(o) : Equals(r.Id, 7ul) ? S.kPass : S.kHold; };
    foreach (FieldInfo f in typeof(IdSit).GetFields()) {
      bool map = f.Name != "BroughtOverPetId" && f.Name != "mExcellentGroupieId";
      Func<ulong, object, object> make = delegate (ulong id, object val) { if (!map) return id; Dictionary<ulong, object> d = new Dictionary<ulong, object>(); d[id] = val; return d; };
      IdSit s = new IdSit();
      f.SetValue(s, make(7ul, null)); Is("id of an npc " + f.Name, S.Named(s, ask), null);
      f.SetValue(s, make(8ul, null)); Is("id that holds " + f.Name, S.Named(s, ask), f.Name + ".id");
      f.SetValue(s, make(0ul, null)); Is("unset id " + f.Name, S.Named(s, ask), null);
      if (map) { f.SetValue(s, make(7ul, new FakeSim(true))); Is("value of a map " + f.Name, S.Named(s, ask), f.Name + ".household"); }
    }
    IdSit one = new IdSit(); one.BroughtOverPetId = "x"; Is("unreadable id holds", S.Named(one, ask) != null, true);
    Dictionary<ulong, int> big = new Dictionary<ulong, int>(); for (int i = 0; i <= S.kObjects; i++) big[(ulong)i + 1] = 0;
    one = new IdSit(); one.mTimeForSimToLeave = big; Is("too many ids hold", S.Named(one, delegate (object o) { return S.kPass; }), "mTimeForSimToLeave.too-much");
  }
  // NpcParty: the opportunity keys are history (household guests once offered it); the party's guest or host still holds
  static void Npc() {
    S.Ask ask = delegate (object o) { return o is S.IdRef ? S.kHold : Ask(o); };
    Dictionary<ulong, int> keys = new Dictionary<ulong, int>(); keys[8ul] = 1;
    foreach (NpcParty p in new NpcParty[] { new NpcParty(), new NpcPoolParty() }) {
      string w = " " + p.GetType().Name;
      p.mOpportunityPushedSims = keys; Is("offered household key passes" + w, S.Named(p, ask), null);
      p.mGuest = new FakeSim(true); Is("household guest holds" + w, S.Named(p, ask), "mGuest.household"); p.mGuest = null;
      p.Host = new FakeDesc(true); Is("household host holds" + w, S.Named(p, ask), "Host.household");
    }
    HouseParty other = new HouseParty(); other.mOpportunityPushedSims = keys; Is("another event's keys hold", S.Named(other, ask), "mOpportunityPushedSims.id");
    Is("guest before the arrival", G.NpcPartyStep(false, true, false, true), G.kNpcHold); Is("guest without a host body", G.NpcPartyStep(false, false, true, true), G.kNpcHold);
    Is("host before the arrival", G.NpcPartyStep(true, true, false, false), G.kNpcHold);
    Is("guest is sent off", G.NpcPartyStep(false, true, true, true), G.kNpcLeave); Is("guest sent off goes", G.NpcPartyStep(false, true, true, false), G.kNpcGo);
    Is("host stays", G.NpcPartyStep(true, true, true, false), G.kNpcHost); Is("host listed as guest stays", G.NpcPartyStep(true, true, true, true), G.kNpcHost);
  }
  // every row of the table, written out a second time: a name added, lost or moved in the table fails here
  static readonly string[] Rows = {
    "GroupingSituation VisitSituation GoHereWithSituation InviteToLotSituation PrivacySituation GenericPrivacySituation BusyCrowd PaperBoySituation ShowerPrivacySituation BathtubPrivacySituation SpongeBathPrivacySituation ToiletSituation UrinalSituation WooHooPrivacySituation",
    "HouseParty BirthdayParty PoolParty FeastParty Funeral CostumeParty SlumberParty WildParty TeenParty JuiceKeggerParty BonfireParty GiftGivingParty VictoryParty MasqueradeBall TailgatingParty CampaignFundraiser VideoGameLANParty",
    "NpcParty NpcBonfireParty NpcCostumeParty NpcFeastParty NpcHouseParty NpcJuiceKeggerParty NpcMasqueradeBallParty NpcPoolParty NpcTailgatingParty NpcVictoryParty NpcVideoGameLANParty",
    "UniversityMascotSituation MascotIntroSituation TutorialNpcSituation BabysitterSituation BartenderServiceSituation BurglarSituation ButlerSituation DancerServiceSituation FakeMetaAutonomySituation FirefighterSituation GrimReaperSituation MaidSituation MailCarrierSituation NewspaperDeliverySituation PerformerSituation PizzaDeliverySituation PoliceSituation RepairmanSituation RepomanSituation ResortMaintenanceSituation ResortWorkerSituation SocialWorkerAdoptionSituation SocialWorkerChildAbuseSituation SocialWorkerPetAdoptionSituation SocialWorkerPetPutUpSituation TimeTravelerSituation",
    "WeddingParty WeddingCeremony BachelorParty PromSituation CollegeGraduation FieldTripSituation AcademicLectureSituation AcademicLabSituation OrientationSituation AutographSessionSituation FreeClinicSessionSituation VaccinationSessionSituation FilmCareerSituation HoldAuditionSituation PromoteMovieSituation ImprovedProtestSituation BarBrawlSituation TrickOrTreatSituation HolographicProjectionSituation ForeignVisitorsSituation",
    "GroupInteractionSituation SocialGroupInteractionSituation" };
  static readonly string[] Goes = ("GroupingSituation VisitSituation GoHereWithSituation GenericPrivacySituation InviteToLotSituation PaperBoySituation BusyCrowd PrivacySituation ShowerPrivacySituation BathtubPrivacySituation SpongeBathPrivacySituation ToiletSituation UrinalSituation WooHooPrivacySituation NpcParty NpcBonfireParty NpcCostumeParty NpcFeastParty NpcHouseParty NpcJuiceKeggerParty NpcMasqueradeBallParty NpcPoolParty NpcTailgatingParty NpcVictoryParty NpcVideoGameLANParty").Split(' ');
  static void Table() {
    int[] group = { G.kFree, G.kHouseParty, G.kNpcParty, G.kService, G.kFarEvent, G.kChat };
    int n = 0;
    for (int i = 0; i < Rows.Length; i++) foreach (string name in Rows[i].Split(' ')) {
      n++;
      Is("group " + name, G.Group(name, true), group[i]); Is("mod group " + name, G.Group(name, false), G.kUnread);
      Is("goes " + name, G.BodyMayGo(name, true), Array.IndexOf(Goes, name) >= 0); Is("mod class holds " + name, G.BodyMayGo(name, false), false);
    }
    Is("rows", n, 14 + 17 + 11 + 26 + 20 + 2);
    int listed = 0;
    foreach (FieldInfo f in typeof(G).GetFields(BindingFlags.NonPublic | BindingFlags.Static)) if (f.FieldType == typeof(string[]) && f.Name != "sFreeRead") listed += ((string[])f.GetValue(null)).Length;
    Is("no row the test lacks", listed, n);
    Is("no row", G.Group("SomeModSituation", true), G.kUnread); Is("no row holds", G.BodyMayGo("SomeModSituation", true), false);
    Is("borrowed horse holds", G.BodyMayGo("BorrowHorseSituation", true), false);
    Is("guest goes", G.VisitMayGo(true, false), true); Is("host waits for the guest", G.VisitMayGo(false, false), false); Is("host after the guest", G.VisitMayGo(false, true), true);
    Is("follower goes", G.GoHereMayGo(false, false, true, true), true);
    Is("owner waits for followers", G.GoHereMayGo(false, true, true, true), false); Is("owner after followers", G.GoHereMayGo(false, true, true, false), true);
    Is("leader waits for followers", G.GoHereMayGo(true, false, false, true), false); Is("leader waits for owner", G.GoHereMayGo(true, false, true, false), false);
    Is("leader last", G.GoHereMayGo(true, false, false, false), true); Is("leader who owns waits", G.GoHereMayGo(true, true, false, true), false);
    Is("bed woohoo", G.IsWooHoo("Sims3.Gameplay.Objects.Beds.WooHoo"), true); Is("try for baby", G.IsWooHoo("Sims3.Gameplay.Objects.Beds.TryForBaby"), true);
    Is("shower woohoo", G.IsWooHoo("Sims3.Gameplay.Objects.Plumbing.Shower+WooHoo"), true); Is("sleep", G.IsWooHoo("Sims3.Gameplay.Objects.Beds.BedSleep"), false);
    Is("no interaction type", G.IsWooHoo(null), false);
    Is("waits", G.WooHooWaitOver(5f, 5f + G.kWooHooWaitHours - 0.1f), false); Is("wait over", G.WooHooWaitOver(5f, 5f + G.kWooHooWaitHours), true);
    Is("stays over", G.WooHooWaitOver(float.NegativeInfinity, 5f), true);
    Is("walk reused in one tick", G.WalkReuse(true, 0), true); Is("next tick walks", G.WalkReuse(false, 0), false);
    Is("old walk in a paused game", G.WalkReuse(true, G.kWalkReuseUs), false); Is("clock reset walks", G.WalkReuse(true, -1), false);
    Is("reason", G.HoldWhy("SomeModSituation"), "situation:SomeModSituation"); Is("reason without a name", G.HoldWhy(null), "situation:?");
  }
  // a child state is another event of the chain: the root's walk passes it (kPass), its own walk finds the household Sim
  static void Child() {
    Sit child = new Sit(new FakeSim(true)); Sit root = new Sit(child);
    S.Ask ask = delegate (object o) { return o == child ? S.kPass : Ask(o); };
    Is("root alone", S.Named(root, ask), null); Is("child with a household Sim", S.Named(child, ask), "mOne.household");
    Is("another event holds", S.Named(root, delegate (object o) { return o == child ? S.kHold : Ask(o); }), "mOne.household");
  }
  static int Main() { Scope(); Table(); Child(); Numbers(); Npc(); return bad == 0 ? 0 : 1; } }

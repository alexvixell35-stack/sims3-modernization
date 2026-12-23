using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // groupexit_check: a measurement, no fix. Free NPCs begin a group activity by EA's own orders, it is broken one way, and up to
    // 60 Sim minutes later everybody who was in it is looked at. A line "groupexit <activity> <break>: OK|STUCK|setup: ..." per case.
    // STUCK is a lead to read EA's code for, not proof of a bug. Roles instead of names: A = host, leader or first player.
    // {op: start, activity, brk} starts a task and answers at once; {op: status} says done; {op: read} gives the line; {op: undo} stops and tidies up.
    public static partial class Handlers
    {
        static void RegisterForceGroupExit() { Dispatcher.Register("groupexit_check", FgexCheck); }

        const BindingFlags kFgexAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float kFgexSetupMin = 60f, kFgexWatchMin = 60f, kFgexLookMin = 5f, kFgexOrderMin = 10f;  // Sim minutes; 60 and 10 are the task's, the others our own
        const int kFgexCaseMs = 270000;  // real time of one case without its tidying up
        static readonly string[] kFgexActs = { "group", "date", "foosball", "pool", "hottub", "dance", "firepit", "jam", "waterfight", "party", "chat" };
        static readonly string[] kFgexBreaks = { "cancel", "reset", "leave", "remove", "leader" };

        // One case; everything it changes is in here, so tidying up needs nothing else.
        class FgexRun
        {
            public string Act, Brk, Line, Stage = "setup";
            public bool Stop, Done, Tidy;
            public int Start = System.Environment.TickCount, Need = 1;  // Need: with fewer Sims the activity cannot go on
            public Lot Place;
            public Sim Left;     // the Sim the break was done to
            public readonly List<Sim> Sims = new List<Sim>();
            public readonly List<Vector3> From = new List<Vector3>();
            public readonly List<GameObject> Things = new List<GameObject>();
            public readonly List<bool> Held = new List<bool>();  // autonomy is off, for the setup only
            public readonly List<Dictionary<CommodityKind, bool>> Froze = new List<Dictionary<CommodityKind, bool>>();
            public readonly List<Sim.WalkStyle> Walk = new List<Sim.WalkStyle>();
            public InteractionInstance[] Then;  // what each did when it was broken
            public GameObject[] Hand;
            public Situation Sit;
        }
        class FgexSetup : Exception { public FgexSetup(string m) : base(m) { } }
        static FgexRun sFgexNow;
        static readonly List<ulong> sFgexUsed = new List<ulong>();

        static object FgexCheck(Args a)
        {
            RequireLive();
            string op = a.Str("op", "status");
            Dictionary<string, object> r = Util.Obj();
            if (op == "start")
            {
                string act = a.Str("activity", ""), brk = a.Str("brk", "");
                if (Array.IndexOf(kFgexActs, act) < 0 || Array.IndexOf(kFgexBreaks, brk) < 0) throw new McpException("groupexit_check: activity " + string.Join("|", kFgexActs) + ", brk " + string.Join("|", kFgexBreaks));
                FgexStop();
                FgexRun run = new FgexRun();
                run.Act = act; run.Brk = brk;
                sFgexNow = run;
                Simulator.AddObject(new OneShotFunctionTask(delegate { FgexTask(run); }));
                r["started"] = act + " " + brk;
                return r;
            }
            if (op == "undo") { r["undone"] = sFgexNow != null; FgexStop(); sFgexNow = null; return r; }
            FgexRun now = sFgexNow;
            if (now == null) throw new McpException("groupexit_check: no case started");
            r["done"] = now.Done;
            r["stage"] = now.Act + " " + now.Brk + ": " + now.Stage;
            if (op == "read") r["line"] = "groupexit " + now.Act + " " + now.Brk + ": " + (now.Done ? now.Line : "setup: not finished, stopped at " + now.Stage);
            else if (op != "status") throw new McpException("groupexit_check: op start|status|read|undo");
            return r;
        }

        static void FgexStop()
        {
            FgexRun old = sFgexNow;
            if (old == null) return;
            old.Stop = true;
            FgexTidy(old);
        }

        static void FgexTask(FgexRun r)
        {
            try { r.Line = FgexCase(r); }
            catch (FgexSetup e) { r.Line = "setup: " + e.Message + " (no verdict)"; }
            catch (Exception e) { r.Line = "setup: error during " + r.Stage + ": " + e.GetType().Name + " " + e.Message + " (no verdict)"; }
            r.Stage = "tidying up";
            FgexTidy(r);
            r.Done = true;
        }

        static string FgexCase(FgexRun r)
        {
            FgexBegin(r);
            r.Stage = "waiting for the activity";
            DateAndTime t0 = SimClock.CurrentTime();
            while (!FgexRuns(r))
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, t0) > kFgexSetupMin) throw new FgexSetup("the activity did not begin; " + FgexAll(r));
                FgexPause(r);
            }
            FgexBreak(r);
            r.Stage = "watching";
            t0 = SimClock.CurrentTime();
            List<string> last = null, now = null;
            float next = kFgexLookMin, past = 0f;
            while (past < kFgexWatchMin)
            {
                FgexPause(r);
                past = SimClock.ElapsedTime(TimeUnit.Minutes, t0);
                if (past < next) continue;
                next = past + kFgexLookMin;
                last = now;
                now = FgexLook(r);
                if (past >= 15f && last != null && last.Count == 0 && now.Count == 0) break;  // twice clean: nothing left to wait for
            }
            List<string> bad = new List<string>();
            if (now != null && last != null) foreach (string s in now) if (last.Contains(s)) bad.Add(s);  // only what lasts from one look to the next
            string state = FgexAll(r);
            r.Stage = "a new order for each";
            FgexOrders(r, bad);
            return (bad.Count == 0 ? "OK" : "STUCK: " + string.Join("; ", bad.ToArray())) + " | after " + (int)past + " Sim minutes: " + state + (bad.Count == 0 ? "" : " (a lead, not proof)");
        }

        // One short wait; ends the case when it was stopped or took too long in real time.
        static void FgexPause(FgexRun r)
        {
            Simulator.Sleep(10u);
            if (r.Stop) throw new FgexSetup("stopped during " + r.Stage);
            if (System.Environment.TickCount - r.Start > kFgexCaseMs) throw new FgexSetup("the time limit of the case came during " + r.Stage + "; " + FgexAll(r));
        }

        static bool FgexOk(Sim s) { return s != null && !s.HasBeenDestroyed && s.SimDescription != null; }

        static string FgexName(object o)
        {
            if (o == null) return "none";
            Type t = o.GetType();
            return t.DeclaringType == null ? t.Name : t.DeclaringType.Name + "." + t.Name;
        }

        static string FgexRole(FgexRun r, Sim s) { int i = r.Sims.IndexOf(s); return i < 0 ? "another Sim" : ((char)('A' + i)) + (s == r.Left ? " (the one who broke it)" : ""); }

        static string FgexAll(FgexRun r)
        {
            string t = "";
            foreach (Sim s in r.Sims)
                t += (t.Length == 0 ? "" : ", ") + FgexRole(r, s) + " " + (!FgexOk(s) ? "gone" : "order " + FgexName(s.CurrentInteraction) + " posture " + FgexName(s.Posture) + (r.Place != null && s.LotCurrent != r.Place ? " off the lot" : ""));
            return t;
        }

        static bool FgexFree(Sim s, bool homeless)
        {
            return FgexOk(s) && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsVampire && !s.SimDescription.IsGhost
                && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsFrankenstein && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null
                && s.Household != null && !s.Household.IsServiceNpcHousehold && (homeless || s.LotHome != null) && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Parent == null && !(s.CurrentInteraction is Sims3.Gameplay.Careers.ICountsAsWorking)
                && s.GetSituationOfType<GroupingSituation>() == null && !Party.IsInvolvedInAnyTypeOfParty(s) && !s.HasTrait(TraitNames.Hydrophobic) && !s.HasTrait(TraitNames.Loner);
        }

        // Free NPCs of different households with a home, those not used by an earlier case first.
        static void FgexPick(FgexRun r, int n)
        {
            for (int turn = 0; turn < 2 && r.Sims.Count < n; turn++)
            {
                if (turn == 1) sFgexUsed.Clear();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (r.Sims.Count >= n) break;
                    if (!FgexFree(s, false) || sFgexUsed.Contains(s.SimDescription.SimDescriptionId)) continue;
                    bool same = false;
                    foreach (Sim o in r.Sims) if (o.Household == s.Household) same = true;
                    if (same) continue;
                    r.Sims.Add(s);
                    r.From.Add(s.Position);
                    r.Held.Add(true);
                    s.Autonomy.IncrementAutonomyDisabled();
                    sFgexUsed.Add(s.SimDescription.SimDescriptionId);
                }
            }
            if (r.Sims.Count < n) throw new FgexSetup("only " + r.Sims.Count + " of " + n + " free NPCs with a home in town");
        }

        static void FgexPut(GameObject g, Vector3 near)
        {
            World.FindGoodLocationParams at = new World.FindGoodLocationParams(near);
            if (!GlobalFunctions.PlaceAtGoodLocation(g, at, false)) throw new FgexSetup("no room for " + FgexName(g));
        }

        // A real one from the catalogue (it needs its slots), on the lot of the case.
        static T FgexBuy<T>(FgexRun r, Vector3 near, params string[] hints) where T : GameObject
        {
            foreach (string hint in hints)
                foreach (BuildBuyProduct p in Catalog())
                {
                    if (((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant().Replace(" ", "").IndexOf(hint) < 0) continue;
                    GameObject o = null;
                    try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                    if (o == null) continue;
                    if (!(o is T)) { o.Destroy(); continue; }
                    r.Things.Add(o);
                    FgexPut(o, near);
                    return (T)o;
                }
            throw new FgexSetup("no " + typeof(T).Name + " in the catalogue (pack missing?)");
        }

        // The emptiest park, big ones first; it is brought into view, so it is loaded in full.
        static Lot FgexLot()
        {
            Lot best = null;
            float most = 0f;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || World.LotIsEmpty(l.LotId)) continue;
                CommercialLotSubType k = l.CommercialLotSubType;
                if (k != CommercialLotSubType.kBigPark && k != CommercialLotSubType.kSmallPark && k != CommercialLotSubType.kBeach && k != CommercialLotSubType.kPool) continue;
                float room = (k == CommercialLotSubType.kBigPark ? 20000f : k == CommercialLotSubType.kSmallPark ? 10000f : 0f) - l.GetObjects<GameObject>().Length;
                if (best == null || room > most) { best = l; most = room; }
            }
            if (best == null) throw new FgexSetup("no park in this town");
            return best;
        }

        static InteractionDefinition FgexDef(Type t, params string[] path)
        {
            for (Type b = t; b != null; b = b.BaseType)
            {
                Type n = b.GetNestedType(path[0], kFgexAll);
                FieldInfo f = n == null ? null : n.GetField(path.Length > 1 ? path[1] : "Singleton", kFgexAll);
                if (f != null) return (InteractionDefinition)f.GetValue(null);
            }
            throw new FgexSetup(t.Name + "." + path[0] + " has no definition");
        }

        static InteractionInstance FgexGive(FgexRun r, Sim s, InteractionDefinition d, IGameObject target)
        {
            InteractionInstance i = d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new FgexSetup(FgexRole(r, s) + " did not take the order " + FgexName(i));
            return i;
        }

        static void FgexLike(Sim a, Sim b)
        {
            Relationship rel = Relationship.Get(a, b, true);
            if (rel.LTR.Liking < 60f) rel.LTR.UpdateLiking(60f - rel.LTR.Liking);
            rel.STC.Update(a, b, CommodityTypes.Friendly, 60f);
        }

        static void FgexBegin(FgexRun r)
        {
            bool party = r.Act == "party", two = r.Act == "date" || r.Act == "dance" || r.Act == "chat" || r.Act == "jam";
            if (r.Brk == "remove" && (r.Act == "group" || r.Act == "date" || r.Act == "party" || r.Act == "chat" || r.Act == "waterfight")) throw new FgexSetup("this activity has no object that can be sold");
            FgexPick(r, two ? 2 : 3);
            r.Place = party ? r.Sims[0].LotHome : FgexLot();
            Sims3.Gameplay.Core.Camera.FocusOnLot(r.Place.LotId, 0f);
            r.Place.EnsureLotObjects();
            FgexPause(r);
            Vector3 mid = party ? r.Place.EntryPoint() : r.Place.GetCenterPosition();
            foreach (Sim s in r.Sims)
            {
                s.InteractionQueue.CancelAllInteractions();
                s.SetObjectToReset();
            }
            for (int k = 0; k < 5; k++) FgexPause(r);
            foreach (Sim s in r.Sims)
            {
                if (!FgexOk(s)) throw new FgexSetup("a test Sim was removed while he was made ready");
                FgexPut(s, mid);
                s.Motives.MaxEverything();
                Dictionary<CommodityKind, bool> f = new Dictionary<CommodityKind, bool>();
                foreach (Motive m in s.Motives.AllMotives) if (!m.HasDecay) f[m.Commodity] = true;
                r.Froze.Add(f);
                r.Walk.Add(s.SimWalkStyle);
                if (party) s.GreetSimOnLot(r.Place);
            }
            for (int i = 0; i < r.Sims.Count; i++) for (int k = i + 1; k < r.Sims.Count; k++) FgexLike(r.Sims[i], r.Sims[k]);
            FgexPause(r);
            Sim a = r.Sims[0], b = r.Sims[1];
            switch (r.Act)
            {
                case "group":
                case "date":
                    r.Need = 2;
                    GroupingSituation g = GroupingSituation.StartGroupingSituation(a, b, r.Act == "date");
                    if (g == null) throw new FgexSetup("EA refuses the group");
                    if (r.Sims.Count > 2) GroupingSituation.StartGroupingSituation(a, r.Sims[2], false);
                    r.Sit = g;
                    break;
                case "foosball":
                    FoosballTable foos = FgexBuy<FoosballTable>(r, mid, "foosball");
                    foreach (Sim s in r.Sims) FgexGive(r, s, FoosballTable.PlayFoosballInteraction.Singleton, foos);
                    break;
                case "pool":
                    PoolTable pool = FgexBuy<PoolTable>(r, mid, "pooltable", "billiard", "pool");
                    foreach (Sim s in r.Sims) FgexGive(r, s, FgexDef(typeof(PoolTable), "PlayPool"), pool);
                    break;
                case "hottub":
                    HotTubBase tub = FgexBuy<HotTubBase>(r, mid, "hottub");
                    foreach (Sim s in r.Sims) FgexGive(r, s, HotTubBase.GetIn.Singleton, tub);
                    break;
                case "dance":
                    r.Need = 2;
                    Stereo music = FgexBuy<Stereo>(r, mid, "stereo");
                    music.TurnOn();
                    FgexGive(r, a, new Stereo.DanceTogetherA.Definition("", new string[0], Stereo.DanceTogetherA.DanceType.Dance, music), b);
                    break;
                case "firepit":
                    FirePit pit = FgexBuy<FirePit>(r, mid, "firepit");
                    foreach (Sim s in r.Sims) FgexGive(r, s, FgexDef(typeof(FirePit), "CreateChairAndSit"), pit);
                    FgexGive(r, a, FirePit.LightFirePit.Singleton, pit);
                    break;
                case "jam":
                    Drums drums = FgexBuy<Drums>(r, mid, "drum");
                    BassGuitar bass = FgexBuy<BassGuitar>(r, drums.Position, "bass");
                    FgexGive(r, a, FgexDef(typeof(Drums), "Jam"), drums);
                    FgexGive(r, b, FgexDef(typeof(BassGuitar), "Jam"), bass);
                    break;
                case "waterfight":
                    r.Need = 2;
                    SnowWaterFight fight = SnowWaterFight.CreateAndPlaceFightArea(mid, SnowWaterFight.BallFightType.Waterballoon);
                    if (fight == null) throw new FgexSetup("no room for the balloon fight (or pack missing)");
                    r.Things.Add(fight);
                    foreach (Sim s in r.Sims) FgexGive(r, s, SnowWaterFight.SnowWaterFightWait.JoinSingleton, fight);
                    break;
                case "party":
                    r.Need = 2;
                    List<SimDescription> asked = new List<SimDescription>();
                    for (int i = 1; i < r.Sims.Count; i++) asked.Add(r.Sims[i].SimDescription);
                    HouseParty p = new HouseParty(r.Place, a, asked, OutfitCategories.Everyday, SimClock.CurrentTime(), false);
                    r.Sit = p;
                    for (int i = 1; i < r.Sims.Count; i++) if (!p.Guests.Contains(r.Sims[i])) p.Guests.Add(r.Sims[i]);
                    p.SetState(new HouseParty.Start(p));  // begins it at once when it knows of a guest who is there
                    if (!(p.Child is HouseParty.Happening)) p.SetState(new HouseParty.Happening(p));
                    break;
                case "chat":
                    r.Need = 2;
                    FgexGive(r, a, new SocialInteractionA.Definition("Chat", new string[0], null, false), b);
                    break;
            }
        }

        static bool FgexLinked(Sim a, Sim b)
        {
            InteractionInstance i = a.CurrentInteraction, k = b.CurrentInteraction;
            return i != null && k != null && (i.LinkedInteractionInstance == k || k.LinkedInteractionInstance == i);
        }

        // Is this Sim in the activity right now?
        static bool FgexIn(FgexRun r, Sim s)
        {
            if (!FgexOk(s)) return false;
            InteractionInstance i = s.CurrentInteraction;
            GameObject o = r.Things.Count > 0 ? r.Things[0] : null, box = s.Posture == null ? null : s.Posture.Container as GameObject;
            switch (r.Act)
            {
                case "group": case "date": { GroupingSituation g = r.Sit as GroupingSituation; return g != null && s.GetSituationOfType<GroupingSituation>() == g; }
                case "party": { HouseParty p = r.Sit as HouseParty; return p != null && (p.Host == s || p.Guests.Contains(s)) && s.LotCurrent == r.Place; }
                case "foosball": return i is FoosballTable.PlayFoosballInteraction && Array.IndexOf(((FoosballTable)o).Players, s) >= 0;
                case "pool": return FgexHas(o, "mPlayers", s);
                case "hottub": return s.Posture is HotTubPosture && box == o;
                case "firepit": return box != null && box.Parent == o;
                case "jam": return i != null && i.GetType().Name.StartsWith("Jam") && i.Target is BandInstrument && ((BandInstrument)i.Target).JamController != null && ((BandInstrument)i.Target).JamController.NumJammers > 1;
                case "waterfight": return i != null && i.Target == o && FgexHas(o, "PlayerSlots", s);
                default: return FgexLinked(r.Sims[0], r.Sims[1]);
            }
        }

        static bool FgexRuns(FgexRun r)
        {
            foreach (Sim s in r.Sims) if (!FgexIn(r, s)) return false;
            if (r.Act == "dance" || r.Act == "chat") return r.Sims[0].SynchronizationLevel >= Sim.SyncLevel.Routed && r.Sims[1].SynchronizationLevel >= Sim.SyncLevel.Routed;  // no longer on the way to each other
            HouseParty p = r.Sit as HouseParty;
            return p == null || p.Child is HouseParty.Happening;
        }

        static object FgexField(object o, string name)
        {
            for (Type t = o == null ? null : o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, kFgexAll | BindingFlags.DeclaredOnly);
                if (f != null) return f.GetValue(o);
            }
            return null;
        }

        static bool FgexHas(object o, string field, Sim s)
        {
            IEnumerable l = FgexField(o, field) as IEnumerable;
            if (l != null) foreach (object x in l) if (x == s) return true;
            return false;
        }

        static void FgexBreak(FgexRun r)
        {
            r.Stage = "breaking it";
            int n = r.Sims.Count;
            r.Then = new InteractionInstance[n];
            r.Hand = new GameObject[n];
            for (int i = 0; i < n; i++)
            {
                r.Then[i] = r.Sims[i].CurrentInteraction;
                r.Hand[i] = r.Sims[i].GetObjectInRightHand() as GameObject;
                FgexLoose(r, i);
            }
            bool date = r.Brk == "cancel" && r.Act == "date";  // a group of two ends by its leader's menu only
            Sim one = r.Sims[r.Brk == "leader" || date ? 0 : 1];
            if (r.Brk != "remove") r.Left = one;
            switch (r.Brk)
            {
                case "cancel":
                    if (r.Act == "group" || r.Act == "date") { if (!one.InteractionQueue.Add((date ? GroupingSituation.DisbandGroup.Singleton : GroupingSituation.QuitGroup.Singleton).CreateInstance(one, one, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new FgexSetup("Leave Group was not taken"); }
                    else if (one.CurrentInteraction != null) one.InteractionQueue.CancelInteraction(one.CurrentInteraction.Id, ExitReason.UserCanceled);
                    else if (one.Posture == null || one.Posture.Container == one) throw new FgexSetup("he has no order to cancel");
                    if (one.Posture != null && r.Things.Count > 0 && one.Posture.Container != one) one.Posture.CancelPosture(one);  // the player's click on the posture
                    break;
                case "reset": one.SetObjectToReset(); break;
                case "remove":
                    GameObject o = r.Things[r.Act == "jam" ? 1 : 0];
                    if (!o.CanBeSold()) throw new FgexSetup("EA does not let " + FgexName(o) + " be sold");
                    int funds = Household.ActiveHousehold == null ? 0 : Household.ActiveHousehold.FamilyFunds;
                    o.SellBase();  // pays, and takes it away by a task of its own
                    if (Household.ActiveHousehold != null) Household.ActiveHousehold.ModifyFamilyFunds(funds - Household.ActiveHousehold.FamilyFunds);
                    break;
                default:
                    HouseParty p = r.Sit as HouseParty;
                    if (p != null && one != p.Host) p.MakeGuestGoHome(one);
                    else if (one.LotHome == r.Place) FgexSend(r, one);
                    else if (!Sim.MakeSimGoHome(one, false, new InteractionPriority(InteractionPriorityLevel.High))) throw new FgexSetup("the go-home order was not taken");
                    break;
            }
        }

        // The host lives here: he goes to a community lot instead.
        static void FgexSend(FgexRun r, Sim s)
        {
            InteractionInstance i = GoToCommunityLot.Singleton.CreateInstance(FgexLot(), s, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new FgexSetup("the host did not take the order to go out");
        }

        static void FgexLoose(FgexRun r, int i)
        {
            if (!r.Held[i]) return;
            r.Held[i] = false;
            if (FgexOk(r.Sims[i]) && r.Sims[i].Autonomy != null) r.Sims[i].Autonomy.DecrementAutonomyDisabled();
        }

        static List<string> FgexLook(FgexRun r)
        {
            List<string> bad = new List<string>();
            int still = 0;
            foreach (Sim s in r.Sims) if (FgexIn(r, s)) still++;
            bool away = r.Brk == "leave" || r.Brk == "leader";
            for (int i = 0; i < r.Sims.Count; i++)
            {
                Sim s = r.Sims[i];
                if (!FgexOk(s)) continue;
                string who = FgexRole(r, s) + " ";
                InteractionInstance cur = s.CurrentInteraction;
                bool same = cur != null && cur == r.Then[i];
                if (away && s == r.Left && s.LotCurrent == r.Place && s.InWorld) bad.Add(who + "has not left the lot, order " + FgexName(cur));
                if (same && !away && s == r.Left) bad.Add(who + "still runs the " + (r.Brk == "cancel" ? "canceled" : "reset") + " order " + FgexName(cur));
                else if (same && r.Need > 1 && still < r.Need && r.Sit == null) bad.Add(who + "still in the order " + FgexName(cur) + " without enough partners");
                GameObject aim = cur == null ? null : cur.Target as GameObject;
                if (aim != null && aim.HasBeenDestroyed) bad.Add(who + "still in the order " + FgexName(cur) + " on an object that is gone");
                Sim other = cur == null ? null : cur.GetSyncTarget();
                if (other != null && other != s && (!FgexOk(other) || (!FgexLinked(s, other) && other.SynchronizationTarget != s)))
                    bad.Add(who + "in " + FgexName(cur) + " waits for a partner who " + (FgexOk(other) ? "does " + FgexName(other.CurrentInteraction) : "is gone"));
                GameObject box = s.Posture == null ? null : s.Posture.Container as GameObject;
                if (box != null && box != s && !(box is Sim) && !(box is Lot))
                {
                    if (box.HasBeenDestroyed) bad.Add(who + "in posture " + FgexName(s.Posture) + " of an object that is gone");
                    else if (!box.IsActorUsingMe(s)) bad.Add(who + "in posture " + FgexName(s.Posture) + " of " + FgexName(box) + " that does not have him in its use list");
                }
                if (!FgexIn(r, s) && !same)
                {
                    string cold = "";
                    foreach (Motive m in s.Motives.AllMotives) if (!m.HasDecay && !r.Froze[i].ContainsKey(m.Commodity)) cold += (cold.Length == 0 ? "" : ",") + m.Commodity;
                    if (cold.Length > 0) bad.Add(who + "has frozen motives " + cold + " in order " + FgexName(cur));
                    GameObject hand = s.GetObjectInRightHand() as GameObject;
                    if (hand != null && hand == r.Hand[i]) bad.Add(who + "still carries " + FgexName(hand));
                    Sim.WalkStyle w = s.SimWalkStyle;
                    if (w != r.Walk[i] && w != Sim.WalkStyle.Walk && w != Sim.WalkStyle.AutoSelect && cur == null) bad.Add(who + "keeps the walk style " + w + " without an order");
                }
                GroupingSituation g = s.GetSituationOfType<GroupingSituation>();
                if (g != null)
                {
                    int n = 0;
                    bool lead = false;
                    foreach (Sim x in g.Participants) { n++; if (x == g.Leader) lead = true; }
                    if (n < 2) bad.Add(who + "still in a GroupingSituation of " + n);
                    else if (!lead) bad.Add(who + "still in a GroupingSituation whose leader is not in it");
                }
            }
            HouseParty p = r.Sit as HouseParty;
            if (p != null && Situation.sAllSituations.Contains(p))
            {
                if (!FgexOk(p.Host) || p.Host.LotCurrent != r.Place) { if (p.Guests.Count > 0) bad.Add(p.Guests.Count + " guests still in a HouseParty (" + FgexName(p.Child) + ") whose host is away"); }
                else if (p.Guests.Count == 0) bad.Add("A (host) still in a HouseParty (" + FgexName(p.Child) + ") without a guest");
            }
            foreach (GameObject o in r.Things) if (o != null && !o.HasBeenDestroyed) FgexPlaces(r, o, bad);
            return bad;
        }

        static bool FgexAt(Sim s, GameObject o)
        {
            GameObject box = s.Posture == null ? null : s.Posture.Container as GameObject;
            if (box != null && (box == o || box.Parent == o)) return true;
            InteractionInstance i = s.CurrentInteraction;
            return i != null && i.Target == o;
        }

        // Use list and player places held by a Sim who is not at the object any more.
        static void FgexPlaces(FgexRun r, GameObject o, List<string> bad)
        {
            foreach (Sim u in new List<Sim>(o.ActorsUsingMe))
                if (!FgexOk(u)) bad.Add("use list of " + FgexName(o) + " holds a Sim who is gone");
                else if (!FgexAt(u, o) && !(r.Act == "dance" && FgexIn(r, u))) bad.Add("use list of " + FgexName(o) + " still holds " + FgexRole(r, u) + ", who does " + FgexName(u.CurrentInteraction));
            foreach (string field in new string[] { "Players", "mPlayers", "PlayerSlots", "LockedPlayers" })
            {
                IEnumerable l = FgexField(o, field) as IEnumerable;
                if (l == null) continue;
                foreach (object x in l)
                {
                    Sim u = x as Sim;
                    if (u != null && (!FgexOk(u) || !FgexAt(u, o))) bad.Add("player place (" + field + ") of " + FgexName(o) + " still held by " + (FgexOk(u) ? FgexRole(r, u) + ", who does " + FgexName(u.CurrentInteraction) : "a Sim who is gone"));
                }
            }
            FoosballTable foos = o as FoosballTable;
            if (foos == null || foos.NumSimsRoutingToTable <= 0) return;
            foreach (Sim s in r.Sims) if (FgexOk(s) && s.CurrentInteraction is FoosballTable.PlayFoosballInteraction && !FgexIn(r, s)) return;
            bad.Add("FoosballTable counts " + foos.NumSimsRoutingToTable + " Sims on their way, and there is none");
        }

        // Each one's orders are canceled, as a player does it, and he is told to walk a few steps.
        static void FgexOrders(FgexRun r, List<string> bad)
        {
            int n = r.Sims.Count;
            InteractionInstance[] go = new InteractionInstance[n];
            string[] was = new string[n];
            for (int i = 0; i < n; i++)
            {
                Sim s = r.Sims[i];
                if (!FgexOk(s) || !s.InWorld || (s == r.Left && (r.Brk == "leave" || r.Brk == "leader")) || s.LotCurrent != r.Place) continue;
                was[i] = "order " + FgexName(s.CurrentInteraction) + " posture " + FgexName(s.Posture);
                s.InteractionQueue.CancelAllInteractions();
                Vector3 at = s.Position + s.ForwardVector * 4f, to = s.ForwardVector;
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) at = s.Position;
                InteractionInstance ii = Terrain.GoHere.GetSingleton(s, at).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                Terrain.GoHere gh = ii as Terrain.GoHere;
                if (gh != null) gh.SetDestination(at, false);
                SetClickHit(ii, at);
                if (s.InteractionQueue.Add(ii)) go[i] = ii;
                else bad.Add(FgexRole(r, s) + " does not take the order to go here (" + was[i] + ")");
            }
            DateAndTime t0 = SimClock.CurrentTime();
            for (;;)
            {
                bool open = false;
                for (int i = 0; i < n; i++)
                {
                    if (go[i] == null) continue;
                    Sim s = r.Sims[i];
                    if (!FgexOk(s) || s.CurrentInteraction == go[i] || !s.InteractionQueue.HasInteraction(go[i])) go[i] = null;  // runs, or has run
                    else open = true;
                }
                if (!open) return;
                if (SimClock.ElapsedTime(TimeUnit.Minutes, t0) > kFgexOrderMin) break;
                FgexPause(r);
            }
            for (int i = 0; i < n; i++)
                if (go[i] != null) bad.Add(FgexRole(r, r.Sims[i]) + " did not begin to go here within " + (int)kFgexOrderMin + " Sim minutes: before " + was[i] + ", now order " + FgexName(r.Sims[i].CurrentInteraction) + " posture " + FgexName(r.Sims[i].Posture));
        }

        // Each step on its own: one that throws must not keep the next from being done.
        static void FgexTidy(FgexRun r)
        {
            if (r.Tidy) return;
            r.Tidy = true;
            try { if (r.Sit != null && Situation.sAllSituations.Contains(r.Sit)) r.Sit.Exit(); } catch (Exception) { }
            for (int i = 0; i < r.Sims.Count; i++)
            {
                Sim s = r.Sims[i];
                try { FgexLoose(r, i); } catch (Exception) { }
                if (!FgexOk(s)) continue;
                try { GroupingSituation.RemoveSimFromGroupSituation(s); } catch (Exception) { }
                try { s.InteractionQueue.CancelAllInteractions(); s.SetObjectToReset(); } catch (Exception) { }
            }
            foreach (GameObject o in r.Things) try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); } catch (Exception) { }
            r.Things.Clear();
            for (int i = 0; i < r.Sims.Count; i++)
                try { if (FgexOk(r.Sims[i])) { r.Sims[i].SetPosition(r.From[i]); Sim.MakeSimGoHome(r.Sims[i], false); } } catch (Exception) { }
        }
    }
}

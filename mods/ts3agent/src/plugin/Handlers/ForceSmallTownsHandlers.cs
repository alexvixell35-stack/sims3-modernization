using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Rewards;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12140 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The town keeps its city hall and school; only the lookup answers "none" for the length of the test call.
    public static partial class Handlers
    {
        static void RegisterForceSmallTowns()
        {
            Dispatcher.Register("nocityhallreward_force", delegate (Args a) { return FotRun(a, 0); });
            Dispatcher.Register("noschoolgraduate_force", delegate (Args a) { return FotRun(a, 1); });
        }

        static readonly string[] kFotSwitch = { "nocityhallreward", "noschoolgraduate" };
        static readonly int[] kFotWould = { 109700, 109703 };
        const BindingFlags kFotAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFotBase;
        static bool sFotSet;
        delegate void FotSim(Sim a);
        delegate void FotVoid();
        delegate void FotDay(AgingState s, List<AgingState> l, ref bool silent, bool noSchools);
        static readonly List<GameObject> sFotMade = new List<GameObject>();
        static Sim sFotSim;
        static SimDescription sFotNpc;
        static Household sFotHouse;
        static bool sFotBug;
        static Sim sFotPlayed;
        static int sFotPlayedDays;
        static GraduationType sFotPlayedType;
        static readonly FieldInfo sFotGoing = typeof(School).GetField("sGraduatingSims", kFotAll);
        static string sFotWhat;

        static Delegate FotFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFotAll)); }  // bind-ok: EA's concrete method

        // What came into the inventory since; it is noted for the clean-up.
        static int FotNew(List<IGameObject> had)
        {
            int n = 0;
            foreach (IGameObject g in sFotSim.Inventory.FindAll<IGameObject>(false))
                if (!had.Contains(g)) { n++; had.Add(g); sFotMade.Add(g as GameObject); }
            return n;
        }

        // A reward like the shipped "Rescue 2 Sims" row, without its career points, so the test Sim keeps his job as it is.
        static RewardsManager.OccupationRewardInfo FotReward(int method)
        {
            RewardsManager.OccupationRewardInfo o = new RewardsManager.OccupationRewardInfo();
            if (!RewardsManager.TryParseReward("MedatorInstance,sculptureRewardHonorTrophy:EP2,1,style7", out o.mRewardInfo0)) throw new McpException("the reward was not read (Ambitions is not installed)");
            o.mGuid = 0x7E570000u + (uint)method;
            o.mCount = 1;
            o.mAwardNameKey = "AwardNameFirefighterTrophyHonor";
            o.mNotifyMessageKey = "AwardNotificationFirefighterTrophyHonor";
            o.mAwardMessageKey = "AwardPresentationFirefighterTrophyHonor";
            o.mDeliveryMethod = (RewardsManager.OccupationRewardInfo.DeliveryMethod)method;  // 1 pick-up, 2 ceremony
            return o;
        }

        static object FotRun(Args a, int part)
        {
            RequireLive();
            string sw = kFotSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FotUndo(); sFotSet = true; FotSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFotSet; FotUndo(); return r; }
            if (!sFotSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109705) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFotBase = (int[])c.Clone(); FotTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFotBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFotWould[part];
            int would = c[ws] - sFotBase[ws], fixd = c[ws + 1] - sFotBase[ws + 1], err = c[ws + 2] - sFotBase[ws + 2];
            bool bug;
            string detail = FotRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // A townsperson for the test, in a household of his own that nobody plays; the undo removes both. He is new, so his birthday
        // was today and he has no diploma: set before he comes into the world, because EA gives a Sim without that day a diploma there.
        static void FotTownsperson(School rec)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("the game made no Sim for the test townsperson");
            sFotNpc = d;
            d.FirstName = "Pupil"; d.LastName = "Testtown";
            d.UserDaysInCurrentAge = 0; d.GraduationType = GraduationType.None; d.AlmaMater = AlmaMater.None;
            sFotHouse = Household.Create();
            sFotHouse.SetName("Testtown");
            sFotHouse.Add(d);
            sFotSim = d.Instantiate(Household.ActiveHousehold.LotHome.EntryPoint());
            if (sFotSim == null) throw new McpException("the test townsperson did not appear");
            sFotSim.Autonomy.IncrementAutonomyDisabled();
            sFotSim.InteractionQueue.CancelAllInteractions();
            if (d.AgingState == null) AgingManager.Singleton.AddSimDescription(d);
            if (d.CareerManager != null) d.CareerManager.GraduatedSchool = rec;
            string bad = "";
            if (!d.YoungAdult) bad += ", age is " + d.Age;
            if (!d.IsHuman || d.IsGhost || d.IsAlien || d.IsRobot) bad += ", not a plain human";
            if (sFotSim.IsSelectable) bad += ", he is played";
            if (sFotSim.Inventory == null) bad += ", no inventory";
            if (d.AgingState == null) bad += ", no aging state";
            if (d.CareerManager == null) bad += ", no career manager";
            else if (d.CareerManager.GraduatedSchool != rec) bad += ", the school record was not kept";
            if (d.BoardingSchool != null) bad += ", has a boarding school record";
            if (d.UserDaysInCurrentAge != 0) bad += ", days since the birthday " + d.UserDaysInCurrentAge;
            if (d.GraduationType != GraduationType.None) bad += ", graduation is already " + d.GraduationType;
            if (d.AlmaMater != AlmaMater.None) bad += ", alma mater is already " + d.AlmaMater;
            if (bad != "") throw new McpException("the test townsperson does not fit: " + bad.Substring(2));
        }

        // The first played Sim who can stand for "marked by an earlier day change"; if there is none, what ruled each one out.
        static Sim FotPlayed()
        {
            string why = "";
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.IsSelectable || !s.IsHuman) continue;
                SimDescription d = s.SimDescription;
                string bad = !s.InWorld ? "not in the world" : !d.YoungAdultOrAbove ? "age " + d.Age : d.IsGhost ? "a ghost" : d.AgingState == null ? "no aging state"
                    : d.CareerManager == null ? "no career manager" : d.CareerManager.GraduatedSchool != null ? "has a school record of his own" : d.BoardingSchool != null ? "has a boarding school record" : null;
                if (bad == null) return s;
                why += "; " + bad;
            }
            throw new McpException("no played Sim fits: " + (why == "" ? "no played human at all" : why.Substring(2)));
        }

        static void FotSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFotSwitch[part];
            switch (sw)
            {
                case "nocityhallreward":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.Occupation != null && s.Inventory != null && (sFotSim == null || s.IsSelectable && !sFotSim.IsSelectable)) sFotSim = s;
                    if (sFotSim == null) throw new McpException("no Sim with a job in the world");
                    r["cityHalls"] = RabbitHole.GetRabbitHolesOfType(RabbitHoleType.CityHall).Count;
                    break;
                }
                case "noschoolgraduate":
                {
                    School rec = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.SimDescription != null && s.School != null) { rec = s.School; break; }
                    if (rec == null) throw new McpException("no pupil in the world to borrow a school record from");
                    if (!GameUtils.IsInstalled(ProductVersion.EP4)) throw new McpException("Generations is not installed: EA has no graduation then");
                    if (Household.ActiveHousehold == null || Household.ActiveHousehold.LotHome == null) throw new McpException("no active household with a home lot");
                    if (sFotGoing.GetValue(null) != null) throw new McpException("a real graduation is planned in this save");
                    Sim played = FotPlayed();
                    FotTownsperson(rec);
                    sFotPlayed = played;
                    // The played Sim was marked by an earlier day change: type NoSchool, record still there.
                    SimDescription p = sFotPlayed.SimDescription;
                    sFotPlayedDays = p.UserDaysInCurrentAge; sFotPlayedType = p.GraduationType;
                    p.GraduationType = GraduationType.NoSchool; p.CareerManager.GraduatedSchool = rec;
                    break;
                }
            }
        }

        static void FotTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFotSwitch[part];
            switch (sw)
            {
                case "nocityhallreward":
                {
                    Type info = typeof(RewardsManager.OccupationRewardInfo), help = info.GetNestedType("OccupationRewardInfoHelper", kFotAll);
                    RewardsManager.OccupationRewardInfo pick = FotReward(1), party = FotReward(2);
                    object h = Activator.CreateInstance(help, true);
                    help.GetField("Reward").SetValue(h, party); help.GetField("Sim").SetValue(h, sFotSim); help.GetField("Occupation").SetValue(h, sFotSim.Occupation); help.GetField("Guid").SetValue(h, party.mGuid);
                    List<IGameObject> had = sFotSim.Inventory.FindAll<IGameObject>(false);
                    int byPick, byParty;
                    FieldInfo kind = typeof(RabbitHole).GetField("mGuid", kFotAll);
                    List<RabbitHole> halls = RabbitHole.GetRabbitHolesOfType(RabbitHoleType.CityHall);
                    try
                    {
                        // EA's lookup compares this field: for the two calls below it finds no city hall.
                        foreach (RabbitHole x in halls) kind.SetValue(x, RabbitHoleType.None);
                        if (RabbitHole.GetRabbitHolesOfType(RabbitHoleType.CityHall).Count != 0) throw new McpException("the lookup still finds a city hall");
                        ((FotSim)FotFn(typeof(FotSim), pick, info, "Deliver"))(sFotSim);
                        byPick = FotNew(had);
                        ((FotVoid)FotFn(typeof(FotVoid), h, help, "StartCelebration"))();
                        byParty = FotNew(had);
                    }
                    finally { foreach (RabbitHole x in halls) kind.SetValue(x, RabbitHoleType.CityHall); }
                    if (RabbitHole.GetRabbitHolesOfType(RabbitHoleType.CityHall).Count != halls.Count) throw new McpException("a city hall was not put back");
                    sFotBug = byPick + byParty == 0;
                    sFotWhat = "no city hall for the lookup: trophies from a pick-up reward " + byPick + ", from a ceremony reward " + byParty;
                    if (!sFotBug && (byPick != 1 || byParty != 1)) throw new McpException("only one of the two came: " + sFotWhat);
                    break;
                }
                case "noschoolgraduate":
                {
                    SimDescription d = sFotSim.SimDescription;
                    List<IGameObject> had = sFotSim.Inventory.FindAll<IGameObject>(false);
                    bool silent = true;
                    // EA's day change for one Sim, told that the town has no school.
                    ((FotDay)FotFn(typeof(FotDay), AgingManager.Singleton, typeof(AgingManager), "CommonDayPassedUpdates"))(d.AgingState, null, ref silent, true);
                    int papers = FotNew(had);
                    sFotBug = d.GraduationType == GraduationType.NoSchool;
                    sFotWhat = "a Sim with a school record on the day after the birthday, no school in town: graduation " + d.GraduationType + ", diplomas " + papers;
                    if (!sFotBug && papers != 1) throw new McpException("graduated without a diploma: " + sFotWhat);
                    // The played Sim: the same day change, then EA's two callbacks of the graduation day, called now instead of at their hour.
                    SimDescription p = sFotPlayed.SimDescription;
                    ((FotDay)FotFn(typeof(FotDay), AgingManager.Singleton, typeof(AgingManager), "CommonDayPassedUpdates"))(p.AgingState, null, ref silent, true);
                    System.Collections.IDictionary going = sFotGoing.GetValue(null) as System.Collections.IDictionary;
                    bool planned = going != null && going.Contains(p);
                    InteractionInstance walk = null;
                    if (planned)
                    {
                        ((FotVoid)FotFn(typeof(FotVoid), null, typeof(School), "ShowGraduationMessageCallback"))();
                        ((FotVoid)FotFn(typeof(FotVoid), null, typeof(School), "StartGraduationCallback"))();
                        foreach (InteractionInstance i in sFotPlayed.InteractionQueue.InteractionList) if (i is School.GraduateInCityHall || i is School.GraduateInPlace) walk = i;
                        // The ceremony itself is not played: the list goes first, so EA's clean-up of the action has nothing left to do.
                        sFotGoing.SetValue(null, null);
                        if (walk != null) sFotPlayed.InteractionQueue.CancelInteraction(walk, false);
                    }
                    sFotWhat += "; a played Sim marked NoSchool earlier: graduation planned " + planned + ", sent to it " + (walk != null);
                    if (planned == sFotBug || planned && walk == null) throw new McpException("the played Sim went another way: " + sFotWhat);
                    break;
                }
            }
        }

        static string FotRead(int part, out bool bug)
        {
            bug = sFotBug;
            return sFotWhat;
        }

        static void FotUndo()
        {
            foreach (GameObject g in sFotMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFotMade.Clear();
            if (sFotNpc != null)
            {
                if (sFotNpc.CareerManager != null) sFotNpc.CareerManager.GraduatedSchool = null;  // the pupil's record, only borrowed
                if (sFotSim != null && !sFotSim.HasBeenDestroyed) { sFotSim.InteractionQueue.CancelAllInteractions(); sFotSim.Destroy(); }
                if (sFotNpc.Household != null) sFotNpc.Household.RemoveSimKeepHousehold(sFotNpc);
                sFotNpc.Dispose();
            }
            if (sFotHouse != null) sFotHouse.Destroy();
            if (sFotPlayed != null)
            {
                SimDescription p = sFotPlayed.SimDescription;
                p.UserDaysInCurrentAge = sFotPlayedDays; p.GraduationType = sFotPlayedType; p.CareerManager.GraduatedSchool = null;
                sFotGoing.SetValue(null, null);
            }
            sFotPlayed = null;
            sFotSim = null; sFotNpc = null; sFotHouse = null; sFotBug = false; sFotWhat = null;
            sFotSet = false; sFotBase = null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness check of MoveHome.cs (docs/12745). Each makes its own Sims and families ("make"), runs the game's own code ("force", "look") and takes everything away ("clean").
    // Stand-ins: a neighbour's house is the second home (the three places of the game never ask who owns it), test families stand in for the town's alien, mermaid and
    // Plumbot households for one step, and the move window is kept shut by the game's own "a video is being taken" mark. Nothing of that outlives its step.
    public static partial class Fixes
    {
        delegate string MhmStep(string what);

        static readonly List<SimDescription> sMhmMade = new List<SimDescription>();
        static readonly List<Household> sMhmHomes = new List<Household>();
        static readonly List<AlarmHandle> sMhmBells = new List<AlarmHandle>();
        static Relationship sMhmPair, sMhmCouple;
        static Lot sMhmLot;
        static string sMhmSaid = "", sMhmAsked = "", sMhmWindow = "";
        static bool sMhmBusy, sMhmWindowOld, sMhmWindowNew;

        // "make" and "force" run in a task of their own (a call through the harness may not wait). Ask the same step again until the answer is there.
        static object MhmCheck(string sw, string what, int slot, MhmStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sMhmBusy) return head + "running";
            if (what != "result" && what != "clean" && sMhmSaid.Length > 0 && sMhmAsked == key) return head + sMhmSaid;
            if (what == "make" || what == "force")
            {
                sMhmBusy = true;
                Simulator.AddObject(new LoopTask(delegate
                {
                    try { MhmRun(head, key, what, slot, step); }
                    finally { sMhmBusy = false; }
                }));
                return head + "running";
            }
            return MhmRun(head, key, what, slot, step);
        }

        static string MhmRun(string head, string key, string what, int slot, MhmStep step)
        {
            string line = head;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += MhmClean();
                else
                {
                    if (what == "make") MhmClean();
                    if (what == "force") for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    string r = step(what);
                    sMhmSaid = r; sMhmAsked = key;
                    line += r;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex)
            {
                string f = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ");
                if (what != "result" && what != "clean") { sMhmSaid = f; sMhmAsked = key; }
                line += f;
            }
            DiagLine(line);
            return line;
        }

        static string MhmVerdict(bool broken, bool good) { return " verdict: " + (good ? "FIXED" : broken ? "BROKEN" : "WRONG"); }

        static Household MhmHome()
        {
            Household h = Household.Create();
            h.Name = "Mhmhome";
            sMhmHomes.Add(h);
            return h;
        }

        static SimDescription MhmAdd(Household h, SimDescription d, string first)
        {
            if (first != null) { d.FirstName = first; d.LastName = "Mhmhome"; }
            h.Add(d);
            sMhmMade.Add(d);
            return d;
        }

        static SimDescription MhmPerson(Household h, string first)
        {
            SimDescription d = MhmAdd(h, Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), first);
            d.TraitManager.RemoveAllElements();
            return d;
        }

        static Sim MhmBorn(SimDescription d, Vector3 at)
        {
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static Sim MhmSim(int i) { return i < sMhmMade.Count ? sMhmMade[i].CreatedSim : null; }

        static string MhmClean()
        {
            string bad = "";
            int n = sMhmMade.Count + sMhmHomes.Count;
            foreach (AlarmHandle h in sMhmBells) AlarmManager.Global.RemoveAlarm(h);
            sMhmBells.Clear();
            foreach (Relationship r in new Relationship[] { sMhmPair, sMhmCouple })
                try
                {
                    if (r == null) continue;
                    if (r.AttractionNPCController != null) r.AttractionNPCController.Dispose();
                    Relationship.RemoveRelationship(r);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " relationship " + e.GetType().Name; }
            sMhmPair = null; sMhmCouple = null;
            foreach (SimDescription d in sMhmMade)
                try
                {
                    Sim s = d.CreatedSim;
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sMhmMade.Clear();
            foreach (Household h in sMhmHomes)  // a family that outlived its last member
                try { if (!h.HasBeenDestroyed && Household.sHouseholdList.Contains(h) && h.NumMembers == 0) h.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " family " + e.GetType().Name; }
            sMhmHomes.Clear();
            sMhmLot = null; sMhmSaid = ""; sMhmAsked = ""; sMhmWindow = ""; sMhmWindowOld = false; sMhmWindowNew = false;
            return "cleaned " + n + " test Sims and families" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // ---- burglarhome ----

        // Lived-in houses of other families, the ones with few people at home first.
        static List<Lot> MhmHouses()
        {
            List<Lot> lots = new List<Lot>();
            List<int> ranks = new List<int>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsResidentialLot || l == Household.ActiveHousehold.LotHome || l == LotManager.ActiveLot || l.EffectiveHousehold == null || l.EffectiveHousehold == Household.ActiveHousehold
                    || l.IsHouseboatLot() || l.IsPortLot() || l.IsApartmentLot) continue;
                int n = 0, at = 0;
                foreach (Sim s in l.GetSims()) n++;
                while (at < ranks.Count && ranks[at] <= n) at++;
                lots.Insert(at, l);
                ranks.Insert(at, n);
            }
            return lots;
        }

        static bool MhmPut(Sim s, Lot lot)
        {
            Vector3 mid = lot.GetCenterPosition();
            for (int k = -1; k < 4; k++)
            {
                float x = k < 0 ? mid.x : mid.x * 0.3f + lot.Corners[k].x * 0.7f, z = k < 0 ? mid.z : mid.z * 0.3f + lot.Corners[k].z * 0.7f;
                Vector3 pos = new Vector3(x, World.GetTerrainHeight(x, z), z), fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd) || LotManager.GetLotAtPoint(pos) != lot) continue;
                s.SetPosition(pos);
                s.SetForward(fwd);
                return true;
            }
            return false;
        }

        static string MhmBurglarStep(string what)
        {
            if (what == "make")
            {
                if (Household.ActiveHousehold == null || Household.ActiveHousehold.LotHome == null) return "SKIP: no played family with a home";
                Household h = MhmHome();
                string[] names = { "Brave", "Plain", "Officer", "Burglar", "Homecop" };
                for (int i = 0; i < 5; i++) MhmPerson(h, names[i]);
                sMhmMade[0].TraitManager.AddElement(TraitNames.Brave);
                sMhmMade[2].TraitManager.AddHiddenElement(TraitNames.CanApprehendBurglar);  // as every officer of the game; AddElement refuses a hidden trait
                List<Lot> houses = MhmHouses();
                for (int i = 0; i < 5; i++) if (MhmBorn(sMhmMade[i], houses.Count > 0 ? houses[0].EntryPoint() : Vector3.OutOfWorld) == null) return "ready False: no body for " + names[i];
                for (int k = 0; k < houses.Count && k < 12 && sMhmLot == null; k++)
                {
                    bool all = true;
                    for (int i = 0; i < 4 && all; i++) all = MhmPut(MhmSim(i), houses[k]);
                    if (all) sMhmLot = houses[k];
                }
                bool trained = sMhmMade[2].TraitManager.HasElement(TraitNames.CanApprehendBurglar), brave = MhmSim(0).IsBrave, atHome = MhmPut(MhmSim(4), Household.ActiveHousehold.LotHome);
                return "ready " + (sMhmLot != null && trained && brave && atHome) + ", house found " + (sMhmLot != null) + ", officer trained " + trained + ", first Sim brave " + brave + ", second officer at the first home " + atHome + ", houses to choose from " + houses.Count;
            }
            if (what != "force") return "unknown step";
            return sMhmLot == null || MhmSim(4) == null ? "SKIP: not made" : MhmBurglaryForce();
        }

        static Service MhmThieves()
        {
            foreach (Service s in Services.AllServices) if (s != null && s.ServiceType == ServiceType.Burglar) return s;
            return null;
        }

        // The end of a fight the Sim has won, through the game's own step.
        static bool MhmBeat(Sim winner, Sim thief)
        {
            SocialInteractionA fight = new SocialInteractionA.Definition("Fight!", new string[0], null, false).CreateInstance(thief, winner, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
            if (fight == null) return false;
            fight.ActorWinsFight = true;
            SocialCallback.AfterFight(winner, thief, "Fight!", null, fight);
            return true;
        }

        static string MhmBurglaryForce()
        {
            Sim brave = MhmSim(0), plain = MhmSim(1), officer = MhmSim(2), thief = MhmSim(3), homeCop = MhmSim(4);
            Lot home = Household.ActiveHousehold.LotHome;
            string line = "other house, all four there " + (brave.LotCurrent == sMhmLot && plain.LotCurrent == sMhmLot && officer.LotCurrent == sMhmLot && thief.LotCurrent == sMhmLot)
                + ", not the first home " + (sMhmLot != Household.ActiveHousehold.LotHome) + ", brave " + brave.IsBrave + ", officer trained " + officer.TraitManager.HasElement(TraitNames.CanApprehendBurglar);
            FieldInfo lists = typeof(Service).GetField("mSimsAssignedToLots", kMhmAll);
            Service thieves = MhmThieves();  // the game keeps the class of this service to itself
            FieldInfo lastOf = thieves == null ? null : thieves.GetType().GetField("WhenLastBurgled", kMhmAll);
            Dictionary<ulong, int> last = lastOf == null ? null : lastOf.GetValue(thieves) as Dictionary<ulong, int>;
            Dictionary<ulong, List<Sim>> sent = Police.Instance == null || thieves == null || last == null || lists == null ? null : lists.GetValue(Police.Instance) as Dictionary<ulong, List<Sim>>;
            if (sent == null) return line + "; SKIP: no police or burglar service";
            if (Police.Instance.GetSimsAssignedToLot(home).Count != 0 || Police.Instance.GetSimsAssignedToLot(sMhmLot).Count != 0) return line + "; SKIP: real police on duty at one of the two homes";
            int day;
            bool had = last.TryGetValue(sMhmLot.LotId, out day);
            Sims3.SimIFace.Gameflow.GameSpeed speed = Sims3.Gameplay.Gameflow.CurrentGameSpeed;
            BurglarSituation b = null;
            PoliceSituation p = null, q = null;
            List<Sim> here, there;
            if (!sent.TryGetValue(sMhmLot.LotId, out here)) { here = new List<Sim>(); sent[sMhmLot.LotId] = here; }
            if (!sent.TryGetValue(home.LotId, out there)) { there = new List<Sim>(); sent[home.LotId] = there; }
            sMhmThief = ObjectGuid.InvalidObjectGuid;
            try
            {
                thief.Service = thieves;
                officer.Service = Police.Instance;
                b = new BurglarSituation(thieves, sMhmLot, thief, 0);
                b.RemoveBroadcaster();  // the people of the house are not to react
                b.SetState(new BurglarSituation.WaitToBeFought(b));
                p = new PoliceSituation(Police.Instance, sMhmLot, officer, 0, true, false, null, ObjectGuid.InvalidObjectGuid);
                p.SetState(new PoliceSituation.FightBurglar(p));  // without a burglar of its own it does nothing
                here.Add(officer);
                int found = Police.Instance.GetSimsAssignedToLot(sMhmLot).Count;

                GreyedOutTooltipCallback tip = null;
                bool f1 = SocialTest.TestFight(brave, thief, null, false, ref tip), f2 = SocialTest.TestFight(officer, thief, null, false, ref tip), f3 = SocialTest.TestFight(plain, thief, null, false, ref tip);

                MethodInfo look = typeof(BurglarSituation.WaitToBeFought).GetMethod("DoLotCheck", kMhmAll);
                bool waited = b.Child is BurglarSituation.WaitToBeFought;
                ((MhmVoidFn)Bind(typeof(MhmVoidFn), b.Child, look))();  // bind-ok
                bool stays = b.Child is BurglarSituation.WaitToBeFought;
                if (!stays) b.SetState(new BurglarSituation.WaitToBeFought(b));

                if (!MhmBeat(brave, thief)) return line + "; SKIP: no fight could be made";
                bool held = b.Child is BurglarSituation.WaitToBeApprehended, arrest = p.Child is PoliceSituation.ArrestBurglar, beaten = b.HasBeenDefeated;
                line += ", police there " + found + ", burglar waits " + waited + "; may fight: brave " + f1 + ", officer " + f2 + ", plain " + f3 + "; burglar stays at the look for the police " + stays
                    + "; beaten " + beaten + ": held " + held + ", arrest " + arrest + ";";

                // The other way round: nobody is sent to this house, an officer is still on duty at the first home.
                here.Remove(officer);
                p.Exit();
                p = null;
                homeCop.Service = Police.Instance;
                q = new PoliceSituation(Police.Instance, home, homeCop, 0, true, false, null, ObjectGuid.InvalidObjectGuid);
                q.SetState(new PoliceSituation.FightBurglar(q));
                there.Add(homeCop);
                int none = Police.Instance.GetSimsAssignedToLot(sMhmLot).Count, one = Police.Instance.GetSimsAssignedToLot(home).Count;
                bool stands = homeCop.LotCurrent == home;
                b.HasBeenDefeated = false;
                b.SetState(new BurglarSituation.WaitToBeFought(b));
                ((MhmVoidFn)Bind(typeof(MhmVoidFn), b.Child, look))();  // bind-ok
                bool goes = b.Child is BurglarSituation.Leave;
                b.SetState(new BurglarSituation.WaitToBeFought(b));
                MhmBeat(brave, thief);
                bool beaten2 = b.HasBeenDefeated, off = b.Child is BurglarSituation.LeaveUnsuccessful, left = !(q.Child is PoliceSituation.ArrestBurglar) && !q.SimDefeatedBurglar;
                line += " police only at the first home " + (none == 0 && one == 1 && stands) + ": burglar leaves at the look " + goes + "; beaten " + beaten2 + ": sent off " + off + ", that officer left alone " + left + ";";

                bool sound = found == 1 && waited && beaten && !f3 && none == 0 && one == 1 && stands && beaten2;
                return line + MhmVerdict(sound && !f1 && !f2 && !stays && !held && !arrest && !goes && !off && !left, sound && f1 && f2 && stays && held && arrest && goes && off && left);
            }
            finally
            {
                here.Remove(officer);
                there.Remove(homeCop);
                if (p != null) p.Exit();
                if (q != null) q.Exit();
                if (b != null) b.Exit();
                thief.Service = null;
                officer.Service = null;
                homeCop.Service = null;
                if (had) last[sMhmLot.LotId] = day; else last.Remove(sMhmLot.LotId);
                if (Sims3.Gameplay.Gameflow.CurrentGameSpeed != speed) Sims3.Gameplay.Gameflow.SetGameSpeed(speed, Sims3.Gameplay.Gameflow.SetGameSpeedContext.Gameplay);
            }
        }

        // ---- botmovein ----

        static readonly string[] kMhmTownNames = { "sAlienHousehold", "sMermaidHousehold", "sServobotHousehold" };

        static string MhmBotStep(string what)
        {
            if (what == "make")
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP11)) return "SKIP: Into the Future is not installed";
                if (Household.ActiveHousehold == null || Household.ActiveHousehold.LotHome == null) return "SKIP: no played family with a home";
                Household bots = MhmHome();
                for (int i = 0; i < 3; i++) MhmAdd(bots, OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, RobotForms.Humanoid), null);
                for (int i = 0; i < 4; i++) MhmPerson(MhmHome(), "Single" + i);  // three stand-ins and an ordinary one-person family
                bool born = MhmBorn(sMhmMade[0], Household.ActiveHousehold.LotHome.EntryPoint()) != null;
                return "ready " + (born && sMhmMade[0].IsEP11Bot && bots.NumMembers == 3) + ", single families " + (sMhmHomes.Count - 1);
            }
            if (what == "force") return sMhmMade.Count != 7 || MhmSim(0) == null ? "SKIP: not made" : MhmBotForce();
            if (what != "look") return "unknown step";
            if (sMhmHomes.Count != 5 || sMhmBells.Count != 4) return "SKIP: not forced";
            int kept = 0, rings = 0;
            string line = sMhmWindow + "; last member gone: ";
            string[] names = { "alien", "mermaid", "Plumbot", "ordinary" };
            bool plain = false;
            for (int i = 0; i < 4; i++)
            {
                bool there = Household.sHouseholdList.Contains(sMhmHomes[i + 1]), bell = AlarmManager.Global.GetTimeLeft(sMhmBells[i], TimeUnit.Hours) > 0f;
                line += names[i] + " household kept " + there + " with its alarm " + bell + (i < 3 ? ", " : ";");
                if (i == 3) { plain = there || bell; continue; }
                if (there) kept++;
                if (bell) rings++;
            }
            return line + MhmVerdict(sMhmWindowOld && kept == 0 && rings == 0 && !plain, sMhmWindowNew && kept == 3 && rings == 3 && !plain);
        }

        // Opens the window for this model, shut by the game itself, and says what it would show.
        static string MhmAsk(GameplayMovingModel m, FieldInfo video, out int others, out string name)
        {
            object was = video.GetValue(null);
            bool opened;
            video.SetValue(null, true);
            try { opened = MovingDialog.Show(m); }
            finally { video.SetValue(null, was); }
            others = m.GetSims(true).Count;
            name = m.GetHouseholdName(true);
            return others + " others under \"" + name + "\"" + (opened ? " (window opened)" : "");
        }

        static string MhmBotForce()
        {
            FieldInfo video = typeof(VideoGrabHelper).GetField("sIsVideoGrabHelperInUse", kMhmAll), robots = typeof(Household).GetField(kMhmTownNames[2], kMhmAll);
            if (video == null || robots == null) return "SKIP: not found: VideoGrabHelper.sIsVideoGrabHelperInUse or Household.sServobotHousehold";
            Sim bot = MhmSim(0), me = Sim.ActiveActor;
            string own = bot.SimDescription.FullName;
            int n1, n2, n3, n4;
            string s1, s2, s3, line;
            object was = robots.GetValue(null);
            robots.SetValue(null, sMhmHomes[0]);
            try
            {
                sMhmHomes[0].Name = "Mhmbots";
                GameplayMovingModel move = new GameplayMovingModel(bot, me.Household);
                int listed = move.GetSims(true).Count;
                line = "Plumbots in the household " + sMhmHomes[0].NumMembers + ", others listed by the game " + listed + "; asked to move in: " + MhmAsk(move, video, out n1, out s1);
                move.Reset();
                n2 = move.GetSims(true).Count;
                line += ", after start again " + n2 + "; married: " + MhmAsk(new GameplayMovingModel(bot, me), video, out n3, out s2);
            }
            finally { robots.SetValue(null, was); }
            line += "; ordinary household: " + MhmAsk(new GameplayMovingModel(bot, me.Household), video, out n4, out s3);
            sMhmWindowOld = n1 == 2 && n2 == 2 && n3 == 2 && n4 == 2 && s1 == "Mhmbots" && s2 == "Mhmbots";
            sMhmWindowNew = n1 == 0 && n2 == 0 && n3 == 0 && n4 == 2 && s1 == own && s2 == own && own.Length > 0;
            sMhmWindow = line + ", own name " + own.Length + " letters";

            for (int i = 0; i < 4; i++)
            {
                Household h = sMhmHomes[i + 1];
                sMhmBells.Add(AlarmManager.Global.AddAlarm(20f, TimeUnit.Hours, MhmNothing, "Ts3Fixes.mhmcheck", AlarmType.NeverPersisted, h));
                FieldInfo town = i < 3 ? typeof(Household).GetField(kMhmTownNames[i], kMhmAll) : null;
                object before = town == null ? null : town.GetValue(null);
                if (town != null) town.SetValue(null, h);
                try { h.Remove(sMhmMade[i + 3]); }
                finally { if (town != null) town.SetValue(null, before); }
            }
            return "forced True, members left " + (sMhmHomes[1].NumMembers + sMhmHomes[2].NumMembers + sMhmHomes[3].NumMembers + sMhmHomes[4].NumMembers);
        }

        static void MhmNothing() { }

        // ---- roommatepets ----

        static string MhmPetStep(string what)
        {
            if (what == "make")
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP5) || !GameUtils.IsInstalled(ProductVersion.EP9)) return "SKIP: Pets and University Life are needed";
                for (int i = 0; i < 3; i++)
                {
                    Household h = MhmHome();
                    MhmPerson(h, "Host" + i);
                    if (i > 0) MhmAdd(h, GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog), "Dog" + i);
                    if (i > 1) MhmPerson(h, "Second");
                }
                return "ready " + (sMhmMade.Count == 6 && sMhmMade[2].IsPet && sMhmMade[4].IsPet);
            }
            if (what != "force") return "unknown step";
            if (sMhmMade.Count != 6) return "SKIP: not made";
            RoommateManager m = Household.RoommateManager;
            if (m == null) return "SKIP: no roommate manager";
            bool alone = m.CanBeRoommate(sMhmMade[0]), dog = m.CanBeRoommate(sMhmMade[1]), both = m.CanBeRoommate(sMhmMade[3]);
            string line = "may become a roommate: living alone " + alone + ", alone with a dog " + dog + ", with a dog and a second adult " + both + ";";
            if (!alone || !both) return line + " SKIP: the game refuses the controls, wanted roommates: " + m.RoommateType;
            return line + MhmVerdict(dog, !dog);
        }

        // ---- admirerwait ----

        static AttractionNPCBehaviorController MhmGive(Relationship r)
        {
            // the other constructor asks for a played Sim
            AttractionNPCBehaviorController c = (AttractionNPCBehaviorController)typeof(AttractionNPCBehaviorController).GetConstructor(kMhmAll, null, Type.EmptyTypes, null).Invoke(null);
            sMhmRel.SetValue(c, r);
            r.AttractionNPCController = c;
            return c;
        }

        static string MhmRing(Relationship r, string alarm, string handle, out bool kept)
        {
            AttractionNPCBehaviorController c = MhmGive(r);
            ((MhmVoidFn)Bind(typeof(MhmVoidFn), c, typeof(AttractionNPCBehaviorController).GetMethod(alarm, kMhmAll, null, Type.EmptyTypes, null)))();  // bind-ok
            FieldInfo f = typeof(AttractionNPCBehaviorController).GetField(handle, kMhmAll);
            float h = f == null ? 0f : AlarmManager.Global.GetTimeLeft((AlarmHandle)f.GetValue(c), TimeUnit.Hours);
            kept = r.AttractionNPCController == c && h > 0f && h <= 48f;
            string line = "admirer kept " + (r.AttractionNPCController == c) + ", next alarm set " + (h > 0f && h <= 48f);
            c.Dispose();
            return line;
        }

        static string MhmAdmirerStep(string what)
        {
            if (what == "make")
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP8)) return "SKIP: Seasons is not installed";
                Household one = MhmHome();
                MhmPerson(one, "Away");
                MhmPerson(MhmHome(), "Admirer");
                MhmPerson(one, "Mate");
                sMhmPair = Relationship.Get(sMhmMade[0], sMhmMade[1], true);
                sMhmCouple = Relationship.Get(sMhmMade[0], sMhmMade[2], true);
                return "ready " + (sMhmPair != null && sMhmCouple != null);
            }
            if (what != "force") return "unknown step";
            if (sMhmPair == null || sMhmCouple == null) return "SKIP: not made";
            if (sMhmRel == null) return "SKIP: not found: AttractionNPCBehaviorController.mParentRelationship";
            bool g, l, d, x;
            string line = "both alive " + (MhmLives(sMhmMade[0]) && MhmLives(sMhmMade[1])) + ", one can be played now " + (sMhmPair.GetASelectableSimIfAny() != null);
            line += "; gift alarm: " + MhmRing(sMhmPair, "AttractionGiftAlarm", "mGiftAlarmHandle", out g);
            line += "; letter alarm: " + MhmRing(sMhmPair, "AttractionLoveLetterAlarm", "mLoveLetterAlarmHandle", out l);
            line += "; date alarm: " + MhmRing(sMhmPair, "AttractionDateAlarm", "mDateAlarmHandle", out d);
            line += "; two of one home: " + MhmRing(sMhmCouple, "AttractionGiftAlarm", "mGiftAlarmHandle", out x) + ";";
            return line + MhmVerdict(!g && !l && !d && !x, g && l && d && !x);
        }

        public static object BurglarHomeCheck(string what) { return MhmCheck("burglarhome", what, kMhmBurglar, MhmBurglarStep); }
        public static object BotMoveInCheck(string what) { return MhmCheck("botmovein", what, kMhmBots, MhmBotStep); }
        public static object RoommatePetsCheck(string what) { return MhmCheck("roommatepets", what, kMhmPets, MhmPetStep); }
        public static object AdmirerWaitCheck(string what) { return MhmCheck("admirerwait", what, kMhmAdmirer, MhmAdmirerStep); }
    }
}

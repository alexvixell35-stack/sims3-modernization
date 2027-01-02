using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness check of TankEngineWish.cs (docs/12751). "make" makes the test Sims and things, "force" runs the game's own code, "clean" takes them
    // away. All but "result" run in a task of their own; ask the same step again until the answer is there.
    //   enginegone    three test women become firefighters; SIMULATED: the number of the engine they used last. Changing and leaving the job are the game's.
    //   tankonce      the game's own two halves of packing (Copy, CloneScriptDataList). SIMULATED: the tank of an older save gets its second set by the game's AddAlarms.
    //   barebackwish  the game's own question for the wish, as it asks when a wish comes up, and for the memory of the same ride, as it asks after the ride.
    public static partial class Fixes
    {
        delegate string TewStep(string what);
        delegate bool TewUnpackFn(List<IGameObject> originals, List<IGameObject> clones, List<IGameObject> good, List<IGameObject> bad);

        static readonly List<SimDescription> sTewMade = new List<SimDescription>();
        static readonly List<GameObject> sTewThings = new List<GameObject>();
        static Household sTewFamily;
        static FishTank sTewTank;
        static DigitalFishTank sTewScreen;
        static ObjectGuid sTewGone = ObjectGuid.InvalidObjectGuid;
        static string sTewSaid = "", sTewAsked = "";
        static bool sTewBusy;

        static object TewCheck(string sw, string what, int slot, TewStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sTewBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                head += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(head);
                return head;
            }
            if (what != "make" && what != "force" && what != "clean") return head + "make|force|result|clean";
            if (sTewSaid.Length > 0 && sTewAsked == key) return head + sTewSaid;  // asked again: the same answer
            sTewBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { TewRun(head, key, what, slot, step); }
                finally { sTewBusy = false; }
            }));
            return head + "running";
        }

        static void TewRun(string head, string key, string what, int slot, TewStep step)
        {
            string said;
            try
            {
                if (what == "clean") said = TewClean();
                else
                {
                    if (what == "make") TewClean();
                    else { int[] c = PatchCounters(); for (int i = 0; i < 10; i++) c[slot + i] = 0; }
                    said = step(what);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { said = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: WRONG"; }
            sTewSaid = said; sTewAsked = key;
            DiagLine(head + said);
        }

        static string TewClean()
        {
            string bad = "";
            int n = sTewMade.Count + sTewThings.Count;
            foreach (GameObject o in sTewThings)
                try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " thing " + e.GetType().Name; }
            foreach (SimDescription d in sTewMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (s != null) { s.InteractionQueue.CancelAllInteractions(); s.Destroy(); }
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sTewMade.Clear(); sTewThings.Clear();
            sTewFamily = null; sTewTank = null; sTewScreen = null; sTewGone = ObjectGuid.InvalidObjectGuid;
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // fine: the fault did not show. In the off arm that is NOBUG: another mod in the game (simler90's core) has put the game's method right already.
        static string TewVerdict(string sw, int slot, bool premise, bool bad, bool fine, int times)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            return "; verdict: " + (!premise ? "SETUP" : c[slot + 2] != 0 || c[slot + (on ? 1 : 0)] != times || c[slot + (on ? 0 : 1)] != 0 ? "WRONG"
                : !on && bad ? "BROKEN" : on && fine ? "FIXED" : !on && fine ? "NOBUG" : "WRONG");
        }

        // A lot with nobody on it, not the family's.
        static Lot TewLot()
        {
            foreach (Lot l in LotManager.AllLots)
                if (!l.IsWorldLot && l != LotManager.ActiveLot && l.LotType != LotType.Tutorial && !l.IsDivingLot && !l.IsHouseboatLot() && !l.IsPortLot() && l.ResortManager == null
                    && l.CommercialLotSubType != CommercialLotSubType.kEP1_HiddenTomb && l.GetAllActors().Count == 0) return l;
            return null;
        }

        static Sim TewBorn(CASAgeGenderFlags species, Lot lot)
        {
            SimDescription d = species == CASAgeGenderFlags.Human ? Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue)
                : GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            d.FirstName = "Tew" + sTewMade.Count; d.LastName = "Tanktest";
            sTewMade.Add(d);
            if (sTewFamily == null) { sTewFamily = Household.Create(); sTewFamily.Name = "Tanktest"; }
            sTewFamily.Add(d);
            Vector3 at = lot.EntryPoint();
            at.x += 2f * sTewMade.Count;
            at.y = World.GetTerrainHeight(at.x, at.z);
            Sim s = d.Instantiate(at);
            if (s != null) { s.Autonomy.IncrementAutonomyDisabled(); s.Motives.MaxEverything(); }
            return s;
        }

        static Sim TewSim(int i) { return i < sTewMade.Count ? sTewMade[i].CreatedSim : null; }

        // ---- enginegone ----

        static FireEngine TewEngine()
        {
            FireEngine e = GlobalFunctions.CreateObjectOutOfWorld("carFireEngine", ProductVersion.EP2, null, null) as FireEngine;
            if (e != null) { sTewThings.Add(e); e.CommunityVehicle = false; }
            return e;
        }

        static ActiveFireFighter TewHire(Sim s, ObjectGuid engine)
        {
            AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.Firefighter, false, false);
            p.ForceAutomaticChange = true;
            s.CareerManager.AcquireOccupation(p);
            ActiveFireFighter f = s.Occupation as ActiveFireFighter;
            if (f != null) f.mEmergencyVehicleGuid = engine;
            return f;
        }

        // Leaves for the hospital, or for nothing. Afterwards a leaving that broke off is brought to its end.
        static string TewLeave(Sim s, ActiveFireFighter f, Career next)
        {
            string r;
            try
            {
                if (next == null) s.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit);
                else
                {
                    AcquireOccupationParameters p = new AcquireOccupationParameters(next.Locations[0], false, false);
                    p.ForceAutomaticChange = true;
                    s.CareerManager.AcquireOccupation(p);
                }
                return s.Occupation == null ? "no job" : s.Occupation.Guid == OccupationNames.Medical ? "the new job" : s.Occupation.Guid.ToString();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { r = "broke off, " + (s.Occupation == null ? "no job" : s.Occupation.Guid.ToString()); DiagLine("enginegone: the leaving broke off: " + e.GetType().Name); }
            try { f.mEmergencyVehicleGuid = ObjectGuid.InvalidObjectGuid; f.LeaveJob(false, Career.LeaveJobReason.kQuit); }
            catch (ResetException) { throw; }
            catch (Exception e) { DiagLine("enginegone: not brought to its end: " + e.GetType().Name); }
            return r;
        }

        static string TewEngineStep(string what)
        {
            if (what == "make")
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP2)) return "Ambitions is not installed";
                Lot lot = TewLot();
                if (lot == null) return "no lot without people";
                for (int i = 0; i < 3; i++) if (TewBorn(CASAgeGenderFlags.Human, lot) == null) return "test Sim " + i + " was not made";
                FireEngine e = TewEngine();
                if (e == null) return "no fire engine could be made";
                sTewGone = e.ObjectId;
                e.Destroy();
                return "ready True, three test Sims and the number of a fire engine that is gone";
            }
            Sim a = TewSim(0), b = TewSim(1), c = TewSim(2);
            Career med = CareerManager.GetStaticCareer(OccupationNames.Medical);
            if (a == null || b == null || c == null) return "a test Sim is missing; verdict: SETUP";
            if (med == null || med.Locations.Count == 0) return "no hospital in this town; verdict: SETUP";
            bool gone = sTewGone != ObjectGuid.InvalidObjectGuid && GameObject.GetObject(sTewGone) == null;
            FireEngine own = TewEngine();
            ActiveFireFighter fa = TewHire(a, sTewGone), fb = TewHire(b, sTewGone), fc = own == null ? null : TewHire(c, own.ObjectId);
            if (fa == null || fb == null || fc == null) return "firefighters " + (fa != null) + " " + (fb != null) + " " + (fc != null) + "; verdict: SETUP";
            bool there = fc.GetEmergencyVehicle() == own;
            string change = TewLeave(a, fa, med), quit = TewLeave(b, fb, null), control = TewLeave(c, fc, med);
            bool ok = control == "the new job";
            return "engine gone " + gone + ", its number kept True; she takes another job: " + change + "; she quits: " + quit + "; the engine is still there " + there + ": " + control
                + TewVerdict("enginegone", kTewEngine, gone && there, ok && change == "broke off, no job" && quit == "broke off, no job", ok && change == "the new job" && quit == "no job", 2);
        }

        // ---- tankonce ----

        // A new one from its entry in the catalogue, out of the world, as one in a pocket.
        static GameObject TewNew(ulong product, uint pack)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(product, 0x319E4F1D, pack)) as GameObject;
            if (o != null) sTewThings.Add(o);
            return o;
        }

        static GameObject TewCopy(GameObject real)
        {
            GameObject o = real.Copy(true) as GameObject;
            if (o != null) sTewThings.Add(o);
            return o;
        }

        // The second half of the game's packing: what the copy takes over from the original.
        static bool TewUnpack(GameObject real, GameObject copy)
        {
            TewUnpackFn f = (TewUnpackFn)Bind(typeof(TewUnpackFn), null, typeof(GameObject).GetMethod("CloneScriptDataList", kStaticAll));
            List<IGameObject> from = new List<IGameObject>(), to = new List<IGameObject>(), good = new List<IGameObject>(), bad = new List<IGameObject>();
            from.Add(real); to.Add(copy);
            return f(from, to, good, bad) && good.Count == 1;
        }

        // Set and not yet taken away by anybody.
        static bool TewLeft(object effectOrSound)
        {
            for (Type t = effectOrSound == null ? null : effectOrSound.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField("mDisposed", kInstAll);
                if (f != null) return !(bool)f.GetValue(effectOrSound);
            }
            return false;
        }

        static string TewTankStep(string what)
        {
            if (what == "make")
            {
                sTewTank = TewNew(0x989C8D, 0x10000000) as FishTank;  // High-End Loft Stuff
                sTewScreen = TewNew(0x98A3BD, 0x28000000) as DigitalFishTank;  // Late Night
                return sTewTank != null && sTewScreen != null ? "ready True, an aquarium and a digital aquarium" : "made: aquarium " + (sTewTank != null) + ", digital aquarium " + (sTewScreen != null);
            }
            FishTank tank = sTewTank;
            DigitalFishTank screen = sTewScreen;
            if (tank == null || tank.HasBeenDestroyed || screen == null || screen.HasBeenDestroyed) return "aquarium " + (tank != null) + ", digital aquarium " + (screen != null) + "; verdict: SETUP";

            FishTank t = TewCopy(tank) as FishTank;
            if (t == null) return "no copy of the aquarium; verdict: SETUP";
            int made = TewCount(t);
            ObjectSound hum = sTewSound.GetValue(t) as ObjectSound;
            VisualEffect air = sTewBubbles.GetValue(t) as VisualEffect;
            bool humOn = TewLeft(hum), airOn = TewLeft(air);
            bool all = TewUnpack(tank, t);
            int timers = TewCount(t);
            bool ours = true;  // the timers the tank knows are among those that run
            for (int k = 0; k < 3; k++)
            {
                bool found = false;
                foreach (AlarmManager m in TewClocks(t)) found |= TewSet(m, t, k).Contains((AlarmHandle)sTewTimerFields[k].GetValue(t));
                ours &= found;
            }
            bool newAir = TewLeft(sTewBubbles.GetValue(t) as VisualEffect) && sTewBubbles.GetValue(t) != air, oldAir = TewLeft(air), oldHum = TewLeft(hum);

            DigitalFishTank d = TewCopy(screen) as DigitalFishTank;
            if (d == null) return "no copy of the digital aquarium; verdict: SETUP";
            VisualEffect dFirst = sTewDigital.GetValue(d) as VisualEffect;
            bool dOn = TewLeft(dFirst);
            all &= TewUnpack(screen, d);
            bool dOld = TewLeft(dFirst), dNew = TewLeft(sTewDigital.GetValue(d) as VisualEffect);

            FishTank s = TewCopy(tank) as FishTank;  // as an older save has it
            if (s == null) return "no second copy of the aquarium; verdict: SETUP";
            ((Function)Bind(typeof(Function), s, typeof(FishTank).GetMethod("AddAlarms", kInstAll)))();
            int before = TewCount(s);
            ((Function)Bind(typeof(Function), s, typeof(FishTank).GetMethod("PostLoadFixup", kInstAll)))();
            int after = TewCount(s);

            bool premise = all && made == 3 && humOn && airOn && dOn && newAir && dNew && ours && before == 6;
            return "timers of a tank when made " + made + ", unpacked " + timers + "; its first bubbles are left " + oldAir + ", its first sound " + oldHum + "; digital tank, first bubbles left " + dOld
                + "; a doubled tank of a save: " + before + ", after the load " + after
                + (premise ? "" : "; unpacked " + all + ", at the start sound " + humOn + ", bubbles " + airOn + " " + dOn + ", afterwards " + newAir + " " + dNew + ", timers known " + ours)
                + TewVerdict("tankonce", kTewTank, premise, timers == 6 && oldAir && oldHum && dOld && after == 6, timers == 3 && !oldAir && !oldHum && !dOld && after == 3, 2);
        }

        // ---- barebackwish ----

        static string TewAsk(Sim s, ActiveNodeBase.NodeSubject about, bool promised)
        {
            SocialNodeInstance i = DreamsAndPromisesManager.CreateOneOffDreamInstance(202586865u, 1, 0f, SocialNodeInstance.SocialAction.kActor);
            if (i == null) return "no such wish";
            ActiveDreamNode n = new ActiveDreamNode(s, i, null, false, about);
            n.IsOneOffNode = true;
            n.SetSubject(about);
            n.mPromised = promised;
            ActiveNodeBase.CheckResult r = n.RunCheckFunction();
            return r == ActiveNodeBase.CheckResult.kBecomeActive ? "shown" : r == ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible ? "hidden" : r.ToString();
        }

        // The memory of a bareback ride, asked as LifeEventManager.ShouldAddLifeEvent does. Nothing is written into her memories.
        static string TewMemory(Sim s, Sim horse)
        {
            Type t = typeof(LifeEventManager).GetNestedType("LifeEventActiveNode", BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo make = t == null ? null : t.GetMethod("Create", kStaticAll);
            if (make == null) return "no such class";
            ActiveDreamNode n = make.Invoke(null, new object[] { s, 202586865u, 0, ActiveNodeBase.NodeSubject.Create() }) as ActiveDreamNode;
            if (n == null) return "no such memory";
            return DreamsAndPromisesManager.RunFeedbackFunction(n, new Event(EventTypeId.kSimRodeHorseBareback, s, horse), false) ? "kept" : "lost";
        }

        static string TewWishStep(string what)
        {
            if (what == "make")
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets is not installed";
                Lot lot = TewLot();
                if (lot == null) return "no lot without people";
                Sim one = TewBorn(CASAgeGenderFlags.Human, lot), pet = TewBorn(CASAgeGenderFlags.Horse, lot);
                if (one == null || pet == null) return "rider " + (one != null) + ", horse " + (pet != null);
                Skill riding = one.SkillManager.AddElement(SkillNames.Riding);
                if (riding == null) return "no riding skill";
                riding.ForceSkillLevelUp(1);
                return "ready True, a rider and a horse";
            }
            Sim rider = TewSim(0), horse = TewSim(1);
            if (rider == null || horse == null) return "rider " + (rider != null) + ", horse " + (horse != null) + "; verdict: SETUP";
            Skill skill = rider.SkillManager.GetElement(SkillNames.Riding);
            if (skill == null) return "no riding skill; verdict: SETUP";
            bool may = RidingSkill.CanRideBareback(rider.SimDescription);
            string named = TewAsk(rider, ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Pet, horse.SimDescription), false);
            string first = TewAsk(rider, ActiveNodeBase.NodeSubject.Create(), false), promised = TewAsk(rider, ActiveNodeBase.NodeSubject.Create(), true);
            string memory = TewMemory(rider, horse);
            FieldInfo kind = typeof(OccultManager).GetField("mCurrentOccultTypes", kInstAll);
            OccultTypes was = (OccultTypes)kind.GetValue(horse.SimDescription.OccultManager);
            string unicorn;
            bool isOne;
            try  // for this question only
            {
                kind.SetValue(horse.SimDescription.OccultManager, OccultTypes.Unicorn);
                isOne = horse.IsUnicorn;
                unicorn = TewAsk(rider, ActiveNodeBase.NodeSubject.Create(), false);
            }
            finally { kind.SetValue(horse.SimDescription.OccultManager, was); }
            int level = skill.SkillLevel;
            skill.ForceSkillLevelUp(5);
            bool can = RidingSkill.CanRideBareback(rider.SimDescription);
            string later = TewAsk(rider, ActiveNodeBase.NodeSubject.Create(), false);
            bool premise = !may && named == "hidden" && isOne && can;
            bool rest = promised == "shown" && unicorn == "shown" && later == "shown" && memory == "kept";
            return "Riding " + level + ", may ride bareback " + may + "; wish that names the horse: " + named + "; wish that names none: " + first + "; already promised: " + promised
                + "; with a unicorn " + isOne + ": " + unicorn + "; may ride bareback " + can + ": " + later
                + "; memory of a ride at Riding " + level + ": " + memory
                + TewVerdict("barebackwish", kTewWish, premise, rest && first == "shown", rest && first == "hidden", 1);
        }

        public static object EngineGoneCheck(string what) { return TewCheck("enginegone", what, kTewEngine, TewEngineStep); }
        public static object TankOnceCheck(string what) { return TewCheck("tankonce", what, kTewTank, TewTankStep); }
        public static object BarebackWishCheck(string what) { return TewCheck("barebackwish", what, kTewWish, TewWishStep); }
    }
}

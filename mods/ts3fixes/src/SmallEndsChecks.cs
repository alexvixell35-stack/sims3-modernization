using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Harness checks of SmallEnds.cs (docs/12729). Real: EA's fire pit, chair loop, ride and wish retest. All people are made for the test and taken away again;
    // the fire pit, the chair and the jump are copies of the bought ones, the jump on a community lot that has none. Forced: how tired and hungry the child is and how long it was rocked; the three romances; the order
    // to mount and to ride. Test game only, never saved.
    public static partial class Fixes
    {
        delegate string SmeStep(string what, Sim me);
        delegate void SmeVoid();
        delegate void SmeRetest(List<ActiveNodeBase> timeout, List<ActiveNodeBase> completed);

        static Household sSmeHome;
        static readonly List<SimDescription> sSmePeople = new List<SimDescription>();
        static readonly List<GameObject> sSmeThings = new List<GameObject>();
        static FirePit sSmePit;
        static WallJump sSmeJump;
        static InteractionInstance sSmeRide;
        static DateAndTime sSmeSince;
        static float sSmeFun, sSmeSocial;
        static readonly FieldInfo sSmeLodAt = typeof(Autonomy).GetField("mLODCheckTick", kInstAll);
        static int sSmeStage;
        static string sSmeSaid, sSmeRead;

        static object SmeCheck(string sw, string what, int slot, SmeStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean")
                {
                    SmeClean();
                    line += "test people and things taken away";
                }
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else line += step(what, me);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static void SmeZero(int slot) { int[] c = PatchCounters(); for (int i = 0; i < 3; i++) c[slot + i] = 0; }

        static string SmeVerdict(bool broken, bool good) { return "; verdict: " + (broken ? "BROKEN" : good ? "FIXED" : "WRONG"); }

        static SimDescription SmePerson(string name, CASAgeGenderFlags age)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            SmeJoin(d, name);
            return d;
        }

        static void SmeJoin(SimDescription d, string name)
        {
            if (sSmeHome == null) { sSmeHome = Household.Create(); sSmeHome.Name = "Smallend"; }
            d.FirstName = name; d.LastName = "Smallend";
            sSmeHome.Add(d);
            sSmePeople.Add(d);
        }

        static Sim SmePut(SimDescription d, GameObject near)
        {
            // the nearest free spot can lie on the pavement: then from the middle of the lot
            Lot lot = LotManager.GetLotAtPoint(near.Position);
            Vector3 at, facing;
            if (!GlobalFunctions.FindGoodLocation(near, new World.FindGoodLocationParams(near.Position), out at, out facing)) at = near.Position;
            else if (!SmeOn(lot, at) && (!GlobalFunctions.FindGoodLocation(near, new World.FindGoodLocationParams(lot.GetCenterPosition()), out at, out facing) || !SmeOn(lot, at))) at = near.Position;
            return d.Instantiate(at);
        }

        static bool SmeOn(Lot lot, Vector3 at) { return lot != null && LotManager.GetLotAtPoint(at) == lot; }

        // A rider and her horse are reset first and taken away a moment later: a Sim must not vanish in the saddle.
        static void SmeClean()
        {
            List<SimDescription> people = new List<SimDescription>(sSmePeople);
            List<GameObject> things = new List<GameObject>(sSmeThings);
            bool mounted = false;
            foreach (SimDescription d in people)
            {
                Sim s = d.CreatedSim;
                if (s == null || s.HasBeenDestroyed || (s.Parent == null && !s.IsInRidingPosture && !s.IsInBeingRiddenPosture)) continue;
                mounted = true;
                s.SetObjectToReset();
            }
            // the jump goes last: EA's clean-up of a course throws when one of its jumps is gone
            if (mounted) Simulator.AddObject(new OneShotFunctionTask(delegate { Simulator.Sleep(30); SmeTake(people, things); }));
            else SmeTake(people, things);
            sSmeThings.Clear();
            sSmePeople.Clear();
            sSmeHome = null; sSmePit = null; sSmeJump = null; sSmeRide = null; sSmeEnded = false; sSmeSaid = sSmeRead = null; sSmeStage = 0;
        }

        static void SmeTake(List<SimDescription> people, List<GameObject> things)
        {
            foreach (SimDescription d in people)
            {
                try
                {
                    if (d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) d.CreatedSim.Destroy();
                    d.Dispose();  // the last one takes the household with it
                }
                catch (ResetException) { throw; }
                catch (Exception ex) { DiagLine("smallends clean: " + ex.GetType().Name); }
            }
            foreach (GameObject o in things) if (o != null && !o.HasBeenDestroyed) o.Destroy();
        }

        static T SmeBought<T>(Lot lot) where T : GameObject
        {
            foreach (T o in Sims3.Gameplay.Queries.GetObjects<T>()) if (o != null && !o.HasBeenDestroyed && o.LotCurrent == lot) return o;
            return null;
        }

        // ---- firepitends: make, force ----

        static void SmeStart() { ((SmeVoid)Bind(typeof(SmeVoid), sSmePit, typeof(FirePit).GetMethod("StartFire", kInstAll)))(); }
        static void SmeStop() { ((SmeVoid)Bind(typeof(SmeVoid), sSmePit, typeof(FirePit).GetMethod("StopFire", kInstAll)))(); }

        // EA's broadcaster finds who is near; when it finds nobody the same call is made by hand.
        static string SmeGather(Sim a)
        {
            PicnicSituation p = sSmePit.Situation;
            ReactionBroadcaster b = p == null ? null : (ReactionBroadcaster)sSmeCaller.GetValue(p);
            if (b == null) return "nobody called";
            b.Simulate(1.5f, true);
            if (a.Motives.HasMotive(CommodityKind.BeAtPicnic)) return "found by the fire";
            b.OnEnterCallback(a, b);
            return "called by hand";
        }

        static bool SmeAtFire(Sim s, PicnicSituation p) { return s.Motives.HasMotive(CommodityKind.BeAtPicnic) || p != null && s.Autonomy.SituationComponent.Situations.Contains(p); }

        static string SmeFireStep(string what, Sim me)
        {
            if (what == "make")
            {
                SmeClean();
                FirePit like = SmeBought<FirePit>(me.LotHome);
                if (like == null) return "no fire pit on the home lot; verdict: SETUP";
                sSmePit = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as FirePit;
                if (sSmePit == null) return "no copy of the fire pit; verdict: SETUP";
                sSmeThings.Add(sSmePit);
                if (!GlobalFunctions.PlaceAtGoodLocation(sSmePit, new World.FindGoodLocationParams(like.Position), false)) return "no room for the copy of the fire pit; verdict: SETUP";
                Sim a = SmePut(SmePerson("Ann", CASAgeGenderFlags.Adult), sSmePit);
                // Bea too: EA counts her in as Ann's household; when she also walks in herself she is counted twice and let go once
                Sim b = SmePut(SmePerson("Bea", CASAgeGenderFlags.Adult), sSmePit);
                if (a == null || b == null) return "a Sim was not made; verdict: SETUP";
                Lot lot = LotManager.GetLotAtPoint(sSmePit.Position);
                if (lot != me.LotHome || !SmeOn(lot, a.Position) || !SmeOn(lot, b.Position))
                    return "on the home lot: pit " + (lot == me.LotHome) + ", Ann " + SmeOn(me.LotHome, a.Position) + ", Bea " + SmeOn(me.LotHome, b.Position) + "; verdict: SETUP";
                return "ready True";
            }
            if (sSmePit == null || sSmePeople.Count < 2) return "make first; verdict: SETUP";
            Sim one = sSmePeople[0].CreatedSim, two = sSmePeople[1].CreatedSim;
            List<PicnicSituation> mine = new List<PicnicSituation>();
            try
            {
                if (one == null || two == null || one.LotCurrent != sSmePit.LotCurrent || two.LotCurrent != sSmePit.LotCurrent)
                    return "on the lot of the fire: Ann " + (one != null && one.LotCurrent == sSmePit.LotCurrent) + ", Bea " + (two != null && two.LotCurrent == sSmePit.LotCurrent) + "; verdict: SETUP";
                SmeZero(kSmeFire);
                SmeStart();
                PicnicSituation p = sSmePit.Situation;
                if (p == null) return "the first fire gathers nobody; verdict: SETUP";
                mine.Add(p);
                string how = SmeGather(one);
                bool both = SmeAtFire(one, p) && SmeAtFire(two, p);
                SmeStop();
                bool left = SmeAtFire(one, p) || SmeAtFire(two, p), kept = sSmePit.Situation != null;
                SmeStart();
                PicnicSituation q = sSmePit.Situation;
                if (q != null && q != p) mine.Add(q);
                bool again = q != null && sSmeCaller.GetValue(q) != null;
                if (again) SmeGather(one);
                // An end as in a save made without the fix, then the step after a load.
                sSmeAsEa = true;
                try { SmeStop(); } finally { sSmeAsEa = false; }
                bool before = SmeAtFire(one, q) || SmeAtFire(two, q);
                SmeLoaded(null, null);
                bool old = SmeAtFire(one, q) || SmeAtFire(two, q) || sSmePit.Situation != null;
                DiagLine("firepitends: first fire, Ann " + how);
                if (!both || !before) return "both at the first fire " + both + ", somebody left over before the load " + before + "; verdict: SETUP";
                return "both at the first fire " + both + "; fire out: somebody still at it " + left + ", pit still taken " + kept + "; second fire gathers " + again + "; after a load: old one still there " + old
                    + SmeVerdict(left && kept && !again && old, !left && !kept && again && !old);
            }
            finally
            {
                foreach (PicnicSituation p in mine) if (!p.SituationExited) p.Exit();  // the family may have come too
                if (sSmePit != null) sSmePit.Situation = null;
                SmeClean();
            }
        }

        public static object FirepitEndsCheck(string what) { return SmeCheck("firepitends", what, kSmeFire, SmeFireStep); }

        // ---- rockhungry: force ----

        static bool SmeRockOnce(RockingChair chair, Sim adult, Sim child, float minutes)
        {
            InteractionInstance rock = RockingChair.Rock.Singleton.CreateInstance(chair, adult, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sSmeChild.SetValue(rock, child);
            adult.ClearExitReasons();
            InteractionInstance.LoopData data = new InteractionInstance.LoopData();
            data.mLifeTime = minutes;
            ((InteractionInstance.InsideLoopFunction)Bind(typeof(InteractionInstance.InsideLoopFunction), rock, typeof(RockingChair.Rock).GetMethod("RockLoop", kInstAll)))(null, data);
            bool over = adult.HasExitReason(ExitReason.Finished);
            adult.ClearExitReasons();
            return over;
        }

        static string SmeRockStep(string what, Sim me)
        {
            SmeClean();
            RockingChair like = SmeBought<RockingChair>(me.LotHome);
            if (like == null) return "no rocking chair on the home lot; verdict: SETUP";
            try
            {
                RockingChair chair = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as RockingChair;
                if (chair == null) return "no copy of the chair; verdict: SETUP";
                sSmeThings.Add(chair);
                Sim adult = SmePut(SmePerson("Ann", CASAgeGenderFlags.Adult), like), child = SmePut(SmePerson("Tia", CASAgeGenderFlags.Toddler), like);
                if (adult == null || child == null) return "a Sim was not made; verdict: SETUP";
                float max = chair.Tuning.MaxTimeToRock;
                child.Motives.SetValue(CommodityKind.Energy, -70f);
                child.Motives.SetValue(CommodityKind.Hunger, 50f);
                child.BuffManager.RemoveElement(BuffNames.VeryHungry);
                child.BuffManager.RemoveElement(BuffNames.Starving);
                SmeZero(kSmeRock);
                bool fedEnds = SmeRockOnce(chair, adult, child, max + 15f), fedSleeps = child.InteractionQueue.HasInteractionOfType(SleepWhileBeingCarried.Singleton);
                child.InteractionQueue.CancelAllInteractions();
                bool gone = !child.InteractionQueue.HasInteractionOfType(SleepWhileBeingCarried.Singleton);
                child.Motives.SetValue(CommodityKind.Hunger, -70f);
                if (!child.BuffManager.HasElement(BuffNames.VeryHungry)) child.BuffManager.AddElement(BuffNames.VeryHungry, Origin.None);
                bool tired = child.Motives.IsSleepy(), hungry = child.BuffManager.HasAnyElement(BuffNames.VeryHungry, BuffNames.Starving);
                bool early = SmeRockOnce(chair, adult, child, max - 10f), late = SmeRockOnce(chair, adult, child, max + 15f), sleeps = child.InteractionQueue.HasInteractionOfType(SleepWhileBeingCarried.Singleton);
                string line = "fed child: sleeps " + fedSleeps + ", rocking ends " + fedEnds + "; hungry child: tired " + tired + ", too hungry " + hungry + ", sleeps " + sleeps + ", rocking ends before its time " + early + ", after it " + late;
                if (!tired || !hungry || sleeps || !fedSleeps || !gone) return line + ", first order gone " + gone + "; verdict: SETUP";
                return line + SmeVerdict(!late && !early && !fedEnds, late && !early && !fedEnds);
            }
            finally { SmeClean(); }
        }

        public static object RockHungryCheck(string what) { return SmeCheck("rockhungry", what, kSmeRock, SmeRockStep); }

        // ---- coursefun: make, look (asked again and again until it has a verdict) ----
        // EA lets the needs of a Sim live only when she is of the played family, on its lot, beside the selected Sim or on the screen. Ours is none of that:
        // without SmeNear her needs stand still in both arms. And every ride, course or not, gives Fun AND Social the same bit at each update (BeingRiddenPosture.
        // kBenefitSimCommoditiesToUpdate), while the course's own row has Fun and no Social: what Fun rises more than Social is the course's share.

        const float kSmeCourseFun = 40f;  // an hour, EA's table

        // The state EA gives every Sim of the played family; the next look whether she is far away never comes due. Only our own rider, who is taken away after the test.
        static bool SmeNear(Sim s)
        {
            if (sSmeLodAt == null) return false;
            sSmeLodAt.SetValue(s.Autonomy, long.MaxValue / 2);
            s.Autonomy.SetIsHighAutonomyLOD(true);
            return s.Autonomy.IsRunningHighLODSimulation;
        }

        static bool SmePark(Lot l) { return l.CommercialLotSubType == CommercialLotSubType.kBigPark || l.CommercialLotSubType == CommercialLotSubType.kSmallPark; }
        static float SmeWide(Lot l) { Vector3 c = l.GetCenterPosition() - l.Corners[0]; return c.x * c.x + c.z * c.z; }

        // Our own jump on a community lot without any other, so that the course is this one jump and the town's stay as they are. Parks first, then the biggest lots.
        static WallJump SmeMakeJump(Sim me, WallJump like)
        {
            List<Lot> lots = new List<Lot>();
            foreach (Lot l in LotManager.AllLots)
                if (l != null && l.IsCommunityLot && !l.IsWorldLot && l != me.LotHome && l.GetObjects<HorseJump>().Length == 0) lots.Add(l);
            lots.Sort(delegate(Lot a, Lot b) { bool p = SmePark(a), q = SmePark(b); return p != q ? (p ? -1 : 1) : SmeWide(b).CompareTo(SmeWide(a)); });
            WallJump jump = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as WallJump;
            if (jump == null) return null;
            sSmeThings.Add(jump);
            for (int i = 0; i < lots.Count && i < 12; i++)
            {
                Vector3 mid = lots[i].GetCenterPosition(), side = (lots[i].Corners[0] - mid) * 0.5f;
                for (int k = 0; k < 3; k++)
                {
                    if (!GlobalFunctions.PlaceAtGoodLocation(jump, new World.FindGoodLocationParams(k == 0 ? mid : k == 1 ? mid + side : mid - side), false)) continue;
                    Vector3 run = jump.ForwardVector * 8f;  // ground to ride on before and behind it
                    if (jump.LotCurrent != lots[i] || jump.RoomId != 0 || !SmeOn(lots[i], jump.Position + run) || !SmeOn(lots[i], jump.Position - run)) continue;
                    jump.AddToWorld();
                    HorseJump.HorseJumpPortalComponent way = jump.PortalComponent as HorseJump.HorseJumpPortalComponent;
                    if (way != null) { way.RemovePortals(); way.AddPortals(); }  // they were made where the jump was born, out of the world
                    DiagLine("coursefun: jump on " + lots[i].Name + " (" + lots[i].CommercialLotSubType + ")");
                    return jump;
                }
            }
            return null;
        }

        static string SmeCourseStep(string what, Sim me)
        {
            if (what == "make")
            {
                SmeClean();
                if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "no Pets (EP5); verdict: SETUP";
                WallJump like = null;
                foreach (WallJump j in Sims3.Gameplay.Queries.GetObjects<WallJump>()) if (!j.HasBeenDestroyed) { like = j; break; }
                if (like == null) return "no wall jump to copy; verdict: SETUP";
                sSmeJump = SmeMakeJump(me, like);
                if (sSmeJump == null) return "no room for the copy of the jump on a community lot without jumps; verdict: SETUP";
                SimDescription horse = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
                if (horse == null) return "no horse made; verdict: SETUP";
                Sim rider = SmePut(SmePerson("Ria", CASAgeGenderFlags.YoungAdult), sSmeJump);
                SmeJoin(horse, "Hop");
                Sim mount = rider == null ? null : SmePut(horse, rider);
                if (mount == null) return "rider or horse not placed; verdict: SETUP";
                rider.Motives.MaxEverything();
                mount.Motives.MaxEverything();
                Skill riding = rider.SkillManager.AddElement(SkillNames.Riding);
                if (riding == null) return "no riding skill; verdict: SETUP";
                riding.ForceSkillLevelUp(6);
                // No house is theirs: on their own they would leave as tourists do, in the middle of the test.
                rider.Autonomy.IncrementAutonomyDisabled();
                mount.Autonomy.IncrementAutonomyDisabled();
                if (!SmeNear(rider)) return "the rider's needs cannot be kept running; verdict: SETUP";
                if (rider.TraitManager.HasElement(TraitNames.SocialButterfly)) rider.TraitManager.RemoveElement(TraitNames.SocialButterfly);  // her Social falls faster: the two needs would differ without the course
                Relationship.Get(rider, mount, true).LTR.UpdateLiking(90f);
                sSmeMounts = 1;
                bool taken = SmeMount(rider, mount);
                SmeZero(kSmeCourse);
                return taken ? "ready True" : "the order to mount was refused; verdict: SETUP";
            }
            if (sSmeSaid != null) return sSmeSaid;
            if (sSmePeople.Count < 2) return "make first; verdict: SETUP";
            string r = SmeCourseLook(sSmePeople[0].CreatedSim);
            if (r.IndexOf("verdict:") >= 0) sSmeSaid = r;
            return r;
        }

        static int sSmeMounts;

        static bool SmeMount(Sim rider, Sim mount)
        {
            return rider.InteractionQueue.Add(Sim.Mount.Singleton.CreateInstance(mount, rider, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
        }

        static string SmeCourseLook(Sim rider)
        {
            if (rider == null || rider.HasBeenDestroyed) return "the rider is gone; verdict: SETUP";
            if (sSmeStage == 0)
            {
                if (!rider.IsInRidingPosture)
                {
                    Sim mount = sSmePeople[1].CreatedSim;
                    if (mount == null || mount.HasBeenDestroyed) return "the horse is gone; verdict: SETUP";
                    string now = "not in the saddle, mounts ordered " + sSmeMounts + ", exit reason " + rider.ExitReason + ", she does " + (rider.CurrentInteraction == null ? "nothing" : rider.CurrentInteraction.GetType().Name)
                        + ", the horse " + (mount.CurrentInteraction == null ? "nothing" : mount.CurrentInteraction.GetType().Name) + " " + (mount.Position - rider.Position).Length().ToString("0") + " m away";
                    if (rider.InteractionQueue.Count > 0) return "waiting: " + now;
                    // EA's Mount gives up when the two do not find together: closer, and once more
                    if (sSmeMounts >= 6) return now + "; verdict: SETUP";
                    sSmeMounts++;
                    mount.InteractionQueue.CancelAllInteractions();
                    GlobalFunctions.PlaceAtGoodLocation(rider, new World.FindGoodLocationParams(mount.Position), false);
                    rider.RemoveExitReason(ExitReason.Default);
                    return "waiting: " + now + ", told again " + SmeMount(rider, mount);
                }
                InteractionDefinition course = (InteractionDefinition)sSmeCourse.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
                sSmeRide = course.CreateInstance(sSmeJump, rider, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!rider.InteractionQueue.Add(sSmeRide)) return "the order to ride the course was refused; verdict: SETUP";
                sSmeStage = 1;
                return "waiting: course ordered";
            }
            bool queued = rider.InteractionQueue.HasInteraction(sSmeRide);
            if (sSmeStage == 1)
            {
                if (!queued) return "the course ended before it began, exit reason " + rider.ExitReason + "; verdict: SETUP";
                Sim horse = rider.Posture.Container as Sim;
                if (rider.CurrentInteraction != sSmeRide || horse == null || !horse.IsRouting) return "waiting: course not begun";
                // above 0, where EA ends a ride that gives no Fun for want of Social; a fine view (walls of Into the Future) gives Fun as well
                rider.BuffManager.RemoveElement(BuffNames.SoothingScenery);
                rider.Motives.SetValue(CommodityKind.Fun, 30f);
                rider.Motives.SetValue(CommodityKind.Social, 30f);
                sSmeFun = rider.Motives.GetValue(CommodityKind.Fun);
                sSmeSocial = rider.Motives.GetValue(CommodityKind.Social);
                sSmeSince = SimClock.CurrentTime();
                sSmeStage = 2;
                return "waiting: riding";
            }
            if (sSmeStage == 2)
            {
                float min = SimClock.ElapsedTime(TimeUnit.Minutes, sSmeSince);
                if (!queued) return "the course ended after " + min.ToString("0") + " minutes, exit reason " + rider.ExitReason + "; verdict: SETUP";
                if (min < 15f) return "waiting: riding";
                bool gives = sSmeRide.IsInteractionProvidingSatiableMotive(CommodityKind.Fun), near = rider.Autonomy.IsRunningHighLODSimulation;
                float fun = rider.Motives.GetValue(CommodityKind.Fun), social = rider.Motives.GetValue(CommodityKind.Social);
                float share = (fun - sSmeFun) - (social - sSmeSocial), due = kSmeCourseFun * min / 60f;
                sSmeRead = "riding: the course gives Fun " + gives + ", in " + min.ToString("0") + " minutes Fun " + sSmeFun.ToString("0.0") + " to " + fun.ToString("0.0") + ", Social " + sSmeSocial.ToString("0.0") + " to " + social.ToString("0.0")
                    + ", the course's share " + share.ToString("0.0") + " of " + due.ToString("0.0");
                if (!near || social - sSmeSocial < 1f)
                    return sSmeRead + "; her needs stand still: simulated in full " + near + ", motives on " + AutonomyRestrictions.IsMotiveDecayEnabled(rider) + "; verdict: SETUP";
                bool up = share > due * 0.5f, none = Math.Abs(share) < due * 0.25f;
                sSmeStage = gives && up ? 3 : !gives && none ? 4 : 5;
                rider.InteractionQueue.CancelInteraction(sSmeRide, true);
                return "waiting: course cancelled";
            }
            if (queued) return "waiting: course cancelled";
            bool still = SmeCourseGains(sSmeRide);
            return sSmeRead + "; broken off: the ride ended its gains " + sSmeEnded + ", still running " + still + SmeVerdict(sSmeStage == 4 && !sSmeEnded && !still, sSmeStage == 3 && sSmeEnded && !still);
        }

        public static object CourseFunCheck(string what) { return SmeCheck("coursefun", what, kSmeCourse, SmeCourseStep); }

        // ---- threeromances: force ----

        static DreamNodeInstance SmeWish()
        {
            DreamTree t = DreamsAndPromisesManager.GetTree(0xd75f23e23f4401ebUL);  // the Fate Ball says no to true love
            if (t != null)
                foreach (DreamNodeInstanceBase b in t.Nodes)
                {
                    DreamNodeInstance d = b as DreamNodeInstance;
                    if (d != null && d.PrimitiveId == kSmeRomances && d.Primitive != null) return d;
                }
            return null;
        }

        // EA's own retest of promised wishes; true when it counts the wish as fulfilled.
        static bool SmeFulfilled(Sim owner, DreamNodeInstance wish, out bool open)
        {
            DreamsAndPromisesManager m = W86TestManager(owner);
            ActiveDreamNode n = ActiveDreamNode.CreateNodeForPotentialStartTesting(owner, wish);
            ((ActiveDreamNode[])sW86MPromise.GetValue(m))[1] = n;
            sLtwRetestFlag.SetValue(m, true);
            List<ActiveNodeBase> timeout = new List<ActiveNodeBase>(), completed = new List<ActiveNodeBase>();
            ((SmeRetest)Bind(typeof(SmeRetest), m, typeof(DreamsAndPromisesManager).GetMethod("RetestVisibleNodes", kInstAll)))(timeout, completed);
            open = !timeout.Contains(n) && W86Promised(m, n);
            n.RemoveListenerFromTracker();
            return completed.Contains(n);
        }

        static string SmeWishStep(string what, Sim me)
        {
            SmeClean();
            DreamNodeInstance wish = SmeWish();
            if (wish == null) return "the wish is not in this game (Supernatural not installed?); verdict: SETUP";
            try
            {
                Sim owner = SmePut(SmePerson("Romy", CASAgeGenderFlags.Adult), me);
                if (owner == null) return "the Sim was not made; verdict: SETUP";
                FieldInfo romance = typeof(Relationship).GetField("RomanceVisibilityState", kInstAll);
                int romances = 0;
                bool two = false, three = false, open = false, open2 = false;
                SmeZero(kSmeWish);
                for (int i = 1; i <= 3; i++)
                {
                    Relationship r = Relationship.Get(owner.SimDescription, SmePerson("Love" + i, CASAgeGenderFlags.Adult), true);
                    r.LTR.ForceChangeState(LongTermRelationshipTypes.RomanticInterest);
                    if (romance.GetValue(r) == null) romance.SetValue(r, Activator.CreateInstance(typeof(RomanceVisibilityState), kInstAll, null, new object[] { r }, null));
                    if (r.AreRomantic()) romances++;
                    if (i == 2) two = SmeFulfilled(owner, wish, out open2);
                }
                three = SmeFulfilled(owner, wish, out open);
                string line = "wish for " + wish.InputNumber + " romances, the Sim has " + romances + "; fulfilled with two " + two + ", with three " + three;
                if (romances != 3 || wish.InputNumber != 3 || !open2 || !open) return line + ", wish kept " + open2 + "/" + open + "; verdict: SETUP";
                return line + SmeVerdict(!two && !three, !two && three);
            }
            finally { SmeClean(); }
        }

        public static object ThreeRomancesCheck(string what) { return SmeCheck("threeromances", what, kSmeWish, SmeWishStep); }
    }
}

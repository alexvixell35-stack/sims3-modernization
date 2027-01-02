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
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using ChildSleep = Sims3.Gameplay.ActorSystems.Children.Sleep;
using GameSpeed = Sims3.SimIFace.Gameflow.GameSpeed;

namespace Ts3Fixes
{
    // Harness check of RestGear.cs (docs/12744). "make" makes this check's own Sims, "force" runs the game's own code and reads the outcome, "clean" takes everything away.
    // Both run in a task of their own: ask the same word again until the answer is there. What belongs to the family (selected Sim, speed, list of households, the town's name)
    // is changed for one call at most and put back.
    public static partial class Fixes
    {
        delegate string RgxStep(string what);
        delegate bool RgxTest();
        delegate SimDescription RgxNewCrew(Lot lot);
        delegate void RgxVoid();
        delegate int RgxLikes(SimDescription d);

        static readonly List<SimDescription> sRgxMade = new List<SimDescription>();
        static readonly List<GameObject> sRgxThings = new List<GameObject>();
        static Household sRgxFamily, sRgxRivals;
        static string sRgxSaid = "", sRgxAsked = "";
        static bool sRgxBusy;

        static object RgxCheck(string sw, string what, int slot, RgxStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sRgxBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                return head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            }
            if (sRgxAsked == key) return head + sRgxSaid;  // asked again: the same answer
            sRgxBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { sRgxSaid = RgxRun(what, slot, step); sRgxAsked = key; DiagLine(head + sRgxSaid); }
                finally { sRgxBusy = false; }
            }));
            return head + "running";
        }

        static string RgxRun(string what, int slot, RgxStep step)
        {
            try
            {
                if (what == "clean" || what == "make")
                {
                    string gone = RgxClean();
                    if (what == "clean") return gone;
                }
                else for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                return step(what);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { return "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
        }

        static string RgxClean()
        {
            string bad = "";
            int n = sRgxMade.Count + sRgxThings.Count;
            foreach (SimDescription d in sRgxMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (Firefighter.Instance != null && d.CreatedByService == Firefighter.Instance) Firefighter.Instance.EndService(d);
                    if (s != null && !s.HasBeenDestroyed) { sRgxCharging.Remove(s.ObjectId); s.UnParent(); s.Destroy(); }
                    if (d.Household != null) d.Household.Remove(d);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            foreach (GameObject g in sRgxThings)
                try { if (g != null && !g.HasBeenDestroyed) g.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " thing " + e.GetType().Name; }
            sRgxMade.Clear(); sRgxThings.Clear();
            sRgxFamily = null; sRgxRivals = null; sRgxSaid = ""; sRgxAsked = "";
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // The Sims of this check only: a household of their own without a home, no free will.
        static SimDescription RgxJoin(SimDescription d, string first, bool rival)
        {
            if (d == null) return null;
            if (!rival && sRgxFamily == null) { sRgxFamily = Household.Create(); sRgxFamily.Name = "Restgear"; }
            if (rival && sRgxRivals == null) { sRgxRivals = Household.Create(); sRgxRivals.Name = "Restgear Two"; }
            d.FirstName = first;
            d.LastName = "Restgear";
            (rival ? sRgxRivals : sRgxFamily).Add(d);
            sRgxMade.Add(d);
            return d;
        }

        static SimDescription RgxPerson(string first, CASAgeGenderFlags age, bool rival) { return RgxJoin(Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), first, rival); }
        static SimDescription RgxBot(string first, RobotForms form, bool rival) { return RgxJoin(OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, form), first, rival); }

        static Sim RgxBorn(SimDescription d, Vector3 near)
        {
            if (d == null) return null;
            Sim s = d.Instantiate(near);
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.Motives.MaxEverything();
            Vector3 pos = near, fwd = Vector3.UnitZ;
            if (GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd)) { s.SetPosition(pos); s.SetForward(fwd); }
            return s;
        }

        static Sim RgxSim(string first)
        {
            foreach (SimDescription d in sRgxMade) if (d.FirstName == first) return d.CreatedSim;
            return null;
        }

        static Lot RgxHome() { Sim s = Sim.ActiveActor; return s == null ? null : s.LotHome; }

        // Waits in this check's own task, at most so many seconds of the clock on the wall.
        static bool RgxWait(int seconds, RgxTest done)
        {
            int start = System.Environment.TickCount;
            while (!done())
            {
                if (System.Environment.TickCount - start > seconds * 1000) return false;
                Simulator.Sleep(1u);
            }
            return true;
        }

        static void RgxStop(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            InteractionInstance i = s.CurrentInteraction;
            if (i != null) s.AddExitReason(ExitReason.CanceledByScript);
            RgxWait(30, delegate { return s.HasBeenDestroyed || s.CurrentInteraction == null; });
        }

        // ---- cribrest: a toddler sleeps in a crib, on the floor and in a tower ----

        static Crib RgxCrib()
        {
            Lot l = RgxHome();
            if (l != null) foreach (Crib c in l.GetObjects<Crib>()) if (c.IsEmpty()) return c;
            return null;
        }

        // The need is set just below EA's trigger (94 to 100) and then into it, while the order runs. -1: no moodlet, -3: awake.
        static int RgxRestOf(Sim s)
        {
            s.BuffManager.RemoveElement(BuffNames.WellRested);
            s.Motives.SetValue(CommodityKind.Energy, 90f);
            if (s.BuffManager.HasElement(BuffNames.WellRested)) return -2;  // not yet rested: nothing may come
            s.Motives.SetValue(CommodityKind.Energy, 94.5f);
            if (!s.IsSleeping) return -3;
            // EA's own step from the need to the moodlet, asked at once: for a Sim far from the camera the game fills the needs in another way and never takes it
            s.Motives.GetMotive(CommodityKind.Energy).UpdateMotiveBuffs(s, CommodityKind.Energy, 94);
            BuffInstance b = s.BuffManager.GetElement(BuffNames.WellRested);
            return b == null ? -1 : b.mEffectValue;
        }

        static bool RgxFallAsleep(Sim kid)
        {
            kid.Motives.MaxEverything();
            kid.Motives.SetValue(CommodityKind.Energy, 40f);
            InteractionInstance i = ChildSleep.Singleton.CreateInstance(kid, kid, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            return kid.InteractionQueue.Add(i) && RgxWait(40, delegate { return kid.IsSleeping && kid.CurrentInteraction is ChildSleep; });
        }

        static void RgxLay(Sim kid, Crib crib)
        {
            StateMachineClient smc = StateMachineClient.Acquire(kid, "Crib");  // EA's own machine, in the state after the child was put down
            smc.SetActor("y", kid);
            smc.SetActor("crib", crib);
            crib.AddToUseList(kid);
            kid.SetPosition(crib.GetPositionOfSlot(Slot.ContainmentSlot_1));
            kid.SetForward(crib.GetForwardOfSlot(Slot.ContainmentSlot_1));
            smc.EnterState("y", "InCrib");
            kid.Posture = new Crib.InCribPosture(kid, crib, smc);
        }

        static string RgxRestStep(string what)
        {
            Crib crib = RgxCrib();
            if (what == "make")
            {
                if (crib == null) return "no empty crib on the home lot, ready False";
                Sim k = RgxBorn(RgxPerson("Kid", CASAgeGenderFlags.Toddler, false), crib.Position), nan = RgxBorn(RgxPerson("Nan", CASAgeGenderFlags.YoungAdult, false), crib.Position);
                // No tower is sold for a home lot, and nobody has to walk to it: the class with another model, unseen.
                ResortTower made = GlobalFunctions.CreateObjectOutOfWorld("FishBowl", "Sims3.Gameplay.Objects.RabbitHoles.SmallTower", null) as ResortTower;
                if (made != null) { sRgxThings.Add(made); made.SetHiddenFlags(HiddenFlags.Everything); made.SetPosition(crib.Position); }
                return "crib True, toddler " + (k != null) + ", tower " + (made != null) + ", somebody to carry it " + (nan != null) + ", ready " + (k != null && nan != null && made != null);
            }
            Sim kid = RgxSim("Kid");
            ResortTower tower = sRgxThings.Count == 0 ? null : sRgxThings[0] as ResortTower;
            if (crib == null || kid == null || tower == null || tower.LotCurrent == null) return "crib " + (crib != null) + ", toddler " + (kid != null) + ", tower on a lot " + (tower != null && tower.LotCurrent != null) + "; verdict: SETUP";
            RgxLay(kid, crib);
            bool asleep = RgxFallAsleep(kid), inCrib = kid.Posture != null && kid.Posture.Container == crib;
            if (!asleep || !inCrib) return "asleep " + asleep + ", in the crib " + inCrib + "; verdict: SETUP";
            int own = crib.WellRestedScore, bed = RgxRestOf(kid);
            RgxStop(kid);
            crib.RemoveFromUseList(kid);
            kid.Posture = null;
            if (!RgxFallAsleep(kid)) return "crib " + bed + ", asleep on the floor False; verdict: SETUP";
            int floor = RgxRestOf(kid);
            RgxStop(kid);
            InteractionInstance night = ResortTower.CarriedTurnInForTheNight.SingletonRS.CreateInstance(tower, kid, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            kid.Motives.SetValue(CommodityKind.Energy, 40f);
            Lot town = null;  // the order is allowed on community lots only
            foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot) { town = l; break; }
            if (town == null) return "no community lot; verdict: SETUP";
            tower.SetPosition(town.EntryPoint());
            Sim nan2 = RgxSim("Nan");
            if (nan2 == null) return "nobody to carry the toddler; verdict: SETUP";
            nan2.SetPosition(town.EntryPoint());
            kid.SetPosition(town.EntryPoint());
            ChildUtils.CarryChild(nan2, kid, false);  // and for a carried child only
            RgxWait(5, delegate { return kid.LotCurrent == town && tower.LotCurrent == town; });
            if (!kid.InteractionQueue.Add(night) || !RgxWait(40, delegate { return kid.IsSleeping && kid.CurrentInteraction is ResortTower.CarriedTurnInForTheNight; }))
                return "crib " + bed + ", floor " + floor + ", tower on a community lot " + (tower.LotCurrent == town) + ", toddler there " + (kid.LotCurrent == town) + ", carried " + (kid.Posture is BeingCarriedPosture) + ", asleep in the tower False; verdict: SETUP";
            string rooms = "";
            object was = sRgxQuality.GetValue(tower);
            for (ushort q = 0; q < 3; q++) { sRgxQuality.SetValue(tower, q); rooms += (q == 0 ? "" : "/") + RgxRestOf(kid); }
            sRgxQuality.SetValue(tower, was);
            RgxStop(kid);
            // the adult's order is only asked for its strength, not run: it needs a resort
            InteractionInstance grown = ResortTower.TurnInForTheNight.Singleton.CreateInstance(tower, nan2, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            string verdict = bed == own && floor == -1 && rooms == "10/20/30" ? "FIXED" : bed == -1 && floor == -1 && rooms == "-1/-1/-1" ? "BROKEN" : "MIXED";
            return "Well Rested (-1 none): crib " + bed + " of " + own + ", floor " + floor + ", tower by room " + rooms + "; adult's order in the cheap room " + RgxStrength(nan2, grown) + "; verdict: " + verdict;
        }

        // ---- plumbotnight: a real charge; the family that counts is the test's own for the length of a few calls ----

        static BotChargingStation RgxStation()
        {
            Lot l = RgxHome();
            if (l != null) foreach (BotChargingStation b in l.GetObjects<BotChargingStation>()) if (!b.InUse) return b;
            return null;
        }

        static GameSpeed RgxNow() { return Sims3.Gameplay.Gameflow.CurrentGameSpeed; }

        static void RgxSpeed(GameSpeed s, bool raised)
        {
            if (RgxNow() != s) Sims3.Gameplay.Gameflow.SetGameSpeed(s, Sims3.Gameplay.Gameflow.SetGameSpeedContext.Gameplay);
            sRgxRaised.SetValue(null, raised);
        }

        static string RgxNightStep(string what)
        {
            BotChargingStation at = RgxStation();
            if (what == "make")
            {
                if (at == null) return "no free charging station on the home lot, ready False";
                Sim h = RgxBorn(RgxPerson("Ann", CASAgeGenderFlags.YoungAdult, false), at.Position), b = RgxBorn(RgxBot("Bolt", RobotForms.Humanoid, false), at.Position);
                return "station True, Sim " + (h != null) + ", Plumbot " + (b != null && b.IsEP11Bot) + ", ready " + (h != null && b != null && b.IsEP11Bot);
            }
            Sim ann = RgxSim("Ann"), bot = RgxSim("Bolt");
            if (at == null || ann == null || bot == null) return "station " + (at != null) + ", Sim " + (ann != null) + ", Plumbot " + (bot != null) + "; verdict: SETUP";
            bot.Motives.SetValue(CommodityKind.BatteryPower, -60f);
            InteractionInstance order = BotChargingStation.Recharge.Singleton.CreateInstance(at, bot, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            bool taken = bot.InteractionQueue.Add(order);
            if (!taken || !RgxWait(120, delegate { return RgxCharges(bot); })) return "order taken " + taken + ", charging False; verdict: SETUP";
            FieldInfo one = typeof(PlumbBob).GetField("sSingleton", kRgxAll), sel = typeof(PlumbBob).GetField("mSelectedActor", kRgxAll), home = typeof(Household).GetField("mLotHome", kRgxAll);
            object plumb = one == null ? null : one.GetValue(null);
            if (plumb == null || sel == null || home == null) return "selected Sim can be lent False; verdict: SETUP";
            return RgxNightRun(at, ann, bot, order, plumb, sel, home);
        }

        // No sleep in here: the player's family is set aside for these calls only.
        static string RgxNightRun(BotChargingStation at, Sim ann, Sim bot, InteractionInstance order, object plumb, FieldInfo sel, FieldInfo home)
        {
            object selWas = sel.GetValue(plumb), raisedWas = sRgxRaised.GetValue(null);
            Lot lot = RgxHome();
            GameSpeed speedWas = RgxNow();
            bool all, awake, night, begins, kept, keptEnd, keptQueue, ends, over = false;
            try
            {
                sel.SetValue(plumb, ann);
                home.SetValue(ann.Household, lot);
                sRgxSleeping.SetValue(ann, true);
                // the premise: with both asleep for EA the night goes fast, with the Plumbot up it does not
                sRgxSleeping.SetValue(bot, true);
                RgxSpeed(GameSpeed.Normal, false); LotManager.SetAutoGameSpeed(); all = RgxNow() == GameSpeed.Triple;
                sRgxSleeping.SetValue(bot, false);
                sRgxCharging.Remove(bot.ObjectId);
                RgxSpeed(GameSpeed.Normal, false); LotManager.SetAutoGameSpeed(); awake = RgxNow() == GameSpeed.Normal;
                if (!all || !awake) return "speed 3 with everybody asleep " + all + ", speed 1 with the Plumbot up " + awake + "; verdict: SETUP";
                // the first look at the battery is where the charge begins
                RgxSpeed(GameSpeed.Double, false); at.SetBatteryDisplay(bot); kept = RgxNow() == GameSpeed.Double;
                sRgxCharging.Remove(bot.ObjectId);
                RgxSpeed(GameSpeed.Normal, false); at.SetBatteryDisplay(bot); begins = RgxNow() == GameSpeed.Triple;
                // somebody else falls asleep while the Plumbot charges
                RgxSpeed(GameSpeed.Normal, false); LotManager.SetAutoGameSpeed(); night = RgxNow() == GameSpeed.Triple;
                // a second order that never began is taken out of the queue: the charge and the fast night go on
                InteractionInstance second = BotChargingStation.Recharge.Singleton.CreateInstance(at, bot, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (second.StandardEntryCalled || !order.StandardEntryCalled || !sRgxCharging.Contains(bot.ObjectId)) return "only the first order has begun False; verdict: SETUP";
                RgxSpeed(GameSpeed.Triple, true); second.Cleanup(); keptQueue = RgxNow() == GameSpeed.Triple && sRgxCharging.Contains(bot.ObjectId);
                // EA's clean-up of the order, as at its end
                over = true;
                RgxSpeed(GameSpeed.Double, true); order.Cleanup(); keptEnd = RgxNow() == GameSpeed.Double;
                if (!sRgxCharging.Contains(bot.ObjectId)) sRgxCharging.Add(bot.ObjectId);
                RgxSpeed(GameSpeed.Triple, true); order.Cleanup(); ends = RgxNow() == GameSpeed.Normal;
            }
            finally
            {
                sRgxSleeping.SetValue(ann, false);
                sRgxSleeping.SetValue(bot, false);
                home.SetValue(ann.Household, null);
                sel.SetValue(plumb, selWas);
                RgxSpeed(speedWas, (bool)raisedWas);
                // EA's Run cannot go on after the clean-up (its balloons are gone), so the Plumbot goes at once; "make" brings a new one
                if (over) { sRgxCharging.Remove(bot.ObjectId); bot.UnParent(); bot.Destroy(); }
            }
            string verdict = !kept || !keptEnd || !keptQueue ? "MIXED" : night && begins && ends ? "FIXED" : !night && !begins && !ends ? "BROKEN" : "MIXED";
            return "Plumbot up: speed 1 True; charging: speed 3 when the last one falls asleep " + night + ", when the charge begins " + begins + ", speed 1 when it ends " + ends + "; speed 2 of the player kept "
                + (kept && keptEnd) + ", speed 3 kept when a waiting order is cancelled " + keptQueue + "; verdict: " + verdict;
        }

        // ---- widgetstart: a wait that is lost in a nested call, as in a load ----

        static readonly string[] kRgxMachinesOff = { "Widgets", "AncientPortal", "HayBaleScatter", "sphinx", "SoulpeaceStatue", "PlayJuicePong", "BirdCapture", "SandsOfUnderstanding" };
        static readonly string[] kRgxMachinesOn = { "AppleBobbingTank", "MagicBroomArena", "MeteorMagnet", "PanguAxe", "HorseshoeCourt", "FloorSwitch", "gemCutter", "CERemote" };
        static uint sRgxDriver;

        static ScriptCore.SACS RgxSacs() { return AppDomain.CurrentDomain.GetData("SacsProxy") as ScriptCore.SACS; }
        static bool RgxGood(uint driver) { return driver != 0u && driver < kRgxNoWait; }

        // Public for MethodBase.Invoke: inside such a call the game cannot let a task wait.
        public static void RgxAskDriver(ulong host, string name)
        {
            sRgxDriver = RgxSacs().AcquireDriver(true, new ObjectGuid(host), new ResourceKey(ResourceUtils.HashString64(name), 47570707u, 0u), (int)AnimationPriority.kAPDefault);
        }

        static void RgxLetGo() { if (RgxGood(sRgxDriver)) RgxSacs().ReleaseDriver(sRgxDriver); sRgxDriver = 0u; }

        static string RgxStartStep(string what)
        {
            if (what == "make") { Sim s = RgxBorn(RgxPerson("Ivy", CASAgeGenderFlags.YoungAdult, false), RgxHome().EntryPoint()); return "Sim " + (s != null) + ", ready " + (s != null); }
            Sim ivy = RgxSim("Ivy");
            if (ivy == null || RgxSacs() == null) return "Sim " + (ivy != null) + ", state machines " + (RgxSacs() != null) + "; verdict: SETUP";
            MethodInfo nested = typeof(Fixes).GetMethod("RgxAskDriver", kRgxAll);
            int[] c = PatchCounters();
            string loaded = "", name = null;
            uint answer = 0u;
            foreach (string n in ShortcutOn("widgetstart") ? kRgxMachinesOn : kRgxMachinesOff)
            {
                sRgxDriver = 0u;
                int seen = c[kRgxStart] + c[kRgxStart + 1] + c[kRgxStart + 2];
                nested.Invoke(null, new object[] { ivy.ObjectId.Value, n });
                answer = sRgxDriver;
                bool lost = RgxLostWait(answer) || c[kRgxStart] + c[kRgxStart + 1] + c[kRgxStart + 2] != seen;
                RgxLetGo();
                if (lost) { name = n; break; }
                loaded += " " + n + (RgxGood(answer) ? "" : " (" + answer + ")");  // in use before, or not there without its pack
            }
            if (name == null) return "no file was new in this game, loaded already or missing:" + loaded + "; verdict: SETUP";
            RgxWait(3, delegate { return false; });  // the load that was asked for first comes in
            object late = RgxSacs().GetCallbackResult();
            if (late is uint && (uint)late != answer && RgxGood((uint)late)) RgxSacs().ReleaseDriver((uint)late);  // and brings a state machine nobody uses
            // the ordinary ways: a file that is there is asked for once
            int before = c[kRgxStart] + c[kRgxStart + 1] + c[kRgxStart + 2];
            bool again = true;
            for (int i = 0; i < 20; i++) { nested.Invoke(null, new object[] { ivy.ObjectId.Value, name }); again &= RgxGood(sRgxDriver); RgxLetGo(); }
            int extra = c[kRgxStart] + c[kRgxStart + 1] + c[kRgxStart + 2] - before;
            bool got = RgxGood(answer);
            return "new file " + name + ": the wait was lost True, state machine there " + got + "; loaded: there 20 times of 20 " + again + ", asked twice " + extra + "; not new:" + (loaded.Length == 0 ? " none" : loaded)
                + "; verdict: " + (!again || extra != 0 ? "MIXED" : got ? "FIXED" : "BROKEN");
        }

        // ---- robotfire: EA's own making of a firefighter, once here and once as in Oasis Landing ----

        static SimDescription RgxCrew(Firefighter crew, WorldName world, string first)
        {
            MethodInfo make = typeof(Service).GetMethod("CreateNewNPCForPool", kRgxAll, null, new Type[] { typeof(Lot) }, null);
            WorldName was = GameUtils.CheatOverrideCurrentWorld;
            SimDescription d;
            GameUtils.CheatOverrideCurrentWorld = world;
            try { d = ((RgxNewCrew)Bind(typeof(RgxNewCrew), crew, make))(null); }
            finally { GameUtils.CheatOverrideCurrentWorld = was; }
            if (d != null) { d.FirstName = first; sRgxMade.Add(d); }
            return d;
        }

        static bool RgxImmune(SimDescription d) { return d.TraitManager.HasElement(TraitNames.ImmuneToFire); }

        static string RgxFireStep(string what)
        {
            Firefighter crew = Firefighter.Instance;
            if (what == "make") return "fire service " + (crew != null) + ", ready " + (crew != null);
            if (crew == null) return "no fire service; verdict: SETUP";
            SimDescription man = RgxCrew(crew, GameUtils.CheatOverrideCurrentWorld, "Hal"), bot = RgxCrew(crew, WorldName.FutureWorld, "Hose");
            if (man == null || bot == null || man.IsEP11Bot || !bot.IsEP11Bot || !RgxImmune(man))
                return "human made " + (man != null && !man.IsEP11Bot) + ", immune " + (man != null && RgxImmune(man)) + ", robot made " + (bot != null && bot.IsEP11Bot) + "; verdict: SETUP";
            bool made = RgxImmune(bot);
            bot.TraitManager.RemoveElement(TraitNames.ImmuneToFire);  // a robot from an older save, waiting in the pool
            if (RgxImmune(bot)) return "trait could be taken away False; verdict: SETUP";
            crew.AddSimToPool(bot);
            ((RgxVoid)Bind(typeof(RgxVoid), crew, typeof(Service).GetMethod("RemoveInvalidSimDescriptionsFromPoolOnWorldLoad", kRgxAll)))();
            bool pool = false;
            foreach (SimDescription d in crew.Pool) pool |= d == bot;
            bool loaded = RgxImmune(bot);
            return "immune to fire: human True, new robot " + made + ", robot of an older save " + loaded + ", still in the pool " + pool + "; flames take " + Sims3.Gameplay.TuningValues.TraitTuning.ImmuneToFireTraitExtinguishFireSpeedMultiplier
                + " of the time with it; verdict: " + (!pool ? "MIXED" : made && loaded ? "FIXED" : !made && !loaded ? "BROKEN" : "MIXED");
        }

        // ---- footballbot: EA's draw among two test Sims, and a stored rival ----

        static int RgxSame(SimDescription d) { return 1; }

        static int RgxDraws(SimDescription player, List<Household> among, Delegate likes, SimDescription wanted)
        {
            MethodInfo find = sRgxCup.GetMethod("FindSuitableOpponent", kRgxAll);
            int n = 0;
            for (int i = 0; i < 200; i++) if (find.Invoke(null, new object[] { player, among, null, likes }) == wanted) n++;
            return n;
        }

        static string RgxBallStep(string what)
        {
            if (what == "make")
            {
                Vector3 at = RgxHome().EntryPoint();
                Sim p = RgxBorn(RgxPerson("Pele", CASAgeGenderFlags.YoungAdult, false), at), r = RgxBorn(RgxPerson("Rita", CASAgeGenderFlags.YoungAdult, true), at), h = RgxBorn(RgxBot("Hover", RobotForms.Hovering, true), at);
                bool ok = p != null && r != null && h != null && RgxHovers(h.SimDescription);
                return "player " + (p != null) + ", rival " + (r != null) + ", hovering Plumbot " + (h != null && RgxHovers(h.SimDescription)) + ", ready " + ok;
            }
            Sim pele = RgxSim("Pele"), rita = RgxSim("Rita"), bot = RgxSim("Hover");
            if (pele == null || rita == null || bot == null) return "player " + (pele != null) + ", rival " + (rita != null) + ", Plumbot " + (bot != null) + "; verdict: SETUP";
            Athletic skill = pele.SkillManager.AddElement(SkillNames.Athletic) as Athletic;
            Type likes = sRgxCup == null ? null : sRgxCup.GetNestedType("GetAffinity", kRgxAll);
            MethodInfo own = typeof(Athletic).GetMethod("GetAffinity", kRgxAll);
            if (skill == null || likes == null || own == null) return "skill " + (skill != null) + ", draw " + (likes != null && own != null) + "; verdict: SETUP";
            List<Household> ours = new List<Household>();
            ours.Add(sRgxFamily); ours.Add(sRgxRivals);
            SimDescription b = bot.SimDescription, next = null;
            int ball = RgxDraws(pele.SimDescription, ours, Bind(likes, skill, own), b), person = RgxDraws(pele.SimDescription, ours, Bind(likes, skill, own), rita.SimDescription),
                chess = RgxDraws(pele.SimDescription, ours, Delegate.CreateDelegate(likes, typeof(Fixes).GetMethod("RgxSame", kRgxAll)), b);
            bool known;
            List<Household> town = Household.sHouseholdList;  // EA raises the skill of whom it draws: only test Sims for this call
            try
            {
                Household.sHouseholdList = ours;
                sRgxRival.SetValue(skill, b.SimDescriptionId);
                known = SimDescription.Find(b.SimDescriptionId) == b;
                next = skill.GetSoccerOpponent();
            }
            finally { Household.sHouseholdList = town; }
            if (!known || person == 0 || chess == 0) return "stored rival is found " + known + ", the other one drawn " + person + ", Plumbot drawn for chess " + chess + "; verdict: SETUP";
            bool stuck = next == b, changed = next == rita.SimDescription;
            return "200 draws: hovering Plumbot for football " + (ball > 0 ? "yes" : "never") + ", for chess yes; stored as rival: " + (stuck ? "stays" : changed ? "replaced" : "nobody")
                + "; verdict: " + (ball == 0 && changed ? "FIXED" : ball > 0 && stuck ? "BROKEN" : "MIXED");
        }

        public static object CribRestCheck(string what) { return RgxCheck("cribrest", what, kRgxRest, RgxRestStep); }
        public static object PlumbotNightCheck(string what) { return RgxCheck("plumbotnight", what, kRgxNight, RgxNightStep); }
        public static object WidgetStartCheck(string what) { return RgxCheck("widgetstart", what, kRgxStart, RgxStartStep); }
        public static object RobotFireCheck(string what) { return RgxCheck("robotfire", what, kRgxFire, RgxFireStep); }
        public static object FootballBotCheck(string what) { return RgxCheck("footballbot", what, kRgxBall, RgxBallStep); }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using ChildSleep = Sims3.Gameplay.ActorSystems.Children.Sleep;
using GameSpeed = Sims3.SimIFace.Gameflow.GameSpeed;

namespace Ts3Fixes
{
    // Five bugs of the game with sleep, Plumbots and state machines (docs/12744). All on by default; would / done / errors in the first three slots of ten.
    //   cribrest     [124530-124532] a full night in a crib or a resort tower gives Well Rested
    //   plumbotnight [124540-124542] a Plumbot on the charging station does not keep the night slow
    //   widgetstart  [124550-124552] a state machine whose load could not wait is asked for once more, without waiting
    //   robotfire    [124560-124562] robot firefighters get the trait of the human ones
    //   footballbot  [124570-124572] a hovering Plumbot is never the ranked football rival
    public static partial class Fixes
    {
        const int kRgxRest = 124530, kRgxNight = 124540, kRgxStart = 124550, kRgxFire = 124560, kRgxBall = 124570;
        const BindingFlags kRgxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        delegate bool RgxShouldAdd(BuffManager bm, MoodAxis axis, int mood);

        static readonly MethodInfo sRgxBuffBase = typeof(Buff).GetMethod("ShouldAdd", kRgxAll);
        static readonly FieldInfo sRgxQuality = typeof(ResortTower).GetField("mQuality", kRgxAll), sRgxSleeping = typeof(Sim).GetField("mIsSleeping", kRgxAll),
            sRgxRaised = typeof(LotManager).GetField("sAutoGameSpeedEnabled", kRgxAll), sRgxRival = typeof(Athletic).GetField("mSoccerOpponent", kRgxAll);
        static readonly Type sRgxCup = typeof(Athletic).Assembly.GetType("Sims3.Gameplay.Skills.TournamentManagement");
        static readonly PropertyInfo sRgxDrawn = RgxDrawnSim();

        static PropertyInfo RgxDrawnSim()
        {
            Type t = typeof(Athletic).Assembly.GetType("Sims3.Gameplay.Skills.WeightedAffinity");
            return t == null ? null : t.GetProperty("ChallengerSim", kRgxAll);
        }

        static bool RgxHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplyRestGear()
        {
            if (RgxHave("cribrest", sRgxBuffBase, "Buff.ShouldAdd") && RgxHave("cribrest", sRgxQuality, "ResortTower.mQuality"))
            {
                Patch(typeof(BuffWellRested), "ShouldAdd", new Type[] { typeof(BuffManager), typeof(MoodAxis), typeof(int) }, typeof(RgxRestHook), "ShouldHook", "ShouldOrig");
                Patch(typeof(BuffWellRested), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(RgxRestHook), "AddHook", "AddOrig");
            }
            if (RgxHave("plumbotnight", sRgxSleeping, "Sim.mIsSleeping") && RgxHave("plumbotnight", sRgxRaised, "LotManager.sAutoGameSpeedEnabled"))
            {
                Patch(typeof(LotManager), "SetAutoGameSpeed", new Type[] { typeof(ServiceType) }, typeof(RgxSpeedHook), "SpeedHook", "SpeedOrig");
                Patch(typeof(BotChargingStation), "SetBatteryDisplay", new Type[] { typeof(Sim) }, typeof(RgxStationHook), "ShowHook", "ShowOrig");
                Patch(typeof(BotChargingStation.Recharge), "Cleanup", Type.EmptyTypes, typeof(RgxRechargeHook), "CleanHook", "CleanOrig");
            }
            Patch(typeof(ScriptCore.SACS), "AcquireDriver", new Type[] { typeof(bool), typeof(ObjectGuid), typeof(ResourceKey), typeof(int) }, typeof(RgxDriverHook), "AskHook", "AskOrig");
            Patch(typeof(Firefighter), "SetServiceNPCProperties", new Type[] { typeof(SimDescription) }, typeof(RgxCrewHook), "PropsHook", "PropsOrig");
            Patch(typeof(Service), "RemoveInvalidSimDescriptionsFromPoolOnWorldLoad", Type.EmptyTypes, typeof(RgxPoolHook), "LoadHook", "LoadOrig");
            if (RgxHave("footballbot", sRgxCup, "TournamentManagement") && RgxHave("footballbot", sRgxDrawn, "WeightedAffinity.ChallengerSim") && RgxHave("footballbot", sRgxRival, "Athletic.mSoccerOpponent"))
            {
                Patch(sRgxCup, "GetWeightedOpponents", typeof(RgxDrawHook), "DrawHook", "DrawOrig");
                Patch(typeof(Athletic), "GetSoccerOpponent", Type.EmptyTypes, typeof(RgxRivalHook), "RivalHook", "RivalOrig");
            }
        }

        static void RgxError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 3) DiagLine(sw + " error: " + e.GetType().Name + " " + e.Message);
        }

        // ---- cribrest. BuffWellRested takes only orders with EA's mark for sleeping (ISleeping). The sleep of babies and toddlers and the two orders of the resort tower
        // lack it, although EA has a number for each crib and calls a stage of the tower "Well Rested". The moodlet's own number is 0, so the strength is set here.

        // 10, 20, 30 for the three room qualities: what cheap, middle and dear beds give.
        internal static int RgxRoomStrength(int quality) { return quality <= 0 ? 10 : quality == 1 ? 20 : 30; }

        // The strength for a Sim who sleeps in one of these orders, 0 for everybody else. The same child's order also runs on the floor: no crib, nothing.
        static int RgxStrength(Sim s, InteractionInstance i)
        {
            if (i is ChildSleep)
            {
                ICrib crib = s.Posture == null ? null : s.Posture.Container as ICrib;
                return crib == null ? 0 : crib.WellRestedScore;
            }
            if (i is ResortTower.TurnInForTheNight || i is ResortTower.CarriedTurnInForTheNight)
            {
                ResortTower t = i.Target as ResortTower;
                return t == null ? 0 : RgxRoomStrength((ushort)sRgxQuality.GetValue(t));
            }
            return 0;
        }

        static int RgxRested(BuffManager bm)
        {
            Sim s = bm.Actor;
            if (s == null || !s.IsSleeping || !s.IsHuman || s.SimDescription.IsMummy) return 0;
            return RgxStrength(s, s.CurrentInteraction);
        }

        public class RgxRestHook
        {
            public bool ShouldHook(BuffManager bm, MoodAxis axis, int mood)
            {
                if (ShouldOrig(bm, axis, mood)) return true;
                try
                {
                    if (RgxRested(bm) == 0 || !((RgxShouldAdd)Bind(typeof(RgxShouldAdd), this, sRgxBuffBase))(bm, axis, mood)) return false;
                    if (ShortcutOn("cribrest")) return true;
                    PatchCounters()[kRgxRest]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RgxError("cribrest", kRgxRest, e); }
                return false;
            }
            public bool ShouldOrig(BuffManager bm, MoodAxis axis, int mood) { return false; }  // BuffWellRested.ShouldAdd

            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                try
                {
                    int strength = RgxRested(bm);
                    if (strength != 0 && ShortcutOn("cribrest"))
                    {
                        bi.mEffectValue = strength;  // only the number: AddBuff adds it to the mood right after this
                        PatchCounters()[kRgxRest + 1]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RgxError("cribrest", kRgxRest, e); }
                AddOrig(bm, bi, travelReaddition);
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }  // BuffWellRested.OnAddition
        }

        // ---- plumbotnight. LotManager.SetAutoGameSpeed speeds the night up when the whole family sleeps, and asks IsSleeping. A Plumbot that recharges is never set asleep.
        // Setting it asleep for good would send sleep events and take it out of groups, so the mark is there only while EA's test runs.

        static readonly List<ObjectGuid> sRgxCharging = new List<ObjectGuid>();  // stands on the station, from the first look at the battery to the clean-up of the order

        static bool RgxCharges(Sim s) { return sRgxCharging.Count != 0 && s.CurrentInteraction is BotChargingStation.Recharge && sRgxCharging.Contains(s.ObjectId); }

        // EA's test for one family member.
        static bool RgxCounts(Sim s)
        {
            return (s.CurrentInteraction is IAutoGameSpeedRabbitHoleInteraction && s.Posture is InRabbitHolePosture) || Household.RoommateManager.IsNPCRoommate(s) || s.IsSleeping;
        }

        // The Plumbots that alone keep the family of the selected Sim from counting as asleep; null when there is none or somebody else is awake.
        static List<Sim> RgxKeepers()
        {
            if (sRgxCharging.Count == 0) return null;
            Sim sel = PlumbBob.SelectedActor;
            if (sel == null || sel.Household == null || sel.Household.LotHome == null) return null;
            List<Sim> bots = null;
            foreach (Sim s in sel.Household.AllActors)
            {
                if (RgxCounts(s)) continue;
                if (!RgxCharges(s)) return null;
                if (bots == null) bots = new List<Sim>();
                bots.Add(s);
            }
            return bots;
        }

        static List<Sim> RgxLull()
        {
            try
            {
                List<Sim> bots = RgxKeepers();
                if (bots == null) return null;
                bool news = !(bool)sRgxRaised.GetValue(null);
                if (!ShortcutOn("plumbotnight")) { PatchCounters()[kRgxNight]++; return null; }
                foreach (Sim s in bots) sRgxSleeping.SetValue(s, true);
                if (news) PatchCounters()[kRgxNight + 1]++;
                return bots;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RgxError("plumbotnight", kRgxNight, e); return null; }
        }

        static void RgxUnlull(List<Sim> bots) { foreach (Sim s in bots) sRgxSleeping.SetValue(s, false); }

        public class RgxSpeedHook
        {
            public static void SpeedHook(ServiceType serviceToIgnore)
            {
                List<Sim> bots = RgxLull();
                if (bots == null) { SpeedOrig(serviceToIgnore); return; }
                try { SpeedOrig(serviceToIgnore); }
                finally { RgxUnlull(bots); }
            }
            public static void SpeedOrig(ServiceType serviceToIgnore) { }  // LotManager.SetAutoGameSpeed
        }

        // EA asks when somebody falls asleep or wakes up; a charge is the same. A speed the player chose stays: begin only out of speed 1, end only out of speed 3.
        static void RgxAskSpeed(Sim bot, bool begins)
        {
            try
            {
                Sim sel = PlumbBob.SelectedActor;
                if (sel == null || sel.Household == null || bot.Household != sel.Household) return;
                if (Sims3.Gameplay.Gameflow.CurrentGameSpeed != (begins ? GameSpeed.Normal : GameSpeed.Triple)) return;
                if (!ShortcutOn("plumbotnight")) { if (begins && RgxKeepers() != null) PatchCounters()[kRgxNight]++; return; }
                LotManager.SetAutoGameSpeed();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RgxError("plumbotnight", kRgxNight, e); }
        }

        public class RgxStationHook
        {
            public void ShowHook(Sim actor)
            {
                ShowOrig(actor);  // EA's first look at the battery comes just after the walk, then one at every turn of the loop
                if (actor == null || sRgxCharging.Contains(actor.ObjectId) || !(actor.CurrentInteraction is BotChargingStation.Recharge)) return;
                sRgxCharging.Add(actor.ObjectId);
                RgxAskSpeed(actor, true);
            }
            public void ShowOrig(Sim actor) { }  // BotChargingStation.SetBatteryDisplay
        }

        public class RgxRechargeHook
        {
            public void CleanHook()
            {
                InteractionInstance order = (InteractionInstance)(object)this;
                Sim bot = order.InstanceActor;
                // an order that is taken out of the queue is cleaned up too, while the Plumbot charges on with the one before it
                bool charged = bot != null && order.StandardEntryCalled && sRgxCharging.Remove(bot.ObjectId);
                CleanOrig();
                if (charged) RgxAskSpeed(bot, false);
            }
            public void CleanOrig() { }  // BotChargingStation.Recharge.Cleanup
        }

        // ---- widgetstart. A state machine file that is not loaded yet makes the calling task wait. Where it cannot (a load of a save, a call from the engine), the answer is
        // "no result", StateMachineClient.Acquire asks the same again and again until the stack is full, and the widget that was always on stands still for good.
        // EA's other call for the same thing loads at once.

        internal const uint kRgxNoWait = 4294967283u;  // EA's number for a wait that brought nothing
        internal const uint kRgxStill = 4294967286u;  // the answer put down before the wait begins: read in a nested call, it says that nobody has waited

        // Acquire asks the same again for both of them.
        internal static bool RgxLostWait(uint driver) { return driver == kRgxNoWait || driver == kRgxStill; }

        static void RgxCountStart(bool on, uint driver)
        {
            if (!on) PatchCounters()[kRgxStart]++;
            else if (driver != 0u && driver < kRgxNoWait) PatchCounters()[kRgxStart + 1]++;
            else PatchCounters()[kRgxStart + 2]++;
        }

        public class RgxDriverHook
        {
            public uint AskHook(bool allowYield, ObjectGuid host, ResourceKey machine, int priority)
            {
                uint driver = AskOrig(allowYield, host, machine, priority);
                if (driver < kRgxNoWait || !allowYield || !RgxLostWait(driver)) return driver;  // the ordinary way: one comparison
                bool on = ShortcutOn("widgetstart");
                if (on) driver = AskOrig(false, host, machine, priority);
                RgxCountStart(on, driver);
                return driver;
            }
            public uint AskOrig(bool allowYield, ObjectGuid host, ResourceKey machine, int priority) { return 0u; }  // ScriptCore.SACS.AcquireDriver
        }

        // ---- robotfire. Service.CreateOrUpdateServiceNpc leaves out SetTraits for a robot, and that is where a firefighter becomes immune to fire: ten times as fast with each
        // flame, safe from catching fire, and able to walk past flames. Here it comes one line earlier, in a step that only firefighters go through.

        static void RgxFireproof(SimDescription d)
        {
            try
            {
                if (d == null || !d.IsEP11Bot || d.TraitManager == null || d.TraitManager.HasElement(TraitNames.ImmuneToFire)) return;
                if (!ShortcutOn("robotfire")) { PatchCounters()[kRgxFire]++; return; }
                if (d.TraitManager.AddHiddenElement(TraitNames.ImmuneToFire)) PatchCounters()[kRgxFire + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RgxError("robotfire", kRgxFire, e); }
        }

        static void RgxFireproofAll(Firefighter crew)
        {
            if (crew == null || crew.Pool == null) return;
            foreach (SimDescription d in crew.Pool) RgxFireproof(d);
        }

        public class RgxCrewHook
        {
            public void PropsHook(SimDescription simDescription) { PropsOrig(simDescription); RgxFireproof(simDescription); }
            public void PropsOrig(SimDescription simDescription) { }  // Firefighter.SetServiceNPCProperties
        }

        public class RgxPoolHook
        {
            public void LoadHook() { LoadOrig(); RgxFireproofAll((object)this as Firefighter); }
            public void LoadOrig() { }  // Service.RemoveInvalidSimDescriptionsFromPoolOnWorldLoad
        }

        // ---- footballbot. The draw for a ranked rival asks nothing about Plumbots, the match refuses a hovering one, and a rival is changed only after a win or a death.

        static bool RgxHovers(SimDescription d) { return d != null && d.TraitManager != null && d.TraitManager.HasElement(TraitNames.HoverBot); }

        // affinity belongs to the skill that draws: chess and martial arts share this draw and keep their rivals.
        static void RgxNoHover(object drawn, object affinity)
        {
            try
            {
                Delegate d = affinity as Delegate;
                IList l = drawn as IList;
                if (d == null || l == null || !(d.Target is Athletic)) return;
                for (int i = l.Count - 1; i >= 0; i--)
                {
                    if (!RgxHovers(sRgxDrawn.GetValue(l[i], null) as SimDescription)) continue;
                    if (!ShortcutOn("footballbot")) { PatchCounters()[kRgxBall]++; return; }
                    l.RemoveAt(i);
                    PatchCounters()[kRgxBall + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RgxError("footballbot", kRgxBall, e); }
        }

        public class RgxDrawHook
        {
            public static object DrawHook(SimDescription actor, List<Household> households, SimDescription ignoreSim, object affinity)
            {
                object drawn = DrawOrig(actor, households, ignoreSim, affinity);
                RgxNoHover(drawn, affinity);
                return drawn;
            }
            public static object DrawOrig(SimDescription actor, List<Household> households, SimDescription ignoreSim, object affinity) { return null; }  // TournamentManagement.GetWeightedOpponents
        }

        static void RgxDropRival(Athletic skill)
        {
            try
            {
                if (!RgxHovers(SimDescription.Find((ulong)sRgxRival.GetValue(skill)))) return;
                if (!ShortcutOn("footballbot")) { PatchCounters()[kRgxBall]++; return; }
                skill.InvalidateSoccerOpponent();
                PatchCounters()[kRgxBall + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RgxError("footballbot", kRgxBall, e); }
        }

        public class RgxRivalHook
        {
            public SimDescription RivalHook() { RgxDropRival((object)this as Athletic); return RivalOrig(); }
            public SimDescription RivalOrig() { return null; }  // Athletic.GetSoccerOpponent
        }
    }
}

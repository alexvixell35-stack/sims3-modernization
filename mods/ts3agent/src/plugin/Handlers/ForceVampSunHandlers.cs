using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6603 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). One NPC adult
    // without an occult is made a vampire for the test.
    //   vampgoinside_force:  the NPC stands outside on its own home lot by day; trigger runs EA's BuffHeatingUp.OnAddition.
    //                        BROKEN = no "go inside" action in its queue.
    //   vampumbrella_force:  fog by day (the repro's weather step); trigger asks EA's umbrella chance for the vampire. BROKEN = no.
    //   eclipsefog_force:    fog by day and a Weather Stone set to the state after a vampire's successful summon; trigger asks EA's
    //                        BuffHeatingUp.ShouldAdd. BROKEN = the vampire heats up.
    //   altarexitwait_force: the vampire sleeps in an altar bed; trigger puts a chair on both sides and ends the sleep. BROKEN = it is
    //                        still asleep after the wait.
    // undo puts the chairs, the stone and the NPC back and cures it.
    public static partial class Handlers
    {
        delegate bool VsuChanceFn(Sim sim);
        static readonly string[] kVsuSwitch = { "vampgoinside", "vampumbrella", "eclipsefog", "altarexitwait" };
        const int kVsuFirst = 55060;  // would / fixed / errors, three slots a switch
        const BindingFlags kVsuAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceVampSun()
        {
            Dispatcher.Register("vampgoinside_force", delegate (Args a) { return ForceVsu(a, 0); });
            Dispatcher.Register("vampumbrella_force", delegate (Args a) { return ForceVsu(a, 1); });
            Dispatcher.Register("eclipsefog_force", delegate (Args a) { return ForceVsu(a, 2); });
            Dispatcher.Register("altarexitwait_force", delegate (Args a) { return ForceVsu(a, 3); });
        }

        static Sim sVsuSim;
        static Vector3 sVsuPos, sVsuFwd;
        static Altar sVsuAltar;
        static WeatherStone sVsuStone;
        static ChairDining[] sVsuChairs;
        static Vector3[] sVsuChairPos;
        static bool sVsuDone, sVsuBroken, sVsuOk;
        static string sVsuDetail;
        static int[] sVsuBase;

        static int[] VsuCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 55071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // A living NPC adult without any occult, on a lot; with a home that has a front door when it is needed.
        static Sim VsuPick(bool home)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.Service == null
                    && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.HasTrait(TraitNames.AbsentMinded) && !s.HasTrait(TraitNames.Daredevil) && !s.HasTrait(TraitNames.Insane) && !s.HasTrait(TraitNames.ImmuneToHeat)
                    && !s.BuffManager.HasAnyElement(BuffNames.TooMuchSun, BuffNames.Sparkly) && (!home || (s.LotHome != null && s.LotHome.FindFrontDoor() != null))) return s;
            return null;
        }

        static bool VsuPut(Sim s, Vector3 near)
        {
            World.FindGoodLocationParams p = new World.FindGoodLocationParams(near);
            Vector3 pos, fwd;
            if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocation(s, p, out pos, out fwd)) return false;
            s.SetPosition(pos); s.SetForward(fwd);
            return true;
        }

        static FieldInfo VsuField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kVsuAll);
            if (f == null) throw new McpException("force: " + t.Name + "." + name + " not found");
            return f;
        }

        static object ForceVsu(Args a, int part)
        {
            RequireLive();
            string sw = kVsuSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sVsuSim != null; VsuUndo(); return r; }
            Type sleep = typeof(Altar).GetNestedType("Sleep", BindingFlags.Public | BindingFlags.NonPublic);
            if (op == "setup")
            {
                VsuUndo();
                if (SimClock.IsNightTime()) throw new McpException(sw + "_force: it is night (the repro's clock_hour step sets 10:00)");
                if ((part == 1 || part == 2) && (!SeasonsManager.Enabled || SeasonsManager.CurrentWeather != Weather.Fog)) throw new McpException(sw + "_force: no fog (the repro's weather step sets it)");
                sVsuSim = VsuPick(part == 0);
                if (sVsuSim == null) throw new McpException(sw + "_force: no fitting adult NPC");
                sVsuPos = sVsuSim.Position; sVsuFwd = sVsuSim.ForwardVector;
                sVsuSim.InteractionQueue.CancelAllInteractions();
                if (!sVsuSim.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false)) { VsuUndo(); throw new McpException(sw + "_force: could not make the NPC a vampire for the test"); }
                if (part == 0)
                {
                    bool outside = false;
                    for (int i = 0; i < 10 && !outside; i++)
                    {
                        Vector3 v;
                        if (!RrSpot(sVsuSim.LotHome, sVsuSim, false, out v)) break;  // on the ground, with a way to the door: he shall walk in
                        sVsuSim.SetPosition(v);
                        outside = sVsuSim.IsOutside;
                    }
                    r["height over the ground"] = Util.Round(sVsuSim.Position.y - World.GetTerrainHeight(sVsuSim.Position.x, sVsuSim.Position.z));
                    if (!outside) { VsuUndo(); throw new McpException(sw + "_force: no spot outside on the NPC's home lot"); }
                }
                else if (part == 3)
                {
                    Altar[] all = Sims3.Gameplay.Queries.GetObjects<Altar>();
                    if (all.Length == 0) { VsuUndo(); throw new McpException(sw + "_force: no altar bed (the repro's buy_object step buys one)"); }
                    sVsuAltar = all[0];
                    if (!VsuPut(sVsuSim, sVsuAltar.Position)) { VsuUndo(); throw new McpException(sw + "_force: no spot next to the altar bed"); }
                    sVsuSim.GreetSimOnLot(sVsuAltar.LotCurrent);
                    sVsuSim.Motives.SetValue(CommodityKind.Energy, -50f);
                    InteractionDefinition d = (InteractionDefinition)VsuField(sleep, "Singleton").GetValue(null);
                    r["queued"] = sVsuSim.InteractionQueue.AddNext(d.CreateInstance(sVsuAltar, sVsuSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                }
                r["sim"] = sVsuSim.FullName;
                return r;
            }
            if (sVsuSim == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sVsuBase = (int[])VsuCounters().Clone();
                sVsuDone = true;
                if (part == 0)
                {
                    if (sVsuSim.LotCurrent != sVsuSim.LotHome || !sVsuSim.IsOutside) throw new McpException(sw + "_force: the NPC is not outside at home any more");
                    if (Umbrella.SearchForHoldingUmbrellaPosture(sVsuSim) != null)
                    {
                        // under one he does not burn, and EA's "go inside" test says no. Putting it away is an animation: in a task, and the step is asked again
                        Sim holder = sVsuSim;
                        Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { Umbrella.PopUmbrellaPostureIfNecessary(holder, false); }));
                        throw new McpException(sw + "_force: he still holds an umbrella");
                    }
                    InteractionDefinition d = (InteractionDefinition)VsuField(typeof(Sim).GetNestedType("GoInside", BindingFlags.Public | BindingFlags.NonPublic), "FixTemperatureSingleton").GetValue(null);
                    Buff b = BuffManager.BuffDictionary[(ulong)BuffNames.HeatingUp].mBuff;
                    BuffInstance bi = b.CreateBuffInstance();
                    try { b.OnAddition(sVsuSim.BuffManager, bi, false); }
                    finally { bi.Dispose(sVsuSim.BuffManager); }
                    bool goes = sVsuSim.InteractionQueue.HasInteractionOfType(d);
                    sVsuBroken = !goes; sVsuOk = goes;
                    sVsuDetail = "vampire heating up in its own yard goes inside " + goes;
                    if (!goes)
                    {
                        // EA's own test asked again: a refusal is a setup that shows nothing, not a verdict
                        InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair(d, sVsuSim), sVsuSim, new InteractionPriority(InteractionPriorityLevel.High), true, true);
                        GreyedOutTooltipCallback tip = null;
                        InteractionTestResult why = d.Test(ref ip, ref tip);
                        if (!InteractionDefinitionUtilities.IsPass(why))
                            throw new McpException(sw + "_force: EA does not let him go inside yet: " + why + ", protected from the sun " + OccultVampire.IsProtectedFromTheSun(sVsuSim) + ", room " + sVsuSim.RoomId
                                + ", posture " + (sVsuSim.Posture != null ? sVsuSim.Posture.GetType().Name : "none") + ", busy with " + (sVsuSim.CurrentInteraction != null ? sVsuSim.CurrentInteraction.GetType().FullName : "nothing"));
                    }
                }
                else if (part == 1)
                {
                    MethodInfo m = typeof(Umbrella).GetMethod("ChanceUseUmbrellaBasedOnWeatherAndTraits", kVsuAll);
                    if (m == null) throw new McpException(sw + "_force: Umbrella.ChanceUseUmbrellaBasedOnWeatherAndTraits not found");
                    bool uses = ((VsuChanceFn)Delegate.CreateDelegate(typeof(VsuChanceFn), m))(sVsuSim);
                    sVsuBroken = !uses; sVsuOk = uses;
                    sVsuDetail = "vampire uses an umbrella in daylight fog " + uses;
                }
                else if (part == 2)
                {
                    WeatherStone[] all = Sims3.Gameplay.Queries.GetObjects<WeatherStone>();
                    if (all.Length == 0)
                    {
                        // it is in no catalogue: made the way EA's own spawner makes it, on the NPC's lot, and taken away by undo
                        sVsuStone = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("WeatherStone", Sims3.SimIFace.ProductVersion.EP8) as WeatherStone;
                        Vector3 at, look;
                        if (sVsuStone == null) throw new McpException(sw + "_force: the game made no Weather Stone (Seasons missing?)");
                        if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocation(sVsuStone, new World.FindGoodLocationParams(sVsuSim.LotCurrent.Position), out at, out look)) throw new McpException(sw + "_force: no room for the Weather Stone on the NPC's lot");
                        sVsuStone.SetPosition(at); sVsuStone.SetForward(look); sVsuStone.AddToWorld();
                        all = new WeatherStone[] { sVsuStone };
                    }
                    FieldInfo state = VsuField(typeof(WeatherStone), "mWeatherStoneState"), type = VsuField(typeof(WeatherStone), "mSummonWeatherType");
                    object oldState = state.GetValue(all[0]), oldType = type.GetValue(all[0]);
                    bool heats;
                    state.SetValue(all[0], WeatherStone.WeatherStoneState.AfterSuccessfulSummon);
                    type.SetValue(all[0], WeatherStone.SummonWeatherType.EclipsingFog);
                    try
                    {
                        sVsuSim.BuffManager.RemoveElement(BuffNames.HeatingUp);
                        heats = BuffManager.BuffDictionary[(ulong)BuffNames.HeatingUp].mBuff.ShouldAdd(sVsuSim.BuffManager, MoodAxis.None, int.MaxValue);
                    }
                    finally { state.SetValue(all[0], oldState); type.SetValue(all[0], oldType); }
                    sVsuBroken = heats; sVsuOk = !heats;
                    sVsuDetail = "vampire heats up in its Eclipsing Fog " + heats;
                }
                else
                {
                    if (sVsuSim.CurrentInteraction == null || sVsuSim.CurrentInteraction.GetType() != sleep || !sVsuSim.IsSleeping) throw new McpException(sw + "_force: the vampire does not sleep in the altar bed yet");
                    List<ChairDining> free = new List<ChairDining>();
                    foreach (ChairDining ch in sVsuAltar.LotCurrent.GetObjects<ChairDining>()) if (!ch.InUse && free.Count < 2) free.Add(ch);
                    if (free.Count < 2) throw new McpException(sw + "_force: needs two free dining chairs on the lot (the repro buys them)");
                    sVsuChairs = free.ToArray();
                    sVsuChairPos = new Vector3[] { free[0].Position, free[1].Position };
                    Slot[] sides = { Slot.RoutingSlot_4, Slot.RoutingSlot_5 };
                    for (int i = 0; i < 2; i++)
                    {
                        sVsuChairs[i].SetPosition(sVsuAltar.GetPositionOfSlot(sides[i]));
                        BlockedStatus bs;
                        if (!sVsuAltar.IsRoutingSlotObstructed(sVsuSim, sides[i], null, true, Route.RouteOption.None, CASAgeGenderFlags.None, false, out bs)) throw new McpException(sw + "_force: the chair does not block side " + i);
                    }
                    sVsuSim.AddExitReason(ExitReason.UserCanceled);
                }
                return r;
            }
            if (sVsuBase == null || !sVsuDone) throw new McpException(sw + "_force: run op trigger first");
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (part == 3)
            {
                bool stuck = sVsuSim.IsSleeping && sVsuSim.CurrentInteraction != null && sVsuSim.CurrentInteraction.GetType() == sleep;
                sVsuBroken = stuck; sVsuOk = !stuck;
                sVsuDetail = "vampire with both sides of its altar bed blocked still lies there " + stuck;
            }
            int[] c = VsuCounters();
            int ws = kVsuFirst + part * 3;
            int would = c[ws] - sVsuBase[ws], fixd = c[ws + 1] - sVsuBase[ws + 1], err = c[ws + 2] - sVsuBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sVsuBroken ? "BROKEN" : fixd > 0 && would == 0 && sVsuOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sVsuDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void VsuUndo()
        {
            if (sVsuStone != null && !sVsuStone.HasBeenDestroyed) sVsuStone.Destroy();
            sVsuStone = null;
            if (sVsuChairs != null)
                for (int i = 0; i < sVsuChairs.Length; i++) if (!sVsuChairs[i].HasBeenDestroyed) sVsuChairs[i].SetPosition(sVsuChairPos[i]);
            if (sVsuSim != null && !sVsuSim.HasBeenDestroyed)
            {
                sVsuSim.InteractionQueue.CancelAllInteractions();
                if (sVsuSim.OccultManager.HasOccultType(OccultTypes.Vampire)) sVsuSim.OccultManager.RemoveOccultType(OccultTypes.Vampire);
                sVsuSim.BuffManager.RemoveElement(BuffNames.HeatingUp);
                if (sVsuAltar != null) { sVsuSim.SetObjectToReset(); sVsuSim.Motives.SetMax(CommodityKind.Energy); }  // the off arm's Sim may still wait in the bed
                else if (sVsuSim.Position != sVsuPos) { sVsuSim.SetPosition(sVsuPos); sVsuSim.SetForward(sVsuFwd); }
            }
            sVsuSim = null; sVsuAltar = null; sVsuChairs = null; sVsuChairPos = null; sVsuDone = false; sVsuBroken = false; sVsuOk = false; sVsuDetail = null; sVsuBase = null;
        }
    }
}

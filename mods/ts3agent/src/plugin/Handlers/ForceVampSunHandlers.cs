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
    //                        still asleep after the wait. The chairs are first taken away from the bed and he starts on a free side of it: in
    //                        job r22-rt3a he never got to bed. op asleep: he sleeps (ordered again while he is idle). op over: the wait was
    //                        counted, and with the switch on he is up. Same Sim, bed and chairs in both arms.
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
        static ulong sVsuKeep;   // altarexitwait: the Sim of the last arm; an id that is not in this world is just not found
        static bool sVsuHeld;    // his autonomy is off
        static int sVsuOrders, sVsuBack;

        static int[] VsuCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 55071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // A living NPC adult without any occult, on a lot; with a home that has a front door when it is needed.
        static Sim VsuPick(bool home, bool stands)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.Service == null
                    && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.HasTrait(TraitNames.AbsentMinded) && !s.HasTrait(TraitNames.Daredevil) && !s.HasTrait(TraitNames.Insane) && !s.HasTrait(TraitNames.ImmuneToHeat)
                    && !s.BuffManager.HasAnyElement(BuffNames.TooMuchSun, BuffNames.Sparkly) && (!stands || (s.RabbitHoleCurrent == null && s.Posture is Sim.StandingPosture)) && (!home || (s.LotHome != null && s.LotHome.FindFrontDoor() != null))) return s;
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
                if (part == 3 && sVsuKeep != 0)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.SimDescriptionId == sVsuKeep && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None) sVsuSim = s;
                if (sVsuSim == null) sVsuSim = VsuPick(part == 0, part == 3);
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
                    string no = VsuClearBed();
                    if (no != null) { VsuUndo(); throw new McpException(sw + "_force: " + no); }
                    sVsuKeep = sVsuSim.SimDescription.SimDescriptionId;
                    sVsuSim.Autonomy.IncrementAutonomyDisabled(); sVsuHeld = true;
                    sVsuSim.GreetSimOnLot(sVsuAltar.LotCurrent);
                    sVsuSim.Motives.SetValue(CommodityKind.Energy, -50f);
                }
                r["sim"] = sVsuSim.FullName;
                return r;
            }
            if (sVsuSim == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "asleep" && part == 3)
            {
                InteractionInstance now = sVsuSim.InteractionQueue.GetHeadInteraction();
                bool there = now != null && now.GetType() == sleep;
                r["asleep"] = there && sVsuSim.CurrentInteraction == now && sVsuSim.IsSleeping;
                r["doing"] = now != null ? now.GetType().FullName : "nothing";
                if (now == null)
                {
                    InteractionDefinition d = (InteractionDefinition)VsuField(sleep, "Singleton").GetValue(null);
                    if (sVsuSim.LotCurrent != sVsuAltar.LotCurrent || (sVsuSim.Position - sVsuAltar.Position).Length() > 6f)  // our number: he left (580 m in the run of 12-23)
                    {
                        if (!VsuPut(sVsuSim, sVsuAltar.Position)) throw new McpException(sw + "_force: no spot next to the altar bed");
                        sVsuSim.GreetSimOnLot(sVsuAltar.LotCurrent);
                        sVsuBack++;
                    }
                    InteractionInstance go = d.CreateInstance(sVsuAltar, sVsuSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    InteractionInstanceParameters gp = go.GetInteractionParameters();
                    GreyedOutTooltipCallback gt = null;
                    InteractionTestResult gw = go.InteractionDefinition.Test(ref gp, ref gt);
                    r["refused"] = InteractionDefinitionUtilities.IsPass(gw) ? null : gw.ToString();
                    r["queued"] = sVsuSim.InteractionQueue.AddNext(go);
                    sVsuOrders++;
                }
                else if (!there) sVsuSim.InteractionQueue.CancelAllInteractions();
                r["orders"] = sVsuOrders; r["put back"] = sVsuBack; r["vampire"] = sVsuSim.SimDescription.IsVampire; r["from bed"] = Util.Round((sVsuSim.Position - sVsuAltar.Position).Length());
                return r;
            }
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
                    Type fixes = Type.GetType("Ts3Fixes.Fixes, Ts3Fixes");
                    MethodInfo check = fixes == null ? null : fixes.GetMethod("EclipseFogCheck", kVsuAll);
                    if (check == null) throw new McpException(sw + "_force: Fixes.EclipseFogCheck not found");
                    object oldState = state.GetValue(all[0]), oldType = type.GetValue(all[0]);
                    bool heats;
                    state.SetValue(all[0], WeatherStone.WeatherStoneState.AfterSuccessfulSummon);
                    type.SetValue(all[0], WeatherStone.SummonWeatherType.EclipsingFog);
                    try
                    {
                        sVsuSim.BuffManager.RemoveElement(BuffNames.HeatingUp);
                        check.Invoke(null, new object[] { "clear" });  // our own check: the search of this sim minute may be older than the stone
                        heats = BuffManager.BuffDictionary[(ulong)BuffNames.HeatingUp].mBuff.ShouldAdd(sVsuSim.BuffManager, MoodAxis.None, int.MaxValue);
                    }
                    finally { state.SetValue(all[0], oldState); type.SetValue(all[0], oldType); }
                    sVsuBroken = heats; sVsuOk = !heats;
                    sVsuDetail = "vampire heats up in its Eclipsing Fog " + heats;
                }
                else
                {
                    if (sVsuSim.CurrentInteraction == null || sVsuSim.CurrentInteraction.GetType() != sleep || !sVsuSim.IsSleeping) throw new McpException(sw + "_force: the vampire does not sleep in the altar bed yet");
                    for (int i = 0; i < 2; i++)
                    {
                        sVsuChairs[i].SetPosition(sVsuAltar.GetPositionOfSlot(kVsuSides[i]));
                        if (!VsuBlocked(i)) throw new McpException(sw + "_force: the chair does not block side " + i);
                    }
                    sVsuSim.AddExitReason(ExitReason.UserCanceled);
                }
                return r;
            }
            if (sVsuBase == null || !sVsuDone) throw new McpException(sw + "_force: run op trigger first");
            if (op == "over" && part == 3)
            {
                int[] n = VsuCounters();
                int first = kVsuFirst + part * 3;
                r["over"] = n[first] > sVsuBase[first] || n[first + 2] > sVsuBase[first + 2] || (n[first + 1] > sVsuBase[first + 1] && !sVsuSim.IsSleeping);
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|asleep|trigger|over|read|undo");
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

        static readonly Slot[] kVsuSides = { Slot.RoutingSlot_4, Slot.RoutingSlot_5 };  // Altar.kRoutingSlots

        static bool VsuBlocked(int side)
        {
            BlockedStatus bs;
            return sVsuAltar.IsRoutingSlotObstructed(sVsuSim, kVsuSides[side], null, true, Route.RouteOption.None, CASAgeGenderFlags.None, false, out bs);
        }

        // Takes the two chairs away from the altar bed and puts the Sim on a free side of it. Null, or what is missing.
        static string VsuClearBed()
        {
            const float away = 4f;  // our number: farther than a chair can stand and still block a side
            List<ChairDining> free = new List<ChairDining>();
            foreach (ChairDining ch in sVsuAltar.LotCurrent.GetObjects<ChairDining>()) if (!ch.InUse && ch.InWorld && free.Count < 2) free.Add(ch);
            if (free.Count < 2) return "needs two free dining chairs on the lot (the repro buys them)";
            sVsuChairs = free.ToArray();
            sVsuChairPos = new Vector3[] { free[0].Position, free[1].Position };
            foreach (ChairDining ch in sVsuChairs)
                for (int i = 0; i < 4 && (ch.Position - sVsuAltar.Position).Length() < away; i++)
                {
                    Vector3 pos, fwd;
                    if (Sims3.Gameplay.GlobalFunctions.FindGoodLocation(ch, new World.FindGoodLocationParams(sVsuAltar.LotCurrent.Corners[i]), out pos, out fwd) && (pos - sVsuAltar.Position).Length() >= away) ch.SetPosition(pos);
                }
            for (int i = 0; i < 2; i++)
                if (!VsuBlocked(i))
                {
                    sVsuSim.SetPosition(sVsuAltar.GetPositionOfSlot(kVsuSides[i]));
                    return null;
                }
            return "both sides of the altar bed are blocked before the chairs come";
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
                if (sVsuHeld) sVsuSim.Autonomy.DecrementAutonomyDisabled();
                if (sVsuAltar != null)  // the off arm's Sim may still wait in the bed
                {
                    sVsuSim.SetObjectToReset(); sVsuSim.Motives.SetMax(CommodityKind.Energy);
                    Sim back = sVsuSim; Vector3 pos = sVsuPos, fwd = sVsuFwd;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { Simulator.Sleep(30u); if (!back.HasBeenDestroyed) { back.SetPosition(pos); back.SetForward(fwd); } }));  // after the reset
                }
                else if (sVsuSim.Position != sVsuPos) { sVsuSim.SetPosition(sVsuPos); sVsuSim.SetForward(sVsuFwd); }
            }
            sVsuHeld = false; sVsuOrders = 0; sVsuBack = 0; sVsuSim = null; sVsuAltar = null; sVsuChairs = null; sVsuChairPos = null; sVsuDone = false; sVsuBroken = false; sVsuOk = false; sVsuDetail = null; sVsuBase = null;
        }
    }
}

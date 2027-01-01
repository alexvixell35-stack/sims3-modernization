using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Vampires and daylight, and the altar bed (docs/6603), each behind its own switch. No tuning value changes. [verified, decompiled].
    //
    // vampgoinside (kVampGoInside, ON): BuffHeatingUp sends an NPC vampire home once. GoHome refuses a Sim that is at home, so in its
    //   own yard it stays in the sun and collapses. Fix: EA's own "go inside" action (Sim.GoInside, the one Sims use to fix their
    //   temperature) is queued there. NPCs only, never a selectable Sim. Counters [55060] would, [55061] fixed, [55062] errors.
    // vampumbrella (kVampUmbrella, ON): a vampire uses its umbrella in daylight only when it is sunny, but EA burns it in fog too. Fix:
    //   the same in fog, with EA's chance for forgetful Sims. Counters [55063] would, [55064] fixed, [55065] errors.
    // eclipsefog (kEclipseFog, ON): the Weather Stone's Eclipsing Fog only slows the burn. Fix: no vampire heats up while the
    //   summoned fog lies. EA's intent is not certain: ON by the user's decision (2026-12-23). Counters [55066] would, [55067] fixed, [55068] errors.
    // altarexitwait (kAltarExitWait, ON): getting up from the altar bed waits until one of its two sides is free, with no limit and no
    //   way to cancel. Fix: Sims in the way are pushed as for other beds, and after kClipGraceMinutes the Sim gets up on its own
    //   side. Counters [55069] would, [55070] fixed, [55071] errors. 55072-55079 spare.
    public static partial class Fixes
    {
        const int kVgiWould = 55060, kVgiFixed = 55061, kVgiErrors = 55062;
        const int kVumWould = 55063, kVumFixed = 55064, kVumErrors = 55065;
        const int kEcfWould = 55066, kEcfFixed = 55067, kEcfErrors = 55068;
        const int kAewWould = 55069, kAewFixed = 55070, kAewErrors = 55071;
        static readonly Type sVgiType = typeof(Sim).GetNestedType("GoInside", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sVgiSingleton = sVgiType != null ? sVgiType.GetField("FixTemperatureSingleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
        static readonly FieldInfo sVumTraits = typeof(Umbrella).GetField("kTraitsLessLikelyToUseUmbrella", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sVumChance = typeof(Umbrella).GetField("kChanceSpecialTraitsNotUseUmbrella", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sEcfSummon = typeof(WeatherStone).GetField("mSummonWeatherType", kInstAll);
        static readonly Type sAewSleep = typeof(Altar).GetNestedType("Sleep", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Slot[] kAewSides = { Slot.RoutingSlot_4, Slot.RoutingSlot_5 };  // Altar.kRoutingSlots

        static void ApplyVampSun()
        {
            if (ShortcutOn("vampgoinside"))
            {
                if (sVgiSingleton == null) AppliedLog().Add("vampgoinside: not found: Sim+GoInside.FixTemperatureSingleton");
                else Patch(typeof(BuffHeatingUp), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(VgiHook), "AddHook", "AddOrig");
            }
            if (ShortcutOn("vampumbrella"))
            {
                if (sVumTraits == null || sVumChance == null) AppliedLog().Add("vampumbrella: not found: Umbrella.kTraitsLessLikelyToUseUmbrella or kChanceSpecialTraitsNotUseUmbrella");
                else Patch(typeof(Umbrella), "ChanceUseUmbrellaBasedOnWeatherAndTraits", new Type[] { typeof(Sim) }, typeof(VumHook), "ChanceHook", "ChanceOrig");
            }
            if (ShortcutOn("eclipsefog"))
            {
                if (sEcfSummon == null) AppliedLog().Add("eclipsefog: not found: WeatherStone.mSummonWeatherType");
                else Patch(typeof(BuffHeatingUp), "ShouldAdd", new Type[] { typeof(BuffManager), typeof(MoodAxis), typeof(int) }, typeof(EcfHook), "ShouldHook", "ShouldOrig");
            }
            if (ShortcutOn("altarexitwait"))
            {
                if (sAewSleep == null) AppliedLog().Add("altarexitwait: not found: Altar+Sleep");
                else Patch(typeof(GameObject), "IsRoutingSlotObstructed", new Type[] { typeof(Sim), typeof(Slot) }, typeof(AewHook), "BlockedHook", "BlockedOrig");
            }
        }

        // A vampire that heats up in the sun: EA's own refusals in BuffHeatingUp.ShouldAdd.
        static bool VsuBurns(Sim s)
        {
            return s.SimDescription.IsVampire && s.SimDescription.YoungAdultOrAbove && !s.TraitManager.HasAnyElement(TraitNames.SuperVampire, TraitNames.ImmuneToHeat);
        }

        public class VgiHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                AddOrig(bm, bi, travelReaddition);
                int[] c = PatchCounters();
                try
                {
                    Sim s = bm.Actor;
                    if (s.IsSelectable || s.LotHome == null || s.LotCurrent != s.LotHome || !s.IsOutside || s.LotCurrent.FindFrontDoor() == null) return;
                    InteractionDefinition d = (InteractionDefinition)sVgiSingleton.GetValue(null);
                    if (s.InteractionQueue.HasInteractionOfType(d)) return;
                    // EA's priority for the trip home that cannot start here; autonomous, because EA's tuning refuses this action as an order
                    InteractionInstance i = d.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), true, true);
                    if (!i.Test()) return;  // EA's own: not protected from the sun, no role or service
                    if (!ShortcutOn("vampgoinside")) { c[kVgiWould]++; return; }
                    c[s.InteractionQueue.Add(i) ? kVgiFixed : kVgiErrors]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVgiErrors]++; }
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }
        }

        public class VumHook
        {
            public static bool ChanceHook(Sim sim)
            {
                if (ChanceOrig(sim)) return true;
                int[] c = PatchCounters();
                try
                {
                    if (!SeasonsManager.Enabled || SeasonsManager.CurrentWeather != Weather.Fog || !VsuBurns(sim) || SimClock.IsNightTime()) return false;
                    if (ShortcutOn("eclipsefog") && EcfFogLies()) return false;  // nothing burns in it then
                    if (!ShortcutOn("vampumbrella")) { c[kVumWould]++; return false; }
                    if (sim.TraitManager.HasAnyElement((TraitNames[])sVumTraits.GetValue(null)) && RandomUtil.RandomChance((float)sVumChance.GetValue(null))) return false;  // EA's roll
                    c[kVumFixed]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVumErrors]++; }
                return false;
            }
            public static bool ChanceOrig(Sim sim) { return false; }
        }

        static WeatherStone[] sEcfStones;
        static long sEcfAt;

        static bool EcfFog()
        {
            if (SeasonsManager.Enabled && SeasonsManager.CurrentWeather == Weather.Fog) return true;
            sEcfStones = null;
            return false;
        }

        // A fog summoned by a vampire at a Weather Stone lies: the stone stays in this state until EA's weather-stopped event.
        // The town's stones are searched at most once a sim minute for all vampires, also when there is none; their state is read each time.
        static bool EcfFogLies()
        {
            if (!EcfFog()) return false;
            long now = SimClock.CurrentTicks;
            if (sEcfStones == null || now < sEcfAt || now - sEcfAt >= SimClock.ConvertToTicks(1f, TimeUnit.Minutes))
            {
                sEcfStones = Sims3.Gameplay.Queries.GetObjects<WeatherStone>();
                sEcfAt = now;
            }
            foreach (WeatherStone w in sEcfStones)
                if (!w.HasBeenDestroyed && w.CurrentWeatherStoneState == WeatherStone.WeatherStoneState.AfterSuccessfulSummon
                    && (WeatherStone.SummonWeatherType)sEcfSummon.GetValue(w) == WeatherStone.SummonWeatherType.EclipsingFog) return true;
            return false;
        }

        public class EcfHook
        {
            public bool ShouldHook(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                int[] c = PatchCounters();
                bool adds = ShouldOrig(bm, axisEffected, moodValue);  // EA's answer, a few lookups: refusals come before the search for the stones
                try
                {
                    // asked every two sim minutes for each vampire in daylight; also ends a moodlet from before the fog
                    if (EcfFog() && (adds || bm.HasElement(BuffNames.HeatingUp)) && EcfFogLies())
                    {
                        if (!ShortcutOn("eclipsefog")) c[kEcfWould]++;
                        else
                        {
                            bm.RemoveElement(BuffNames.HeatingUp);
                            c[kEcfFixed]++;
                            return false;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kEcfErrors]++; }
                return adds;
            }
            public bool ShouldOrig(BuffManager bm, MoodAxis axisEffected, int moodValue) { return false; }
        }

        class AewWait { internal InteractionInstance Sleep; internal Slot Side; internal DateAndTime Start; internal bool Counted; }
        static readonly Dictionary<ulong, AewWait> sAewWaits = new Dictionary<ulong, AewWait>();  // by Sim; one entry per altar sleeper

        // Pure (also used by the check): may the Sim get up on this side although it is blocked?
        internal static bool AewLetGo(float waited, float grace, bool ownSide) { return ownSide && waited >= grace; }

        // The note stays in here: the hook waits while it pushes Sims, and a save cannot write an object of ours.
        // 0 = first question of this sleep, 1 = still blocked, 2 = let him go.
        static int AewStep(ulong id, InteractionInstance i, Slot slotName, bool on, int[] c)
        {
            AewWait w;
            if (!sAewWaits.TryGetValue(id, out w) || w.Sleep != i)
            {
                // EA asks for the Sim's own side first
                w = new AewWait(); w.Sleep = i; w.Side = slotName; w.Start = SimClock.CurrentTime();
                sAewWaits[id] = w;
                return 0;
            }
            if (!AewLetGo(SimClock.ElapsedTime(TimeUnit.Minutes, w.Start), Instantiator.kClipGraceMinutes, slotName == w.Side)) return 1;
            if (!on)
            {
                if (!w.Counted) { w.Counted = true; c[kAewWould]++; }
                return 1;
            }
            sAewWaits.Remove(id);
            c[kAewFixed]++;
            return 2;
        }

        public class AewHook
        {
            public bool BlockedHook(Sim s, Slot slotName)
            {
                bool blocked = BlockedOrig(s, slotName);
                if (!blocked || s == null || !((object)this is Altar)) return blocked;
                int[] c = PatchCounters();
                try
                {
                    InteractionInstance i = s.CurrentInteraction;
                    if (i == null || i.GetType() != sAewSleep || !s.IsSleeping) return true;  // only the wait at the end of Altar.Sleep.Run
                    bool on = ShortcutOn("altarexitwait");
                    int step = AewStep(s.SimDescription.SimDescriptionId, i, slotName, on, c);
                    if (step == 2) return false;
                    if (step == 0 && on)
                        foreach (Slot side in kAewSides) ((GameObject)(object)this).PushSimsFromFootprint((uint)side, s, null, false);  // as GetOutOfBed does
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kAewErrors]++; }
                return true;
            }
            public bool BlockedOrig(Sim s, Slot slotName) { return false; }
        }
    }
}

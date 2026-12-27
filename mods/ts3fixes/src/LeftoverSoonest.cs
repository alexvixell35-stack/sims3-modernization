using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // leftoversoonest (tuning kLeftoverSoonest, ON by default: an improvement, not an EA bug, and a clear one; docs/2186).
    //
    // [verified, decompiled Fridge_EatLeftovers] The fridge's autonomous "Eat Leftovers" is the Singleton definition, whose
    // ChosenContainer is null. Init then lists the shared fridge's ServingContainers that pass EA's Definition.HasFood for
    // the actor (food left, not spoiled, vegetarian rule) and takes RandomUtil.GetRandomObjectFromList. A player always
    // orders a named dish: the pie menu's AddInteractions builds one Definition(container) per dish, and the high chair
    // passes its own container, so those never reach the random pick.
    // Better rule: of EA's same list, take the container whose spoilage alarm fires first, so plates are eaten before they
    // spoil. Containers that never spoil (no alarm: a recipe that cannot spoil, or a fridge that stops spoilage) count as
    // last. When EA's random pick is already among the soonest it is kept, so equal plates stay a random choice.
    // The hook goes in only when the switch is on at load. It runs after EA's Init, only for an autonomous instance of the
    // null-container definition; a player-chosen dish is never changed. All Sims: it is a choice among EA's own valid
    // candidates, not a teleport, a fake or a save change.
    //
    // Counters: [47010] would (runtime switch off: EA's random pick kept though another plate spoils sooner), [47011] soonest
    // taken (NPC), [47012] soonest taken (household or selected Sim), [47013] errors, [47014] EA's pick was already the
    // soonest (nothing to do); 47015-47017 spare. Check: LeftoverSoonestChecks.cs.
    public static partial class Fixes
    {
        const int kLsWould = 47010, kLsNpc = 47011, kLsHh = 47012, kLsErrors = 47013, kLsSame = 47014;
        static readonly Type sLsType = typeof(Fridge).Assembly.GetType("Sims3.Gameplay.Objects.Appliances.Fridge_EatLeftovers");
        static readonly Type sLsDef = sLsType == null ? null : sLsType.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        static FieldInfo sLsChosen, sLsDefChosen, sLsAlarm;
        static ItemTestFunction sLsHasFood;

        static void ApplyLeftoverSoonest()
        {
            if (!ShortcutOn("leftoversoonest")) return;
            if (!LsBind()) { AppliedLog().Add("leftoversoonest: not found: Fridge_EatLeftovers members"); return; }
            Patch(sLsType, "Init", new Type[] { typeof(InteractionInstanceParameters).MakeByRefType() }, typeof(LsHook), "InitHook", "InitOrig");
        }

        // The members read by reflection (Fridge_EatLeftovers is internal; the alarm handle is private).
        internal static bool LsBind()
        {
            if (sLsHasFood != null) return true;
            if (sLsType == null || sLsDef == null) return false;
            sLsChosen = sLsType.GetField("ChosenContainer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            sLsDefChosen = sLsDef.GetField("ChosenContainer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            sLsAlarm = typeof(PreparedFood).GetField("mSpoilageAlarm", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo has = sLsDef.GetMethod("HasFood", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (sLsChosen == null || sLsDefChosen == null || sLsAlarm == null || has == null) return false;
            sLsHasFood = (ItemTestFunction)Delegate.CreateDelegate(typeof(ItemTestFunction), has);
            return true;
        }

        // Pure (also used by the check): the index to take. hours[i] = sim-hours until container i spoils; <= 0 = never or
        // unknown, which counts as last. EA's pick stays when nothing spoils sooner than it; else the first of the soonest.
        internal static int LsPick(float[] hours, int eaIndex)
        {
            int best = -1;
            for (int i = 0; i < hours.Length; i++)
                if (hours[i] > 0f && (best < 0 || hours[i] < hours[best])) best = i;
            if (best < 0) return eaIndex;
            if (eaIndex >= 0 && eaIndex < hours.Length && hours[eaIndex] > 0f && hours[eaIndex] <= hours[best]) return eaIndex;
            return best;
        }

        // Sim-hours until this container's spoilage alarm fires; 0 when it has none. The alarm sits in the lot's manager or
        // in the global one, depending on where the object was when EA added it (GameObject.AddAlarm), so both are asked.
        internal static float LsHoursLeft(ServingContainer c)
        {
            AlarmHandle h = (AlarmHandle)sLsAlarm.GetValue(c);
            if (h == AlarmHandle.kInvalidHandle) return 0f;
            float t = c.GetTimeLeft(h, TimeUnit.Hours);
            if (t <= 0f && AlarmManager.Global != null) t = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours);
            return t;
        }

        // EA's own candidate list for this Sim (the call Fridge_EatLeftovers.Init makes).
        internal static List<ServingContainer> LsCandidates(Sim actor, Fridge fridge)
        {
            if (actor == null || fridge == null || fridge.LotCurrent == null) return null;
            SharedFridgeInventory sfi = fridge.LotCurrent.GetSharedFridgeInventory(actor);
            if (sfi == null || sfi.Inventory == null) return null;
            return sfi.Inventory.FindAll<ServingContainer>(true, sLsHasFood, actor);
        }

        internal static float[] LsHours(List<ServingContainer> list)
        {
            float[] h = new float[list.Count];
            for (int i = 0; i < h.Length; i++) h[i] = LsHoursLeft(list[i]);
            return h;
        }

        public class LsHook
        {
            public void InitHook(ref InteractionInstanceParameters parameters)
            {
                InitOrig(ref parameters);
                int[] c = PatchCounters();
                try
                {
                    if (!parameters.Autonomous || parameters.InteractionDefinition == null || parameters.InteractionDefinition.GetType() != sLsDef) return;
                    if (sLsDefChosen.GetValue(parameters.InteractionDefinition) != null) return; // a named dish: not EA's random pick
                    ServingContainer ea = sLsChosen.GetValue(this) as ServingContainer;
                    Sim actor = parameters.Actor as Sim;
                    if (ea == null || actor == null) return;
                    List<ServingContainer> list = LsCandidates(actor, parameters.Target as Fridge);
                    if (list == null || list.Count < 2) return;
                    int eaIndex = list.IndexOf(ea);
                    if (eaIndex < 0) return;
                    int pick = LsPick(LsHours(list), eaIndex);
                    if (pick == eaIndex) { c[kLsSame]++; return; }
                    if (!ShortcutOn("leftoversoonest")) { c[kLsWould]++; return; } // switch flipped off after load: EA's pick kept
                    sLsChosen.SetValue(this, list[pick]);
                    c[IsPlayerSim(actor) ? kLsHh : kLsNpc]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kLsErrors]++; }
            }
            public void InitOrig(ref InteractionInstanceParameters parameters) { } // the original
        }
    }
}

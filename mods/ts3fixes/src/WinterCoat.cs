using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Winter clothes (docs/11200). Five switches, all ON by default. No tuning value changes. [verified, decompiled]. Counters are
    // would / fixed / errors.
    //
    //   coatinside  [99000-99002] a Sim still in his coat inside takes it off before his next walk through the house
    //   coatback    [99003-99005] after the coat the Sim gets the special outfit he wore, not the first one he ever had
    //   costumecoat [99006-99008] a trick-or-treat costume also stays on for the two reasons to put on a coat EA left out
    //   toddlercoat [99009-99011] a toddler's snowsuit comes off inside when the one who carries him wears no coat, and when he crawls
    //   touristcoat [99012-99014] tourists may put on a coat, as paparazzi may
    //
    // Nothing is saved: the notes below live in memory, by Sim, and are cleared with the world.
    public static partial class Fixes
    {
        const int kWcoInside = 99000, kWcoBack = 99003, kWcoCostume = 99006, kWcoToddler = 99009, kWcoTourist = 99012;

        const BindingFlags kWcoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). WcoDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool WcoTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WcoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool WcoHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void WcoCarrySpinFn(Sim.ClothesChangeReason reason, bool didSpinAlready);
        static readonly FieldInfo sWcoPlayer = typeof(Sim).GetField("mLastPlayerDirectedClothingChange", kWcoAll);
        static readonly FieldInfo sWcoRoleOn = typeof(Role).GetField("mIsActive", kWcoAll);
        static readonly MethodInfo sWcoCarry = typeof(Sim).GetMethod("DoCarriedToddlerSpinIfNeeded", kWcoAll, null, new Type[] { typeof(Sim.ClothesChangeReason), typeof(bool) }, null);
        // when the Sim was last seen in other clothes than a coat; who was already asked to take the coat off since he came in; which
        // special outfit is under the coat (EA's key of it, the index moves)
        static readonly Dictionary<ulong, DateAndTime> sWcoOther = new Dictionary<ulong, DateAndTime>();
        static readonly Dictionary<ulong, bool> sWcoAsked = new Dictionary<ulong, bool>();
        static readonly Dictionary<ulong, WcoCoat> sWcoUnder = new Dictionary<ulong, WcoCoat>();
        static bool sWcoWorld;

        static void ApplyWinterCoat()
        {
            bool any = false;
            if (ShortcutOn("coatinside") && WcoHave("coatinside", sWcoPlayer, "Sim.mLastPlayerDirectedClothingChange"))
                any |= Patch(typeof(SimScriptAdaptor), "CheckForClothingChangesBeforeRouting", new Type[] { typeof(Sim), typeof(Vector3) }, typeof(WcoRouteHook), "CheckHook", "CheckOrig");
            Type[] outfit = new Type[] { typeof(Sim.ClothesChangeReason), typeof(OutfitCategories).MakeByRefType() };
            if (ShortcutOn("coatback"))
                any |= Patch(typeof(Sim), "GetOutfitForClothingChange", outfit, typeof(WcoBackHook), "OutfitHook", "OutfitOrig")
                    && Patch(typeof(Sim), "GetCategoryAndIndexToUse", new Type[] { typeof(Sim.ClothesChangeReason), typeof(OutfitCategories).MakeByRefType(), typeof(int).MakeByRefType() }, typeof(WcoBackHook), "IndexHook", "IndexOrig");
            if (ShortcutOn("costumecoat"))
            {
                Patch(typeof(Sim), "GetOutfitForClothingChange", outfit, typeof(WcoCostumeHook), "OutfitHook", "OutfitOrig");
                Patch(typeof(Sim), "TestSwitchToOuterwearInteraction", Type.EmptyTypes, typeof(WcoCostumeHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("toddlercoat") && WcoHave("toddlercoat", sWcoCarry, "Sim.DoCarriedToddlerSpinIfNeeded") && WcoHave("toddlercoat", sWcoPlayer, "Sim.mLastPlayerDirectedClothingChange"))
                any |= Patch(typeof(RoutingComponent), "UpdateDynamicFootprint", new Type[] { typeof(GameObject), typeof(bool) }, typeof(WcoWalkHook), "FootHook", "FootOrig");
            if (ShortcutOn("touristcoat") && WcoHave("touristcoat", sWcoRoleOn, "Role.mIsActive"))
                Patch(typeof(Sim), "CanSwitchToOuterwear", Type.EmptyTypes, typeof(WcoTouristHook), "CanHook", "CanOrig");
            if (any && !sWcoWorld) { sWcoWorld = true; World.OnWorldLoadFinishedEventHandler += delegate { sWcoOther.Clear(); sWcoAsked.Clear(); sWcoUnder.Clear(); }; }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Did the player choose the coat? His last choice is newer than the last time the Sim was seen in other clothes; without such a
        // time (just loaded) any choice counts.
        internal static bool WcoPlayers(bool everChose, bool seen, long chose, long seenOther) { return everChose && (!seen || chose > seenOther); }

        // The special outfit to go back to: the remembered one, else the only one there is, else none (-1: everyday clothes).
        internal static int WcoIndex(int remembered, int count) { return remembered >= 0 && remembered < count ? remembered : count == 1 ? 0 : -1; }

        // ---- shared ------------------------------------------------------------------------------------------------------

        static bool WcoPlayerChose(Sim s)
        {
            DateAndTime chose = (DateAndTime)sWcoPlayer.GetValue(s), seen;
            bool other = sWcoOther.TryGetValue(s.SimDescription.SimDescriptionId, out seen);
            return WcoPlayers(chose != DateAndTime.Invalid && chose.Ticks > 0, other, chose.Ticks, seen.Ticks);
        }

        // Inside, in a room EA does not treat as outside (the hallway of an apartment house: it puts coats on there)
        static bool WcoIndoors(Sim s) { return s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsOutside && !s.LotCurrent.IsRoomPublic(s.RoomId); }

        // ---- coatinside --------------------------------------------------------------------------------------------------

        static bool WcoTakeOff(Sim s, Vector3 to)
        {
            if (!SeasonsManager.Enabled || s == null || !s.IsHuman || s.SimDescription == null) return false;
            ulong id = s.SimDescription.SimDescriptionId;
            if (s.CurrentOutfitCategory != OutfitCategories.Outerwear) { sWcoOther[id] = SimClock.CurrentTime(); sWcoAsked.Remove(id); return false; }
            Lot lot = s.LotCurrent;
            if (!s.SimDescription.ChildOrAbove || lot == null || s.Parent != null || s.Posture is SwimmingInPool) return false;
            if (s.IsOutside || lot.IsWorldLot) { sWcoAsked.Remove(id); return false; }
            if (World.IsPositionOutside(to) || LotManager.GetLotAtPoint(to) != lot || sWcoAsked.ContainsKey(id)) return false;
            LotLocation at = LotLocation.Invalid;
            World.GetLotLocation(to, ref at);
            if (at == LotLocation.Invalid || lot.IsRoomPublic(at.mRoom)) return false;  // EA would put the coat on again
            Role role = s.SimDescription.AssignedRole;
            if (s.IsPerformingAService || (role != null && role.IsActive && role.Type != Role.RoleType.Paparazzi && role.Type != Role.RoleType.Tourist)) return false;
            InteractionInstance i = s.CurrentInteraction ?? s.InteractionQueue.TransitionInteraction;
            if (i == null || i.InteractionDefinition is Sim.IDisallowClothingChange || i.GetPriority().Level > InteractionPriorityLevel.UserDirected) return false;
            return !WcoPlayerChose(s);
        }

        // The spin waits, so it stands outside of the try block above it (a reset has to get through)
        static void WcoBefore(Sim s, Vector3 to)
        {
            bool off = false;
            try { off = WcoTakeOff(s, to) && WcoTry("coatinside", kWcoInside); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWcoInside + 2]++; }
            if (!off) return;
            sWcoAsked[s.SimDescription.SimDescriptionId] = true;  // once per way in, also when a trait keeps the coat on
            s.SwitchToOutfitWithSpin(Sim.ClothesChangeReason.RemovingOuterwear);  // EA's own, with the toddler on his arm
            if (s.CurrentOutfitCategory != OutfitCategories.Outerwear) PatchCounters()[kWcoInside + 1]++;
        }

        public class WcoRouteHook
        {
            public static void CheckHook(Sim mRoutingSim, Vector3 destination)
            {
                WcoBefore(mRoutingSim, destination);
                CheckOrig(mRoutingSim, destination);
            }
            public static void CheckOrig(Sim mRoutingSim, Vector3 destination) { }
        }

        // ---- coatback ----------------------------------------------------------------------------------------------------

        // One note for every coat EA puts on, whatever is under it: it also says whether EA's own stored "special" still means this coat.
        sealed class WcoCoat
        {
            public uint Key;      // the special outfit under it, 0: none
            public bool Special;  // EA means to go back to a special outfit
            public bool Cold;     // put on because he was cold: EA stores nothing then, what is stored is from an older coat
            public OutfitCategories Under;  // what was under it
            public long At;       // when EA put the coat on
            public bool Off;      // EA was asked to take it off. It may ask twice in one change of clothes, so the note stays until he is seen without the coat
        }

        static void WcoSeenWithout(Sim s)
        {
            WcoCoat n;
            ulong id = s.SimDescription.SimDescriptionId;
            if (sWcoUnder.TryGetValue(id, out n) && n.Off) sWcoUnder.Remove(id);
        }

        // The coat goes on: remember the special outfit under it. EA stores only "special" (and nothing at all when he is cold: what is
        // stored then is from an older coat).
        static void WcoNote(Sim s, Sim.ClothesChangeReason reason, OutfitCategories now)
        {
            bool cold = reason == Sim.ClothesChangeReason.TemperatureTooCold;
            WcoCoat n = new WcoCoat();
            n.Special = cold ? now == OutfitCategories.Special : s.OutfitCategoryToUseWhenSpinOutOfOuterwear == OutfitCategories.Special;
            n.Key = n.Special && now == OutfitCategories.Special ? s.GetCurrentSpecialOutfitKey() : 0;
            n.Cold = cold;
            n.Under = now;
            n.At = SimClock.CurrentTime().Ticks;
            sWcoUnder[s.SimDescription.SimDescriptionId] = n;
        }

        // On the way to work, to school or to a place with other clothes EA changes its mind about a coat that is on already: what it stores
        // then is meant for this coat, and the special outfit under it is over.
        static void WcoNewUnder(Sim s, Sim.ClothesChangeReason reason, OutfitCategories route)
        {
            WcoCoat n;
            if (reason != Sim.ClothesChangeReason.GoingToWork && reason != Sim.ClothesChangeReason.GoingToSchool && (reason != Sim.ClothesChangeReason.GoingOffLot || route == OutfitCategories.None)) return;
            if (!sWcoUnder.TryGetValue(s.SimDescription.SimDescriptionId, out n)) return;
            n.Under = s.OutfitCategoryToUseWhenSpinOutOfOuterwear;
            n.Special = n.Under == OutfitCategories.Special;
            n.Cold = false;
            n.Key = 0;
        }

        // Is this still the coat EA put on? When the player has chosen clothes since, neither our note nor what EA stored has to do with it.
        static bool WcoStale(Sim s, WcoCoat n)
        {
            return sWcoPlayer != null && ((DateAndTime)sWcoPlayer.GetValue(s)).Ticks > n.At;
        }

        // The number of the special outfit to go back to; -1: none, everyday clothes; -2: this Sim had no special outfit on, EA's answer stays
        static int WcoUnder(Sim s, OutfitCategories ea)
        {
            WcoCoat n;
            bool special = ea == OutfitCategories.Special;
            int count = s.SimDescription.GetOutfitCount(OutfitCategories.Special);
            if (!sWcoUnder.TryGetValue(s.SimDescription.SimDescriptionId, out n)) return special ? WcoIndex(-1, count) : -2;  // after a load
            // What EA has stored is from an older coat too: everyday clothes then, whatever it says
            bool old = WcoStale(s, n) || n.Cold && !n.Special && ea != n.Under;
            if (old) return ea != OutfitCategories.Everyday ? -1 : -2;
            if (!n.Special) return special ? -1 : -2;
            bool known = n.Key != 0 && s.SimDescription.HasSpecialOutfit(n.Key);
            if (!known && !special) return -2;
            return WcoIndex(known ? s.SimDescription.GetSpecialOutfitIndexFromKey(n.Key) : -1, count);
        }

        static void WcoGoBack(Sim s, ref OutfitCategories category, ref bool change)
        {
            int right = WcoUnder(s, category);
            WcoCoat n;
            if (sWcoUnder.TryGetValue(s.SimDescription.SimDescriptionId, out n)) n.Off = true;
            if (right == -2 || (right == 0 && category == OutfitCategories.Special)) return;  // EA takes the first one
            if (!WcoTry("coatback", kWcoBack)) return;
            category = right < 0 ? OutfitCategories.Everyday : OutfitCategories.Special;
            change = category != s.CurrentOutfitCategory;
            PatchCounters()[kWcoBack + 1]++;
        }

        public class WcoBackHook
        {
            public bool OutfitHook(Sim.ClothesChangeReason reason, out OutfitCategories category)
            {
                Sim s = (Sim)(object)this;
                OutfitCategories now = s.CurrentOutfitCategory, route = s.OutfitCategoryToUseForRoutingOffLot;
                bool change = OutfitOrig(reason, out category);
                try
                {
                    if (now != OutfitCategories.Outerwear) WcoSeenWithout(s);
                    else if (category == OutfitCategories.Outerwear) WcoNewUnder(s, reason, route);
                    if (!change) return false;
                    if (category == OutfitCategories.Outerwear && now != OutfitCategories.Outerwear) WcoNote(s, reason, now);
                    else if (reason == Sim.ClothesChangeReason.RemovingOuterwear) WcoGoBack(s, ref category, ref change);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWcoBack + 2]++; }
                return change;
            }
            public bool OutfitOrig(Sim.ClothesChangeReason reason, out OutfitCategories category) { category = OutfitCategories.None; return false; }

            public void IndexHook(Sim.ClothesChangeReason reason, ref OutfitCategories category, out int index)
            {
                IndexOrig(reason, ref category, out index);
                if (reason != Sim.ClothesChangeReason.RemovingOuterwear || category != OutfitCategories.Special || !ShortcutOn("coatback")) return;
                try
                {
                    int right = WcoUnder((Sim)(object)this, category);
                    if (right >= 0) index = right;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWcoBack + 2]++; }
            }
            public void IndexOrig(Sim.ClothesChangeReason reason, ref OutfitCategories category, out int index) { index = 0; }
        }

        // ---- costumecoat -------------------------------------------------------------------------------------------------

        // EA's own test (GetOutfitForClothingChange asks it for going out and for leaving the lot)
        static bool WcoCostume(Sim s) { return s.IsWearingSpecialOutfit(TrickOrTreatSituation.kTrickOrTreatOutfitName) && TrickOrTreatSituation.CanTrickOrTreat(); }

        public class WcoCostumeHook
        {
            public bool OutfitHook(Sim.ClothesChangeReason reason, out OutfitCategories category)
            {
                Sim s = (Sim)(object)this;
                OutfitCategories under = s.OutfitCategoryToUseWhenSpinOutOfOuterwear, now = s.CurrentOutfitCategory;
                bool change = OutfitOrig(reason, out category);
                if (!change || category != OutfitCategories.Outerwear || now != OutfitCategories.Special || (reason != Sim.ClothesChangeReason.TemperatureTooCold && reason != Sim.ClothesChangeReason.GoingToOutsideRoom)) return change;
                try
                {
                    if (!WcoCostume(s) || !WcoTry("costumecoat", kWcoCostume)) return change;
                    s.OutfitCategoryToUseWhenSpinOutOfOuterwear = under;
                    category = now;
                    PatchCounters()[kWcoCostume + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWcoCostume + 2]++; }
                return change;
            }
            public bool OutfitOrig(Sim.ClothesChangeReason reason, out OutfitCategories category) { category = OutfitCategories.None; return false; }

            // The own-choice "change into outerwear" is not offered then: it would do nothing, again and again
            public bool TestHook()
            {
                if (!TestOrig()) return false;
                Sim s = (Sim)(object)this;
                if (s.CurrentOutfitCategory != OutfitCategories.Special || !ShortcutOn("costumecoat")) return true;
                return !WcoCostume(s);
            }
            public bool TestOrig() { return false; }
        }

        // ---- toddlercoat -------------------------------------------------------------------------------------------------

        // At the end of a walk, in the task of the Sim who walked: the toddler to undress, or null
        static Sim WcoToddler(Sim s)
        {
            if (!SeasonsManager.Enabled || !s.IsHuman || s.SimDescription == null) return null;
            Sim t = s;
            if (!s.SimDescription.Toddler)
            {
                CarryingChildPosture carry = s.SimDescription.TeenOrAbove ? s.CarryingChildPosture : null;
                if (carry == null) return null;
                t = carry.Child;
                if (t == null || t.HasBeenDestroyed || t.SimDescription == null || !t.SimDescription.Toddler) return null;
            }
            if (t.CurrentOutfitCategory != OutfitCategories.Outerwear) { sWcoOther[t.SimDescription.SimDescriptionId] = SimClock.CurrentTime(); return null; }
            if (t != s && s.CurrentOutfitCategory == OutfitCategories.Outerwear) return null;  // EA undresses both, now or with coatinside
            return WcoIndoors(s) && !t.OccultManager.DisallowClothesChange() && !t.BuffManager.DisallowClothesChange() && !WcoPlayerChose(t) ? t : null;
        }

        static void WcoWalkEnds(Sim s)
        {
            Sim t = null;
            try
            {
                t = WcoToddler(s);
                if (t != null && !WcoTry("toddlercoat", kWcoToddler)) t = null;
                if (t == s && t != null)  // no spin for a toddler; EA's own "nothing stored" ends in everyday clothes
                {
                    t.SwitchToOutfitWithoutSpin(t.OutfitCategoryToUseWhenSpinOutOfOuterwear);
                    WcoDone(t.CurrentOutfitCategory != OutfitCategories.Outerwear, kWcoToddler);
                    return;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWcoToddler + 2]++; }
            if (t == null) return;
            ((WcoCarrySpinFn)Bind(typeof(WcoCarrySpinFn), s, sWcoCarry))(Sim.ClothesChangeReason.RemovingOuterwear, false);  // waits for EA's spin
            WcoDone(t.CurrentOutfitCategory != OutfitCategories.Outerwear, kWcoToddler);
        }

        public class WcoWalkHook
        {
            // RoutingComponent.DoRoute calls it with true at the end of every walk, whether he arrived or not
            public void FootHook(GameObject owner, bool bEnable)
            {
                FootOrig(owner, bEnable);
                if (!bEnable) return;
                Sim s = owner as Sim;
                if (s != null) WcoWalkEnds(s);
            }
            public void FootOrig(GameObject owner, bool bEnable) { }
        }

        // ---- touristcoat -------------------------------------------------------------------------------------------------

        public class WcoTouristHook
        {
            // EA's own test again with the role at rest: every other condition stays, also those of a mod
            public bool CanHook()
            {
                if (CanOrig()) return true;
                Sim s = (Sim)(object)this;
                Role role = s.SimDescription == null ? null : s.SimDescription.AssignedRole;
                if (role == null || role.Type != Role.RoleType.Tourist || !role.IsActive || !SeasonsManager.Enabled || SeasonsManager.Temperature > Sim.kTemperatureToSwitchToOuterwear) return false;
                bool can = false;
                sWcoRoleOn.SetValue(role, false);
                try { can = CanOrig(); }
                finally { sWcoRoleOn.SetValue(role, true); }
                if (!can || !WcoTry("touristcoat", kWcoTourist)) return false;
                PatchCounters()[kWcoTourist + 1]++;
                return true;
            }
            public bool CanOrig() { return false; }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // What happens to a house while nobody looks, and at coming home (docs/12194). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   broadcastcatchup  [113700-113702] a lot that wakes looks for Sims once per dirty plate, not once per missed minute (ON)
    //   sitterhalfhour    [113703-113705] the sitter leaves after EA's shipped half hour with a parent at home (ON)
    //   sitternochild     [113706-113708] a sitter in an empty house leaves when the small children are out with their family (ON)
    //   fridgekeepplayed  [113709-113711] the 3:00 cleaning leaves the fridges of families the player has played alone (off)
    public static partial class Fixes
    {
        const int kChmBcast = 113700, kChmHalf = 113703, kChmEmpty = 113706, kChmFridge = 113709;
        const float kChmGap = 2f;  // minutes: below this no whole extra minute is left over
        const BindingFlags kChmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ChmDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ChmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ChmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ChmHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static FieldInfo sChmLotData, sChmReactions, sChmLeft, sChmFound;
        static FieldInfo sChmPassF;  // lotpasslite's "this pass may wait" (sLpCur, LotIdlePass.cs, docs/2975); null when that file is not in the build
        static readonly Dictionary<object, float> sChmSince = new Dictionary<object, float>();  // sitter's waiting state -> when a parent was first seen (minutes)
        static readonly FieldInfo sChmFridge = ChmFridgeField();

        static void ApplyComingHome()
        {
            if (ShortcutOn("broadcastcatchup"))
            {
                sChmLotData = typeof(Lot).GetField("mSavedData", kChmAll);
                sChmReactions = sChmLotData == null ? null : sChmLotData.FieldType.GetField("mReactions", kChmAll);
                sChmLeft = typeof(ReactionBroadcaster).GetField("mTimeSinceLastSimulate", kChmAll);
                sChmFound = typeof(ReactionBroadcaster).GetField("mInRadiusSims", kChmAll);
                FieldInfo pass = typeof(Fixes).GetField("sLpCur", kChmAll);  // by name: this file builds without LotIdlePass.cs
                sChmPassF = pass != null && pass.IsStatic && !pass.FieldType.IsValueType ? pass : null;
                if (ChmHave("broadcastcatchup", sChmReactions == null || sChmLeft == null ? null : sChmFound, "Lot or ReactionBroadcaster fields"))
                    Patch(typeof(Lot), "UpdateReactions", new Type[] { typeof(float), typeof(bool) }, typeof(ChmReactHook), "ReactHook", "ReactOrig");
            }
            if (ShortcutOn("sitterhalfhour"))
            {
                World.OnWorldQuitEventHandler -= ChmQuit;
                World.OnWorldQuitEventHandler += ChmQuit;
                Patch(typeof(BabysitterSituationBase.BabysitUntilParentsReturn), "CheckForParentsReturn", Type.EmptyTypes, typeof(ChmParentHook), "CheckHook", "CheckOrig");
            }
            if (ShortcutOn("sitternochild"))
                Patch(typeof(BabysitterSituationBase), "ServiceTerminated", Type.EmptyTypes, typeof(ChmEndHook), "EndHook", "EndOrig");
            // fridgekeepplayed has no hook of its own: EaSpread.cs asks it around EA's 3:00 cleaning
        }

        static void ChmQuit(object sender, EventArgs e) { sChmSince.Clear(); }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Minutes a broadcaster still has to make up after the one search at waking: the part of a minute it had, plus one for each
        // round it needs to ask the Sims that search found (EA asks a limited number per round; those rounds do not search).
        internal static float ChmKeep(float left, int found, int perRound)
        {
            if (left <= 1f) return left;
            int rounds = found <= 0 || perRound <= 0 ? 0 : (found + perRound - 1) / perRound;
            return Math.Min(left, left - (float)Math.Floor(left) + rounds);
        }

        // Does the sitter keep waiting? since: the first look that found a parent (minutes), below 0 = this one.
        internal static bool ChmStay(float since, float now, float waitHours) { return waitHours > 0f && (since < 0f || now - since < waitHours * 60f - 0.01f); }

        // May the sitter go? small: babies and toddlers of the family, away: those with a grown member of the family on another lot.
        internal static bool ChmNobody(int schoolAge, int small, int away) { return schoolAge == 0 && small > 0 && away == small; }

        // ---- broadcastcatchup --------------------------------------------------------------------------------------------

        // EA hands the whole time the lot was not shown to each broadcaster, which then takes one minute off per tick and searches
        // for Sims each time. The lifetime keeps EA's full time; only the minutes that are left to make up are cut.
        // lotpasslite lets a lot with no alarm due hand its time over on a later pass. Held back on the waking pass, the missed minutes
        // would reach EA in a call that looks short from here, and nothing would cut them: so the waking pass never waits.
        static void ChmWakeNow() { if (sChmPassF != null) sChmPassF.SetValue(null, null); }

        public class ChmReactHook
        {
            public void ReactHook(float timePassed, bool simulateFullLot)
            {
                if (timePassed > kChmGap) ChmWakeNow();
                ReactOrig(timePassed, simulateFullLot);
                if (timePassed <= kChmGap) return;
                try
                {
                    List<ReactionBroadcaster> all = (List<ReactionBroadcaster>)sChmReactions.GetValue(sChmLotData.GetValue((object)this));
                    bool any = false, there = true;
                    foreach (ReactionBroadcaster b in all)
                    {
                        if (b == null || b.BroadcasterParams == null) continue;
                        float left = (float)sChmLeft.GetValue(b);
                        Dictionary<ObjectGuid, Sim> found = (Dictionary<ObjectGuid, Sim>)sChmFound.GetValue(b);
                        float keep = ChmKeep(left, found == null ? 0 : found.Count, b.BroadcasterParams.MaxSimsToProcessPerTick);
                        if (keep >= left) continue;
                        if (!any && !ChmTry("broadcastcatchup", kChmBcast)) return;
                        any = true;
                        sChmLeft.SetValue(b, keep);
                        there &= (float)sChmLeft.GetValue(b) == keep;
                    }
                    if (any) ChmDone(there, kChmBcast);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChmBcast + 2]++; }
            }
            public void ReactOrig(float timePassed, bool simulateFullLot) { }
        }

        // ---- sitterhalfhour ----------------------------------------------------------------------------------------------

        // Asked every 3 minutes. The butler is a live-in and only goes back to his other work, so he keeps EA's.
        public class ChmParentHook
        {
            public void CheckHook()
            {
                try
                {
                    BabysitterSituationBase sit = ((BabysitterSituationBase.BabysitUntilParentsReturn)(object)this).Parent;
                    if (sit != null && !sit.IsLiveInService && sit.Lot != null && sit.Lot.Household != null)
                    {
                        if (!sit.ParentsAreHome()) { sChmSince.Remove(this); return; }
                        float now = SimClock.ElapsedTime(TimeUnit.Minutes), since;
                        if (!sChmSince.TryGetValue(this, out since)) since = -1f;
                        if (ChmStay(since, now, Babysitter.ParentsHomeWaitTime) && ChmTry("sitterhalfhour", kChmHalf))
                        {
                            if (since >= 0f) return;
                            sChmSince[this] = now;
                            ChmDone(sit.Child == (object)this, kChmHalf);
                            return;
                        }
                        sChmSince.Remove(this);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChmHalf + 2]++; }
                CheckOrig();
            }
            public void CheckOrig() { }
        }

        // For the forced repro: a parent has been at home for this many more minutes.
        public static void ChmParentSince(float minutes)
        {
            foreach (object k in new List<object>(sChmSince.Keys)) sChmSince[k] = Math.Max(0f, sChmSince[k] - minutes);
        }

        // ---- sitternochild -----------------------------------------------------------------------------------------------

        // Asked every 10 minutes (shipped). EA asks only whether the family has a child at all. A child of school age can come home
        // alone, so the sitter waits for it as before; a baby or a toddler cannot.
        static bool ChmHouseEmpty(BabysitterSituationBase sit)
        {
            if (sit.IsLiveInService || sit.Lot == null || sit.Lot.Household == null || sit.ParentsAreHome()) return false;
            List<Sim> all = Babysitter.GetExtendedHouseholdSims(sit.Lot);
            int school = 0, small = 0, away = 0;
            foreach (Sim c in all)
            {
                if (c == null || c.HasBeenDestroyed || !c.SimDescription.ChildOrBelow) continue;
                if (!c.SimDescription.ToddlerOrBelow) { school++; continue; }
                small++;
                Lot at = c.LotCurrent;
                if (at == null || at == sit.Lot || at.IsWorldLot) continue;  // at home, or on the way
                foreach (Sim g in all)
                    if (g != null && !g.HasBeenDestroyed && g.IsHuman && g.SimDescription.TeenOrAbove && g.LotCurrent == at) { away++; break; }
            }
            return ChmNobody(school, small, away);
        }

        public class ChmEndHook
        {
            public bool EndHook()
            {
                if (EndOrig()) return true;
                try
                {
                    BabysitterSituationBase sit = (BabysitterSituationBase)(object)this;
                    if (ChmHouseEmpty(sit) && ChmTry("sitternochild", kChmEmpty))
                    {
                        object was = sit.Child;
                        sit.SetToLeave();  // EA's own step for a family without children
                        ChmDone(!ReferenceEquals(was, sit.Child), kChmEmpty);
                        return true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChmEmpty + 2]++; }
                return false;
            }
            public bool EndOrig() { return false; }
        }

        // ---- fridgekeepplayed --------------------------------------------------------------------------------------------

        static FieldInfo ChmFridgeField()
        {
            FieldInfo hit = null;
            foreach (FieldInfo f in typeof(Household).GetFields(kChmAll))
                if (f.FieldType == typeof(Sims3.Gameplay.Objects.FoodObjects.SharedFridgeInventory)) { if (hit != null) return null; hit = f; }
            return hit;
        }

        // A family the player has played before, with something in its fridge, on a lot whose fridge EA is about to empty.
        static bool ChmPlayedFridge(Household h)
        {
            return h != null && h != Household.ActiveHousehold && HouseholdPlayed(h) && h.SharedFridgeInventory != null && h.SharedFridgeInventory.Inventory != null
                && h.SharedFridgeInventory.Inventory.FindAll<Sims3.Gameplay.Interfaces.IGameObject>(false).Count > 0;
        }

        // For the cleaning in small steps (easpreadlots).
        static bool ChmKeepFridge(Household h)
        {
            try
            {
                if (!ChmPlayedFridge(h) || !ChmTry("fridgekeepplayed", kChmFridge)) return false;
                ChmDone(true, kChmFridge);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kChmFridge + 2]++; }
            return false;
        }

        // Around EA's cleaning (or simler90's body of it): it skips a family without a fridge store, so those families have none until
        // ChmFridgesBack, in the same tick. Null when there is nothing to keep.
        static Dictionary<Household, object> ChmFridgesAway()
        {
            Dictionary<Household, object> kept = null;
            try
            {
                Sim active = Sim.ActiveActor;
                foreach (Lot lot in LotManager.AllLots)
                {
                    Household h = lot.Household;
                    if (!ChmPlayedFridge(h) || LotKind(lot, active) != 0 || kept != null && kept.ContainsKey(h)) continue;
                    if (!ChmTry("fridgekeepplayed", kChmFridge)) continue;
                    if (sChmFridge == null) { ChmDone(false, kChmFridge); return kept; }
                    if (kept == null) kept = new Dictionary<Household, object>();
                    kept[h] = sChmFridge.GetValue(h);
                    sChmFridge.SetValue(h, null);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kChmFridge + 2]++; }
            return kept;
        }

        static void ChmFridgesBack(Dictionary<Household, object> kept)
        {
            if (kept == null) return;
            foreach (KeyValuePair<Household, object> k in kept)
            {
                sChmFridge.SetValue(k.Key, k.Value);
                ChmDone(ChmPlayedFridge(k.Key), kChmFridge);
            }
        }
    }
}

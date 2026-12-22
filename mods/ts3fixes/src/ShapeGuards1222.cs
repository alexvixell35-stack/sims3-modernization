using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;
using Sims3.UI;

namespace Ts3Fixes
{
    // Three small EA shape fixes (docs/5403), each with its own switch, all ON by default (they restore EA's intent).
    //
    // firefighterownjob (kFirefighterOwnJob) [verified, decompiled FirefighterEmergencySituation.OnSimLotChanged]: when the
    //   last firefighter leaves the emergency lot EA restarts the timeout of ActiveFireFighter.sActiveJob, the static
    //   "current" job, not the situation's own Job field. After a load sActiveJob is set only for a job whose map tag is
    //   enabled (FireFightingJob.PersistPostLoad), so it can be null (NullReferenceException in the Sim lot-change event) or
    //   another job (an earthquake sub-job): the wrong job's timeout restarts and this one's does not.
    //   Fix: around that call the static points at the situation's own Job; it is put back right after.
    //   Counters [46030] would, [46031] fixed, [46032] errors, [46033] the static was null (EA would throw).
    //
    // chefnoticenohh (kChefNoticeNoHh) [verified, decompiled DeepFryerVegas / IceCreamMaker.OnPlacedInWorldHandler]: placing
    //   the second of the pair on a lot gives every Sim there kDeepFryer_IceCreamMaker_LHP_Bonus lifetime happiness and one
    //   "serious home chefs" notice naming LotCurrent.Household.Name. On a lot with no household (a community lot) that
    //   throws after the first Sim got the bonus, so the others get nothing, the notice and event never come, and the
    //   static mShowedInitialTNS stays false: every later placement gives the first Sim the bonus again.
    //   Fix: on a lot with no household the same body runs with the Sim's own household name (else the lot name).
    //   Counters [46040] would, [46041] fixed, [46042] errors, [46043] Sims given the bonus by the fixed body.
    //
    // careerdialogowner (kCareerDialogOwner) [verified, decompiled CareerSelectionModel.ShowCareerSelection, EP9]: for each
    //   career location EA writes OwnerDescription = the dialog Sim onto the location's career when it has none, then
    //   clones it at CalculateBoostedStartingLevel(). That career is the static prototype (CareerManager.GetStaticCareer,
    //   shared by every rabbit hole): the first Sim stays its owner, so every later Sim's dialog shows starting levels and
    //   degree bonuses from the first Sim's degree and social networking skill.
    //   Fix: after Career.CloneCareerAtNewStartingLevel(int) (its only caller is this dialog) on a static prototype, the
    //   prototype's owner is cleared again (the clone keeps it); EA's own null check then sets the right Sim each time.
    //   Counters [46050] would, [46051] fixed, [46052] errors.
    // Checks: ShapeGuards1222Checks.cs.
    public static partial class Fixes
    {
        const int kFfoWould = 46030, kFfoFixed = 46031, kFfoErrors = 46032, kFfoNull = 46033;
        const int kCnhWould = 46040, kCnhFixed = 46041, kCnhErrors = 46042, kCnhSims = 46043;
        const int kCdoWould = 46050, kCdoFixed = 46051, kCdoErrors = 46052;

        static readonly FieldInfo sCnhFryerShown = typeof(DeepFryerVegas).GetField("mShowedInitialTNS", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sCnhIceShown = typeof(IceCreamMaker).GetField("mShowedInitialTNS", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly MethodInfo sCnhFryerInRange = typeof(DeepFryerVegas).GetMethod("IceCreamMakerInRange", kInstAll, null, Type.EmptyTypes, null);
        static readonly MethodInfo sCnhIceInRange = typeof(IceCreamMaker).GetMethod("DeepFryerInRange", kInstAll, null, Type.EmptyTypes, null);
        static readonly FieldInfo sCnhBonus = typeof(DeepFryerVegas).GetField("kDeepFryer_IceCreamMaker_LHP_Bonus", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sCnhIceBonus = typeof(IceCreamMaker).GetField("kDeepFryer_IceCreamMaker_LHP_Bonus", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyShapeGuards1222()
        {
            if (ShortcutOn("firefighterownjob"))
                Patch(typeof(FirefighterEmergencySituation), "OnSimLotChanged", new Type[] { typeof(Sim), typeof(Lot), typeof(Lot) }, typeof(FfoHook), "LotHook", "LotOrig");
            if (ShortcutOn("chefnoticenohh"))
            {
                if (sCnhFryerShown == null || sCnhIceShown == null || sCnhFryerInRange == null || sCnhIceInRange == null || sCnhBonus == null || sCnhIceBonus == null)
                    AppliedLog().Add("chefnoticenohh: DeepFryerVegas / IceCreamMaker members not found, not patched");
                else
                {
                    Patch(typeof(DeepFryerVegas), "OnPlacedInWorldHandler", new Type[] { typeof(object), typeof(EventArgs) }, typeof(CnhFryerHook), "PlacedHook", "PlacedOrig");
                    Patch(typeof(IceCreamMaker), "OnPlacedInWorldHandler", new Type[] { typeof(object), typeof(EventArgs) }, typeof(CnhIceHook), "PlacedHook", "PlacedOrig");
                }
            }
            if (ShortcutOn("careerdialogowner"))
                Patch(typeof(Career), "CloneCareerAtNewStartingLevel", new Type[] { typeof(int) }, typeof(CdoHook), "CloneHook", "CloneOrig");
        }

        // ---- firefighterownjob ----

        // Pure (also used by the check): will EA's body reach the sActiveJob.RestartTimer line, and with the wrong job?
        internal static bool FfoLastLeaves(bool leavesSituationLot, bool wasFirefighter, int firefighters) { return leavesSituationLot && wasFirefighter && firefighters == 1; }
        internal static bool FfoWrong(bool hasOwnJob, bool staticIsOwn) { return hasOwnJob && !staticIsOwn; }

        public class FfoHook
        {
            public void LotHook(Sim s, Lot oldLot, Lot newLot)
            {
                FirefighterEmergencySituation me = (FirefighterEmergencySituation)(object)this;
                FireFightingJob prev = null;
                bool swapped = false;
                try
                {
                    Lot lot = me.Lot;
                    List<Sim> ffs = me.Firefighters;
                    if (s != null && newLot != lot && oldLot == lot && ffs != null
                        && FfoLastLeaves(true, ffs.Contains(s), ffs.Count) && FfoWrong(me.Job != null, ReferenceEquals(ActiveFireFighter.sActiveJob, me.Job)))
                    {
                        int[] c = PatchCounters();
                        if (ActiveFireFighter.sActiveJob == null) c[kFfoNull]++;
                        if (!ShortcutOn("firefighterownjob")) c[kFfoWould]++;
                        else { prev = ActiveFireFighter.sActiveJob; ActiveFireFighter.sActiveJob = me.Job; swapped = true; c[kFfoFixed]++; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfoErrors]++; }
                try { LotOrig(s, oldLot, newLot); }
                finally { if (swapped && ReferenceEquals(ActiveFireFighter.sActiveJob, me.Job)) ActiveFireFighter.sActiveJob = prev; }
            }
            public void LotOrig(Sim s, Lot oldLot, Lot newLot) { } // receives FirefighterEmergencySituation.OnSimLotChanged
        }

        // ---- chefnoticenohh ----

        // Pure (also used by the check): does EA's body throw here (the pair is in range, not shown yet, the lot has no household)?
        internal static bool CnhThrows(bool isThis, bool shown, bool inRange, bool hasActors, bool lotHasHousehold) { return isThis && !shown && inRange && hasActors && !lotHasHousehold; }

        // 0 = EA's body, 1 = ours (no household), 2 = EA's body counted as would.
        static int CnhRoute(GameObject self, EventArgs e, FieldInfo shown, MethodInfo inRange)
        {
            World.OnObjectPlacedInLotEventArgs a = e as World.OnObjectPlacedInLotEventArgs;
            Lot lot = self.LotCurrent;
            if (a == null || lot == null || lot.Household != null) return 0;
            if (!CnhThrows(GameObject.GetObject(a.ObjectId) == self, (bool)shown.GetValue(null), (bool)inRange.Invoke(self, null), lot.GetAllActors().Count > 0, false)) return 0;
            if (!ShortcutOn("chefnoticenohh")) { PatchCounters()[kCnhWould]++; return 2; }
            PatchCounters()[kCnhFixed]++;
            return 1;
        }

        // EA's body with a name that exists (the Sim's household, else the lot).
        static void CnhRun(GameObject self, FieldInfo shown, float bonus)
        {
            Lot lot = self.LotCurrent;
            bool told = false;
            foreach (Sim item in lot.GetAllActors())
            {
                item.SimDescription.IncrementLifetimeHappiness(bonus);
                PatchCounters()[kCnhSims]++;
                if (!told)
                {
                    string name = item.Household != null ? item.Household.Name : lot.Name;
                    string message = Localization.LocalizeString(false, "Store/CatalogObjects/DeepFryer:SeriousHomeChefs", name, bonus);
                    item.ShowTNSIfSelectable(message, StyledNotification.NotificationStyle.kGameMessagePositive);
                    told = true;
                    EventTracker.SendEvent((EventTypeId)287454024, item);
                }
            }
            shown.SetValue(null, true);
        }

        public class CnhFryerHook
        {
            public void PlacedHook(object sender, EventArgs e)
            {
                GameObject self = (GameObject)(object)this;
                int route = 0;
                try { route = CnhRoute(self, e, sCnhFryerShown, sCnhFryerInRange); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCnhErrors]++; }
                if (route != 1) { PlacedOrig(sender, e); return; }
                CnhRun(self, sCnhFryerShown, (float)sCnhBonus.GetValue(null));
            }
            public void PlacedOrig(object sender, EventArgs e) { } // receives DeepFryerVegas.OnPlacedInWorldHandler
        }

        public class CnhIceHook
        {
            public void PlacedHook(object sender, EventArgs e)
            {
                GameObject self = (GameObject)(object)this;
                int route = 0;
                try { route = CnhRoute(self, e, sCnhIceShown, sCnhIceInRange); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCnhErrors]++; }
                if (route != 1) { PlacedOrig(sender, e); return; }
                CnhRun(self, sCnhIceShown, (float)sCnhIceBonus.GetValue(null));
            }
            public void PlacedOrig(object sender, EventArgs e) { } // receives IceCreamMaker.OnPlacedInWorldHandler
        }

        // ---- careerdialogowner ----

        // Pure (also used by the check): clear the prototype's owner after the clone?
        internal static bool CdoClear(bool on, bool isStaticPrototype, bool hasOwner) { return on && isStaticPrototype && hasOwner; }

        public class CdoHook
        {
            public Occupation CloneHook(int careerLevel)
            {
                Occupation clone = CloneOrig(careerLevel);
                try
                {
                    Career me = (Career)(object)this;
                    bool proto = ReferenceEquals(me, CareerManager.GetStaticCareer(me.Guid));
                    if (proto && me.OwnerDescription != null)
                    {
                        if (CdoClear(ShortcutOn("careerdialogowner"), true, true)) { me.OwnerDescription = null; PatchCounters()[kCdoFixed]++; }
                        else PatchCounters()[kCdoWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCdoErrors]++; }
                return clone;
            }
            public Occupation CloneOrig(int careerLevel) { return null; } // receives Career.CloneCareerAtNewStartingLevel(int)
        }
    }
}

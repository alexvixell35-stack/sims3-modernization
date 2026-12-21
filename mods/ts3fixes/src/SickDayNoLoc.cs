using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // sickdaynolochh (tuning kSickDayNoLocHh, default on since 2026-12-21: EA intent; docs/968). EA bug fix: calling in sick in an active career.
    //
    // [verified, decompiled Occupation / Career / AcademicCareer / Phone.CallToTakeUnpaidTimeOff / RabbitHole] Occupation.CareerLoc
    // is null for every occupation but Career and AcademicCareer, and ActiveCareer keeps the base IsEligibleForUnpaidTimeOff
    // (true), so the phone offers "Call in sick" / "Take a fake sick day" to an active-career Sim 0-4 h before work. Then:
    //   (1) CallToTakeUnpaidTimeOff.OnCallFinished takes the paid day, counts the call, sets IsFakeSickDay and then reads
    //       occupation.CareerLoc.Owner.ObjectId: NullReferenceException. No approval TNS, CalledInSick stays false, no
    //       kCallInSick event, the interaction ends in a script error.
    //   (2) Occupation.RegularWorkDayEndAlarmHandler, when the caught roll hits, reads CareerLoc.Owner.ObjectId: the alarm
    //       throws before it clears mIsFakeSickDay, so the flag stays for good and the roll repeats every work day; the rest
    //       of the handler (end-of-day event, anniversary, ActiveCareer's assessed-Sims reset, perfect-day bonus, job
    //       location clear) is skipped each time it hits.
    //   (3) RabbitHole's exit step reads occupation.CareerLoc.Owner whenever IsFakeSickDay is set: every rabbit-hole visit of
    //       that Sim ends in a NullReferenceException for as long as the flag stays (a generic class, not hooked here).
    // Fix (both hooks are installed only when the switch is True in the package):
    //   - OnCallFinished: for a no-workplace occupation the hook runs EA's sick branch itself without the workplace
    //     thumbnail (boss thumbnail as EA, else none). A fake sick day is recorded in sSdnFakeDay instead of EA's flag, so (3)
    //     can never throw; "left home" is tracked as EA does (community lot at the call, kWentOut afterwards).
    //   - RegularWorkDayEndAlarmHandler: before EA's body, a pending fake sick day of a no-workplace occupation (ours, or
    //     EA's flag left by a vanilla call) gets EA's caught roll with EA's tunables, TNS and performance change, then EA's
    //     flag is cleared so EA's body skips its own roll and runs to its end.
    //   - World load: EA's flag on a no-workplace occupation of the active household is moved to sSdnFakeDay (ends (3) in
    //     a save where the vanilla call already ran).
    // Scope: only a Sim that phoned in sick is touched (a player order, completed as ordered). Every other call and every
    // occupation with a workplace runs EA's code unchanged. sSdnFakeDay is not saved: after a reload the pending caught roll
    // of that day is dropped (the Sim is not caught).
    // Counters [6960] sick calls finished by the hook, [6961] of those fake, [6962] day ends handled, [6963] caught,
    // [6964] EA flags moved at world load, [6965] errors; 6966-6969 spare. Would (switch off at run time, EA's code ran; the
    // hooks stay installed when the package had the switch on): [26300] a sick / fake call of a no-workplace occupation
    // (EA throws at CareerLoc.Owner), [26301] a work-day end with a pending fake sick day of one (EA's caught roll reads
    // CareerLoc). The detection is the same read-only test as the on path. Check: SickDayNoLocCheck.
    public static partial class Fixes
    {
        const int kSdn = 6960, kSdnWouldCall = 26300, kSdnWouldEnd = 26301;
        const BindingFlags kSdnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sSdnCall = typeof(Phone).GetNestedType("CallToTakeUnpaidTimeOff", kSdnAll);
        static readonly Type sSdnDef = sSdnCall == null ? null : sSdnCall.GetNestedType("Definition", kSdnAll);
        static readonly FieldInfo sSdnSick = sSdnDef == null ? null : sSdnDef.GetField("mIsSickLeave", kSdnAll);
        static readonly FieldInfo sSdnFake = sSdnDef == null ? null : sSdnDef.GetField("mIsFakeSickDay", kSdnAll);
        static readonly FieldInfo sSdnBase = typeof(Occupation).GetField("kFakeSickDayCaughtChanceBase", kSdnAll);
        static readonly FieldInfo sSdnLeft = typeof(Occupation).GetField("kFakeSickDayCaughtChanceLeftHomeMod", kSdnAll);
        static readonly FieldInfo sSdnTrait = typeof(Occupation).GetField("kFakeSickDayCaughtChanceTraitMod", kSdnAll);
        static readonly FieldInfo sSdnGreater = typeof(Occupation).GetField("kFakeSickDayGreaterChanceTraits", kSdnAll);
        static readonly FieldInfo sSdnLesser = typeof(Occupation).GetField("kFakeSickDayLesserChanceTraits", kSdnAll);
        static readonly Dictionary<ulong, bool> sSdnFakeDay = new Dictionary<ulong, bool>();  // SimDescriptionId -> left home
        static bool sSdnListening;
        static bool sSdnInstalled;  // set by ApplySickDayNoLoc (ApplyTuned) once both swaps are made

        static bool SdnHandles()
        {
            return sSdnCall != null && sSdnSick != null && sSdnFake != null && sSdnBase != null && sSdnLeft != null && sSdnTrait != null
                && sSdnGreater != null && sSdnLesser != null;
        }

        static void ApplySickDayNoLoc()
        {
            if (!Instantiator.kSickDayNoLocHh) return;  // default off: no hook, no listener (called from ApplyTuned: the package tuning is set there)
            if (!SdnHandles()) { AppliedLog().Add("sickdaynolochh: Phone.CallToTakeUnpaidTimeOff or Occupation tunables not found, not patched"); return; }
            Patch(typeof(Phone).GetNestedType("CallToTakeUnpaidTimeOff", kSdnAll), "OnCallFinished", Type.EmptyTypes, typeof(SdnCallHook), "FinishedHook", "FinishedOrig");
            Patch(typeof(Occupation), "RegularWorkDayEndAlarmHandler", Type.EmptyTypes, typeof(SdnEndHook), "EndHook", "EndOrig");
            sSdnInstalled = EpSwapCount(typeof(SdnCallHook)) > 0 && EpSwapCount(typeof(SdnEndHook)) > 0;
            TunedLog("kSickDayNoLocHh", sSdnInstalled, "sickdaynolochh hooks");
            World.OnWorldQuitEventHandler += delegate { sSdnFakeDay.Clear(); sSdnListening = false; };
        }

        // Instantiator's world-load list, after ApplyTuned: a handler added from ApplyTuned at the first world load would
        // not run for that load (the event's handler list is taken before it runs), so the load pass is called from there.
        internal static void SickDayNoLocWorldLoad()
        {
            if (!sSdnInstalled) return;  // no hooks: leave EA's flag alone
            try { SdnWorldLoad(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSdn + 5]++; }
        }

        public class SdnCallHook
        {
            public void FinishedHook()
            {
                Sim a = null; Occupation occ = null; bool fake = false, mine = false;
                try
                {
                    InteractionInstance ii = (InteractionInstance)(object)this;
                    a = ii.InstanceActor;
                    occ = a != null ? a.Occupation : null;
                    object def = ii.InteractionDefinition;
                    if (def != null && def.GetType() == sSdnDef)
                    {
                        fake = (bool)sSdnFake.GetValue(def);
                        bool sick = (bool)sSdnSick.GetValue(def);
                        mine = SickDayNoLocCore.CallNeedsFix(true, occ != null, occ != null && occ.CareerLoc != null,
                            sick || fake, ii.Cancelled || a == null || a.HasExitReason());
                        if (mine && !ShortcutOn("sickdaynolochh")) { PatchCounters()[kSdnWouldCall]++; mine = false; }  // would: EA's body throws
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdn + 5]++; mine = false; }
                if (!mine) { FinishedOrig(); return; }
                SdnFinishCall(a, occ, fake);
            }
            public void FinishedOrig() { } // receives Phone.CallToTakeUnpaidTimeOff.OnCallFinished()'s original body
        }

        // EA's sick branch of OnCallFinished, in EA's order, for an occupation without a workplace rabbit hole.
        static void SdnFinishCall(Sim a, Occupation occ, bool fake)
        {
            int[] c = PatchCounters();
            occ.TakePaidTimeOff(1);
            occ.TimesCalledInSick++;
            if (fake)
            {
                SimDescription d = a.SimDescription;
                if (d != null) sSdnFakeDay[d.SimDescriptionId] = a.LotCurrent != null && a.LotCurrent.IsCommunityLot;
                SdnListen();
                c[kSdn + 1]++;
            }
            object thumb = null;  // EA: the workplace, or the boss when there is one
            if (occ.Boss != null && occ.Boss.CreatedSim != null) thumb = occ.Boss.CreatedSim.ObjectId;
            a.ShowTNSIfSelectable(TNSNames.CallInSickApprovedTNS, thumb, a, a);
            occ.CalledInSick = true;
            EventTracker.SendEvent(EventTypeId.kCallInSick, a);
            c[kSdn]++;
        }

        // EA sets HasLeftHomeOnFakeSickDay where it sends kWentOut (Sim.OnLotChanged, a community lot).
        static void SdnListen()
        {
            if (sSdnListening) return;
            EventTracker.AddListener(EventTypeId.kWentOut, SdnWentOut);
            sSdnListening = true;
        }

        static ListenerAction SdnWentOut(Event e)
        {
            try
            {
                if (sSdnFakeDay.Count == 0) { sSdnListening = false; return ListenerAction.Remove; }
                Sim s = e != null ? e.Actor as Sim : null;
                SimDescription d = s != null ? s.SimDescription : null;
                if (d != null && sSdnFakeDay.ContainsKey(d.SimDescriptionId)) sSdnFakeDay[d.SimDescriptionId] = true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSdn + 5]++; }
            return ListenerAction.Keep;
        }

        public class SdnEndHook
        {
            public void EndHook()
            {
                try { SdnDayEnd((Occupation)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdn + 5]++; }
                EndOrig();
            }
            public void EndOrig() { } // receives Occupation.RegularWorkDayEndAlarmHandler()'s original body
        }

        // Before EA's body: the caught roll of a pending fake sick day of a no-workplace occupation, then EA's flag cleared.
        static void SdnDayEnd(Occupation occ)
        {
            if (occ == null || occ.CareerLoc != null) return;
            SimDescription d = occ.OwnerDescription;
            ulong id = d != null ? d.SimDescriptionId : 0;
            bool left = false;
            bool ours = id != 0 && sSdnFakeDay.TryGetValue(id, out left);
            bool ea = occ.IsFakeSickDay;
            if (!SickDayNoLocCore.EndNeedsFix(true, false, ea, ours)) return;
            if (!ShortcutOn("sickdaynolochh")) { PatchCounters()[kSdnWouldEnd]++; return; }  // would: EA's caught roll reads CareerLoc
            if (ours) sSdnFakeDay.Remove(id);
            if (ea && occ.HasLeftHomeOnFakeSickDay) left = true;
            bool punished = occ.HasReceivedFakeSickDayPunishment;
            Sim sim = d != null ? d.CreatedSim : null;
            occ.IsFakeSickDay = false;  // EA's body now skips its roll (the null CareerLoc read) and resets the other two flags
            int[] c = PatchCounters();
            c[kSdn + 2]++;
            if (!SickDayNoLocCore.Rolls(punished, sim != null)) return;
            float chance = SickDayNoLocCore.CaughtChance((float)sSdnBase.GetValue(null), (float)sSdnTrait.GetValue(null),
                sim.TraitManager.HasAnyElement((TraitNames[])sSdnGreater.GetValue(null)), sim.TraitManager.HasAnyElement((TraitNames[])sSdnLesser.GetValue(null)),
                left, (float)sSdnLeft.GetValue(null), occ.TimesCalledInSick, Occupation.kFakeSickDayCaughtChanceNumSickDaysMod,
                Occupation.kFakeSickDayCaughtChanceNumSickDaysModCap);
            if (!RandomUtil.RandomChance01(chance)) return;
            c[kSdn + 3]++;
            ObjectGuid thumb = ObjectGuid.InvalidObjectGuid;  // EA: the workplace
            StyledNotification.NotificationStyle style = StyledNotification.NotificationStyle.kGameMessageNegative;
            if (occ.Boss != null && occ.Boss.CreatedSim != null) { thumb = occ.Boss.CreatedSim.ObjectId; style = StyledNotification.NotificationStyle.kSimTalking; }
            sim.ShowTNSIfSelectable(Localization.LocalizeString(sim.IsFemale, "Gameplay/Careers/FakeSickDay:CaughtTNS", sim), style, thumb, sim.ObjectId);
            occ.UpdatePerformanceOrExperience(Occupation.kFakeSickDayCaughtPerfChange);
        }

        // A save where the vanilla call already ran: EA's flag on a no-workplace occupation makes every rabbit-hole exit throw.
        static void SdnWorldLoad()
        {
            if (!ShortcutOn("sickdaynolochh")) return;
            Household h = Household.ActiveHousehold;
            if (h == null) return;
            foreach (SimDescription d in h.SimDescriptions)
            {
                Occupation occ = d != null && d.CareerManager != null ? d.CareerManager.Occupation : null;
                if (occ == null || occ.CareerLoc != null || !occ.IsFakeSickDay) continue;
                sSdnFakeDay[d.SimDescriptionId] = occ.HasLeftHomeOnFakeSickDay;
                occ.IsFakeSickDay = false;
                PatchCounters()[kSdn + 4]++;
            }
            if (sSdnFakeDay.Count > 0) SdnListen();
        }

        // SickDayNoLocCheck run: the pure rules with controls and the handles. result: counters and switch.
        public static object SickDayNoLocCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "run")
            {
                bool ok = SickDayNoLocCore.CallNeedsFix(true, true, false, true, false)
                    && !SickDayNoLocCore.CallNeedsFix(true, true, true, true, false)    // control: a rabbit-hole career runs EA's body
                    && !SickDayNoLocCore.CallNeedsFix(true, true, false, false, false)  // control: unpaid time off runs EA's body
                    && !SickDayNoLocCore.CallNeedsFix(true, true, false, true, true)    // control: cancelled call
                    && !SickDayNoLocCore.CallNeedsFix(false, true, false, true, false)  // control: switch off
                    && SickDayNoLocCore.EndNeedsFix(true, false, true, false) && SickDayNoLocCore.EndNeedsFix(true, false, false, true)
                    && !SickDayNoLocCore.EndNeedsFix(true, true, true, false) && !SickDayNoLocCore.EndNeedsFix(true, false, false, false)
                    && SickDayNoLocCore.CaughtChance(0.15f, 0.05f, false, false, true, 0.1f, 5, 0.02f, 0.2f) > 0.349f
                    && SickDayNoLocCore.CaughtChance(0.15f, 0.05f, false, false, true, 0.1f, 5, 0.02f, 0.2f) < 0.351f;
                return "SickDayNoLocCheck run: rules " + (ok ? "ok" : "WRONG") + ", handles " + (SdnHandles() ? "ok" : "MISSING") + ", live " + CkLive("sickdaynolochh");
            }
            // result: one log line (queue logRequire reads ts3native.log). would = EA's throwing path ran with the switch off.
            string line = "sickdaynolochh result (switch " + (ShortcutOn("sickdaynolochh") ? "on" : "off") + "): would " + kSdnWouldCall + "=" + c[kSdnWouldCall]
                + ", fixed " + kSdn + "=" + c[kSdn] + ", errors " + (kSdn + 5) + "=" + c[kSdn + 5] + ", fake " + (kSdn + 1) + "=" + c[kSdn + 1]
                + ", day end would " + kSdnWouldEnd + "=" + c[kSdnWouldEnd] + ", day ends " + (kSdn + 2) + "=" + c[kSdn + 2] + ", caught " + (kSdn + 3) + "=" + c[kSdn + 3]
                + ", flags moved " + (kSdn + 4) + "=" + c[kSdn + 4] + ", pending " + sSdnFakeDay.Count;
            if (what == "result") DiagLine(line);
            return line;
        }
    }
}

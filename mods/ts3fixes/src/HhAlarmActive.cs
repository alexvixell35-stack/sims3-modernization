using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // hhalarmactive (tuning kHhAlarmActive, ON by default, EA intent; docs/3805). The repo man comes back to a household
    // that is no longer played, and both household service alarms throw when the household has no home lot any more.
    //
    // [verified, decompiled] Household.SetRepomanRevisitTrigger (RepomanSituation, unpaid bills) arms a 24-hour alarm only
    // `if (IsActive ...)`; Household.SetSocialWorkerTrigger the same for the social worker. On a household switch
    // PlumbBob.CheckForChangeInActiveHousehold calls the old household's ResetSocialWorkerTrigger, but nothing removes the
    // repo man alarm: 24 hours later TriggerRepoman sends Repoman.MakeServiceRequest to the old (now NPC) household's lot,
    // and the repo man takes their things. If the household moved out meanwhile (mLotHome null), Service.MakeServiceRequest
    // reads lot.LotId and throws inside the alarm; TriggerSocialWorkerForChildAbuse the same after a move-out.
    // Fix: when either alarm fires, EA's own arming test is checked again (IsActive, a home lot; with no Sim selected at all,
    // a moment between selections, the household counts as still active). If it no longer holds, the
    // service is not requested and the household's trigger state is cleared as EA clears it after firing (mRepomanTrigger
    // invalid; EA's ResetSocialWorkerTrigger), so a later arming works. Otherwise EA's method runs unchanged.
    //
    // Counters: [36450] would (an alarm fired for a household no longer active or without a home lot, switch off), [36451]
    // fixed: repo man not sent, [36452] errors, [36453] fixed: social worker check skipped.
    public static partial class Fixes
    {
        const int kHaaWould = 36450, kHaaRepo = 36451, kHaaErrors = 36452, kHaaSocial = 36453;
        static readonly FieldInfo sHaaRepoField = typeof(Household).GetField("mRepomanTrigger", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyHhAlarmActive()
        {
            if (!ShortcutOn("hhalarmactive")) return;
            Patch(typeof(Household), "TriggerRepoman", Type.EmptyTypes, typeof(HaaRepoHook), "RepoHook", "RepoOrig");
            Patch(typeof(Household), "TriggerSocialWorkerForChildAbuse", Type.EmptyTypes, typeof(HaaSocialHook), "SocialHook", "SocialOrig");
        }

        // Pure: EA's arming test, checked again when the alarm fires.
        internal static bool HaaStillWanted(bool isActive, bool hasLot) { return isActive && hasLot; }

        static bool HaaStale(Household h, out bool err)
        {
            err = false;
            try { return !HaaStillWanted(h.IsActive || Sim.ActiveActor == null, h.LotHome != null); }  // no Sim selected (a moment between selections): EA's
            catch (ResetException) { throw; }
            catch (Exception) { err = true; PatchCounters()[kHaaErrors]++; return false; }
        }

        public static object HhAlarmActiveResult(string what)
        {
            int[] c = PatchCounters();
            string line = "hhalarmactive result (switch " + (ShortcutOn("hhalarmactive") ? "on" : "off") + "): would " + kHaaWould + "=" + c[kHaaWould]
                + ", fixed " + kHaaRepo + "=" + c[kHaaRepo] + ", errors " + kHaaErrors + "=" + c[kHaaErrors] + ", social skipped " + kHaaSocial + "=" + c[kHaaSocial];
            if (what == "result") { DiagLine(line); return line; }
            bool rows = HaaStillWanted(true, true) && !HaaStillWanted(false, true) && !HaaStillWanted(true, false) && sHaaRepoField != null;
            return "hhalarmactive check: rows=" + rows + "; " + line;
        }

        public class HaaRepoHook
        {
            public void RepoHook()
            {
                Household h = (Household)(object)this;
                bool err;
                if (!HaaStale(h, out err)) { RepoOrig(); return; }
                int[] c = PatchCounters();
                if (!ShortcutOn("hhalarmactive")) { c[kHaaWould]++; RepoOrig(); return; }
                try { if (sHaaRepoField != null) sHaaRepoField.SetValue(h, AlarmHandle.kInvalidHandle); }
                catch (Exception) { c[kHaaErrors]++; }
                c[kHaaRepo]++;
            }
            public void RepoOrig() { }
        }

        public class HaaSocialHook
        {
            public void SocialHook()
            {
                Household h = (Household)(object)this;
                bool err;
                if (!HaaStale(h, out err)) { SocialOrig(); return; }
                int[] c = PatchCounters();
                if (!ShortcutOn("hhalarmactive")) { c[kHaaWould]++; SocialOrig(); return; }
                try { h.ResetSocialWorkerTrigger(); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHaaErrors]++; }
                c[kHaaSocial]++;
            }
            public void SocialOrig() { }
        }
    }
}

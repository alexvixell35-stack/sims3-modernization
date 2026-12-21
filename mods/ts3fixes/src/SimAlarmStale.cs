using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // simalarmstale / simalarmstalehh (tunings kSimAlarmStale / kSimAlarmStaleHousehold, off by default; docs/2410). EA bug fix.
    //
    // [verified, decompiled HealthManager / PrivateEye / AlarmManager / SimDescription.Instantiate] Saved SimDescription-level
    // data keeps the handle of an alarm owned by the Sim object (Sim.AddAlarm puts it in AlarmManager.Global, indexed by the
    // Sim), and only the alarm's own callback resets the handle. AlarmManager.OnDispose drops the alarm when the Sim object
    // goes (a townie despawned, a household rebuilt after a trip, any re-creation of the Sim), and the handle stays set. EA's
    // re-arm is gated on "handle == kInvalidHandle", so it never re-arms:
    // - HealthManager.mSickCheckAlarm ("Periodic Sick Alarm", TimedSickCheck): HealthManager.Startup (run by
    //   SimDescription.Instantiate) arms it only when the handle is invalid, so the Sim's periodic illness check stops for good;
    // - HealthManager.mSickIncubationAlarm (ActivateSickness): GetSick needs the handle invalid, so the Sim can never catch
    //   an illness again;
    // - PrivateEye.mOpportunitiesAlarmHandle (PlaceOpportunityCall): OnStartup / OnSetupWorkDayAlarms schedule the next case
    //   call only when the handle is invalid, so the private eye gets no more case calls;
    // - ActiveFireFighter.mGratefulSimAlarm (PlaceGratefulCall): StartGratefulSimAlarm arms the thank-you call only when the
    //   handle is invalid, so the firefighter gets no more thank-you calls; mReturnToStationAlarm (ReturnToStation):
    //   StartReturnToStationAlarm arms only when invalid, and CanWorkFromCurrentLot counts a set handle as "may work from
    //   this lot", so the firefighter no longer returns to the station by itself and counts as at work on any lot. EA's
    //   OnDispose (run when the Sim object goes) leaves both handles set; only LeaveJobNow clears them;
    // - InventingSkill.mDetonateWarningHandle (ForgetDetonateAlarmCallback): NotifyOfCommunityDetonation warns first and fines
    //   only while the handle is set, so with a dead alarm every later detonation is fined without the warning.
    // Fix: before EA's HealthManager.Startup, PrivateEye.OnStartup, PrivateEye.OnSetupWorkDayAlarms, ActiveFireFighter.OnStartup
    // and InventingSkill.NotifyOfCommunityDetonation, a handle under which
    // AlarmManager.Global keeps no timer running this object's callback is reset to kInvalidHandle, so EA's own gated re-arm
    // runs. The handle is written directly (EA's RemoveAlarm on it could hit another alarm that reuses the number). Only with an
    // instantiated Sim (EA's re-arm needs one). A pending alarm, or a table that cannot be read, is left to EA.
    // Same shape as deflectcooldown (docs/2163, CelebrityManager) and gumballstale (docs/2390).
    // The handles are saved Sim data: household / unknown-scope Sims need simalarmstalehh.
    //
    // Counters: [12900] stale handles reset (non-household), [12901] reset (household), [12902] household left to EA
    // (simalarmstalehh off), [12903] stale handles seen with both switches off, [12904] errors.
    // Check: SimAlarmStaleChecks.cs.
    public static partial class Fixes
    {
        const int kSasNpc = 12900, kSasHh = 12901, kSasHhLeft = 12902, kSasSeenOff = 12903, kSasErrors = 12904;
        const BindingFlags kSasAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sSasSickCheck = typeof(HealthManager).GetField("mSickCheckAlarm", kSasAll);
        static readonly FieldInfo sSasIncubation = typeof(HealthManager).GetField("mSickIncubationAlarm", kSasAll);
        static readonly FieldInfo sSasOwner = typeof(HealthManager).GetField("mOwnerDescription", kSasAll);
        static readonly FieldInfo sSasPeOpp = typeof(PrivateEye).GetField("mOpportunitiesAlarmHandle", kSasAll);
        static readonly FieldInfo sSasFfGrateful = typeof(ActiveFireFighter).GetField("mGratefulSimAlarm", kSasAll);
        static readonly FieldInfo sSasFfReturn = typeof(ActiveFireFighter).GetField("mReturnToStationAlarm", kSasAll);
        static readonly FieldInfo sSasDetonate = typeof(InventingSkill).GetField("mDetonateWarningHandle", kSasAll);
        static readonly FieldInfo sSasTimers = typeof(AlarmManager).GetField("mTimers", kSasAll);

        static void ApplySimAlarmStale()
        {
            if (sSasTimers == null) { AppliedLog().Add("simalarmstale: AlarmManager.mTimers not found, not patched"); return; }
            if (sSasSickCheck != null && sSasIncubation != null && sSasOwner != null)
                Patch(typeof(HealthManager), "Startup", Type.EmptyTypes, typeof(SasHealthHook), "StartupHook", "StartupOrig");
            else AppliedLog().Add("simalarmstale: HealthManager handles not found, HealthManager.Startup not patched");
            if (sSasPeOpp != null)
            {
                Patch(typeof(PrivateEye), "OnStartup", Type.EmptyTypes, typeof(SasPeHook), "StartupHook", "StartupOrig");
                Patch(typeof(PrivateEye), "OnSetupWorkDayAlarms", new Type[] { typeof(bool) }, typeof(SasPeHook), "SetupHook", "SetupOrig");
            }
            else AppliedLog().Add("simalarmstale: PrivateEye.mOpportunitiesAlarmHandle not found, PrivateEye not patched");
            if (sSasFfGrateful != null && sSasFfReturn != null)
                Patch(typeof(ActiveFireFighter), "OnStartup", Type.EmptyTypes, typeof(SasFfHook), "StartupHook", "StartupOrig");
            else AppliedLog().Add("simalarmstale: ActiveFireFighter handles not found, ActiveFireFighter not patched");
            if (sSasDetonate != null)
                Patch(typeof(InventingSkill), "NotifyOfCommunityDetonation", new Type[] { typeof(float), typeof(bool) }, typeof(SasInvHook), "NotifyHook", "NotifyOrig");
            else AppliedLog().Add("simalarmstale: InventingSkill.mDetonateWarningHandle not found, InventingSkill not patched");
        }

        // ---- decision (also used by the check): 0 = leave, 1 = reset the stale handle, 2 = household left to EA ----
        internal static int SasDecide(bool on, bool onHh, bool household, bool stale)
        {
            if (!stale) return 0;
            if (household) return onHh ? 1 : (on ? 2 : 0);
            return on ? 1 : 0;
        }

        // Stale: the handle is set, the alarm table was read, and none of the timers kept under the handle runs `callback` on
        // `owner` (callbacks[i] = method name, mine[i] = delegate target is the owner). Anything unknown keeps EA's handle.
        internal static bool SasStale(bool handleSet, bool tableKnown, string[] callbacks, bool[] mine, string callback)
        {
            if (!handleSet || !tableKnown || callbacks == null || mine == null || callbacks.Length != mine.Length) return false;
            for (int i = 0; i < callbacks.Length; i++)
                if (mine[i] && callbacks[i] == callback) return false;
            return true;
        }

        // Is the handle in `field` on `owner` stale? (false when unset, unreadable or pending)
        internal static bool SasHandleStale(object owner, FieldInfo field, string callback)
        {
            AlarmHandle h = (AlarmHandle)field.GetValue(owner);
            if (h == AlarmHandle.kInvalidHandle) return false;
            AlarmManager m = AlarmManager.Global;
            IDictionary timers = m == null ? null : sSasTimers.GetValue(m) as IDictionary;
            if (timers == null) return false;
            IList list = timers.Contains(h) ? timers[h] as IList : null;
            int n = list == null ? 0 : list.Count;
            string[] cbs = new string[n];
            bool[] mine = new bool[n];
            for (int i = 0; i < n; i++)
            {
                object t = list[i];
                FieldInfo cbf = t == null ? null : t.GetType().GetField("CallBack", kSasAll);
                Delegate cb = cbf == null ? null : cbf.GetValue(t) as Delegate;
                if (cb == null) { cbs[i] = ""; continue; }
                cbs[i] = cb.Method.Name;
                mine[i] = object.ReferenceEquals(cb.Target, owner);
            }
            return SasStale(true, true, cbs, mine, callback);
        }

        // Reset stale handles on one owner. Pairs: field, callback name.
        static void SasSweep(object owner, SimDescription d, FieldInfo f1, string cb1, FieldInfo f2, string cb2)
        {
            int[] c = PatchCounters();
            try
            {
                if (owner == null || d == null || d.CreatedSim == null) return;
                bool s1 = f1 != null && SasHandleStale(owner, f1, cb1);
                bool s2 = f2 != null && SasHandleStale(owner, f2, cb2);
                if (!s1 && !s2) return;
                bool on = ShortcutOn("simalarmstale"), onHh = ShortcutOn("simalarmstalehh");
                if (!on && !onHh) { c[kSasSeenOff]++; return; }
                bool hh = IsPlayerDesc(d);
                int r = SasDecide(on, onHh, hh, true);
                if (r == 2) { c[kSasHhLeft]++; return; }
                if (r != 1) return;
                if (s1) { f1.SetValue(owner, AlarmHandle.kInvalidHandle); c[hh ? kSasHh : kSasNpc]++; }
                if (s2) { f2.SetValue(owner, AlarmHandle.kInvalidHandle); c[hh ? kSasHh : kSasNpc]++; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSasErrors]++; }
        }

        public class SasHealthHook
        {
            public void StartupHook()
            {
                object self = this;
                SasSweep(self, sSasOwner.GetValue(self) as SimDescription, sSasSickCheck, "TimedSickCheck", sSasIncubation, "ActivateSickness");
                StartupOrig();
            }
            public void StartupOrig() { } // HealthManager.Startup
        }

        public class SasPeHook
        {
            public void StartupHook()
            {
                PrivateEye pe = (PrivateEye)(object)this;
                SasSweep(pe, pe.OwnerDescription, sSasPeOpp, "PlaceOpportunityCall", null, null);
                StartupOrig();
            }
            public void StartupOrig() { } // PrivateEye.OnStartup
            public void SetupHook(bool removeJobCreationAlarms)
            {
                PrivateEye pe = (PrivateEye)(object)this;
                SasSweep(pe, pe.OwnerDescription, sSasPeOpp, "PlaceOpportunityCall", null, null);
                SetupOrig(removeJobCreationAlarms);
            }
            public void SetupOrig(bool removeJobCreationAlarms) { } // PrivateEye.OnSetupWorkDayAlarms
        }

        public class SasFfHook
        {
            public void StartupHook()
            {
                ActiveFireFighter ff = (ActiveFireFighter)(object)this;
                SasSweep(ff, ff.OwnerDescription, sSasFfGrateful, "PlaceGratefulCall", sSasFfReturn, "ReturnToStation");
                StartupOrig();
            }
            public void StartupOrig() { } // ActiveFireFighter.OnStartup
        }

        public class SasInvHook
        {
            public void NotifyHook(float damageDone, bool fromSmashing)
            {
                InventingSkill sk = (InventingSkill)(object)this;
                SasSweep(sk, sk.SkillOwner, sSasDetonate, "ForgetDetonateAlarmCallback", null, null);
                NotifyOrig(damageDone, fromSmashing);
            }
            public void NotifyOrig(float damageDone, bool fromSmashing) { } // InventingSkill.NotifyOfCommunityDetonation
        }
    }
}

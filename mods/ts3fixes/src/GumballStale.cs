using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // gumballstale / gumballstalehh (tunings kGumballStale / kGumballStaleHousehold, off by default; docs/2390). EA bug fix in
    // the gumball machine (store object).
    //
    // [verified, decompiled] GumballMachine.ValidateForGumballSickness keeps the last eater in mGumballUser (saved). On that
    // Sim's second gumball it arms a 40-minute "RepeatingGumballAlarm" on the Sim (AlarmType.DeleteOnReset) and keeps the
    // handle in mRepeatingGumballUser; only that alarm's callback (CleanGumballEatCallback) clears both fields. Each further
    // gumball while the handle is set rolls Nauseous or Sugar Rush. The alarm is owned by the Sim, so it is removed when the
    // Sim is reset (DeleteOnReset) or disposed (AlarmManager.OnDispose), and the callback never runs:
    // - Sim reset: the handle stays set and the Sim stays the stored user, so every gumball that Sim eats from then on rolls
    //   the sickness / sugar rush, with no 40-minute window, for good;
    // - Sim disposed (went home, moved out, deleted): the machine keeps the gone Sim as its user, so no other Sim's eating is
    //   ever tracked again on that machine.
    // Fix: before EA's ValidateForGumballSickness, a stored user that has been destroyed or disposed, or a set handle whose
    // alarm is no longer pending, is released the way EA's callback releases it (both fields cleared), so EA's own first-use
    // path starts again. A pending alarm and a live user are left to EA. Only the stale state is touched.
    // The fields are saved machine data: a machine on the active household's home lot, or a household or unknown-scope user,
    // needs gumballstalehh.
    //
    // Counters: [12840] stale state released (non-household), [12841] released (household), [12842] household left to EA
    // (gumballstalehh off), [12843] stale state seen with both switches off, [12844] errors.
    // Check: GumballStaleChecks.cs.
    public static partial class Fixes
    {
        const int kGbsNpc = 12840, kGbsHh = 12841, kGbsHhLeft = 12842, kGbsSeenOff = 12843, kGbsErrors = 12844;
        const BindingFlags kGbsAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sGbsUser = typeof(GumballMachine).GetField("mGumballUser", kGbsAll);
        static readonly FieldInfo sGbsAlarm = typeof(GumballMachine).GetField("mRepeatingGumballUser", kGbsAll);

        static void ApplyGumballStale()
        {
            if (sGbsUser == null || sGbsAlarm == null) { AppliedLog().Add("gumballstale: GumballMachine.mGumballUser / mRepeatingGumballUser not found, not patched"); return; }
            Patch(typeof(GumballMachine), "ValidateForGumballSickness", new Type[] { typeof(Sim) }, typeof(GbsValidateHook), "ValidateHook", "ValidateOrig");
        }

        // ---- decision (also used by the check): 0 = leave, 1 = release the stale state, 2 = household left to EA ----
        internal static int GbsDecide(bool on, bool onHh, bool household, bool stale)
        {
            if (!stale) return 0;  // no user, or a live user with a pending alarm: EA's callback ends it
            if (household) return onHh ? 1 : (on ? 2 : 0);
            return on ? 1 : 0;
        }

        // Stale: the stored user was destroyed or disposed, or the handle is set but its alarm is gone (the Sim was reset).
        internal static bool GbsStale(Sim user, bool handleSet, bool alarmPending)
        {
            if (user != null && (user.HasBeenDestroyed || user.InteractionQueue == null)) return true;
            return handleSet && !alarmPending;
        }

        static void GbsSweep(GumballMachine m)
        {
            int[] c = PatchCounters();
            try
            {
                if (m == null || sGbsUser == null || sGbsAlarm == null) return;
                Sim user = sGbsUser.GetValue(m) as Sim;
                AlarmHandle h = (AlarmHandle)sGbsAlarm.GetValue(m);
                bool handleSet = h != AlarmHandle.kInvalidHandle;
                if (user == null && !handleSet) return;
                bool pending = handleSet && AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
                if (!GbsStale(user, handleSet, pending)) return;
                bool on = ShortcutOn("gumballstale"), onHh = ShortcutOn("gumballstalehh");
                if (!on && !onHh) { c[kGbsSeenOff]++; return; }
                SimDescription d = null;
                try { if (user != null) d = user.SimDescription; } catch (Exception) { }
                Household active = Household.ActiveHousehold;
                bool hh = d == null || IsPlayerDesc(d) || (active != null && m.LotCurrent != null && m.LotCurrent == active.LotHome);
                int r = GbsDecide(on, onHh, hh, true);
                if (r == 2) { c[kGbsHhLeft]++; return; }
                if (r != 1) return;
                if (handleSet) AlarmManager.Global.RemoveAlarm(h);  // gone already; harmless if so
                sGbsAlarm.SetValue(m, AlarmHandle.kInvalidHandle);  // EA's CleanGumballEatCallback release
                sGbsUser.SetValue(m, null);
                c[hh ? kGbsHh : kGbsNpc]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGbsErrors]++; }
        }

        public class GbsValidateHook
        {
            public void ValidateHook(Sim actor)
            {
                GbsSweep((GumballMachine)(object)this);
                ValidateOrig(actor);
            }
            public void ValidateOrig(Sim actor) { } // GumballMachine.ValidateForGumballSickness
        }
    }
}

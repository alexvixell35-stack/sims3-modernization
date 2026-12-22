using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // faithfulawaytns (tuning kFaithfulAwayTns, ON by default, restores EA intent; docs/5300 section 3). The Faithful /
    // Eternally Faithful notification names the partner when the partner lives in another world.
    //
    // [verified, decompiled] RomanceVisibilityState.UpdateSimReputation: for a pure-track reputation the partner id is
    // looked up with SimDescription.Find; when only MiniSimDescription.Find knows it (the partner lives in another world),
    // EA's branch passes the SimDescription variable, which is null there, to SetReputationHelper. The reputation is set,
    // but the helper's target-less path returns before the notification for Faithful and Eternally Faithful, so the
    // player never hears of it. EA passes MiniSimDescription to localized strings elsewhere (SocialCallback break-up
    // texts, InformationLearnedAboutSim), so the name token takes it.
    // Fix: after EA's method, when it changed the reputation to Faithful / Eternally Faithful with notifications asked
    // for, and EA's GetPureReputation names a partner that only MiniSimDescription.Find knows, the notification EA's
    // helper would have shown is shown with the mini description (EA's TNS id, EA's LocalizeReputationKey text). Nothing
    // else changes; the reputation itself is EA's.
    // Not fixed (rare, EA's state kept): a partner id that neither Find knows leaves the reputation unchanged.
    //
    // Counters: [45405] notification shown, [45406] would (runtime switch off), [45407] errors.
    public static partial class Fixes
    {
        const int kFawFixed = 45405, kFawWould = 45406, kFawErrors = 45407;
        static readonly MethodInfo sFawPure = typeof(RomanceVisibilityState).GetMethod("GetPureReputation", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly MethodInfo sFawKey = typeof(RomanceVisibilityState).GetMethod("LocalizeReputationKey", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
            null, new Type[] { typeof(bool), typeof(string), typeof(object[]) }, null);

        static void ApplyFaithfulAway()
        {
            if (!ShortcutOn("faithfulawaytns")) return;
            if (sFawPure == null || sFawKey == null) { AppliedLog().Add("faithfulawaytns: not found: RomanceVisibilityState.GetPureReputation / LocalizeReputationKey"); return; }
            Patch(typeof(RomanceVisibilityState), "UpdateSimReputation", new Type[] { typeof(SimDescription), typeof(bool) }, typeof(FawHook), "UpdateHook", "UpdateOrig");
        }

        // Pure: did this call give a pure-track reputation the notification is about?
        internal static bool FawPureChange(Reputation before, Reputation after, bool notify)
        {
            return notify && before != after && (after == Reputation.Faithful || after == Reputation.EternallyFaithful);
        }

        static void FawAfter(SimDescription sd, bool notify, Reputation before)
        {
            if (sd == null || !FawPureChange(before, sd.Reputation, notify)) return;
            Sim cs = sd.CreatedSim;
            if (cs == null || !cs.IsSelectable) return;   // EA's notification is ShowTNSIfSelectable
            object[] a = new object[] { sd, 0UL, TNSNames.Invalid };
            Reputation pure = (Reputation)sFawPure.Invoke(null, a);
            ulong id = (ulong)a[1];
            TNSNames tns = (TNSNames)a[2];
            if (pure != sd.Reputation || id == 0 || tns == TNSNames.Invalid) return;
            if (SimDescription.Find(id) != null) return;   // EA named the partner itself
            MiniSimDescription mini = MiniSimDescription.Find(id);
            if (mini == null) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("faithfulawaytns")) { c[kFawWould]++; return; }
            string text = (string)sFawKey.Invoke(null, new object[] { cs.IsFemale, sd.Reputation.ToString(), new object[0] });
            cs.ShowTNSIfSelectable(tns, null, cs, cs, mini, text);
            c[kFawFixed]++;
        }

        public class FawHook
        {
            public static void UpdateHook(SimDescription sim, bool bTriggerReputationNotification)
            {
                Reputation before = sim == null ? Reputation.None : sim.Reputation;
                UpdateOrig(sim, bTriggerReputationNotification);
                try { FawAfter(sim, bTriggerReputationNotification, before); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFawErrors]++; }
            }
            public static void UpdateOrig(SimDescription sim, bool bTriggerReputationNotification) { } // receives RomanceVisibilityState.UpdateSimReputation's body
        }
    }
}

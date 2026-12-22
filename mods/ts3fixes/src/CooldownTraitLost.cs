using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cooldowntraitlost (tuning kCooldownTraitLost, ON by default, restores EA intent; docs/2138). One switch, two siblings.
    //
    // [verified, decompiled Boat+RewardReleaseTheKraken / AcademicCourse+AttendUniversityClassInRabbitHole / AlarmManager] EA marks a
    // cooldown with a hidden trait in the Sim's TraitManager (saved with the SimDescription) and clears it from an alarm owned by
    // the Sim object; that alarm's callback is the only RemoveElement of the trait in the game:
    // - Release the Kraken: PlaceInteractionOnCooldown adds KrakenCooldownHiddenTrait and Actor.AddAlarm(12 h, MakeInteractionAvailable).
    //   The Definition's Test refuses the interaction ("KrakenCooldownTooltip") while the trait is there.
    // - University class: leaving class, a student without RecentlyGotUniversityOpportunity may get a class opportunity; EA then adds
    //   the trait and AlarmManager.Global.AddAlarm(16 h, RemoveRecentlyGotUniversityOpportunityAlarm, owner Actor). While the trait is
    //   there no class gives an opportunity.
    // AlarmManager.OnDispose drops a disposed owner's alarms. A trip (vacation, university, future, the return home), or any other
    // re-creation of the Sim object, inside the cooldown leaves the trait for good: Kraken greyed out, no more class opportunities.
    // Fix (lazy, at the read site): before EA's Kraken Definition.Test and before EA's AttendUniversityClassInRabbitHole.InRabbitHole,
    // a Sim whose trait is set while its Sim object holds no pending alarm with that callback loses the trait through EA's
    // TraitManager.RemoveElement, which is what the lost alarm would have done. A pending alarm or an unreadable table keeps the
    // trait. All Sims (an EA-intent restoration: no teleport, fake or new save data).
    //
    // Counters: [28624] Kraken cooldown trait removed, [28625] University opportunity trait removed, [28626] would (a stale trait
    // seen with the runtime switch off: kept), [28627] errors. Check: CooldownTraitLostChecks.cs.
    public static partial class Fixes
    {
        const int kCtltKraken = 28624, kCtltUni = 28625, kCtltWould = 28626, kCtltErrors = 28627;
        const string kCtltKrakenCb = "MakeInteractionAvailable", kCtltUniCb = "RemoveRecentlyGotUniversityOpportunityAlarm";
        static readonly FieldInfo sCtltIndex = typeof(AlarmManager).GetField("mGameObjectIndex", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sCtltTimers = typeof(AlarmManager).GetField("mTimers", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static Type CtltKrakenDef()
        {
            Type t = typeof(Boat).GetNestedType("RewardReleaseTheKraken", BindingFlags.Public | BindingFlags.NonPublic);
            return t == null ? null : t.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        }

        static void ApplyCooldownTraitLost()
        {
            if (!ShortcutOn("cooldowntraitlost")) return;
            if (sCtltIndex == null || sCtltTimers == null) { AppliedLog().Add("cooldowntraitlost: AlarmManager index or timers not found, not patched"); return; }
            Type def = CtltKrakenDef();
            if (def != null)
                Patch(def, "Test", new Type[] { typeof(Sim), typeof(Boat), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(CtltKrakenHook), "TestHook", "TestOrig");
            else AppliedLog().Add("cooldowntraitlost: Boat+RewardReleaseTheKraken+Definition not found, Kraken not patched");
            Patch(typeof(AcademicCourse.AttendUniversityClassInRabbitHole), "InRabbitHole", Type.EmptyTypes, typeof(CtltUniHook), "InHook", "InOrig");
        }

        // Pure (also used by the check): the trait is stale when it is set, the owner's alarms were read and none of them runs the callback.
        internal static bool CtltStale(bool hasTrait, bool known, string[] callbacks, string callback)
        {
            if (!hasTrait || !known || callbacks == null) return false;
            foreach (string cb in callbacks) if (cb == callback) return false;
            return true;
        }

        // Callback names of the alarms AlarmManager.Global keeps for this owner. Null: the table could not be read.
        internal static string[] CtltOwnerCallbacks(IAlarmOwner owner)
        {
            AlarmManager m = AlarmManager.Global;
            IDictionary index = m == null ? null : sCtltIndex.GetValue(m) as IDictionary;
            IDictionary timers = m == null ? null : sCtltTimers.GetValue(m) as IDictionary;
            if (index == null || timers == null || owner == null) return null;
            IList handles = index.Contains(owner) ? index[owner] as IList : null;
            System.Collections.Generic.List<string> r = new System.Collections.Generic.List<string>();
            if (handles == null) return r.ToArray();
            foreach (object h in handles)
            {
                IList list = timers.Contains(h) ? timers[h] as IList : null;
                if (list == null) continue;
                foreach (object t in list)
                {
                    FieldInfo cbf = t == null ? null : t.GetType().GetField("CallBack", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    Delegate cb = cbf == null ? null : cbf.GetValue(t) as Delegate;
                    if (cb != null) r.Add(cb.Method.Name);
                }
            }
            return r.ToArray();
        }

        // The repair at the read site: EA's RemoveElement when the clearing alarm is gone.
        static void CtltRepair(Sim sim, TraitNames trait, string callback, int fixedSlot)
        {
            if (sim == null || sim.TraitManager == null || !sim.TraitManager.HasElement(trait)) return;
            int[] c = PatchCounters();
            try
            {
                string[] cbs = CtltOwnerCallbacks(sim);
                if (!CtltStale(true, cbs != null, cbs, callback)) return;
                if (!ShortcutOn("cooldowntraitlost")) { c[kCtltWould]++; return; } // runtime switch off: EA's trait kept
                sim.TraitManager.RemoveElement(trait);
                c[fixedSlot]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCtltErrors]++; }
        }

        public class CtltKrakenHook
        {
            public bool TestHook(Sim a, Boat target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                CtltRepair(a, TraitNames.KrakenCooldownHiddenTrait, kCtltKrakenCb, kCtltKraken);
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, Boat target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // Boat+RewardReleaseTheKraken+Definition.Test
        }

        public class CtltUniHook
        {
            public bool InHook()
            {
                CtltRepair(((AcademicCourse.AttendUniversityClassInRabbitHole)(object)this).Actor, TraitNames.RecentlyGotUniversityOpportunity, kCtltUniCb, kCtltUni);
                return InOrig();
            }
            public bool InOrig() { return false; } // receives AcademicCourse+AttendUniversityClassInRabbitHole.InRabbitHole's original body
        }
    }
}

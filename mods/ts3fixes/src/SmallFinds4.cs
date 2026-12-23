using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12336: small finds, fourth part. All ON by default, read per call; the hooks always go in. [verified, decompiled]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   sleepflagreset [117471-117473] a Sim whose sleep was ended by a reset no longer counts as asleep
    //   massagetowel   [117474-117476] the guest of a massage that did not happen gets his clothes back
    //   stylist7       [117477-117479] styling skill 7 between two NPCs: the lost point in EA's table (015 for 0.15)
    public static partial class Fixes
    {
        const int kSfkqSleep = 117471, kSfkqTowel = 117474, kSfkqStyle = 117477;
        const BindingFlags kSfkqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sSfkqResetInfo = typeof(GameObject).GetNestedType("ResetInformation", kSfkqAll);
        static readonly Type sSfkqGuestOrder = typeof(MassageTable).GetNestedType("GetMassage", kSfkqAll);
        static readonly FieldInfo sSfkqSlept = typeof(Sim).GetField("mStartedSleepingTime", kSfkqAll);

        // The case is there: count it. True: the switch is on, do it.
        static bool SfkqCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void SfkqError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplySmallFinds4()
        {
            if (sSfkqResetInfo == null) AppliedLog().Add("sleepflagreset, massagetowel: GameObject.ResetInformation not found, Sim.DoReset not patched");
            else Patch(typeof(Sim), "DoReset", new Type[] { sSfkqResetInfo }, typeof(SfkqResetHook), "Hook", "Orig");
            if (sSfkqGuestOrder == null) AppliedLog().Add("massagetowel: MassageTable.GetMassage not found, not patched");
            else Patch(sSfkqGuestOrder, "Run", Type.EmptyTypes, typeof(SfkqGuestHook), "Hook", "Orig");
            Patch(typeof(Styling), "GetMakeoverFailureChance", new Type[] { typeof(int), typeof(bool) }, typeof(SfkqStyleHook), "Hook", "Orig");
            World.OnWorldLoadFinishedEventHandler += delegate { SfkqHeal(); };
        }

        public class SfkqResetHook  // `this` is the Sim
        {
            // EA's reset ends every order of the Sim (InteractionQueue.OnReset), so nothing of his can go on sleeping behind it.
            protected void Hook(object resetInformation)
            {
                Sim s = (Sim)(object)this;
                bool idle = false, towel = false, skipped = false;
                try
                {
                    skipped = GameStates.IsEarlyDepartureSim(s.SimDescription.SimDescriptionId);  // EA's reset then does nothing
                    idle = s.CurrentInteraction == null;
                    towel = !skipped && SfkqTowelOn(s);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SfkqError("massagetowel", kSfkqTowel, e); }
                Orig(resetInformation);
                if (skipped) return;
                try { if (s.IsSleeping && SfkqCase("sleepflagreset", kSfkqSleep)) SfkqAwake(s, idle, true); }
                catch (ResetException) { throw; }
                catch (Exception e) { SfkqError("sleepflagreset", kSfkqSleep, e); }
                try { if (towel) SfkqDressAfterReset(s); }
                catch (ResetException) { throw; }
                catch (Exception e) { SfkqError("massagetowel", kSfkqTowel, e); }
            }
            protected void Orig(object resetInformation) { }
        }

        // ---- sleepflagreset

        // EA's own call. stale: the flag is a leftover from an earlier reset, and the time since then was no sleep: EA's event "woke up"
        // then says 0 hours, so that it can't grant the wish to sleep five hours.
        static void SfkqAwake(Sim s, bool stale, bool gameSpeed)
        {
            if (stale && sSfkqSlept != null) sSfkqSlept.SetValue(s, SimClock.CurrentTime());
            s.SetIsSleeping(false, gameSpeed);
        }

        // Every sleep in EA's code is an order in the sleeper's own queue or, for the child in the Store swing, a posture. A Sim who stands
        // with an empty queue is awake for certain.
        internal static bool SfkqAwakeForCertain(bool flag, int orders, bool standing) { return flag && orders == 0 && standing; }

        // Old saves: once after a load. A Sim who is busy at that moment is left as he is; his next sleep or reset puts it right.
        static int SfkqHeal()
        {
            int n = 0;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try  // an error with one Sim does not end the look at the others
                {
                    if (s == null || s.HasBeenDestroyed || !s.IsSleeping || s.InteractionQueue == null) continue;
                    if (!SfkqAwakeForCertain(true, s.InteractionQueue.Count, s.Posture != null && object.ReferenceEquals(s.Posture, s.Standing))) continue;
                    if (!SfkqCase("sleepflagreset", kSfkqSleep)) continue;
                    SfkqAwake(s, true, false);
                    n++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SfkqError("sleepflagreset", kSfkqSleep, e); }
            }
            return n;
        }

        // ---- massagetowel

        // Is he in the towel this order gave him? From SyncLevel.Started on the guest stands at the table, where EA changes him.
        static bool SfkqTowelOn(Sim s)
        {
            InteractionInstance i = s.CurrentInteraction;
            return i != null && sSfkqGuestOrder != null && sSfkqGuestOrder.IsInstanceOfType(i) && s.SynchronizationLevel >= Sim.SyncLevel.Started
                && s.GetCurrentOutfitCategoryFromOutfitInGameObject() == OutfitCategories.SkinnyDippingTowel;
        }

        // As EA's reset does for a naked Sim, a few lines further up: no spin, everyday clothes.
        static void SfkqDressAfterReset(Sim s)
        {
            if (s.HasBeenDestroyed || !Sims3.SimIFace.Objects.IsValid(s.ObjectId) || s.GetCurrentOutfitCategoryFromOutfitInGameObject() != OutfitCategories.SkinnyDippingTowel) return;
            SimOutfit clothes = s.SimDescription.GetOutfit(OutfitCategories.Everyday, 0);
            if (clothes == null || !SfkqCase("massagetowel", kSfkqTowel)) return;
            s.SwitchToOutfitWithHiding(OutfitCategories.Everyday, clothes, 0);
        }

        // His clothes changed during the order, and to what EA's order puts on: the towel, or sleepwear where the game has no towel for him.
        internal static bool SfkqStillInTowel(bool changed, OutfitCategories now)
        {
            return changed && (now == OutfitCategories.SkinnyDippingTowel || now == OutfitCategories.Sleepwear);
        }

        public class SfkqGuestHook  // `this` is the guest's order; its good end dresses him and returns true
        {
            protected bool Hook()
            {
                Sim s = ((InteractionInstance)(object)this).InstanceActor as Sim;
                ResourceKey before = s == null ? ResourceKey.kInvalidResourceKey : CASUtils.GetOutfitInGameObject(s.ObjectId);
                bool done = Orig();
                if (done || s == null) return done;
                try
                {
                    if (!s.HasBeenDestroyed && SfkqStillInTowel(CASUtils.GetOutfitInGameObject(s.ObjectId) != before, s.CurrentOutfitCategory) && SfkqCase("massagetowel", kSfkqTowel))
                        MassageTable.ChangeSimToEverydayOutfit(s);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SfkqError("massagetowel", kSfkqTowel, e); }
                return done;
            }
            protected bool Orig() { return false; }
        }

        // ---- stylist7

        // The shipped row for two NPCs: ... 0.15, 0.15, 015, 0.15, 0.15, 0.1. EA's note says "Valid ranges: 0 to 1", EA's loader reads 015 as
        // 15. A table a mod has put right never gives more than 1 here.
        internal static float SfkqChance(float eas, int skill, bool bothNpc) { return bothNpc && skill == 7 && eas > 1f ? 0.15f : eas; }

        public class SfkqStyleHook
        {
            public static float Hook(int stylerSkillLevel, bool bothSimsNpc)
            {
                float eas = Orig(stylerSkillLevel, bothSimsNpc);
                float chance = SfkqChance(eas, stylerSkillLevel, bothSimsNpc);
                return chance != eas && SfkqCase("stylist7", kSfkqStyle) ? chance : eas;
            }
            public static float Orig(int stylerSkillLevel, bool bothSimsNpc) { return 0f; }
        }
    }
}

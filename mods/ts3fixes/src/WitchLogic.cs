using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three spell logic changes (docs/6301), each behind its own switch, all ON by default. No tuning value changes. Counters:
    // would / fixed / errors. [verified, decompiled] each.
    //   spellwaitcap  [52040-52042] CastSpell.Run waits for its target with no limit. An autonomous cast now gives up after EA's own
    //     limit for a linked interaction that has not begun (InteractionInstance.kNumMinToWaitOnPreSync). A player's cast, and a
    //     target that is already on its way, wait as in EA's code.
    //   spelltips     [52043-52045] PracticeSpellCasting has the whole tips version (test, name, jar, watchers, wish event) and
    //     never offers it. It is added to a witch's own pie menu. Autonomy scores the solo entry itself and never asks
    //     AddInteractions, so nobody casts for tips on her own.
    //   fireblastbake [52046-52048] a Fire Blast that simply fails still starts an outfit change to Singed on the target and never
    //     ends it. Nothing is prepared then, and the cast's Cleanup ends a change that is still open, as EA's jelly bean bush does.
    public static partial class Fixes
    {
        const int kWlgWait = 52040, kWlgTips = 52043, kWlgBake = 52046;
        const BindingFlags kWlgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sWlgPreSync = typeof(InteractionInstance).GetField("kNumMinToWaitOnPreSync", kWlgAll);
        static readonly FieldInfo sWlgGood = typeof(MagicWand.CastSpell).GetField("mSpellCastingSucceeded", kWlgAll);
        static readonly FieldInfo sWlgEpic = typeof(MagicWand.CastSpell).GetField("mSpellCastingEpiclyFailed", kWlgAll);

        // One would / fixed count; true when the switch is on.
        static bool WlgOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplyWitchLogic()
        {
            if (ShortcutOn("spellwaitcap"))
            {
                if (sWlgPreSync == null) AppliedLog().Add("spellwaitcap: not found: InteractionInstance.kNumMinToWaitOnPreSync");
                else Patch(typeof(SocialJig), "RegisterParticipants", new Type[] { typeof(Sim), typeof(Sim) }, typeof(WlgJigHook), "RegisterHook", "RegisterOrig");
            }
            if (ShortcutOn("spelltips"))
                Patch(typeof(MagicWand.PracticeSpellCasting.Definition), "AddInteractions", new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(Sim), typeof(List<InteractionObjectPair>) }, typeof(WlgTipsHook), "AddHook", "AddOrig");
            if (ShortcutOn("fireblastbake"))
            {
                if (sWlgGood == null || sWlgEpic == null) AppliedLog().Add("fireblastbake: not found: CastSpell.mSpellCastingSucceeded / mSpellCastingEpiclyFailed");
                else
                {
                    Patch(typeof(MagicWand.CastFireBlast), "AdditionalInteractionPreparation", Type.EmptyTypes, typeof(WlgFireHook), "PrepHook", "PrepOrig");
                    Patch(typeof(MagicWand.CastSpell), "Cleanup", Type.EmptyTypes, typeof(WlgEndHook), "CleanupHook", "CleanupOrig");
                }
            }
        }

        // Pure: does this cast give up? Only an autonomous one whose target has not begun its half.
        internal static bool WlgGiveUp(bool autonomous, bool running, bool targetArrived, bool targetBegan) { return autonomous && running && !targetArrived && !targetBegan; }

        // Pure: does a Fire Blast with this result put the Singed outfit on anyone?
        internal static bool WlgSinges(bool succeeded, bool criticalFailure) { return succeeded || criticalFailure; }

        // One autonomous cast that waits for its target: checked once, when EA's limit is over.
        public class WlgWait
        {
            readonly InteractionInstance mCast;
            readonly SocialJig mJig;
            public WlgWait(InteractionInstance cast, SocialJig jig) { mCast = cast; mJig = jig; }

            public void Over()
            {
                try
                {
                    Sim a = mCast.InstanceActor, t = mCast.Target as Sim;
                    if (a == null || a.HasBeenDestroyed || t == null || t.HasBeenDestroyed) return;
                    InteractionInstance now = t.CurrentInteraction;
                    bool began = now != null && now.LinkedInteractionInstance == mCast;
                    if (WlgGiveUp(mCast.Autonomous, a.CurrentInteraction == mCast, mJig.HasBeenDestroyed || mJig.RouteComplete, began) && WlgOn("spellwaitcap", kWlgWait))
                        a.AddExitReason(ExitReason.CanceledByScript);  // what EA's target half does when its own route fails
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWlgWait + 2]++; }
            }
        }

        public class WlgJigHook
        {
            public void RegisterHook(Sim simA, Sim simB)
            {
                RegisterOrig(simA, simB);
                // CastSpell.Run registers both Sims right before it places the jig and starts to wait
                if (simA == null || simB == null) return;
                try
                {
                    MagicWand.CastSpell cast = simA.CurrentInteraction as MagicWand.CastSpell;
                    if (cast != null && cast.Autonomous && cast.Target == simB)
                        simA.AddAlarm((int)sWlgPreSync.GetValue(null), TimeUnit.Minutes, new WlgWait(cast, (SocialJig)(object)this).Over, "ts3fixes: spell wait", AlarmType.NeverPersisted);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWlgWait + 2]++; }
            }
            public void RegisterOrig(Sim simA, Sim simB) { }
        }

        public class WlgTipsHook
        {
            public void AddHook(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results)
            {
                AddOrig(iop, actor, target, results);
                try
                {
                    if (actor != null && actor == target && actor.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.WitchHiddenTrait) && WlgOn("spelltips", kWlgTips))
                        results.Add(new InteractionObjectPair(new MagicWand.PracticeSpellCasting.Definition(true), target));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWlgTips + 2]++; }
            }
            public void AddOrig(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results) { }
        }

        public class WlgFireHook
        {
            public bool PrepHook()
            {
                if (!WlgSinges((bool)sWlgGood.GetValue(this), (bool)sWlgEpic.GetValue(this)) && WlgOn("fireblastbake", kWlgBake)) return true;  // EA's base answer
                return PrepOrig();
            }
            public bool PrepOrig() { return true; }
        }

        public class WlgEndHook
        {
            public void CleanupHook()
            {
                MagicWand.CastFireBlast f = (object)this as MagicWand.CastFireBlast;
                if (f != null && f.SwitchOutfitHelper != null && ShortcutOn("fireblastbake")) f.SwitchOutfitHelper = null;  // EA's setter disposes it
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }
    }
}

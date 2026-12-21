using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;

namespace Ts3Fixes
{
    // mournreact (tuning kMournReact, off by default; docs/2173). EA bug fix, exact for every Sim.
    //
    // Urnstone.UrnstoneHeartBrokenReaction [verified, decompiled + ilspycmd], the callback of the heartbroken broadcaster a
    // Grim Reaper grave gets (CreateGrave, createHeartBrokenBroadcaster: true), starts with
    // `if (sim.CurrentInteraction == Mourn.Singleton) return;`: it compares an interaction instance with the Mourn
    // definition, which is never equal, so the skip EA wrote never fires. A Sim that walks to the grave to Mourn gets the
    // grave's thought balloon and a heartbroken reaction queued after the mourn (ReactionSpeed.AfterInteraction), on top of
    // the mourn's own crying. Only comparison of this shape in the decompiled game code (grep over CurrentInteraction /
    // head / running interaction compared with a Singleton).
    // Fix: the skip compares the current interaction's definition with Mourn.Singleton; otherwise EA's body runs.
    // Counters: [11302] reactions skipped for a mourning Sim, [16240] same case with the switch off (would-fix, EA's body runs),
    // [11303] errors (EA's body runs).
    // Check: tools/selftest/mournreact (MournReactCore).
    public static partial class Fixes
    {
        static readonly InteractionDefinition sMrMourn = MrMourn();

        static InteractionDefinition MrMourn()
        {
            Type t = typeof(Urnstone).GetNestedType("Mourn", BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo f = t == null ? null : t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return f == null ? null : f.GetValue(null) as InteractionDefinition;
        }

        static void ApplyMournReact()
        {
            if (sMrMourn == null) { AppliedLog().Add("mournreact: Urnstone.Mourn.Singleton not found, not patched"); return; }
            Patch(typeof(Urnstone), "UrnstoneHeartBrokenReaction", typeof(MrReactHook), "ReactHook", "ReactOrig");
        }

        public class MrReactHook
        {
            public static void ReactHook(Sim sim, ReactionBroadcaster broadcaster)
            {
                bool on = ShortcutOn("mournreact");
                try
                {
                    InteractionInstance cur = sim == null ? null : sim.CurrentInteraction;
                    if (MournReactCore.Skip(true, cur != null && cur.InteractionDefinition == sMrMourn))
                    {
                        if (on) { PatchCounters()[11302]++; return; }
                        PatchCounters()[16240]++; // off: same detection counted, EA's body runs
                    }
                }
                catch (Exception) { PatchCounters()[11303]++; }
                ReactOrig(sim, broadcaster);
            }
            public static void ReactOrig(Sim sim, ReactionBroadcaster broadcaster) { } // receives Urnstone.UrnstoneHeartBrokenReaction's original body
        }
    }
}

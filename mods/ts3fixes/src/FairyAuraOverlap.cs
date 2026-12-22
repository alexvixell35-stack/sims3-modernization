using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // fairyauraoverlap (tuning kFairyAuraOverlap, ON by default; docs/3300).
    //
    // [verified, decompiled BuffFairyAuraProjecting.BuffAuraInstanceBase.OnEnterBroadcastCallback / OnExitBroadcastCallback,
    // ReactionBroadcaster.PulseSims / Dispose; kFairyAuraParams tuning read] A fairy's Creative / Mind / Soothe aura gives Sims in
    // its broadcaster's range the matching effect buff (FairyAuraEffect*). The exit callback removes that buff unconditionally. When
    // two fairies project the same aura and a Sim stands in both, leaving one (or that fairy's aura ending: Dispose calls the exit
    // callback for every Sim it holds) strips the buff although the other aura still covers the Sim; the other broadcaster adds it
    // back only on its next repeat pulse (PulseRepeatTime 20 sim minutes), so the moodlet and its skill / mood effect flicker off.
    // Fix: before EA's removal, when another projecting instance of the same aura (not this one, not the Sim itself) currently holds
    // the Sim (its broadcaster's SimsAlreadyConsidered: with ReactOnRepeatedEntry True EA keeps exactly the Sims inside there), the
    // buff stays. Every other case is EA's. All Sims (an EA logic fix; nothing faked, no save data).
    //
    // Counters: [33400] kept (another aura covers the Sim), [33401] would (switch off: EA removed it), [33402] errors.
    // Check: FairyAuraOverlapChecks.cs.
    public static partial class Fixes
    {
        const int kFaoKept = 33400, kFaoWould = 33401, kFaoErrors = 33402;
        static readonly Type sFaoBase = typeof(BuffFairyAuraProjecting.BuffAuraInstanceBase);
        static readonly PropertyInfo sFaoBuff = sFaoBase.GetProperty("BroadcastedBuff", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sFaoRb = sFaoBase.GetField("mAuraBroadcaster", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sFaoActor = sFaoBase.GetField("mActor", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sFaoConsidered = typeof(ReactionBroadcaster).GetField("SimsAlreadyConsidered", BindingFlags.Instance | BindingFlags.NonPublic);
        internal static readonly BuffNames[] kFaoProjecting = { BuffNames.FairyAuraProjectingCreative, BuffNames.FairyAuraProjectingMind, BuffNames.FairyAuraProjectingSoothe };

        static void ApplyFairyAuraOverlap()
        {
            if (!ShortcutOn("fairyauraoverlap")) return;
            if (sFaoBuff == null || sFaoRb == null || sFaoActor == null || sFaoConsidered == null) { AppliedLog().Add("fairyauraoverlap: aura or broadcaster fields not found, not applied"); return; }
            Patch(typeof(BuffFairyAuraProjecting.BuffAuraInstanceBase), "OnExitBroadcastCallback", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(FaoExitHook), "ExitHook", "ExitOrig");
        }

        // Pure (also used by the check): keep the effect buff when the Sim holds it and another aura of the same kind holds the Sim.
        internal static bool FaoKeep(bool simHasBuff, bool otherCovers) { return simHasBuff && otherCovers; }

        // Another projecting instance (not `self`, actor not `sim`) whose broadcaster holds `sim` and broadcasts `effect`.
        internal static bool FaoOtherCovers(object self, Sim sim, BuffNames effect)
        {
            foreach (Sim f in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (f == null || f == sim || f.HasBeenDestroyed || f.BuffManager == null) continue;
                foreach (BuffNames p in kFaoProjecting)
                {
                    BuffInstance bi = f.BuffManager.GetElement(p);
                    if (bi == null || object.ReferenceEquals(bi, self) || !sFaoBase.IsInstanceOfType(bi)) continue;
                    if ((BuffNames)sFaoBuff.GetValue(bi, null) != effect) continue;
                    ReactionBroadcaster rb = sFaoRb.GetValue(bi) as ReactionBroadcaster;
                    IDictionary held = rb == null ? null : sFaoConsidered.GetValue(rb) as IDictionary;
                    if (held != null && held.Contains(sim.ObjectId)) return true;
                }
            }
            return false;
        }

        public class FaoExitHook
        {
            public void ExitHook(Sim sim, ReactionBroadcaster rb)
            {
                int[] c = PatchCounters();
                bool keep = false;
                try
                {
                    if (sim != null && !sim.HasBeenDestroyed && sim.BuffManager != null)
                    {
                        BuffNames effect = (BuffNames)sFaoBuff.GetValue(this, null);
                        if (FaoKeep(sim.BuffManager.HasElement(effect), FaoOtherCovers(this, sim, effect)))
                        {
                            if (ShortcutOn("fairyauraoverlap")) { c[kFaoKept]++; keep = true; }
                            else c[kFaoWould]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFaoErrors]++; keep = false; }
                if (!keep) ExitOrig(sim, rb);
            }
            public void ExitOrig(Sim sim, ReactionBroadcaster rb) { } // receives BuffAuraInstanceBase.OnExitBroadcastCallback's original body
        }
    }
}

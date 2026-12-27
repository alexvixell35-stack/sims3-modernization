using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // treehousetrait (tuning kTreehouseTrait, ON by default, restores EA intent; docs/5004). A baby conceived in a
    // treehouse gets the treehouse's baby trait only when the player had one of the two parents selected.
    //
    // [verified, decompiled Treehouse.TryForBaby.OnWooHooFinished] EA writes
    //   ShouldImpregnate(...) && Pregnancy.Start(...) && (SelectedActor == Actor || SelectedActor == mLinkedActor)
    //   -> { sting sound; pregnancy.SetForcedBabyTrait(random of Target.RandomPregnancyTraits) }
    // so the selected test (meant for the sound) also gates the trait. Every other forced-trait site (Shower, HotTubBase,
    // AllInOneBathroom, the bed WooHoo, LeafPile) sets the trait whoever is selected. An NPC couple, or a household couple
    // while another Sim is selected, gets a baby without the Castle / Space / Club trait.
    // Fix: after EA's OnWooHooFinished, when it started a pregnancy (neither parent pregnant before, one is now) and neither
    // parent was the selected Sim (so EA set no trait) and no trait is forced yet: EA's own SetForcedBabyTrait with a random
    // trait from the treehouse's own RandomPregnancyTraits. The roll and the sound stay EA's.
    // Counters: [43640] trait set (on), [43641] would (runtime switch off), [43642] errors. Check: TreehouseTraitChecks.cs.
    public static partial class Fixes
    {
        const int kTtFixed = 43640, kTtWould = 43641, kTtErrors = 43642;
        static FieldInfo sTtLinked;
        static PropertyInfo sTtTraits;

        static void ApplyTreehouseTrait()
        {
            if (!ShortcutOn("treehousetrait")) return;
            Type tfb = typeof(Treehouse).GetNestedType("TryForBaby", BindingFlags.NonPublic | BindingFlags.Public);
            sTtLinked = tfb != null ? tfb.GetField("mLinkedActor", kInstAll) : null;
            sTtTraits = typeof(Treehouse).GetProperty("RandomPregnancyTraits", kInstAll);
            if (tfb == null || sTtLinked == null || sTtTraits == null) { AppliedLog().Add("treehousetrait: Treehouse.TryForBaby or its members not found, not patched"); return; }
            Patch(tfb, "OnWooHooFinished", Type.EmptyTypes, typeof(TtHook), "FinishedHook", "FinishedOrig");
        }

        // Pure (also used by the check): 0 nothing (EA's result stands), 1 would (off), 2 set the trait.
        internal static int TtAction(bool on, bool pregBefore, bool pregNow, bool selected, bool traitForced, int traitCount)
        {
            if (pregBefore || !pregNow || selected || traitForced || traitCount <= 0) return 0;
            return on ? 2 : 1;
        }

        static Pregnancy TtPregnancy(Sim a, Sim b)
        {
            Pregnancy p = a != null && a.SimDescription != null ? a.SimDescription.Pregnancy : null;
            if (p == null && b != null && b.SimDescription != null) p = b.SimDescription.Pregnancy;
            return p;
        }

        // after EA's OnWooHooFinished; also the harness entry (repro treehousetrait-force), with the traits of the treehouse
        internal static int TtAfter(Sim a, Sim b, TraitNames[] traits, bool pregBefore)
        {
            Pregnancy p = TtPregnancy(a, b);
            Sim sel = PlumbBob.SelectedActor;
            int act = TtAction(ShortcutOn("treehousetrait"), pregBefore, p != null, sel != null && (sel == a || sel == b),
                p != null && p.ForcedTrait != TraitNames.Unknown, traits != null ? traits.Length : 0);
            if (act == 1) PatchCounters()[kTtWould]++;
            else if (act == 2)
            {
                p.SetForcedBabyTrait(RandomUtil.GetRandomObjectFromList(traits));
                PatchCounters()[kTtFixed]++;
            }
            return act;
        }

        // harness: the after-step for a pregnancy EA's Pregnancy.Start made, with the traits of one treehouse class
        // (Sims3.Gameplay.Objects.Environment.TreehouseCastle by default); "act N, trait T"
        public static string TreehouseTraitAfterStart(Sim mom, Sim dad, string treehouseType)
        {
            Type t = typeof(Treehouse).Assembly.GetType(string.IsNullOrEmpty(treehouseType) ? "Sims3.Gameplay.Objects.Environment.TreehouseCastle" : treehouseType);
            FieldInfo f = t != null ? t.GetField("kRandomPregancyTraits", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public) : null;
            TraitNames[] traits = f != null ? f.GetValue(null) as TraitNames[] : null;
            int act = TtAfter(mom, dad, traits, false);
            Pregnancy p = TtPregnancy(mom, dad);
            return "act " + act + ", trait " + (p != null ? p.ForcedTrait.ToString() : "no pregnancy");
        }

        public class TtHook
        {
            public void FinishedHook()
            {
                Sim a = null, b = null;
                bool before = true;
                try
                {
                    InteractionInstance ii = (InteractionInstance)(object)this;
                    a = ii.InstanceActor as Sim;
                    b = sTtLinked.GetValue(this) as Sim;
                    before = TtPregnancy(a, b) != null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTtErrors]++; }
                FinishedOrig();
                if (before) return;
                try
                {
                    InteractionInstance ii = (InteractionInstance)(object)this;
                    TraitNames[] traits = ii.Target != null ? sTtTraits.GetValue(ii.Target, null) as TraitNames[] : null;
                    TtAfter(a, b, traits, false);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTtErrors]++; }
            }
            public void FinishedOrig() { } // Treehouse+TryForBaby.OnWooHooFinished
        }
    }
}

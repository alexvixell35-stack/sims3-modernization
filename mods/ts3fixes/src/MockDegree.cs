using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // mockdegree (docs/12594, on): the insult "Mock {degree} Degree" (Academics.MakeFunOfDegree) has its class, its name and its rows in both social tables, but
    // Sim.AddInteractions adds only its friendly twin, ComplimentDegree. It is added here next to it. The row of the Sim who is mocked names a text that is not in the
    // game (BeMadeFunOf); EA's "Be Mocked" stands in. Counters [120767] would (off) / [120768] Sims / [120769] offers / [120770] errors.
    public static partial class Fixes
    {
        const int kMkdSlot = 120767;
        const string kMkdAction = "Make Fun Of Degree", kMkdText = "Gameplay/Excel/Socializing/Action:BeMocked";
        static FieldInfo sMkdPassive;

        static void ApplyMockDegree()
        {
            sMkdPassive = typeof(ActionDataBase).GetField("mPassiveText", BindingFlags.Instance | BindingFlags.NonPublic);
            Type def = typeof(MakeFunOfDegree).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
            if (sMkdPassive == null || def == null) { AppliedLog().Add("mockdegree: a member was not found, off"); return; }
            if (Patch(def, "AddInteractions", new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(Sim), typeof(List<InteractionObjectPair>) }, typeof(MkdDefHook), "OfferHook", "OfferOrig"))
                Patch(typeof(Sim), "AddInteractions", Type.EmptyTypes, typeof(MkdSimHook), "AddHook", "AddOrig");
        }

        public class MkdDefHook
        {
            public void OfferHook(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results)
            {
                int before = results.Count;
                OfferOrig(iop, actor, target, results);
                int n = results.Count - before;
                if (n <= 0) return;
                if (ShortcutOn("mockdegree")) { PatchCounters()[kMkdSlot + 2] += n; return; }
                PatchCounters()[kMkdSlot] += n;
                results.RemoveRange(before, n);
            }
            public void OfferOrig(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results) { }
        }

        public class MkdSimHook
        {
            public void AddHook()
            {
                AddOrig();
                try
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP9)) return;
                    ActionData d = ActionData.Get(kMkdAction);
                    if (d == null) return;
                    if (d.PassiveText != kMkdText) sMkdPassive.SetValue(d, kMkdText);
                    ((Sim)(object)this).AddInteraction(MakeFunOfDegree.Singleton);
                    PatchCounters()[kMkdSlot + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMkdSlot + 3]++; }
            }
            public void AddOrig() { }
        }
    }
}

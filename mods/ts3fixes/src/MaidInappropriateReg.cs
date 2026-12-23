using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // maidinappropriatereg (tuning kMaidInappropriateReg, on by default; docs/2510). EA bug fix.
    //
    // [verified, decompiled] An inappropriate maid (Maid.kChanceToBeInappropriate) picks her BeInappropriate action from
    // Maid.InappropriateActionsWhenAlone / WhenNotAlone. Each action adds itself from a static constructor of its
    // interaction definition. Three of them sit on private nested ForceDefinition types that nothing else names:
    // Nap.ForceDefinition (alone), Bathtub.TakeBubbleBath.ForceDefinition (alone) and
    // ServingContainerSingle.LickClean.ForceDefinition (not alone). A static constructor runs only when its type is first
    // touched, so these three never run and the maid never naps, takes a bubble bath or licks a serving dish. The working
    // ones (Sink.BrushTeeth, Computer.ChatRandom, Fridge_Have) hang off types the game uses.
    // Sibling [verified]: MaidSituation.InappropriateActions rebuilds its cached list only when the maid goes from not
    // alone to alone, so when the family comes home she keeps using the "alone only" list until it runs empty.
    //
    // Fix: at load (switch on) run the three static constructors once (RuntimeHelpers.RunClassConstructor; a static
    // constructor runs at most once, so this is EA's own registration, exactly once). A hook on the
    // InappropriateActions getter drops the cached list on any change of MaidIsAlone, in both directions (EA's body
    // otherwise). Maids are never household Sims; no player order is touched.
    //
    // Counters: [13240] ForceDefinition static constructors run at load (3 expected), [13241] cached list dropped on
    // alone -> not alone, [13242] errors, [14250] would: the switch is off and EA keeps the alone list on alone -> not alone.
    // Check: MaidInappropriateRegChecks.cs.
    public static partial class Fixes
    {
        const int kMirRegistered = 13240, kMirDropped = 13241, kMirErrors = 13242, kMirWould = 14250;

        static readonly FieldInfo sMirList = typeof(MaidSituation).GetField("mInappropriateActions", kInstAll);
        static readonly FieldInfo sMirWasAlone = typeof(MaidSituation).GetField("mMaidWasAlone", kInstAll);
        static readonly FieldInfo sMirAlone = typeof(Maid).GetField("InappropriateActionsWhenAlone", kStaticAll);
        static readonly FieldInfo sMirNotAlone = typeof(Maid).GetField("InappropriateActionsWhenNotAlone", kStaticAll);
        static bool sMirRan;

        // The three nested types whose static constructors register an action.
        internal static Type[] MirTypes()
        {
            const BindingFlags nested = BindingFlags.Public | BindingFlags.NonPublic;
            return new Type[] {
                typeof(Nap).GetNestedType("ForceDefinition", nested),
                typeof(Bathtub.TakeBubbleBath).GetNestedType("ForceDefinition", nested),
                typeof(ServingContainerSingle.LickClean).GetNestedType("ForceDefinition", nested) };
        }

        static void ApplyMaidInappropriateReg()
        {
            if (!ShortcutOn("maidinappropriatereg")) return;
            if (sMirList == null || sMirWasAlone == null) { PatchCounters()[kMirErrors]++; return; }
            if (!sMirRan)
            {
                sMirRan = true;
                foreach (Type t in MirTypes())
                {
                    try
                    {
                        if (t == null) { PatchCounters()[kMirErrors]++; continue; }
                        RuntimeHelpers.RunClassConstructor(t.TypeHandle);
                        PatchCounters()[kMirRegistered]++;
                    }
                    catch (Exception) { PatchCounters()[kMirErrors]++; }
                }
            }
            Patch(typeof(MaidSituation), "get_InappropriateActions", Type.EmptyTypes, typeof(MirHook1306), "GetHook", "GetOrig");
        }

        // Pure (also used by the check): drop the cached list? EA: only on not alone -> alone; fixed: on any change.
        internal static bool MirDrop(bool alone, bool wasAlone, bool fixedRule)
        {
            return fixedRule ? alone != wasAlone : alone && !wasAlone;
        }

        public class MirHook1306
        {
            public List<Maid.ActionFinder> GetHook()
            {
                // The detection is read-only (EA's own MaidIsAlone and two field reads), so it also runs with the switch
                // off to count the case EA keeps (would).
                try
                {
                    MaidSituation me = (MaidSituation)(object)this;
                    bool alone = Maid.MaidIsAlone(me);
                    bool wasAlone = (bool)sMirWasAlone.GetValue(me);
                    if (!alone && wasAlone && sMirList.GetValue(me) != null)
                    {
                        if (!ShortcutOn("maidinappropriatereg")) { PatchCounters()[kMirWould]++; return GetOrig(); }
                        sMirList.SetValue(me, null);  // EA's body rebuilds it from the not-alone list
                        PatchCounters()[kMirDropped]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMirErrors]++; }
                return GetOrig();
            }
            public List<Maid.ActionFinder> GetOrig() { return null; } // receives MaidSituation.get_InappropriateActions' original body
        }
    }
}

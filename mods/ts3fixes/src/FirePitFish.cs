using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // A fish roasted at the fire pit is gone once it is eaten, and a bathtub away from home offers the pets that are there (docs/12262).
    // Both ON by default. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   firepitfish  [115523-115525] the roasted fish is deleted with the skewer, like every other food on it; [115529] fish left alone
    //   petbathhere  [115526-115528] the tub's pet list is made from the tub's lot, not from the Sim's home
    public static partial class Fixes
    {
        const int kFpftFish = 115523, kFpftTub = 115526, kFpftLeft = 115529;
        const BindingFlags kFpftAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sFpftSkewer = typeof(FirePit.Roast).GetField("Skewer", kFpftAll);
        static readonly Type sFpftBath = typeof(Bathtub.BathePet).GetNestedType("Definition", kFpftAll);

        static bool FpftTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ApplyFirePitFish()
        {
            if (!ShortcutOn("firepitfish")) return;
            if (sFpftSkewer == null) { AppliedLog().Add("firepitfish: not found: FirePit+Roast.Skewer"); return; }
            Patch(typeof(FirePit.Roast), "Cleanup", Type.EmptyTypes, typeof(FpftRoastHook), "CleanupHook", "CleanupOrig");
        }

        static void ApplyPetBathHere()
        {
            if (!ShortcutOn("petbathhere")) return;
            if (sFpftBath == null) { AppliedLog().Add("petbathhere: not found: Bathtub+BathePet+Definition"); return; }
            Patch(sFpftBath, "GetPossibleTargets", new Type[] { typeof(Sim) }, typeof(FpftListHook), "ListHook", "ListOrig");
            Patch(sFpftBath, "Test", new Type[] { typeof(Sim), typeof(Bathtub), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(FpftTubHook), "TestHook", "TestOrig");
            Patch(sFpftBath, "PopulatePieMenuPicker", new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(List<ObjectPicker.TabInfo>).MakeByRefType(),
                typeof(List<ObjectPicker.HeaderInfo>).MakeByRefType(), typeof(int).MakeByRefType() }, typeof(FpftTubHook), "PickHook", "PickOrig");
            Patch(sFpftBath, "AddInteractions", new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(Bathtub), typeof(List<InteractionObjectPair>) }, typeof(FpftTubHook), "AddHook", "AddOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this fish used up? The food on the skewer was roasted or burnt, and the fish lies nowhere: not in an inventory, not held,
        // and not at a place in the world. A fish the player has put down has such a place.
        internal static bool FpftEaten(bool roasted, bool burnt, bool inInventory, bool held, bool nowhere) { return (roasted || burnt) && !inInventory && !held && nowhere; }

        // Is this pet on the tub's lot offered? Own pets always, others when they have been let in there (EA's test for the pet's own menu). EA's order
        // for a large dog also asks for a tub at the Sim's home and a dog that is welcome there; without them the order would come to nothing.
        internal static bool FpftOffered(bool adult, bool own, bool letIn, bool largeDog, bool largeDogOk) { return adult && (own || letIn) && (!largeDog || largeDogOk); }

        // ---- firepitfish --------------------------------------------------------------------------------------------------------

        public class FpftRoastHook
        {
            public void CleanupHook()
            {
                List<Fish> eaten = null;
                try
                {
                    FirePit.Skewer s = (FirePit.Skewer)sFpftSkewer.GetValue(this);
                    if (s != null && !s.HasBeenDestroyed)
                        foreach (object o in s.Items)
                        {
                            Fish f = o as Fish;
                            if (f == null || f.HasBeenDestroyed) continue;
                            if (!FpftEaten(s.Roasted, s.Burnt, f.InInventory, f.Parent != null, f.Position == Vector3.OutOfWorld)) { PatchCounters()[kFpftLeft]++; continue; }
                            if (eaten == null) eaten = new List<Fish>();
                            eaten.Add(f);
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFpftFish + 2]++; }
                CleanupOrig();
                if (eaten == null) return;
                foreach (Fish f in eaten)
                    try
                    {
                        if (!FpftTry("firepitfish", kFpftFish)) continue;
                        f.Destroy();
                        PatchCounters()[kFpftFish + 1]++;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kFpftFish + 2]++; }
            }
            public void CleanupOrig() { }
        }

        // ---- petbathhere -------------------------------------------------------------------------------------------------------
        // EA's list knows only the Sim. The three callers know the tub: they leave its lot here for the time of their own call.

        static Lot sFpftLot;

        static List<Sim> FpftHere(Sim actor, Lot lot)
        {
            List<Sim> r = new List<Sim>();
            foreach (Sim p in lot.GetAnimalsOfType(CASAGSAvailabilityFlags.AllCatsMask | CASAGSAvailabilityFlags.AllDogsMask | CASAGSAvailabilityFlags.AllLittleDogsMask))
                if (FpftOffered(p.SimDescription.AdultOrAbove, p.Household != null && p.Household == actor.Household, p.IsGreetedOnLot(lot), p.IsFullSizeDog,
                    p.IsGreetedOnLot(actor.LotHome) && Sim.PushBathOnSmallPet.HasTubInLot(actor))) r.Add(p);
            return r;
        }

        static bool FpftSame(List<Sim> a, List<Sim> b)
        {
            if (a.Count != b.Count) return false;
            foreach (Sim s in a) if (!b.Contains(s)) return false;
            return true;
        }

        public class FpftListHook
        {
            public static List<Sim> ListHook(Sim actor)
            {
                List<Sim> home = ListOrig(actor);
                try
                {
                    Lot lot = sFpftLot;
                    if (lot == null || actor == null || actor.LotHome == null || lot == actor.LotHome) return home;
                    List<Sim> here = FpftHere(actor, lot);
                    if (FpftSame(home, here) || !FpftTry("petbathhere", kFpftTub)) return home;
                    PatchCounters()[kFpftTub + 1]++;
                    return here;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFpftTub + 2]++; }
                return home;
            }
            public static List<Sim> ListOrig(Sim actor) { return null; }
        }

        public class FpftTubHook
        {
            public bool TestHook(Sim a, Bathtub target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                sFpftLot = target != null ? target.LotCurrent : null;
                try { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); }
                finally { sFpftLot = null; }
            }
            public bool TestOrig(Sim a, Bathtub target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }

            public void PickHook(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            {
                Bathtub tub = parameters.Target as Bathtub;
                sFpftLot = tub != null ? tub.LotCurrent : null;
                try { PickOrig(ref parameters, out listObjs, out headers, out NumSelectableRows); }
                finally { sFpftLot = null; }
            }
            public void PickOrig(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows) { listObjs = null; headers = null; NumSelectableRows = 0; }

            public void AddHook(InteractionObjectPair iop, Sim actor, Bathtub target, List<InteractionObjectPair> results)
            {
                sFpftLot = target != null ? target.LotCurrent : null;
                try { AddOrig(iop, actor, target, results); }
                finally { sFpftLot = null; }
            }
            public void AddOrig(InteractionObjectPair iop, Sim actor, Bathtub target, List<InteractionObjectPair> results) { }
        }
    }
}

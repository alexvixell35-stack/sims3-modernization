using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;

namespace Ts3Fixes
{
    // fryerfritter / fryerfritterhh (docs/2169), default off. EA bug, verified in the decompile and with ilspycmd.
    //  Every DeepFryerVegas adds a global listener for the "fritter got its ice cream" event (OnStartup, no Sim, no target), and
    //  OnFritterGotIceCream has no `e.TargetObject == this` test (OnDeepFry and all IceCreamMaker handlers have it). So one fritter
    //  made at an ice cream maker runs the handler on every deep fryer loaded in the world: each fryer destroys the food on its
    //  last plate (mFoodContainer is never cleared after serving, so that plate may be on another lot or being eaten) and puts a
    //  Fried Ice Cream Fritter there. A fryer that never served (mFoodContainer null) throws, and EventTracker drops its listener
    //  for the session: later fritters from that fryer never get their ice cream.
    //  Fix: the handler runs only on the fryer whose plate (mFoodContainer) has the cook on its use list: the plate the cook
    //  carries to the ice cream maker (IceCreamMaker+MakeDeepFriedIceCreamFritter.Run puts the cook on it before the event). A
    //  fryer with no plate is left alone too (EA would throw there and lose the listener). No cook on the event, or anything
    //  unexpected: EA's handler as is.
    //  The event's target is not used: it is the fryer closest to the ice cream maker, which is not always the one that cooked.
    //  hh: a fryer on the active household's lot needs fryerfritterhh too.
    //  Store DLL or class absent: the type is looked up by name and the patch is skipped.
    // Counters (fixes-11250): [11250] other fryers left alone, [11251] the same seen with the switch off, [11252] errors,
    //  [11253] EA as is because the event named no Sim.
    public static partial class Fixes
    {
        static readonly Type sFfFryer = B13StoreType("Sims3.Store.Objects.DeepFryerVegas");
        static readonly FieldInfo sFfFood = sFfFryer == null ? null : sFfFryer.GetField("mFoodContainer", kInstAll);

        static void ApplyFryerFritter()
        {
            if (sFfFryer == null || sFfFood == null) { AppliedLog().Add("fryerfritter: DeepFryerVegas or mFoodContainer not found, skipped"); return; }
            Patch(sFfFryer, "OnFritterGotIceCream", new Type[] { typeof(Event) }, typeof(FryerFritterHook), "FritterHook", "FritterOrig");
        }

        public class FryerFritterHook
        {
            public ListenerAction FritterHook(Event e)
            {
                bool skip = false;
                try { skip = FfLeaveAlone((GameObject)(object)this, e); }
                catch (Exception) { PatchCounters()[11252]++; }
                if (skip) return ListenerAction.Keep;  // EA's own answer for a handled event: the listener stays
                return FritterOrig(e);  // EA's body, outside the try
            }
            public ListenerAction FritterOrig(Event e) { return ListenerAction.Keep; } // receives DeepFryerVegas.OnFritterGotIceCream's original body
        }

        static bool FfLeaveAlone(GameObject fryer, Event e)
        {
            Sim cook = e == null ? null : e.Actor as Sim;
            if (cook == null) { PatchCounters()[11253]++; return false; }
            GameObject plate = sFfFood.GetValue(fryer) as GameObject;
            if (FryerFritterCore.RunOnThisFryer(true, plate != null, plate != null && plate.IsActorUsingMe(cook))) return false;
            Lot lot = fryer.LotCurrent;
            bool hhLot = lot != null && lot.Household != null && lot.Household == Household.ActiveHousehold;
            if (!ShortcutOn("fryerfritter") || (hhLot && !ShortcutOn("fryerfritterhh"))) { PatchCounters()[11251]++; return false; }
            PatchCounters()[11250]++;
            return true;
        }
    }
}

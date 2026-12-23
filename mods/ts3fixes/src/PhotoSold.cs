using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // photosold (tuning kPhotoSold, ON by default, restores EA intent; docs/3104).
    //
    // [verified, decompiled DreamsAndPromisesDelegateFunctions / ChallengeDelegateFunctions .MakeNSimoleonsFromPhotosFeedbackFunction]
    // The wish "Make $n simoleons from photos" (primitive 3455235203, trigger kSoldObject) adds to its count only when the
    // event is an IncrementalEvent whose target is a Photograph. [verified, GameObject.SendObjectSoldEvent(Sim, float)] The
    // only sender of kSoldObject in the game sends a plain Event and drops the value it was given, so the wish never
    // counts. Every photo sale ends in that method (ImageObject.SellImageObject for the seller and the artist, the
    // inventory and buy-mode sale through GameObject.NotifySellBase / Destroy).
    // Fix: a swap of SendObjectSoldEvent(Sim, float), installed only when the switch is on at load. For a Photograph it
    // sends new IncrementalEvent(kSoldObject, seller, photo, valueUsed) in place of the plain event; IncrementalEvent is
    // an Event with the same id, actor and target, so every other kSoldObject listener sees what it saw before. EA's
    // second send (SoldHarvestablesEvent) is for an Ingredient only, which a Photograph never is. Every other object runs
    // EA's body.
    //
    // Counters: [32232] would (a photo sale event, runtime switch off: EA's plain event), [32233] photo sale events sent
    // with the value, [32234] errors. 32235-32239 spare. Check: PhotoSoldChecks.cs.
    public static partial class Fixes
    {
        const int kPsqWould = 32232, kPsqFixed = 32233, kPsqErrors = 32234;

        static void ApplyPhotoSold()
        {
            if (!ShortcutOn("photosold")) return;
            Patch(typeof(GameObject), "SendObjectSoldEvent", new Type[] { typeof(Sim), typeof(float) }, typeof(PsqSoldHook), "SoldHook", "SoldOrig");
        }

        // Pure (also used by the check): the one case the hook changes.
        internal static bool PsqApplies(object sold) { return sold is Photograph; }

        // The event the wish needs, or null (not a photo, switch off, or an error): null means EA's body runs.
        static Event PsqEvent(object self, Sim seller, float valueUsed)
        {
            try
            {
                if (!PsqApplies(self)) return null;
                int[] c = PatchCounters();
                if (!ShortcutOn("photosold")) { c[kPsqWould]++; return null; } // switch flipped off after load: EA's plain event
                Event e = new IncrementalEvent(EventTypeId.kSoldObject, seller, (Photograph)self, valueUsed);
                c[kPsqFixed]++;
                return e;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPsqErrors]++; return null; }
        }

        public class PsqSoldHook
        {
            public void SoldHook(Sim seller, float valueUsed)
            {
                Event e = PsqEvent(this, seller, valueUsed);
                if (e == null) { SoldOrig(seller, valueUsed); return; }
                EventTracker.SendEvent(e); // as EA sends it: no catch of ours around the listeners
            }
            public void SoldOrig(Sim seller, float valueUsed) { } // receives GameObject.SendObjectSoldEvent(Sim, float)'s body
        }
    }
}

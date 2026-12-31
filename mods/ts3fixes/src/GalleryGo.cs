using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // gallerygo (docs/12670), ON by default (EA bug). No tuning change, nothing new in a save.
    // "Go to Library" (Bookworm) and "Go to Gym" (Athletic) carry a line of "Go to Art Gallery": not offered to a Sim who is at an art gallery. EA's own
    // search below that line leaves out the lot the Sim is on, so the line is not needed here. The entry of the gallery itself is left as it is.
    public static partial class Fixes
    {
        const int kGgo = 121710;  // entries missing at a gallery (off) / given (on) / errors
        static readonly Type sGgoLibrary = typeof(Sim).GetNestedType("GoToLibrary", BindingFlags.Public | BindingFlags.NonPublic), sGgoGym = typeof(Sim).GetNestedType("GoToGym", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sGgoLibraryDef = GgoDef(sGgoLibrary), sGgoGymDef = GgoDef(sGgoGym);
        static readonly Type[] kGgoTest = { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };

        static void ApplyGalleryGo()
        {
            if (sGgoLibraryDef == null || sGgoGymDef == null)
            {
                AppliedLog().Add("gallerygo: not found: Sim.GoToLibrary.Definition or Sim.GoToGym.Definition");
                return;
            }
            Patch(sGgoLibraryDef, "Test", kGgoTest, typeof(GgoLibraryHook), "TestHook", "TestOrig");
            Patch(sGgoGymDef, "Test", kGgoTest, typeof(GgoGymHook), "TestHook", "TestOrig");
        }

        static Type GgoDef(Type command) { return command == null ? null : command.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic); }

        // EA has said no: is the gallery the only reason?
        static bool GgoOffer(Sim a, bool auto, TraitNames trait, Lot.MetaAutonomyType kind)
        {
            if (auto) return false;
            int[] c = PatchCounters();
            try
            {
                if (a.LotCurrent == null || a.LotCurrent.GetMetaAutonomyType != Lot.MetaAutonomyType.ArtGallery || !a.TraitManager.HasElement(trait)) return false;
                bool there = false;
                foreach (Sims3.Gameplay.Interfaces.IMetaObject o in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects)
                {
                    Lot lot = o as Lot;
                    if (lot != null && lot != a.LotCurrent && lot.GetMetaAutonomyType == kind) { there = true; break; }
                }
                if (!there) return false;
                if (!ShortcutOn("gallerygo")) { c[kGgo]++; return false; }
                c[kGgo + 1]++;
                return true;
            }
            catch (Exception) { c[kGgo + 2]++; return false; }
        }

        public class GgoLibraryHook
        {
            public bool TestHook(Sim a, Sim target, bool auto, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, auto, ref tip) || GgoOffer(a, auto, TraitNames.BookWorm, Lot.MetaAutonomyType.Library); }
            public bool TestOrig(Sim a, Sim target, bool auto, ref GreyedOutTooltipCallback tip) { return false; } // receives Sim.GoToLibrary.Definition.Test
        }

        public class GgoGymHook
        {
            public bool TestHook(Sim a, Sim target, bool auto, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, auto, ref tip) || GgoOffer(a, auto, TraitNames.Athletic, Lot.MetaAutonomyType.Gym); }
            public bool TestOrig(Sim a, Sim target, bool auto, ref GreyedOutTooltipCallback tip) { return false; } // receives Sim.GoToGym.Definition.Test
        }
    }
}

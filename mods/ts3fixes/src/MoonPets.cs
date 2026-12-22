using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Cats and dogs that are "Skittish about Full Moon" (docs/6703). Two switches, both ON by default. No tuning value changes.
    // Counters: would / fixed / errors. [verified, decompiled] each.
    //   skittishdoganim  [56060-56062] Sim.BeSkittishAboutFullMoon.Run plays the adult dog's clip on a puppy and the puppy's on an
    //     adult dog. The names are the right way round for cats. A grown little dog gets its own clip, which is in the game's data.
    //   skittishmoononly [56063-56065] the interaction's Test asks for the two packs only, so pets cower on any day at any hour. It
    //     now also asks for night and a full moon, the pair EA uses for its other full-moon effects.
    public static partial class Fixes
    {
        const int kMpClip = 56060, kMpTest = 56063;

        // One would / fixed count; true when the switch is on.
        static bool MpOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplyMoonPets()
        {
            if (ShortcutOn("skittishdoganim"))
                Patch(typeof(Sim.BeSkittishAboutFullMoon), "Run", Type.EmptyTypes, typeof(MpRunHook), "SkittishHook", "SkittishOrig");
            if (ShortcutOn("skittishmoononly"))
            {
                Type d = typeof(Sim.BeSkittishAboutFullMoon).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
                if (d == null) AppliedLog().Add("skittishmoononly: not found: Sim.BeSkittishAboutFullMoon.Definition");
                else Patch(d, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(MpTestHook), "MoonHook", "MoonOrig");
            }
        }

        // Pure: the clip for this dog. EA's prefixes: cd puppy (both sizes), ad dog, al little dog.
        internal static string MpDogClip(bool puppy, bool little) { return (puppy ? "cd" : little ? "al" : "ad") + "_trait_skittish_x"; }

        public class MpRunHook
        {
            public bool SkittishHook()
            {
                Sim s = ((InteractionInstance)(object)this).InstanceActor;
                if (s == null || !s.IsADogSpecies || !MpOn("skittishdoganim", kMpClip)) return SkittishOrig();
                s.PlaySoloAnimation(MpDogClip(s.SimDescription.Child, s.IsLittleDog), true, ProductVersion.EP5);
                return true;
            }
            public bool SkittishOrig() { return true; }
        }

        public class MpTestHook
        {
            public bool MoonHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!MoonOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                return (SimClock.IsNightTime() && SimClock.IsFullMoon()) || !MpOn("skittishmoononly", kMpTest);
            }
            public bool MoonOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
    }
}

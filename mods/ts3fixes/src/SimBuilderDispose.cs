using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // simbuilderdispose (tuning kSimBuilderDispose, ON by default, leak fix; docs/4202).
    //
    // [verified, decompiled SimBuilder / BuffTransformation / OccultBaseClass / Service] SimBuilder holds a native builder from
    // ICASUtils.SimBuilderCreate, freed only by Dispose() or by ~SimBuilder on the finalizer thread. Three EA methods build an
    // outfit in a local SimBuilder, call CacheOutfit and drop the builder without Dispose:
    //   BuffTransformation.BuffTransformationInstance.GenerateTransformOutfit (every transform outfit bake, often several per spin),
    //   OccultBaseClass.CreateUniform (occult uniforms: mummy, imaginary friend, overlays),
    //   Service.CreateSimDescriptionInternal (each service NPC made from a uniform).
    // EA's own builders elsewhere (OutfitUtils, SimDescription, SimDescriptionCore, OccultImaginaryFriend) call Dispose when done.
    // Native builders wait for a GC with a finalizer pass, and SimBuilderFree then runs on the finalizer thread.
    // Fix: while one of these three methods runs, builders that call SimBuilder.CacheOutfit are noted; when the method returns
    // (also on an exception) they are disposed on the sim thread, as EA does elsewhere. None of the three keeps its builder: the
    // local goes out of scope after CacheOutfit (the cached outfit is a resource key, independent of the builder).
    // A builder is noted only when its CacheOutfit instance name has the prefix that method's own local builder uses
    // ("BuffTransformation.GenerateTransformOutfitInternal_", "OccultManager.CreateOutfit_", "Service_"), so a long-lived builder
    // (CASLogic.mBuilder, SimBuilderTask, SimDescription's fix-data builder) reached from inside is never touched.
    // All three can yield inside OutfitUtils.SetOutfit (before CacheOutfit), so another task may run inside a scope; that is safe
    // because a noted builder is past its last use, and every scope exit disposes all noted builders. The depth and prefix only
    // decide what gets noted; both are reset at world quit. ResortMaintenance's two builders sleep between
    // build and cache (Simulator.Sleep) and are left to EA (lead in docs/4202).
    //
    // Counters: [38830] builders disposed, [38831] errors, [38832] would (a builder left to the finalizer, runtime switch off).
    // Check: SimBuilderDisposeChecks.cs.
    public static partial class Fixes
    {
        const int kSbdFixed = 38830, kSbdErrors = 38831, kSbdWould = 38832;
        static int sSbdDepth;
        static string sSbdPrefix;
        static readonly List<SimBuilder> sSbdHeld = new List<SimBuilder>(4);
        static bool sSbdReady;

        static void ApplySimBuilderDispose()
        {
            if (!ShortcutOn("simbuilderdispose")) return;
            if (!Patch(typeof(SimBuilder), "CacheOutfit", new Type[] { typeof(string), typeof(ulong), typeof(bool) }, typeof(SbdBuilderHook), "CacheHook", "CacheOrig"))
                return;
            bool any = Patch(typeof(BuffTransformation.BuffTransformationInstance), "GenerateTransformOutfit", new Type[] { typeof(SimOutfit) }, typeof(SbdTransformHook), "GtoHook", "GtoOrig");
            any |= Patch(typeof(OccultBaseClass), "CreateUniform", new Type[] { typeof(string), typeof(CASAgeGenderFlags), typeof(ProductVersion), typeof(CASSkinTones), typeof(float) },
                typeof(SbdStaticHook), "UniformHook", "UniformOrig");
            any |= Patch(typeof(Service), "CreateSimDescriptionInternal", new Type[] { typeof(Service), typeof(string), typeof(CASAgeGenderFlags), typeof(CASAgeGenderFlags), typeof(WorldName), typeof(bool).MakeByRefType() },
                typeof(SbdStaticHook), "ServiceHook", "ServiceOrig");
            sSbdReady = any;
            if (any) World.OnWorldQuitEventHandler += delegate { sSbdDepth = 0; sSbdPrefix = null; sSbdHeld.Clear(); };
        }

        const string kSbdGto = "BuffTransformation.GenerateTransformOutfitInternal_", kSbdUniform = "OccultManager.CreateOutfit_", kSbdService = "Service_";

        static string SbdEnter(string prefix) { string old = sSbdPrefix; sSbdPrefix = prefix; sSbdDepth++; return old; }

        // Leaves a scope and disposes every builder noted so far: each one is past its CacheOutfit, the last use in all three methods,
        // so this is safe even for a builder another task noted while this one slept.
        static void SbdExit(string old)
        {
            sSbdPrefix = old;
            if (--sSbdDepth < 0) sSbdDepth = 0;
            if (sSbdHeld.Count == 0) return;
            int[] c = PatchCounters();
            bool on = ShortcutOn("simbuilderdispose");
            foreach (SimBuilder b in sSbdHeld)
            {
                if (!on) { c[kSbdWould]++; continue; }  // switch flipped off after load: EA's finalizer frees it
                try { b.Dispose(); c[kSbdFixed]++; }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSbdErrors]++; }
            }
            sSbdHeld.Clear();
        }

        // Pure (also used by the check): is a builder that cached under this instance name inside a scope noted?
        internal static bool SbdNote(int depth, string prefix, string instanceName, bool alreadyNoted)
        {
            return depth > 0 && prefix != null && instanceName != null && instanceName.StartsWith(prefix, StringComparison.Ordinal) && !alreadyNoted;
        }

        public class SbdBuilderHook
        {
            public ResourceKey CacheHook(string instanceName, ulong uniformComponents, bool bSimSave)
            {
                ResourceKey k = CacheOrig(instanceName, uniformComponents, bSimSave);
                SimBuilder b = (SimBuilder)(object)this;
                if (sSbdDepth > 0 && SbdNote(sSbdDepth, sSbdPrefix, instanceName, sSbdHeld.Contains(b))) sSbdHeld.Add(b);
                return k;
            }
            public ResourceKey CacheOrig(string instanceName, ulong uniformComponents, bool bSimSave) { return ResourceKey.kInvalidResourceKey; } // receives SimBuilder.CacheOutfit(string, ulong, bool)'s original header
        }

        public class SbdTransformHook
        {
            public bool GtoHook(SimOutfit currentOutfit)
            {
                string old = SbdEnter(kSbdGto);
                try { return GtoOrig(currentOutfit); }
                finally { SbdExit(old); }
            }
            public bool GtoOrig(SimOutfit currentOutfit) { return false; } // receives BuffTransformationInstance.GenerateTransformOutfit's original header
        }

        public class SbdStaticHook
        {
            public static SimOutfit UniformHook(string sourceUniformName, CASAgeGenderFlags uniformAge, ProductVersion uniformProductVersion, CASSkinTones skinTone, float skinToneIndex)
            {
                string old = SbdEnter(kSbdUniform);
                try { return UniformOrig(sourceUniformName, uniformAge, uniformProductVersion, skinTone, skinToneIndex); }
                finally { SbdExit(old); }
            }
            public static SimOutfit UniformOrig(string sourceUniformName, CASAgeGenderFlags uniformAge, ProductVersion uniformProductVersion, CASSkinTones skinTone, float skinToneIndex) { return null; } // receives OccultBaseClass.CreateUniform's original header

            public static SimDescription ServiceHook(Service service, string outfitName, CASAgeGenderFlags ageIfRandom, CASAgeGenderFlags genderIfRandom, WorldName homeWorld, out bool randomlyCreated)
            {
                string old = SbdEnter(kSbdService);
                try { return ServiceOrig(service, outfitName, ageIfRandom, genderIfRandom, homeWorld, out randomlyCreated); }
                finally { SbdExit(old); }
            }
            public static SimDescription ServiceOrig(Service service, string outfitName, CASAgeGenderFlags ageIfRandom, CASAgeGenderFlags genderIfRandom, WorldName homeWorld, out bool randomlyCreated) { randomlyCreated = false; return null; } // receives Service.CreateSimDescriptionInternal's original header
        }
    }
}

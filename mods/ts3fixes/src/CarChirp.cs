using System;
using System.Reflection;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // carchirp (tuning kCarChirp, off by default; docs/2101). EA bug fix in owned cars (CarOwnable).
    //
    // [verified, decompiled] CarOwnable.Release (a Sim gets out and the car is put away) starts mGetOutChirpSound, the
    // key-fob chirp EA names per model (GetOutChirpSoundName: veh_keys_car_close_sedan, _sports, _van, ...). The sound is
    // made in CarOwnable.CreateSound (from OnStartup and ImportContent), whose test is inverted:
    // `mGetOutChirpSound == null && !Objects.IsValid(ObjectId)`. A car in the world has a valid ObjectId there, so the
    // sound is never made and Release finds null: the chirp never plays. EA's sibling Car.CreateSound (the base class, same
    // name) tests `Objects.IsValid(ObjectId)` and works (engine sounds play).
    // Fix: when Release runs, the car's chirp sound is still null and its ObjectId is valid, make it the way CreateSound
    // meant to (new ObjectSound(ObjectId, GetOutChirpSoundName)); EA's Release then starts it and EA's Dispose stops and
    // frees it. Release is the only reader, so this covers cars loaded before the switch was read too. Sound only: no Sim,
    // household or save data changes, so no hh variant.
    //
    // Counters: [10048] chirp sounds made, [10049] already there (EA path or made earlier), [10050] errors,
    // [16090] would-fix (switch off: sound missing and ObjectId valid at Release, EA's silent path kept).
    // Check: CarChirpChecks.cs.
    public static partial class Fixes
    {
        static readonly FieldInfo sCchSound = typeof(CarOwnable).GetField("mGetOutChirpSound", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly PropertyInfo sCchName = typeof(CarOwnable).GetProperty("GetOutChirpSoundName", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyCarChirp()
        {
            if (sCchSound == null || sCchName == null)
            {
                AppliedLog().Add("carchirp: CarOwnable chirp members not found, not patched");
                return;
            }
            Patch(typeof(CarOwnable), "Release", typeof(CchHook), "ReleaseHook", "ReleaseOrig");
        }

        // ---- decision (also used by the check): make the missing chirp sound? ----
        internal static bool CchMake(bool on, bool soundMissing, bool idValid)
        {
            return on && soundMissing && idValid;
        }

        // Makes the chirp sound of car when it is missing; returns true when it made one.
        static bool CchEnsure(CarOwnable car)
        {
            if (car == null) return false;
            bool missing = sCchSound.GetValue(car) == null;
            if (!missing)
            {
                PatchCounters()[10049]++;
                return false;
            }
            if (!CchMake(true, true, Sims3.SimIFace.Objects.IsValid(car.ObjectId))) return false;
            string name = sCchName.GetValue(car, null) as string;
            if (string.IsNullOrEmpty(name)) return false;
            sCchSound.SetValue(car, new ObjectSound(car.ObjectId, name));
            PatchCounters()[10048]++;
            return true;
        }

        public class CchHook
        {
            public void ReleaseHook(bool fadeOut)
            {
                if (ShortcutOn("carchirp"))
                {
                    try
                    {
                        object st = this;
                        CchEnsure(st as CarOwnable);
                    }
                    catch (Exception) { PatchCounters()[10050]++; }
                }
                else
                {
                    // would-fix (switch off): the same read-only test, EA's Release then plays nothing
                    try
                    {
                        object st = this;
                        CarOwnable car = st as CarOwnable;
                        if (car != null && sCchSound.GetValue(car) == null && Sims3.SimIFace.Objects.IsValid(car.ObjectId)) PatchCounters()[16090]++;
                    }
                    catch (Exception) { PatchCounters()[10050]++; }
                }
                ReleaseOrig(fadeOut);
            }
            public void ReleaseOrig(bool fadeOut) { } // receives CarOwnable.Release's original body
        }
    }
}

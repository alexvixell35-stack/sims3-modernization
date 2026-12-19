using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cavesurfaceshow / cavesurfaceshowhh (tunings kCaveSurfaceShow / kCaveSurfaceShowHh, off by default; docs/2152).
    // EA bug fix in Island Paradise's underwater caves.
    //
    // [verified, ilspycmd UnderwaterCave+Explore] Run registers HideSimCallback (script event 201, HiddenFlags.Model) before
    // the "Explore" state. Only the "Exit" branch registers ShowSimCallback (event 202, HiddenFlags.Nothing). When the cave
    // tunnel leads to a surface marker (mDestinationToWarpTo is not a cave), Run moves the Sim there, calls
    // CancelPosture instead of playing "Exit", then StandardExit. Cleanup clears the flags only while StandardExit has not
    // run, and EndScubaDive / ScubaDiving.OnExitPosture only fade (opacity). The Sim surfaces with its model hidden until
    // it is reset.
    // Fix: after EA's Run, when the destination is a non-cave and the Sim's hidden flags are exactly Model (EA's hide and
    // nothing else), they are set to Nothing as ShowSimCallback does. Anything else is left to EA.
    // Scope: cavesurfaceshow acts for NPCs; cavesurfaceshowhh (with it) also for household and selected Sims.
    //
    // Counters: [10900] Sims shown after a surface warp, [10901] left to EA (switch off for this Sim),
    // [10902] surface warps whose flags were not EA's hide (left alone), [10903] errors. Check: CaveSurfaceShowChecks.cs.
    public static partial class Fixes
    {
        const BindingFlags kCssAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Type sCssType = typeof(UnderwaterCave).GetNestedType("Explore", kCssAll);
        static readonly FieldInfo sCssDest = sCssType == null ? null : sCssType.GetField("mDestinationToWarpTo", kCssAll);

        internal static string CssMissing()
        {
            string m = "";
            if (sCssType == null) m += "UnderwaterCave+Explore ";
            if (sCssDest == null) m += "Explore.mDestinationToWarpTo ";
            return m.Trim();
        }

        static void ApplyCaveSurfaceShow()
        {
            string m = CssMissing();
            if (m.Length > 0) { AppliedLog().Add("cavesurfaceshow: members not found (" + m + "), not patched"); return; }
            Patch(sCssType, "Run", Type.EmptyTypes, typeof(CssHook), "RunHook", "RunOrig");
        }

        // Pure: 0 = nothing to do, 1 = show the Sim, 2 = left to EA (switch off for this Sim), 3 = flags not EA's hide
        internal static int CssDecide(bool on, bool hhOn, bool playerSim, bool surfaceWarp, bool modelHiddenOnly, bool anyHidden)
        {
            if (!surfaceWarp || !anyHidden) return 0;
            if (!modelHiddenOnly) return 3;
            return on && (hhOn || !playerSim) ? 1 : 2;
        }

        public abstract class CssHook : Interaction<Sim, UnderwaterCave>
        {
            public bool RunHook()
            {
                bool result = RunOrig();
                try
                {
                    Sim sim = Actor;
                    IUnderwaterCaveDestination dest = sCssDest.GetValue(this) as IUnderwaterCaveDestination;
                    if (sim == null || sim.HasBeenDestroyed || dest == null || dest.IsCave) return result;
                    HiddenFlags f = sim.GetHiddenFlags();
                    int d = CssDecide(ShortcutOn("cavesurfaceshow"), ShortcutOn("cavesurfaceshowhh"), IsPlayerSim(sim), true,
                        f == HiddenFlags.Model, f != HiddenFlags.Nothing);
                    if (d == 1) { sim.SetHiddenFlags(HiddenFlags.Nothing); PatchCounters()[10900]++; }
                    else if (d == 2) PatchCounters()[10901]++;
                    else if (d == 3) PatchCounters()[10902]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[10903]++; }
                return result;
            }

            public bool RunOrig() { return false; } // UnderwaterCave+Explore.Run
        }
    }
}

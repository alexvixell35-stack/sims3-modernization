using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/3201: world-level skips of hot checks whose answer is fixed when the world has no such content. Exact: in live
    // mode EA's own code returns the same answer whenever WcfNo says the content is absent (WorldContentFlags.cs).
    //
    // tombfogskip (tuning kTombFogSkip, ON). [verified, decompiled TombRoomManager] IsObjectInATombOrHiddenRoom(obj, bool),
    //   IsObjectInAFoggedRoom(obj, bool), IsPointInAFoggedRoom and IsPointInATombOrHiddenRoom walk the object's parent chain
    //   and read LotCurrent / GetLotAtPoint (native) only to find that the lot's tomb table is empty; in live mode they then
    //   return false. Autonomy asks per pair (CheckAvailability, CommonTests): 125 samples, 5.8% of scoring, 0.27% of all
    //   managed time in docs/97 §3 [measured]. With no lot holding a tomb or hidden room, the hooks answer false at once.
    //   In a tomb world (Al Simhara, Shang Simla, Champs Les Sims, worlds with placed tomb markers) EA's per-lot path runs.
    // scubalotskip (tuning kScubaLotSkip, ON). [verified, decompiled InteractionDefinitionUtilities.ScubaLotTests] With
    //   Island Paradise installed, every interaction test reads the target's level and lot, the hit lot for terrain, or an
    //   inventory owner's lot, and refuses only when one of them IsDivingLot. With no diving lot in the world it is Pass:
    //   63 samples, 2.9% of scoring (docs/97 §3) [measured].
    // Counters: [32810] tomb/fog calls answered at once, [32811] would (runtime switch off), [32812] errors; [32813] scuba
    // tests answered at once, [32814] would, [32815] errors. Shared: 32808 scans, 32809 content bits, 32816 errors.
    // Check: WorldGateChecks.cs.
    public static partial class Fixes
    {
        const int kTfSkip = 32810, kTfWould = 32811, kTfErrors = 32812, kSlSkip = 32813, kSlWould = 32814, kSlErrors = 32815;

        static void ApplyWorldGate()
        {
            if (ShortcutOn("tombfogskip"))
            {
                WcfInstall();
                Patch(typeof(TombRoomManager), "IsObjectInATombOrHiddenRoom", new Type[] { typeof(IGameObject), typeof(bool) }, typeof(WgHook), "TombHook", "TombOrig");
                Patch(typeof(TombRoomManager), "IsObjectInAFoggedRoom", new Type[] { typeof(IGameObject), typeof(bool) }, typeof(WgHook), "FogHook", "FogOrig");
                Patch(typeof(TombRoomManager), "IsPointInAFoggedRoom", new Type[] { typeof(Vector3) }, typeof(WgHook), "FogPtHook", "FogPtOrig");
                Patch(typeof(TombRoomManager), "IsPointInATombOrHiddenRoom", new Type[] { typeof(Vector3) }, typeof(WgHook), "TombPtHook", "TombPtOrig");
            }
            if (ShortcutOn("scubalotskip"))
            {
                WcfInstall();
                Patch(typeof(InteractionDefinitionUtilities), "ScubaLotTests", new Type[] { typeof(InteractionDefinition), typeof(Sim), typeof(IGameObject), typeof(InteractionInstanceParameters) },
                    typeof(WgHook), "ScubaHook", "ScubaOrig");
            }
        }

        // Is this call answered at once? Counts on the real path: answered (switch on) or would (runtime switch off).
        static bool WgSkip(int bit, int skipSlot, string sw)
        {
            try
            {
                if (!WcfNo(bit)) return false;
                int[] c = PatchCounters();
                if (!ShortcutOn(sw)) { c[skipSlot + 1]++; return false; } // would
                c[skipSlot]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[skipSlot + 2]++; return false; } // errors: EA's path
        }

        public class WgHook
        {
            public static bool TombHook(IGameObject gameObject, bool allowHidden)
            {
                if (WgSkip(kWcfTombs, kTfSkip, "tombfogskip")) return false;
                return TombOrig(gameObject, allowHidden);
            }
            public static bool TombOrig(IGameObject gameObject, bool allowHidden) { return false; } // receives IsObjectInATombOrHiddenRoom's body

            public static bool FogHook(IGameObject gameObject, bool useCachedValues)
            {
                if (WgSkip(kWcfTombs, kTfSkip, "tombfogskip")) return false;
                return FogOrig(gameObject, useCachedValues);
            }
            public static bool FogOrig(IGameObject gameObject, bool useCachedValues) { return false; } // receives IsObjectInAFoggedRoom(obj, bool)'s body

            public static bool FogPtHook(Vector3 point)
            {
                if (WgSkip(kWcfTombs, kTfSkip, "tombfogskip")) return false;
                return FogPtOrig(point);
            }
            public static bool FogPtOrig(Vector3 point) { return false; } // receives IsPointInAFoggedRoom's body

            public static bool TombPtHook(Vector3 point)
            {
                if (WgSkip(kWcfTombs, kTfSkip, "tombfogskip")) return false;
                return TombPtOrig(point);
            }
            public static bool TombPtOrig(Vector3 point) { return false; } // receives IsPointInATombOrHiddenRoom's body

            public static InteractionTestResult ScubaHook(InteractionDefinition interactionDefinition, Sim actor, IGameObject target, InteractionInstanceParameters parameters)
            {
                if (WgSkip(kWcfDiving, kSlSkip, "scubalotskip")) return InteractionTestResult.Pass;
                return ScubaOrig(interactionDefinition, actor, target, parameters);
            }
            public static InteractionTestResult ScubaOrig(InteractionDefinition interactionDefinition, Sim actor, IGameObject target, InteractionInstanceParameters parameters) { return InteractionTestResult.Pass; } // receives ScubaLotTests's body
        }
    }
}

using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // seashellfade (tuning kSeashellFade, ON by default; docs/2154). EA bug fix.
    //
    // [verified, decompiled Seashell.CollectSeaShellCommon] The common pick-up of a sea shell or bottle (Collect,
    // CollectUnderwater, the EP10 treasure chest) first calls Target.FadeOut(), then Actor.Inventory.TryToAdd(Target). Only on
    // success does it put the opacity back (SetOpacity(1, 0)) after RemoveFromWorld. When the add fails (the inventory
    // refuses the item: no space left in a capped inventory, or the item's ValidInventories / CanAddToInventory say no) the
    // method returns false and the shell stays in the world at opacity 0: invisible, still a world object, and its spawner
    // (MaxSpawnCapacity 1) makes nothing new until the untaken object is deleted.
    // Fix: CollectSeaShellCommon is wrapped; after EA's body returned false, a shell that still exists gets EA's own
    // SetOpacity(1, 0) back. Successful pick-ups are untouched. Applies to every Sim (an EA bug fix, no household twin).
    // Swapped only when the switch is True at load.
    //
    // Counters: [28664] failed pick-ups un-faded (fixed), [28665] seen with the switch off (would fix), [28666] errors.
    // Check: SeashellFadeChecks.cs.
    public static partial class Fixes
    {
        const int kSsfdFixed = 28664, kSsfdWould = 28665, kSsfdErrors = 28666;

        static void ApplySeashellFade()
        {
            if (Instantiator.kSeashellFade)
                Patch(typeof(Seashell), "CollectSeaShellCommon", new Type[] { typeof(Sim), typeof(Seashell) }, typeof(SsfdHook), "CollectHook", "CollectOrig");
        }

        // Pure (also used by the check): put the opacity back? Only with the switch on, after EA's false, for a shell that
        // still exists.
        internal static bool SsfdUnfade(bool on, bool eaResult, bool shellAlive)
        {
            return on && !eaResult && shellAlive;
        }

        public class SsfdHook
        {
            public static bool CollectHook(Sim actor, Seashell target)
            {
                bool r = CollectOrig(actor, target);
                if (r) return r;
                int[] c = PatchCounters();
                try
                {
                    bool alive = target != null && !target.HasBeenDestroyed;
                    if (!alive) return r;
                    if (SsfdUnfade(ShortcutOn("seashellfade"), r, alive)) { target.SetOpacity(1f, 0f); c[kSsfdFixed]++; }
                    else c[kSsfdWould]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSsfdErrors]++; }
                return r;
            }
            public static bool CollectOrig(Sim actor, Seashell target) { return false; } // receives Seashell.CollectSeaShellCommon's original body
        }
    }
}

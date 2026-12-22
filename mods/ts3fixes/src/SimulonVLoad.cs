using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // simulonvload (tuning kSimulonVLoad, ON by default: it restores EA's intended behavior; docs/2181).
    //
    // [verified, decompiled SimulonVCollectable / AbstractArtObject / GameObject / ItemComponent]
    // SimulonVCollectable (Into the Future: the star dust and dark matter a Sim brings back from the observatory's light
    // travel) adds its two interactions only in OnCreation: "Put in Inventory" (PutInInventory) on the object and "Place"
    // (IPlaceableObject_Place) on its inventory item. GameObject.mInteractions and ItemComponent.InteractionsInventory
    // are both [Persistable(false)], and a loaded object runs OnLoad and OnStartup, not OnCreation. The class has no
    // OnStartup of its own, so after the first save and load a collectable on a lot can no longer be picked up from its
    // menu and one in an inventory has no "Place". 102 other classes add their item interactions in OnStartup; this is
    // the only one that does it in OnCreation.
    // Fix: a swap of AbstractArtObject.OnStartup (the startup this class inherits). After EA's body, for a
    // SimulonVCollectable, each of the two interactions that is missing is added with EA's own AddInteraction /
    // AddInventoryInteraction. A new object already has both (OnCreation runs before OnStartup), so nothing is added
    // twice. The swap goes in only when the switch is on at load. Not Sim-scoped: object menus only.
    // Counters: [29390] interactions added again, [29391] would (missing with the switch off, left missing),
    // [29392] errors. Check: SimulonVLoadChecks.cs.
    public static partial class Fixes
    {
        const int kSvlFixed = 29390, kSvlWould = 29391, kSvlErrors = 29392;

        static void ApplySimulonVLoad()
        {
            if (!ShortcutOn("simulonvload")) return;
            Patch(typeof(AbstractArtObject), "OnStartup", typeof(SvlHook), "StartHook", "StartOrig");
        }

        // Pure rule: which of the two to add. The inventory one needs an item component to hold it.
        internal static int SvlMissing(bool hasPutInInventory, bool hasItemComponent, bool hasPlace)
        {
            return (hasPutInInventory ? 0 : 1) | (hasItemComponent && !hasPlace ? 2 : 0);
        }

        static bool SvlHas(List<InteractionObjectPair> list, InteractionDefinition def)
        {
            if (list == null) return false;
            foreach (InteractionObjectPair p in list) if (p != null && object.ReferenceEquals(p.InteractionDefinition, def)) return true;
            return false;
        }

        // bit 1: "Put in Inventory" missing on the object, bit 2: "Place" missing on its inventory item
        static int SvlMissing(SimulonVCollectable o)
        {
            ItemComponent item = o.ItemComp;
            return SvlMissing(SvlHas(o.Interactions, PutInInventory.Singleton), item != null && item.InteractionsInventory != null,
                item != null && SvlHas(item.InteractionsInventory, IPlaceableObject_Place.Singleton));
        }

        // After EA's startup body. The detection is read-only and runs the same way on and off.
        static void SvlAfterStartup(SimulonVCollectable o)
        {
            int[] c = PatchCounters();
            try
            {
                int missing = SvlMissing(o);
                if (missing == 0) return;
                int n = (missing & 1) + ((missing & 2) >> 1);
                if (!ShortcutOn("simulonvload")) { c[kSvlWould] += n; return; }
                if ((missing & 1) != 0) o.AddInteraction(PutInInventory.Singleton);
                if ((missing & 2) != 0) o.AddInventoryInteraction(IPlaceableObject_Place.Singleton);
                c[kSvlFixed] += n;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSvlErrors]++; }
        }

        public class SvlHook
        {
            public void StartHook()
            {
                StartOrig();
                SimulonVCollectable o = (object)this as SimulonVCollectable;
                if (o != null) SvlAfterStartup(o);
            }
            public void StartOrig() { } // the original
        }
    }
}

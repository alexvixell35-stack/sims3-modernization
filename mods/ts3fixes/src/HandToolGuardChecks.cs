using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        static readonly List<CollectableRelic> sHtgJars = new List<CollectableRelic>();

        // Harness (reflect_call), one step a call, a few seconds apart (the game gives a new object its room later):
        //   place  a whole set of canopic jars around the selected Sim
        //   plain  the last jar goes through the game's own "placed" listener chain while the UI holds it
        //   dead   the same with a disposed broadcaster in EA's saved list, as a cleaned-up lot leaves it
        //   item   a jar whose own code throws leaves the family inventory
        //   grey   the first stack of the Sim's inventory gets the mark of a cut-off drag, then the pass of a world load runs
        //   clean  the jars are deleted
        // "stuck True" = the UI still holds the jar afterwards, so inventories ignore clicks.
        public static string HandToolGuardCheck(string what)
        {
            Sim a = Sim.ActiveActor;
            SceneMgrWindow w = UIManager.GetSceneWindow();
            if (a == null || a.Household == null || w == null) return "ran: no active Sim or scene window";
            int c0 = PatchCounters()[kHtg], c1 = PatchCounters()[kHtg + 1];
            string head = "switch " + (SwOn(kSwHandGuard) ? "on" : "off") + ", " + what + ": ";
            if (what == "clean") { foreach (CollectableRelic j in sHtgJars) j.Destroy(); sHtgJars.Clear(); return head + "done"; }
            if (what == "grey")
            {
                Inventory inv = a.Inventory;
                foreach (InventoryStack k in inv.InventoryItems.Values)
                {
                    k.InUse = true;
                    HtgWorldLoaded(null, null);
                    bool still = k.InUse;
                    k.InUse = false;
                    return head + "stack still grey " + still;
                }
                return head + "the Sim's inventory is empty";
            }
            if (what == "place")
            {
                Vector3 p = a.Position;
                foreach (CollectableRelicData d in Relic.sCollectionToRelicDataMap[(uint)CollectableRelicType.ConopicJars].Relics)
                {
                    CollectableRelic j = Relic.CreateCollectableRelicOfType(CollectableRelicType.ConopicJars, 100, d);
                    if (j == null) return head + "a jar could not be made";
                    sHtgJars.Add(j);
                    j.SetPosition(new Vector3(p.x + 0.1f * sHtgJars.Count, p.y, p.z));
                    j.AddToWorld();
                }
                return head + sHtgJars.Count + " jars";
            }
            if (sHtgJars.Count == 0) return head + "no jars, place first";
            CollectableRelic jar = sHtgJars[sHtgJars.Count - 1];
            if (what == "item") return head + HtgItemCheck(a.Household.SharedFamilyInventory.Inventory, jar) + ", exceptions stopped +" + (PatchCounters()[kHtg] - c0);
            IList list = sHtgRelics.GetValue(null) as IList;
            if (list == null) { list = new List<ReactionBroadcaster>(); sHtgRelics.SetValue(null, list); }
            int before = list.Count;
            if (what == "dead")
            {
                ReactionBroadcaster dead = new ReactionBroadcaster(jar, new ReactionBroadcasterParams(), delegate(Sim s, ReactionBroadcaster b) { });
                dead.Dispose();
                list.Insert(0, dead);
            }
            string threw = "nothing";
            bool stuck;
            MethodInfo reg = typeof(SceneMgrWindow).GetMethod("RegisterLiveDragEvents", kInstAll), unreg = typeof(SceneMgrWindow).GetMethod("UnregisterLiveDragEvents", kInstAll);
            reg.Invoke(w, null);
            w.DraggedObjects.Insert(0, jar.ObjectId);
            try { World.OnHandToolEditCallback(null, new World.HandToolEditEventArgs(jar.ObjectId.Value, World.eEditTypeHandTool.kEditTypePlaced)); }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception e) { threw = e.GetType().Name + " " + (e.StackTrace ?? "").Trim().Split('\n')[0].Trim(); }
            stuck = w.DraggedObjects.Contains(jar.ObjectId);
            w.DraggedObjects.Remove(jar.ObjectId);
            unreg.Invoke(w, null);
            string r = head + "threw " + threw + ", stuck " + stuck + "; jars in room " + jar.RoomId + ": " + jar.LotCurrent.GetObjectsInRoom<CollectableRelic>(jar.RoomId).Count + ", list " + before + " to " + list.Count
                + ", exceptions stopped +" + (PatchCounters()[kHtg] - c0) + ", dead entries dropped +" + (PatchCounters()[kHtg + 1] - c1);
            HtgDropDead(list);
            return r;
        }

        // A window must hear that the item left although the item's own code throws, and the item must know it is in no inventory.
        static string HtgItemCheck(Inventory inv, GameObject jar)
        {
            if (!inv.TryToAdd(jar)) return "the family inventory does not take the jar";
            int heard = 0;
            string r = "threw nothing";
            InventoryEventCallback ear = delegate(uint stack, InventoryEvent ev, IGameObject obj) { if (obj == jar) heard++; };
            ItemComponent.OnRemoveFromInventoryCallback bad = delegate(IGameObject obj, Inventory from) { throw new InvalidOperationException("HandToolGuardCheck"); };
            jar.ItemComp.OnRemoveFromInventoryEvent += bad;
            inv.EventCallback += ear;
            try { inv.TryToRemove(jar); }
            catch (InvalidOperationException) { r = "threw"; }
            inv.EventCallback -= ear;
            jar.ItemComp.OnRemoveFromInventoryEvent -= bad;
            r += ", window told " + heard + ", item out " + (jar.ItemComp.InventoryParent == null);
            jar.ItemComp.InventoryParent = null;
            return r;
        }
    }
}

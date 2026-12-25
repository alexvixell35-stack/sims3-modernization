using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Tomb treasure (docs/7603), each fix with its own switch, all ON by default (EA bug fixes). Every Sim (docs/1024). All causes
    // [verified, decompiled and shipped Treasures data].
    //   keystonelock: TreasureChest.InsertKeystone queues "insert" and, behind it, "open" with a flag that skips the lock test. When the
    //     insert is cancelled or fails, the chest opens anyway and the keystone stays in the inventory. Now the open step looks at the lock
    //     again. The lock only gets stricter.
    //   coinpilecredit: a pile of ancient coins credits the household in its acquisition message, and that is played for the first treasure of
    //     a list only. Every other pile is destroyed. Now a pile that has not been credited yet is credited before EA destroys it.
    //   pedestalextras: TreasureSpawnPoint places the first object of a treasure and forgets the others (4 dried foods, 2 bottles, all metal bars):
    //     they stay outside the world for good. Now they wait in an EA TreasureComponent on the first one, which is saved with it, and
    //     go to the same inventory when it is picked up.
    //   driedfoodtrait: TreasureInfo.PickDriedFood favours the best food for everybody. Every other pick does that for Learned Relic Hunters only.
    //   hoardernorelic: the relic picks call ApplyHistoricalHoarderBonus before their null test. Now a hoarder gets EA's empty answer, as
    //     everybody else does.
    // Counters: would / fixed / errors each: [65070-65072] keystonelock, [65073-65075] coinpilecredit, [65076-65078] pedestalextras, [65079-65081]
    // driedfoodtrait, [65082-65084] hoardernorelic. 65085-65099 spare.
    public static partial class Fixes
    {
        const int kWtrLock = 65070, kWtrCoin = 65073, kWtrExtra = 65076, kWtrFood = 65079, kWtrHoard = 65082;
        const BindingFlags kWtrAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool WtrAsk();
        delegate void WtrPlace(GameObject treasure);

        static readonly Type sWtrOpen = typeof(TreasureChest).GetNestedType("OpenWithAnimation", kWtrAny), sWtrInfo = typeof(TreasureComponent).GetNestedType("TreasureInfo", kWtrAny);
        static readonly FieldInfo sWtrFromKey = sWtrOpen == null ? null : sWtrOpen.GetField("IsFromInsertKeystone", kWtrAny);
        static readonly MethodInfo sWtrLocked = typeof(TreasureChest).GetMethod("IsLocked", kWtrAny | BindingFlags.DeclaredOnly), sWtrPut = typeof(TreasureSpawnPoint).GetMethod("PlaceTreasure", kWtrAny | BindingFlags.DeclaredOnly);
        static readonly FieldInfo sWtrCredited = typeof(AncientCoinPile).GetField("mCollectedCoinCount", kWtrAny);
        static readonly FieldInfo sWtrShown = typeof(TreasureSpawnPoint).GetField("mSpawnedTreasure", kWtrAny), sWtrClobbered = typeof(TreasureSpawnPoint).GetField("mClobberedTreasure", kWtrAny),
            sWtrQuest = typeof(TreasureSpawnPoint).GetField("mIsAdventureTreasure", kWtrAny);
        static readonly FieldInfo sWtrFoodW = WtrInfoField("mDriedFoodTypeWeights"), sWtrFoodT = WtrInfoField("mDriedFoodTypes"), sWtrFoodN = WtrInfoField("mNumberOfDriedFoods");

        static FieldInfo WtrInfoField(string n) { return sWtrInfo == null ? null : sWtrInfo.GetField(n, kWtrAny); }

        static void ApplyTreasureFixes()
        {
            if (ShortcutOn("keystonelock"))
            {
                if (sWtrFromKey == null || sWtrLocked == null) AppliedLog().Add("keystonelock: TreasureChest members not found, EA's code stays");
                else Patch(typeof(TreasureChest).GetNestedType("OpenWithAnimation", BindingFlags.Public | BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(WtrLockHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("coinpilecredit"))
            {
                if (sWtrCredited == null) AppliedLog().Add("coinpilecredit: AncientCoinPile.mCollectedCoinCount not found, EA's code stays");
                else Patch(typeof(AncientCoinPile), "GetAcquiredBySim", new Type[] { typeof(Sim) }, typeof(WtrCoinHook), "GetHook", "GetOrig");
            }
            if (ShortcutOn("pedestalextras"))
            {
                if (sWtrShown == null || sWtrClobbered == null || sWtrQuest == null || sWtrPut == null) AppliedLog().Add("pedestalextras: TreasureSpawnPoint members not found, EA's code stays");
                else
                {
                    Patch(typeof(TreasureSpawnPoint), "SpawnTreasure", Type.EmptyTypes, typeof(WtrExtraHook), "SpawnHook", "SpawnOrig");
                    Patch(typeof(TreasureSpawnPoint), "OnObjectAddedToInventory", new Type[] { typeof(IGameObject), typeof(Inventory) }, typeof(WtrExtraHook), "TakenHook", "TakenOrig");
                    Patch(typeof(TreasureSpawnPoint), "CleanupConnectionToTreasure", new Type[] { typeof(bool) }, typeof(WtrExtraHook), "GoneHook", "GoneOrig");
                }
            }
            if (ShortcutOn("driedfoodtrait"))
            {
                if (sWtrFoodW == null || sWtrFoodT == null || sWtrFoodN == null) AppliedLog().Add("driedfoodtrait: TreasureInfo's fields not found, EA's code stays");
                else Patch(typeof(TreasureComponent).GetNestedType("TreasureInfo", BindingFlags.Public | BindingFlags.NonPublic), "PickDriedFood", null, typeof(WtrFoodHook), "FoodHook", "FoodOrig");
            }
            if (ShortcutOn("hoardernorelic"))
            {
                Patch(typeof(TreasureComponent).GetNestedType("TreasureInfo", BindingFlags.Public | BindingFlags.NonPublic), "PickCollectibleRelic", null, typeof(WtrHoardHook), "SetHook", "SetOrig");
                Patch(typeof(TreasureComponent).GetNestedType("TreasureInfo", BindingFlags.Public | BindingFlags.NonPublic), "PickTrashRelic", null, typeof(WtrHoardHook), "TrashHook", "TrashOrig");
                Patch(typeof(TreasureComponent).GetNestedType("TreasureInfo", BindingFlags.Public | BindingFlags.NonPublic), "PickNamedCollectibleRelic", null, typeof(WtrHoardHook), "NamedHook", "NamedOrig");
            }
        }

        // Only for an answer the hook gives itself; a change that can fail counts with WtrTry and WtrDone.
        static void WtrCount(string sw, int slot) { PatchCounters()[ShortcutOn(sw) ? slot + 1 : slot]++; }

        // Counts "would" when the switch is off. True: on, the caller acts and then says with WtrDone if the changed state is there.
        static bool WtrTry(string sw, int slot)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[slot]++;
            return false;
        }

        static void WtrDone(bool there, int slot) { PatchCounters()[there ? slot + 1 : slot + 2]++; }

        // ---- keystonelock ----

        public class WtrLockHook
        {
            public bool RunHook()
            {
                object self = this;
                try
                {
                    TreasureChest chest = ((InteractionInstance)self).Target as TreasureChest;
                    if ((bool)sWtrFromKey.GetValue(self) && chest != null && ((WtrAsk)Bind(typeof(WtrAsk), chest, sWtrLocked))())
                    {
                        WtrCount("keystonelock", kWtrLock);
                        if (ShortcutOn("keystonelock")) return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtrLock + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- coinpilecredit ----

        public class WtrCoinHook
        {
            public void GetHook(Sim actor)
            {
                try
                {
                    AncientCoinPile p = (AncientCoinPile)(object)this;
                    if (actor != null && actor.Household != null && (int)sWtrCredited.GetValue(p) == 0)  // EA sets it when it credits the pile, at least 10
                    {
                        if (WtrTry("coinpilecredit", kWtrCoin)) { p.PlayAcquisitionBehavior(actor); WtrDone((int)sWtrCredited.GetValue(p) != 0, kWtrCoin); }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtrCoin + 2]++; }
                GetOrig(actor);
            }
            public void GetOrig(Sim actor) { }
        }

        // ---- pedestalextras ----

        // The extras that wait with this object, as EA keeps an adventure item in a chest. They leave the component.
        static List<IGameObject> WtrTakeExtras(IGameObject shown)
        {
            GameObject g = shown as GameObject;
            TreasureComponent c = g == null || shown is TreasureSpawnPoint ? null : g.TreasureComponent;
            if (c == null) return null;
            List<IGameObject> l = c.GetAdventureTreasure();
            if (!g.HasBeenDestroyed) g.RemoveComponent<TreasureComponent>();
            return l;
        }

        static void WtrDestroy(List<IGameObject> l) { if (l != null) foreach (IGameObject o in l) if (o != null && !o.HasBeenDestroyed && !o.InInventory) o.Destroy(); }

        public class WtrExtraHook
        {
            public void SpawnHook()
            {
                TreasureSpawnPoint p = (TreasureSpawnPoint)(object)this;
                // EA's own test, and the branch that picks a new treasure
                if (sWtrShown.GetValue(p) != null || sWtrClobbered.GetValue(p) != null || !p.InWorld || Sims3.SimIFace.Environment.HasEditInGameModeSwitch || p.TreasureComponent == null) { SpawnOrig(); return; }
                List<IGameObject> all = p.TreasureComponent.GetStandardTreasure();
                GameObject first = all.Count > 0 && all[0] is ITreasureSpawnableObject ? all[0] as GameObject : null;
                try
                {
                    List<IGameObject> rest = new List<IGameObject>();
                    for (int i = first == null ? 0 : 1; i < all.Count; i++) if (all[i] != null) rest.Add(all[i]);
                    if (rest.Count > 0)
                    {
                        if (WtrTry("pedestalextras", kWtrExtra))
                        {
                            if (first != null && first.TreasureComponent == null) first.AddComponentFromImport<TreasureComponent>(new object[0]);  // EA's way for a finished object (Ingredient); AddComponent refuses this kind there
                            bool kept = first != null && first.TreasureComponent != null && first.TreasureComponent.PlaceAdventureTreasure(rest) && first.TreasureComponent.HasAdventureTreasure();
                            if (!kept) WtrDestroy(rest);
                            WtrDone(kept, kWtrExtra);  // they wait with the shown object; TakenHook hands them over
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtrExtra + 2]++; }
                if (first == null) return;
                ((WtrPlace)Bind(typeof(WtrPlace), p, sWtrPut))(first);
                sWtrQuest.SetValue(p, false);
            }
            // The shown object goes into an inventory: the extras follow a tick later, when EA's own add has finished.
            public void TakenHook(IGameObject obj, Inventory inventory)
            {
                TreasureSpawnPoint p = (TreasureSpawnPoint)(object)this;
                try
                {
                    List<IGameObject> rest = WtrTakeExtras(obj);
                    if (rest != null && rest.Count > 0) Simulator.AddObject(new OneShotFunctionTask(delegate { WtrHandOver(p, rest, inventory); }));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtrExtra + 2]++; }
                TakenOrig(obj, inventory);
            }
            public void GoneHook(bool destroyObject)
            {
                try { if (destroyObject) WtrDestroy(WtrTakeExtras(sWtrShown.GetValue((object)this) as IGameObject)); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtrExtra + 2]++; }
                GoneOrig(destroyObject);
            }
            public void SpawnOrig() { }
            public void TakenOrig(IGameObject obj, Inventory inventory) { }
            public void GoneOrig(bool destroyObject) { }
        }

        static void WtrHandOver(TreasureSpawnPoint p, List<IGameObject> rest, Inventory inventory)
        {
            try
            {
                Sim s = inventory.Owner as Sim;
                if (s != null && p.TreasureComponent != null) p.TreasureComponent.GiveTreasuresToSim(rest, s, false);  // EA's way, for chests and wells
                else foreach (IGameObject o in rest) if (!inventory.TryToAdd(o)) o.Destroy();  // as EA; else it stays outside the world for good
                if (s == null || !s.IsNPC)  // an NPC's inventory destroys what it is given
                    foreach (IGameObject o in rest) if (o.HasBeenDestroyed && !(o is IControlHowSimsAcquireMe)) { PatchCounters()[kWtrExtra + 2]++; break; }  // no room; coins credit themselves and go
            }
            catch (Exception) { PatchCounters()[kWtrExtra + 2]++; }
        }

        // ---- driedfoodtrait ----

        static List<IGameObject> WtrFood(object info, int multiplier)
        {
            List<float> weights = new List<float>();
            foreach (int w in (List<int>)sWtrFoodW.GetValue(info)) weights.Add(w);
            int kind = RandomUtil.GetWeightedIndex(weights);
            string name = WtrFoodName(((IList)sWtrFoodT.GetValue(info))[kind].ToString());
            List<IGameObject> l = new List<IGameObject>();
            for (int i = 0; i < (int)sWtrFoodN.GetValue(info) * multiplier; i++)
            {
                IGameObject o = GlobalFunctions.CreateObjectOutOfWorld(name);
                if (o != null) l.Add(o);
            }
            return l;
        }

        // Pure: EA's object name for a DriedFoodType.
        internal static string WtrFoodName(string type) { return type == "High" ? "DriedFoodHigh" : type == "Medium" ? "DriedFoodMid" : type == "Low" ? "DriedFoodLow" : null; }

        public class WtrFoodHook
        {
            public List<IGameObject> FoodHook(Sim sim, int multiplier, out string locKey)
            {
                if (sim == null || !sim.HasTrait(TraitNames.LearnedRelicHunter))
                {
                    try
                    {
                        if (WtrTry("driedfoodtrait", kWtrFood))
                        {
                            List<IGameObject> l = WtrFood((object)this, multiplier);
                            WtrDone(l.Count > 0, kWtrFood);
                            locKey = l.Count > 1 ? "DriedFood" : "DriedFoodSingle";
                            return l;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kWtrFood + 2]++; }
                }
                return FoodOrig(sim, multiplier, out locKey);
            }
            public List<IGameObject> FoodOrig(Sim sim, int multiplier, out string locKey) { locKey = null; return null; }
        }

        // ---- hoardernorelic ----

        // A hoarder's pick threw: no relic of this kind exists for this world. True: answer with EA's empty list.
        static bool WtrNoRelic(Sim s)
        {
            if (s == null || !s.SimDescription.RelicStats.IsHistoricalHoarder) return false;
            WtrCount("hoardernorelic", kWtrHoard);
            return ShortcutOn("hoardernorelic");
        }

        public class WtrHoardHook
        {
            public List<IGameObject> SetHook(Sim actor, int multiplier, out string locKey)
            {
                try { return SetOrig(actor, multiplier, out locKey); }
                catch (NullReferenceException) { if (!WtrNoRelic(actor)) throw; }
                locKey = "CollectibleRelicSingle";
                return new List<IGameObject>();
            }
            public List<IGameObject> TrashHook(Sim sim, int multiplier, out string locKey)
            {
                try { return TrashOrig(sim, multiplier, out locKey); }
                catch (NullReferenceException) { if (!WtrNoRelic(sim)) throw; }
                locKey = "TrashRelicSingle";
                return new List<IGameObject>();
            }
            public List<IGameObject> NamedHook(Sim actor, int multiplier, out string locKey)
            {
                try { return NamedOrig(actor, multiplier, out locKey); }
                catch (NullReferenceException) { if (!WtrNoRelic(actor)) throw; }
                locKey = "NamedCollectibleRelicSingle";
                return new List<IGameObject>();
            }
            public List<IGameObject> SetOrig(Sim actor, int multiplier, out string locKey) { locKey = null; return null; }
            public List<IGameObject> TrashOrig(Sim sim, int multiplier, out string locKey) { locKey = null; return null; }
            public List<IGameObject> NamedOrig(Sim actor, int multiplier, out string locKey) { locKey = null; return null; }
        }
    }
}

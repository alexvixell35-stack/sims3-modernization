using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2327: the relic of an adventure.
    //   questchest: a quest chest takes one relic. With another quest's relic still inside, EA drops the new one without a word: the chest then gives the old one, which does not count.
    //     A quest that is cancelled or done also empties the chest for everybody else.
    //   questearly: a Sim sent home early keeps the quests, but their relics and keys were destroyed.
    // The chest list is EA's own saved list of EA's own objects.
    public static partial class Fixes
    {
        static readonly FieldInfo sQrList = typeof(TreasureComponent).GetField("mSpecialTreasure", kInstAll);

        static void ApplyQuestRelic()
        {
            if (sQrList == null) { AppliedLog().Add("questrelic: TreasureComponent.mSpecialTreasure not found, not patched"); return; }
            Type[] opp = { typeof(Opportunity) };
            Patch(typeof(OpportunityManager), "SetupObjectsPostAcceptance", opp, typeof(QrManagerHook), "PostHook", "PostOrig");
            Patch(typeof(OpportunityManager), "SetupTimeout", opp, typeof(QrManagerHook), "TimeHook", "TimeOrig");
            Patch(typeof(Opportunity), "Cleanup", new Type[] { typeof(bool) }, typeof(QrCleanHook), "CleanHook", "CleanOrig");
            Patch(typeof(TreasureComponent), "GetAdventureTreasureInternal", new Type[] { typeof(Sim), typeof(bool), typeof(bool) }, typeof(QrOpenHook), "OpenHook", "OpenOrig");
        }

        // The chest of this quest. A dig site (TreasureSpawnPoint) changes its object itself and is left alone.
        static TreasureComponent QrChest(Opportunity op)
        {
            ObjectGuid id;
            if (op == null || string.IsNullOrEmpty(op.SetupObjectTreasureSpawner) || !AdventureComponent.AdventureKeys.TryGetValue(op.SetupObjectTreasureSpawner, out id)) return null;
            GameObject chest = id.ObjectFromId<GameObject>();
            return chest == null || chest is TreasureSpawnPoint ? null : chest.TreasureComponent;
        }

        // The household Sim whose running quest this relic belongs to, or null.
        static Sim QrOwner(IGameObject relic)
        {
            if (Household.ActiveHousehold == null) return null;
            foreach (Sim s in Household.ActiveHousehold.AllActors)
            {
                if (s.OpportunityManager == null) continue;
                foreach (Opportunity op in s.OpportunityManager.List) if (op.SetupObject != null && op.SetupObject == relic) return s;
            }
            return null;
        }

        static bool QrMarked(IGameObject relic)
        {
            GameObject o = relic as GameObject;
            return o != null && !o.HasBeenDestroyed && o.OpportunitySetupObjectComponent != null;
        }

        public class QrManagerHook
        {
            private void PostHook(Opportunity toAdd)
            {
                PostOrig(toAdd);
                if (toAdd == null || toAdd.SetupObject == null || toAdd.SetupObject.InWorld || !ShortcutOn("questchest")) return;
                TreasureComponent chest = QrChest(toAdd);
                if (chest == null) return;
                List<IGameObject> inside = (List<IGameObject>)sQrList.GetValue(chest);
                if (inside == null) sQrList.SetValue(chest, inside = new List<IGameObject>());
                if (!inside.Contains(toAdd.SetupObject)) inside.Add(toAdd.SetupObject);
            }

            private void PostOrig(Opportunity toAdd) { } // receives OpportunityManager.SetupObjectsPostAcceptance

            // After a trip EA takes the first object marked with the quest, which can be the relic another Sim has for the same one. A Sim without a relic in the pocket gets the one from the chest.
            private void TimeHook(Opportunity toAdd)
            {
                GameObject found = toAdd == null ? null : toAdd.SetupObject;
                if (toAdd != null && (found == null || QrMarked(found) && !toAdd.Actor.Inventory.Contains(found)) && ShortcutOn("questearly"))
                {
                    TreasureComponent chest = QrChest(toAdd);
                    List<IGameObject> inside = chest == null ? null : (List<IGameObject>)sQrList.GetValue(chest);
                    if (inside != null && !inside.Contains(found)) foreach (IGameObject o in inside)
                    {
                        if (!QrMarked(o) || ((GameObject)o).OpportunitySetupObjectComponent.Opportunity != toAdd.Guid || QrOwner(o) != null) continue;
                        toAdd.SetupObject = (GameObject)o;
                        if (toAdd.TargetObject == null || toAdd.TargetObject == found) toAdd.TargetObject = toAdd.SetupObject;
                        break;
                    }
                }
                TimeOrig(toAdd);
            }

            private void TimeOrig(Opportunity toAdd) { } // receives OpportunityManager.SetupTimeout
        }

        public class QrCleanHook
        {
            public void CleanHook(bool bSuccess)
            {
                Opportunity op = (Opportunity)(object)this;
                Sim s = op.Actor;
                if (!bSuccess && s != null && s.SimDescription != null && s.SimDescription.NeedsOpportunityImport && GameStates.IsEarlyDepartureSim(s.SimDescription.SimDescriptionId) && ShortcutOn("questearly"))
                {
                    // the quest comes back at the end of the trip and looks for its relic then
                    OpportunityHistory.OpportunityExportInfo stored = s.SimDescription.OpportunityHistory.GetCurrentOpportunities()[(int)op.OpportunityCategory];
                    if (stored != null && op.TimeoutTime.Ticks == 0) stored.ExpirationTime = new DateAndTime(long.MaxValue);  // no deadline; EA reads 0 as one long past and fails the quest
                    GameObject relic = op.SetupObject;
                    string spawner = op.SharedData.mSetupObjectTreasureSpawner;  // shared by all copies of the quest
                    op.SetupObject = null;
                    op.SharedData.mSetupObjectTreasureSpawner = null;
                    try { CleanOrig(bSuccess); }
                    finally { op.SetupObject = relic; op.SharedData.mSetupObjectTreasureSpawner = spawner; }
                    return;
                }
                TreasureComponent chest = ShortcutOn("questchest") ? QrChest(op) : null;
                List<IGameObject> inside = chest == null ? null : (List<IGameObject>)sQrList.GetValue(chest), keep = null;
                if (inside != null) foreach (IGameObject o in inside)
                {
                    if (o == op.SetupObject || !QrMarked(o)) continue;
                    if (keep == null) keep = new List<IGameObject>();
                    keep.Add(o);
                }
                CleanOrig(bSuccess);
                if (keep != null) sQrList.SetValue(chest, keep);
            }

            public void CleanOrig(bool bSuccess) { } // receives Opportunity.Cleanup
        }

        public class QrOpenHook
        {
            // With the opener's own relic inside, the others' relics stay. Without one EA's way stays: the opener takes all and can hand them over.
            private List<IGameObject> OpenHook(Sim actor, bool playCollectionBehavior, bool bAddToSimInventory)
            {
                TreasureComponent chest = (TreasureComponent)(object)this;
                List<IGameObject> inside = (List<IGameObject>)sQrList.GetValue(chest), stay = null;
                if (actor != null && inside != null && inside.Count > 1 && ShortcutOn("questchest") && inside.Exists(delegate(IGameObject o) { return QrOwner(o) == actor; }))
                {
                    List<IGameObject> give = new List<IGameObject>();
                    stay = new List<IGameObject>();
                    foreach (IGameObject o in inside) (QrMarked(o) && QrOwner(o) != actor ? stay : give).Add(o);
                    sQrList.SetValue(chest, give);
                }
                List<IGameObject> got = OpenOrig(actor, playCollectionBehavior, bAddToSimInventory);
                if (stay != null && stay.Count > 0) sQrList.SetValue(chest, stay);
                return got;
            }

            private List<IGameObject> OpenOrig(Sim actor, bool playCollectionBehavior, bool bAddToSimInventory) { return null; } // receives TreasureComponent.GetAdventureTreasureInternal
        }
    }
}

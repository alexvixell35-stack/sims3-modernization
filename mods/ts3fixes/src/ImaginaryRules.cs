using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Imaginary friends: growing up, lost owners, food and the doll's nightly walk (docs/7303). Four switches, ON by default except
    // imfrorphan. No tuning value changes. [verified, decompiled] each.
    //   imfrmissedage    [62060-62062] the doll comes alive only in the owner's birthday event, and it listens only while the household is
    //     played. A toddler who grows up in between never gets the friend. The missed step is made up when the household is played again.
    //   imfrorphan       [62063-62065] when the owner dies, is deleted or gives the doll away, the doll forgets the friend, and his description
    //     stays in the save for good. It is removed once nobody owns it. A doll whose owner went while not played is freed too.
    //     OFF by default: it deletes a saved Sim, and a dead owner who is brought back later would have lost his friend.
    //   imfrrareplants   [62066-62068] an imaginary friend, also one who has become real, eats life fruit, death flowers and flame fruit by
    //     himself. EA keeps these for starving Sims. The same rule now holds for him.
    //   imfrwarproom     [62069-62071] at night the doll moves to the owner's room. When the owner is on another lot, his room number there is
    //     looked up at home. The doll now stays.
    // 62072-62079 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kImoAge = 62060, kImoOrphan = 62063, kImoPlant = 62066, kImoWarp = 62069;
        const int kImoOwned = 1, kImoLive = 2, kImoDisabled = 4;  // ImaginaryDoll.OwnershipState
        const BindingFlags kImoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sImoOwner = ImoDoll("mOwner"), sImoState = ImoDoll("mOwnershipState"), sImoLiveId = ImoDoll("mLiveStateSimDescId"), sImoBond = ImoDoll("mRelationship"),
            sImoNeed = ImoDoll("kRelationshipThresholdToTurnLive");
        static readonly MethodInfo sImoEstablish = typeof(ImaginaryDoll).GetMethod("EstablishState", kImoAll), sImoCreate = typeof(ImaginaryDoll).GetMethod("CreateLiveStateForm", kImoAll);
        delegate void ImoVoidFn();
        delegate SimDescription ImoMakeFn();
        static bool sImoAgeOn, sImoOrphanOn;                         // on at load (one hook serves both)
        static AlarmManager sImoPlanned;                             // the world whose sweep is waiting
        static readonly List<ulong> sImoGiven = new List<ulong>();   // friends of dolls that were given away, this session

        static FieldInfo ImoDoll(string name) { return typeof(ImaginaryDoll).GetField(name, kImoAll); }

        static bool ImoAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // As ImoAct, for a change that can fail: counts only "would". ImoDone counts fixed, or errors when the changed state read back is not there.
        static bool ImoTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ImoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        // Pure: the state EA's birthday event would have set for an owned doll whose owner is no toddler any more; the same state = nothing missed.
        internal static int ImoMissed(int state, bool toddler, bool child, float bond, float need)
        {
            return state != kImoOwned || toddler ? state : child && bond >= need ? kImoLive : kImoDisabled;
        }

        // Pure: a friend nobody owns.
        internal static bool ImoOrphan(bool real, bool ownerGone, bool given, bool dollKnowsHim) { return !real && (ownerGone || given) && !dollKnowsHim; }

        static void ApplyImaginaryRules()
        {
            Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sImoGiven.Clear(); };  // dolls given away in the game played before may still have their owner in this one
            bool age = ShortcutOn("imfrmissedage"), orphan = ShortcutOn("imfrorphan");
            sImoAgeOn = age;
            sImoOrphanOn = orphan;
            if (sImoOwner == null || sImoState == null || sImoLiveId == null || sImoBond == null || sImoNeed == null || sImoEstablish == null || sImoCreate == null)
            {
                if (age || orphan) AppliedLog().Add("imfrmissedage, imfrorphan: ImaginaryDoll members not found");
            }
            else
            {
                if (age || orphan) Patch(typeof(ImaginaryDoll), "OnOwnerBecameSelectable", Type.EmptyTypes, typeof(ImoBackHook), "BackHook", "BackOrig");
                if (orphan)
                {
                    Patch(typeof(ImaginaryDoll), "ResetOwnership", Type.EmptyTypes, typeof(ImoResetHook), "ResetHook", "ResetOrig");
                    Patch(typeof(ImaginaryDoll), "OnGiven", new Type[] { typeof(Sim), typeof(Sim) }, typeof(ImoGivenHook), "GivenHook", "GivenOrig");
                }
            }
            if (ShortcutOn("imfrrareplants"))
            {
                Patch(typeof(Ingredient), "EatIngredientTest", new Type[] { typeof(Ingredient), typeof(Sim), typeof(bool) }, typeof(ImoFoodHook), "FoodHook", "FoodOrig");
                Patch(typeof(PlantableNonIngredient), "EatNonIngredientTest", new Type[] { typeof(PlantableNonIngredient), typeof(Sim), typeof(bool) }, typeof(ImoPlantHook), "PlantHook", "PlantOrig");
            }
            if (ShortcutOn("imfrwarproom"))
                Patch(typeof(ImaginaryDoll), "GetObjectToWarpTo", Type.EmptyTypes, typeof(ImoWarpHook), "WarpHook", "WarpOrig");
        }

        static int ImoStateOf(ImaginaryDoll d) { return Convert.ToInt32(sImoState.GetValue(d)); }

        // ---- imfrmissedage ----
        static void ImoMakeUp(ImaginaryDoll d)
        {
            try
            {
                SimDescription owner = (SimDescription)sImoOwner.GetValue(d);
                if (owner == null) return;
                int now = ImoStateOf(d), then = ImoMissed(now, owner.ToddlerOrBelow, owner.Child, (float)sImoBond.GetValue(d), (float)sImoNeed.GetValue(null));
                if (then == now || !ImoTry("imfrmissedage", kImoAge)) return;
                if (then == kImoLive && ((ImoMakeFn)Bind(typeof(ImoMakeFn), d, sImoCreate))() == null) { ImoDone(false, kImoAge); return; }  // EA made no friend: the doll stays as it was
                sImoState.SetValue(d, Enum.ToObject(sImoState.FieldType, then));  // EA's own code after this sets the listeners and lets him come alive
                ImoDone(ImoStateOf(d) == then, kImoAge);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kImoAge + 2]++; }
        }

        public class ImoBackHook
        {
            public void BackHook()
            {
                if (sImoAgeOn) ImoMakeUp((ImaginaryDoll)(object)this);
                BackOrig();
                if (sImoOrphanOn) ImoPlan();
            }
            public void BackOrig() { }
        }

        // ---- imfrorphan ----
        // One look in an hour: a friend who is turning back into the doll needs his description until then.
        static void ImoPlan()
        {
            try
            {
                AlarmManager m = AlarmManager.Global;
                if (m == null || sImoPlanned == m || GameStates.IsGameShuttingDown || GameStates.IsTravelling || GameUtils.IsAnyTravelBasedWorld() || Household.NpcHousehold == null) return;
                if (m.AddAlarm(1f, TimeUnit.Hours, ImoAlarm, "Imaginary friend: friends without an owner", AlarmType.NeverPersisted, Household.NpcHousehold) != AlarmHandle.kInvalidHandle) sImoPlanned = m;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kImoOrphan + 2]++; }
        }

        static void ImoAlarm()
        {
            sImoPlanned = null;
            if (ImoSweep()) ImoPlan();
        }

        // A Sim who is dying now is still there: the Reaper may give him back.
        static bool ImoGone(SimDescription owner)
        {
            return owner == null || !owner.IsValidDescription || (owner.DeathStyle != SimDescription.DeathType.None && !owner.IsPlayableGhost && owner.CreatedSim == null);
        }

        // Also called by the forced repro. True: a friend is still in the world, look again.
        public static bool ImoSweep()
        {
            bool again = false;
            try
            {
                List<ulong> known = new List<ulong>();
                foreach (ImaginaryDoll d in Sims3.Gameplay.Queries.GetObjects<ImaginaryDoll>())
                {
                    SimDescription owner = (SimDescription)sImoOwner.GetValue(d);
                    if (owner != null && ImoGone(owner) && d.GetLiveFormSim() == null && ImoTry("imfrorphan", kImoOrphan))
                    {
                        ((ImoVoidFn)Bind(typeof(ImoVoidFn), d, typeof(ImaginaryDoll).GetMethod("ResetOwnership", kImoAll)))();
                        ImoDone(sImoOwner.GetValue(d) == null, kImoOrphan);
                    }
                    known.Add((ulong)sImoLiveId.GetValue(d));
                }
                foreach (SimDescription s in new List<SimDescription>(Household.NpcHousehold.AllSimDescriptions))
                {
                    OccultImaginaryFriend o = s.OccultManager != null ? s.OccultManager.GetOccultType(OccultTypes.ImaginaryFriend) as OccultImaginaryFriend : null;
                    if (o == null || !ImoOrphan(o.IsReal, ImoGone(SimDescription.Find(o.OwnerSimDescriptionId)), sImoGiven.Contains(s.SimDescriptionId), known.Contains(s.SimDescriptionId))) continue;
                    if (s.CreatedSim != null) { again = true; continue; }
                    if (!ImoTry("imfrorphan", kImoOrphan)) continue;
                    sImoGiven.Remove(s.SimDescriptionId);
                    s.Dispose();
                    ImoDone(!s.IsValidDescription, kImoOrphan);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kImoOrphan + 2]++; }
            return again;
        }

        public class ImoResetHook
        {
            public void ResetHook()
            {
                bool had = (ulong)sImoLiveId.GetValue(this) != 0;
                ResetOrig();
                if (had) ImoPlan();
            }
            public void ResetOrig() { }
        }

        public class ImoGivenHook
        {
            public void GivenHook(Sim giver, Sim receiver)
            {
                ulong friend = (ulong)sImoLiveId.GetValue(this);
                GivenOrig(giver, receiver);
                if (friend != 0 && !sImoGiven.Contains(friend)) sImoGiven.Add(friend);
            }
            public void GivenOrig(Sim giver, Sim receiver) { }
        }

        // ---- imfrrareplants ----
        static bool ImoKeep(IGameObject food, Sim s, bool autonomous)
        {
            if (!autonomous || s == null || !s.SimDescription.IsImaginaryFriend || s.SimDescription.IsVampire || s.SimDescription.IsRobot || s.BuffManager.HasElement(BuffNames.Starving)) return false;
            PlantDefinition p = PlantHelper.GetPlantDefinition(food);
            return p != null && p.Rarity == PlantRarity.Special && ImoAct("imfrrareplants", kImoPlant);
        }

        public class ImoFoodHook
        {
            public static bool FoodHook(Ingredient ingredient, Sim sim, bool autonomous) { return FoodOrig(ingredient, sim, autonomous) && !ImoKeep(ingredient, sim, autonomous); }
            public static bool FoodOrig(Ingredient ingredient, Sim sim, bool autonomous) { return false; }
        }

        public class ImoPlantHook
        {
            public static bool PlantHook(PlantableNonIngredient plantable, Sim sim, bool autonomous) { return PlantOrig(plantable, sim, autonomous) && !ImoKeep(plantable, sim, autonomous); }
            public static bool PlantOrig(PlantableNonIngredient plantable, Sim sim, bool autonomous) { return false; }
        }

        // ---- imfrwarproom ----
        public class ImoWarpHook
        {
            public GameObject WarpHook()
            {
                ImaginaryDoll d = (ImaginaryDoll)(object)this;
                SimDescription owner = SimDescription.Find(d.GetOwnerSimDescriptionId());
                Sim s = owner != null ? owner.CreatedSim : null;
                if (s != null && s.RoomId != 0 && s.LotCurrent != d.LotCurrent && ImoAct("imfrwarproom", kImoWarp)) return null;
                return WarpOrig();
            }
            public GameObject WarpOrig() { return null; }
        }
    }
}

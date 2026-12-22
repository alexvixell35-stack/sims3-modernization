using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.Store.Objects;
using GardeningSkill = Sims3.Gameplay.Skills.Gardening;

namespace Ts3Fixes
{
    // Plants on a move or a trip, and small kitchen fixes (docs/8002). Six switches, all ON by default. No tuning value changes.
    // [verified, decompiled] each. Counters: would / fixed / errors.
    //   crystalcarry     [68070-68072] a moved crystal plant loses its charge; a moved charged flower looks neutral.
    //   plantcarry       [68073-68075] a moved mushroom skips a stage; the Master Planter's plant and wilt marks are lost.
    //   gardenskillcarry [68076-68078] a trip resets the number of bloomed plants and shows Master Planter as new again.
    //   storeovenpay     [68079-68081] a store oven refuses a dish when the fridge holds a part of it, not when it holds nothing.
    //   dishlink         [68082-68084] a dish stays tied to the appliance it was ordered from after its state changed.
    //   seedfootprint    [68085-68087] looking at the menu of a seed on the ground switches its footprint off for good.
    public static partial class Fixes
    {
        const int kPcrCrystal = 68070, kPcrPlant = 68073, kPcrSkill = 68076, kPcrOven = 68079, kPcrDish = 68082, kPcrFoot = 68085;
        const BindingFlags kPcrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const uint kPcrKeyType = 0x7E57E001u, kPcrKeyLevel = 0x7E57E002u, kPcrKeyCool = 0x7E57E003u, kPcrKeyMaster = 0x7E57E011u, kPcrKeyWilt = 0x7E57E012u, kPcrKeyShrooms = 0x7E57E013u,
            kPcrKeyBloomed = 0x7E57E021u, kPcrKeyNew = 0x7E57E022u, kPcrKeyStage = 101511560u, kPcrKeyProgress = 101511558u;  // the last two are EA's
        static readonly FieldInfo sPcrType = typeof(CrystalPlant).GetField("mCurrentChargeType", kPcrAll), sPcrLevel = typeof(CrystalPlant).GetField("mCurrentEPULevel", kPcrAll),
            sPcrCool = typeof(CrystalPlant).GetField("mChargeCooldownTime", kPcrAll), sPcrFull = typeof(CrystalPlant).GetField("kEPUFullCharge", kPcrAll), sPcrLost = typeof(CrystalPlant).GetField("kLostChargeTime", kPcrAll),
            sPcrBloomed = typeof(GardeningSkill).GetField("mNumberBloomed", kPcrAll), sPcrNew = typeof(GardeningSkill).GetField("mMasterPlanterIsNew", kPcrAll);
        static readonly MethodInfo sPcrLook = typeof(CrystalPlant).GetMethod("UpdateChargeVisuals", kPcrAll), sPcrDrain = typeof(CrystalPlant).GetMethod("StartReduceChargeAlarm", kPcrAll),
            sPcrGone = typeof(CookingProcess).GetMethod("ObjectClickedOnDestroyed", kPcrAll, null, new Type[] { typeof(GameObject) }, null);
        static readonly EventInfo sPcrDisposed = typeof(GameObject).GetEvent("ObjectDisposed");
        static readonly Type sPcrHere = typeof(PlantObject).Assembly.GetType("Sims3.Gameplay.ObjectComponents.PlantObjectHere+Definition");

        static bool PcrAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static bool PcrHas(string sw, params MemberInfo[] m)
        {
            if (Array.IndexOf(m, null) < 0) return true;
            AppliedLog().Add(sw + ": a member of EA's class was not found, not patched");
            return false;
        }

        // ---- pure rules (rows in PlantCarryChecks.cs) ----
        internal static bool PcrCharge(int type) { return Enum.IsDefined(typeof(CrystalPlant.ChargeTypes), type) && type != (int)CrystalPlant.ChargeTypes.Neutral; }
        // can the household pay the rest? int.MinValue is EA's mark for a dish with an ingredient no shop sells
        internal static bool PcrPays(int funds, int cost) { return cost != int.MinValue && funds >= cost; }

        static void ApplyPlantCarry()
        {
            Type[] save = { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, load = { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) };
            if (ShortcutOn("crystalcarry") && PcrHas("crystalcarry", sPcrType, sPcrLevel, sPcrCool, sPcrFull, sPcrLost, sPcrLook, sPcrDrain))
            {
                Patch(typeof(Plant), "ExportContent", save, typeof(PcrCrystalHook), "ExportHook", "ExportOrig");
                Patch(typeof(Plant), "ImportContent", load, typeof(PcrCrystalHook), "ImportHook", "ImportOrig");
                Patch(typeof(CrystalFlower), "ImportContent", load, typeof(PcrFlowerHook), "FlowerHook", "FlowerOrig");
            }
            if (ShortcutOn("plantcarry"))
            {
                Patch(typeof(Plant), "ExportContent", save, typeof(PcrPlantHook), "ExportHook", "ExportOrig");
                Patch(typeof(Plant), "ImportContent", load, typeof(PcrPlantHook), "ImportHook", "ImportOrig");
            }
            if (ShortcutOn("gardenskillcarry") && PcrHas("gardenskillcarry", sPcrBloomed, sPcrNew))
            {
                Patch(typeof(GardeningSkill), "ExportContent", new Type[] { typeof(IPropertyStreamWriter) }, typeof(PcrSkillHook), "ExportHook", "ExportOrig");
                Patch(typeof(GardeningSkill), "ImportContent", new Type[] { typeof(IPropertyStreamReader) }, typeof(PcrSkillHook), "ImportHook", "ImportOrig");
                Patch(typeof(GardeningSkill), "MergeTravelData", new Type[] { typeof(Skill) }, typeof(PcrSkillHook), "MergeHook", "MergeOrig");
            }
            if (ShortcutOn("storeovenpay"))
            {
                Patch(typeof(TeppanyakiGrill), "FindAllIngredients", new Type[] { typeof(Sim), typeof(Recipe) }, typeof(PcrGrillHook), "FindHook", "FindOrig");
                Patch(typeof(WoodFireOven), "FindAllIngredients", new Type[] { typeof(Sim), typeof(Recipe) }, typeof(PcrOvenHook), "FindHook", "FindOrig");
            }
            if (ShortcutOn("dishlink") && PcrHas("dishlink", sPcrGone, sPcrDisposed))
                Patch(typeof(CookingProcess), "ObjectClickedOnDestroyed", new Type[] { typeof(Event) }, typeof(PcrDishHook), "GoneHook", "GoneOrig");
            if (ShortcutOn("seedfootprint") && PcrHas("seedfootprint", sPcrHere))
                Patch(sPcrHere, "Test", new Type[] { typeof(Sim), typeof(GameObject), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PcrFootHook), "TestHook", "TestOrig");
        }

        // ---- crystalcarry ----
        public class PcrCrystalHook
        {
            public bool ExportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter w)
            {
                bool ok = ExportOrig(keys, ids, w);
                CrystalPlant c = (object)this as CrystalPlant;
                if (c == null) return ok;  // written also with the switch off at runtime: the import counts what it would do
                w.WriteInt32(kPcrKeyType, Convert.ToInt32(sPcrType.GetValue(c)));
                w.WriteFloat(kPcrKeyLevel, (float)sPcrLevel.GetValue(c));
                w.WriteFloat(kPcrKeyCool, SimClock.HoursUntil((DateAndTime)sPcrCool.GetValue(c)));  // the clock of the next world differs
                return ok;
            }
            public bool ExportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter w) { return false; }

            public bool ImportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r)
            {
                bool ok = ImportOrig(keys, ids, r);
                CrystalPlant c = (object)this as CrystalPlant;
                if (c == null) return ok;
                int type; float level, wait;
                r.ReadInt32(kPcrKeyType, out type, (int)CrystalPlant.ChargeTypes.Neutral);
                r.ReadFloat(kPcrKeyLevel, out level, 0f);
                r.ReadFloat(kPcrKeyCool, out wait, 0f);
                if (!PcrCharge(type) || !(level > 0f) || !PcrAct("crystalcarry", kPcrCrystal)) return ok;
                sPcrType.SetValue(c, (CrystalPlant.ChargeTypes)type);
                sPcrLevel.SetValue(c, Math.Min(level, Convert.ToSingle(sPcrFull.GetValue(null))));
                if (wait > 0f) sPcrCool.SetValue(c, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, wait));
                sPcrDrain.Invoke(c, new object[] { Convert.ToSingle(sPcrLost.GetValue(null)) });  // EA's alarm that lowers the charge
                sPcrLook.Invoke(c, null);
                return ok;
            }
            public bool ImportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r) { return false; }
        }
        public class PcrFlowerHook
        {
            public bool FlowerHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r)
            {
                bool ok = FlowerOrig(keys, ids, r);
                CrystalFlower f = (CrystalFlower)(object)this;
                // EA reads the field; the property also sets the colour
                if (PcrCharge((int)f.ChargeType) && PcrAct("crystalcarry", kPcrCrystal)) f.ChargeType = f.ChargeType;
                return ok;
            }
            public bool FlowerOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r) { return false; }
        }

        // ---- plantcarry ----
        public class PcrPlantHook
        {
            public bool ExportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter w)
            {
                bool ok = ExportOrig(keys, ids, w);
                Plant p = (Plant)(object)this;
                if (p.PlantDef == null) return ok;
                w.WriteBool(kPcrKeyMaster, p.PlantedByMasterPlanter);
                w.WriteBool(kPcrKeyWilt, p.HasBloomWilt);
                w.WriteInt32(kPcrKeyShrooms, p.mNumberOfShroomsPerPlant);
                return ok;
            }
            public bool ExportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter w) { return false; }

            public bool ImportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r)
            {
                bool ok = ImportOrig(keys, ids, r);
                Plant p = (Plant)(object)this;
                bool master, wilt; int shrooms, stage;
                r.ReadBool(kPcrKeyMaster, out master, false);
                r.ReadBool(kPcrKeyWilt, out wilt, false);
                r.ReadInt32(kPcrKeyShrooms, out shrooms, p.mNumberOfShroomsPerPlant);
                r.ReadInt32(kPcrKeyStage, out stage, (int)p.GrowthState);
                bool marks = master && !p.PlantedByMasterPlanter || wilt && !p.HasBloomWilt || shrooms != p.mNumberOfShroomsPerPlant;
                // EA sets the stage while the plant has no seed yet, so a mushroom is treated as a plant
                bool look = ok && Plant.IsMushroom(p.Seed) && Enum.IsDefined(typeof(PlantGrowthState), stage) && ((PlantGrowthState)stage != p.GrowthState || (PlantGrowthState)stage == PlantGrowthState.Harvest);
                if (!marks && !look || !PcrAct("plantcarry", kPcrPlant)) return ok;
                if (master) p.PlantedByMasterPlanter = true;
                if (wilt) p.HasBloomWilt = true;
                p.mNumberOfShroomsPerPlant = shrooms;
                if (look)
                {
                    float progress;
                    r.ReadFloat(kPcrKeyProgress, out progress, 0f);
                    p.SetGrowthState((PlantGrowthState)stage);
                    p.GrowthProgress = progress;  // SetGrowthState starts it again
                }
                return ok;
            }
            public bool ImportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r) { return false; }
        }

        // ---- gardenskillcarry ----
        public class PcrSkillHook
        {
            public bool ExportHook(IPropertyStreamWriter w)
            {
                bool ok = ExportOrig(w);
                w.WriteInt32(kPcrKeyBloomed, (int)sPcrBloomed.GetValue(this));
                w.WriteBool(kPcrKeyNew, (bool)sPcrNew.GetValue(this));
                return ok;
            }
            public bool ExportOrig(IPropertyStreamWriter w) { return false; }
            public bool ImportHook(IPropertyStreamReader r)
            {
                bool ok = ImportOrig(r);
                try
                {
                    int n; bool fresh;
                    r.ReadInt32(kPcrKeyBloomed, out n, 0);
                    r.ReadBool(kPcrKeyNew, out fresh, true);
                    PcrSkillSet(this, n, fresh);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPcrSkill + 2]++; }
                return ok;
            }
            public bool ImportOrig(IPropertyStreamReader r) { return false; }
            public void MergeHook(Skill other)
            {
                MergeOrig(other);
                try { if (other is GardeningSkill) PcrSkillSet(this, (int)sPcrBloomed.GetValue(other), (bool)sPcrNew.GetValue(other)); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPcrSkill + 2]++; }  // an error here must not stop the rest of this Sim's way home (#1419)
            }
            public void MergeOrig(Skill other) { }
        }
        static void PcrSkillSet(object mine, int bloomed, bool fresh)
        {
            if ((int)sPcrBloomed.GetValue(mine) == bloomed && (bool)sPcrNew.GetValue(mine) == fresh || !PcrAct("gardenskillcarry", kPcrSkill)) return;
            sPcrBloomed.SetValue(mine, bloomed);
            sPcrNew.SetValue(mine, fresh);
        }

        // ---- storeovenpay ----
        // EA's last test, which it reaches only when the fridge has none of the ingredients
        static bool PcrAfford(Sim s, Recipe r) { return PcrPays(s.FamilyFunds, r.CalculateCost(s)) && PcrAct("storeovenpay", kPcrOven); }
        public class PcrGrillHook
        {
            public bool FindHook(Sim s, Recipe r) { return FindOrig(s, r) || PcrAfford(s, r); }
            public bool FindOrig(Sim s, Recipe r) { return false; }
        }
        public class PcrOvenHook
        {
            public bool FindHook(Sim s, Recipe r) { return FindOrig(s, r) || PcrAfford(s, r); }
            public bool FindOrig(Sim s, Recipe r) { return false; }
        }

        // ---- dishlink ----
        public class PcrDishHook
        {
            public ListenerAction GoneHook(Event e)
            {
                GameObject from = ((CookingProcess)(object)this).ObjectClickedOn;
                if (from != null && PcrAct("dishlink", kPcrDish)) sPcrDisposed.RemoveEventHandler(from, Bind(sPcrDisposed.EventHandlerType, this, sPcrGone));
                return GoneOrig(e);
            }
            public ListenerAction GoneOrig(Event e) { return ListenerAction.Remove; }
        }

        // ---- seedfootprint ----
        public class PcrFootHook
        {
            public bool TestHook(Sim a, GameObject seed, bool auto, ref GreyedOutTooltipCallback tip)
            {
                bool ok = TestOrig(a, seed, auto, ref tip);
                // a passed test leaves it off; the order that plants the seed switches it off itself
                if (ok && !seed.InUse && PcrAct("seedfootprint", kPcrFoot))
                {
                    Ingredient g = seed as Ingredient;
                    PlantableNonIngredient n = seed as PlantableNonIngredient;
                    if (g != null) g.EnableFootprint(); else if (n != null) n.EnableFootprint();
                }
                return ok;
            }
            public bool TestOrig(Sim a, GameObject seed, bool auto, ref GreyedOutTooltipCallback tip) { return false; }
        }
    }
}

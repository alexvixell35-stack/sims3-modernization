using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // fvstandpick (docs/929 §1, lead of docs/926 RANDINCL). [verified, decompiled] FVShoppingRegister.AutonomousBuyItem
    // (an NPC buying at a fruit-and-vegetable stand) draws r = RandomUtil.GetInt(mObjectsForSale.Count), inclusive, and buys
    // mObjectsForSale[r - 1] only when r - 1 > 0: the first item on the stand is never bought, and a stand with one item
    // never sells to NPCs. No throw. Fix (fixing the input, as gypsyfishpick): for the duration of EA's own method an inert
    // pad entry sits at index 0, the one index EA never reads, so the real items sit at 1..count and each is bought as
    // often as the others (MissingEntryCore.FvHits). EA's remove-by-reference after a sale never touches the pad; the pad
    // is taken out in a finally. A list EA has not built yet is built first through the stand's own ItemDictionary, which
    // EA calls at that point anyway (not for a Sim of the owner's household, which EA turns away first).
    // No household variant: only NPC buyers run this method (EA returns at once for the owner's household); the owner
    // sees the stand sell its first item too. Counters [7600] calls padded, [7601] calls left unpadded with the switch
    // off (first item unreachable), [7602] errors.
    public static partial class Fixes
    {
        static readonly FieldInfo sFvList = typeof(FVShoppingRegister).GetField("mObjectsForSale", kInstAll);
        static readonly MethodInfo sFvOwner = typeof(FVShoppingRegister).GetMethod("SimIsInOwnerHousehold", kInstAll | BindingFlags.FlattenHierarchy, null, new Type[] { typeof(Sim) }, null);
        static string sFvMissing = "";

        static void ApplyFvStandPick()
        {
            sFvMissing = ((sFvList == null ? "FVShoppingRegister.mObjectsForSale " : "") + (sFvOwner == null ? "SimIsInOwnerHousehold" : "")).Trim();
            if (sFvMissing.Length > 0) { AppliedLog().Add("fvstandpick: not found: " + sFvMissing); return; }
            Patch(typeof(FVShoppingRegister), "AutonomousBuyItem", new Type[] { typeof(Sim) }, typeof(FvStandHook), "BuyHook", "BuyOrig");
        }

        public class FvStandHook
        {
            public bool BuyHook(Sim sim)
            {
                FVShoppingRegister reg = (object)this as FVShoppingRegister;
                List<FruitVeggieStand.FruitVeggieStandObjectData> list = null;
                FruitVeggieStand.FruitVeggieStandObjectData pad = null;
                try
                {
                    bool on = ShortcutOn("fvstandpick");
                    if (reg != null && sim != null)
                    {
                        list = sFvList.GetValue(reg) as List<FruitVeggieStand.FruitVeggieStandObjectData>;
                        if (on && list == null && !(bool)sFvOwner.Invoke(reg, new object[] { sim }))
                        {
                            reg.ItemDictionary(sim);  // EA builds the list here too; built now so the pad goes in before the draws
                            list = sFvList.GetValue(reg) as List<FruitVeggieStand.FruitVeggieStandObjectData>;
                        }
                        int n = list == null ? 0 : list.Count;
                        if (MissingEntryCore.FvPad(on, n))
                        {
                            pad = (FruitVeggieStand.FruitVeggieStandObjectData)Activator.CreateInstance(typeof(FruitVeggieStand.FruitVeggieStandObjectData), true);
                            pad.mQuantity = int.MaxValue;  // never sold out, never read
                            list.Insert(0, pad);
                            PatchCounters()[7600]++;
                        }
                        else if (n > 0) PatchCounters()[7601]++;
                    }
                }
                catch (Exception) { PatchCounters()[7602]++; if (pad != null && list != null) list.Remove(pad); pad = null; }
                try { return BuyOrig(sim); }
                finally
                {
                    if (pad != null)
                    {
                        try { list.Remove(pad); } catch (Exception) { PatchCounters()[7602]++; }
                    }
                }
            }
            public bool BuyOrig(Sim sim) { return false; } // receives FVShoppingRegister.AutonomousBuyItem(Sim)
        }
    }
}

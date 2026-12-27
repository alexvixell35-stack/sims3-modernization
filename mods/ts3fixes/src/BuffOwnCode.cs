using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12567, two EA bug fixes, on by default. [read in decompiled BuffManager.ParseBuffData, BuffDisgusted, BuffMyLove, SimUpdate;
    // the moodlet table in GameplayData.package has no CustomClassName for these two rows]
    // EA wrote a class of its own for both moodlets, but the table row does not name it, so the game makes a plain Buff and that
    // code never runs. Only the entry in the moodlet table in memory is exchanged; no EA method is replaced.
    // slobnotdisgusted: BuffDisgusted keeps the moodlet away from slobs and toddlers and gives neat Sims a topic about bad food.
    //   [120576-120578] would / fixed / errors
    // newlywedpining: BuffMyLove's instance knows the lover; without it SimUpdate.CheckForLover never plays the pining reaction of a
    //   couple married less than three days. [120579-120581] would / fixed / errors
    // Counted once per exchange, not per Sim. A save holds only EA's own types, and BuffInstance.OnLoadFixup takes mBuff from the table.
    public static partial class Fixes
    {
        const int kSndSlot = 120576, kNwpSlot = 120579;
        static readonly FieldInfo sBocInfo = typeof(Buff).GetField("mInfo", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly Dictionary<ulong, BuffInstance> sBocPlain = new Dictionary<ulong, BuffInstance>();  // EA's entries, to put them back

        // from ApplyTuned; again after a world load, in case the table was not read yet
        static void ApplyBuffOwnCode()
        {
            if (sBocInfo == null) { AppliedLog().Add("slobnotdisgusted, newlywedpining: Buff.mInfo not found, not changed"); return; }
            BocSwapAll();
            World.OnWorldLoadFinishedEventHandler -= BocLoaded;
            World.OnWorldLoadFinishedEventHandler += BocLoaded;
        }

        static void BocLoaded(object sender, EventArgs e) { BocSwapAll(); }

        static void BocSwapAll()
        {
            BocSwap("slobnotdisgusted", BuffNames.Disgusted, kSndSlot);
            BocSwap("newlywedpining", BuffNames.MyLove, kNwpSlot);
        }

        static void BocSwap(string sw, BuffNames name, int slot)
        {
            try
            {
                ulong id = (ulong)name;
                Dictionary<ulong, BuffInstance> table = BuffManager.BuffDictionary;
                BuffInstance now;
                if (table == null || !table.TryGetValue(id, out now) || now == null || now.mBuff == null) return;
                if (!ShortcutOn(sw))
                {
                    BocBack(id);
                    if (table[id].mBuff.GetType() == typeof(Buff)) PatchCounters()[slot]++;
                    return;
                }
                if (now.mBuff.GetType() != typeof(Buff)) return;  // exchanged already, or a table that names the class
                Buff.BuffData data = (Buff.BuffData)sBocInfo.GetValue(now.mBuff);
                Buff own = name == BuffNames.Disgusted ? (Buff)new BuffDisgusted(data) : new BuffMyLove(data);
                BuffInstance entry = own.CreateBuffInstance();
                sBocPlain[id] = now;
                table[id] = entry;
                PatchCounters()[slot + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[slot + 2]++; }
        }

        static void BocBack(ulong id)
        {
            BuffInstance plain;
            if (!sBocPlain.TryGetValue(id, out plain)) return;
            BuffManager.BuffDictionary[id] = plain;
            sBocPlain.Remove(id);
        }
    }
}

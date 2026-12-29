using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // Three alarms that never end (docs/12607), each with its own switch, all on. [verified, decompiled]
    //   windowspread: a burning window forgets its own spreading alarm the first time it rings, so a window put out goes on setting others on fire.
    //   enchantend: the alarm of a house enchanted by a genie is filed in the global list and removed from the list of the lot.
    //   arrestretry: the police officer is to try an arrest again three times, but every try starts to count anew.
    // Counters, each would / done / errors: windowspread [120924], enchantend [120927], arrestretry [120930].
    public static partial class Fixes
    {
        const int kTaWindow = 120924, kTaHouse = 120927, kTaPolice = 120930;

        static readonly BindingFlags kTaOwn = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
        static readonly FieldInfo sTaSpread = typeof(Windows).GetField("mSpreadAlarm", kTaOwn), sTaState = typeof(Windows).GetField("mFireState", kTaOwn);
        static readonly FieldInfo sTaEnchant = typeof(Lot).GetField("mEnchantmentAlarmHandle", kTaOwn);
        static readonly FieldInfo sTaTries = typeof(PoliceSituation.ArrestBurglar).GetField("mNumTries", kTaOwn);

        static void ApplyThreeAlarms()
        {
            if (sTaSpread != null && sTaState != null) Patch(typeof(Windows), "SpreadWindowFire", Type.EmptyTypes, typeof(TaWindowHook), "SpreadHook", "SpreadOrig");
            if (sTaEnchant != null) Patch(typeof(Lot), "CheckToEndEnchantment", Type.EmptyTypes, typeof(TaHouseHook), "EndHook", "EndOrig");
            if (sTaTries != null) Patch(typeof(PoliceSituation.ArrestBurglar), "DoArrest", Type.EmptyTypes, typeof(TaPoliceHook), "ArrestHook", "ArrestOrig");
        }

        // a window that burns no more spreads nothing (its alarm may stem from a save made without the fix)
        static bool TaPutOut(object window)
        {
            if ((Windows.FireStates)sTaState.GetValue(window) == Windows.FireStates.OnFire) return false;
            PatchCounters()[kTaWindow]++;
            if (!ShortcutOn("windowspread")) return false;
            PatchCounters()[kTaWindow + 1]++;
            return true;
        }

        // EA drops the handle of an alarm that goes on ringing: given back, so that putting out the fire ends it
        static void TaKeep(object window, AlarmHandle own)
        {
            if (own == AlarmHandle.kInvalidHandle || (AlarmHandle)sTaSpread.GetValue(window) != AlarmHandle.kInvalidHandle) return;
            PatchCounters()[kTaWindow]++;
            if (!ShortcutOn("windowspread")) return;
            sTaSpread.SetValue(window, own);
            PatchCounters()[kTaWindow + 1]++;
        }

        public class TaWindowHook
        {
            public void SpreadHook()
            {
                AlarmHandle own = AlarmHandle.kInvalidHandle;
                try
                {
                    if (TaPutOut(this)) return;
                    own = (AlarmHandle)sTaSpread.GetValue(this);
                }
                catch (Exception) { PatchCounters()[kTaWindow + 2]++; }
                SpreadOrig();
                try { TaKeep(this, own); }
                catch (Exception) { PatchCounters()[kTaWindow + 2]++; }
            }

            public void SpreadOrig() { } // receives Windows.SpreadWindowFire
        }

        public class TaHouseHook
        {
            public void EndHook()
            {
                AlarmHandle own = AlarmHandle.kInvalidHandle;
                try { own = (AlarmHandle)sTaEnchant.GetValue(this); }
                catch (Exception) { PatchCounters()[kTaHouse + 2]++; }
                EndOrig();
                try
                {
                    if (own == AlarmHandle.kInvalidHandle || (AlarmHandle)sTaEnchant.GetValue(this) != AlarmHandle.kInvalidHandle) return;
                    PatchCounters()[kTaHouse]++;
                    if (!ShortcutOn("enchantend")) return;
                    AlarmManager.Global.RemoveAlarm(own); // where Lot.Enchant filed it
                    PatchCounters()[kTaHouse + 1]++;
                }
                catch (Exception) { PatchCounters()[kTaHouse + 2]++; }
            }

            public void EndOrig() { } // receives Lot.CheckToEndEnchantment
        }

        static void TaCarry(PoliceSituation police, int tries)
        {
            PoliceSituation.ArrestBurglar next = police == null ? null : police.Child as PoliceSituation.ArrestBurglar;
            if (next == null || tries <= 0) return;
            PatchCounters()[kTaPolice]++;
            if (!ShortcutOn("arrestretry")) return;
            sTaTries.SetValue(next, tries);
            PatchCounters()[kTaPolice + 1]++;
        }

        public class TaPoliceHook
        {
            public void ArrestHook()
            {
                PoliceSituation police = null; int tries = 0;
                try { PoliceSituation.ArrestBurglar me = (PoliceSituation.ArrestBurglar)(object)this; police = me.Parent; tries = (int)sTaTries.GetValue(me); }
                catch (Exception) { PatchCounters()[kTaPolice + 2]++; }
                ArrestOrig();
                try { TaCarry(police, tries); }
                catch (Exception) { PatchCounters()[kTaPolice + 2]++; }
            }

            public void ArrestOrig() { } // receives PoliceSituation.ArrestBurglar.DoArrest
        }
    }
}

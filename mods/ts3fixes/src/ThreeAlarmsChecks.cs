using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // Harness checks of ThreeAlarms.cs (docs/12607). Real: EA's fire, enchantment and arrest functions and its alarms. Given: which windows burn, the hour the enchantment began, that the arrest fails.
    public static partial class Fixes
    {
        delegate void TaVoid();
        delegate void TaFail(Sim s, float x);

        public static object WindowSpreadCheck(string what) { return TaCheck("windowspread", kTaWindow, what); }
        public static object EnchantEndCheck(string what) { return TaCheck("enchantend", kTaHouse, what); }
        public static object ArrestRetryCheck(string what) { return TaCheck("arrestretry", kTaPolice, what); }

        static object TaCheck(string sw, int slot, string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                Sim a = PlumbBob.SelectedActor;
                if (what == "result") line += "would " + slot + "=" + (c[slot] > 0 ? 1 : 0) + ", done " + (slot + 1) + "=" + (c[slot + 1] > 0 ? 1 : 0) + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (a == null) line += "no Sim; verdict: UNKNOWN";
                else line += sw == "windowspread" ? TaWindowForce(on) : sw == "enchantend" ? TaHouseForce(a.LotHome, on) : TaPoliceForce(a, on);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        static string TaVerdict(bool good, bool broken, bool on) { return "; verdict: " + (good && on ? "FIXED" : broken && !on ? "BROKEN" : "WRONG"); }

        static int TaCount(Windows[] all, Windows.FireStates state) { int n = 0; foreach (Windows w in all) if ((Windows.FireStates)sTaState.GetValue(w) == state) n++; return n; }

        // two windows burn; one is put out after its alarm rang once, then its alarm rings again
        static string TaWindowForce(bool on)
        {
            Lot lot = null; Windows a = null, b = null; Windows[] all = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || l.AlarmManager == AlarmManager.Global || l.FireManager == null) continue;
                List<Windows> free = new List<Windows>();
                all = l.GetObjects<Windows>();
                foreach (Windows w in all) if (w.TestCanBeSetOnFire()) free.Add(w);
                if (free.Count < 4) continue;
                lot = l; a = free[0]; b = free[free.Count - 1]; // EA lights the first free one
                break;
            }
            if (lot == null) return "no house with four windows to the garden; verdict: UNKNOWN";
            MethodInfo ring = typeof(Windows).GetMethod("SpreadWindowFire", kTaOwn);
            AlarmHandle own = AlarmHandle.kInvalidHandle;
            try
            {
                a.StartOnFire(Windows.FireStates.OnFire, true);
                a.StartSpreadableAlarm();
                own = (AlarmHandle)sTaSpread.GetValue(a);
                bool set = lot.AlarmManager.GetTimeLeft(own, TimeUnit.Minutes) > 0f;
                ((TaVoid)Bind(typeof(TaVoid), a, ring))();
                int burning = TaCount(all, Windows.FireStates.Smoking);
                a.ExtinguishFire();
                bool rings = lot.AlarmManager.GetTimeLeft(own, TimeUnit.Minutes) > 0f;
                b.StartOnFire(Windows.FireStates.OnFire, true);
                int before = TaCount(all, Windows.FireStates.Smoking);
                ((TaVoid)Bind(typeof(TaVoid), a, ring))();
                int lit = TaCount(all, Windows.FireStates.Smoking) - before;
                return "alarm set " + set + ", a burning window lit " + burning + "; put out: alarm goes on " + rings + ", it lit " + lit + TaVerdict(set && burning == 1 && !rings && lit == 0, set && burning == 1 && rings && lit == 1, on);
            }
            finally
            {
                a.RemoveAlarm(own);
                foreach (Windows w in all)
                    if ((Windows.FireStates)sTaState.GetValue(w) != Windows.FireStates.None) { w.ExtinguishFire(); w.Charred = false; sTaState.SetValue(w, Windows.FireStates.None); }
            }
        }

        static string TaHouseForce(Lot lot, bool on)
        {
            if (lot == null || lot.AlarmManager == AlarmManager.Global) return "no home; verdict: UNKNOWN";
            FieldInfo began = typeof(Lot).GetField("mEnchantmentStartTime", kTaOwn), magic = typeof(Lot).GetField("mIsEnchanted", kTaOwn);
            if (began == null || magic == null) return "no field; verdict: UNKNOWN";
            lot.Enchant();
            AlarmHandle own = (AlarmHandle)sTaEnchant.GetValue(lot);
            lot.CheckToEndEnchantment();
            bool early = (bool)magic.GetValue(lot) && AlarmManager.Global.GetTimeLeft(own, TimeUnit.Minutes) > 0f;
            began.SetValue(lot, SimClock.CurrentTicks - SimClock.ConvertToTicks(3f, TimeUnit.Days));
            lot.CheckToEndEnchantment();
            bool still = (bool)magic.GetValue(lot), rings = AlarmManager.Global.GetTimeLeft(own, TimeUnit.Minutes) > 0f;
            AlarmManager.Global.RemoveAlarm(own);
            return "enchanted at first, with alarm " + early + "; days later: enchanted " + still + ", alarm goes on " + rings + TaVerdict(early && !still && !rings, early && !still && rings, on);
        }

        static string TaPoliceForce(Sim officer, bool on)
        {
            FieldInfo worker = typeof(ServiceSituation).GetField("Worker", kTaOwn);
            MethodInfo fail = typeof(PoliceSituation.ArrestBurglar).GetMethod("OnArrestFailed", kTaOwn), again = typeof(PoliceSituation.ArrestBurglar).GetMethod("DoArrest", kTaOwn);
            if (worker == null || fail == null || again == null) return "no member; verdict: UNKNOWN";
            PoliceSituation police = new PoliceSituation();
            string seen = "";
            try
            {
                worker.SetValue(police, officer);
                police.SetState(new PoliceSituation.ArrestBurglar(police));
                for (int i = 0; i < 3; i++)
                {
                    PoliceSituation.ArrestBurglar now = police.Child as PoliceSituation.ArrestBurglar;
                    if (now == null) return "gave up after " + i + "; verdict: UNKNOWN";
                    ((TaFail)Bind(typeof(TaFail), now, fail))(null, 0f);
                    seen += (i > 0 ? ", " : "") + sTaTries.GetValue(now);
                    ((TaVoid)Bind(typeof(TaVoid), now, again))();
                }
            }
            finally
            {
                if (police.Child != null) police.Child.Dispose();
                police.Dispose();
            }
            return "failed tries counted " + seen + " (after three EA gives up)" + TaVerdict(seen == "1, 2, 3", seen == "1, 1, 1", on);
        }
    }
}

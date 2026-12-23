using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Passport;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // passportoccult (tuning kPassportOccult, docs/2096), default on. [verified, decompiled]
    //
    // Passport.RemoveCommon (a sent Sim comes home, or the last Sim died) calls
    // OccultManager.AddOccultType(GetSimOccultInfo().OccultType, addOutfit, false, fromRestore: true) on the Sim, which is
    // instantiated (CreatedSim or InstantiateOffScreen), so its occult already ran SetupInstantiatedSim. The send never
    // removes the occult. AddOccultType's VerifyOccultList drops the old instance from the list without OnRemoval, and the
    // new instance's OnAddition sets up its alarms, listeners and effects again: the old ones leak and act twice (vampire
    // day/night alarms, the werewolf / fairy kMoonRise listener and alarms, the robot's listener, the IF broadcaster).
    // Only vampire, genie, mermaid and unicorn have MergeOccultData, and the vampire's skips mSimsDrunkFrom / mSimsTurned;
    // werewolf mConvertedSims, the fairy's trick / trap / gift / bloom counts, the PlantSim's saved skin and hair and the
    // robot's state are lost. Fix: inside RemoveCommon, that one re-add of a type whose instance is still in the list is
    // skipped, so the Sim keeps its instance, handlers and state. The passport AddOccult reward (not fromRestore) and
    // RestoreOccults of an empty list run unchanged.
    //
    // The hooks: Passport.RemoveCommon (private static) marks the return; OccultManager.AddOccultType, 4-argument overload
    // (DoorGen.cs swaps the 5-argument one, which this overload calls), reads the mark.
    // Counters 10020-10024 (fixes-10020): [10020] re-adds skipped (on), [10021] would (off), [10022] errors,
    // [10023] returns seen, [10024] re-adds in a return whose occult is not in the list (EA runs; both arms).
    public static partial class Fixes
    {
        const int kPoSkip = 10020, kPoWould = 10021, kPoErr = 10022, kPoReturns = 10023, kPoNotHeld = 10024;
        static FieldInfo sPoList;
        static int sPoInReturn;
        static string sPoWhy = "";

        static void ApplyPassportOccult()
        {
            sPoList = typeof(OccultManager).GetField("mOccultList", kInstAll);
            if (sPoList == null) { sPoWhy = "OccultManager.mOccultList not found"; AppliedLog().Add("passportoccult: " + sPoWhy + ", not patched"); return; }
            Patch(typeof(Passport), "RemoveCommon", new Type[] { typeof(SimDescription), typeof(Passport.RemovalReasons) }, typeof(PoReturnHook), "RcHook", "RcOrig");
            Patch(typeof(OccultManager), "AddOccultType", new Type[] { typeof(OccultTypes), typeof(bool), typeof(bool), typeof(bool) }, typeof(PoAddHook), "AddHook", "AddOrig");
        }

        public static string PassportOccultCheck(string what)
        {
            int[] c = PatchCounters();
            return "passportoccult " + what + ": hooks=" + (EpSwapCount(typeof(PoReturnHook)) + EpSwapCount(typeof(PoAddHook))) + "/2 switch="
                + (ShortcutOn("passportoccult") ? 1 : 0) + " skipped=" + c[kPoSkip] + " would=" + c[kPoWould] + " errors=" + c[kPoErr]
                + " returns=" + c[kPoReturns] + " notheld=" + c[kPoNotHeld]
                + (sPoWhy.Length > 0 ? " note=" + sPoWhy : "");
        }

        // true: skip EA's AddOccultType (the instance stays)
        static bool PoSkipReAdd(object mgr, OccultTypes type, bool fromRestore)
        {
            if (sPoInReturn <= 0 || !fromRestore) return false;
            int[] c = PatchCounters();
            try
            {
                bool inList = false;
                List<OccultBaseClass> list = sPoList.GetValue(mgr) as List<OccultBaseClass>;
                if (list != null)
                    for (int i = 0; i < list.Count; i++)
                        if (list[i] != null && list[i].ClassOccultType == type) { inList = true; break; }
                if (!inList) c[kPoNotHeld]++;
                int act = PassportOccultCore.Decide(ShortcutOn("passportoccult"), true, fromRestore, inList);
                if (act == PassportOccultCore.kWould) { c[kPoWould]++; return false; }
                if (act != PassportOccultCore.kSkip) return false;
                c[kPoSkip]++;
                return true;
            }
            catch (Exception) { c[kPoErr]++; return false; }
        }

        public class PoReturnHook
        {
            public static void RcHook(SimDescription performer, Passport.RemovalReasons removalReason)
            {
                PatchCounters()[kPoReturns]++;
                sPoInReturn++;
                try { RcOrig(performer, removalReason); }
                finally { sPoInReturn--; }
            }
            public static void RcOrig(SimDescription performer, Passport.RemovalReasons removalReason) { } // receives Passport.RemoveCommon's original body
        }

        public class PoAddHook
        {
            public bool AddHook(OccultTypes type, bool addOutfit, bool isReward, bool fromRestore)
            {
                if (PoSkipReAdd(this, type, fromRestore)) return true;
                return AddOrig(type, addOutfit, isReward, fromRestore);
            }
            public bool AddOrig(OccultTypes type, bool addOutfit, bool isReward, bool fromRestore) { return false; } // receives OccultManager.AddOccultType's original body (4 arguments)
        }
    }
}

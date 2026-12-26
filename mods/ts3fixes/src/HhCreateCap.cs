using System;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // hhcreatecap (kHhCreateCap, default off; docs/958 §7). [verified, decompiled] Household.CreateNpcHousehold and its six
    // siblings (PreviousTraveler, Tourist, Pet, Alien, Mermaid, Servobot) guard the creation of a special household with a
    // static "creating" flag: the first caller sets it, calls Household.Create(), names the household and clears it; a caller
    // that finds the flag set sleeps `while (sXHousehold == null) Simulator.Sleep(0u);` with no cap. If Create() or the
    // Name setter throws, the flag is never cleared and the field stays null, so every later caller of that Create*Household
    // (Startup, role and tourist setup, pet adoption, aliens, mermaids, servobots) sleeps one frame at a time forever: that
    // script task (an interaction, a situation, a load step) never ends. Tourist uses sCreatingRolesHousehold.
    // Fix, the same body except two exits: the creator clears the flag when it throws (try/finally; the exception still
    // propagates as in EA), and a waiter whose creator is gone (flag still set, field still null after kHhCreateCapYields
    // yields) clears the stale flag and creates the household itself. A creator that finishes ends the wait as in EA; the
    // normal path (field set, or no one creating) runs EA's statements unchanged. Not household-specific: applies to all.
    // Saved stacks: the bodies yield (Sleep), so each swap keeps a stub (the *Orig methods) and a swap-stack-audit row.
    // Counters: [5780] waits ended by the cap (stale flag cleared, household created by the waiter), [5781] creations that
    // threw (flag cleared), [5782] waits ended by a creator that finished, [5783] waiting calls run on EA's body (switch
    // off), [5784] errors. Check: HhCreateCapCheck force|run|result (forced repro: the state a throwing creator leaves).
    public static partial class Fixes
    {
        static bool sHcReady;
        static readonly string[] kHcKinds = { "Npc", "Tourist", "Pet", "Alien", "Mermaid", "Servobot", "PreviousTraveler" };
        static readonly string[] kHcNames = { "NpcHousehold", "Tourist", "PetHousehold", "AlienHousehold", "MermaidHousehold", "ServobotHousehold", "Previous travelers" };
        static FieldInfo[] sHcField, sHcFlag;

        static void ApplyHhCreateCap()
        {
            const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            sHcField = new FieldInfo[] { typeof(Household).GetField("sNpcHousehold", st), typeof(Household).GetField("sTouristHousehold", st), typeof(Household).GetField("sPetHousehold", st), typeof(Household).GetField("sAlienHousehold", st),
                typeof(Household).GetField("sMermaidHousehold", st), typeof(Household).GetField("sServobotHousehold", st), typeof(Household).GetField("sPreviousTravelerHousehold", st) };
            sHcFlag = new FieldInfo[] { typeof(Household).GetField("sCreatingNpcHousehold", st), typeof(Household).GetField("sCreatingRolesHousehold", st), typeof(Household).GetField("sCreatingPetHousehold", st),
                typeof(Household).GetField("sCreatingAlienHousehold", st), typeof(Household).GetField("sCreatingMermaidHousehold", st),
                typeof(Household).GetField("sCreatingServobotHousehold", st), typeof(Household).GetField("sCreatingPreviousTravelerHousehold", st) };
            for (int i = 0; i < kHcKinds.Length; i++) if (sHcField[i] == null || sHcFlag[i] == null) { sHcField = null; return; }
            // PreviousTraveler is swapped by sdiindex already (SimDescIndex.cs TravelerHook); that hook calls HcCreate.
            Patch(typeof(Household), "CreateNpcHousehold", Type.EmptyTypes, typeof(HcHook), "NpcHook", "NpcOrig");
            Patch(typeof(Household), "CreateTouristHousehold", Type.EmptyTypes, typeof(HcHook), "TouristHook", "TouristOrig");
            Patch(typeof(Household), "CreatePetHousehold", Type.EmptyTypes, typeof(HcHook), "PetHook", "PetOrig");
            Patch(typeof(Household), "CreateAlienHousehold", Type.EmptyTypes, typeof(HcHook), "AlienHook", "AlienOrig");
            Patch(typeof(Household), "CreateMermaidHousehold", Type.EmptyTypes, typeof(HcHook), "MermaidHook", "MermaidOrig");
            Patch(typeof(Household), "CreateServobotHousehold", Type.EmptyTypes, typeof(HcHook), "ServobotHook", "ServobotOrig");
            sHcReady = EpLive(typeof(HcHook), 6).Length == 0;
        }

        static bool HcOn() { return sHcField != null && ShortcutOn("hhcreatecap"); }

        // EA's Create*Household with the two exits above. i = index into kHcKinds.
        internal static void HcCreate(int i)
        {
            if (sHcField[i].GetValue(null) != null) return;
            if ((bool)sHcFlag[i].GetValue(null))
            {
                long cap = Math.Max(1, Instantiator.kHhCreateCapYields), n = 0;
                int v;  // LoopExitCore.HhWait: done, wait or take over
                while ((v = LoopExitCore.HhWait(sHcField[i].GetValue(null) != null, (bool)sHcFlag[i].GetValue(null), n, cap)) == LoopExitCore.kWait) { Simulator.Sleep(0u); n++; }
                if (v == LoopExitCore.kDone) { PatchCounters()[5782]++; return; }
                // flag still set after the cap (or cleared by a creator that threw): nobody is creating it any more
                PatchCounters()[5780]++;
            }
            sHcFlag[i].SetValue(null, true);
            bool done = false;
            try
            {
                Household h = Household.Create();
                sHcField[i].SetValue(null, h);
                h.Name = kHcNames[i];
                done = true;
            }
            finally
            {
                sHcFlag[i].SetValue(null, false);
                if (!done) PatchCounters()[5781]++;
            }
        }

        public delegate void HcOrigFn();
        static void HcRun(int i, HcOrigFn orig)
        {
            if (!HcOn()) { if (sHcFlag != null && (bool)sHcFlag[i].GetValue(null)) PatchCounters()[5783]++; orig(); return; }
            try { HcCreate(i); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5784]++; throw; }
        }

        public class HcHook
        {
            public static void NpcHook() { HcRun(0, NpcOrig); }
            public static void NpcOrig() { } // Household.CreateNpcHousehold
            public static void TouristHook() { HcRun(1, TouristOrig); }
            public static void TouristOrig() { } // Household.CreateTouristHousehold
            public static void PetHook() { HcRun(2, PetOrig); }
            public static void PetOrig() { } // Household.CreatePetHousehold
            public static void AlienHook() { HcRun(3, AlienOrig); }
            public static void AlienOrig() { } // Household.CreateAlienHousehold
            public static void MermaidHook() { HcRun(4, MermaidOrig); }
            public static void MermaidOrig() { } // Household.CreateMermaidHousehold
            public static void ServobotHook() { HcRun(5, ServobotOrig); }
            public static void ServobotOrig() { } // Household.CreateServobotHousehold
        }

        // ---- forced repro (test only; never runs unless the harness calls it)
        // force: the state a Create() that threw leaves behind for the servobot household (field null, creating flag set; a
        //   servobot household made by an earlier firing is let go first), then a task calls Household.CreateServobotHousehold
        //   through the swap and records when it returns.
        // run: after the wait, BROKEN when that call is still sleeping (EA: forever), FIXED when it returned with a household.
        //   A call still sleeping is released afterwards (flag cleared, household created) so later firings start clean.
        static volatile bool sHcTaskDone;
        static int sHcTaskYields;
        static string sHcTaskError = "";

        public static object HhCreateCapCheck(string what)
        {
            string missing = sHcReady ? "" : "Household.Create*Household hooks";
            string counters = B582Counters("hhcreatecap", 5780, new[] { "waits ended by the cap", "creations that threw", "waits ended by the creator", "waits on EA's body", "errors" }, missing);
            if (what == "result")
            {
                int[] c = PatchCounters();
                string res = "hhcreatecap result (switch " + (ShortcutOn("hhcreatecap") ? "on" : "off") + "): would 5783=" + c[5783] + ", fixed 5780=" + c[5780] + ", errors 5784=" + c[5784];
                DiagLine(res);
                return res + " | " + counters;
            }
            const int kServo = 5;
            if (what == "force")
            {
                if (sHcField == null) return "hhcreatecap: fields not found";
                sHcField[kServo].SetValue(null, null);
                sHcFlag[kServo].SetValue(null, true);
                sHcTaskDone = false; sHcTaskYields = 0; sHcTaskError = "";
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                {
                    try { Household.CreateServobotHousehold(); }
                    catch (Exception e) { sHcTaskError = e.GetType().Name; }
                    sHcTaskDone = true;
                }));
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                {
                    for (int n = 0; n < 200000 && !sHcTaskDone; n++) { sHcTaskYields++; Simulator.Sleep(0u); }
                }));
                return "hhcreatecap force: servobot household field null, creating flag set, waiter task started, switch " + (ShortcutOn("hhcreatecap") ? "on" : "off");  // not "(switch off)": repro.ts wants a verdict in such a line
            }
            if (what != "run") return "hhcreatecap <force|run|result>";
            bool on = ShortcutOn("hhcreatecap");
            bool ended = sHcTaskDone && sHcTaskError.Length == 0 && Household.ServobotHousehold != null;
            string ctl = "waiter returned=" + sHcTaskDone + " after " + sHcTaskYields + " yields, error='" + sHcTaskError + "', servobot household set=" + (Household.ServobotHousehold != null) + ", flag set=" + (sHcFlag != null && (bool)sHcFlag[kServo].GetValue(null));
            bool controls = sHcField != null;
            string line = B582Line("hhcreatecap", on, "a waiter whose creator threw returns with a household", ended && sHcReady, ctl, controls, missing, counters);
            if (!sHcTaskDone && sHcField != null)
            {
                // release the stuck EA waiter: clear the flag and create the household it waits for
                sHcFlag[kServo].SetValue(null, false);
                Household h = Household.Create(); sHcField[kServo].SetValue(null, h); h.Name = kHcNames[kServo];
            }
            return line;
        }
    }
}

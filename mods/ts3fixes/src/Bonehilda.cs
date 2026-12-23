using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Four Bonehilda fixes (docs/6801), each behind its own switch, all ON by default. No tuning value changes. Counters:
    // would / fixed / errors. [verified, decompiled] each.
    //   bonehildastayin    [57020-57022] dismissing her while she rests leaves her look-for-work alarm running, and CheckForSpawn never
    //     tests the coffin's active flag: the next mess brings her back. The alarm ends with the dismissal (or a reset), and an
    //     inactive coffin sends nobody out.
    //   bonehildadismiss   [57023-57025] "Dismiss" does nothing when the coffin is already inactive while she is out (her walk back was
    //     lost). The coffin is marked active again first, so EA's own dismissal runs in full.
    //   bonehildaorphan    [57026-57028] a Bonehilda whose coffin was sold, packed or left behind stays on the lot for good. She walks to
    //     her coffin wherever it is, and leaves the world when there is none. At load, a leftover Bonehilda that no coffin knows is
    //     removed. Her check for work, which also sends her home, ended for good with any reset of hers: it now outlives a reset.
    //   bonehildasituation [57029-57031] every outing leaves a dead BonehildaSituation in Situation.sAllSituations (saved). It ends when
    //     she is gone; at load, those whose Bonehilda is gone are ended.
    public static partial class Fixes
    {
        const int kBonStay = 57020, kBonDismiss = 57023, kBonOrphan = 57026, kBonSit = 57029;
        const BindingFlags kBonAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sBonActive = typeof(BonehildaCoffin).GetField("mBonehildaActive", kBonAll);
        static readonly FieldInfo sBonAlarm = typeof(BonehildaCoffin).GetField("mSleepingAlarm", kBonAll);
        static readonly FieldInfo sBonDesc = typeof(BonehildaCoffin).GetField("mBonehilda", kBonAll);
        static readonly FieldInfo sBonSim = typeof(BonehildaCoffin).GetField("mBonehildaSim", kBonAll);
        static readonly FieldInfo sBonRoam = typeof(BonehildaSituation).GetField("mRoamAlarm", kBonAll);
        static readonly FieldInfo sBonCheck = typeof(BonehildaSituation.Working).GetField("mAlarmHandle", kBonAll);
        static readonly MethodInfo sBonCheckRun = typeof(BonehildaSituation.Working).GetMethod("CheckForWork", kBonAll);
        static readonly Type sBonDismissType = typeof(BonehildaCoffin).GetNestedType("DismissBonehilda", kBonAll);

        // One would / fixed count; true when the switch is on.
        static bool BonOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplyBonehilda()
        {
            bool stay = ShortcutOn("bonehildastayin"), dismiss = ShortcutOn("bonehildadismiss"), orphan = ShortcutOn("bonehildaorphan"), sit = ShortcutOn("bonehildasituation");
            if (!stay && !dismiss && !orphan && !sit) return;
            if (sBonActive == null || sBonAlarm == null || sBonDesc == null || sBonSim == null || sBonRoam == null || sBonDismissType == null || sBonCheck == null || sBonCheckRun == null)
            {
                AppliedLog().Add("bonehilda: not found: a field of BonehildaCoffin or BonehildaSituation");
                return;
            }
            if (stay)
            {
                Patch(typeof(BonehildaCoffin), "SetCoffinActive", new Type[] { typeof(bool) }, typeof(BonStayHook), "ActiveHook", "ActiveOrig");
                Patch(typeof(BonehildaCoffin), "DoReset", null, typeof(BonStayHook), "ResetHook", "ResetOrig");
                Patch(typeof(BonehildaCoffin), "StartLooking", Type.EmptyTypes, typeof(BonStayHook), "LookHook", "LookOrig");
            }
            if (stay || orphan) Patch(typeof(BonehildaCoffin), "CheckForSpawn", Type.EmptyTypes, typeof(BonSpawnHook), "SpawnHook", "SpawnOrig");
            if (dismiss) Patch(sBonDismissType, "Run", Type.EmptyTypes, typeof(BonDismissHook), "RunHook", "RunOrig");
            if (orphan)
            {
                Patch(typeof(BonehildaCoffin), "FindBonehildaCoffin", new Type[] { typeof(Sim) }, typeof(BonFindHook), "FindHook", "FindOrig");
                Patch(typeof(BonehildaSituation), "LookForWork", Type.EmptyTypes, typeof(BonWorkHook), "WorkHook", "WorkOrig");
                Patch(typeof(BonehildaSituation), "ReturnToBox", Type.EmptyTypes, typeof(BonWorkHook), "BoxHook", "BoxOrig");
                Patch(typeof(BonehildaSituation.Working), "Init", new Type[] { typeof(BonehildaSituation) }, typeof(BonInitHook), "InitHook", "InitOrig");
            }
            if (sit) Patch(typeof(Situation), "NotifyParticipantDeleted", new Type[] { typeof(Sim) }, typeof(BonGoneHook), "GoneHook", "GoneOrig");
            if (orphan || sit)
            {
                World.OnWorldLoadFinishedEventHandler -= BonWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += BonWorldLoaded;
            }
        }

        // ---- bonehildastayin ----
        static bool BonHasAlarm(BonehildaCoffin c) { return (AlarmHandle)sBonAlarm.GetValue(c) != AlarmHandle.kInvalidHandle; }

        static void BonEndAlarm(BonehildaCoffin c)
        {
            c.RemoveAlarm((AlarmHandle)sBonAlarm.GetValue(c));
            sBonAlarm.SetValue(c, AlarmHandle.kInvalidHandle);
        }

        // An inactive coffin that still has a look-for-work alarm: true when the alarm was ended.
        static bool BonStopLooking(BonehildaCoffin c)
        {
            try
            {
                if (c.BonehildaActive || !BonHasAlarm(c) || !BonOn("bonehildastayin", kBonStay)) return false;
                BonEndAlarm(c);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBonStay + 2]++; return false; }
        }

        public class BonStayHook
        {
            public bool ActiveHook(bool isActive)
            {
                bool r = ActiveOrig(isActive);
                if (r && !isActive) BonStopLooking((BonehildaCoffin)(object)this);
                return r;
            }
            public bool ActiveOrig(bool isActive) { return false; } // BonehildaCoffin.SetCoffinActive

            public void ResetHook(object resetInformation)
            {
                BonehildaCoffin c = (BonehildaCoffin)(object)this;
                bool lit = c.BonehildaActive;
                ResetOrig(resetInformation);
                BonStopLooking(c);
                // EA puts the candles out when it makes the coffin inactive, but not here
                if (lit && !c.BonehildaActive && ShortcutOn("bonehildastayin"))
                    try { c.SetMaterial("candleUnLit"); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kBonStay + 2]++; }
            }
            public void ResetOrig(object resetInformation) { } // BonehildaCoffin.DoReset

            public void LookHook()
            {
                if (!BonStopLooking((BonehildaCoffin)(object)this)) LookOrig();
            }
            public void LookOrig() { } // BonehildaCoffin.StartLooking
        }

        public class BonSpawnHook
        {
            public void SpawnHook()
            {
                BonehildaCoffin c = (BonehildaCoffin)(object)this;
                if (BonStopLooking(c)) return;
                if (!c.InWorld && ShortcutOn("bonehildaorphan")) return;  // packed: nobody comes out until the coffin stands somewhere
                SpawnOrig();
            }
            public void SpawnOrig() { } // BonehildaCoffin.CheckForSpawn
        }

        // ---- bonehildadismiss ----
        public class BonDismissHook
        {
            public bool RunHook()
            {
                try
                {
                    BonehildaCoffin c = ((InteractionInstance)(object)this).Target as BonehildaCoffin;
                    if (c != null && !c.BonehildaActive && c.BonehildaSim != null && BonOn("bonehildadismiss", kBonDismiss))
                        sBonActive.SetValue(c, true);  // EA's body starts with SetCoffinActive(false), which refuses an inactive coffin
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBonDismiss + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // BonehildaCoffin.DismissBonehilda.Run
        }

        // ---- bonehildaorphan ----
        // Pure: what a Bonehilda who is out does. 0 = EA's code (her coffin stands on her lot), 1 = go to a coffin elsewhere, 2 = leave.
        internal static int BonAct(bool coffinHere, bool coffinAnywhere) { return coffinHere ? 0 : coffinAnywhere ? 1 : 2; }

        static bool BonOwns(BonehildaCoffin c, Sim s)
        {
            if (c == null || c.HasBeenDestroyed) return false;
            if (c.BonehildaSim == s) return true;
            if (c.BonehildaSim != null || s.SimDescription == null || sBonDesc.GetValue(c) != s.SimDescription) return false;
            sBonSim.SetValue(c, s);  // her coffin, which lost sight of her
            return true;
        }

        // Her coffin: on her lot first (EA's place to look), then anywhere, inventories included. Null when it is gone.
        static BonehildaCoffin BonCoffin(Sim s, Lot home, out bool here)
        {
            here = true;
            if (home != null) foreach (BonehildaCoffin c in home.GetObjects<BonehildaCoffin>()) if (c.InWorld && BonOwns(c, s)) return c;
            here = false;
            foreach (BonehildaCoffin c in Sims3.Gameplay.Queries.GetObjects<BonehildaCoffin>()) if (BonOwns(c, s)) return c;
            return null;
        }

        // Ends her outing without a coffin: the end of EA's BonehildaReturnToCoffin, then her description goes too, as
        // SimDescription.PostWorldLoadCleanUpSupernatural drops it without the pack.
        static void BonLeave(Sim s, BonehildaSituation sit)
        {
            SimDescription d = s.SimDescription;
            GroupingSituation.RemoveSimFromGroupSituation(s, GroupingSituation.LeavingReasons.CleanUp);
            if (sit != null) sit.Exit();
            s.RemoveFromWorld();
            if (d != null) d.Dispose(); else s.Destroy();  // Dispose destroys the Sim and takes her out of the service household
        }

        public class BonFindHook
        {
            public static BonehildaCoffin FindHook(Sim Actor)
            {
                BonehildaCoffin c = FindOrig(Actor);
                if (c != null || Actor == null || !ShortcutOn("bonehildaorphan")) return c;
                bool here;
                try { return BonCoffin(Actor, null, out here); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBonOrphan + 2]++; return null; }
            }
            public static BonehildaCoffin FindOrig(Sim Actor) { return null; } // BonehildaCoffin.FindBonehildaCoffin
        }

        public class BonWorkHook
        {
            // every few minutes while she is out; true = handled, EA's check is skipped
            static bool Handled(BonehildaSituation sit)
            {
                try
                {
                    Sim s = sit.Bonehilda;
                    if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || s.InteractionQueue.HasInteractionOfType(BonehildaCoffin.BonehildaReturnToCoffin.Singleton)) return false;
                    bool here;
                    BonehildaCoffin c = BonCoffin(s, s.LotCurrent, out here);
                    int act = BonAct(here && c != null, c != null);
                    if (act == 0 || !BonOn("bonehildaorphan", kBonOrphan)) return false;
                    if (act == 1) c.ReturnBonehildaToCoffin(); else BonLeave(s, sit);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBonOrphan + 2]++; return false; }
            }

            public bool WorkHook() { return !Handled((BonehildaSituation)(object)this) && WorkOrig(); }
            public bool WorkOrig() { return false; } // BonehildaSituation.LookForWork

            public void BoxHook()
            {
                // the one-shot alarm that called this is spent; a handle left behind keeps LookForWork from arming the next one
                if (ShortcutOn("bonehildaorphan")) sBonRoam.SetValue(this, AlarmHandle.kInvalidHandle);
                if (!Handled((BonehildaSituation)(object)this)) BoxOrig();
            }
            public void BoxOrig() { } // BonehildaSituation.ReturnToBox
        }

        // EA's repeating check for work is of the type DeleteOnReset. It is kept across resets, and made again where it is already lost.
        static void BonKeepCheck(BonehildaSituation.Working w, Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.SetAlarmType((AlarmHandle)sBonCheck.GetValue(w), AlarmType.AlwaysPersisted)) return;
            sBonCheck.SetValue(w, s.AddAlarmRepeating(BonehildaCoffin.kAlarmFireRate, TimeUnit.Minutes, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), w, sBonCheckRun),
                "Bonehilda Check for all clean.", AlarmType.AlwaysPersisted));
        }

        public class BonInitHook
        {
            public void InitHook(BonehildaSituation parent)
            {
                InitOrig(parent);
                if (!ShortcutOn("bonehildaorphan")) return;
                try { BonKeepCheck((BonehildaSituation.Working)(object)this, parent.Bonehilda); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBonOrphan + 2]++; }
            }
            public void InitOrig(BonehildaSituation parent) { } // BonehildaSituation.Working.Init
        }

        // ---- bonehildasituation ----
        // On EA's caller of OnParticipantDeleted: that method is empty for her, and Patch refuses empty bodies (the game inlines them, docs/293)
        public class BonGoneHook
        {
            public void GoneHook(Sim participant)
            {
                GoneOrig(participant);
                BonehildaSituation sit = (object)this as BonehildaSituation;
                if (sit == null || participant == null || sit.Bonehilda != participant) return;
                try { if (BonOn("bonehildasituation", kBonSit)) sit.Exit(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBonSit + 2]++; }
            }
            public void GoneOrig(Sim participant) { } // Situation.NotifyParticipantDeleted
        }

        // ---- saves ----
        static void BonWorldLoaded(object sender, EventArgs e)
        {
            if (ShortcutOn("bonehildasituation"))
                try
                {
                    foreach (Situation x in new List<Situation>(Situation.sAllSituations))
                    {
                        BonehildaSituation s = x as BonehildaSituation;
                        if (s == null || (s.Bonehilda != null && !s.Bonehilda.HasBeenDestroyed)) continue;
                        // EA's Exit runs the Working state's CleanUp, which needs a Sim: without one the entry is only taken off the list
                        if (s.Bonehilda != null) try { s.Exit(); } catch (Exception) { }
                        s.Dispose();
                        PatchCounters()[kBonSit + 1]++;
                    }
                }
                catch (Exception) { PatchCounters()[kBonSit + 2]++; }
            // On vacation, and with lots that are not loaded yet (cloudedborn), a missing coffin proves nothing
            if (!ShortcutOn("bonehildaorphan") || GameUtils.IsOnVacation() || ShortcutOn("cloudedborn")) return;
            try
            {
                List<SimDescription> known = new List<SimDescription>();
                foreach (BonehildaCoffin c in Sims3.Gameplay.Queries.GetObjects<BonehildaCoffin>())
                {
                    SimDescription d = sBonDesc.GetValue(c) as SimDescription;
                    if (d != null) known.Add(d);
                    if (c.BonehildaSim != null && c.BonehildaSim.SimDescription != null) known.Add(c.BonehildaSim.SimDescription);
                }
                foreach (Situation x in Situation.sAllSituations)
                {
                    BonehildaSituation s = x as BonehildaSituation;
                    BonehildaSituation.Working w = s == null ? null : s.GetLeaf() as BonehildaSituation.Working;
                    if (w != null) BonKeepCheck(w, s.Bonehilda);
                }
                if (Household.NpcHousehold == null) return;
                foreach (SimDescription d in new List<SimDescription>(Household.NpcHousehold.AllSimDescriptions))
                {
                    if (d == null || !d.IsBonehilda || known.Contains(d)) continue;
                    if (d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed)
                    {
                        BonehildaSituation sit = null;
                        foreach (Situation x in Situation.sAllSituations) if (x is BonehildaSituation && ((BonehildaSituation)x).Bonehilda == d.CreatedSim) sit = (BonehildaSituation)x;
                        BonLeave(d.CreatedSim, sit);
                    }
                    else d.Dispose();
                    PatchCounters()[kBonOrphan + 1]++;
                }
            }
            catch (Exception) { PatchCounters()[kBonOrphan + 2]++; }
        }
    }
}

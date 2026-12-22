using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // The mermaid's 48-hour alarm, the NPC mermaid household and the scale reactions (docs/7002). Three switches, all ON by default. No
    // tuning value changes. [verified, decompiled] each.
    //   mermaidrefill    [59040-59042] an NPC of the Mermaid household who stays in the world turns human like any land mermaid, and her place
    //     stays taken: the daily refill counts members, not mermaids. Dive lots then get no mermaids. For that household the alarm starts
    //     again instead, and the refill counts mermaids. Works with or without mermaidtimer (docs/2036), which keeps the alarm over a load.
    //   mermaidteenalarm [59043-59045] a mermaid's toddler and teen birthdays make a second OccultMermaid. Its own alarm is forgotten when
    //     the old handle is copied over, so nothing can stop it, and the old reaction broadcaster keeps running. One alarm, with the old
    //     time left, now belongs to the new object, and the old broadcaster ends.
    //   mermaidreact     [59046-59048] a mermaid who left the world and came back has the broadcaster of her old Sim object, so nobody reacts to
    //     her scales. It is dropped and EA makes a new one.
    // 59049-59059 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kMnaRefill = 59040, kMnaTeen = 59043, kMnaReact = 59046;
        const BindingFlags kMnaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sMnaAlarm = typeof(OccultMermaid).GetField("mDivingDeficiencyAlarm", kMnaAll);
        static readonly FieldInfo sMnaDesc = typeof(OccultMermaid).GetField("mSimDescription", kMnaAll);
        static readonly FieldInfo sMnaMembers = typeof(NPCMermaidManager).GetField("kMermaidHouseholdMembers", kMnaAll);
        static readonly MethodInfo sMnaBuff = typeof(OccultMermaid).GetMethod("AddDivingDeficiencyBuff", kMnaAll, null, Type.EmptyTypes, null);

        static bool MnaAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // Pure: the household is full by EA's count but has too few mermaids.
        internal static bool MnaRefill(int members, int mermaids, int wanted) { return members >= wanted && mermaids < wanted; }

        static bool MnaNpcMermaid(SimDescription d) { return d != null && d.Household != null && d.Household == Household.MermaidHousehold; }

        static void ApplyMermaidAlarms()
        {
            if (ShortcutOn("mermaidrefill"))
            {
                if (sMnaDesc == null || sMnaMembers == null) AppliedLog().Add("mermaidrefill: not found: OccultMermaid.mSimDescription / NPCMermaidManager.kMermaidHouseholdMembers");
                else
                {
                    Patch(typeof(OccultMermaid), "AddDivingDeficiencyBuff", Type.EmptyTypes, typeof(MnaBuffHook), "BuffHook", "BuffOrig");
                    Patch(typeof(BuffAdaptingToLand), "OnTimeout", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(Buff.OnTimeoutReasons) }, typeof(MnaLandHook), "OutHook", "OutOrig");
                    Patch(typeof(NPCMermaidManager), "RefreshMermaidHousehold", Type.EmptyTypes, typeof(MnaRefillHook), "RefillHook", "RefillOrig");
                }
            }
            if (ShortcutOn("mermaidteenalarm"))
            {
                if (sMnaAlarm == null || sMnaBuff == null) AppliedLog().Add("mermaidteenalarm: not found: OccultMermaid.mDivingDeficiencyAlarm / AddDivingDeficiencyBuff");
                else Patch(typeof(OccultMermaid), "MergeOccultData", new Type[] { typeof(OccultBaseClass) }, typeof(MnaMergeHook), "MergeHook", "MergeOrig");
            }
            if (ShortcutOn("mermaidreact"))
                Patch(typeof(OccultMermaid), "SetupInstantiatedSim", new Type[] { typeof(Sim) }, typeof(MnaReactHook), "SetupHook", "SetupOrig");
        }

        // True: this is an NPC of the Mermaid household and her 48 hours start again.
        static bool MnaRestart(SimDescription d)
        {
            try
            {
                Sim s = d != null ? d.CreatedSim : null;
                if (s == null || !MnaNpcMermaid(d) || !d.IsMermaid || !MnaAct("mermaidrefill", kMnaRefill)) return false;
                OccultMermaid.SatsifyDivingDeficiency(s);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMnaRefill + 2]++; return false; }
        }

        public class MnaBuffHook
        {
            public void BuffHook() { if (!MnaRestart(sMnaDesc.GetValue(this) as SimDescription)) BuffOrig(); }
            public void BuffOrig() { }
        }

        // The last moodlet before she turns human: saves where the countdown was already running.
        public class MnaLandHook
        {
            public void OutHook(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason)
            {
                Sim s = bm != null ? bm.Actor : null;
                if (s == null || !MnaRestart(s.SimDescription)) OutOrig(bm, bi, reason);
            }
            public void OutOrig(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason) { }
        }

        public class MnaRefillHook
        {
            public static void RefillHook()
            {
                RefillOrig();  // adds one while EA's own count says there is room
                try
                {
                    Household h = Household.MermaidHousehold;
                    if (h == null) return;
                    int[] want = (int[])sMnaMembers.GetValue(null);
                    int mermaids = 0;
                    foreach (SimDescription d in h.AllSimDescriptions) if (d.IsMermaid) mermaids++;
                    WorldName w = GameUtils.GetCurrentWorld();
                    if (!MnaRefill(h.NumMembers, mermaids, w == WorldName.IslaParadiso ? want[0] : want[1]) || !MnaAct("mermaidrefill", kMnaRefill)) return;
                    // one new mermaid a day, made as EA makes them
                    CASAgeGenderFlags gender = RandomUtil.CoinFlip() ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female;
                    SimDescription n = Genetics.MakeSim(RandomUtil.GetRandomObjectFromList(NPCMermaidManager.kMermaidHouseholdValidAges), gender, w, uint.MaxValue);
                    n.OccultManager.AddOccultType(OccultTypes.Mermaid, true, false, false);
                    n.FirstName = SimUtils.GetRandomGivenName(n.IsMale, w);
                    n.LastName = SimUtils.GetRandomFamilyName(w);
                    h.AddSilent(n);
                    n.OnHouseholdChanged(h, false);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMnaRefill + 2]++; }
            }
            public static void RefillOrig() { }
        }

        public class MnaMergeHook
        {
            public void MergeHook(OccultBaseClass oldOccult)
            {
                OccultMermaid now = (OccultMermaid)(object)this, old = oldOccult as OccultMermaid;
                AlarmHandle fresh = AlarmHandle.kInvalidHandle, had = AlarmHandle.kInvalidHandle;
                bool act = false;
                try
                {
                    if (old != null && old != now && AlarmManager.Global != null)
                    {
                        fresh = (AlarmHandle)sMnaAlarm.GetValue(now);
                        had = (AlarmHandle)sMnaAlarm.GetValue(old);
                        act = (fresh != AlarmHandle.kInvalidHandle || had != AlarmHandle.kInvalidHandle || old.ReactionBroadcaster != null) && MnaAct("mermaidteenalarm", kMnaTeen);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMnaTeen + 2]++; act = false; }
                MergeOrig(oldOccult);
                if (!act) return;
                try
                {
                    old.StopMermaidReactionBroadcaster();
                    float left = AlarmManager.Global.GetTimeLeft(had, TimeUnit.Hours);
                    if (left > 0f)
                    {
                        AlarmManager.Global.RemoveAlarm(fresh);
                        AlarmManager.Global.RemoveAlarm(had);
                        AlarmTimerCallback cb = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), now, sMnaBuff);  // bind-ok: EA's concrete private method
                        fresh = AlarmManager.Global.AddAlarm(left, TimeUnit.Hours, cb, "Diving Deficiency Buff Alarm for Mermaids", AlarmType.AlwaysPersisted, null);
                    }
                    sMnaAlarm.SetValue(old, AlarmHandle.kInvalidHandle);
                    sMnaAlarm.SetValue(now, fresh);  // the old one was over: the new object's own alarm counts
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMnaTeen + 2]++; }
            }
            public void MergeOrig(OccultBaseClass oldOccult) { }
        }

        public class MnaReactHook
        {
            public void SetupHook(Sim owningSim)
            {
                try
                {
                    OccultMermaid m = (OccultMermaid)(object)this;
                    if (m.ReactionBroadcaster != null && m.ReactionBroadcaster.BroadcastingObject != owningSim && MnaAct("mermaidreact", kMnaReact)) m.StopMermaidReactionBroadcaster();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMnaReact + 2]++; }
                SetupOrig(owningSim);
            }
            public void SetupOrig(Sim owningSim) { }
        }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // upgradestay, sprinklerdawn (docs/12699), ON by default (EA bugs). No tuning change, nothing new in a save.
    // An upgrade is one value in the object's UpgradableComponent. What it does is done only by the upgrade action itself: more channels for a TV, a higher
    // level and another look for the college brain machine, the morning alarms for a sprinkler. Every other way to get the value (a move with the furniture, a
    // copy, a lucky roll while tinkering with a TV or sprinkler, the Upgrade spell, a science experiment) leaves the rest out: the upgrade counts as done and
    // does nothing. Here the object catches up with its value, by the same steps the action takes. The fix itself never lowers a level or takes channels.
    // Only the value travels: a level 3 machine that later got the level 2 upgrade (spell, experiment) is at level 2 after a move.
    public static partial class Fixes
    {
        const int kUps = 122950;  // TVs and machines behind their upgrade (off) / brought up to it (on) / errors
        const int kUpd = 122960;  // sprinklers without their morning alarm (off) / alarms set (on) / errors
        static readonly FieldInfo sUpsNow = typeof(TV).GetField("mCurrenMaxSupportedChannelLevel", kInstAll), sUpsTop = typeof(TV).GetField("mMaxSupportedChannelLevel", kInstAll),
            sUpsLevel = typeof(BrainEnhancingMachine).GetField("mMachineLevel", kInstAll),
            sUpdOn = typeof(Sprinkler).GetField("mAutoWaterAlarm", kInstAll), sUpdOff = typeof(Sprinkler).GetField("mAutoWaterOffAlarm", kInstAll);

        static void ApplyUpgradeStay()
        {
            if (sUpsNow == null || sUpsTop == null || sUpsLevel == null || sUpdOn == null || sUpdOff == null)
            {
                AppliedLog().Add("upgradestay, sprinklerdawn: a field of TV, BrainEnhancingMachine or Sprinkler was not found, not patched");
                return;
            }
            Patch(typeof(UpgradableComponent), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(UpsHook), "ImportHook", "ImportOrig");
            Patch(typeof(UpgradableComponent), "set_CurrentUpgrade", new Type[] { typeof(Upgrade) }, typeof(UpsHook), "SetHook", "SetOrig");
            // TVs and machines in a save keep the fault; a sprinkler sets its alarms at every load by itself.
            World.OnWorldLoadFinishedEventHandler -= UpsLoaded;
            World.OnWorldLoadFinishedEventHandler += UpsLoaded;
        }

        // The level (0, 1, 2) a machine with this upgrade has after the upgrade action.
        internal static int UpsLevelOf(Upgrade u) { return u == Upgrade.BrainEnhancementLevel3 ? 2 : u == Upgrade.BrainEnhancementLevel2 ? 1 : 0; }

        static void UpsAfter(UpgradableComponent c)
        {
            GameObject o = null;
            try
            {
                o = c.Owner;
                if (o is Sprinkler) UpdCatchUp((Sprinkler)o, c);
                else UpsCatchUp(o, c);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[(o is Sprinkler ? kUpd : kUps) + 2]++; }
        }

        static void UpsCatchUp(GameObject o, UpgradableComponent c)
        {
            TV tv = o as TV;
            BrainEnhancingMachineCollege m = o as BrainEnhancingMachineCollege;
            if (c == null || (tv == null && m == null)) return;
            int want = m == null ? 0 : UpsLevelOf(c.CurrentUpgrade);
            if (tv != null ? !c.BoostedChannelsOnTV || Convert.ToInt32(sUpsNow.GetValue(tv)) >= Convert.ToInt32(sUpsTop.GetValue(tv)) : Convert.ToInt32(sUpsLevel.GetValue(m)) >= want) return;
            int[] n = PatchCounters();
            if (!ShortcutOn("upgradestay")) { n[kUps]++; return; }
            if (tv != null) sUpsNow.SetValue(tv, sUpsTop.GetValue(tv));
            else
            {
                sUpsLevel.SetValue(m, Enum.ToObject(sUpsLevel.FieldType, want));
                m.SetGeometryState("techLvl" + (want + 1));
            }
            n[kUps + 1]++;
        }

        // EA's own alarms (on at 5, off at 6). Its method leaves an alarm alone that is there already.
        static void UpdCatchUp(Sprinkler s, UpgradableComponent c)
        {
            if (!c.AutoWater || ((AlarmHandle)sUpdOn.GetValue(s) != AlarmHandle.kInvalidHandle && (AlarmHandle)sUpdOff.GetValue(s) != AlarmHandle.kInvalidHandle)) return;
            int[] n = PatchCounters();
            if (!ShortcutOn("sprinklerdawn")) { n[kUpd]++; return; }
            s.SetUpAutoSprinklerAlarms();
            n[kUpd + 1]++;
        }

        static void UpsLoaded(object sender, EventArgs e)
        {
            foreach (TV t in Sims3.Gameplay.Queries.GetObjects<TV>()) UpsHeal(t);
            foreach (BrainEnhancingMachineCollege m in Sims3.Gameplay.Queries.GetObjects<BrainEnhancingMachineCollege>()) UpsHeal(m);
        }

        static void UpsHeal(GameObject o)
        {
            if (o != null && !o.HasBeenDestroyed && o.Upgradable != null) UpsAfter(o.Upgradable);
        }

        public class UpsHook
        {
            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                UpsAfter((UpgradableComponent)(object)this);
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; } // receives UpgradableComponent.ImportContent

            public void SetHook(Upgrade value)
            {
                SetOrig(value);
                UpsAfter((UpgradableComponent)(object)this);
            }
            public void SetOrig(Upgrade value) { } // receives UpgradableComponent.CurrentUpgrade's setter
        }
    }
}

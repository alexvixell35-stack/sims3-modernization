using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Three fixes for the vampire's skill gain modifiers (docs/6600), each behind its own switch, all ON by default (EA bug fixes,
    // EA intent). No tuning value changes, every Sim (docs/1024). [verified, decompiled] each.
    //
    // SkillManager.mSkillModifiers is one saved sum per skill with no record of who added what, so a share that is added and not
    // taken back (or taken back twice) stays for good. A sum of -1 or lower means no skill gain at all.
    //
    // vampsleepyskill (kVampSleepySkill): BuffSleepy adds the Slow share (-3 in five categories) only for a vampire that is young
    //   adult or older, but takes it back from any vampire: a cured vampire keeps -3, a Sim turned while Sleepy and every vampire
    //   child or teen gets +3. Fix: only a moodlet that added it takes it back; EA's own Slow name on the instance (saved) is the mark.
    //   Counters [55000] would, [55001] fixed, [55002] errors.
    // vampnightskill (kVampNightSkill): the night share (+1) is tracked by OccultVampire.mAppliedNightBenefits, but
    //   SkillManager.ExportContent guesses it from a moodlet or the hour and takes it from the live Sim for good. A Sim made again in
    //   the same night gets it twice, and a trip replaces the home table under a set flag. Fix: the share in the table always equals
    //   the flag, and an export writes from a copy. Counters [55003] would, [55004] fixed, [55005] errors.
    // vampnightlate (kVampNightLate): SunsetCallback gives no night benefits while Too Much Sun is on, and nothing looks again when
    //   it ends that night. Fix: EA's SunsetCallback runs then. Counters [55006] would, [55007] fixed, [55008] errors. 55009-55019 spare.
    public static partial class Fixes
    {
        const int kVssWould = 55000, kVssFixed = 55001, kVssErrors = 55002;
        const int kVnsWould = 55003, kVnsFixed = 55004, kVnsErrors = 55005;
        const int kVnlWould = 55006, kVnlFixed = 55007, kVnlErrors = 55008;
        static readonly FieldInfo sVnsTable = typeof(SkillManager).GetField("mSkillModifiers", kInstAll);
        static readonly FieldInfo sVnsFlag = typeof(OccultVampire).GetField("mAppliedNightBenefits", kInstAll);
        static readonly MethodInfo sVnlSunset = typeof(OccultVampire).GetMethod("SunsetCallback", kInstAll, null, Type.EmptyTypes, null);

        static void ApplyVampSkill()
        {
            Type[] bmbi = new Type[] { typeof(BuffManager), typeof(BuffInstance) };
            if (ShortcutOn("vampsleepyskill"))
                Patch(typeof(BuffSleepy), "OnRemoval", bmbi, typeof(VssHook), "RemHook", "RemOrig");
            if (ShortcutOn("vampnightskill"))
            {
                if (sVnsTable == null || sVnsFlag == null) AppliedLog().Add("vampnightskill: not found: SkillManager.mSkillModifiers or OccultVampire.mAppliedNightBenefits");
                else
                {
                    Patch(typeof(SkillManager), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(VnsTableHook), "ExportHook", "ExportOrig");
                    Patch(typeof(SkillManager), "MergeTravelData", new Type[] { typeof(SkillManager) }, typeof(VnsTableHook), "MergeHook", "MergeOrig");
                    Patch(typeof(OccultVampire), "SetupInstantiatedSim", new Type[] { typeof(Sim) }, typeof(VnsOccultHook), "SetupHook", "SetupOrig");
                }
            }
            if (ShortcutOn("vampnightlate"))
            {
                if (sVnlSunset == null) AppliedLog().Add("vampnightlate: not found: OccultVampire.SunsetCallback");
                else Patch(typeof(BuffTooMuchSun), "OnRemoval", bmbi, typeof(VnlHook), "RemHook", "RemOrig");
            }
        }

        // Pure (also used by the check): the Slow share still to take back after EA's own removal, in shares of the moodlet:
        // 0 = EA is right, 1 = take it back (EA would not), -1 = EA would take back a share that was never added.
        internal static int VssOwed(bool added, bool vampireNow) { return added == vampireNow ? 0 : added ? 1 : -1; }

        // Is it night by the world's fixed hours? The alarms that give and take the night share ring at these, so nothing else may decide about
        // it: another fix may let SimClock.IsNightTime follow the sky of the season.
        static bool VsnNight() { return SimClock.IsTimeBetweenTimes(SimClock.HoursPassedOfDay, World.GetSunsetTime(), World.GetSunriseTime()); }

        static bool VssIsSlow(BuffInstance bi) { return bi != null && bi.mBuffName == BuffSleepy.kSlowBuffName; }

        static void VssTakeSlow(SkillManager m)
        {
            m.SubtractFromCategoryGainModifier(SkillCategory.Artistic, BuffSleepy.kSkillGainModifierArtistic - 1f);
            m.SubtractFromCategoryGainModifier(SkillCategory.Creative, BuffSleepy.kSkillGainModifierCreative - 1f);
            m.SubtractFromCategoryGainModifier(SkillCategory.Mental, BuffSleepy.kSkillGainModifierMental - 1f);
            m.SubtractFromCategoryGainModifier(SkillCategory.Musical, BuffSleepy.kSkillGainModifierMusical - 1f);
            m.SubtractFromCategoryGainModifier(SkillCategory.Physical, BuffSleepy.kSkillGainModifierPhysical - 1f);
        }

        static void VnsAddNight(SkillManager m)  // what SunsetCallback adds
        {
            m.AddToCategoryGainModifier(SkillCategory.Artistic, OccultVampire.kSkillGainModifierArtistic - 1f);
            m.AddToCategoryGainModifier(SkillCategory.Creative, OccultVampire.kSkillGainModifierCreative - 1f);
            m.AddToCategoryGainModifier(SkillCategory.Mental, OccultVampire.kSkillGainModifierMental - 1f);
            m.AddToCategoryGainModifier(SkillCategory.Musical, OccultVampire.kSkillGainModifierMusical - 1f);
            m.AddToCategoryGainModifier(SkillCategory.Physical, OccultVampire.kSkillGainModifierPhysical - 1f);
        }

        static OccultVampire VnsOccult(SimDescription d)
        {
            return d != null && d.OccultManager != null ? d.OccultManager.GetOccultType(OccultTypes.Vampire) as OccultVampire : null;
        }

        // Derives from Buff so base.OnRemoval is EA's Buff.OnRemoval; at run time `this` is the BuffSleepy.
        public abstract class VssHook : Buff
        {
            protected VssHook() : base(null) { }
            public void RemHook(BuffManager bm, BuffInstance bi)
            {
                int[] c = PatchCounters();
                int owed = 0;
                try
                {
                    owed = VssOwed(VssIsSlow(bi), bm.Actor.SimDescription.IsVampire);
                    if (owed != 0 && !ShortcutOn("vampsleepyskill")) { c[kVssWould]++; owed = 0; }
                    if (owed == 1) VssTakeSlow(bm.Actor.SkillManager);
                    if (owed != 0) c[kVssFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVssErrors]++; }
                if (owed == -1) base.OnRemoval(bm, bi);
                else RemOrig(bm, bi);  // for a Sim that is no vampire now this is base.OnRemoval only
            }
            public void RemOrig(BuffManager bm, BuffInstance bi) { }
        }

        public class VnsTableHook
        {
            // EA takes a guessed share from the live table before it writes. On: EA gets a copy that holds exactly what the Sim has
            // without its own passing shares (night, Slow), corrected for EA's guess; the live table is put back untouched.
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                int[] c = PatchCounters();
                SkillManager m = (SkillManager)(object)this;
                object live = null;
                bool swapped = false;
                try
                {
                    SimDescription d = m.ActorDescription;
                    Sim s = d != null ? d.CreatedSim : null;
                    bool guess = s == null ? d != null && d.IsVampire && VsnNight() : s.BuffManager.HasElement(BuffNames.VampiricVigor);
                    OccultVampire o = VnsOccult(d);
                    bool night = o != null && o.AppliedNightBenefits;
                    bool slow = s != null && VssIsSlow(s.BuffManager.GetElement(BuffNames.Sleepy));
                    if (guess || night || slow)
                    {
                        if (!ShortcutOn("vampnightskill")) c[kVnsWould]++;
                        else
                        {
                            live = sVnsTable.GetValue(m);
                            Dictionary<SkillNames, float> t = live as Dictionary<SkillNames, float>;
                            sVnsTable.SetValue(m, t != null ? new Dictionary<SkillNames, float>(t) : null);
                            swapped = true;
                            if (guess && !night) VnsAddNight(m);
                            if (night && !guess) OccultVampire.RemoveVampireSkillModifiers(m);
                            if (slow) VssTakeSlow(m);
                            c[kVnsFixed]++;
                        }
                    }
                }
                catch (ResetException) { if (swapped) sVnsTable.SetValue(m, live); throw; }
                catch (Exception) { c[kVnsErrors]++; }
                try { return ExportOrig(resKeyTable, objIdTable, writer); }
                finally { if (swapped) sVnsTable.SetValue(m, live); }
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return true; }

            // The home Sim takes over the travel table, which holds no night share; its own flag may still be set from the departure.
            public void MergeHook(SkillManager skillManager)
            {
                MergeOrig(skillManager);
                int[] c = PatchCounters();
                try
                {
                    SkillManager m = (SkillManager)(object)this;
                    OccultVampire o = VnsOccult(m.ActorDescription);
                    if (o == null || !o.AppliedNightBenefits) return;
                    if (!ShortcutOn("vampnightskill")) { c[kVnsWould]++; return; }
                    // still night with the Sim in the world: the share goes on until sunrise takes it back
                    if (m.ActorDescription.CreatedSim != null && VsnNight()) VnsAddNight(m);
                    else sVnsFlag.SetValue(o, false);
                    c[kVnsFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVnsErrors]++; }
            }
            public void MergeOrig(SkillManager skillManager) { }
        }

        public class VnsOccultHook
        {
            // A vampire that left the world at night kept its share (the sunrise alarm went with the Sim). Take it back first; EA's
            // method gives it again when it is night.
            public void SetupHook(Sim owningSim)
            {
                int[] c = PatchCounters();
                try
                {
                    OccultVampire o = (OccultVampire)(object)this;
                    if (o.AppliedNightBenefits && owningSim != null && owningSim.SkillManager != null)
                    {
                        if (!ShortcutOn("vampnightskill")) c[kVnsWould]++;
                        else
                        {
                            OccultVampire.RemoveVampireSkillModifiers(owningSim.SkillManager);
                            sVnsFlag.SetValue(o, false);
                            c[kVnsFixed]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVnsErrors]++; }
                SetupOrig(owningSim);
            }
            public void SetupOrig(Sim owningSim) { }
        }

        // Too Much Sun is over and the vampire has no night benefits: a living adult vampire in the world, at night.
        static OccultVampire VnlMissed(Sim s)
        {
            SimDescription d = s != null && !s.HasBeenDestroyed ? s.SimDescription : null;
            if (d == null || d.CreatedSim != s || !d.IsVampire || !d.YoungAdultOrAbove || (d.DeathStyle != SimDescription.DeathType.None && !d.IsGhost)) return null;
            OccultVampire o = VnsOccult(d);
            return o != null && !o.AppliedNightBenefits && VsnNight() ? o : null;
        }

        class VnlLater
        {
            internal Sim Vampire;
            public void Run()
            {
                int[] c = PatchCounters();
                try
                {
                    OccultVampire o = ShortcutOn("vampnightlate") && !Vampire.BuffManager.HasElement(BuffNames.TooMuchSun) ? VnlMissed(Vampire) : null;
                    if (o == null) return;
                    ((AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), o, sVnlSunset))();
                    if (o.AppliedNightBenefits) c[kVnlFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVnlErrors]++; }
            }
        }

        public class VnlHook
        {
            public void RemHook(BuffManager bm, BuffInstance bi)
            {
                RemOrig(bm, bi);
                int[] c = PatchCounters();
                try
                {
                    Sim s = bm != null ? bm.Actor : null;
                    if (VnlMissed(s) == null) return;
                    if (!ShortcutOn("vampnightlate")) { c[kVnlWould]++; return; }
                    // one sim minute later: the moodlet list is not changed while EA removes from it (a trip clears it in a loop)
                    VnlLater l = new VnlLater();
                    l.Vampire = s;
                    s.AddAlarm(1f, TimeUnit.Minutes, l.Run, "Vampire night benefits after Too Much Sun", AlarmType.NeverPersisted);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVnlErrors]++; }
            }
            public void RemOrig(BuffManager bm, BuffInstance bi) { }
        }
    }
}

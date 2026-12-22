using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Map tags of events that are over and of Sims who are not played any more (docs/10504). Four switches, all ON by default.
    // No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   hunttagnull     [92120-92122] the alarm for the hunting tags of cats and dogs asks whether the Sim has map tags
    //   maptagtypegone  [92123-92125] tags of a finished event leave the map at once
    //   drilltravelback [92126-92128] a trip through a tunnel is always cleaned up to the end
    //   preytagnull     [92129-92131] a vampire's hunt ends at sunrise, played or not
    // A Sim has a MapTagManager only while its household is played (Sim.NullSelectableSimManagers).
    public static partial class Fixes
    {
        const int kMtgHunt = 92120, kMtgType = 92123, kMtgDrill = 92126, kMtgPrey = 92129;

        const BindingFlags kMtgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). MtgDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool MtgTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void MtgDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool MtgHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sMtgOwner = typeof(Skill).GetField("mSkillOwner", kMtgAll), sMtgCatAlarm = typeof(CatHuntingSkill).GetField("mRemoveMapTagsHandle", kMtgAll), sMtgDogAlarm = typeof(DogHuntingSkill).GetField("mRemoveMapTagsHandle", kMtgAll),
            sMtgList = typeof(MapTagManager).GetField("mMapTagList", kMtgAll), sMtgPreyTag = typeof(OccultVampire).GetField("mPreyMapTag", kMtgAll), sMtgVampire = typeof(OccultVampire).GetField("mOwningSim", kMtgAll);
        static readonly Type sMtgTravel = typeof(DrillHole).GetNestedType("Travel", kMtgAll);
        static readonly FieldInfo sMtgHole = sMtgTravel != null ? sMtgTravel.GetField("mTargetHole", kMtgAll) : null;
        delegate void MtgVoidFn();

        static void ApplyMapTagsGone()
        {
            if (ShortcutOn("hunttagnull") && MtgHave("hunttagnull", sMtgOwner, "Skill.mSkillOwner") && MtgHave("hunttagnull", sMtgCatAlarm, "CatHuntingSkill.mRemoveMapTagsHandle") && MtgHave("hunttagnull", sMtgDogAlarm, "DogHuntingSkill.mRemoveMapTagsHandle"))
            {
                Patch(typeof(CatHuntingSkill), "RemoveMapTagsAlarmCallback", Type.EmptyTypes, typeof(MtgCatHook), "AlarmHook", "AlarmOrig");
                Patch(typeof(DogHuntingSkill), "RemoveMapTagsAlarmCallback", Type.EmptyTypes, typeof(MtgDogHook), "AlarmHook", "AlarmOrig");
                Patch(typeof(Terrain.LocateCollectable), "RunPostLoopingBehavior", Type.EmptyTypes, typeof(MtgSniffHook), "PostHook", "PostOrig");
            }
            if (ShortcutOn("maptagtypegone") && MtgHave("maptagtypegone", sMtgList, "MapTagManager.mMapTagList"))
                Patch(typeof(MapTagManager), "RemoveMapTagsOfType", new Type[] { typeof(MapTagType) }, typeof(MtgTypeHook), "RemoveHook", "RemoveOrig");
            if (ShortcutOn("drilltravelback") && MtgHave("drilltravelback", sMtgHole, "DrillHole+Travel.mTargetHole"))
                Patch(sMtgTravel, "Cleanup", Type.EmptyTypes, typeof(MtgDrillHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("preytagnull") && MtgHave("preytagnull", sMtgPreyTag, "OccultVampire.mPreyMapTag") && MtgHave("preytagnull", sMtgVampire, "OccultVampire.mOwningSim"))
                Patch(typeof(OccultVampire), "ClearHuntedSim", Type.EmptyTypes, typeof(MtgPreyHook), "ClearHook", "ClearOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Would EA's code fail on this Sim?
        internal static bool MtgNoTags(bool simThere, bool hasManager) { return !simThere || !hasManager; }

        static bool MtgNoTags(Sim s) { return MtgNoTags(s != null, s != null && s.MapTagManager != null); }

        // ---- hunttagnull ------------------------------------------------------------------------------------------------

        // True: there is nothing to take away.
        static bool MtgAlarm(object skill, FieldInfo alarm)
        {
            try
            {
                SimDescription d = sMtgOwner.GetValue(skill) as SimDescription;
                if (!MtgNoTags(d != null ? d.CreatedSim : null) || !MtgTry("hunttagnull", kMtgHunt)) return false;
                alarm.SetValue(skill, AlarmHandle.kInvalidHandle);  // EA's first line
                MtgDone(true, kMtgHunt);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMtgHunt + 2]++; }
            return false;
        }

        public class MtgCatHook
        {
            public void AlarmHook() { if (!MtgAlarm(this, sMtgCatAlarm)) AlarmOrig(); }
            public void AlarmOrig() { }
        }

        public class MtgDogHook
        {
            public void AlarmHook() { if (!MtgAlarm(this, sMtgDogAlarm)) AlarmOrig(); }
            public void AlarmOrig() { }
        }

        // The end of a dog's search: it only marks what was found on the map.
        public class MtgSniffHook
        {
            public void PostHook()
            {
                bool skip = false;
                try { skip = MtgNoTags(((InteractionInstance)(object)this).InstanceActor as Sim) && MtgTry("hunttagnull", kMtgHunt); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMtgHunt + 2]++; }
                if (skip) MtgDone(true, kMtgHunt);
                else PostOrig();
            }
            public void PostOrig() { }
        }

        // ---- maptagtypegone ---------------------------------------------------------------------------------------------

        public class MtgTypeHook
        {
            public void RemoveHook(MapTagType mapTagType)
            {
                try
                {
                    MapTagManager m = (MapTagManager)(object)this;
                    Dictionary<ObjectGuid, MapTag> all = (Dictionary<ObjectGuid, MapTag>)sMtgList.GetValue(m);
                    List<MapTag> gone = null;
                    foreach (MapTag t in all.Values) if (t.TagType == mapTagType) { if (gone == null) gone = new List<MapTag>(); gone.Add(t); }
                    if (gone != null && MtgTry("maptagtypegone", kMtgType))
                    {
                        foreach (MapTag t in gone) m.RemoveTag(t);  // as RemoveTag<T>
                        MtgDone(!all.ContainsValue(gone[0]), kMtgType);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMtgType + 2]++; }
                RemoveOrig(mapTagType);  // finds nothing left
            }
            public void RemoveOrig(MapTagType mapTagType) { }
        }

        // ---- drilltravelback --------------------------------------------------------------------------------------------

        public class MtgDrillHook
        {
            public void CleanupHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim a = i.InstanceActor as Sim;
                if (a == null || !MtgNoTags(a) || !MtgTry("drilltravelback", kMtgDrill)) { CleanupOrig(); return; }
                try
                {
                    // EA's Cleanup without its first line; AncientPortal does the same with a test
                    DrillHole to = sMtgHole.GetValue(i) as DrillHole;
                    if (to != null) to.RemoveFromUseList(a);
                    a.SetHiddenFlags(HiddenFlags.Nothing);
                    MtgDone(to == null || !to.IsActorUsingMe(a), kMtgDrill);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMtgDrill + 2]++; }
                MtgBaseCleanup(i);
            }
            public void CleanupOrig() { }
        }

        static void MtgBaseCleanup(InteractionInstance i)
        {
            for (Type t = sMtgTravel.BaseType; t != null; t = t.BaseType)
            {
                MethodInfo m = t.GetMethod("Cleanup", kMtgAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (m != null) { ((MtgVoidFn)Bind(typeof(MtgVoidFn), i, m))(); return; }
            }
        }

        // ---- preytagnull ------------------------------------------------------------------------------------------------

        public class MtgPreyHook
        {
            public void ClearHook()
            {
                try
                {
                    Sim s = sMtgVampire.GetValue(this) as Sim;
                    if (s != null && sMtgPreyTag.GetValue(this) != null && MtgNoTags(s) && MtgTry("preytagnull", kMtgPrey))
                    {
                        sMtgPreyTag.SetValue(this, null);  // the tag went with the manager; EA's code then goes on to the end
                        MtgDone(true, kMtgPrey);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMtgPrey + 2]++; }
                ClearOrig();
            }
            public void ClearOrig() { }
        }
    }
}

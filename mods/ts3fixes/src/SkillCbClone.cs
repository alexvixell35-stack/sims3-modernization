using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // skillcbclone (tuning kSkillCbClone, ON by default: restores EA's intent; docs/4500). Skill level-up callbacks no longer
    // come back after a load, and no longer land on other Sims' copies of the skill.
    //
    // [verified, decompiled Skill] Skill.callbackObjects (the owners RegisterForSkillLevelUpEvent records, so OnLoadFixup can
    // wire their callbacks again) is a field initializer on the prototype in SkillManager's static table. Skill.Clone is
    // MemberwiseClone, so every Sim's copy of a skill shares the prototype's list (and copies its SkillLevelUpEvent). Every
    // registrant (BookSkill reading, MusicalInstrument / Xylophone / air guitar, PottyChair, TeachToTalk / TeachToWalk, a
    // SkillMeter) registers from an interaction or a shown meter and unregisters when it ends. Interactions are not saved, so
    // a save made while one is registered keeps the owner in the list; Skill.OnLoadFixup then wires every listed owner's
    // callback into EVERY loaded copy of that skill, and nothing removes it (only Skill.DoReset on a Sim reset). Example:
    // BookSkill.SkillLevelUpCallback calls mSimReading.AddExitReason(Finished) when any Sim levels the skill to the book's
    // max: it cancels the action of the Sim that was reading at save time, or throws when mSimReading is null. The throw
    // happens inside Skill.UpdateProgress before SkillLeveledUp(): the level-up event (wishes, opportunities, challenges),
    // the notice and the certificate are lost for good.
    // Fix: (a) after EA's Clone, the copy gets its own empty list and no inherited event; (b) before EA's OnLoadFixup, the
    // loaded skill gets its own empty list and no event, so EA's re-wiring loop has nothing stale to wire. This also repairs
    // saves that already hold a shared list: every loaded skill leaves OnLoadFixup with its own list. No registrant survives
    // a load (each one belongs to an interaction or a meter that has ended), so nothing live is dropped. Applies to all Sims:
    // it is an EA bug fix, not a teleport, fake or save-format change (CLAUDE.md).
    //
    // Counters: [40600] clone fixed (own list given), [40601] clone would (switch off: copy keeps the shared list),
    // [40602] load fixed (stale registrations dropped), [40603] load would (switch off: stale registrations EA re-wires),
    // [40604] errors, [40605] loaded skills whose list was replaced (repair of a shared list, switch on).
    // Check: SkillCbCloneCheck below.
    public static partial class Fixes
    {
        const int kScbCloneFixed = 40600, kScbCloneWould = 40601, kScbLoadFixed = 40602, kScbLoadWould = 40603, kScbErrors = 40604, kScbLoadRepaired = 40605;

        const BindingFlags kScbFlags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly FieldInfo sScbList = typeof(Skill).GetField("callbackObjects", kScbFlags);
        static readonly FieldInfo sScbEvent = typeof(Skill).GetField("SkillLevelUpEvent", kScbFlags);

        static void ApplySkillCbClone()
        {
            if (!ShortcutOn("skillcbclone")) return;
            if (sScbList == null || sScbEvent == null) { AppliedLog().Add("tuned: skillcbclone: Skill.callbackObjects / SkillLevelUpEvent MISSING, not patched"); return; }
            Patch(typeof(Skill), "Clone", null, typeof(ScbHook), "CloneHook", "CloneOrig");
            Patch(typeof(Skill), "OnLoadFixup", null, typeof(ScbHook), "OnLoadFixupHook", "OnLoadFixupOrig");
        }

        internal static List<ISkillCallbackUser> ScbList(Skill s) { return sScbList != null ? sScbList.GetValue(s) as List<ISkillCallbackUser> : null; }
        internal static Delegate ScbEvent(Skill s) { return sScbEvent != null ? sScbEvent.GetValue(s) as Delegate : null; }

        // Gives s its own empty registration list and no level-up listeners. Returns the stale registrations it dropped.
        internal static int ScbDetach(Skill s)
        {
            List<ISkillCallbackUser> l = ScbList(s);
            int n = l != null ? l.Count : 0;
            sScbList.SetValue(s, new List<ISkillCallbackUser>());
            sScbEvent.SetValue(s, null);
            return n;
        }

        public class ScbHook
        {
            public Skill CloneHook(SimDescription owner)
            {
                Skill r = CloneOrig(owner);
                if (r == null) return r;
                int[] c = PatchCounters();
                try
                {
                    if (!ShortcutOn("skillcbclone")) { c[kScbCloneWould]++; return r; }  // runtime switch off: EA's shared list kept
                    ScbDetach(r);
                    c[kScbCloneFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kScbErrors]++; }
                return r;
            }
            public Skill CloneOrig(SimDescription owner) { return null; }  // the original

            public bool OnLoadFixupHook()
            {
                int[] c = PatchCounters();
                try
                {
                    Skill s = (Skill)(object)this;
                    List<ISkillCallbackUser> l = ScbList(s);
                    int stale = l != null ? l.Count : 0;
                    if (!ShortcutOn("skillcbclone")) { if (stale > 0) c[kScbLoadWould] += stale; }  // EA re-wires them below
                    else
                    {
                        ScbDetach(s);
                        c[kScbLoadRepaired]++;
                        if (stale > 0) c[kScbLoadFixed] += stale;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kScbErrors]++; }
                return OnLoadFixupOrig();
            }
            public bool OnLoadFixupOrig() { return false; }  // the original
        }

        // skillcbclone harness check (docs/4500). Read-only.
        //   result  one line "skillcbclone result (switch on|off): would clone 40601=, would load 40603=, fixed clone 40600=,
        //           fixed load 40602=, repaired 40605=, errors 40604=" (also to ts3native.log for the queue's logRequire)
        //   run     live: how many instantiated Sims' skills share one registration list with another Sim's copy right now.
        public static object SkillCbCloneCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("skillcbclone");
            if (what == "result")
            {
                string line = "skillcbclone result (switch " + (on ? "on" : "off") + "): would clone 40601=" + c[kScbCloneWould] + ", would load 40603=" + c[kScbLoadWould]
                    + ", fixed clone 40600=" + c[kScbCloneFixed] + ", fixed load 40602=" + c[kScbLoadFixed] + ", repaired 40605=" + c[kScbLoadRepaired] + ", errors 40604=" + c[kScbErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "skillcbclone <run|result>";
            Dictionary<object, int> seen = new Dictionary<object, int>();
            int skills = 0, shared = 0;
            foreach (Sims3.Gameplay.Actors.Sim sim in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
            {
                if (sim == null || sim.SkillManager == null) continue;
                foreach (Skill s in sim.SkillManager.List)
                {
                    List<ISkillCallbackUser> l = s != null ? ScbList(s) : null;
                    if (l == null) continue;
                    skills++;
                    int n;
                    seen.TryGetValue(l, out n);
                    if (n > 0) shared++;
                    seen[l] = n + 1;
                }
            }
            return "skillcbclone check (switch " + (on ? "on" : "off") + "): " + skills + " skills, " + shared + " share a registration list with another copy; "
                + "would clone 40601=" + c[kScbCloneWould] + ", would load 40603=" + c[kScbLoadWould] + ", fixed clone 40600=" + c[kScbCloneFixed]
                + ", fixed load 40602=" + c[kScbLoadFixed] + ", repaired 40605=" + c[kScbLoadRepaired] + ", errors 40604=" + c[kScbErrors];
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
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
    // SkillMeter) registers when its action or meter starts and unregisters when that ends. A save keeps running actions (tasks
    // are saved with their stacks and go on after the load, docs/242), so a registration of a Sim who is reading, playing or
    // teaching is LIVE after a load: GetSkillCallback and the loop in Skill.OnLoadFixup are EA's way to wire it again, and
    // no owner registers again after a load. But with the shared list that loop
    // wires every listed owner into EVERY loaded copy of the skill, those of other Sims too. Example: BookSkill.
    // SkillLevelUpCallback calls mSimReading.AddExitReason(Finished) when any Sim levels the skill to the book's max: it
    // cancels the action of the Sim that is reading, or throws when mSimReading is null. The throw happens inside
    // Skill.UpdateProgress before SkillLeveledUp(): the level-up event (wishes, opportunities, challenges), the notice and the
    // certificate are lost for good. A listener a load left on another Sim's copy stays until that Sim is reset.
    // Fix: (a) after EA's Clone, the copy gets its own empty list and no inherited event; (b) before EA's OnLoadFixup, the
    // loaded skill gets a list of its own that holds only the owners that belong to THIS copy of the skill (ScbOurs), and no
    // event; EA's loop then wires exactly those. Kept: the book, instrument, lesson or meter of this very Sim, and every owner
    // of a class we cannot read (EA's behavior). Dropped: owners of another Sim's copy, and a book nobody reads. This also
    // splits the shared lists that saves already hold. Applies to all Sims: an EA bug fix, not a teleport, fake or save-format
    // change (CLAUDE.md).
    //
    // Counters: [40600] clone fixed (own list given), [40601] clone would (switch off: copy keeps the shared list),
    // [40602] load fixed (foreign registrations dropped), [40603] load would (switch off: foreign registrations EA wires),
    // [40604] errors, [40605] loaded skills that got a list of their own, [40606] live registrations kept over a load.
    // Check: SkillCbCloneCheck below.
    public static partial class Fixes
    {
        const int kScbCloneFixed = 40600, kScbCloneWould = 40601, kScbLoadFixed = 40602, kScbLoadWould = 40603, kScbErrors = 40604, kScbLoadRepaired = 40605, kScbKept = 40606;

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

        static readonly FieldInfo sScbReader = typeof(BookSkill).GetField("mSimReading", kScbFlags);

        // Does this registration belong to this very copy of the skill? True when that cannot be told: EA's loop then wires it.
        internal static bool ScbOurs(object owner, Skill s)
        {
            if (owner == null) return false;  // EA's loop drops it too
            if (owner is BookSkill)
            {
                if (sScbReader == null) return true;
                Sim reader = sScbReader.GetValue(owner) as Sim;
                return reader != null && ScbHas(reader, s);  // nobody reads it: its callback would throw
            }
            // SkillMeter, the instruments, air guitar, xylophone, talking and walking lessons keep the skill they listen to
            for (Type t = owner.GetType(); t != null && t != typeof(object); t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(kScbFlags | BindingFlags.DeclaredOnly))
                {
                    if (!typeof(Skill).IsAssignableFrom(f.FieldType)) continue;
                    object held = f.GetValue(owner);
                    if (held != null) return ReferenceEquals(held, s);
                }
            // the potty lesson looks the pupil's skill up each time
            InteractionInstance i = owner as InteractionInstance;
            if (i == null) return true;
            Sim pupil = i.Target as Sim, actor = i.InstanceActor;
            return pupil == null && actor == null || ScbHas(pupil, s) || ScbHas(actor, s);
        }

        static bool ScbHas(Sim sim, Skill s)
        {
            return sim != null && sim.SimDescription != null && sim.SimDescription.SkillManager != null && ReferenceEquals(sim.SimDescription.SkillManager.GetElement(s.Guid), s);
        }

        // Gives s a registration list of its own with only these owners, and no level-up listeners.
        internal static void ScbDetach(Skill s, List<ISkillCallbackUser> keep)
        {
            sScbList.SetValue(s, keep);
            sScbEvent.SetValue(s, null);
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
                    ScbDetach(r, new List<ISkillCallbackUser>());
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
                    List<ISkillCallbackUser> ours = new List<ISkillCallbackUser>();
                    int foreign = 0;
                    if (l != null) foreach (ISkillCallbackUser u in l) if (ScbOurs(u, s)) ours.Add(u); else foreign++;
                    if (!ShortcutOn("skillcbclone")) c[kScbLoadWould] += foreign;  // EA wires them below
                    else
                    {
                        ScbDetach(s, ours);
                        c[kScbLoadRepaired]++;
                        c[kScbLoadFixed] += foreign;
                        c[kScbKept] += ours.Count;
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
        //           fixed load 40602=, repaired 40605=, kept 40606=, errors 40604=" (also to ts3native.log for the queue's logRequire)
        //   run     live: how many instantiated Sims' skills share one registration list with another Sim's copy right now.
        public static object SkillCbCloneCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("skillcbclone");
            if (what == "result")
            {
                string line = "skillcbclone result (switch " + (on ? "on" : "off") + "): would clone 40601=" + c[kScbCloneWould] + ", would load 40603=" + c[kScbLoadWould]
                    + ", fixed clone 40600=" + c[kScbCloneFixed] + ", fixed load 40602=" + c[kScbLoadFixed] + ", repaired 40605=" + c[kScbLoadRepaired] + ", kept 40606=" + c[kScbKept] + ", errors 40604=" + c[kScbErrors];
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
                + ", fixed load 40602=" + c[kScbLoadFixed] + ", repaired 40605=" + c[kScbLoadRepaired] + ", kept 40606=" + c[kScbKept] + ", errors 40604=" + c[kScbErrors];
        }
    }
}

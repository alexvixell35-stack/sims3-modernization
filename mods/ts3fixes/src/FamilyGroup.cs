using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Orders to several Sims of a family (docs/12172). Four switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   groupkidsalong  [113100-113102] no group of the adults alone after an outing with children or pets
    //   lonerfamily     [113103-113105] a Loner of the household stays in a group of five or more with his own family
    //   rockwithone     [113106-113108] "Rock with..." takes the one little one who is free
    //   homeworkall     [113109-113111] "Do Homework With..." takes several
    public static partial class Fixes
    {
        const int kFgrKids = 113100, kFgrLoner = 113103, kFgrRock = 113106, kFgrHome = 113109;
        const BindingFlags kFgrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void FgrExitFn(Sim participant, GroupingSituation.LeavingReasons reason);

        static readonly MethodInfo sFgrExit = typeof(GroupingSituation).GetMethod("ParticpantExited", kFgrAll);
        static readonly FieldInfo sFgrSkip = typeof(GroupingSituation).GetField("mbSkipValidation", kFgrAll);
        static readonly Type sFgrRockDef = FgrNested(typeof(RockingChair).GetNestedType("RockWith", kFgrAll), "Definition");
        static readonly FieldInfo sFgrChild = sFgrRockDef == null ? null : sFgrRockDef.GetField("mChild", kFgrAll);
        static readonly Type sFgrWithDef = FgrNested(typeof(Homework.GetHomeworkForDoWith), "DefinitionDoHomeworkWith");
        static readonly FieldInfo sFgrIntDef = sFgrWithDef == null ? null : sFgrWithDef.GetField("IntDef", kFgrAll);
        static readonly FieldInfo sFgrNear = sFgrWithDef == null ? null : sFgrWithDef.GetField("SimToRouteNear", kFgrAll);

        static Type FgrNested(Type t, string name) { return t == null ? null : t.GetNestedType(name, kFgrAll); }

        // For a change: counts only "would" when the switch is off.
        static bool FgrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static bool FgrHave(string sw, bool there)
        {
            if (!there) AppliedLog().Add(sw + ": members not found, not patched");
            return there;
        }

        static void ApplyFamilyGroup()
        {
            Type[] picker = new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(List<ObjectPicker.TabInfo>).MakeByRefType(), typeof(List<ObjectPicker.HeaderInfo>).MakeByRefType(), typeof(int).MakeByRefType() };
            if (ShortcutOn("groupkidsalong"))
                Patch(typeof(GroupingSituation), "StartGroupingSitatuationWithFollowers", new Type[] { typeof(Sim), typeof(List<Sim>) }, typeof(FgrStartHook), "StartHook", "StartOrig");
            if (ShortcutOn("lonerfamily") && FgrHave("lonerfamily", sFgrExit != null && sFgrSkip != null))
                Patch(typeof(GroupingSituation), "ValidateGroupCallback", Type.EmptyTypes, typeof(FgrValidHook), "ValidHook", "ValidOrig");
            if (ShortcutOn("rockwithone") && FgrHave("rockwithone", sFgrChild != null))
                Patch(sFgrRockDef, "PopulatePieMenuPicker", picker, typeof(FgrRockHook), "RockHook", "RockOrig");
            if (ShortcutOn("homeworkall") && FgrHave("homeworkall", sFgrIntDef != null && sFgrNear != null))
            {
                Patch(sFgrWithDef, "PopulatePieMenuPicker", picker, typeof(FgrRowsHook), "RowsHook", "RowsOrig");
                Patch(typeof(Homework.GetHomeworkForDoWith), "Run", Type.EmptyTypes, typeof(FgrWithHook), "WithHook", "WithOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The group test of EA's "Go Here With", for the followers it can never take.
        internal static bool FgrNoGroup(bool selectable, bool grouped, int kidsOrPets) { return selectable && !grouped && kidsOrPets > 0; }

        // The Loner leaves: more in the group than EA's limit. He stays when he is the player's and somebody of his household is there.
        internal static bool FgrStays(bool npc, bool loner, int relatives, int count, int limit) { return !npc && loner && relatives > 0 && count > limit; }

        // Rows of the homework picker: all of them, never fewer than EA's one.
        internal static int FgrRows(int pupils) { return pupils > 1 ? pupils : 1; }

        // ---- groupkidsalong ----------------------------------------------------------------------------------------------

        static bool FgrKidsAlong(Sim actor, List<Sim> followers)
        {
            if (actor == null || followers == null) return false;
            int n = 0;
            foreach (Sim s in followers)
                if (s != null && s.SimDescription != null && (s.SimDescription.ChildOrBelow || s.IsPet)) n++;
            return FgrNoGroup(actor.IsSelectable, actor.IsInGroupingSituation(), n);
        }

        // One adult with children only: EA makes no group either, so there is nothing to change or to count.
        static bool FgrLeaveOut(Sim actor, List<Sim> followers)
        {
            try
            {
                if (!FgrKidsAlong(actor, followers)) return false;
                if (!followers.Exists(delegate (Sim s) { return s != null && s.LotCurrent == actor.LotCurrent && GroupingSituation.CanStartGroupingSituation(actor, s); })) return false;
                if (!FgrTry("groupkidsalong", kFgrKids)) return false;
                PatchCounters()[kFgrKids + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFgrKids + 2]++; return false; }
        }

        public class FgrStartHook
        {
            // Can sleep in StartOrig (a question to the player): nothing of ours in this frame.
            public static void StartHook(Sim actor, List<Sim> followers)
            {
                if (!FgrLeaveOut(actor, followers)) StartOrig(actor, followers);
            }
            public static void StartOrig(Sim actor, List<Sim> followers) { }
        }

        // ---- lonerfamily -------------------------------------------------------------------------------------------------

        static bool FgrLonerStays(Sim s, List<Sim> group)
        {
            if (s == null || s.HasBeenDestroyed || s.Household == null) return false;
            int relatives = 0;
            foreach (Sim o in group) if (o != s && o != null && o.Household == s.Household) relatives++;
            return FgrStays(s.IsNPC, s.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.Loner), relatives, group.Count, sFgrLimit);
        }

        // Every other Loner leaves here, as in EA's method, because the limit is lifted while that method runs.
        static void FgrOthersLeave(GroupingSituation g, List<Sim> group)
        {
            FgrExitFn leave = (FgrExitFn)Bind(typeof(FgrExitFn), g, sFgrExit);
            List<Sim> leaving = group.FindAll(delegate (Sim s) { return s != null && s.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.Loner) && !FgrLonerStays(s, group); });
            foreach (Sim s in leaving)
            {
                if (g.Participants == null) return;
                leave(s, GroupingSituation.LeavingReasons.TooManyPeople);
            }
        }

        static int sFgrLimit;  // EA's limit, kept while it is lifted; two checks can overlap when one of them sleeps

        static void FgrLift(GroupingSituation g)
        {
            try
            {
                if (GroupingSituation.kNumSimBeforeLonerQuits != int.MaxValue) sFgrLimit = GroupingSituation.kNumSimBeforeLonerQuits;
                List<Sim> group = g.Participants == null ? null : new List<Sim>(g.Participants);
                if (group == null || group.Count <= sFgrLimit || (bool)sFgrSkip.GetValue(g)) return;
                if (!group.Exists(delegate (Sim s) { return FgrLonerStays(s, group); }) || !FgrTry("lonerfamily", kFgrLoner)) return;
                FgrOthersLeave(g, group);
                GroupingSituation.kNumSimBeforeLonerQuits = int.MaxValue;
                PatchCounters()[kFgrLoner + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFgrLoner + 2]++; }
        }

        public class FgrValidHook
        {
            // Can sleep in ValidOrig: nothing of ours in this frame.
            public void ValidHook()
            {
                FgrLift((GroupingSituation)(object)this);
                try { ValidOrig(); }
                finally { if (GroupingSituation.kNumSimBeforeLonerQuits == int.MaxValue) GroupingSituation.kNumSimBeforeLonerQuits = sFgrLimit; }
            }
            public void ValidOrig() { }
        }

        // ---- rockwithone -------------------------------------------------------------------------------------------------

        // No picker means that exactly one little one is free. EA names him only when he is the only one on the lot.
        static void FgrRockOne(object def, ref InteractionInstanceParameters p, ref int rows, bool picker)
        {
            if (picker)
            {
                if (rows != 1 && ShortcutOn("rockwithone")) rows = 1;  // only the first ticked one is ever used
                return;
            }
            Sim actor = p.Actor as Sim;
            if (actor == null || sFgrChild.GetValue(def) != null) return;
            foreach (Sim s in RockingChair.GetToddlersAndBabiesOnLot(actor.LotCurrent))
            {
                if (s == null || !PickUpChild.Definition.CanPickUpBabyOrToddlerObjectInteraction(s, ref p)) continue;
                if (!FgrTry("rockwithone", kFgrRock)) return;
                sFgrChild.SetValue(def, s);
                PatchCounters()[kFgrRock + 1]++;
                return;
            }
        }

        public class FgrRockHook
        {
            public void RockHook(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            {
                RockOrig(ref parameters, out listObjs, out headers, out NumSelectableRows);
                try { FgrRockOne(this, ref parameters, ref NumSelectableRows, listObjs != null); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFgrRock + 2]++; }
            }
            public void RockOrig(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows) { listObjs = null; headers = null; NumSelectableRows = 0; }
        }

        // ---- homeworkall -------------------------------------------------------------------------------------------------

        public class FgrRowsHook
        {
            public void RowsHook(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            {
                RowsOrig(ref parameters, out listObjs, out headers, out NumSelectableRows);
                try
                {
                    // The first tab holds everybody; the second one friends only.
                    int rows = listObjs == null || listObjs.Count == 0 ? 0 : FgrRows(listObjs[0].RowInfo.Count);
                    if (rows > NumSelectableRows && FgrTry("homeworkall", kFgrHome))
                    {
                        NumSelectableRows = rows;
                        PatchCounters()[kFgrHome + 1]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFgrHome + 2]++; }
            }
            public void RowsOrig(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows) { listObjs = null; headers = null; NumSelectableRows = 0; }
        }

        // EA's own order for the first one ticked, given to the others too: get your homework and work beside this Sim.
        static void FgrAskRest(InteractionInstance me)
        {
            Sim actor = me.InstanceActor;
            List<object> chosen = me.SelectedObjects;
            if (chosen == null || chosen.Count < 2 || actor == null || sFgrNear.GetValue(me.InteractionDefinition) != null) return;
            for (int i = 1; i < chosen.Count; i++)
            {
                Sim s = chosen[i] as Sim;
                if (s == null || s.HasBeenDestroyed || s.School == null || s.School.OwnersHomework == null || s.School.OwnersHomework.IsComplete()) continue;
                InteractionDefinition def = (InteractionDefinition)Activator.CreateInstance(sFgrWithDef);
                sFgrIntDef.SetValue(def, sFgrIntDef.GetValue(me.InteractionDefinition));
                sFgrNear.SetValue(def, actor);
                s.InteractionQueue.AddNext(def.CreateInstance(s.School.OwnersHomework, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            }
        }

        public class FgrWithHook
        {
            // Sleeps in WithOrig: no local of ours in this frame but the answer.
            public bool WithHook()
            {
                bool r = WithOrig();
                if (r && ShortcutOn("homeworkall")) FgrAskRestSafe((InteractionInstance)(object)this);
                return r;
            }
            public bool WithOrig() { return false; }
        }

        static void FgrAskRestSafe(InteractionInstance me)
        {
            try { if (sFgrWithDef.IsInstanceOfType(me.InteractionDefinition)) FgrAskRest(me); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFgrHome + 2]++; }
        }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // storyweight, noteenwedding, roommatepick (EA bug fixes, all ON by default, townspeople only; docs/12455). The other two of
    // this doc, petsmovealong and childrenmovealong, are in MoveInPartner.cs.
    //
    // storyweight [verified, decompiled ChangeFitness ctor]: "Pig Out" and "Diet" draw a random share of kMaxBodyShapeChange
    // (shipped 0.5), throw it away and add the whole value. Fitness, one line above, uses its draw. Fix: the weight step is
    // such a draw too, made right after the action is built, so EA's forecast already sees it.
    //
    // noteenwedding [verified, decompiled ChangeRelationship.Execute]: the story's steps Partner > Fiancee > Spouse ask no age.
    // EA's "Propose Marriage" is for young adults, adults and elders (shipped social data). Fix: with a teen in the couple the
    // story stops at Partner. Works beside spcouplesplit (docs/12002), which hooks the same Execute for quarrels.
    // simler90's core has the same rule: not patched beside it.
    //
    // roommatepick [verified, decompiled RemoveRoommate / KillRoommate SelectTarget]: both take any human of a dorm or
    // apartment household. Fix: when the pick is a child or younger, or pregnant, EA draws again; after kTstDraws the action
    // has nobody, which EA's IsValid refuses. Works on the installed body, so killroommatebot's rule (#1269) and simler90's
    // stay in force.
    //
    // Counters (would / fixed / errors): [120107-120109] storyweight, [120110-120112] noteenwedding, [120113-120115] roommatepick.
    public static partial class Fixes
    {
        const int kTstWeight = 120107, kTstWedding = 120110, kTstRoommate = 120113;
        const int kTstDraws = 20;  // ours: draws at most, with EA's
        const BindingFlags kTstAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sTstFitType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.ChangeFitness");
        static readonly FieldInfo sTstFitSim = TstField(sTstFitType, "mSimDescriptionId"), sTstFitNew = TstField(sTstFitType, "mNewSim"), sTstFitMax = TstField(sTstFitType, "kMaxBodyShapeChange");
        static readonly FieldInfo sTstRelA = TstField(typeof(ChangeRelationship), "mSimIdA"), sTstRelB = TstField(typeof(ChangeRelationship), "mSimIdB");
        static bool sTstTeens;  // only while ChangeRelationship.Execute runs for a couple with a teen

        static FieldInfo TstField(Type t, string name) { return t == null ? null : t.GetField(name, kTstAll); }

        static void ApplyTownStory()
        {
            Type factory = sTstFitType == null ? null : sTstFitType.GetNestedType("Factory", kTstAll);
            if (factory == null || sTstFitSim == null || sTstFitNew == null || sTstFitMax == null) AppliedLog().Add("storyweight: ChangeFitness members not found");
            else Patch(factory, "CreateAction", null, typeof(TstFitHook), "MakeHook", "MakeOrig");

            if (sTstRelA == null || sTstRelB == null) AppliedLog().Add("noteenwedding: ChangeRelationship members not found");
            else if (CoreModStory()) AppliedLog().Add("noteenwedding: simler90's core has the same rule: not patched");
            else
            {
                Patch(typeof(ChangeRelationship), "Execute", Type.EmptyTypes, typeof(TstRelHook), "ExecuteHook", "ExecuteOrig");
                Patch(typeof(ChangeRelationship), "NextPositiveRomanceState", null, typeof(TstRelHook), "NextHook", "NextOrig");
            }

            Type remove = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.RemoveRoommate"), kill = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.KillRoommate");
            if (remove == null || kill == null) { AppliedLog().Add("roommatepick: RemoveRoommate or KillRoommate not found"); return; }
            Patch(remove, "SelectTarget", null, typeof(TstRemoveHook), "PickHook", "PickOrig");
            Patch(kill, "SelectTarget", null, typeof(TstKillHook), "PickHook", "PickOrig");
        }

        // ---- storyweight ----

        // Pure: EA's sum with a drawn step, inside EA's scale.
        internal static float TstNewWeight(float weight, float step) { return Math.Max(-1f, Math.Min(1f, weight + step)); }

        static void TstWeigh(StoryAction action, string key)
        {
            int way = key == "Pig Out" ? 1 : key == "Diet" ? -1 : 0;
            if (way == 0 || action == null) return;
            int[] c = PatchCounters();
            try
            {
                SimDescription sd = SimDescription.Find((ulong)sTstFitSim.GetValue(action));
                SimUtils.SimCreationSpec spec = sTstFitNew.GetValue(action) as SimUtils.SimCreationSpec;
                if (sd == null || spec == null || IsPlayerDesc(sd)) return;
                if (!ShortcutOn("storyweight")) { c[kTstWeight]++; return; }
                spec.Weight = TstNewWeight(sd.Weight, RandomUtil.GetFloat(0f, way * (float)sTstFitMax.GetValue(null)));
                c[kTstWeight + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTstWeight + 2]++; }
        }

        public class TstFitHook
        {
            public StoryAction MakeHook(StoryProgressionService.StoryActionCreationParams actionParams, ActionTuning tuning)
            {
                StoryAction a = MakeOrig(actionParams, tuning);
                TstWeigh(a, actionParams.ActionKey);
                return a;
            }
            public StoryAction MakeOrig(StoryProgressionService.StoryActionCreationParams actionParams, ActionTuning tuning) { return null; } // the original
        }

        // ---- noteenwedding ----

        // Pure: is this step too far for the couple?
        internal static bool TstTooFar(bool teens, LongTermRelationshipTypes next)
        {
            return teens && (next == LongTermRelationshipTypes.Fiancee || next == LongTermRelationshipTypes.Spouse);
        }

        static bool TstTeenCouple(object action)
        {
            try
            {
                SimDescription a = SimDescription.Find((ulong)sTstRelA.GetValue(action)), b = SimDescription.Find((ulong)sTstRelB.GetValue(action));
                return a != null && b != null && a.IsHuman && b.IsHuman && (a.TeenOrBelow || b.TeenOrBelow) && !IsPlayerDesc(a) && !IsPlayerDesc(b);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTstWedding + 2]++; return false; }
        }

        public class TstRelHook
        {
            public void ExecuteHook()
            {
                sTstTeens = TstTeenCouple(this);
                try { ExecuteOrig(); }
                finally { sTstTeens = false; }
            }
            public void ExecuteOrig() { } // the original

            public static LongTermRelationshipTypes NextHook(LongTermRelationshipTypes currentState, bool isPetToPet)
            {
                LongTermRelationshipTypes next = NextOrig(currentState, isPetToPet);
                if (!TstTooFar(sTstTeens, next)) return next;
                if (!ShortcutOn("noteenwedding")) { PatchCounters()[kTstWedding]++; return next; }
                PatchCounters()[kTstWedding + 1]++;
                return LongTermRelationshipTypes.Undefined;  // EA's word for "no further step"
            }
            public static LongTermRelationshipTypes NextOrig(LongTermRelationshipTypes currentState, bool isPetToPet) { return currentState; } // the original
        }

        // ---- roommatepick ----

        // Pure: may this one be taken?
        internal static bool TstMayGo(bool childOrBelow, bool pregnant) { return !childOrBelow && !pregnant; }

        // After draw number n: true = draw again. Out of draws: nobody.
        static bool TstAgain(ref SimDescription sd, int n)
        {
            if (sd == null || TstMayGo(sd.ChildOrBelow, sd.IsPregnant)) return false;
            bool on = ShortcutOn("roommatepick");
            if (n == 1) PatchCounters()[on ? kTstRoommate + 1 : kTstRoommate]++;
            if (on && n >= kTstDraws) sd = null;
            return on && sd != null;
        }

        public class TstRemoveHook
        {
            public SimDescription PickHook(StoryProgressionService.StoryActionCreationParams actionParams) 
            {
                SimDescription sd = PickOrig(actionParams);
                for (int n = 1; TstAgain(ref sd, n); n++) sd = PickOrig(actionParams);
                return sd;
            }
            public SimDescription PickOrig(StoryProgressionService.StoryActionCreationParams actionParams) { return null; } // the original
        }

        public class TstKillHook
        {
            public SimDescription PickHook(StoryProgressionService.StoryActionCreationParams actionParams) 
            {
                SimDescription sd = PickOrig(actionParams);
                for (int n = 1; TstAgain(ref sd, n); n++) sd = PickOrig(actionParams);
                return sd;
            }
            public SimDescription PickOrig(StoryProgressionService.StoryActionCreationParams actionParams) { return null; } // the original
        }
    }
}

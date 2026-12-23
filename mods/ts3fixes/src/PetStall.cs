using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Box stalls (docs/11001). Three switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   stallsleeper     [97030-97032] by their own choice nobody cleans a stall while the horse in it sleeps or follows an order
    //   stallcleanfirst  [97033-97035] the family leads a tired horse into a clean stall, not into a dirty one that it refuses
    //   foalstallhungry  [97036-97038] a hungry foal alone in a stall may look for food outside at "Hungry", not at "Very Hungry"
    public static partial class Fixes
    {
        const int kPstClean = 97030, kPstLead = 97033, kPstFoal = 97036;
        const BindingFlags kPstAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). PstDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool PstTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PstDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool PstHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static readonly Type sPstClean = typeof(BoxStall).GetNestedType("Clean", kPstAll), sPstCleanDef = sPstClean == null ? null : sPstClean.GetNestedType("Definition", kPstAll),
            sPstInside = typeof(BoxStall).GetNestedType("BaseBoxStallPosture", kPstAll);

        static void ApplyPetStall()
        {
            if (ShortcutOn("stallsleeper") && PstHave("stallsleeper", sPstCleanDef, "BoxStall.Clean.Definition"))
                Patch(sPstCleanDef, "Test", new Type[] { typeof(Sim), typeof(BoxStall), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PstCleanHook), "TestHook", "TestOrig");
            if (ShortcutOn("stallcleanfirst"))
                Patch(typeof(Sim.AutonomousPutHorseIntoBoxStall), "GetBoxStallForHorse", new Type[] { typeof(Sim) }, typeof(PstLeadHook), "StallHook", "StallOrig");
            if (ShortcutOn("foalstallhungry") && PstHave("foalstallhungry", sPstInside, "BoxStall.BaseBoxStallPosture"))
                Patch(sPstInside, "GetAutonomyScoreMultiplierForInteraction", new Type[] { typeof(Sim), typeof(IGameObject), typeof(PosturePreconditionOptionsData) }, typeof(PstFoalHook), "ScoreHook", "ScoreOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the cleaning left for later? byItself: nobody ordered it.
        internal static bool PstLater(bool may, bool byItself, bool sleeps, bool ordered) { return may && byItself && (sleeps || ordered); }

        // Would the horse refuse this stall? EA's rule for a horse that somebody puts in (BoxStall.Enter.ShouldRejectEnter).
        internal static bool PstRefuses(bool dirty, bool piggy) { return dirty && !piggy; }

        // ---- stallsleeper ------------------------------------------------------------------------------------------------

        static bool PstOrdered(Sim horse)
        {
            if (horse.InteractionQueue == null) return false;
            foreach (InteractionInstance i in horse.InteractionQueue.InteractionList)
                if (i != null && !i.Autonomous && i.GetPriority().Level >= InteractionPriorityLevel.UserDirected) return true;
            return false;
        }

        static bool PstBusyHorse(BoxStall stall)
        {
            foreach (Sim h in stall.GetHorseOccupants()) if (h != null && PstLater(true, true, h.IsSleeping, PstOrdered(h))) return true;
            return false;
        }

        public class PstCleanHook
        {
            public bool TestHook(Sim actor, BoxStall target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                bool r = TestOrig(actor, target, isAutonomous, ref tip);
                try
                {
                    if (r && isAutonomous && PstBusyHorse(target) && PstTry("stallsleeper", kPstClean))
                    {
                        PatchCounters()[kPstClean + 1]++;
                        return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPstClean + 2]++; }
                return r;
            }
            public bool TestOrig(Sim actor, BoxStall target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- stallcleanfirst ---------------------------------------------------------------------------------------------

        static IBoxStall PstClean(Sim horse)
        {
            List<IBoxStall> clean = new List<IBoxStall>();
            foreach (BoxStall s in horse.LotHome.GetObjects<BoxStall>()) if (!s.IsDirty && s.GetHorseOccupants().Count == 0) clean.Add(s);
            return clean.Count == 0 ? null : RandomUtil.GetRandomObjectFromList(clean);
        }

        public class PstLeadHook
        {
            public static IBoxStall StallHook(Sim horse)
            {
                IBoxStall r = StallOrig(horse);
                try
                {
                    BoxStall s = r as BoxStall;
                    if (s == null || !PstRefuses(s.IsDirty, horse.HasTrait(TraitNames.PiggyPet)) || !PstTry("stallcleanfirst", kPstLead)) return r;
                    PatchCounters()[kPstLead + 1]++;
                    return PstClean(horse);  // none: the horse is not led anywhere, as when all stalls are taken
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPstLead + 2]++; }
                return r;
            }
            public static IBoxStall StallOrig(Sim horse) { return null; }
        }

        // ---- foalstallhungry ---------------------------------------------------------------------------------------------

        static bool PstFoalAlone(BoxStall stall, Sim foal)
        {
            if (stall == null || foal.BuffManager == null || !foal.BuffManager.HasElement(BuffNames.HungryPet)) return false;
            foreach (Sim h in stall.GetHorseOccupants()) if (h != foal && h.IsFemale && Genealogy.IsParent(h.Genealogy, foal.Genealogy)) return false;  // it can drink from her
            return true;
        }

        public class PstFoalHook
        {
            public float ScoreHook(Sim actor, IGameObject target, PosturePreconditionOptionsData options)
            {
                float r = ScoreOrig(actor, target, options);
                try
                {
                    if (r == 0f && actor != null && actor.IsFoal && PstFoalAlone(((Posture)(object)this).Container as BoxStall, actor) && PstTry("foalstallhungry", kPstFoal))
                    {
                        PatchCounters()[kPstFoal + 1]++;
                        return 1f;  // EA's answer for a very hungry foal
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPstFoal + 2]++; }
                return r;
            }
            public float ScoreOrig(Sim actor, IGameObject target, PosturePreconditionOptionsData options) { return 0f; }
        }
    }
}

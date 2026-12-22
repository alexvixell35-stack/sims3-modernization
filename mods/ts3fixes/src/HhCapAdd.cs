using System;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // hhcapadd (tuning kHhCapAdd, ON by default, EA intent; docs/3802). Four add paths test only part of EA's household cap
    // (8 humans, 6 pets, 10 in all, a pregnancy counting its baby); they now test all of it, with EA's own count.
    //
    // [verified, decompiled] EA's cap is Household.CanAddSpeciesToHousehold(species, n, includePregnancy) (GetNumberOfSimsAndPets:
    // total + n <= 10, humans + n <= 8, pets + n <= 6; a pregnant member counts 2). These paths read only
    // NumActorMembersCountingPregnancy (humans, a pregnancy counting 2) instead:
    //   PhilosopherStone.BindGhost.Definition.Test   `< 8`: a ghost is bound into a household of 7 humans + 3 pets (11 in all)
    //   ForbiddenFruitTree.HarvestPlantSim.Run        `< 8`: the same for a plant-Sim baby
    //   AlienUtils.MaleHaveBabyHome.GetNewBorns       `< 8`, with the pregnant male's baby already counted: a baby that would
    //                                                 make exactly 8 humans goes to the alien household (EA's full-household
    //                                                 branch), one that makes 11 in all is kept
    //   Daycare.JoysOfChildrenSuccess.MakeChild       `>= 10` humans: a daycare parent's household (NPC) adopts a 9th or 10th human
    // Fix: inside exactly those four, the count they read is the one EA's full cap gives. The getter is swapped; it changes
    // its answer only when it is read for one of those four decisions and only when EA's full cap disagrees:
    //   add one (ghost, plant baby, daycare child): allowed = CanAddSpeciesToHousehold(Human, 1, true) and EA's own test;
    //   alien birth (the baby is already counted): allowed = humans <= 8 and humans + pets <= 10 (EA's count).
    // Context: the ghost test and MakeChild are wrapped (no yield inside, the household is set for that call only); the
    // alien birth and the plant baby are recognised by the reading Sim's running interaction (Simulator.CurrentTask), once per
    // interaction (its decision is the first read of the count there [verified, no other read in Pregnancy.HaveBabyHome,
    // AlienUtils or ForbiddenFruitTree]), so no yielding EA method is swapped. Every other read of the count is untouched. Player choices stay: the alien dialog still
    // asks the player when the baby may stay. No cap is raised (8/6/10 are EA's literals).
    //
    // Counters: [36420] would (EA's partial test let it through or refused it against the full cap, switch off), [36421]
    // fixed: refused over the cap, [36422] errors, [36423] fixed: allowed (alien birth that makes exactly 8 humans).
    public static partial class Fixes
    {
        const int kHcaWould = 36420, kHcaRefused = 36421, kHcaErrors = 36422, kHcaAllowed = 36423;
        const int kHcaAddOne = 1, kHcaAlien = 2, kHcaDaycare = 3;
        static Household sHcaCtx;
        static int sHcaMode;
        static Type sHcaAlienT, sHcaFftT;
        static InteractionInstance sHcaLastRi;

        static void ApplyHhCapAdd()
        {
            if (!ShortcutOn("hhcapadd")) return;
            const BindingFlags np = BindingFlags.Public | BindingFlags.NonPublic;
            sHcaAlienT = typeof(AlienUtils.MaleHaveBabyHome);
            sHcaFftT = typeof(ForbiddenFruitTree.HarvestPlantSim);
            Patch(typeof(Household), "get_NumActorMembersCountingPregnancy", Type.EmptyTypes, typeof(HcaCountHook), "CountHook", "CountOrig");
            Type bind = typeof(PhilosopherStone).GetNestedType("BindGhost", np);
            Type def = bind != null ? bind.GetNestedType("Definition", np) : null;
            if (def != null)
                Patch(def, "Test", new Type[] { typeof(Sim), typeof(PhilosopherStone), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(HcaGhostHook), "TestHook", "TestOrig");
            Patch(typeof(Daycare.JoysOfChildrenSuccess), "MakeChild", Type.EmptyTypes, typeof(HcaDaycareHook), "MakeHook", "MakeOrig");
        }

        // Pure (also used by the check). EA's partial test on the count it reads, by mode.
        internal static bool HcaEaAllows(int mode, int count) { return mode == kHcaDaycare ? count < 10 : count < 8; }
        // Pure: EA's full cap. humans / total are EA's GetNumberOfSimsAndPets counts (pregnancy counted).
        internal static bool HcaFullAllows(int mode, int humans, int total)
        {
            return mode == kHcaAlien ? humans <= 8 && total <= 10 : humans + 1 <= 8 && total + 1 <= 10;
        }
        // Pure: the count the decision must read so that EA's own test gives `want`, keeping EA's value when it already does.
        internal static int HcaAnswer(int mode, int ea, bool want)
        {
            if (HcaEaAllows(mode, ea) == want) return ea;
            int edge = mode == kHcaDaycare ? 10 : 8;
            return want ? edge - 1 : edge;
        }

        static int HcaMode(Household h)
        {
            if (sHcaCtx != null)
            {
                if (sHcaCtx != h) return 0;
                sHcaCtx = null;  // the decision is the first read in the wrapped call; later reads (nested EA code) are EA's
                return sHcaMode;
            }
            Sim a = Simulator.GetProxy(Simulator.CurrentTask) != null ? Simulator.GetProxy(Simulator.CurrentTask).Target as Sim : null;
            if (a == null || a.Household != h || a.InteractionQueue == null) return 0;
            InteractionInstance ri = a.InteractionQueue.RunningInteraction;
            if (ri == null || ReferenceEquals(ri, sHcaLastRi)) return 0;
            Type t = ri.GetType();
            int mode = sHcaAlienT != null && sHcaAlienT.IsAssignableFrom(t) ? kHcaAlien : sHcaFftT != null && sHcaFftT.IsAssignableFrom(t) ? kHcaAddOne : 0;
            if (mode != 0) sHcaLastRi = ri;  // the decision is the first read of the count in those interactions; later reads are EA's
            return mode;
        }

        static int HcaAdjust(Household h, int ea)
        {
            int[] c = PatchCounters();
            try
            {
                int mode = HcaMode(h);
                if (mode == 0) return ea;
                int humans, pets;
                h.GetNumberOfSimsAndPets(true, out humans, out pets);
                bool full = HcaFullAllows(mode, humans, humans + pets);
                bool want = mode == kHcaAlien ? full : full && HcaEaAllows(mode, ea);  // an add never gets past EA's own test
                int r = HcaAnswer(mode, ea, want);
                if (r == ea) return ea;
                if (!ShortcutOn("hhcapadd")) { c[kHcaWould]++; return ea; }
                c[want ? kHcaAllowed : kHcaRefused]++;
                return r;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHcaErrors]++; return ea; }
        }

        public static object HhCapAddResult(string what)
        {
            int[] c = PatchCounters();
            string line = "hhcapadd result (switch " + (ShortcutOn("hhcapadd") ? "on" : "off") + "): would " + kHcaWould + "=" + c[kHcaWould]
                + ", fixed " + kHcaRefused + "=" + c[kHcaRefused] + ", errors " + kHcaErrors + "=" + c[kHcaErrors] + ", allowed " + kHcaAllowed + "=" + c[kHcaAllowed];
            if (what == "result") { DiagLine(line); return line; }
            bool rows = !HcaFullAllows(kHcaAddOne, 7, 10) && HcaFullAllows(kHcaAddOne, 7, 9) && !HcaFullAllows(kHcaAddOne, 8, 8)
                && HcaFullAllows(kHcaAlien, 8, 10) && !HcaFullAllows(kHcaAlien, 8, 11) && !HcaFullAllows(kHcaAlien, 9, 9)
                && HcaAnswer(kHcaAddOne, 7, false) == 8 && HcaAnswer(kHcaAddOne, 7, true) == 7 && HcaAnswer(kHcaAlien, 8, true) == 7
                && HcaAnswer(kHcaDaycare, 9, false) == 10 && HcaAnswer(kHcaDaycare, 3, true) == 3;
            return "hhcapadd check: rows=" + rows + "; " + line;
        }

        public class HcaCountHook
        {
            public int CountHook() { int ea = CountOrig(); return HcaAdjust((Household)(object)this, ea); }
            public int CountOrig() { return 0; }
        }
        public class HcaGhostHook
        {
            public bool TestHook(Sim actor, PhilosopherStone target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                Household prev = sHcaCtx; int pm = sHcaMode;
                sHcaCtx = actor != null ? actor.Household : null; sHcaMode = kHcaAddOne;
                try { return TestOrig(actor, target, isAutonomous, ref greyedOutTooltipCallback); }
                finally { sHcaCtx = prev; sHcaMode = pm; }
            }
            public bool TestOrig(Sim actor, PhilosopherStone target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
        public class HcaDaycareHook
        {
            static readonly FieldInfo sParent = typeof(Daycare.JoysOfChildrenSuccess).GetField("mParent", BindingFlags.Instance | BindingFlags.NonPublic);
            public void MakeHook()
            {
                Household prev = sHcaCtx; int pm = sHcaMode;
                try
                {
                    SimDescription d = sParent != null ? SimDescription.Find((ulong)sParent.GetValue(this)) : null;
                    sHcaCtx = d != null ? d.Household : null; sHcaMode = kHcaDaycare;
                }
                catch (Exception) { sHcaCtx = null; }
                try { MakeOrig(); }
                finally { sHcaCtx = prev; sHcaMode = pm; }
            }
            public void MakeOrig() { }
        }
    }
}

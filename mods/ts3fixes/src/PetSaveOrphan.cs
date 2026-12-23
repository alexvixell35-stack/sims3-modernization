using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The children after a pet's rescue that failed (docs/12220). No tuning value changes. [verified, decompiled].
    //
    //   petsaveorphan  [112406-112408] ON: when Death's own step of the rescue fails, the social worker comes for the children
    //
    // While a pet tries to save its owner, EA holds the call for the social worker back. GrimReaperSituation.ClearHarassData makes it
    // up, but for the household of the Sim whose step ended, and Death's own step ends with Death, who has no children.
    public static partial class Fixes
    {
        const int kPsoCall = 112406;
        const BindingFlags kPsoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). PsoDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool PsoTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PsoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool PsoHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static void ApplyPetSaveOrphan()
        {
            if (!ShortcutOn("petsaveorphan")) return;
            Patch(typeof(GrimReaperSituation), "ClearHarassData", new Type[] { typeof(Sim), typeof(float) }, typeof(PsoClearHook), "ClearHook", "ClearOrig");
        }

        // ---- pure rule (also used by the check) --------------------------------------------------------------------------

        // Is EA's held-back call still owed? Not when the Sim lives again, nor when EA asks for the right household itself.
        internal static bool PsoOwed(bool stillDead, bool sameHousehold, bool grownUpLeft, bool childOrPetLeft) { return stillDead && !sameHousehold && !grownUpLeft && childOrPetLeft; }

        static bool PsoCheck(Sim actor, SimDescription dead, Household home)
        {
            if (dead == null || home == null || home.IsSpecialHousehold || home.LotHome == null) return false;
            bool grown = false, small = false;
            foreach (SimDescription d in home.AllSimDescriptions)
            {
                if (d == dead) continue;
                if (d.IsPet || d.ChildOrBelow) small = true;
                else if (d.DeathStyle == SimDescription.DeathType.None || d.IsPlayableGhost) grown = true;
            }
            return PsoOwed(dead.DeathStyle != SimDescription.DeathType.None, actor != null && actor.Household == home, grown, small);
        }

        public class PsoClearHook
        {
            public void ClearHook(Sim actor, float x)
            {
                try
                {
                    Urnstone grave = ((GrimReaperSituation)(object)this).LastGraveCreated;  // EA clears it
                    SimDescription dead = grave == null ? null : grave.DeadSimsDescription;
                    Household home = grave == null ? null : grave.OriginalHousehold;
                    if (PsoCheck(actor, dead, home) && PsoTry("petsaveorphan", kPsoCall))
                    {
                        Urnstone.CheckForAbandonedChildren(dead, home, true);  // the call EA held back
                        PsoDone(true, kPsoCall);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPsoCall + 2]++; }
                ClearOrig(actor, x);
            }
            public void ClearOrig(Sim actor, float x) { }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // toddlerpetcare (tuning kToddlerPetCare, ON by default, restores EA intent; docs/2561).
    //
    // [verified, decompiled ToddlerDaycareChildMonitor] IsCaredFor(childSim) walks childSim.LotCurrent.GetObjectsInRoom<Sim>
    // (every Sim object in the room, pets included) and returns true for any one of the daycare owner's household that is
    // TeenOrAbove within kChildNeglectRadiusMeters. TeenOrAbove tests only the age bits, and adult and elder pets carry
    // Adult / Elder, so the owner's adult dog or cat near the toddler counts as a carer: mTimeLastCaredFor keeps being
    // refreshed and EA's neglect step (kChildNeglectTimeMinutes, "ChildWithdrewDueToNeglect" + TriggerSuspension) never runs.
    // EA's other daycare carer checks use human-only lists (Household.Sims).
    // Fix: when EA's IsCaredFor says true, the hook asks the same question with humans only (EA's loop plus IsHuman) and
    // returns that. EA's values are read at use. The check is a read; the daycare business is the owner's, so this applies
    // to all Sims (not a teleport, a fake or a save change; CLAUDE.md, docs/1024).
    //
    // Counters: [13510] pet-only care not counted, [13511] errors (EA's answer kept),
    //   [14370] would: switch off at run time (hook in), EA counted pet-only care (same read-only room scan as the on path,
    //   which runs only when EA said true, as on).
    // Check: ToddlerPetCareChecks.cs.
    public static partial class Fixes
    {
        const int kTpcPetOnly = 13510, kTpcErrors = 13511, kTpcWould = 14370;
        static readonly Type sTpcMonitor = typeof(Daycare).Assembly.GetType("Sims3.Gameplay.ActiveCareer.ActiveCareers.ToddlerDaycareChildMonitor");
        static readonly FieldInfo sTpcDaycare = typeof(Daycare).Assembly.GetType("Sims3.Gameplay.ActiveCareer.ActiveCareers.DaycareChildMonitor") == null ? null
            : typeof(Daycare).Assembly.GetType("Sims3.Gameplay.ActiveCareer.ActiveCareers.DaycareChildMonitor").GetField("mDaycare", BindingFlags.NonPublic | BindingFlags.Instance);

        static void ApplyToddlerPetCare()
        {
            if (!ShortcutOn("toddlerpetcare")) return;
            if (sTpcMonitor == null || sTpcDaycare == null) { AppliedLog().Add("toddlerpetcare: ToddlerDaycareChildMonitor / mDaycare not found, not patched"); return; }
            Patch(sTpcMonitor, "IsCaredFor", typeof(TpcHook), "IsCaredForHook", "IsCaredForOrig");
        }

        // Pure (also used by the check): does this Sim count as a carer? EA's test plus the human test.
        internal static bool TpcCarer(bool other, bool human, bool sameHousehold, bool teenOrAbove, float distSq, float radiusSq)
        {
            return other && human && sameHousehold && teenOrAbove && distSq < radiusSq;
        }

        // EA's IsCaredFor loop with humans only
        static bool TpcHumanCares(Sim child, Household owner)
        {
            if (child == null || child.LotCurrent == null || owner == null) return false;
            float r = Daycare.kChildNeglectRadiusMeters;
            List<Sim> room = child.LotCurrent.GetObjectsInRoom<Sim>(child.RoomId);
            if (room == null) return false;
            foreach (Sim s in room)
            {
                if (s == null || s.SimDescription == null) continue;
                if (TpcCarer(s != child, s.IsHuman, s.Household == owner, s.SimDescription.TeenOrAbove, (s.Position - child.Position).LengthSqr(), r * r)) return true;
            }
            return false;
        }

        public class TpcHook
        {
            public bool IsCaredForHook(Sim childSim)
            {
                bool ea = IsCaredForOrig(childSim);
                if (!ea) return false;
                try
                {
                    object self = this;
                    Daycare d = sTpcDaycare.GetValue(self) as Daycare;
                    SimDescription od = d == null ? null : d.OwnerDescription;
                    Sim owner = od == null ? null : od.CreatedSim;
                    if (owner == null) return true;
                    if (TpcHumanCares(childSim, owner.Household)) return true;
                    if (!ShortcutOn("toddlerpetcare")) { PatchCounters()[kTpcWould]++; return true; }
                    PatchCounters()[kTpcPetOnly]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTpcErrors]++; }
                return true;
            }
            public bool IsCaredForOrig(Sim childSim) { return false; } // receives ToddlerDaycareChildMonitor.IsCaredFor's original body
        }
    }
}

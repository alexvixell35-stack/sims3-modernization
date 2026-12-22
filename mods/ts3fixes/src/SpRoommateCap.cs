using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // sproommatecap (tuning kSpRoommateCap, ON by default, EA bug; docs/4002).
    //
    // [verified, decompiled AddRoommate] The story action AddRoommate picks a household on a dorm (University worlds) or
    // apartment lot, and Execute adds a new young adult to it with Household.Add, which enforces no size cap. Neither the
    // constructor nor IsValid (only "spec and lot set") asks EA's Household.CanAddSpeciesToHousehold(Human), the 8-human /
    // 10-member rule every other path that adds a Sim uses (RoommateManager stops at 8 too). Repeated roommate actions
    // can therefore push an NPC apartment household past EA's caps. The constructor's household test also reads
    // "(University && dorm && not active) || apartment" (operator precedence): the active household's apartment is a
    // candidate, while the siblings KillRoommate and RemoveRoommate exclude the active household on both branches.
    // sprecheck (docs/588 §11, ON) already keeps such an action from executing; the candidate still takes a slot in the
    // round's scoring.
    // Fix: AddRoommate.IsValid (EA's answer first) also refuses an action whose household is the active or travel household,
    // is at EA's cap (CanAddSpeciesToHousehold(Human), EA's own rule, unchanged), or no longer lives on the chosen lot; and,
    // on the new-household path, a lot someone moved onto since. TryOneAction calls IsValid while scoring and again right
    // before Execute, so a refused action is neither scored nor run. EA's caps are enforced, never raised.
    //
    // Counters: [37620] would (a refusal reason seen with the runtime switch off: EA's true kept), [37621] refused: active or
    // travel household, [37622] refused: household at EA's cap, [37623] refused: lot changed, [37624] errors (EA's answer).
    // Check: SpRoommateCapChecks.cs.
    public static partial class Fixes
    {
        const int kRcpWould = 37620, kRcpPlayed = 37621, kRcpCap = 37622, kRcpLot = 37623, kRcpErrors = 37624;
        const BindingFlags kRcpAll = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Type sRcpType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.AddRoommate");
        static readonly FieldInfo sRcpHh = sRcpType == null ? null : sRcpType.GetField("mHousehold", kRcpAll);
        static readonly FieldInfo sRcpLot = sRcpType == null ? null : sRcpType.GetField("mLot", kRcpAll);

        static void ApplySpRoommateCap()
        {
            if (!ShortcutOn("sproommatecap")) return;
            if (sRcpHh == null || sRcpLot == null) { AppliedLog().Add("sproommatecap: not found: AddRoommate.mHousehold / mLot"); return; }
            Patch(sRcpType, "IsValid", null, typeof(RcpHook), "ValidHook", "ValidOrig");
        }

        // Pure: why the action must not run. 0 = it may (EA's answer stands), 1 = active or travel household,
        // 2 = household at EA's cap, 3 = the lot changed (household moved, or the empty lot was taken).
        internal static int RcpRefuse(bool hasHousehold, bool played, bool canAddHuman, bool homeIsLot, bool lotTaken)
        {
            if (hasHousehold)
            {
                if (played) return 1;
                if (!canAddHuman) return 2;
                return homeIsLot ? 0 : 3;
            }
            return lotTaken ? 3 : 0;
        }

        // The reason for this action, read from EA's fields (EA's own cap rule).
        internal static int RcpReason(object action)
        {
            Household h = sRcpHh.GetValue(action) as Household;
            Lot lot = sRcpLot.GetValue(action) as Lot;
            if (h == null) return RcpRefuse(false, false, true, true, lot != null && lot.Household != null);
            bool played = h.IsActive || h == GameStates.TravelHousehold;
            return RcpRefuse(true, played, played || h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human), h.LotHome == lot, false);
        }

        public class RcpHook
        {
            public bool ValidHook()
            {
                bool ea = ValidOrig();
                if (!ea) return false;
                int[] c = PatchCounters();
                try
                {
                    int why = RcpReason(this);
                    if (why == 0) return true;
                    if (!ShortcutOn("sproommatecap")) { c[kRcpWould]++; return true; } // switch flipped off after load: EA's answer kept
                    c[why == 1 ? kRcpPlayed : why == 2 ? kRcpCap : kRcpLot]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRcpErrors]++; }
                return true;
            }
            public bool ValidOrig() { return false; } // the original
        }
    }
}

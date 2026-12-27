using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // insulttextfoe, phonenodial (docs/12547, both on by default: EA bug fixes). [read in decompiled Phone.Call.CallDefinition.Test,
    // GetAllValidCallees, GetAllValidTextees, SendTextBase.GetDialBehavior, SendInsultText]
    // insulttextfoe: every text takes the friendly chat's lower limit (liking -25), the insult text too, so a Sim on his own insults a
    //   random friend or partner and never a real enemy. Fix: on his own he insults only somebody he dislikes (liking below 0, no lower
    //   limit). The player's picker for the insult text loses the lower limit and is EA's otherwise.
    // phonenodial: the autonomous test takes any Sim who can be called; the target list then wants the liking limit and leaves the
    //   active household out. With nobody left the Sim takes the phone out and puts it away. Fix: the test asks the same.
    // Hooks: Phone.TestPerPhone and PhoneCell's override (the first step of the test; the test itself sits in a generic class, which we
    // do not swap) and GetAllValidTextees, stacked on phonelistfast's hook (docs/3608).
    // insulttextfoe [120526] would, [120527] fixed, [120528] errors; phonenodial [120529] would, [120530] fixed, [120531] errors
    public static partial class Fixes
    {
        const int kItxWould = 120526, kPndWould = 120529;
        static readonly Type sItxChat = ItxDef(typeof(Phone).GetNestedType("CallChat", BindingFlags.Public | BindingFlags.NonPublic));
        static readonly Type sItxChatText = ItxDef(typeof(Phone.SendChatText)), sItxInsult = ItxDef(typeof(Phone.SendInsultText)), sItxAdmirer = ItxDef(typeof(Phone.SendSecretAdmirerText));

        static readonly FieldInfo sItxLeastField = typeof(Phone).GetField("kLTRThresholdForChatMin", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static float sItxLeast = float.NaN;  // EA's limit for a chat, read at the first test (the tunings are in by then)

        static Type ItxDef(Type t) { return t == null ? null : t.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic); }

        // from ApplyTuned, after ApplyPhoneListFast
        static void ApplyInsultText()
        {
            bool foe = ShortcutOn("insulttextfoe"), dial = ShortcutOn("phonenodial");
            if (!foe && !dial) return;
            if (sItxChat == null || sItxChatText == null || sItxInsult == null || sItxAdmirer == null || sItxLeastField == null) { AppliedLog().Add("insulttextfoe, phonenodial: not found: a Definition of the phone's calls and texts, or kLTRThresholdForChatMin"); return; }
            Patch(typeof(Phone), "TestPerPhone", typeof(ItxPhoneHook), "PerPhoneHook", "PerPhoneOrig");
            Patch(typeof(PhoneCell), "TestPerPhone", typeof(ItxCellHook), "PerPhoneHook", "PerPhoneOrig");
            if (foe) Patch(typeof(Phone.Call), "GetAllValidTextees", typeof(ItxListHook), "TexteesHook", "TexteesOrig");
        }

        // Pure: the liking a target needs. An insult goes to the disliked, everything else keeps EA's limit and EA's Party Animal exception.
        internal static bool ItxLiking(bool foe, float liking, float least, bool anyLiking)
        {
            return foe ? liking < 0f : anyLiking || liking >= least;
        }

        // The Sim has a target for this call or text; ends at the first one. Reads only.
        static bool ItxHasTarget(Sim a, Type def, bool foe)
        {
            SimDescription me = a.SimDescription;
            if (float.IsNaN(sItxLeast)) sItxLeast = (float)sItxLeastField.GetValue(null);
            bool any = a.TraitManager.HasElement(TraitNames.PartyAnimal) || (def == sItxChat && a.BuffManager.HasElement(BuffNames.Blizzard));
            foreach (Relationship r in a.SocialComponent.Relationships)
            {
                if (!ItxLiking(foe, r.LTR.Liking, sItxLeast, any)) continue;
                SimDescription d = r.GetOtherSimDescription(me);
                if (d == null || d.Household == null || d.Household.IsActive || d.Household.IsPreviousTravelerHousehold) continue;
                if (def == sItxAdmirer ? !Phone.SendSecretAdmirerText.SimCanTextWithActor(a, d, false) : def != sItxChat && !Phone.SendTextBase.SimCanTextWithActor(a, d, false)) continue;
                if (Phone.Call.CanCallSim(me, d, true, false, false)) return true;
            }
            return false;
        }

        // The walk of EA's own autonomous test
        static bool ItxEaPasses(Sim a)
        {
            foreach (Relationship r in a.SocialComponent.Relationships)
                if (Phone.Call.CanCallSim(a.SimDescription, r.GetOtherSimDescription(a.SimDescription), true, false, false)) return true;
            return false;
        }

        // True: nobody to call or text, the test says no. The answer is the same on the worker (AutShadow), which does not count.
        static bool ItxRefuse(ref InteractionInstanceParameters p)
        {
            if (!p.Autonomous || p.InteractionDefinition == null) return false;
            Type def = p.InteractionDefinition.GetType();
            if (def != sItxInsult && def != sItxChatText && def != sItxChat && def != sItxAdmirer) return false;
            int slot = kPndWould;
            try
            {
                Sim a = p.Actor as Sim;
                if (a == null || a.LotCurrent == null || a.LotCurrent.IsWorldLot || a.SocialComponent == null) return false;
                float hour = SimClock.HoursPassedOfDay;
                if (hour < PhoneService.HourItsTooEarlyToCall || hour >= PhoneService.HourItsTooLateToCall) return false;  // EA's test says no by itself
                bool foeOn = ShortcutOn("insulttextfoe"), dialOn = ShortcutOn("phonenodial"), foe = def == sItxInsult && foeOn;
                if (foe) slot = kItxWould;
                if (def == sItxInsult && (foeOn || !dialOn) && !ItxHasTarget(a, def, true))
                {
                    slot = kItxWould;
                    if (!OnWorker() && ItxEaPasses(a)) PatchCounters()[foeOn ? slot + 1 : slot]++;
                    if (foeOn) return true;
                }
                if (foe || ItxHasTarget(a, def, false)) return false;
                slot = kPndWould;
                if (!OnWorker() && ItxEaPasses(a)) PatchCounters()[dialOn ? slot + 1 : slot]++;
                return dialOn;
            }
            catch (ResetException) { throw; }
            catch (Exception) { if (!OnWorker()) PatchCounters()[slot + 2]++; return false; }
        }

        // Autonomous insult: only the disliked stay, with the conditions of the test (no housemate, nobody on the same lot).
        static List<PhoneSimPicker.SimPickerInfo> ItxFoes(Sim actor, List<PhoneSimPicker.SimPickerInfo> all)
        {
            List<PhoneSimPicker.SimPickerInfo> foes = new List<PhoneSimPicker.SimPickerInfo>();
            foreach (PhoneSimPicker.SimPickerInfo i in all)
            {
                SimDescription d = i.SimDescription as SimDescription;
                if (d != null && ItxLiking(true, i.RelationShip, 0f, false) && Phone.Call.CanCallSim(actor.SimDescription, d, true, false, false)) foes.Add(i);
            }
            return foes;
        }

        public class ItxPhoneHook
        {
            public InteractionTestResult PerPhoneHook(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                InteractionTestResult r = PerPhoneOrig(ref parameters, ref greyedOutTooltipCallback);
                return r == InteractionTestResult.Pass && ItxRefuse(ref parameters) ? InteractionTestResult.GenericFail : r;
            }
            public InteractionTestResult PerPhoneOrig(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return InteractionTestResult.Pass; } // receives Phone.TestPerPhone
        }

        public class ItxCellHook
        {
            public InteractionTestResult PerPhoneHook(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                InteractionTestResult r = PerPhoneOrig(ref parameters, ref greyedOutTooltipCallback);
                return r == InteractionTestResult.Pass && ItxRefuse(ref parameters) ? InteractionTestResult.GenericFail : r;
            }
            public InteractionTestResult PerPhoneOrig(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return InteractionTestResult.Pass; } // receives PhoneCell.TestPerPhone
        }

        public class ItxListHook
        {
            public static List<PhoneSimPicker.SimPickerInfo> TexteesHook(Sim actor, float ltrThreshold, bool bIsAutonomous)
            {
                if (actor == null || !(actor.CurrentInteraction is Phone.SendInsultText)) return TexteesOrig(actor, ltrThreshold, bIsAutonomous);
                bool on = ShortcutOn("insulttextfoe");
                List<PhoneSimPicker.SimPickerInfo> all = TexteesOrig(actor, on ? float.MinValue : ltrThreshold, bIsAutonomous);  // the player's picker: only the lower limit goes
                if (!bIsAutonomous || all == null) return all;
                try
                {
                    List<PhoneSimPicker.SimPickerInfo> foes = ItxFoes(actor, all);
                    if (foes.Count != all.Count) PatchCounters()[on ? kItxWould + 1 : kItxWould]++;
                    return on ? foes : all;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kItxWould + 2]++; return on ? new List<PhoneSimPicker.SimPickerInfo>() : all; }  // no target: the Sim puts the phone away
            }
            public static List<PhoneSimPicker.SimPickerInfo> TexteesOrig(Sim actor, float ltrThreshold, bool bIsAutonomous) { return null; } // receives the body of phonelistfast's hook, or EA's
        }
    }
}

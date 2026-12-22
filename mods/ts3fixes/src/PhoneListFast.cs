using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Controllers;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // phonelistfast / partyinviteeset (tunings kPhoneListFast / kPartyInviteeSet, ON by default, performance; docs/3608).
    //
    // [verified, decompiled Phone.Call.GetAllValidCallees (8-argument overload), GetAllValidTextees, GetAppropriateCallers,
    // GetAllValidInviteesForPartyAlreadyCreated, HostedSituation.InvitedGuests]
    // phonelistfast: the phone's callee, textee and random-caller lists walk every Sim of every household in town and run
    //   Call.CanCallSim (free-vacation lookup, CelebrityManager.CanSocialize, distance, tourist head test; the textee list
    //   first runs SendTextBase.SimCanTextWithActor) before the dictionary lookup Relationship.Get(..., false), and only Sims
    //   with a relationship can pass. GetAllValidCallees and GetAllValidTextees also de-duplicate with a scan of the result
    //   list per row (O(K^2)), though a SimDescription sits in one household only. They run for every phone picker, every
    //   autonomous call or text and, for GetAppropriateCallers, up to once per household Sim on each random-call attempt.
    //   Fix: the same walk and the same tests in EA's order, except that Relationship.Get runs first (no relationship ->
    //   skipped, exactly as EA's later test skips it) and the de-duplication uses a dictionary. Same rows, same order.
    // partyinviteeset: the "invite more guests" list calls party.InvitedGuests() (a fresh copy of the guest list) once per
    //   candidate row and compares every guest, then List.Remove per match (K x G). Fix: one copy into a dictionary; the rows
    //   that are not guests are kept in EA's order.
    // Nothing else changes: no tuning, no Sim, no player order.
    //
    // Counters: phonelistfast [35280] would (lists built EA's way, runtime switch off), [35281] lists built relationship
    // first, [35282] CanCallSim / SimCanTextWithActor runs skipped, [35283] errors; partyinviteeset [35290] would (switch
    // off), [35291] lists built with one guest set, [35292] InvitedGuests copies saved, [35293] errors.
    public static partial class Fixes
    {
        const int kPlfWould = 35280, kPlfFixed = 35281, kPlfSkipped = 35282, kPlfErrors = 35283;
        const int kPisWould = 35290, kPisFixed = 35291, kPisSaved = 35292, kPisErrors = 35293;
        const BindingFlags kPlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly MethodInfo sPlfBasicInfo = typeof(Phone.Call).GetMethod("CreateBasicPickerInfo", kPlfAll, null, new Type[] { typeof(SimDescription), typeof(SimDescription) }, null);

        static readonly Type[] sPlfCalleesArgs = { typeof(Sim), typeof(float), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) };

        static void ApplyPhoneListFast()
        {
            if (ShortcutOn("phonelistfast"))
            {
                if (sPlfBasicInfo == null) AppliedLog().Add("phonelistfast: Phone.Call.CreateBasicPickerInfo not found, not patched");
                else
                {
                    Patch(typeof(Phone.Call), "GetAllValidCallees", sPlfCalleesArgs, typeof(PhoneListFastHook), "CalleesHook", "CalleesOrig");
                    Patch(typeof(Phone.Call), "GetAllValidTextees", typeof(PhoneListFastHook), "TexteesHook", "TexteesOrig");
                    Patch(typeof(Phone.Call), "GetAppropriateCallers", typeof(PhoneListFastHook), "CallersHook", "CallersOrig");
                }
            }
            if (ShortcutOn("partyinviteeset"))
                Patch(typeof(Phone.Call), "GetAllValidInviteesForPartyAlreadyCreated", typeof(PhoneListFastHook), "InviteesHook", "InviteesOrig");
        }

        static PhoneSimPicker.SimPickerInfo PlfInfo(SimDescription actor, SimDescription other)
        {
            return (PhoneSimPicker.SimPickerInfo)sPlfBasicInfo.Invoke(null, new object[] { actor, other });
        }

        // EA's GetAllValidCallees (8 arguments), Relationship.Get first, dictionary de-duplication.
        internal static List<PhoneSimPicker.SimPickerInfo> PlfCallees(Sim actor, float ltrThreshold, bool bIsAutonomous, bool bAllowSameLot, bool checkValidForDate, bool prankCall, bool allowBoardingSchoolSims, bool allowAlienHousehold, ref int skipped)
        {
            List<PhoneSimPicker.SimPickerInfo> list = new List<PhoneSimPicker.SimPickerInfo>();
            Dictionary<object, bool> added = new Dictionary<object, bool>();
            SimDescription me = actor.SimDescription;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h.IsPreviousTravelerHousehold || (bIsAutonomous && h.IsActive) || (h.IsAlienHousehold && !allowAlienHousehold)) continue;
                foreach (SimDescription d in h.SimDescriptions)
                {
                    bool flag = false;
                    if (actor.Household == h)
                    {
                        if (allowBoardingSchoolSims && d.IsEnrolledInBoardingSchool() && d.CreatedSim == null) flag = true;
                        else if (!bAllowSameLot || !Household.RoommateManager.IsNPCRoommate(d)) continue;
                    }
                    if (prankCall && d.TeenOrBelow) continue;
                    Relationship rel = Relationship.Get(d, me, false);
                    if (rel == null) { skipped++; continue; }  // EA would run CanCallSim first, then skip it here
                    if (!Phone.Call.CanCallSim(me, d, bIsAutonomous, bAllowSameLot, false, flag, false)) continue;
                    if ((prankCall || (!flag && !(rel.LTR.Liking >= ltrThreshold) && !actor.TraitManager.HasElement(TraitNames.PartyAnimal) && !actor.BuffManager.HasElement(BuffNames.Blizzard))
                        || (checkValidForDate && !GroupingSituation.CanGoOnDate(me, d))) && (!prankCall || !rel.STC.IsPositive)) continue;
                    PhoneSimPicker.SimPickerInfo item = PlfInfo(me, d);
                    object key = item.SimDescription;
                    if (key != null && added.ContainsKey(key)) continue;
                    if (key != null) added[key] = true;
                    list.Add(item);
                }
            }
            return list;
        }

        // EA's GetAllValidTextees, Relationship.Get first, dictionary de-duplication.
        internal static List<PhoneSimPicker.SimPickerInfo> PlfTextees(Sim actor, float ltrThreshold, bool bIsAutonomous, ref int skipped)
        {
            List<PhoneSimPicker.SimPickerInfo> list = new List<PhoneSimPicker.SimPickerInfo>();
            Phone.SendTextBase stb = actor.CurrentInteraction as Phone.SendTextBase;
            if (stb == null) return list;
            Dictionary<SimDescription, bool> added = new Dictionary<SimDescription, bool>();
            SimDescription me = actor.SimDescription;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h.IsPreviousTravelerHousehold || (bIsAutonomous && h.IsActive)) continue;
                foreach (SimDescription member in h.SimDescriptions)
                {
                    Relationship rel = Relationship.Get(member, me, false);
                    if (rel == null) { skipped++; continue; }
                    if (!stb.SimCanTextWithActor(member)) continue;
                    bool flag = actor.Household == h && member.IsEnrolledInBoardingSchool() && member.CreatedSim == null;
                    if ((!(rel.LTR.Liking < ltrThreshold) || flag || actor.TraitManager.HasElement(TraitNames.PartyAnimal))
                        && Phone.Call.CanCallSim(me, member, bIsAutonomous, true, false, flag, false, true) && !added.ContainsKey(member))
                    {
                        added[member] = true;
                        list.Add(PlfInfo(me, member));
                    }
                }
            }
            return list;
        }

        // EA's GetAppropriateCallers, Relationship.Get first.
        internal static ArrayList PlfCallers(Sim actor, float ltrThreshold, bool forBoardingSchoolCall, ref int skipped)
        {
            ArrayList list = new ArrayList();
            if (TombRoomManager.IsObjectInATombRoom(actor)) return list;
            SimDescription me = actor.SimDescription;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h.IsPreviousTravelerHousehold || (h == actor.Household && !forBoardingSchoolCall)) continue;
                foreach (SimDescription d in h.SimDescriptions)
                {
                    Relationship rel = Relationship.Get(d, me, false);
                    if (rel == null) { skipped++; continue; }
                    if (Phone.Call.CanCallSim(d, me, true, false, forBoardingSchoolCall) && rel.LTR.Liking > ltrThreshold) list.Add(d);
                }
            }
            return list;
        }

        // EA's GetAllValidInviteesForPartyAlreadyCreated with one copy of the guest list in a dictionary.
        internal static List<PhoneSimPicker.SimPickerInfo> PisInvitees(List<PhoneSimPicker.SimPickerInfo> all, List<SimDescription> guests)
        {
            Dictionary<object, bool> g = new Dictionary<object, bool>();
            if (guests != null) foreach (SimDescription d in guests) if (d != null) g[d] = true;
            List<PhoneSimPicker.SimPickerInfo> list = new List<PhoneSimPicker.SimPickerInfo>(all.Count);
            foreach (PhoneSimPicker.SimPickerInfo info in all)
                if (info.SimDescription == null || !g.ContainsKey(info.SimDescription)) list.Add(info);
            return list;
        }

        public class PhoneListFastHook
        {
            public static List<PhoneSimPicker.SimPickerInfo> CalleesHook(Sim actor, float ltrThreshold, bool bIsAutonomous, bool bAllowSameLot, bool checkValidForDate, bool prankCall, bool allowBoardingSchoolSims, bool allowAlienHousehold)
            {
                if (actor != null && actor.SimDescription != null)
                {
                    if (!ShortcutOn("phonelistfast")) PatchCounters()[kPlfWould]++;
                    else
                    {
                        try
                        {
                            int skipped = 0;
                            List<PhoneSimPicker.SimPickerInfo> r = PlfCallees(actor, ltrThreshold, bIsAutonomous, bAllowSameLot, checkValidForDate, prankCall, allowBoardingSchoolSims, allowAlienHousehold, ref skipped);
                            PatchCounters()[kPlfFixed]++; PatchCounters()[kPlfSkipped] += skipped;
                            return r;
                        }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kPlfErrors]++; }
                    }
                }
                return CalleesOrig(actor, ltrThreshold, bIsAutonomous, bAllowSameLot, checkValidForDate, prankCall, allowBoardingSchoolSims, allowAlienHousehold);
            }
            public static List<PhoneSimPicker.SimPickerInfo> CalleesOrig(Sim actor, float ltrThreshold, bool bIsAutonomous, bool bAllowSameLot, bool checkValidForDate, bool prankCall, bool allowBoardingSchoolSims, bool allowAlienHousehold) { return null; } // the original

            public static List<PhoneSimPicker.SimPickerInfo> TexteesHook(Sim actor, float ltrThreshold, bool bIsAutonomous)
            {
                if (actor != null && actor.SimDescription != null)
                {
                    if (!ShortcutOn("phonelistfast")) PatchCounters()[kPlfWould]++;
                    else
                    {
                        try
                        {
                            int skipped = 0;
                            List<PhoneSimPicker.SimPickerInfo> r = PlfTextees(actor, ltrThreshold, bIsAutonomous, ref skipped);
                            PatchCounters()[kPlfFixed]++; PatchCounters()[kPlfSkipped] += skipped;
                            return r;
                        }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kPlfErrors]++; }
                    }
                }
                return TexteesOrig(actor, ltrThreshold, bIsAutonomous);
            }
            public static List<PhoneSimPicker.SimPickerInfo> TexteesOrig(Sim actor, float ltrThreshold, bool bIsAutonomous) { return null; } // the original

            public static ArrayList CallersHook(Sim actor, float ltrThreshold, bool forBoardingSchoolCall)
            {
                if (actor != null && actor.SimDescription != null)
                {
                    if (!ShortcutOn("phonelistfast")) PatchCounters()[kPlfWould]++;
                    else
                    {
                        try
                        {
                            int skipped = 0;
                            ArrayList r = PlfCallers(actor, ltrThreshold, forBoardingSchoolCall, ref skipped);
                            PatchCounters()[kPlfFixed]++; PatchCounters()[kPlfSkipped] += skipped;
                            return r;
                        }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kPlfErrors]++; }
                    }
                }
                return CallersOrig(actor, ltrThreshold, forBoardingSchoolCall);
            }
            public static ArrayList CallersOrig(Sim actor, float ltrThreshold, bool forBoardingSchoolCall) { return null; } // the original

            public static List<PhoneSimPicker.SimPickerInfo> InviteesHook(Party party, Sim actor, float ltrThreshold, bool bIsAutonomous)
            {
                if (party != null && actor != null)
                {
                    if (!ShortcutOn("partyinviteeset")) PatchCounters()[kPisWould]++;
                    else
                    {
                        try
                        {
                            List<PhoneSimPicker.SimPickerInfo> all = Phone.Call.GetAllValidCalleesForParty(actor, ltrThreshold, bIsAutonomous);
                            List<PhoneSimPicker.SimPickerInfo> r = PisInvitees(all, party.InvitedGuests());
                            PatchCounters()[kPisFixed]++;
                            PatchCounters()[kPisSaved] += Math.Max(0, all.Count - 1);
                            return r;
                        }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kPisErrors]++; }
                    }
                }
                return InviteesOrig(party, actor, ltrThreshold, bIsAutonomous);
            }
            public static List<PhoneSimPicker.SimPickerInfo> InviteesOrig(Party party, Sim actor, float ltrThreshold, bool bIsAutonomous) { return null; } // the original
        }

        // PhoneListFastCheck result: the phonelistfast counter line. PartyInviteeSetCheck result: the partyinviteeset line.
        public static object PhoneListFastCheck(string what)
        {
            int[] c = PatchCounters();
            if (what != "result") return "phonelistfast <result>";
            string line = "phonelistfast result (switch " + (ShortcutOn("phonelistfast") ? "on" : "off") + "): would 35280=" + c[kPlfWould]
                + ", fixed 35281=" + c[kPlfFixed] + ", skipped 35282=" + c[kPlfSkipped] + ", errors 35283=" + c[kPlfErrors];
            DiagLine(line);
            return line;
        }

        public static object PartyInviteeSetCheck(string what)
        {
            int[] c = PatchCounters();
            if (what != "result") return "partyinviteeset <result>";
            string line = "partyinviteeset result (switch " + (ShortcutOn("partyinviteeset") ? "on" : "off") + "): would 35290=" + c[kPisWould]
                + ", fixed 35291=" + c[kPisFixed] + ", saved 35292=" + c[kPisSaved] + ", errors 35293=" + c[kPisErrors];
            DiagLine(line);
            return line;
        }
    }
}

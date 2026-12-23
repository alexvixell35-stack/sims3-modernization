using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // SimFests, NPC performers, the proprietor's juice, and group tickets (docs/8605). Four switches, all ON by default. No
    // tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   proprietorjuice   [73150-73152] juice from the proprietor fulfils its wishes, and tipping protects from a bad glass
    //   grouptickets      [73153-73155] everybody in a group pays the ticket price that is their own
    //   simfestcrowd      [73156-73158] a SimFest gets an audience of the tuned size
    //   performerjobs     [73159-73161] townies do not lose their job when an NPC performer is needed
    public static partial class Fixes
    {
        const int kSfsJuice = 73150, kSfsTicket = 73153, kSfsCrowd = 73156, kSfsJobs = 73159;
        const BindingFlags kSfsAll1751 = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SfsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SfsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SfsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SfsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sSfsGroup = typeof(ShowVenue).GetNestedType("AttendShowWithGroup", kSfsAll1751);
        static readonly Type sSfsGroupDef = sSfsGroup != null ? sSfsGroup.GetNestedType("AttendShowWithGroupDefinition", kSfsAll1751) : null;
        static readonly FieldInfo sSfsStart = typeof(ShowStage).GetField("mSimFestStartAlarm", kSfsAll1751);

        static void ApplyShowFest()
        {
            if (ShortcutOn("proprietorjuice"))
                Patch(typeof(BarAdvanced.WaitForOrderedDrink), "Run", Type.EmptyTypes, typeof(SfsDrinkHook), "RunHook", "RunOrig");
            if (ShortcutOn("grouptickets") && SfsHave("grouptickets", sSfsGroup, "ShowVenue+AttendShowWithGroup") && SfsHave("grouptickets", sSfsGroupDef, "AttendShowWithGroup+AttendShowWithGroupDefinition"))
            {
                Patch(typeof(ShowVenue), "CalculateShowPrice", new Type[] { typeof(Sim) }, typeof(SfsPriceHook), "PriceHook", "PriceOrig");
                Patch(sSfsGroup, "InRabbitholePreLoop", new Type[] { typeof(bool) }, typeof(SfsPayHook), "PayHook", "PayOrig");
                Patch(sSfsGroup, "GetInteractionNameShared", new Type[] { typeof(Sim), typeof(ShowVenue), typeof(Sims3.Gameplay.Autonomy.InteractionObjectPair) }, typeof(SfsNameHook), "NameHook", "NameOrig");
                Patch(sSfsGroupDef, "Test", new Type[] { typeof(Sim), typeof(ShowVenue), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(SfsTestHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("simfestcrowd") && SfsHave("simfestcrowd", sSfsStart, "ShowStage.mSimFestStartAlarm"))
                Patch(typeof(ShowStage), "PullAudienceToLot", new Type[] { typeof(int) }, typeof(SfsCrowdHook), "PullHook", "PullOrig");
            if (ShortcutOn("performerjobs"))
            {
                Patch(typeof(ShowStage), "CreateAnNPCPerformer", Type.EmptyTypes, typeof(SfsStageHook), "MakeHook", "MakeOrig");
                Patch(typeof(ShowStage), "ValidPerformer", new Type[] { typeof(SimDescription) }, typeof(SfsStageHook), "ValidHook", "ValidOrig");
                Patch(typeof(NPCShowManager), "GetRandomNPC", new Type[] { typeof(Sim).MakeByRefType(), typeof(Lot).MakeByRefType(), typeof(bool), typeof(bool) }, typeof(SfsTownHook), "PickHook", "PickOrig");
                Patch(typeof(NPCShowManager), "BasicNPCTest", new Type[] { typeof(SimDescription) }, typeof(SfsTownHook), "BasicHook", "BasicOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Whom to take: performers who fit, else Sims without a job, else everybody as in EA's code.
        internal static int SfsWhom(int performers, int jobless) { return performers > 0 ? 0 : jobless > 0 ? 1 : 2; }

        // How many more than EA asks for: the host is no guest, and performers on the lot were taken off already.
        internal static int SfsMore(bool hostHere, bool setup, int performersHere) { return (hostHere ? 1 : 0) + (setup ? performersHere : 0); }

        // ---- proprietorjuice -----------------------------------------------------------------------------------------------

        public class SfsDrinkHook
        {
            public bool RunHook()
            {
                Proprietor host = null;
                Sim me = null, buyer = null;
                bool ordered = false;
                try
                {
                    BarAdvanced.WaitForOrderedDrink i = (BarAdvanced.WaitForOrderedDrink)(object)this;
                    me = i.Actor;
                    host = i.Target != null && i.Target.SimDescription != null ? i.Target.SimDescription.AssignedRole as Proprietor : null;
                    if (host != null) foreach (Proprietor.CustomerList c in host.Customers) if (c != null && c.mCustomer == me) { ordered = true; buyer = c.mDrinkBoughtForBy; break; }  // the entry is gone after the delivery
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfsJuice + 2]++; }
                bool r = RunOrig();
                try { if (r && ordered && SfsTry("proprietorjuice", kSfsJuice)) SfsServed(host, me, buyer); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfsJuice + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // What EA's old delivery did after a glass was handed over; the new one, which goes through the bar, left it out.
        static void SfsServed(Proprietor host, Sim me, Sim buyer)
        {
            Bar.Glass g = me.GetObjectInRightHand() as Bar.Glass;
            if (!host.SimsWhoHaveGotTipTNS.Contains(me)) { me.ShowTNSIfSelectable(TNSNames.ProprietorTipTNS); host.SimsWhoHaveGotTipTNS.Add(me); }
            if (g != null && g.IsBadDrink && !host.SimsWhoMayGetABadDrink.Contains(me)) g.IsBadDrink = false;  // first glass, or tipped
            if (g != null && g.IsBadDrink) me.BuffManager.AddElement(BuffNames.TastesLikeDeath, Origin.FromOrderingDrinksFromProprietor);
            else if (Household.ActiveHousehold == me.Household && !host.SimsWhoMayGetABadDrink.Contains(me)) host.SimsWhoMayGetABadDrink.Add(me);
            if (buyer == null) EventTracker.SendEvent(EventTypeId.kOrderAJuiceFromProprietor, me);
            else if (buyer != me && host.EventTypeToThrow == EventTypeId.kOrderAJuiceForSimFromPropreitor)
            {
                EventTracker.SendEvent(EventTypeId.kOrderAJuiceForSimFromPropreitor, buyer, me);
                host.EventTypeToThrow = EventTypeId.kEventNone;
            }
            SfsDone(host.SimsWhoHaveGotTipTNS.Contains(me), kSfsJuice);
        }

        // ---- grouptickets --------------------------------------------------------------------------------------------------

        static Sim sSfsLeader;
        static int sSfsSum;
        static bool sSfsGiven;

        // Works out what this group costs its leader's household. EA asks for the leader's price once per member.
        static bool SfsOpen(Sim a, ShowVenue v, bool withoutRoommates)
        {
            sSfsLeader = null;
            GroupingSituation s = a != null && v != null ? a.GetSituationOfType<GroupingSituation>() : null;
            if (s == null) return false;
            int sum = 0, flat = 0, own = v.CalculateShowPrice(a);
            foreach (Sim m in s.Participants)
            {
                if (m == null || m.Household != a.Household || (withoutRoommates && Household.RoommateManager.IsNPCRoommate(m))) continue;
                sum += v.CalculateShowPrice(m);
                flat += own;
            }
            if (sum == flat || !SfsTry("grouptickets", kSfsTicket)) return false;
            sSfsLeader = a; sSfsSum = sum; sSfsGiven = false;
            return true;
        }

        static void SfsClose(bool on) { if (!on) return; sSfsLeader = null; SfsDone(sSfsGiven, kSfsTicket); }

        public class SfsPriceHook
        {
            public int PriceHook(Sim a)
            {
                if (sSfsLeader == null || a != sSfsLeader) return PriceOrig(a);
                if (sSfsGiven) return 0;  // the whole sum was given with the first question
                sSfsGiven = true;
                return sSfsSum;
            }
            public int PriceOrig(Sim a) { return 0; }
        }

        public class SfsPayHook
        {
            public bool PayHook(bool isReviewing)
            {
                bool on = false;
                try { InteractionInstance i = (InteractionInstance)(object)this; on = SfsOpen(i.InstanceActor, i.Target as ShowVenue, true); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfsTicket + 2]++; }
                try { return PayOrig(isReviewing); }
                finally { SfsClose(on); }
            }
            public bool PayOrig(bool isReviewing) { return false; }
        }

        public class SfsNameHook
        {
            public static string NameHook(Sim a, ShowVenue target, Sims3.Gameplay.Autonomy.InteractionObjectPair interaction)
            {
                bool on = false;
                try { on = SfsOpen(a, target, false); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfsTicket + 2]++; }
                try { return NameOrig(a, target, interaction); }
                finally { SfsClose(on); }
            }
            public static string NameOrig(Sim a, ShowVenue target, Sims3.Gameplay.Autonomy.InteractionObjectPair interaction) { return null; }
        }

        public class SfsTestHook
        {
            public bool TestHook(Sim a, ShowVenue target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool on = false;
                try { on = SfsOpen(a, target, false); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfsTicket + 2]++; }
                try { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); }
                finally { if (on) sSfsLeader = null; }  // a test can say no before it asks for the price: not counted
            }
            public bool TestOrig(Sim a, ShowVenue target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- simfestcrowd --------------------------------------------------------------------------------------------------

        public class SfsCrowdHook
        {
            public void PullHook(int audienceSize)
            {
                try
                {
                    ShowStage s = (ShowStage)(object)this;
                    if (s.InSimFest && s.OwnerProprietor != null)
                    {
                        // while a SimFest is set up EA has taken all performers off the number already; those on the lot would go off again
                        bool setup = (AlarmHandle)sSfsStart.GetValue(s) == AlarmHandle.kInvalidHandle;
                        int acts = 0;
                        foreach (Sim p in s.LotCurrent.GetSims()) if (p.OccupationAsPerformanceCareer != null && p.InteractionQueue != null && p.InteractionQueue.HasInteractionOfType(ShowStage.WatchTheShow.Singleton)) acts++;
                        int more = SfsMore(s.OwnerProprietor.LotCurrent == s.LotCurrent, setup, acts);
                        if (more > 0 && SfsTry("simfestcrowd", kSfsCrowd)) { audienceSize += more; SfsDone(true, kSfsCrowd); }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfsCrowd + 2]++; }
                PullOrig(audienceSize);
            }
            public void PullOrig(int audienceSize) { }
        }

        // ---- performerjobs -------------------------------------------------------------------------------------------------

        static Dictionary<ulong, bool> sSfsAllowed;  // set only while EA picks a townie

        delegate bool SfsFits(SimDescription d);

        // The townies EA may pick from, or null for all of them.
        static Dictionary<ulong, bool> SfsChoose(SfsFits basic, SfsFits performer)
        {
            Dictionary<ulong, bool> acts = new Dictionary<ulong, bool>(), free = new Dictionary<ulong, bool>();
            int all = 0;
            foreach (SimDescription d in Household.AllTownieSimDescriptions())
            {
                if (d == null || !basic(d)) continue;
                all++;
                PerformanceCareer c = d.Occupation as PerformanceCareer;
                if (c != null ? performer(d) : d.Occupation == null) (c != null ? acts : free)[d.SimDescriptionId] = true;
            }
            int whom = SfsWhom(acts.Count, free.Count);
            if (whom == 2 || (whom == 0 ? acts : free).Count == all || !SfsTry("performerjobs", kSfsJobs)) return null;
            SfsDone(true, kSfsJobs);
            return whom == 0 ? acts : free;
        }

        public class SfsStageHook
        {
            public Sim MakeHook()
            {
                try
                {
                    ShowStage s = (ShowStage)(object)this;
                    sSfsAllowed = SfsChoose(delegate (SimDescription d) { return d.IsHuman && d.YoungAdultOrAbove && !d.HasActiveRole; }, delegate (SimDescription d)
                    {
                        Sim c = d.CreatedSim;
                        if (c != null && (c.LotCurrent == s.LotCurrent || c.IsSelectable)) return false;  // is here already
                        Proprietor p = s.OwnerProprietor != null ? s.OwnerProprietor.SimDescription.AssignedRole as Proprietor : null;
                        return s.OwnerProprietor == null || (((PerformanceCareer)d.Occupation).CanPerformAtClientsLotType(s.OwnerProprietor) && (c == null || p == null || !p.DidSimAlreadyCompete(c)));
                    });
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfsJobs + 2]++; }
                try { return MakeOrig(); }
                finally { sSfsAllowed = null; }
            }
            public Sim MakeOrig() { return null; }
            public bool ValidHook(SimDescription simDesc) { return ValidOrig(simDesc) && (sSfsAllowed == null || sSfsAllowed.ContainsKey(simDesc.SimDescriptionId)); }
            public bool ValidOrig(SimDescription simDesc) { return false; }
        }

        public class SfsTownHook
        {
            public static void PickHook(ref Sim NPCSim, ref Lot targetLot, bool isPerformForTips, bool careerLow)
            {
                try { sSfsAllowed = SfsChoose(delegate (SimDescription d) { return d.CreatedSim == null && d.IsHuman && !d.ChildOrBelow && !d.HasActiveRole && !d.IsEP11Bot; }, delegate (SimDescription d) { return true; }); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfsJobs + 2]++; }
                try { PickOrig(ref NPCSim, ref targetLot, isPerformForTips, careerLow); }
                finally { sSfsAllowed = null; }
            }
            public static void PickOrig(ref Sim NPCSim, ref Lot targetLot, bool isPerformForTips, bool careerLow) { }
            public static bool BasicHook(SimDescription simdesc) { return BasicOrig(simdesc) && (sSfsAllowed == null || sSfsAllowed.ContainsKey(simdesc.SimDescriptionId)); }
            public static bool BasicOrig(SimDescription simdesc) { return false; }
        }
    }
}

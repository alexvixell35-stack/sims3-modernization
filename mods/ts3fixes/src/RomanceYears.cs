using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;
using Sims3.UI.Controller;
using Sims3.UI.OnlineDating;

namespace Ts3Fixes
{
    // Romances over the months (docs/12001). Thirteen switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   betrayalsaved      [107030-107032] a couple that has made up after an affair stays together
    //   betrayalover       [107033-107035] a couple that has split up already is not split up a second time
    //   betrayalclock      [107036-107038] a second betrayal does not eat the time to make up for the first
    //   romancefirstnight  [107039-107041] a new romance keeps its reputation over the first midnight
    //   romancestarttrip   [107042-107044] on a trip a romance is as old as it is at home
    //   reputationtext     [107045-107047] three reputations are announced with their own text
    //   datinglist         [107048-107050] the dating list opens when a resident is out of the world, and leaves relatives out
    //   gonepartner        [107051-107053] a steady partner who leaves town or dies abroad leaves the other one free
    //   gonepartnerload    [107054-107056] the same for partners who are gone already (once per load)
    //   admirerswitch      [107057-107059] admirers come back after a stay with another household
    //   admirerreturn      [107060-107062] the same for admirers who are gone already (once per load)
    //   teenbffpet         [107063-107065] the birthday of a teen ends the friendship with the best friend, not with the dog
    //   attractivemet      [107066-107068] a pair counts as acquainted after its first talk, not when an Attractive Sim is in it
    public static partial class Fixes
    {
        const int kRyeSaved = 107030, kRyeOver = 107033, kRyeClock = 107036, kRyeNight = 107039, kRyeTrip = 107042, kRyeText = 107045, kRyeDates = 107048, kRyeGone = 107051, kRyeGoneLoad = 107054,
            kRyeAdmirer = 107057, kRyeAdmirerLoad = 107060, kRyeTeen = 107063, kRyeMet = 107066;
        const BindingFlags kRyeAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). RyeDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool RyeTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void RyeDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool RyeHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sRyeEmigrate = typeof(ChangeRelationship).Assembly.GetType("Sims3.Gameplay.StoryProgression.EmigrateHousehold");  // not public
        static readonly FieldInfo sRyeList = typeof(BuffBetrayed.BuffInstanceBetrayed).GetField("mAllBetrayers", kRyeAll), sRyeLast = typeof(BuffBetrayed.BuffInstanceBetrayed).GetField("mLastUpdatedTime", kRyeAll),
            sRyeFaded = typeof(RomanceVisibilityState).GetField("mWhenLastDecayedRomanceVisibility", kRyeAll), sRyeStart = typeof(RomanceVisibilityState).GetField("mStartTime", kRyeAll),
            sRyeEmigrant = sRyeEmigrate == null ? null : sRyeEmigrate.GetField("mHouseholdId", kRyeAll), sRyeAdmParent = typeof(AttractionNPCBehaviorController).GetField("mParentRelationship", kRyeAll),
            sRyeRomance = typeof(Relationship).GetField("RomanceVisibilityState", kRyeAll), sRyeRomanceOf = typeof(RomanceVisibilityState).GetField("mParent", kRyeAll),
            sRyeRise = typeof(RomanceVisibilityState).GetField("kLtrLikingDeltaToFixBetrayedRelationship", kRyeAll), sRyeGood = typeof(RomanceVisibilityState).GetField("kLtrLikingThresholdToReduceBetrayedTimeout", kRyeAll),
            sRyeLtrParent = typeof(LongTermRelationship).GetField("mParent", kRyeAll), sRyeMinis = typeof(MiniSimDescription).GetField("sMiniSims", kRyeAll);
        static readonly Type sRyeBetrayer = typeof(BuffBetrayed.BuffInstanceBetrayed).GetNestedType("BetrayingSim", kRyeAll), sRyeDied = typeof(AgingManager).GetNestedType("MiniSimDescriptionDeathHelper", kRyeAll),
            sRyeRecord = typeof(OnlineDatingManager).GetNestedType("OnlineDatingRecord", kRyeAll);
        static readonly FieldInfo sRyeWho = sRyeBetrayer == null ? null : sRyeBetrayer.GetField("SimDescriptionId", kRyeAll), sRyeWas = sRyeBetrayer == null ? null : sRyeBetrayer.GetField("InitialLtrLiking", kRyeAll),
            sRyeLeft = sRyeBetrayer == null ? null : sRyeBetrayer.GetField("TimeoutCount", kRyeAll), sRyeDiedMini = sRyeDied == null ? null : sRyeDied.GetField("mMsd", kRyeAll),
            sRyeMatches = sRyeRecord == null ? null : sRyeRecord.GetField("mPossibleMatches", kRyeAll), sRyeSeeker = sRyeRecord == null ? null : sRyeRecord.GetField("mOwnerSimDescription", kRyeAll),
            sRyeLiars = typeof(OnlineDatingManager).GetField("mLiarList", kRyeAll);

        static readonly MethodInfo sRyeForget = typeof(RomanceVisibilityState).GetMethod("ResetKnowsAboutOtherSimCheating", kRyeAll);
        static readonly MethodInfo sRyeDrop = sRyeList == null ? null : sRyeList.FieldType.GetMethod("RemoveAt");   // swapinvoke-ok: the hooked one is Household.Members.RemoveAt; this is EA's sorted list of betrayers   // swapinvoke-ok: the hooked one is Household.Members.RemoveAt; this is EA's sorted list of betrayers   // swapinvoke-ok: the hooked one is Household.Members.RemoveAt; this is EA's sorted list of betrayers   // swapinvoke-ok: the hooked one is Household.Members.RemoveAt; this is EA's sorted list of betrayers   // swapinvoke-ok: the hooked one is Household.Members.RemoveAt; this is EA's sorted list of betrayers   // swapinvoke-ok: the hooked one is Household.Members.RemoveAt; this is EA's sorted list of betrayers

        // simler90's gameplay core (its gameplay assembly refers to simler90Extras) ends such partnerships itself.
        static bool RyeCoreMod()
        {
            foreach (AssemblyName an in typeof(Relationship).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") return true;
            return false;
        }

        static void ApplyRomanceYears()
        {
            bool list = sRyeDrop != null && sRyeRomance != null && sRyeForget != null && sRyeRise != null && sRyeGood != null && sRyeLast != null && sRyeWho != null && sRyeWas != null && sRyeLeft != null;
            if (ShortcutOn("betrayalsaved") || ShortcutOn("betrayalover") || ShortcutOn("betrayalclock"))  // for betrayalsaved
                if (RyeHave("betrayalsaved, betrayalover, betrayalclock", list ? sRyeList : null, "BuffInstanceBetrayed.mAllBetrayers"))
                    Patch(typeof(BuffBetrayed.BuffInstanceBetrayed), "OnTimeOutUpdated", Type.EmptyTypes, typeof(RyeTimeHook), "TimeHook", "TimeOrig");
            if (ShortcutOn("betrayalclock") && RyeHave("betrayalclock", sRyeLast, "BuffInstanceBetrayed.mLastUpdatedTime"))
                Patch(typeof(BuffBetrayed.BuffInstanceBetrayed), "AddBetrayingSim", new Type[] { typeof(SimDescription), typeof(float) }, typeof(RyeAddHook), "AddHook", "AddOrig");
            if (ShortcutOn("romancefirstnight") && RyeHave("romancefirstnight", sRyeFaded, "RomanceVisibilityState.mWhenLastDecayedRomanceVisibility") && RyeHave("romancefirstnight", sRyeRomanceOf, "RomanceVisibilityState.mParent"))
                Patch(typeof(RomanceVisibilityState), "DecayVisibility", Type.EmptyTypes, typeof(RyeNightHook), "NightHook", "NightOrig");
            if (ShortcutOn("romancestarttrip") && RyeHave("romancestarttrip", sRyeStart, "RomanceVisibilityState.mStartTime"))
                Patch(typeof(RomanceVisibilityState), "CopyRomanceVisibilityState", new Type[] { typeof(RomanceVisibilityState) }, typeof(RyeCopyHook), "CopyHook", "CopyOrig");
            if (ShortcutOn("reputationtext"))
                Patch(typeof(RomanceVisibilityState), "GetExperiencedReputation", new Type[] { typeof(int), typeof(TNSNames).MakeByRefType() }, typeof(RyeTextHook), "TextHook", "TextOrig");
            if (ShortcutOn("datinglist") && RyeHave("datinglist", sRyeMatches, "OnlineDatingRecord.mPossibleMatches") && RyeHave("datinglist", sRyeSeeker, "OnlineDatingRecord.mOwnerSimDescription") && RyeHave("datinglist", sRyeLiars, "OnlineDatingManager.mLiarList"))
            {
                Patch(typeof(OnlineDatingManager), "GetLiarStatus", new Type[] { typeof(SimDescription) }, typeof(RyeLiarHook), "LiarHook", "LiarOrig");
                Patch(sRyeRecord, "PopulateMatches", Type.EmptyTypes, typeof(RyeMatchHook), "MatchHook", "MatchOrig");
            }
            if (ShortcutOn("gonepartner") && RyeHave("gonepartner", sRyeEmigrant, "EmigrateHousehold.mHouseholdId") && RyeHave("gonepartner", sRyeDiedMini, "AgingManager.MiniSimDescriptionDeathHelper.mMsd"))
            {
                if (RyeCoreMod()) AppliedLog().Add("gonepartner: simler90's core ends these partnerships itself: not patched");
                else
                {
                    Patch(sRyeEmigrate, "Execute", Type.EmptyTypes, typeof(RyeLeaveHook), "LeaveHook", "LeaveOrig");
                    Patch(sRyeDied, "Callback", Type.EmptyTypes, typeof(RyeDiedHook), "DiedHook", "DiedOrig");
                }
            }
            if (ShortcutOn("admirerswitch") && RyeHave("admirerswitch", sRyeAdmParent, "AttractionNPCBehaviorController.mParentRelationship"))
            {
                Patch(typeof(AttractionNPCBehaviorController), "AttractionDateAlarm", Type.EmptyTypes, typeof(RyeDateHook), "AlarmHook", "AlarmOrig");
                Patch(typeof(AttractionNPCBehaviorController), "AttractionGiftAlarm", Type.EmptyTypes, typeof(RyeGiftHook), "AlarmHook", "AlarmOrig");
                Patch(typeof(AttractionNPCBehaviorController), "AttractionLoveLetterAlarm", Type.EmptyTypes, typeof(RyeLetterHook), "AlarmHook", "AlarmOrig");
            }
            if (ShortcutOn("teenbffpet") && RyeHave("teenbffpet", sRyeLtrParent, "LongTermRelationship.mParent"))
                Patch(typeof(LongTermRelationship), "RemoveInteractionBit", new Type[] { typeof(LongTermRelationship.InteractionBits) }, typeof(RyeTeenHook), "BitHook", "BitOrig");
            if (ShortcutOn("attractivemet"))
                Patch(typeof(Relationship), "UpdateKnown", Type.EmptyTypes, typeof(RyeMetHook), "MetHook", "MetOrig");
            if (ShortcutOn("gonepartnerload") || ShortcutOn("admirerreturn"))
            {
                World.OnWorldLoadFinishedEventHandler -= RyeLoaded;
                World.OnWorldLoadFinishedEventHandler += RyeLoaded;
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Has the couple made up? EA asks for a rise since the betrayal; its own value for "good again" counts too.
        internal static bool RyeMadeUp(float now, float was, float rise, float good) { return now - was < rise && now >= good; }

        // Is a partner in the travel records gone for good? here: he is in this world (another fix's case, or no case).
        internal static bool RyeGoneFor(bool here, bool dead, bool playableGhost, bool contactable, bool instantiated) { return !here && (dead && !playableGhost || !contactable && !instantiated); }

        // Does an admirer only pause? The controller is kept when nothing but the player's choice of household is against it.
        internal static bool RyePauses(bool fit, bool anySelectable) { return fit && !anySelectable; }

        // ---- betrayalsaved, betrayalover, betrayalclock -------------------------------------------------------------------

        // The betrayer whose time is up first (EA's sorted list of a private class).
        static object RyeFirst(object all)
        {
            foreach (object o in (IEnumerable)all) return o;
            return null;
        }

        static void RyeTimeUp(BuffBetrayed.BuffInstanceBetrayed b)
        {
            int slot = kRyeOver;
            try
            {
                SimDescription victim = b.VictimDescription as SimDescription;
                object all = sRyeList.GetValue(b), first;
                while (victim != null && b.mTimeoutCount < 0f && (first = RyeFirst(all)) != null)
                {
                    SimDescription who = SimDescription.Find((ulong)sRyeWho.GetValue(first));
                    Relationship r = who == null ? null : Relationship.Get(who, victim, false);
                    if (r == null) return;  // EA's method decides
                    slot = kRyeOver;
                    if (!r.AreRomantic())
                    {
                        if (!RyeTry("betrayalover", kRyeOver)) return;
                        sRyeDrop.Invoke(all, new object[] { 0 });
                        // what EA's method does besides the notice and the break-up
                        object romance = sRyeRomance.GetValue(r);
                        if (romance != null) ((RyeSetFn)Bind(typeof(RyeSetFn), romance, sRyeForget))();
                        if (victim.CreatedSim != null && who.CreatedSim != null) victim.CreatedSim.SocialComponent.RemoveShortTermDesireToSocializeWith(who.CreatedSim);
                        first = RyeFirst(all);
                        if (first != null) { b.mTimeoutCount = (float)sRyeLeft.GetValue(first); sRyeLast.SetValue(b, b.mTimeoutCount); }
                        PatchCounters()[kRyeOver + 1]++;
                        continue;
                    }
                    slot = kRyeSaved;
                    float rise = (float)sRyeRise.GetValue(null), now = r.LTR.Liking;
                    if (RyeMadeUp(now, (float)sRyeWas.GetValue(first), rise, (float)sRyeGood.GetValue(null)) && RyeTry("betrayalsaved", kRyeSaved))
                    {
                        sRyeWas.SetValue(first, now - rise - 1f);  // EA's own test now says "saved": its notice, no break-up
                        PatchCounters()[kRyeSaved + 1]++;
                    }
                    return;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[slot + 2]++; }
        }

        public class RyeTimeHook
        {
            public void TimeHook()
            {
                BuffBetrayed.BuffInstanceBetrayed b = (BuffBetrayed.BuffInstanceBetrayed)(object)this;
                bool up = b.mTimeoutCount < 0f;
                if (up) RyeTimeUp(b);
                TimeOrig();
                if (up) RyeClock(b);  // EA has gone on to the next betrayer
            }
            public void TimeOrig() { }
        }

        // EA sets the countdown to the time of the first betrayer but not its last reading. The next tick takes the difference off all of
        // them (or puts it on).
        static void RyeClock(BuffBetrayed.BuffInstanceBetrayed b)
        {
            try
            {
                float last = (float)sRyeLast.GetValue(b);
                if (last == 0f || b.mTimeoutCount <= 0f || last == b.mTimeoutCount || RyeFirst(sRyeList.GetValue(b)) == null || !RyeTry("betrayalclock", kRyeClock)) return;
                sRyeLast.SetValue(b, b.mTimeoutCount);
                PatchCounters()[kRyeClock + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRyeClock + 2]++; }
        }

        public class RyeAddHook
        {
            public void AddHook(SimDescription betrayer, float time)
            {
                AddOrig(betrayer, time);
                RyeClock((BuffBetrayed.BuffInstanceBetrayed)(object)this);
            }
            public void AddOrig(SimDescription betrayer, float time) { }
        }

        // ---- romancefirstnight, romancestarttrip, reputationtext ----------------------------------------------------------

        public class RyeNightHook
        {
            public void NightHook()
            {
                Relationship romance;
                try
                {
                    // never faded yet: the stamp is 0 and EA counts from the beginning of the world
                    if (((DateAndTime)sRyeFaded.GetValue(this)).Ticks == 0 && (romance = sRyeRomanceOf.GetValue(this) as Relationship) != null && romance.AreRomantic() && RyeTry("romancefirstnight", kRyeNight))
                    {
                        sRyeFaded.SetValue(this, SimClock.CurrentTime());
                        PatchCounters()[kRyeNight + 1]++;
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRyeNight + 2]++; }
                NightOrig();
            }
            public void NightOrig() { }
        }

        public class RyeCopyHook
        {
            public void CopyHook(RomanceVisibilityState romance)
            {
                CopyOrig(romance);
                try
                {
                    if (GameStates.TravellingHome || romance == null) return;  // at home the romance has its own start
                    // the clock of the other world is another one: the age is copied, not the date
                    long start = ((DateAndTime)sRyeStart.GetValue(romance)).Ticks, age = GameStates.TimeInHomeworld.Ticks - start, now = SimClock.CurrentTicks;
                    if (start == 0 || age <= 0 || now - ((DateAndTime)sRyeStart.GetValue(this)).Ticks >= age || !RyeTry("romancestarttrip", kRyeTrip)) return;
                    sRyeStart.SetValue(this, new DateAndTime(now - age == 0 ? 1 : now - age));
                    PatchCounters()[kRyeTrip + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRyeTrip + 2]++; }
            }
            public void CopyOrig(RomanceVisibilityState romance) { }
        }

        public class RyeTextHook
        {
            public static Reputation TextHook(int totalCount, ref TNSNames notificationId)
            {
                Reputation r = TextOrig(totalCount, ref notificationId);
                TNSNames own = r == Reputation.DonJuan ? TNSNames.SimHasDonJuanReputation : r == Reputation.Player ? TNSNames.SimHasPlayerReputation : r == Reputation.ExploringTheirOptions ? TNSNames.SimHasExploringTheirOptionsReputation : notificationId;
                if (own != notificationId && RyeTry("reputationtext", kRyeText)) { notificationId = own; PatchCounters()[kRyeText + 1]++; }
                return r;
            }
            public static Reputation TextOrig(int totalCount, ref TNSNames notificationId) { return Reputation.None; }
        }

        // ---- datinglist --------------------------------------------------------------------------------------------------

        public class RyeLiarHook
        {
            public bool LiarHook(SimDescription simDesc)
            {
                try
                {
                    if (simDesc != null && simDesc.CreatedSim == null && RyeTry("datinglist", kRyeDates))
                    {
                        // out of the world: an NPC, whose answer EA draws once and keeps
                        Dictionary<ulong, bool> liars = sRyeLiars.GetValue(this) as Dictionary<ulong, bool>;
                        if (liars == null) sRyeLiars.SetValue(this, liars = new Dictionary<ulong, bool>());
                        bool lies;
                        if (!liars.TryGetValue(simDesc.SimDescriptionId, out lies)) liars.Add(simDesc.SimDescriptionId, lies = RandomUtil.CoinFlip());
                        PatchCounters()[kRyeDates + 1]++;
                        return lies;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRyeDates + 2]++; }
                return LiarOrig(simDesc);
            }
            public bool LiarOrig(SimDescription simDesc) { return false; }
        }

        public class RyeMatchHook
        {
            public void MatchHook()
            {
                MatchOrig();
                try
                {
                    SimDescription me = sRyeSeeker.GetValue(this) as SimDescription;
                    List<IDatingProfile> all = sRyeMatches.GetValue(this) as List<IDatingProfile>;
                    if (me == null || all == null) return;
                    for (int i = all.Count - 1; i >= 0; i--)
                    {
                        SimDescription d = SimDescription.Find(all[i].OwnerId);
                        if (d == null || d.Genealogy == null || me.CanHaveRomanceWith(d) || !RyeTry("datinglist", kRyeDates)) continue;
                        all.RemoveAt(i);
                        PatchCounters()[kRyeDates + 1]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRyeDates + 2]++; }
            }
            public void MatchOrig() { }
        }

        // ---- gonepartner, gonepartnerload --------------------------------------------------------------------------------

        public class RyeLeaveHook
        {
            public void LeaveHook()
            {
                try
                {
                    Household h = Household.Find((ulong)sRyeEmigrant.GetValue(this));
                    if (h != null)
                        foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions))
                        {
                            SimDescription stays = d.Partner;
                            if (stays == null || stays.Household == h || !RyeTry("gonepartner", kRyeGone)) continue;
                            // before EA writes the travel records: they would keep the partner for ever
                            Relationship r = Relationship.Get(d, stays, false);
                            if (r != null) r.SetInteractionBitsAfterBreakup();
                            SocialCallback.BreakUpDescriptionsShared(d, stays);
                            MiniSimDescription m = MiniSimDescription.Find(stays.SimDescriptionId);
                            RyeDone(stays.Partner == null && (m == null || !m.HasPartner), kRyeGone);
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRyeGone + 2]++; }
                LeaveOrig();
            }
            public void LeaveOrig() { }
        }

        public class RyeDiedHook
        {
            public void DiedHook()
            {
                DiedOrig();
                try
                {
                    MiniSimDescription dead = sRyeDiedMini.GetValue(this) as MiniSimDescription;
                    MiniSimDescription left = dead == null || !dead.HasPartner ? null : MiniSimDescription.Find(dead.PartnerId);
                    if (left == null || !RyeTry("gonepartner", kRyeGone)) return;
                    RyeUntie(dead, left);
                    RyeDone(!left.HasPartner, kRyeGone);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRyeGone + 2]++; }
            }
            public void DiedOrig() { }
        }

        // The travel records of a couple that is none any more: the partner entry goes, and the bits of the couple as EA's break-up
        // takes them away. The liking stays.
        static void RyeUntie(MiniSimDescription gone, MiniSimDescription left)
        {
            if (left.PartnerSimDescriptionId == gone.SimDescriptionId) left.PartnerSimDescriptionId = 0;
            if (gone.PartnerSimDescriptionId == left.SimDescriptionId) gone.PartnerSimDescriptionId = 0;
            RyeUntieOne(left.GetMiniRelationship(gone) as MiniRelationship, left);
            RyeUntieOne(gone.GetMiniRelationship(left) as MiniRelationship, gone);
        }

        static void RyeUntieOne(MiniRelationship r, MiniSimDescription owner)
        {
            if (r == null) return;
            bool wed = r.HasInteractionBitSet(LongTermRelationship.InteractionBits.Marry), couple = r.HasInteractionBitSet(LongTermRelationship.InteractionBits.Propose) || r.HasInteractionBitSet(LongTermRelationship.InteractionBits.MakeCommitment);
            if (!wed && !couple) return;
            r.RemoveInteractionBit(LongTermRelationship.InteractionBits.Propose);
            r.RemoveInteractionBit(LongTermRelationship.InteractionBits.MakeCommitment);
            r.RemoveInteractionBit(LongTermRelationship.InteractionBits.Marry);
            r.AddInteractionBit(wed ? LongTermRelationship.InteractionBits.Divorce : LongTermRelationship.InteractionBits.BreakUp);
            r.UpdateLTR(owner);
        }

        static void RyeLoaded(object sender, EventArgs e)
        {
            try { AlarmManager.Global.AddAlarm(2f, TimeUnit.Minutes, delegate { RyeGonePartners(); RyeAdmirers(); }, "Ts3Fixes.RomanceYears", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRyeGoneLoad + 2]++; }
        }

        // Also called by the forced repro.
        public static void RyeGonePartners()
        {
            if (sRyeMinis == null) return;
            try
            {
                Dictionary<ulong, MiniSimDescription> minis = sRyeMinis.GetValue(null) as Dictionary<ulong, MiniSimDescription>;
                if (minis == null) return;
                foreach (MiniSimDescription m in new List<MiniSimDescription>(minis.Values))
                {
                    if (m == null || !m.HasPartner) continue;
                    SimDescription me = SimDescription.Find(m.SimDescriptionId);
                    if (me == null || me.Partner != null) continue;
                    MiniSimDescription p = MiniSimDescription.Find(m.PartnerId);
                    if (p == null || !RyeGoneFor(SimDescription.Find(p.SimDescriptionId) != null, p.IsDead, p.IsPlayableGhost, p.IsContactable, p.Instantiated) || !RyeTry("gonepartnerload", kRyeGoneLoad)) continue;
                    RyeUntie(p, m);
                    RyeDone(!m.HasPartner, kRyeGoneLoad);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRyeGoneLoad + 2]++; }
        }

        // ---- admirerswitch, admirerreturn --------------------------------------------------------------------------------

        // Everything EA asks of the pair besides "one of them is the player's". A Sim in a special household (service, tourists) is
        // left to the installed method.
        static bool RyeFit(Relationship r)
        {
            SimDescription a = r.SimDescriptionA, b = r.SimDescriptionB;
            return a != null && b != null && a.IsValidDescription && b.IsValidDescription && !a.IsDead && !b.IsDead && a.Household != null && b.Household != null
                && !a.Household.IsSpecialHousehold && !b.Household.IsSpecialHousehold && Relationship.Get(a, b, false) == r;
        }

        static bool RyePaused(object controller)
        {
            try
            {
                Relationship r = sRyeAdmParent.GetValue(controller) as Relationship;
                return r != null && r.AttractionNPCController == controller && RyePauses(RyeFit(r), r.GetASelectableSimIfAny() != null) && RyeTry("admirerswitch", kRyeAdmirer);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRyeAdmirer + 2]++; return false; }
        }

        delegate void RyeSetFn();
        static void RyeAgain(object controller, string set, string handle)
        {
            try
            {
                FieldInfo f = typeof(AttractionNPCBehaviorController).GetField(handle, kRyeAll);
                if (set != null) ((RyeSetFn)Bind(typeof(RyeSetFn), controller, typeof(AttractionNPCBehaviorController).GetMethod(set, kRyeAll)))();
                else
                {
                    // EA's method for the date alarm reads the job of the player's Sim, and there is none now: its hours of a free day
                    AlarmTimerCallback ring = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), controller, typeof(AttractionNPCBehaviorController).GetMethod("AttractionDateAlarm", kRyeAll));
                    f.SetValue(controller, AlarmManager.Global.AddAlarmDayNonRepeating(RandomUtil.GetFloat(PhoneService.HourItsTooEarlyToCall, PhoneService.HourItsTooLateToCall), SimClock.DayAfter(SimClock.CurrentDayOfWeek), ring,
                        "Attraction Date Alarm", AlarmType.AlwaysPersisted, (IAlarmOwner)controller));
                }
                RyeDone((AlarmHandle)f.GetValue(controller) != AlarmHandle.kInvalidHandle, kRyeAdmirer);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRyeAdmirer + 2]++; }
        }

        public class RyeDateHook
        {
            public void AlarmHook() { if (RyePaused(this)) RyeAgain(this, null, "mDateAlarmHandle"); else AlarmOrig(); }
            public void AlarmOrig() { }
        }

        public class RyeGiftHook
        {
            public void AlarmHook() { if (RyePaused(this)) RyeAgain(this, "SetGiftAlarm", "mGiftAlarmHandle"); else AlarmOrig(); }
            public void AlarmOrig() { }
        }

        public class RyeLetterHook
        {
            public void AlarmHook() { if (RyePaused(this)) RyeAgain(this, "SetLoveLetterAlarm", "mLoveLetterAlarmHandle"); else AlarmOrig(); }
            public void AlarmOrig() { }
        }

        // Also called by the forced repro (for one Sim).
        static void RyeAdmirers()
        {
            Household h = Household.ActiveHousehold;
            if (h == null || GameStates.IsOnVacation || !GameUtils.IsInstalled(ProductVersion.EP8)) return;
            foreach (SimDescription d in new List<SimDescription>(h.SimDescriptions)) RyeAdmirersOf(d);
        }

        public static void RyeAdmirersOf(SimDescription d)
        {
            try
            {
                foreach (Relationship r in new List<Relationship>(Relationship.Get(d)))
                {
                    if (r == null || !r.AreAttracted || r.AttractionNPCController != null || !RyeFit(r)) continue;
                    Sim other = r.GetOtherSimDescription(d).CreatedSim;
                    if (r.GetASelectableSimIfAny() == null || other != null && other.IsSelectable || !RyeTry("admirerreturn", kRyeAdmirerLoad)) continue;
                    r.AttractionNPCController = new AttractionNPCBehaviorController(r);
                    PatchCounters()[kRyeAdmirerLoad + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRyeAdmirerLoad + 2]++; }
        }

        // ---- teenbffpet --------------------------------------------------------------------------------------------------

        public static SimDescription sRyeTurns;  // forced repro: this Sim is having the birthday

        // The human who turns young adult at this moment (EA's AgeUp takes one "best friend forever" away then), if the pair is one of
        // him and a pet and he has a human best friend. best: that relationship.
        static bool RyeBirthday(Relationship r, out SimDescription who, out Relationship best)
        {
            best = null;
            who = null;
            if (r == null || !r.IsPetRel) return false;
            who = r.SimDescriptionA.IsHuman ? r.SimDescriptionA : r.SimDescriptionB;
            if (!who.IsHuman || who != sRyeTurns && (!who.Teen || who.CreatedSim == null || !(who.CreatedSim.CurrentInteraction is AgeUp))) return false;
            foreach (Relationship o in Relationship.Get(who)) if (!o.IsPetRel && o.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.BFF)) { best = o; break; }
            return true;
        }

        public class RyeTeenHook
        {
            public void BitHook(LongTermRelationship.InteractionBits bit)
            {
                if (bit == LongTermRelationship.InteractionBits.BFF)
                {
                    try
                    {
                        SimDescription who;
                        Relationship best;
                        if (RyeBirthday(sRyeLtrParent.GetValue(this) as Relationship, out who, out best) && RyeTry("teenbffpet", kRyeTeen))
                        {
                            if (best != null)
                            {
                                best.LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.BFF);
                                best.GetOtherSimDescription(who).HasBFF = false;
                            }
                            PatchCounters()[kRyeTeen + 1]++;
                            return;  // the pet stays the best friend
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kRyeTeen + 2]++; }
                }
                BitOrig(bit);
            }
            public void BitOrig(LongTermRelationship.InteractionBits bit) { }
        }

        // ---- attractivemet -----------------------------------------------------------------------------------------------

        public class RyeMetHook
        {
            public void MetHook()
            {
                Relationship r = (Relationship)(object)this;
                try
                {
                    // EA gives a new pair its start liking before it puts the pair into its list: nobody has talked yet
                    if (r.LTR != null && !r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.HasMet) && r.SimDescriptionA != null && r.SimDescriptionB != null && Relationship.Get(r.SimDescriptionA, r.SimDescriptionB, false) == null
                        && r.SimDescriptionA.IsValidDescription && r.SimDescriptionB.IsValidDescription && RyeTry("attractivemet", kRyeMet))
                    {
                        PatchCounters()[kRyeMet + 1]++;
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRyeMet + 2]++; }
                MetOrig();
            }
            public void MetOrig() { }
        }

        internal static bool RyeRows()
        {
            return RyeMadeUp(90f, 70f, 25f, 85f) && !RyeMadeUp(95f, 70f, 25f, 85f) && !RyeMadeUp(84f, 70f, 25f, 85f)
                && RyeGoneFor(false, true, false, true, false) && RyeGoneFor(false, false, false, false, false) && !RyeGoneFor(false, false, false, true, false) && !RyeGoneFor(true, true, false, true, false) && !RyeGoneFor(false, true, true, true, false)
                && !RyeGoneFor(false, false, false, false, true) && RyePauses(true, false) && !RyePauses(true, true) && !RyePauses(false, false);
        }
    }
}

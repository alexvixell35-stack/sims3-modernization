using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // docs/12700, five EA bugs, all ON by default. No tuning change, nothing new in a save.
    // tripclothes: coming home from a trip (and arriving at a place visited before) the Sim in the world takes over the outfit list of the travelling copy, the
    //   same object. The copy is thrown away later, leaves its jobs on the way out and empties the work clothes of that shared list. Here the copy gets an empty
    //   list of its own just before: nothing of the Sim's is freed, and the copy has nothing left to free.
    // deathchess: Death ends his chess match when nobody sits opposite, and a match that nobody won counts as won by the challenger. Here Death waits for a
    //   challenger who still has the order, one hour at most, and nobody else takes the chair; a match without a winner leaves the dead Sim dead, as when Death cannot reach the table.
    // lostmemories: three memory pages are never written because they are about the wrong Sim or about nobody.
    // gossipquiet: the pop-up with gossip is shown for two Sims the player does not play. EA's rule in OnGossip (one of them is the active Sim) is used here too.
    // shortseason: an anniversary on a day that the season no longer has is celebrated on its last day.
    public static partial class Fixes
    {
        const int kTcl = 122970;  // shared lists emptied (off) / kept (on) / errors
        const int kDch = 122980;  // matches without a winner (off) / put right (on) / errors / looks at which Death went on waiting
        const int kLmy = 122990;  // pages lost (off) / given their Sim (on) / errors
        const int kGsq = 123000;  // pop-ups shown (off) / left out (on) / errors
        const int kShs = 123010;  // anniversaries missed (off) / celebrated (on) / errors

        static readonly Type sDchRun = typeof(ChessTable).GetNestedType("PlayChessWithDeath", BindingFlags.Public | BindingFlags.NonPublic),
            sDchPractice = typeof(ChessTable).GetNestedType("PracticeChess", BindingFlags.Public | BindingFlags.NonPublic),
            sDchOrder = sDchPractice == null ? null : sDchPractice.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic),
            sDchRanked = typeof(ChessTable).GetNestedType("ChallengeSimToGameOfChess", BindingFlags.Public | BindingFlags.NonPublic),
            sDchRank = sDchRanked == null ? null : sDchRanked.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic),
            sLmyData = typeof(LifeEventManager).GetNestedType("LifeEventData", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sLmyId = sLmyData == null ? null : sLmyData.GetField("mId", kInstAll), sLmyOwner = typeof(LifeEventManager).GetField("mOwnerDescription", kInstAll),
            sTclSpecial = typeof(SimDescriptionCore).GetField("mSpecialOutfitIndices", kInstAll);

        static void ApplyTripClothes()
        {
            Patch(typeof(SimDescription), "MergeTravelInformation", new Type[] { typeof(SimDescription) }, typeof(TclHook), "MergeHook", "MergeOrig");
            Patch(typeof(SimDescription), "Dispose", new Type[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, typeof(TclHook), "DisposeHook", "DisposeOrig");
        }

        static void ApplyDeathChess()
        {
            if (sDchRun == null || sDchPractice == null || sDchOrder == null) { AppliedLog().Add("deathchess: not found: ChessTable.PlayChessWithDeath, PracticeChess or its Definition"); return; }
            sDchWins = Patch(sDchPractice, "OnPlayerWin", new Type[] { typeof(Sim), typeof(Sim) }, typeof(DchWinHook), "WinHook", "WinOrig");
            Patch(sDchRun, "PracticeChessDelegate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(DchLoopHook), "LoopHook", "LoopOrig");
            Patch(typeof(GrimReaperSituation.PostChessMatch), "Init", new Type[] { typeof(GrimReaperSituation) }, typeof(DchEndHook), "InitHook", "InitOrig");
            Patch(sDchOrder, "Test", new Type[] { typeof(Sim), typeof(ChessTable), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(DchSeatHook), "TestHook", "TestOrig");
            if (sDchRank != null) Patch(sDchRank, "Test", new Type[] { typeof(Sim), typeof(ChessTable), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(DchRankHook), "TestHook", "TestOrig");
        }

        static void ApplyLostMemories()
        {
            if (sLmyId == null || sLmyOwner == null) { AppliedLog().Add("lostmemories: not found: LifeEventData.mId or LifeEventManager.mOwnerDescription"); return; }
            Patch(typeof(LifeEventManager), "CreateSubject", new Type[] { sLmyData, typeof(Event) }, typeof(LmyHook), "SubjectHook", "SubjectOrig");
        }

        static void ApplyGossipQuiet()
        {
            Patch(typeof(SocialCallback), "OnGossipAboutOther", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(GsqHook), "GossipHook", "GossipOrig");
        }

        static void ApplyShortSeason()
        {
            Patch(typeof(Anniversary), "CheckForAnniversary", Type.EmptyTypes, typeof(ShsHook), "DayHook", "DayOrig");
        }

        // ---- tripclothes ---------------------------------------------------------------------------------------------
        static readonly List<SimDescription[]> sTclPairs = new List<SimDescription[]>();  // { the Sim in the world, the copy whose list it took over }, until the copy is gone

        static void TclMerged(SimDescription home, SimDescription copy)
        {
            if (home == null || copy == null || home == copy) return;
            for (int i = sTclPairs.Count - 1; i >= 0; i--) if (sTclPairs[i][1] == copy || !sTclPairs[i][1].IsValidDescription) sTclPairs.RemoveAt(i);
            sTclPairs.Add(new SimDescription[] { home, copy });
        }

        static void TclApart(SimDescription gone, bool on)
        {
            for (int i = sTclPairs.Count - 1; i >= 0; i--)
            {
                SimDescription home = sTclPairs[i][0], copy = sTclPairs[i][1];
                if (gone != copy && gone != home) continue;
                sTclPairs.RemoveAt(i);
                if (gone == home || copy.Outfits == null || !object.ReferenceEquals(home.Outfits, copy.Outfits)) continue;
                int[] c = PatchCounters();
                ArrayList work = home.Outfits[OutfitCategories.Career] as ArrayList;
                bool any = work != null && work.Count > 0;
                if (!on) { if (any) c[kTcl]++; continue; }
                copy.Outfits = new OutfitCategoryMap();
                if (sTclSpecial != null && sTclSpecial.GetValue(copy) != null && object.ReferenceEquals(sTclSpecial.GetValue(copy), sTclSpecial.GetValue(home))) sTclSpecial.SetValue(copy, null);
                if (any) c[kTcl + 1]++;
            }
        }

        public class TclHook
        {
            public void MergeHook(SimDescription importedDescription)
            {
                MergeOrig(importedDescription);
                try { TclMerged((SimDescription)(object)this, importedDescription); }
                catch (Exception) { PatchCounters()[kTcl + 2]++; }
            }
            public void MergeOrig(SimDescription importedDescription) { } // receives SimDescription.MergeTravelInformation(SimDescription)

            public void DisposeHook(bool clearInstantiatedBit, bool keepPartnerGenealogy, bool addMiniSim, bool fromPostWorldInit, bool destroyAging)
            {
                if (sTclPairs.Count > 0)
                {
                    try { TclApart((SimDescription)(object)this, ShortcutOn("tripclothes")); }
                    catch (Exception) { PatchCounters()[kTcl + 2]++; }
                }
                DisposeOrig(clearInstantiatedBit, keepPartnerGenealogy, addMiniSim, fromPostWorldInit, destroyAging);
            }
            public void DisposeOrig(bool clearInstantiatedBit, bool keepPartnerGenealogy, bool addMiniSim, bool fromPostWorldInit, bool destroyAging) { } // receives SimDescription.Dispose(5)
        }

        // ---- deathchess ----------------------------------------------------------------------------------------------
        const float kDchWait = 60f;  // Death waits this many minutes from sitting down
        const float kDchStart = 5f;  // nobody can have won so early
        // Matches followed from their start that nobody has won yet. Not saved: after a load a running match ends by EA's rule, so a won one is never taken for an unwon one.
        static readonly List<GrimReaperSituation> sDchOpen = new List<GrimReaperSituation>();

        static bool sDchWins;  // the hook that hears of a win is in; without it every match would read as unwon, so none is followed then

        static void DchBegin(GrimReaperSituation s)
        {
            if (!sDchWins || s == null || sDchOpen.Contains(s)) return;
            for (int i = sDchOpen.Count - 1; i >= 0; i--) if (sDchOpen[i].SituationExited) sDchOpen.RemoveAt(i);
            sDchOpen.Add(s);
        }

        // Dead for good; a playable ghost lives on.
        internal static bool TrcDead(SimDescription d) { return d.IsDead && !d.IsPlayableGhost; }

        static GrimReaperSituation DchOf(Sim death)
        {
            return death == null || !(death.Service is GrimReaper) ? null : ServiceSituation.FindServiceSituationInvolving(death) as GrimReaperSituation;
        }

        // The challenger still has his order to play at that table (walking there, sitting down, or behind other orders).
        static bool DchComing(GrimReaperSituation s)
        {
            Sim who = s.ChessOpponent;
            return who != null && !who.HasBeenDestroyed && who.InteractionQueue != null && who.SimDescription != null && !TrcDead(who.SimDescription) && s.ChessTable != null
                && who.InteractionQueue.HasInteractionOfTypeAndTarget(s.ChessTable.GetPlayChessWithReaperDefinition(), s.ChessTable as GameObject);
        }

        // The chair opposite Death is kept for the challenger who still has his order.
        static bool DchKept(ChessTable table, Sim a)
        {
            foreach (Sims3.Gameplay.Autonomy.Situation x in Sims3.Gameplay.Autonomy.Situation.sAllSituations)
            {
                GrimReaperSituation s = x as GrimReaperSituation;
                if (s != null && object.ReferenceEquals(s.ChessTable, table) && s.ChessOpponent != a && DchComing(s)) return true;
            }
            return false;
        }

        public class DchSeatHook
        {
            public bool TestHook(Sim a, ChessTable target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                try
                {
                    if (!ShortcutOn("deathchess") || !DchKept(target, a)) return true;
                    greyedOutTooltipCallback = DchFull;
                    return false;
                }
                catch (Exception) { PatchCounters()[kDch + 2]++; return true; }
            }
            public bool TestOrig(Sim a, ChessTable target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives ChessTable.PracticeChess.Definition.Test
        }

        // A ranked match marks the table for its two players at once. At a kept table they could not sit down, and the match with Death would be booked for them.
        public class DchRankHook
        {
            public bool TestHook(Sim a, ChessTable target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                try
                {
                    if (!ShortcutOn("deathchess") || !DchKept(target, null)) return true;
                    greyedOutTooltipCallback = DchFull;
                    return false;
                }
                catch (Exception) { PatchCounters()[kDch + 2]++; return true; }
            }
            public bool TestOrig(Sim a, ChessTable target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives ChessTable.ChallengeSimToGameOfChess.Definition.Test
        }

        static string DchFull() { return Localization.LocalizeString("Gameplay/Objects/HobbiesSkills/ChessTable/PracticeChess:NotUseableTableFull"); }  // EA's words for a table with two players

        public class DchLoopHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                Sim death = ((Interaction<Sim, ChessTable>)(object)this).Actor;
                bool was = death == null || death.HasExitReason();
                if (loopData.mLifeTime <= kDchStart && death != null) DchBegin(DchOf(death));
                LoopOrig(smc, loopData);
                if (was || !death.HasExitReason(ExitReason.Finished) || !ShortcutOn("deathchess")) return;
                try
                {
                    GrimReaperSituation s = DchOf(death);
                    if (s == null || loopData.mLifeTime >= kDchWait || !DchComing(s)) return;
                    death.RemoveExitReason(ExitReason.Finished);
                    PatchCounters()[kDch + 3]++;
                }
                catch (Exception) { PatchCounters()[kDch + 2]++; }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { } // receives ChessTable.PlayChessWithDeath.PracticeChessDelegate
        }

        public class DchWinHook
        {
            // on and off alike; part of ShortcutOn("deathchess") for the live check
            public void WinHook(Sim actor, Sim opponent)
            {
                try
                {
                    GrimReaperSituation s = actor == null || opponent == null ? null : DchOf(actor) ?? DchOf(opponent);
                    if (s != null) sDchOpen.Remove(s);
                }
                catch (Exception) { PatchCounters()[kDch + 2]++; }
                WinOrig(actor, opponent);
            }
            public void WinOrig(Sim actor, Sim opponent) { } // receives ChessTable.PracticeChess.OnPlayerWin
        }

        public class DchEndHook
        {
            public void InitHook(GrimReaperSituation parent)
            {
                bool open = parent != null && sDchOpen.Remove(parent);
                if (open && !parent.ChessMatchWon)
                {
                    bool on = ShortcutOn("deathchess");
                    PatchCounters()[on ? kDch + 1 : kDch]++;
                    if (on)
                    {
                        parent.Worker.ClearExitReasons();
                        parent.ClearChessData(parent.Worker, 0f);  // EA's own end when Death cannot reach the table
                        return;
                    }
                }
                InitOrig(parent);
            }
            public void InitOrig(GrimReaperSituation parent) { } // receives GrimReaperSituation.PostChessMatch.Init
        }

        // ---- lostmemories --------------------------------------------------------------------------------------------
        const uint kLmySibling = 288908686, kLmyHomework = 1542439519, kLmyNight = 3461761463;

        // The one Sim at whose home he slept: his partner when that Sim lives here, else the only grown person at home, else (nobody at home) the only grown person who lives here.
        static SimDescription LmyHost(Sim guest)
        {
            Lot lot = guest.LotCurrent;
            Household h = lot == null || lot.IsWorldLot || lot == guest.LotHome ? null : lot.Household;
            if (h == null || h == guest.Household || h.IsSpecialHousehold) return null;
            SimDescription home = null, lives = null;
            int atHome = 0, all = 0;
            foreach (SimDescription d in h.SimDescriptions)
            {
                if (d == null || TrcDead(d)) continue;
                if (d == guest.SimDescription) return null;
                if (d == guest.SimDescription.Partner) return d;
                if (!d.YoungAdultOrAbove) continue;
                all++;
                lives = d;
                if (d.CreatedSim == null || d.CreatedSim.LotCurrent != lot) continue;
                atHome++;
                home = d;
            }
            return atHome == 1 ? home : atHome == 0 && all == 1 ? lives : null;
        }

        static SimDescription LmyAbout(LifeEventManager m, uint id, Event e, bool eaHasOne)
        {
            SimDescription owner = sLmyOwner.GetValue(m) as SimDescription;
            if (owner == null || owner.CreatedSim == null) return null;
            if (id == kLmySibling)
            {
                PregnancyEvent p = e as PregnancyEvent;
                Sim parent = e.Actor as Sim;
                if (!eaHasOne || p == null || p.Babies == null || p.Babies.Count == 0 || p.Babies[0] == null || parent == null || parent.Genealogy == null || owner.Genealogy == null) return null;
                return owner.Genealogy.IsParentOrStepParent(parent.Genealogy) ? p.Babies[0].SimDescription : null;
            }
            if (eaHasOne) return null;
            if (id == kLmyHomework)
            {
                HomeworkEvent h = e as HomeworkEvent;
                SimDescription whose = h == null || h.Homework == null ? null : h.Homework.OwningSimDescription;
                return whose == null || whose == owner || whose.CreatedSim == null ? null : whose;
            }
            return id == kLmyNight ? LmyHost(owner.CreatedSim) : null;
        }

        public class LmyHook
        {
            public ActiveNodeBase.NodeSubject SubjectHook(object data, Event e)
            {
                ActiveNodeBase.NodeSubject r = SubjectOrig(data, e);
                try
                {
                    if (e == null || data == null || (e.Id != EventTypeId.kHadBaby && e.Id != EventTypeId.kCopiedHomework && e.Id != EventTypeId.kSimWokeUp)) return r;
                    uint id = (uint)sLmyId.GetValue(data);
                    if (id != kLmySibling && id != kLmyHomework && id != kLmyNight) return r;
                    SimDescription about = LmyAbout((LifeEventManager)(object)this, id, e, !object.ReferenceEquals(r, null));
                    if (about == null || !about.IsHuman) return r;
                    bool on = ShortcutOn("lostmemories");
                    PatchCounters()[on ? kLmy + 1 : kLmy]++;
                    if (on) return ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Sim, about);
                }
                catch (Exception) { PatchCounters()[kLmy + 2]++; }
                return r;
            }
            public ActiveNodeBase.NodeSubject SubjectOrig(object data, Event e) { return null; } // receives LifeEventManager.CreateSubject
        }

        // ---- gossipquiet ---------------------------------------------------------------------------------------------
        // EA's callback first passes on one trait the listener does not know yet; only when there is none it shows the gossip.
        static bool GsqOnlyTalk(Sim speaker, Sim listener, SimDescription about)
        {
            Relationship r = Relationship.Get(speaker.SimDescription, about, false);
            if (about.CreatedSim == null || r == null) return true;
            InformationLearnedAboutSim known = r.InformationAbout(about);
            if (!known.HasLearnedTrait) return true;
            Relationship other = Relationship.Get(listener.SimDescription, about, false);
            if (other == null) return false;
            InformationLearnedAboutSim has = other.InformationAbout(about);
            foreach (TraitNames t in known.Traits) if (!has.KnowsTrait(t)) return false;
            return true;
        }

        public static class GsqHook
        {
            public static void GossipHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                bool quiet = false;
                try
                {
                    if (actor != null && target != null && topic != null && topic.Parameter != null && !actor.IsActiveSim && !target.IsActiveSim && GsqOnlyTalk(actor, target, topic.Parameter))
                    {
                        quiet = ShortcutOn("gossipquiet");
                        PatchCounters()[quiet ? kGsq + 1 : kGsq]++;
                    }
                }
                catch (Exception) { PatchCounters()[kGsq + 2]++; }
                // the rest of EA's callback without its notice: making up the text uses up the news and can teach the listener a trait of the speaker
                if (quiet) Gossip.GetGossipAbout(actor, target, topic.Parameter.CreatedSim);
                else GossipOrig(actor, target, interaction, topic, i);
            }
            public static void GossipOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.OnGossipAboutOther
        }

        // ---- shortseason ---------------------------------------------------------------------------------------------
        static readonly Dictionary<Anniversary, long> sShsDone = new Dictionary<Anniversary, long>();  // celebrated in the season that began then

        // The day of this anniversary no longer exists in its season.
        internal static bool ShsCut(int length, int day) { return length > 0 && length <= day; }

        static void ShsNote(Anniversary a, long began)
        {
            if (sShsDone.Count > 500) sShsDone.Clear();
            sShsDone[a] = began;
        }

        static readonly FieldInfo sShsMarried = typeof(WeddingAnniversary).GetField("mTimeWhenMarried", kInstAll);

        // Married or hired in the season that runs now: no anniversary yet. A work anniversary does not know its job, so the job is looked up (once per season at most).
        static bool ShsNew(Anniversary a, long began)
        {
            if (a is WeddingAnniversary) return sShsMarried != null && ((DateAndTime)sShsMarried.GetValue(a)).Ticks >= began;
            foreach (Household h in Household.sHouseholdList)
                foreach (SimDescription d in h.SimDescriptions)
                    if (d != null && d.Occupation != null && object.ReferenceEquals(d.Occupation.WorkAnniversary, a)) return d.Occupation.DateHired.Ticks >= began;
            return false;
        }

        public class ShsHook
        {
            public bool DayHook()
            {
                Anniversary a = (Anniversary)(object)this;
                bool cut = false, last = false;
                long began = 0;
                int[] c = PatchCounters();
                try
                {
                    if (SeasonsManager.CurrentSeason == a.AnniversarySeason && SeasonsManager.GetSeasonEnabled(a.AnniversarySeason))
                    {
                        int length = (int)SeasonsManager.GetSeasonLength(a.AnniversarySeason);
                        cut = ShsCut(length, a.DaysElapsed);
                        last = cut && (int)SeasonsManager.DaysElapsed == length - 1;
                        began = SeasonsManager.StartTime.Ticks;
                    }
                }
                catch (Exception) { c[kShs + 2]++; cut = false; }
                if (!cut)
                {
                    bool day = DayOrig();
                    if (day && began != 0) ShsNote(a, began);  // the season may still be cut after this day
                    return day;
                }
                if (!ShortcutOn("shortseason"))
                {
                    bool ea = DayOrig();
                    if (last && !ea) c[kShs]++;
                    return ea;
                }
                long done;
                if (sShsDone.TryGetValue(a, out done) && done == began) return false;  // a season cut while it runs: EA would celebrate every day until its end
                int count = a.AnniversaryCount;
                bool had = a.ShouldCelebrate, r = DayOrig();
                if ((r || last) && ShsNew(a, began))
                {
                    a.AnniversaryCount = count;
                    a.ShouldCelebrate = had;
                    ShsNote(a, began);
                    return false;
                }
                if (!r && last)
                {
                    a.ShouldCelebrate = true;
                    a.AnniversaryCount++;
                    r = true;
                    c[kShs + 1]++;
                }
                if (r) ShsNote(a, began);
                return r;
            }
            public bool DayOrig() { return false; } // receives Anniversary.CheckForAnniversary
        }
    }
}

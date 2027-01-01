using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Skill and situation fixes (docs/2039). EA defects, each behind a base switch (never a household, selected or
    // unknown-scope Sim) and an `...hh` switch that widens it to those Sims; partyguestdup has one switch (NPC parties
    // only). simler90's core has the same code in every place [verified, decompiled]. Rules: SkillFixCore.cs,
    // tools/selftest/skillfix. No save format change, nothing persisted by the mod. Counters (block 22960-22999, read by
    // SkillFixCheck): per fix would (the case seen with the runtime switch off, or a household Sim with ...hh off: EA's
    // outcome kept) / fixed / fixed household / errors, see kSkf* below.
    //
    // 1. activityboostsave (OFF: a loaded activity goes on and takes its boost off itself, docs/2039 section 1): nine activities raise a skill-gain modifier (two trainers also the body-shape multiplier) when
    //    they start and lower it when they end. mSkillModifiers and mShapeDeltaMultiplier are saved; when the activity does not come back after the load
    //    a save made mid-activity keeps the boost for good, one more per such save. Hooks on EA's two writers
    //    (SkillManager.ChangeSkillGainModifier, SimDescription.UpdateShapeDeltaMultiplier) keep a runtime list of the live
    //    boosts (a gain made by the activity's own code while it runs on the task that makes it, a matching loss takes it
    //    back; a level-up, trait share or buff made meanwhile is not one, SkfCallerIsSite). The list is kept with the switch off
    //    too (runtime list only, gains are rare) so a save counts would.
    //    CbSaveHook (CloudedBorn.cs, EA's two static save calls) takes them out with EA's own Subtract /
    //    UpdateShapeDeltaMultiplier just before the native write and puts them back right after it.
    // 2. logiclevelinit: SkillManager.AddElement runs SkillLeveledUp once, at the level InitSkill gave. Logic or Gardening
    //    that starts above 1 (peg box / toddler books; Child Gardening / Scouting) never runs its level-1 steps: Logic's
    //    school-tutor and homework base rates and chess-rank opponent (plus the trait lines while the modifier holds no
    //    trait share, SkillFixCore.TraitLines), Gardening's starter seeds. They run once before EA's first SkillLeveledUp.
    // 3. scoutgardenboost: Gardening.InitSkill sets the level from Child Gardening, then again from Scouting; the higher of
    //    the two is kept.
    // 5. recipeteach (default OFF, intent unclear): Ask for Recipe / Trade Kitchen Secrets lists recipes the teacher does
    //    not know; the list keeps the teacher's.
    // 7. partyguestdup: an NPC party host's guest top-up adds candidates already in the list and counts them twice; they
    //    are left out of the top-up.
    // 8. rockbandtravel: RockBand has no MergeTravelData, so the gig table from a trip is dropped; it is taken.
    public static partial class Fixes
    {
        sealed class SkfLive
        {
            public SimDescription D;
            public ulong Key;  // a SkillNames value, or kSkfShape
            public List<float> A = new List<float>();
            public float Out;  // taken out for the save in progress
        }

        const ulong kSkfShape = ulong.MaxValue;
        static Type[] sSkfSites;
        static ulong[][] sSkfSiteKeys;
        static bool[] sSkfSiteShape;
        static readonly List<SkfLive> sSkfLive = new List<SkfLive>();
        static readonly List<SkfLive> sSkfOut = new List<SkfLive>();  // taken out for the save in progress (a loss meanwhile may drop it from sSkfLive)
        static bool sSkfBusy, sSkfTopUp;
        static LogicSkill sSkfLogicNew;  // marked by InitSkill at level sSkfLogicMark (2+)
        static Sims3.Gameplay.Skills.Gardening sSkfGardenNew;
        static int sSkfLogicMark, sSkfGardenMark;
        static string sSkfMissing = "";
        static readonly FieldInfo sSkfLogicRate = typeof(LogicSkill).GetField("mCurSchoolPerformanceRate", kInstAll);
        static readonly FieldInfo sSkfLogicHw = typeof(LogicSkill).GetField("mCurHomemorkCompletionRateToAdd", kInstAll);
        static readonly FieldInfo sSkfLogicBaseRate = typeof(LogicSkill).GetField("kBaseSchoolPerformancePointsPerHour", kStaticAll);
        static readonly FieldInfo sSkfLogicBaseHw = typeof(LogicSkill).GetField("kBaseHomeworkCompletePercentPerMin", kStaticAll);
        static readonly MethodInfo sSkfLogicChess = typeof(LogicSkill).GetMethod("FindSuitableChessRankOpponent", kInstAll, null, Type.EmptyTypes, null);
        static readonly FieldInfo sSkfSeedCount = typeof(Sims3.Gameplay.Skills.Gardening).GetField("kNumSeedsOnAcquireGardeningSkill", kStaticAll);
        static readonly FieldInfo sSkfBandStats = typeof(RockBand).GetField("mBandGigsStats", kInstAll);
        static readonly FieldInfo sSkfBandNew = typeof(RockBand).GetField("mOppGigMasterIsNew", kInstAll);
        static int sSkfLastStrip;  // boosts the last save took out (a value, not a count)
        // Counters (block 22960-22999): would / fixed / fixed hh / errors per fix; partyguestdup has no hh (would / fixed / errors).
        const int kSkfAbWould = 22960, kSkfAbFixed = 22961, kSkfAbFixedHh = 22962, kSkfAbErr = 22963;   // activityboostsave: boosts left in a save / taken out
        const int kSkfLiWould = 22964, kSkfLiFixed = 22965, kSkfLiFixedHh = 22966, kSkfLiErr = 22967;   // logiclevelinit: level-1 steps skipped / run (Logic or seeds)
        const int kSkfSgWould = 22968, kSkfSgFixed = 22969, kSkfSgFixedHh = 22970, kSkfSgErr = 22971;   // scoutgardenboost: lower level kept / higher kept
        const int kSkfRtWould = 22972, kSkfRtFixed = 22973, kSkfRtFixedHh = 22974, kSkfRtErr = 22975;   // recipeteach: lists with unknown recipes kept / trimmed
        const int kSkfPgWould = 22976, kSkfPgFixed = 22977, kSkfPgErr = 22978;                          // partyguestdup: duplicate guests added / left out (22979 spare)
        const int kSkfRbWould = 22980, kSkfRbFixed = 22981, kSkfRbFixedHh = 22982, kSkfRbErr = 22983;   // rockbandtravel: trip gig table dropped / taken
        const int kSkfAdds = 22984, kSkfTakes = 22985, kSkfSaves = 22986, kSkfOther = 22987, kSkfLogicTraits = 22988, kSkfSeeds = 22989, kSkfRecipes = 22990;  // 22991-22999 spare

        static Type SkfNested(Type outer, string name) { return outer.GetNestedType(name, BindingFlags.Public | BindingFlags.NonPublic); }
        static Type SkfOuter(Type t) { while (t != null && t.DeclaringType != null) t = t.DeclaringType; return t; }

        static void ApplySkillFix()
        {
            // the nine boost activities: the interaction that runs while EA adds, the skills it adds to, the shape multiplier
            sSkfSites = new Type[] { typeof(AthleticGameObject.TrainSim), SkfNested(typeof(Computer), "PlayChess"), SkfNested(typeof(Trampoline), "Play"),
                SkfNested(typeof(ChessTable), "PracticeChess"), SkfNested(typeof(TrainingDummy), "Train"), SkfNested(typeof(TrainingPosts), "TrainForRacingBase"),
                SkfNested(typeof(ToyPegBox), "PlayWith"), SkfNested(typeof(Xylophone), "PlayWith"), SkfNested(typeof(Sims3.Gameplay.Objects.HobbiesSkills.Guitar), "Play") };
            sSkfSiteKeys = new ulong[][] { new ulong[] { (ulong)SkillNames.Athletic }, new ulong[] { (ulong)SkillNames.Logic }, new ulong[] { (ulong)SkillNames.Trampoline },
                new ulong[] { (ulong)SkillNames.Chess, (ulong)SkillNames.Logic }, new ulong[] { (ulong)SkillNames.MartialArts }, new ulong[] { (ulong)SkillNames.Racing, (ulong)SkillNames.Riding },
                new ulong[] { (ulong)SkillNames.PegBox }, new ulong[] { (ulong)SkillNames.Xylophone }, new ulong[] { (ulong)SkillNames.Guitar } };
            sSkfSiteShape = new bool[] { true, false, false, false, true, false, false, false, false };
            sSkfMissing = SpNames("Computer+PlayChess", sSkfSites[1], "Trampoline+Play", sSkfSites[2], "ChessTable+PracticeChess", sSkfSites[3], "TrainingDummy+Train", sSkfSites[4],
                "TrainingPosts+TrainForRacingBase", sSkfSites[5], "ToyPegBox+PlayWith", sSkfSites[6], "Xylophone+PlayWith", sSkfSites[7], "Guitar+Play", sSkfSites[8],
                "SimDescription.mShapeDeltaMultiplier", sTbShape, "LogicSkill.mCurSchoolPerformanceRate", sSkfLogicRate, "LogicSkill.mCurHomemorkCompletionRateToAdd", sSkfLogicHw,
                "LogicSkill.kBaseSchoolPerformancePointsPerHour", sSkfLogicBaseRate, "LogicSkill.kBaseHomeworkCompletePercentPerMin", sSkfLogicBaseHw,
                "LogicSkill.FindSuitableChessRankOpponent", sSkfLogicChess, "Gardening.kNumSeedsOnAcquireGardeningSkill", sSkfSeedCount,
                "RockBand.mBandGigsStats", sSkfBandStats, "RockBand.mOppGigMasterIsNew", sSkfBandNew);
            if (sSkfMissing.Length > 0) AppliedLog().Add("skillfix: not found: " + sSkfMissing);
            World.OnWorldQuitEventHandler -= SkfWorldQuit;
            World.OnWorldQuitEventHandler += SkfWorldQuit;
            Patch(typeof(SkillManager), "ChangeSkillGainModifier", new Type[] { typeof(SkillNames), typeof(float) }, typeof(SkfModHook), "ChangeHook", "ChangeOrig");
            Patch(typeof(SimDescription), "UpdateShapeDeltaMultiplier", new Type[] { typeof(float) }, typeof(SkfShapeHook), "ShapeHook", "ShapeOrig");
            Patch(typeof(LogicSkill), "InitSkill", Type.EmptyTypes, typeof(SkfLogicHook), "InitHook", "InitOrig");
            Patch(typeof(LogicSkill), "SkillLeveledUp", Type.EmptyTypes, typeof(SkfLogicHook), "LeveledHook", "LeveledOrig");
            Patch(typeof(Sims3.Gameplay.Skills.Gardening), "InitSkill", Type.EmptyTypes, typeof(SkfGardenHook), "InitHook", "InitOrig");
            Patch(typeof(Sims3.Gameplay.Skills.Gardening), "SkillLeveledUp", Type.EmptyTypes, typeof(SkfGardenHook), "LeveledHook", "LeveledOrig");
            Patch(typeof(SocialCallback), "GetAvailableRecipesForSimToLearn", new Type[] { typeof(Sim), typeof(Sim) }, typeof(SkfRecipeHook), "LearnHook", "LearnOrig");
            Patch(typeof(NpcParty), "ChooseHostAndGuests", new Type[] { typeof(List<SimDescription>), typeof(Party.PartyType), typeof(SimDescription).MakeByRefType(), typeof(List<SimDescription>).MakeByRefType() }, typeof(SkfPartyHook), "ChooseHook", "ChooseOrig");
            Patch(typeof(NpcParty), "ChooseNpcGuests", new Type[] { typeof(List<SimDescription>), typeof(bool), typeof(SimDescription) }, typeof(SkfPartyHook), "PickHook", "PickOrig");
            Patch(typeof(NpcParty), "NpcGuestTest", new Type[] { typeof(SimDescription), typeof(SimDescription) }, typeof(SkfPartyHook), "TestHook", "TestOrig");
            Patch(typeof(Skill), "MergeTravelData", new Type[] { typeof(Skill) }, typeof(SkfTravelHook), "MergeHook", "MergeOrig");
        }

        static void SkfWorldQuit(object sender, EventArgs e)
        {
            sSkfLive.Clear();
            sSkfLogicNew = null;
            sSkfGardenNew = null;
            sSkfTopUp = false;
        }

        // ---- 1. activityboostsave ----------------------------------------------------------------------------------
        // The boost activity running on the task that calls EA's writer (the trainer for the two trainers, the older Sim
        // for the toddler toys), or -1.
        static int SkfSiteRunning()
        {
            Sim s = GameObject.GetObject<Sim>(Simulator.CurrentTask);
            if (s == null || s.InteractionQueue == null) return -1;
            InteractionInstance ri = s.InteractionQueue.RunningInteraction;
            if (ri == null) return -1;
            for (int i = 0; i < sSkfSites.Length; i++) if (sSkfSites[i] != null && sSkfSites[i].IsInstanceOfType(ri)) return i;
            return -1;
        }

        // our hook classes swapped onto a method of a boost activity's object class (trainboost, the TrainSim catch-up,
        // guitargnomeboost): a frame in one of them runs that method's own body
        static List<Type> sSkfSiteHooks;

        static List<Type> SkfFindSiteHooks()
        {
            List<Type> r = new List<Type>();
            foreach (Type site in sSkfSites)
            {
                Type outer = SkfOuter(site);
                if (outer == null) continue;
                List<Type> types = new List<Type>(outer.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic));
                types.Add(outer);
                foreach (Type t in types)
                    foreach (MethodInfo m in t.GetMethods(kInstAll | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    {
                        List<Type> on = null;
                        if (!sHooksOn.TryGetValue(m.MethodHandle.Value, out on)) continue;
                        foreach (Type h in on) if (!r.Contains(h)) r.Add(h);
                    }
            }
            return r;
        }

        // The first frame above EA's writer is the activity's own code (its object class, or a hook of ours on one of its
        // methods). A level-up (Logic adds to Chess), a new skill's trait share (Computer chess adds Logic) or a buff made
        // while the activity runs is a lasting change, not the boost, and is never taken out of a save.
        static bool SkfCallerIsSite(Type site)
        {
            if (sSkfSiteHooks == null) sSkfSiteHooks = SkfFindSiteHooks();
            Type outer = SkfOuter(site);
            for (int i = 1; i < 24; i++)
            {
                MethodBase m = new StackFrame(i, false).GetMethod();
                if (m == null || m.DeclaringType == null) return false;
                Type d = m.DeclaringType;
                if (d == typeof(Fixes) || d == typeof(SkfModHook) || d == typeof(SkfShapeHook)) continue;
                if (d == typeof(SkillManager) && (m.Name == "ChangeSkillGainModifier" || m.Name == "AddToSkillGainModifier")) continue;
                if (d == typeof(SimDescription) && m.Name == "UpdateShapeDeltaMultiplier") continue;
                return SkfOuter(d) == outer || sSkfSiteHooks.Contains(d);
            }
            return false;
        }

        static SkfLive SkfFind(SimDescription d, ulong key, bool make)
        {
            foreach (SkfLive e in sSkfLive) if (e.D == d && e.Key == key) return e;
            if (!make) return null;
            SkfLive n = new SkfLive();
            n.D = d; n.Key = key;
            sSkfLive.Add(n);
            return n;
        }

        // every change EA makes: a loss takes back matching records (switch on or off), a gain the activity's own code makes
        // while it runs is one
        static void SkfNote(SimDescription d, ulong key, float amount)
        {
            if (d == null || amount == 0f || sSkfSites == null) return;
            if (amount < 0f)
            {
                if (sSkfLive.Count == 0) return;
                SkfLive e = SkfFind(d, key, false);
                if (e == null) return;
                PatchCounters()[kSkfTakes] += SkillFixCore.Consume(e.A, -amount);
                if (e.A.Count == 0) sSkfLive.Remove(e);
                return;
            }
            // kept with the switch off too: a save then counts would (SkfSaveStrip)
            int site = SkfSiteRunning();
            bool siteKey = site >= 0 && (key == kSkfShape ? sSkfSiteShape[site] : Array.IndexOf(sSkfSiteKeys[site], key) >= 0);
            if (!SkillFixCore.IsSiteAdd(amount, site >= 0, siteKey)) return;
            if (!SkfCallerIsSite(sSkfSites[site])) { PatchCounters()[kSkfOther]++; return; }
            SkfFind(d, key, true).A.Add(amount);
            PatchCounters()[kSkfAdds]++;
        }

        public class SkfModHook
        {
            public void ChangeHook(SkillNames skill, float amount)
            {
                ChangeOrig(skill, amount);
                if (sSkfBusy) return;
                try { SkfNote(((SkillManager)(object)this).ActorDescription, (ulong)skill, amount); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kSkfAbErr]++; }
            }
            public void ChangeOrig(SkillNames skill, float amount) { } // receives SkillManager.ChangeSkillGainModifier's original header
        }

        public class SkfShapeHook
        {
            public void ShapeHook(float multiplier)
            {
                ShapeOrig(multiplier);
                if (sSkfBusy) return;
                try { SkfNote((SimDescription)(object)this, kSkfShape, multiplier); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kSkfAbErr]++; }
            }
            public void ShapeOrig(float multiplier) { } // receives SimDescription.UpdateShapeDeltaMultiplier's original header
        }

        // CbSaveHook, right before EA's native write (no yield in between): every live boost of a Sim in scope goes out of the
        // modifier with EA's own calls; one out of scope (switch off, or a household Sim with ...hh off) counts would. Never
        // blocks a save.
        static void SkfSaveStrip()
        {
            sSkfLastStrip = 0;
            sSkfOut.Clear();
            int[] c = PatchCounters();
            bool on = false, hh = false;
            try
            {
                if (sSkfLive.Count == 0) return;
                on = ShortcutOn("activityboostsave");
                hh = ShortcutOn("activityboostsavehh");
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSkfAbErr]++; return; }
            if (on) c[kSkfSaves]++;
            sSkfBusy = true;
            try
            {
                foreach (SkfLive e in sSkfLive)
                {
                    e.Out = 0f;
                    try
                    {
                        float total = SkillFixCore.Sum(e.A);
                        if (!(total > 0f) || e.D == null) continue;
                        bool player = IsPlayerDesc(e.D);
                        if (!SkillFixCore.Applies(on, hh, player)) { c[kSkfAbWould]++; continue; }
                        if (e.Key == kSkfShape)
                        {
                            if (sTbShape == null || !SkillFixCore.ShapeStripOk((float)sTbShape.GetValue(e.D), total)) continue;
                            e.D.UpdateShapeDeltaMultiplier(-total);
                        }
                        else
                        {
                            SkillManager m = e.D.SkillManager;
                            if (m == null) continue;
                            m.SubtractFromSkillGainModifier((SkillNames)e.Key, total);
                        }
                        e.Out = total;
                        sSkfOut.Add(e);
                        sSkfLastStrip++;
                        c[player ? kSkfAbFixedHh : kSkfAbFixed]++;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kSkfAbErr]++; }
                }
            }
            finally { sSkfBusy = false; }
        }

        // CbSaveHook, right after the write (also when it threw): the boosts go back in.
        static void SkfSaveRestore()
        {
            if (sSkfOut.Count == 0) return;
            sSkfBusy = true;
            try
            {
                foreach (SkfLive e in sSkfOut)
                {
                    if (!(e.Out > 0f)) continue;
                    try
                    {
                        if (e.Key == kSkfShape) e.D.UpdateShapeDeltaMultiplier(e.Out);
                        else if (e.D.SkillManager != null) e.D.SkillManager.AddToSkillGainModifier((SkillNames)e.Key, e.Out);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kSkfAbErr]++; }
                    e.Out = 0f;
                }
            }
            finally { sSkfBusy = false; sSkfOut.Clear(); }
        }

        // ---- 2. logiclevelinit -------------------------------------------------------------------------------------
        // EA's level-1 block of LogicSkill.SkillLeveledUp (LogicSkill.cs:822-838), before EA's call at the start level
        // LogicSkill.FindSuitableChessRankOpponent is swapped (DeadRefsDescRev.cs DdChessHook): MethodInfo.Invoke then throws
        // TargetException, so the call goes through Bind (DelegateBind.cs; the method is private and not virtual)
        delegate void SkfChessFn();

        static void SkfLogicLevelOne(LogicSkill s)
        {
            if (sSkfLogicNew != s) return;
            sSkfLogicNew = null;
            if (!SkillFixCore.RunLevelOne(true, sSkfLogicMark, s.SkillLevel)) return;
            SimDescription d = s.SkillOwner;
            if (d == null || d.SkillManager == null || d.TraitManager == null || sSkfLogicRate == null || sSkfLogicHw == null || sSkfLogicBaseRate == null || sSkfLogicBaseHw == null) return;
            int[] c = PatchCounters();
            bool player = IsPlayerDesc(d);
            if (!SkillFixCore.Applies(ShortcutOn("logiclevelinit"), ShortcutOn("logiclevelinithh"), player)) { c[kSkfLiWould]++; return; }
            c[player ? kSkfLiFixedHh : kSkfLiFixed]++;
            if (SkillFixCore.TraitLines(d.SkillManager.GetSkillGainModifier(SkillNames.Logic)))
            {
                if (d.TraitManager.HasElement(TraitNames.AbsentMinded)) d.SkillManager.SubtractFromSkillGainModifier(SkillNames.Logic, 1f - TraitTuning.AbsentMindedTraitSimSkillMultiplier);
                if (d.TraitManager.HasElement(TraitNames.Genius)) d.SkillManager.AddToSkillGainModifier(SkillNames.Logic, TraitTuning.GeniusTraitSimSkillMultiplier - 1f);
                if (d.TraitManager.HasElement(TraitNames.Perceptive)) d.SkillManager.AddToSkillGainModifier(SkillNames.Logic, TraitTuning.PerceptiveLogicSkillMultiplier - 1f);
                c[kSkfLogicTraits]++;
            }
            sSkfLogicRate.SetValue(s, sSkfLogicBaseRate.GetValue(null));
            sSkfLogicHw.SetValue(s, sSkfLogicBaseHw.GetValue(null));
            if (sSkfLogicChess != null) ((SkfChessFn)Bind(typeof(SkfChessFn), s, sSkfLogicChess))();
        }

        public class SkfLogicHook
        {
            public void InitHook()
            {
                InitOrig();
                try { LogicSkill s = (LogicSkill)(object)this; sSkfLogicNew = s.SkillLevel > 1 ? s : null; sSkfLogicMark = s.SkillLevel; } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kSkfLiErr]++; }
            }
            public void InitOrig() { } // receives LogicSkill.InitSkill's original header

            public void LeveledHook()
            {
                try { SkfLogicLevelOne((LogicSkill)(object)this); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kSkfLiErr]++; }
                LeveledOrig();
            }
            public void LeveledOrig() { } // receives LogicSkill.SkillLeveledUp's original header
        }

        // ---- 2. + 3. Gardening -------------------------------------------------------------------------------------
        static void SkfGardenInit(Sims3.Gameplay.Skills.Gardening g)
        {
            SimDescription d = g.SkillOwner;
            if (d == null || d.SkillManager == null) return;
            int want = SkillFixCore.GardenLevel(g.SkillLevel, d.SkillManager.GetSkillLevel(SkillNames.ChildGardening), g.MaxSkillLevel);
            if (want != g.SkillLevel)
            {
                int[] c = PatchCounters();
                bool player = IsPlayerDesc(d);
                if (!SkillFixCore.Applies(ShortcutOn("scoutgardenboost"), ShortcutOn("scoutgardenboosthh"), player)) c[kSkfSgWould]++;
                else
                {
                    g.SkillLevel = want;  // EA's DoSkillBoostFromPreviousSkill assignment, from Child Gardening
                    g.SkillPoints = g.PointsForNextLevel[want - 1];
                    c[player ? kSkfSgFixedHh : kSkfSgFixed]++;
                }
            }
            sSkfGardenNew = g.SkillLevel > 1 ? g : null;
            sSkfGardenMark = g.SkillLevel;
        }

        // EA's level-1 block of Gardening.SkillLeveledUp (Gardening.cs:463-475): starter seeds, selectable Sims only
        static void SkfGardenSeeds(Sims3.Gameplay.Skills.Gardening g)
        {
            if (sSkfGardenNew != g) return;
            sSkfGardenNew = null;
            if (!SkillFixCore.RunLevelOne(true, sSkfGardenMark, g.SkillLevel) || sSkfSeedCount == null) return;
            SimDescription d = g.SkillOwner;
            if (d == null) return;
            Sim createdSim = d.CreatedSim;
            if (createdSim == null || !createdSim.IsSelectable) return;  // EA gives seeds to selectable Sims only
            int[] c = PatchCounters();
            if (!SkillFixCore.Applies(ShortcutOn("logiclevelinit"), ShortcutOn("logiclevelinithh"), IsPlayerDesc(d))) { c[kSkfLiWould]++; return; }
            List<IGameObject> list = Sims3.Gameplay.Objects.Gardening.PlantHelper.CreateRandomPlantables(Sims3.Gameplay.Objects.Gardening.PlantRarity.Common,
                Sims3.Gameplay.Objects.Quality.Neutral, true, false, Sims3.Gameplay.Objects.Gardening.PlayerDisclosure.Exposed, (int)sSkfSeedCount.GetValue(null));
            if (list == null) return;
            foreach (IGameObject item in list) createdSim.Inventory.TryToAdd(item);
            c[kSkfSeeds]++;
            c[IsPlayerDesc(d) ? kSkfLiFixedHh : kSkfLiFixed]++;
        }

        public class SkfGardenHook
        {
            public void InitHook()
            {
                InitOrig();
                try { SkfGardenInit((Sims3.Gameplay.Skills.Gardening)(object)this); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kSkfSgErr]++; }
            }
            public void InitOrig() { } // receives Gardening.InitSkill's original header

            public void LeveledHook()
            {
                try { SkfGardenSeeds((Sims3.Gameplay.Skills.Gardening)(object)this); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kSkfLiErr]++; }
                LeveledOrig();
            }
            public void LeveledOrig() { } // receives Gardening.SkillLeveledUp's original header
        }

        // ---- 5. recipeteach ----------------------------------------------------------------------------------------
        // detection (does the list hold a recipe the teacher does not know) reads only; it runs with the switch off too
        static void SkfRecipeKeep(List<string> list, Sim learner, Sim teacher)
        {
            if (list == null || list.Count == 0 || teacher == null || teacher.SkillManager == null) return;
            Cooking ck = teacher.SkillManager.GetElement(SkillNames.Cooking) as Cooking;
            if (ck == null || ck.KnownRecipes == null) return;
            bool unknown = false;
            foreach (string r in list) if (!ck.KnownRecipes.Contains(r)) { unknown = true; break; }
            if (!unknown) return;
            int[] c = PatchCounters();
            bool player = IsPlayerSim(learner) || IsPlayerSim(teacher);
            if (!SkillFixCore.Applies(ShortcutOn("recipeteach"), ShortcutOn("recipeteachhh"), player)) { c[kSkfRtWould]++; return; }
            c[kSkfRecipes] += SkillFixCore.KeepKnown(list, ck.KnownRecipes);
            c[player ? kSkfRtFixedHh : kSkfRtFixed]++;
        }

        public class SkfRecipeHook
        {
            public static List<string> LearnHook(Sim learner, Sim teacher)
            {
                List<string> list = LearnOrig(learner, teacher);
                try { SkfRecipeKeep(list, learner, teacher); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kSkfRtErr]++; }
                return list;
            }
            public static List<string> LearnOrig(Sim learner, Sim teacher) { return null; } // receives SocialCallback.GetAvailableRecipesForSimToLearn's original header
        }

        // ---- 7. partyguestdup --------------------------------------------------------------------------------------
        // the top-up loop is the only 2-argument NpcGuestTest call between ChooseHostAndGuests' start and ChooseNpcGuests
        public class SkfPartyHook
        {
            public static bool ChooseHook(List<SimDescription> candidateHosts, Party.PartyType npcPartyType, out SimDescription host, out List<SimDescription> guests)
            {
                sSkfTopUp = true;
                try { return ChooseOrig(candidateHosts, npcPartyType, out host, out guests); }
                finally { sSkfTopUp = false; }
            }
            public static bool ChooseOrig(List<SimDescription> candidateHosts, Party.PartyType npcPartyType, out SimDescription host, out List<SimDescription> guests)
            { host = null; guests = null; return false; } // receives NpcParty.ChooseHostAndGuests's original header

            public static List<SimDescription> PickHook(List<SimDescription> candidateNpcGuests, bool requireAtLeastOneNpcCelebrity, SimDescription host)
            {
                sSkfTopUp = false;
                return PickOrig(candidateNpcGuests, requireAtLeastOneNpcCelebrity, host);
            }
            public static List<SimDescription> PickOrig(List<SimDescription> candidateNpcGuests, bool requireAtLeastOneNpcCelebrity, SimDescription host) { return null; } // receives NpcParty.ChooseNpcGuests's original header

            public static bool TestHook(SimDescription candidateGuestDescription, SimDescription hostDescription)
            {
                bool ok = TestOrig(candidateGuestDescription, hostDescription);
                if (!ok || !sSkfTopUp) return ok;
                try
                {
                    bool rel = Relationship.Get(candidateGuestDescription, hostDescription, false) != null;
                    bool player = IsPlayerDesc(candidateGuestDescription) || IsPlayerDesc(hostDescription);
                    // NPC parties only (no hh switch): a duplicate with a household Sim in it is left to EA and not counted
                    if (SkillFixCore.GuestDup(true, ok, rel) && !player)
                    {
                        int[] c = PatchCounters();
                        if (!ShortcutOn("partyguestdup")) { c[kSkfPgWould]++; return ok; }
                        c[kSkfPgFixed]++;
                        return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSkfPgErr]++; }
                return ok;
            }
            public static bool TestOrig(SimDescription candidateGuestDescription, SimDescription hostDescription) { return false; } // receives NpcParty.NpcGuestTest(SimDescription, SimDescription)'s original header
        }

        // ---- 8. rockbandtravel -------------------------------------------------------------------------------------
        static void SkfBandMerge(Skill home, Skill trip)
        {
            RockBand h = home as RockBand, t = trip as RockBand;
            if (h == null || t == null || sSkfBandStats == null || sSkfBandNew == null) return;
            object stats = sSkfBandStats.GetValue(t);
            if (!SkillFixCore.TakeGigStats(true, true, stats != null)) return;
            int[] c = PatchCounters();
            bool player = IsPlayerDesc(h.SkillOwner);
            if (!SkillFixCore.Applies(ShortcutOn("rockbandtravel"), ShortcutOn("rockbandtravelhh"), player)) { c[kSkfRbWould]++; return; }
            sSkfBandStats.SetValue(h, stats);
            sSkfBandNew.SetValue(h, sSkfBandNew.GetValue(t));
            c[player ? kSkfRbFixedHh : kSkfRbFixed]++;
        }

        public class SkfTravelHook
        {
            public void MergeHook(Skill skill)
            {
                MergeOrig(skill);
                try { SkfBandMerge((Skill)(object)this, skill); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kSkfRbErr]++; }
            }
            public void MergeOrig(Skill skill) { } // receives Skill.MergeTravelData's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string SkfSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // switch names and their first slot (would; then fixed, fixed hh unless partyguestdup, errors)
        static readonly string[] sSkfSwNames = { "activityboostsave", "logiclevelinit", "scoutgardenboost", "recipeteach", "partyguestdup", "rockbandtravel" };
        static readonly int[] sSkfSwFrom = { kSkfAbWould, kSkfLiWould, kSkfSgWould, kSkfRtWould, kSkfPgWould, kSkfRbWould };

        static string SkfResultLine(int[] c, int k)
        {
            string sw = sSkfSwNames[k];
            int f = sSkfSwFrom[k];
            string s = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + f + "=" + c[f] + ", fixed " + (f + 1) + "=" + c[f + 1];
            if (sw == "partyguestdup") return s + ", errors " + (f + 2) + "=" + c[f + 2];
            return s + ", fixed hh " + (f + 2) + "=" + c[f + 2] + ", errors " + (f + 3) + "=" + c[f + 3];
        }

        // 'status': hooks in place (11 on a full install; the save strip rides in CbSaveHook), boost activities found, live
        // boosts now, saves that stripped and boosts stripped, boosts seen / ended, and per fix how often it acted.
        // 'result-<sw>': one line "<sw> result (switch on|off): would N=, fixed N=[, fixed hh N=], errors N=" (also to
        //   ts3native.log for the queue's logRequire); 'result' writes all six.
        public static string SkillFixCheck(string op)
        {
            int[] c = PatchCounters();
            if (op == "result" || op.StartsWith("result-"))
            {
                List<string> lines = new List<string>();
                for (int k = 0; k < sSkfSwNames.Length; k++)
                {
                    if (op != "result" && op != "result-" + sSkfSwNames[k]) continue;
                    string line = SkfResultLine(c, k);
                    DiagLine(line);
                    lines.Add(line);
                }
                if (lines.Count == 0) return "skillfix <status|result|result-<switch>>";
                return string.Join("\n", lines.ToArray());
            }
            if (op != "status") return "skillfix <status|result|result-<switch>>";
            int hooks = EpSwapCount(typeof(SkfModHook)) + EpSwapCount(typeof(SkfShapeHook)) + EpSwapCount(typeof(SkfLogicHook)) + EpSwapCount(typeof(SkfGardenHook))
                + EpSwapCount(typeof(SkfRecipeHook)) + EpSwapCount(typeof(SkfPartyHook)) + EpSwapCount(typeof(SkfTravelHook));
            int sites = 0, live = 0;
            if (sSkfSites != null) foreach (Type t in sSkfSites) if (t != null) sites++;
            foreach (SkfLive e in sSkfLive) live += e.A.Count;
            int errors = c[kSkfAbErr] + c[kSkfLiErr] + c[kSkfSgErr] + c[kSkfRtErr] + c[kSkfPgErr] + c[kSkfRbErr];
            return "skillfix: status hooks=" + hooks + "/11 sites=" + sites + "/9 live=" + live + " saves=" + c[kSkfSaves] + " stripped=" + (c[kSkfAbFixed] + c[kSkfAbFixedHh]) + " last-save=" + sSkfLastStrip
                + " boosts-seen=" + c[kSkfAdds] + " boosts-ended=" + c[kSkfTakes] + " other-gains=" + c[kSkfOther] + " logiclevelinit=" + (c[kSkfLiFixed] + c[kSkfLiFixedHh] - c[kSkfSeeds]) + " logic-traitlines=" + c[kSkfLogicTraits] + " garden-seeds=" + c[kSkfSeeds]
                + " scoutgardenboost=" + (c[kSkfSgFixed] + c[kSkfSgFixedHh]) + " recipeteach=" + c[kSkfRecipes] + " partyguestdup=" + c[kSkfPgFixed] + " rockbandtravel=" + (c[kSkfRbFixed] + c[kSkfRbFixedHh]) + " errors=" + errors
                + " not-found=" + (sSkfMissing.Length == 0 ? "none" : sSkfMissing)
                + " switches=" + SkfSw("activityboostsave") + SkfSw("logiclevelinit") + SkfSw("scoutgardenboost") + SkfSw("recipeteach") + (ShortcutOn("partyguestdup") ? "1" : "0") + SkfSw("rockbandtravel");
        }
    }
}

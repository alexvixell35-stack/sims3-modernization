using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Stars, points and photographers (docs/10901). All ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   impressnew   [96030-96032] a round, a gig, a drink or a pass impresses a star the Sim has not met yet
    //   papstreet    [96033-96035] a paparazzo does not choose "the street" as the lot where he waits for stars
    //   barsvisited  [96036-96038] a lounge or a dance club counts as a visited bar in the fame journal, as a dive bar does
    //   impresson    [96039-96041] after an order to impress a star the Sim goes on with the topics that work
    public static partial class Fixes
    {
        const int kStrNew = 96030, kStrStreet = 96033, kStrBars = 96036, kStrOn = 96039;
        const BindingFlags kStrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). StrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool StrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void StrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool StrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        public static Sim sStrTest;  // forced repro: this NPC counts as a Sim of the player
        static bool StrPlayer(Sim s) { return s != null && !s.HasBeenDestroyed && (s.IsSelectable || s == sStrTest); }

        static readonly FieldInfo sStrCount = typeof(CelebrityManager).GetField("mBarsVisitedCount", kStrAll);
        static readonly MethodInfo sStrSkillM = StrRule("GetCelebrityImpressPointsForTalkAboutSkill"), sStrJobM = StrRule("GetCelebrityImpressPointsForTalkAboutOccupation"), sStrWealthM = StrRule("GetCelebrityImpressPointsForTalkAboutWealth"),
            sStrTakesM = StrRule("DoImpressPointsTriggerAcceptingSocial");
        static readonly Type sStrWealthDef = typeof(CelebrityManager).Assembly.GetType("Sims3.Gameplay.CelebritySystem.TalkAboutWealth+Definition");
        static MethodInfo StrRule(string name) { return typeof(CelebrityManager).GetMethod(name, kStrAll); }
        delegate float StrSkillFn(Sim actor, Sim celebrity, SkillNames skill, bool repeated);
        delegate float StrJobFn(Sim actor, Sim celebrity, OccupationNames job, bool repeated);
        delegate float StrWealthFn(Sim actor, Sim celebrity, bool repeated);
        delegate bool StrTakesFn(Sim actor, Sim target, float points);
        delegate List<ulong> StrRefusedFn(ulong trait);
        static StrSkillFn sStrSkill;
        static StrJobFn sStrJob;
        static StrWealthFn sStrWealth;
        static StrTakesFn sStrTakes;
        static StrRefusedFn sStrNoSkill, sStrNoJob;
        static readonly MethodInfo sStrNoSkillM = StrList("GetAutoRejectSkills"), sStrNoJobM = StrList("GetAutoRejectOccupations");
        static MethodInfo StrList(string name) { Type t = typeof(CelebrityManager).Assembly.GetType("Sims3.Gameplay.CelebritySystem.CelebrityUtil"); return t == null ? null : t.GetMethod(name, kStrAll); }

        static void ApplyStarNights()
        {
            if (ShortcutOn("impressnew"))
                Patch(typeof(CelebrityManager), "AddImpressCelebrityPoints", new Type[] { typeof(Sim), typeof(Sim), typeof(uint) }, typeof(StrPointsHook), "PointsHook", "PointsOrig");
            if (ShortcutOn("barsvisited") && StrHave("barsvisited", sStrCount, "CelebrityManager.mBarsVisitedCount"))
                Patch(typeof(CelebrityManager), "PerformCelebritySystemUpdates", new Type[] { typeof(Sim) }, typeof(StrVisitHook), "VisitHook", "VisitOrig");
            if (ShortcutOn("impresson") && StrHave("impresson", sStrSkillM, "GetCelebrityImpressPointsForTalkAboutSkill") && StrHave("impresson", sStrJobM, "GetCelebrityImpressPointsForTalkAboutOccupation")
                && StrHave("impresson", sStrNoSkillM, "GetAutoRejectSkills") && StrHave("impresson", sStrNoJobM, "GetAutoRejectOccupations") && StrHave("impresson", sStrWealthM, "GetCelebrityImpressPointsForTalkAboutWealth") && StrHave("impresson", sStrTakesM, "DoImpressPointsTriggerAcceptingSocial") && StrHave("impresson", sStrWealthDef, "TalkAboutWealth+Definition"))
            {
                sStrSkill = (StrSkillFn)Delegate.CreateDelegate(typeof(StrSkillFn), sStrSkillM);  // bind-ok: static
                sStrJob = (StrJobFn)Delegate.CreateDelegate(typeof(StrJobFn), sStrJobM);  // bind-ok: static
                sStrWealth = (StrWealthFn)Delegate.CreateDelegate(typeof(StrWealthFn), sStrWealthM);  // bind-ok: static
                sStrTakes = (StrTakesFn)Delegate.CreateDelegate(typeof(StrTakesFn), sStrTakesM);  // bind-ok: static
                sStrNoSkill = (StrRefusedFn)Delegate.CreateDelegate(typeof(StrRefusedFn), sStrNoSkillM);  // bind-ok: static
                sStrNoJob = (StrRefusedFn)Delegate.CreateDelegate(typeof(StrRefusedFn), sStrNoJobM);  // bind-ok: static
                Type[] a = { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) };
                Patch(typeof(SocialCallback), "OnImpressCelebrityTalkAboutSkillSuccess", a, typeof(StrSaidSkillHook), "SaidHook", "SaidOrig");
                Patch(typeof(SocialCallback), "OnImpressCelebrityTalkAboutOccupationSuccess", a, typeof(StrSaidJobHook), "SaidHook", "SaidOrig");
                Patch(typeof(SocialCallback), "OnImpressCelebrityTalkAboutWealthSuccess", a, typeof(StrSaidWealthHook), "SaidHook", "SaidOrig");
                Patch(typeof(SocialCallback), "OnImpressCelebrityNameDropSuccess", a, typeof(StrSaidNameHook), "SaidHook", "SaidOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does he go on? He was told to impress the star, the star liked what he said, and nothing else is to be done.
        internal static bool StrGoesOn(bool ordered, bool impressed, bool cooldown, int waiting) { return ordered && !impressed && !cooldown && waiting == 0; }

        // Is this topic better than the best so far? takes = EA says the star accepts it; points = with EA's loss for repeating it.
        internal static bool StrBetter(bool takes, float points, float best) { return takes && points > best; }

        // ---- impressnew --------------------------------------------------------------------------------------------------

        // The points hang on the relationship of the two, and strangers have none: they were dropped.
        public class StrPointsHook
        {
            public static void PointsHook(Sim actor, Sim celebrity, uint impressPoints)
            {
                bool made = false;
                try
                {
                    if (impressPoints > 0 && actor != null && celebrity != null && actor != celebrity && (StrPlayer(actor) || StrPlayer(celebrity)) && celebrity.SimDescription.IsCelebrity
                        && !celebrity.CelebrityManager.HasBeenImpressedBy(actor.SimDescription) && Relationship.Get(actor, celebrity, false) == null && StrTry("impressnew", kStrNew))
                        made = Relationship.Get(actor, celebrity, true) != null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStrNew + 2]++; }
                PointsOrig(actor, celebrity, impressPoints);
                if (!made) return;
                try { StrDone(Relationship.Get(actor, celebrity, false).LTR.ImpressCelebrityPoints > 0 || celebrity.CelebrityManager.HasBeenImpressedBy(actor.SimDescription), kStrNew); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStrNew + 2]++; }
            }
            public static void PointsOrig(Sim actor, Sim celebrity, uint impressPoints) { }
        }

        // ---- papstreet ---------------------------------------------------------------------------------------------------

        // The list of all lots holds the world lot (streets and wild land). Every star on his way counts there with his full level.
        // Called from the hook on RolePaparazzi.CalculateLotCelebrityLevel in FamilyFix.cs: paparazzizeroweight adds up the weights there and has
        // to see this one as 0.
        internal static float StrStreet(Lot lot, float weight)
        {
            if (weight <= 0f || lot == null || !lot.IsWorldLot || !StrTry("papstreet", kStrStreet)) return weight;
            PatchCounters()[kStrStreet + 1]++;
            return 0f;
        }

        // ---- barsvisited -------------------------------------------------------------------------------------------------

        // EA's own step for a dive bar, for the other two kinds of bar: no ropes, or he may pass the outer ones.
        static void StrVisited(Sim s)
        {
            if (!StrPlayer(s) || !Sims3.Gameplay.GameStates.IsLiveState || s.LotCurrent == null) return;
            Lot l = s.LotCurrent;
            Lot.MetaAutonomyType t = l.GetMetaAutonomyType;
            if (!Bartending.IsVenueNightlifeVenue(t) || Bartending.IsVenueDiveBar(t)) return;
            IVelvetRopes[] ropes = l.GetObjects<IVelvetRopes>();
            bool inside = ropes.Length == 0;
            foreach (IVelvetRopes r in ropes) if (r.IsOutside && r.CanSimEnter(s.SimDescription, false)) inside = true;
            if (!inside || !StrTry("barsvisited", kStrBars)) return;
            uint n = s.CelebrityManager.BarsVisitedCount;
            s.CelebrityManager.IncrementBarsVisitedCount(l);  // not again when he comes back within EA's time
            if (s.CelebrityManager.BarsVisitedCount > n) PatchCounters()[kStrBars + 1]++;
        }

        public class StrVisitHook
        {
            public static void VisitHook(Sim actor)
            {
                VisitOrig(actor);
                try { StrVisited(actor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStrBars + 2]++; }
            }
            public static void VisitOrig(Sim actor) { }
        }

        // ---- impresson ---------------------------------------------------------------------------------------------------

        // Does a trait of the star rule this skill or job out? EA's AutoRejectSkill and AutoRejectOccupation read the topic from the talk
        // that runs now and fail when that talk is about something else, so its lists are asked here.
        static bool StrRefuses(Sim star, StrRefusedFn list, ulong topic)
        {
            foreach (Trait t in star.TraitManager.List)
            {
                List<ulong> no = list(t.TraitGuid);
                if (no != null && no.Contains(topic)) return true;
            }
            return false;
        }

        // The best topic he has himself: a skill, his job, his money. EA decides what is accepted and how much it is worth. A topic that a
        // trait of the star rules out is left alone. null: nothing of his works any more.
        static InteractionDefinition StrTopic(Sim a, Sim star)
        {
            InteractionDefinition best = null;
            float top = 0f;
            foreach (Skill k in a.SkillManager.List)
            {
                if (k == null || k.SkillLevel <= 0 || k.IsHiddenSkill(CASAGSAvailabilityFlags.HumanAdult) || StrRefuses(star, sStrNoSkill, (ulong)k.Guid)) continue;
                float p = sStrSkill(a, star, k.Guid, true);
                if (!StrBetter(p > top && sStrTakes(a, star, sStrSkill(a, star, k.Guid, false)), p, top)) continue;
                top = p;
                best = new TalkAboutSkill.Definition(k.Guid);
            }
            if (a.Occupation != null && !StrRefuses(star, sStrNoJob, (ulong)a.Occupation.CareerGuid))
            {
                OccupationNames job = (OccupationNames)a.Occupation.CareerGuid;
                float p = sStrJob(a, star, job, true);
                if (StrBetter(sStrTakes(a, star, sStrJob(a, star, job, false)), p, top)) { top = p; best = new TalkAboutOccupation.Definition(job); }
            }
            if (CelebrityManager.AutoRejectWealth(a, star) == null)
            {
                float p = sStrWealth(a, star, true);
                if (StrBetter(sStrTakes(a, star, sStrWealth(a, star, false)), p, top)) { top = p; best = (InteractionDefinition)Activator.CreateInstance(sStrWealthDef, new object[] { a.IsFemale }); }
            }
            return best;
        }

        // The star has just taken what he said. The next topic is no order of the player: it goes only when nothing waits, the player
        // can cancel it, and his next order comes right after the sentence that is being said.
        public static void StrGoOn(Sim a, Sim star)
        {
            int waiting = 0;
            foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i != null && i != a.CurrentInteraction && !i.Cancelled) waiting++;
            CelebrityManager m = star.CelebrityManager;
            if (!StrGoesOn(true, m.HasBeenImpressedBy(a.SimDescription), m.IsImpressCooldownInProgress(a.SimDescription), waiting)) return;
            InteractionDefinition what = StrTopic(a, star);
            if (what == null || !StrTry("impresson", kStrOn)) return;
            InteractionInstance next = what.CreateInstance(star, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            StrDone(a.InteractionQueue.AddNext(next), kStrOn);
        }

        static void StrSaid(Sim actor, Sim target)
        {
            try
            {
                InteractionInstance i = actor != null ? actor.CurrentInteraction : null;
                if (StrPlayer(actor) && target != null && i is ICelebrityImpressInteraction && !i.Autonomous && !i.Cancelled && !actor.HasExitReason(ExitReason.UserCanceled)) StrGoOn(actor, target);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStrOn + 2]++; }
        }

        public class StrSaidSkillHook
        {
            public static void SaidHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                SaidOrig(actor, target, interaction, topic, i);
                StrSaid(actor, target);
            }
            public static void SaidOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class StrSaidJobHook
        {
            public static void SaidHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                SaidOrig(actor, target, interaction, topic, i);
                StrSaid(actor, target);
            }
            public static void SaidOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class StrSaidWealthHook
        {
            public static void SaidHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                SaidOrig(actor, target, interaction, topic, i);
                StrSaid(actor, target);
            }
            public static void SaidOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class StrSaidNameHook
        {
            public static void SaidHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                SaidOrig(actor, target, interaction, topic, i);
                StrSaid(actor, target);
            }
            public static void SaidOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // Six small slips of EA's (docs/12470). Each has its own switch, all ON. No tuning changed, nothing of ours is in the save.
    //
    //   promfirstkissboth  [120171-120173] First kiss at the prom: only the teen the prom tells about got the First Kiss moodlet. The date gets it too.
    //   dishcharred        [120174-120176] The sink, dishwasher or synthesizer for a stack of dishes: a burnt one is skipped, as a broken one is.
    //   chessnoopp         [120177-120179] Phone, invite a chess opponent: nobody in town fits = the call is not offered, instead of a null error.
    //   oneshotcry         [120180-120182] The Crying Baby moodlet stays while a toddler still cries after a fall, a fright or a stolen candy.
    //   brawlsoloreset     [120183-120185] A Sim who joined a bar brawl alone and is reset leaves the brawl and its noise.
    //   weddingdaymood     [120186-120188] The partner from another household no longer keeps the Wedding Day mood after a party without a wedding.
    // Counters each: found while off / done / errors.
    public static partial class Fixes
    {
        const int kSlsKiss = 120171, kSlsDish = 120174, kSlsChess = 120177, kSlsCry = 120180, kSlsBrawl = 120183, kSlsWed = 120186;
        const int kSlsFirstKissEvent = 2;  // PromSituation.PromEvent.FirstKiss (private enum); checked by name in ApplySmallSlips

        static readonly Type sSlsPromEvent = typeof(PromSituation).GetNestedType("PromEvent", BindingFlags.NonPublic);
        static readonly MethodInfo sSlsPromDate = typeof(PromSituation).GetMethod("GetPromDate", kStaticAll, null, new Type[] { typeof(SimDescription) }, null);
        static readonly PropertyInfo sSlsHadKiss = typeof(SimDescription).GetProperty("HadFirstKiss", kInstAll);
        static readonly Type sSlsChessCall = typeof(Phone).GetNestedType("CallInviteOverChessOpponent", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sSlsChessDef = sSlsChessCall == null ? null : sSlsChessCall.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sSlsUpdSim = typeof(SimUpdate).GetField("mSim", kInstAll);
        static readonly Type sSlsJoin = typeof(BarBrawlSituation).GetNestedType("JoinBrawl", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sSlsJoinJig = sSlsJoin == null ? null : sSlsJoin.GetField("mJig", kInstAll);
        static readonly FieldInfo sSlsJigFx = typeof(BarBrawlSituation.BarBrawlJig).GetField("mVisualEffect", kInstAll);
        static readonly FieldInfo sSlsBrawlers = typeof(BarBrawlSituation).GetField("mParticipants", kInstAll);
        static readonly FieldInfo sSlsWedPairs = typeof(WeddingParty).GetField("mWeddingCandidates", kInstAll);
        static readonly FieldInfo sSlsWedAlarms = typeof(WeddingParty).GetField("mBuffAlarmHandles", kInstAll);

        delegate SimDescription SlsDateFn(SimDescription who);

        // After ApplyAutOffload: the hook on CalculateSimEnvironmentScore goes around that file's hook and its copy of EA's rule.
        static void ApplySmallSlips()
        {
            bool prom = sSlsPromEvent != null && sSlsPromDate != null && sSlsHadKiss != null && sSlsHadKiss.GetSetMethod(true) != null
                && Enum.GetName(sSlsPromEvent, kSlsFirstKissEvent) == "FirstKiss";
            if (prom) Patch(typeof(PromSituation), "ExecuteEventForActor", null, typeof(SlsPromHook), "EventHook", "EventOrig");
            else AppliedLog().Add("promfirstkissboth: PromSituation members not found, not patched");
            Patch(typeof(ServingContainer.ServingContainer_CleanUp), "CheckInUseAndRoutable", null, typeof(SlsDishHook), "CheckHook", "CheckOrig");
            if (sSlsChessDef != null) Patch(sSlsChessDef, "Test", null, typeof(SlsChessHook), "TestHook", "TestOrig");
            else AppliedLog().Add("chessnoopp: chess call not found, not patched");
            if (sSlsUpdSim != null) Patch(typeof(SimUpdate), "CalculateSimEnvironmentScore", null, typeof(SlsCryHook), "MoodHook", "MoodOrig");
            else AppliedLog().Add("oneshotcry: SimUpdate.mSim not found, not patched");
            if (sSlsJoinJig != null && sSlsJigFx != null && sSlsBrawlers != null) Patch(sSlsJoin, "Cleanup", null, typeof(SlsBrawlHook), "CleanupHook", "CleanupOrig");
            else AppliedLog().Add("brawlsoloreset: BarBrawlSituation members not found, not patched");
            if (sSlsWedPairs != null && sSlsWedAlarms != null) Patch(typeof(WeddingParty), "CleanUp", null, typeof(SlsWedHook), "EndHook", "EndOrig");
            else AppliedLog().Add("weddingdaymood: WeddingParty members not found, not patched");
        }

        static void SlsError(int slot, string name, Exception e) { if (PatchCounters()[slot + 2]++ < 3) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message); }

        // ---- promfirstkissboth ---------------------------------------------------------------------------------------
        // The event needs a date (GetEventWeight), so the other one is always the date.
        static Sim SlsKissDate(int promEvent, Sim actor)
        {
            if (promEvent != kSlsFirstKissEvent || actor == null) return null;
            SimDescription d = ((SlsDateFn)Bind(typeof(SlsDateFn), null, sSlsPromDate))(actor.SimDescription);
            return d == null || d.HadFirstKiss || d.CreatedSim == null || d.CreatedSim.BuffManager == null ? null : d.CreatedSim;
        }

        static void SlsKissGive(Sim date)
        {
            if (!date.SimDescription.HadFirstKiss) return;  // EA found nobody to kiss
            if (!ShortcutOn("promfirstkissboth")) { PatchCounters()[kSlsKiss]++; return; }
            // EA has just marked both, and the moodlet refuses a Sim who is marked: the mark is off while it is given.
            MethodInfo set = sSlsHadKiss.GetSetMethod(true);
            set.Invoke(date.SimDescription, new object[] { false });
            try { date.BuffManager.AddElement(BuffNames.FirstKiss, Origin.None); }
            finally { set.Invoke(date.SimDescription, new object[] { true }); }
            PatchCounters()[kSlsKiss + 1]++;
        }

        public class SlsPromHook
        {
            public void EventHook(int promEvent, Sim actor)
            {
                Sim date = null;
                try { date = SlsKissDate(promEvent, actor); } catch (Exception e) { SlsError(kSlsKiss, "promfirstkissboth", e); }
                EventOrig(promEvent, actor);
                if (date == null) return;
                try { SlsKissGive(date); } catch (Exception e) { SlsError(kSlsKiss, "promfirstkissboth", e); }
            }
            public void EventOrig(int promEvent, Sim actor) { }
        }

        // ---- dishcharred ---------------------------------------------------------------------------------------------
        public class SlsDishHook
        {
            public bool CheckHook(IGameObject obj, ref float score)
            {
                if (!CheckOrig(obj, ref score)) return false;
                if (!obj.Charred) return true;
                bool on = ShortcutOn("dishcharred");
                PatchCounters()[on ? kSlsDish + 1 : kSlsDish]++;
                return !on;
            }
            public bool CheckOrig(IGameObject obj, ref float score) { return false; }
        }

        // ---- chessnoopp ----------------------------------------------------------------------------------------------
        // EA's own conditions up to the line that reads the opponent.
        static bool SlsNoOpponent(Sim a, Phone phone)
        {
            if (a == null || phone == null || !phone.IsUsableBy(a) || !a.SkillManager.IsPlayerVisible(SkillNames.Logic)) return false;
            LogicSkill skill = a.SkillManager.GetSkill<LogicSkill>(SkillNames.Logic);
            return skill != null && a.LotCurrent.CountObjects<ChessTable>() != 0 && skill.ChessRankingNextChallenger == null;
        }

        public class SlsChessHook
        {
            public bool TestHook(Sim a, Phone target, bool isAutonomous, ref Sims3.SimIFace.GreyedOutTooltipCallback tip)
            {
                bool none = false;
                try { none = SlsNoOpponent(a, target); } catch (Exception e) { SlsError(kSlsChess, "chessnoopp", e); }
                if (none)
                {
                    bool on = ShortcutOn("chessnoopp");
                    PatchCounters()[on ? kSlsChess + 1 : kSlsChess]++;
                    if (on) return false;
                }
                return TestOrig(a, target, isAutonomous, ref tip);
            }
            public bool TestOrig(Sim a, Phone target, bool isAutonomous, ref Sims3.SimIFace.GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- oneshotcry ----------------------------------------------------------------------------------------------
        // The toddler of this Sim's Crying Baby moodlet, if it cries in the same room for a reason that EA's rule does not ask for.
        static Sim SlsCrier(Sim s)
        {
            if (s == null || s.BuffManager == null || s.RabbitHoleCurrent != null) return null;
            BuffCryingBaby.BuffInstanceCryingBaby cry = s.BuffManager.GetElement(BuffNames.CryingBaby) as BuffCryingBaby.BuffInstanceCryingBaby;
            Sim baby = cry == null ? null : cry.Baby;
            if (baby == null || baby.HasBeenDestroyed || !baby.InWorld || baby.IdleManager == null || baby.LotCurrent != s.LotCurrent || baby.RoomId != s.RoomId) return null;
            // EA's one branch that waits (a Sim at work switches his music player off): the mark must not outlast the call, so that Sim is left to EA.
            if (s.Occupation != null && s.Occupation.IsAtWork && s.BuffManager.HasElement(BuffNames.EnjoyingMusic)) return null;
            return baby.CurrentInteraction is TimedCry && !baby.IdleManager.IsCryingOnLot && !baby.IdleManager.IsCryingOnRoom ? baby : null;
        }

        public class SlsCryHook
        {
            public void MoodHook()
            {
                Sim baby = null;
                try
                {
                    baby = SlsCrier(sSlsUpdSim.GetValue((SimUpdate)(object)this) as Sim);
                    if (baby != null)
                    {
                        bool on = ShortcutOn("oneshotcry");
                        PatchCounters()[on ? kSlsCry + 1 : kSlsCry]++;
                        if (!on) baby = null;
                    }
                }
                catch (Exception e) { baby = null; SlsError(kSlsCry, "oneshotcry", e); }
                if (baby == null) { MoodOrig(); return; }
                // For this one call the toddler counts as crying for the room; the rule (EA's and AutOffload.cs's copy) then keeps the moodlet.
                baby.IdleManager.cryingCauses |= IdleManager.CryingReasons.SocialWarning;
                try { MoodOrig(); }
                finally { baby.IdleManager.cryingCauses &= ~IdleManager.CryingReasons.SocialWarning; }
            }
            public void MoodOrig() { }
        }

        // ---- brawlsoloreset ------------------------------------------------------------------------------------------
        // EA forgets the jig at the normal end. One that is still there means the fight was cut off.
        static BarBrawlSituation SlsCutOff(object join, out Sim who, out bool loud)
        {
            who = ((Sims3.Gameplay.Interactions.InteractionInstance)join).InstanceActor; loud = false;
            BarBrawlSituation.BarBrawlJig jig = sSlsJoinJig.GetValue(join) as BarBrawlSituation.BarBrawlJig;
            BarBrawlSituation b = jig == null ? null : jig.Situation;
            if (b == null || who == null || b.SituationExited || !((List<Sim>)sSlsBrawlers.GetValue(b)).Contains(who)) return null;
            loud = sSlsJigFx.GetValue(jig) != null && b.Jig != null && !b.Jig.HasBeenDestroyed;  // EA starts the effect right before it counts the noise
            return b;
        }

        public class SlsBrawlHook
        {
            public void CleanupHook()
            {
                BarBrawlSituation b = null; Sim who = null; bool loud = false;
                try { b = SlsCutOff(this, out who, out loud); } catch (Exception e) { SlsError(kSlsBrawl, "brawlsoloreset", e); }
                CleanupOrig();
                if (b == null) return;
                try
                {
                    if (!ShortcutOn("brawlsoloreset")) { PatchCounters()[kSlsBrawl]++; return; }
                    ((List<Sim>)sSlsBrawlers.GetValue(b)).Remove(who);
                    if (loud) b.UpdateSound(-1);
                    PatchCounters()[kSlsBrawl + 1]++;
                }
                catch (Exception e) { SlsError(kSlsBrawl, "brawlsoloreset", e); }
            }
            public void CleanupOrig() { }
        }

        // ---- weddingdaymood ------------------------------------------------------------------------------------------
        // EA gives the mood to the host's couple, but looks only at Sims of the host's household when the party ends.
        static void SlsWedEnd(WeddingParty party)
        {
            List<Sim> own = sSlsWedPairs.GetValue(party) as List<Sim>;
            if (own == null) return;
            foreach (Sim s in own)
            {
                Sim p = s == null || s.IsMarried || s.Partner == null ? null : s.Partner.CreatedSim;
                if (p == null || p.HasBeenDestroyed || p.IsMarried || own.Contains(p) || (party.Host != s && party.Host != p)) continue;
                List<AlarmHandle> alarms = sSlsWedAlarms.GetValue(party) as List<AlarmHandle>;
                bool mood = p.BuffManager.HasElement(BuffNames.WeddingDay);
                if (!mood && (alarms == null || alarms.Count == 0)) continue;
                if (!ShortcutOn("weddingdaymood")) { PatchCounters()[kSlsWed]++; continue; }
                if (alarms != null) foreach (AlarmHandle h in alarms) p.RemoveAlarm(h);  // called off before the day: no mood later
                if (mood)
                {
                    p.BuffManager.RemoveElement(BuffNames.WeddingDay);
                    p.BuffManager.AddElement(BuffNames.MissedWedding, Origin.FromWedding);
                }
                PatchCounters()[kSlsWed + 1]++;
            }
        }

        public class SlsWedHook
        {
            public void EndHook()
            {
                try { SlsWedEnd((WeddingParty)(object)this); } catch (Exception e) { SlsError(kSlsWed, "weddingdaymood", e); }
                EndOrig();
            }
            public void EndOrig() { }
        }
    }
}

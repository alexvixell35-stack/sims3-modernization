using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Dating and break-up fixes (docs/2050). Eight EA defects in dates, groups, the wedding ceremony and two romance tests;
    // simler90's core has the same code [verified, decompiled]. A fix that changes what happens to household Sims is a base
    // switch (never a household, selected or unknown-scope Sim) plus an `...hh` switch that widens it, both default on (EA
    // bugs, EA's own path); a gate on an NPC call or a menu test is one switch, default on. Rules: DatingFixCore.cs,
    // tools/selftest/datingfix. No counters, nothing saved; the numbers are statics read by DatingFixCheck.
    //
    // 1. datenpcask: a date an NPC asked for (AttractionDateCall -> InviteToLotSituation, or the NPC's accepted Ask on Date)
    //    is led by the NPC, and ScoreDateParticipant returns at once for a leader that is not selectable: no date result,
    //    no cooldown, no FinishDateEvent, no liking change, no "Go on Nth date" progress. StartGroupingSituation runs with
    //    the two Sims swapped, so the selectable Sim leads, when that builds the same new two-Sim date (DatingFixCore.LeadSwap).
    // 2. jiltbreakup: Cancel Wedding breaks up (AddHeartBroken, BreakUp) but its social row has no LTR bits, so the
    //    engagement bit stays and the pair stays Fiance(e) without partners. After EA's WeddingCanceled.Init with a jilter,
    //    EA's Relationship.SetInteractionBitsAfterBreakup (the Ask to Break Up path). Carried by WcHook (WeddingCancel.cs).
    // 3. dateresult: ScoreDateParticipant returns for a selectable leaving Sim before the Great / Bad Date result, so dates
    //    between two household Sims never get it. After EA's method the same ShowDateGroupResult call is made for them.
    // 4. groupmotiveraise: joining a group sets Fun and Social to kMax(Date)MotiveValue (shipped 10, commented 50-100),
    //    lowering them; the other four motives are raised only. Fun and Social are put back when the join lowered them.
    // 5. attractioncallgate: an attracted NPC's daily date call ignores the relationship. The call is skipped below the
    //    gift/letter liking floor, between enemies, for an age pair EA's date test refuses, or in the bad-date cooldown.
    // 6. nemesispartner: Declare Nemesis on a steady, fiance(e) or spouse is a hidden break-up (or nothing visible); the
    //    menu test hides it while the pair is Partner, Fiancee or Spouse.
    // 7. phonedatecooldown: the phone's Ask on Date exempts the receiver's Hopeless Romantic from the bad-date cooldown;
    //    in person the asker (Hopeless Romantic or Raspberry Romance) is exempt. The phone test uses the caller.
    // 8. ceremonylisten: WeddingCeremony's two listeners are [Persistable(false)] and PostLoad re-adds them only when set,
    //    so after a load a ring Sim's death no longer ends the ceremony and a deleted arch stays referenced. PostLoad adds
    //    the missing ones as the constructor does.
    public static partial class Fixes
    {
        static readonly MethodInfo sDfScoreReason = typeof(GroupingSituation).GetMethod("CheckForScoreReason", kInstAll, null, new Type[] { typeof(GroupingSituation.LeavingReasons), typeof(Sim) }, null);
        static readonly MethodInfo sDfHappiness = typeof(GroupingSituation).GetMethod("GetLeavingHappiness", kInstAll, null, new Type[] { typeof(Sim), typeof(bool) }, null);
        static readonly MethodInfo sDfShowResult = typeof(GroupingSituation).GetMethod("ShowDateGroupResult", kInstAll, null, new Type[] { typeof(IEnumerable<Sim>), typeof(GroupingSituation.HappinessLevel), typeof(bool) }, null);
        static readonly FieldInfo sDfDateStart = typeof(GroupingSituation).GetField("mTimeSinceRomanticGroup", kInstAll);
        static readonly FieldInfo sDfAttrRel = typeof(AttractionNPCBehaviorController).GetField("mParentRelationship", kInstAll);
        static readonly FieldInfo sDfCallChance = typeof(AttractionNPCBehaviorController).GetField("kAttractionPhoneCallChance", kStaticAll);
        static readonly FieldInfo sDfLtrFloor = typeof(AttractionNPCBehaviorController).GetField("kAttractionLTRThresholds", kStaticAll);
        static readonly Type sDfPhoneDef = DfNested(typeof(Phone), "CallInviteToLot", "Definition");
        static readonly FieldInfo sDfPhoneReceiver = sDfPhoneDef == null ? null : sDfPhoneDef.GetField("Receiver", kInstAll);
        static readonly FieldInfo sDfPhoneIsDate = sDfPhoneDef == null ? null : sDfPhoneDef.GetField("IsDate", kInstAll);
        static readonly FieldInfo sDfArchListener = typeof(WeddingCeremony).GetField("mListenerArchDisposed", kInstAll);
        static readonly FieldInfo sDfDiedListener = typeof(WeddingCeremony).GetField("mListenerSimDied", kInstAll);
        static readonly MethodInfo sDfOnArch = typeof(WeddingCeremony).GetMethod("OnArchDisposed", kInstAll, null, new Type[] { typeof(Event) }, null);
        static readonly MethodInfo sDfOnDied = typeof(WeddingCeremony).GetMethod("OnSimDied", kInstAll, null, new Type[] { typeof(Event) }, null);
        static int sDfLogFrom = -1, sDfLogTo = -1;  // ApplyDating's Patch lines in the applied log (Patch adds one per call)
        static int sDfLead, sDfJilt, sDfResult, sDfMotive, sDfCall, sDfNemesis, sDfPhone, sDfListen, sDfErrors;

        static Type DfNested(Type t, string outer, string inner)
        {
            const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic;
            Type o = t.GetNestedType(outer, f);
            return o == null ? null : o.GetNestedType(inner, f);
        }

        // after ApplyWeddingCancel: jiltbreakup rides on its WcHook (WeddingCanceled.Init is swapped once)
        static void ApplyDating()
        {
            if (sDfScoreReason == null || sDfHappiness == null || sDfShowResult == null || sDfDateStart == null) AppliedLog().Add("dateresult: not found: GroupingSituation CheckForScoreReason / GetLeavingHappiness / ShowDateGroupResult / mTimeSinceRomanticGroup");
            if (sDfAttrRel == null || sDfCallChance == null) AppliedLog().Add("attractioncallgate: not found: AttractionNPCBehaviorController mParentRelationship / kAttractionPhoneCallChance");
            if (sDfPhoneReceiver == null || sDfPhoneIsDate == null) AppliedLog().Add("phonedatecooldown: not found: Phone.CallInviteToLot.Definition");
            if (sDfArchListener == null || sDfDiedListener == null || sDfOnArch == null || sDfOnDied == null) AppliedLog().Add("ceremonylisten: not found: WeddingCeremony listener members");
            sDfLogFrom = AppliedLog().Count;
            Patch(typeof(GroupingSituation), "StartGroupingSituation", new Type[] { typeof(Sim), typeof(Sim), typeof(bool) }, typeof(DfStartHook), "StartHook", "StartOrig");
            Patch(typeof(GroupingSituation), "ScoreDateParticipant", new Type[] { typeof(Sim), typeof(GroupingSituation.LeavingReasons), typeof(bool) }, typeof(DfScoreHook), "ScoreHook", "ScoreOrig");
            Patch(typeof(GroupingSituation), "AddParticpant", new Type[] { typeof(Sim) }, typeof(DfAddHook), "AddHook", "AddOrig");
            Patch(typeof(AttractionNPCBehaviorController), "AttractionDateAlarm", Type.EmptyTypes, typeof(DfCallHook), "AlarmHook", "AlarmOrig");
            Patch(typeof(SocialTest), "TestDeclareNemesis", new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(DfNemesisHook), "TestHook", "TestOrig");
            Patch(sDfPhoneDef, "Test", new Type[] { typeof(Sim), typeof(Phone), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(DfPhoneHook), "TestHook", "TestOrig");
            Patch(typeof(WeddingCeremony), "PostLoad", Type.EmptyTypes, typeof(DfCeremonyHook), "PostLoadHook", "PostLoadOrig");
            sDfLogTo = AppliedLog().Count;
        }

        // ---- 1. datenpcask -----------------------------------------------------------------------------------------
        static bool DfLeadSwap(Sim initiator, Sim receiver, bool askedForADate)
        {
            if (!askedForADate || initiator == null || receiver == null || !ShortcutOn("datenpcask")) return false;
            if (!DatingFixCore.LeadSwap(true, initiator.IsSelectable, receiver.IsSelectable, initiator.GetSituationOfType<GroupingSituation>() != null,
                receiver.GetSituationOfType<GroupingSituation>() != null, GroupingSituation.DoesGroupingSituationExistForFamily(receiver),
                GroupingSituation.CanStartGroupingSituation(receiver, initiator))) return false;
            return DatingFixCore.Applies(true, ShortcutOn("datenpcaskhh"), IsPlayerSim(initiator) || IsPlayerSim(receiver));
        }

        public class DfStartHook
        {
            public static GroupingSituation StartHook(Sim initiator, Sim receiver, bool askedForADate)
            {
                bool swap = false;
                try { swap = Fixes.DfLeadSwap(initiator, receiver, askedForADate); } catch (Exception) { sDfErrors++; swap = false; }
                if (!swap) return StartOrig(initiator, receiver, askedForADate);
                sDfLead++;
                return StartOrig(receiver, initiator, askedForADate);
            }
            public static GroupingSituation StartOrig(Sim initiator, Sim receiver, bool askedForADate) { return null; } // receives GroupingSituation.StartGroupingSituation's original header
        }

        // ---- 2. jiltbreakup (called by WcHook after EA's WeddingCanceled.Init) -------------------------------------
        internal static void DfJilt(object state, WeddingCeremony parent)
        {
            try
            {
                if (!ShortcutOn("jiltbreakup") || parent == null || sWcJilter == null) return;
                Sim jilter = sWcJilter.GetValue(state) as Sim;
                if (jilter == null) return;
                Sim jilted = jilter != parent.RingGiver ? parent.RingGiver : parent.RingReceiver;
                Relationship r = jilted == null ? null : Relationship.Get(jilter, jilted, false);
                if (r == null || r.LTR == null) return;
                LongTermRelationship ltr = r.LTR;
                if (!DatingFixCore.JiltReset(true, ltr.HasInteractionBit(LongTermRelationship.InteractionBits.Propose),
                    ltr.HasInteractionBit(LongTermRelationship.InteractionBits.MakeCommitment), ltr.HasInteractionBit(LongTermRelationship.InteractionBits.Marry))) return;
                if (!DatingFixCore.Applies(true, ShortcutOn("jiltbreakuphh"), IsPlayerSim(jilter) || IsPlayerSim(jilted))) return;
                r.SetInteractionBitsAfterBreakup();
                sDfJilt++;
            }
            catch (Exception) { sDfErrors++; }
        }

        // ---- 3. dateresult -----------------------------------------------------------------------------------------
        // The level EA would give the date result, read before EA's method (the same state it reads); kNoResult = EA's path.
        static int DfDateLevel(GroupingSituation gs, Sim participant, GroupingSituation.LeavingReasons reason, bool show, out bool tns)
        {
            tns = false;
            if (participant == null || !gs.RomanticGrouping || sDfShowResult == null || sDfHappiness == null || sDfScoreReason == null || sDfDateStart == null
                || !ShortcutOn("dateresult")) return DatingFixCore.kNoResult;
            Sim leader = gs.Leader, other;
            bool inDate = gs.IsSimInDate(participant, out other);
            // EA returns before any scoring for an unselectable leader
            if (leader == null || !leader.IsSelectable || !DatingFixCore.FixResult(true, participant.IsSelectable, inDate, other != null && other.IsSelectable, show)) return DatingFixCore.kNoResult;
            if (!(bool)sDfScoreReason.Invoke(gs, new object[] { reason, participant })) return DatingFixCore.kNoResult;
            if (!DatingFixCore.Applies(true, ShortcutOn("dateresulthh"), IsPlayerSim(participant) || IsPlayerSim(other))) return DatingFixCore.kNoResult;
            int level = (int)(GroupingSituation.HappinessLevel)sDfHappiness.Invoke(gs, new object[] { participant, true });
            bool early = SimClock.ElapsedTime(TimeUnit.Hours, (DateAndTime)sDfDateStart.GetValue(gs)) < GroupingSituation.kMinimumTimeForSuccessfulDate;
            tns = DatingFixCore.DateTns((int)reason, early);
            return DatingFixCore.DateLevel(level, early, gs.Count, (int)reason);
        }

        public class DfScoreHook
        {
            public void ScoreHook(Sim participant, GroupingSituation.LeavingReasons reason, bool showGroupResult)
            {
                GroupingSituation gs = (GroupingSituation)(object)this;
                int level = DatingFixCore.kNoResult;
                bool tns = false;
                try { level = Fixes.DfDateLevel(gs, participant, reason, showGroupResult, out tns); } catch (Exception) { sDfErrors++; level = DatingFixCore.kNoResult; }
                ScoreOrig(participant, reason, showGroupResult);
                if (level == DatingFixCore.kNoResult) return;
                try
                {
                    IEnumerable<Sim> members = gs.Participants;
                    if (members == null) return;
                    // EA's call below its selectable return: notice to the leader, Great / Bad Date to every selectable member
                    sDfShowResult.Invoke(gs, new object[] { new List<Sim>(members), (GroupingSituation.HappinessLevel)level, tns });
                    sDfResult++;
                }
                catch (Exception) { sDfErrors++; }
            }
            public void ScoreOrig(Sim participant, GroupingSituation.LeavingReasons reason, bool showGroupResult) { } // receives GroupingSituation.ScoreDateParticipant's original header
        }

        // ---- 4. groupmotiveraise -----------------------------------------------------------------------------------
        static Motive[] DfJoinMotives(Sim participant)
        {
            if (participant == null || !ShortcutOn("groupmotiveraise")) return null;
            if (!DatingFixCore.Applies(true, ShortcutOn("groupmotiveraisehh"), IsPlayerSim(participant))) return null;
            Motives ms = participant.Motives;
            return ms == null ? null : new Motive[] { ms.GetMotive(CommodityKind.Fun), ms.GetMotive(CommodityKind.Social) };
        }

        // EA's Fun write (OnParticpantAdded) with the value from before the join, then the UI state from before it
        static void DfRaise(Sim participant, Motive m, float value, float delta, Motives.MotiveChangeArrows arrow, Motives.MotiveChangeArrows target)
        {
            if (m == null || DatingFixCore.RaiseOnly(value, m.Value) == m.Value) return;
            bool decay = m.HasDecay;
            m.SetDecay(true);
            m.SetValue(participant, value, 1f);
            m.SetDecay(decay);
            m.Delta = delta;
            m.UIArrow = arrow;
            m.TargetUIArrow = target;
            sDfMotive++;
        }

        public class DfAddHook
        {
            public void AddHook(Sim participant)
            {
                Motive[] ms = null;
                float[] v = null;
                Motives.MotiveChangeArrows[] a = null;
                try
                {
                    ms = Fixes.DfJoinMotives(participant);
                    if (ms != null)
                    {
                        v = new float[4];
                        a = new Motives.MotiveChangeArrows[4];
                        for (int i = 0; i < 2; i++)
                        {
                            if (ms[i] == null) continue;
                            v[2 * i] = ms[i].Value; v[2 * i + 1] = ms[i].Delta;
                            a[2 * i] = ms[i].UIArrow; a[2 * i + 1] = ms[i].TargetUIArrow;
                        }
                    }
                }
                catch (Exception) { sDfErrors++; ms = null; }
                AddOrig(participant);
                if (ms == null) return;
                // shortcut: any Fun / Social drop during the join counts as EA's (its own code lowers nothing else; a listener of its events could, none known; docs/2050)
                try { for (int i = 0; i < 2; i++) Fixes.DfRaise(participant, ms[i], v[2 * i], v[2 * i + 1], a[2 * i], a[2 * i + 1]); }
                catch (Exception) { sDfErrors++; }
            }
            public void AddOrig(Sim participant) { } // receives GroupingSituation.AddParticpant's original header
        }

        // ---- 5. attractioncallgate ---------------------------------------------------------------------------------
        static bool DfCallBlocked(AttractionNPCBehaviorController c)
        {
            if (sDfAttrRel == null || sDfCallChance == null || !ShortcutOn("attractioncallgate")) return false;
            Relationship r = sDfAttrRel.GetValue(c) as Relationship;
            if (r == null || r.LTR == null || r.SimDescriptionA == null || r.SimDescriptionB == null) return false;
            Sim sel = r.GetASelectableSimIfAny();
            if (sel == null) return false;  // EA's own validity check ends the controller
            SimDescription caller = r.GetOtherSimDescription(sel.SimDescription), a = r.SimDescriptionA, b = r.SimDescriptionB;
            float[] floor = sDfLtrFloor == null ? null : sDfLtrFloor.GetValue(null) as float[];
            TraitManager tm = caller == null ? null : caller.TraitManager;
            Sim cs = caller == null ? null : caller.CreatedSim;
            bool exempt = tm == null || tm.HasElement(TraitNames.HopelessRomantic) || (cs != null && cs.BuffManager != null && cs.BuffManager.HasElement(BuffNames.RaspberryRomance));
            return DatingFixCore.CallBlocked(r.LTR.Liking, floor != null && floor.Length > 0 ? floor[0] : float.MinValue, r.AreEnemies(),
                DatingFixCore.DateAge(a.YoungAdultOrAbove, b.YoungAdultOrAbove, a.Teen, b.Teen),
                DatingFixCore.Cooldown(SimClock.ElapsedTime(TimeUnit.Hours, r.WhenLastHadBadDate), GroupingSituation.kBadDateCooldownTime, exempt));
        }

        public class DfCallHook
        {
            public void AlarmHook()
            {
                bool block = false;
                try { block = Fixes.DfCallBlocked((AttractionNPCBehaviorController)(object)this); } catch (Exception) { sDfErrors++; block = false; }
                if (!block) { AlarmOrig(); return; }
                // EA's no-call path (validity check, next day's alarm) with a 0% chance; the alarm runs on the sim thread
                float chance = (float)sDfCallChance.GetValue(null);
                sDfCallChance.SetValue(null, 0f);
                try { AlarmOrig(); }
                finally { sDfCallChance.SetValue(null, chance); }
                sDfCall++;
            }
            public void AlarmOrig() { } // receives AttractionNPCBehaviorController.AttractionDateAlarm's original header
        }

        // ---- 6. nemesispartner -------------------------------------------------------------------------------------
        static bool DfNemesisHidden(Sim actor, Sim target)
        {
            if (actor == null || target == null || !ShortcutOn("nemesispartner")) return false;
            Relationship r = Relationship.Get(actor, target, false);
            return r != null && DatingFixCore.NemesisHidden((int)r.CurrentLTR);
        }

        public class DfNemesisHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ok = TestOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback);
                if (!ok || OnWorker()) return ok;
                try { if (Fixes.DfNemesisHidden(actor, target)) { sDfNemesis++; return false; } }
                catch (Exception) { sDfErrors++; }
                return ok;
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SocialTest.TestDeclareNemesis's original header
        }

        // ---- 7. phonedatecooldown ----------------------------------------------------------------------------------
        static int DfPhoneWhat(object def, Sim a, out Relationship r)
        {
            r = null;
            if (a == null || sDfPhoneReceiver == null || sDfPhoneIsDate == null || !ShortcutOn("phonedatecooldown")) return DatingFixCore.kPhoneEa;
            SimDescription rec = sDfPhoneReceiver.GetValue(def) as SimDescription;
            if (rec == null || !(bool)sDfPhoneIsDate.GetValue(def)) return DatingFixCore.kPhoneEa;
            r = Relationship.Get(a.SimDescription, rec, false);
            if (r == null) return DatingFixCore.kPhoneEa;
            TraitManager rt = rec.TraitManager, at = a.TraitManager;
            bool cool = SimClock.ElapsedTime(TimeUnit.Hours, r.WhenLastHadBadDate) < GroupingSituation.kBadDateCooldownTime;
            return DatingFixCore.PhoneWhat(cool, rt == null || rt.HasElement(TraitNames.HopelessRomantic),
                at == null || at.HasElement(TraitNames.HopelessRomantic) || (a.BuffManager != null && a.BuffManager.HasElement(BuffNames.RaspberryRomance)));
        }

        public class DfPhoneHook
        {
            public bool TestHook(Sim a, Phone target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                int what = DatingFixCore.kPhoneEa;
                Relationship r = null;
                // the worker (AutShadow) takes EA's test: the lift below writes the pair for the length of the call
                if (!OnWorker()) { try { what = Fixes.DfPhoneWhat(this, a, out r); } catch (Exception) { sDfErrors++; what = DatingFixCore.kPhoneEa; } }
                if (what == DatingFixCore.kPhoneLift)
                {
                    DateAndTime bad = r.WhenLastHadBadDate;
                    r.WhenLastHadBadDate = new DateAndTime(0L);  // EA's cooldown check passes: the caller is exempt, as in person
                    sDfPhone++;
                    try { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); }
                    finally { r.WhenLastHadBadDate = bad; }
                }
                bool ok = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (!ok || what != DatingFixCore.kPhoneBlock) return ok;
                greyedOutTooltipCallback = InteractionInstance.CreateTooltipCallback(GroupingSituation.LocalizeString("BadDateCooldownTooltip"));
                sDfPhone++;
                return false;
            }
            public bool TestOrig(Sim a, Phone target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Phone.CallInviteToLot.Definition.Test's original header
        }

        // ---- 8. ceremonylisten -------------------------------------------------------------------------------------
        static void DfListen(WeddingCeremony w)
        {
            if (sDfArchListener == null || sDfDiedListener == null || sDfOnArch == null || sDfOnDied == null || !ShortcutOn("ceremonylisten")) return;
            if (!DatingFixCore.Applies(true, ShortcutOn("ceremonylistenhh"), IsPlayerSim(w.RingGiver) || IsPlayerSim(w.RingReceiver))) return;
            if (DatingFixCore.ReArm(sDfDiedListener.GetValue(w) != null, true))
            {
                sDfDiedListener.SetValue(w, EventTracker.AddListener(EventTypeId.kSelectableSimDied, (ProcessEventDelegate)Bind(typeof(ProcessEventDelegate), w, sDfOnDied)));
                sDfListen++;
            }
            GameObject arch = w.WeddingArch as GameObject;
            if (DatingFixCore.ReArm(sDfArchListener.GetValue(w) != null, arch != null))
            {
                sDfArchListener.SetValue(w, EventTracker.AddListener(EventTypeId.kEventObjectDisposed, (ProcessEventDelegate)Bind(typeof(ProcessEventDelegate), w, sDfOnArch), null, arch));
                sDfListen++;
            }
        }

        public class DfCeremonyHook
        {
            public void PostLoadHook()
            {
                PostLoadOrig();
                try { Fixes.DfListen((WeddingCeremony)(object)this); } catch (Exception) { sDfErrors++; }
            }
            public void PostLoadOrig() { } // receives WeddingCeremony.PostLoad's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        // the swaps Patch refused, with its reason ("Target.Method: reason"; "; " between them)
        static string DfMissed()
        {
            if (sDfLogFrom < 0 || sDfLogTo < sDfLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sDfLogFrom; i < sDfLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        static string DfSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // 'status': hooks in place (7 on a full install: the 7 Patch calls of ApplyDating), the swaps refused (missed=, with
        // Patch's reason), wc-hook (WcHook on WeddingCanceled.Init, which carries jiltbreakup) and, per fix, how often it acted
        // this session: dates led by the selectable Sim, jilts reset, date results shown, Fun / Social values kept, NPC
        // date calls skipped, Declare Nemesis tests hidden, phone tests changed, listeners re-added.
        public static string DatingFixCheck(string op)
        {
            if (op != "status") return "datingfix <status>";
            int hooks = EpSwapCount(typeof(DfStartHook)) + EpSwapCount(typeof(DfScoreHook)) + EpSwapCount(typeof(DfAddHook)) + EpSwapCount(typeof(DfCallHook))
                + EpSwapCount(typeof(DfNemesisHook)) + EpSwapCount(typeof(DfPhoneHook)) + EpSwapCount(typeof(DfCeremonyHook));
            string missing = (sDfScoreReason == null || sDfHappiness == null || sDfShowResult == null || sDfDateStart == null ? " GroupingSituation-members" : "")
                + (sDfAttrRel == null || sDfCallChance == null ? " AttractionNPCBehaviorController-members" : "")
                + (sDfPhoneReceiver == null || sDfPhoneIsDate == null ? " Phone.CallInviteToLot.Definition" : "")
                + (sDfArchListener == null || sDfDiedListener == null || sDfOnArch == null || sDfOnDied == null ? " WeddingCeremony-listeners" : "")
                + (sWcJilter == null ? " WeddingCanceled.mJilter" : "");
            return "datingfix: status hooks=" + hooks + "/7 missed=" + DfMissed() + " wc-hook=" + EpSwapCount(typeof(WcHook))
                + " datenpcask=" + sDfLead + " jiltbreakup=" + sDfJilt + " dateresult=" + sDfResult + " groupmotiveraise=" + sDfMotive
                + " attractioncallgate=" + sDfCall + " nemesispartner=" + sDfNemesis + " phonedatecooldown=" + sDfPhone + " ceremonylisten=" + sDfListen
                + " errors=" + sDfErrors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + DfSw("datenpcask") + DfSw("jiltbreakup") + DfSw("dateresult") + DfSw("groupmotiveraise") + DfSw("ceremonylisten")
                + (ShortcutOn("attractioncallgate") ? "1" : "0") + (ShortcutOn("nemesispartner") ? "1" : "0") + (ShortcutOn("phonedatecooldown") ? "1" : "0");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.DynamicChallenges;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.ChallengeDelegates;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of SmallSlips.cs (docs/12650). Every reading is EA's own method, called directly; forced is only the state before it, put back in
    // the same command (grave: by its reader, at the end).
    public static partial class Fixes
    {
        const BindingFlags kSlpStat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // The names the ropes ask for, all of them.
        static string SlpRope()
        {
            string blank = "";
            foreach (OccultTypes o in Enum.GetValues(typeof(OccultTypes)))
                if (o != OccultTypes.None && o != OccultTypes.Ghost && string.IsNullOrEmpty(OccultManager.GetPluralOccultName(o))) blank += (blank == "" ? "" : " ") + o;
            string wolf = OccultManager.GetPluralOccultName(OccultTypes.Werewolf), friend = OccultManager.GetPluralOccultName(OccultTypes.ImaginaryFriend);
            string one = OccultManager.GetSingularOccultName(OccultTypesAll.Werewolf), vamp = OccultManager.GetPluralOccultName(OccultTypes.Vampire);
            if (string.IsNullOrEmpty(one) || string.IsNullOrEmpty(vamp)) return "no singular or vampire text; verdict: SETUP";
            bool healthy = OccultManager.GetPluralOccultName(OccultTypes.None) == "" && vamp != OccultManager.GetSingularOccultName(OccultTypesAll.Vampire);
            return "blank: " + (blank == "" ? "none" : blank) + ", names '" + wolf + "' '" + friend + "', vampires '" + vamp + "' EA's own: " + healthy
                + "; verdict: " + (!healthy ? "WRONG" : wolf == "" && friend == "" ? "BROKEN" : blank == "" && wolf == one ? "FIXED" : "WRONG");
        }

        delegate ActiveNodeBase.CheckResult SlpWish(ActiveDreamNode node);
        delegate ChallengeCheckResult SlpChallenge(ChallengeNode node, Sim owner);

        // The selected Sim knows every harp piece, then one less.
        static string SlpHarp(Sim me)
        {
            int all = LaserHarpSkill.LaserHarpCompositions.Count, guitar = Sims3.Gameplay.Skills.Guitar.GuitarCompositions.Count;
            if (all < 2 || all >= guitar || me.SimDescription.ChildOrBelow) return "harp pieces " + all + ", guitar " + guitar + "; verdict: SETUP";
            FieldInfo known = typeof(BandSkill).GetField("mKnownCompositions", kInstAll);
            ActiveDreamNode node = (ActiveDreamNode)Activator.CreateInstance(typeof(ActiveDreamNode), true);
            typeof(ActiveNodeBase).GetField("mOwner", kInstAll).SetValue(node, me);
            const string name = "LearnANewLaserHarpCompositionCheckFunction";
            SlpWish wish = (SlpWish)Bind(typeof(SlpWish), null, typeof(DreamsAndPromisesDelegateFunctions).GetMethod(name, kSlpStat));
            SlpChallenge dare = (SlpChallenge)Bind(typeof(SlpChallenge), null, typeof(ChallengeDelegateFunctions).GetMethod(name, kSlpStat));
            bool had = me.SkillManager.HasElement(SkillNames.LaserHarp);
            BandSkill skill = (had ? me.SkillManager.GetSkill<LaserHarpSkill>(SkillNames.LaserHarp) : me.SkillManager.AddElement(SkillNames.LaserHarp)) as BandSkill;
            if (skill == null) return "no harp skill; verdict: SETUP";
            object old = known.GetValue(skill);
            try
            {
                List<Sims3.Gameplay.Skills.Guitar.Composition> list = new List<Sims3.Gameplay.Skills.Guitar.Composition>(LaserHarpSkill.LaserHarpCompositions);
                known.SetValue(skill, list);
                bool w = wish(node) != ActiveNodeBase.CheckResult.kThrowAway, d = dare(null, me) != ChallengeCheckResult.kThrowAway;
                list.RemoveAt(list.Count - 1);
                bool w1 = wish(node) != ActiveNodeBase.CheckResult.kThrowAway, d1 = dare(null, me) != ChallengeCheckResult.kThrowAway;
                return "knows " + all + " of " + all + " (guitar " + guitar + "): wish offered " + w + ", challenge " + d + "; one missing: " + w1 + ", " + d1
                    + "; verdict: " + (!w1 || !d1 ? "WRONG" : w && d ? "BROKEN" : !w && !d ? "FIXED" : "WRONG");
            }
            finally
            {
                known.SetValue(skill, old);
                if (!had) me.SkillManager.RemoveElement(SkillNames.LaserHarp);
            }
        }

        // grave: EA's turning action on the selected Sim, with a reader beside it that compares every turn with the clock's ticks.
        const int kSlpSamples = 100;
        const float kSlpEven = 0.01f;  // degrees; EA's float is off by more than that from the second day on
        static string sSlpGrave = "not started; verdict: SETUP";
        static readonly CommodityKind[] sSlpMotives = { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social };

        static string SlpGrave(Sim me)
        {
            if (SimClock.CurrentTicks < SimClock.ConvertToTicks(2f, TimeUnit.Days)) return "save younger than two days; verdict: SETUP";
            sSlpGrave = "still waiting for the action; verdict: SETUP";
            InteractionInstance ia = Urnstone.HolographicGraveSimWait.Singleton.CreateInstance(me, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!me.InteractionQueue.AddNext(ia)) return "action refused; verdict: SETUP";
            Simulator.AddObject(new LoopTask(delegate { SlpGraveRead(me, ia); }));
            return "started on day " + (int)SimClock.ElapsedTime(TimeUnit.Days);
        }

        // Largest difference between the angles and an even turn; the reader may run before or after the action (lag) and angles may count either way (sign).
        static float SlpUneven(float[] angle, long[] tick, float perTick)
        {
            float best = float.MaxValue;
            for (int way = 0; way < 4; way++)
            {
                int lag = way & 1;
                float sign = way < 2 ? 1f : -1f, lo = 0f, hi = 0f;
                for (int i = 1; i < angle.Length; i++)
                {
                    double e = (angle[i] - angle[1] + sign * perTick * (tick[i - lag] - tick[1 - lag])) % 360.0;
                    if (e > 180.0) e -= 360.0;
                    if (e < -180.0) e += 360.0;
                    lo = Math.Min(lo, (float)e);
                    hi = Math.Max(hi, (float)e);
                }
                best = Math.Min(best, hi - lo);
            }
            return best;
        }

        static void SlpGraveRead(Sim me, InteractionInstance ia)
        {
            for (int i = 0; i < 3000 && !ReferenceEquals(me.CurrentInteraction, ia); i++) Simulator.Sleep(1u);
            if (!ReferenceEquals(me.CurrentInteraction, ia)) { me.InteractionQueue.CancelInteraction(ia, false); sSlpGrave = "action never started; verdict: SETUP"; return; }
            Vector3 was = me.ForwardVector;
            float[] motives = new float[sSlpMotives.Length];
            for (int i = 0; i < motives.Length; i++) motives[i] = me.Motives.HasMotive(sSlpMotives[i]) ? me.Motives.GetValue(sSlpMotives[i]) : 0f;
            float[] angle = new float[kSlpSamples];
            long[] tick = new long[kSlpSamples];
            try
            {
                Simulator.Sleep(5u);
                for (int i = 0; i < kSlpSamples; i++)
                {
                    Simulator.Sleep(1u);
                    Vector3 f = me.ForwardVector;
                    angle[i] = (float)(Math.Atan2(f.x, f.z) * 180.0 / Math.PI);
                    tick[i] = SimClock.CurrentTicks;
                }
                bool running = ReferenceEquals(me.CurrentInteraction, ia);
                float perTick = SimClock.ConvertFromTicks(1L, TimeUnit.Seconds) * (float)sHgvFactor.GetValue(null), off = SlpUneven(angle, tick, perTick);
                bool turned = Math.Abs(angle[1] - angle[0]) + Math.Abs(angle[2] - angle[1]) + Math.Abs(angle[3] - angle[2]) > 0.5f;
                sSlpGrave = "day " + (int)SimClock.ElapsedTime(TimeUnit.Days) + ", " + perTick + " degrees a tick, uneven by " + off + " degrees, turned: " + turned
                    + "; verdict: " + (!running || !turned ? "SETUP" : off > kSlpEven ? "BROKEN" : "FIXED");
            }
            finally
            {
                me.AddExitReason(ExitReason.Finished);
                for (int i = 0; i < 100 && ReferenceEquals(me.CurrentInteraction, ia); i++) Simulator.Sleep(1u);
                me.Autonomy.DecrementAutonomyDisabled();
                me.EnableAutonomousInteractions();
                me.EnableSocialsOnSim();
                me.Motives.RestoreDecays();
                for (int i = 0; i < motives.Length; i++) if (me.Motives.HasMotive(sSlpMotives[i])) me.Motives.SetValue(sSlpMotives[i], motives[i]);
                me.SetForward(was);
            }
        }

        delegate bool SlpTest(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        static ListenerAction SlpKeep(Event e) { return ListenerAction.Keep; }

        // A copy of the opportunity with its own counter, held by the selected Sim for this command only.
        static string SlpCheer(Sim me)
        {
            Opportunity shared = OpportunityManager.GetStaticOpportunity(OpportunityNames.EP11_Trigger_UtopiaFuture);
            if (shared == null || me.OpportunityManager == null || me.OpportunityManager.HasOpportunity(OpportunityNames.EP11_Trigger_UtopiaFuture)) return "opportunity unknown or already running; verdict: SETUP";
            Sim first = null, second = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == me || !s.IsHuman || s.BuffManager == null) continue;
                if (first == null) first = s; else { second = s; break; }
            }
            if (second == null) return "needs two other Sims; verdict: SETUP";
            Opportunity op = shared.Clone();
            CountListenerDistinct count = new CountListenerDistinct(EventTypeId.kMeasureCheer, SlpKeep, me, 3);
            op.AddListener(count);
            Dictionary<ulong, Opportunity> held = (Dictionary<ulong, Opportunity>)typeof(OpportunityManager).BaseType.GetField("mValues", kInstAll).GetValue(me.OpportunityManager);
            SlpTest test = (SlpTest)Bind(typeof(SlpTest), Sim.MeasureCheerfulness.Singleton, typeof(Sim.MeasureCheerfulness.Definition).GetMethod("Test", kInstAll, null,
                new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null));
            const ulong key = ulong.MaxValue;
            held.Add(key, op);
            try
            {
                GreyedOutTooltipCallback tip = null, tip2 = null;
                bool before = test(me, first, false, ref tip);
                count.ProcessEvent(new Event(EventTypeId.kMeasureCheer, me, first));
                bool again = test(me, first, false, ref tip), other = test(me, second, false, ref tip2);
                string text = tip == null ? "" : tip();
                return "first time: " + before + ", same Sim again: " + again + ", another Sim: " + other + ", text: '" + text
                    + "'; verdict: " + (!before || !other || tip2 != null ? "WRONG" : again ? "BROKEN" : text != "" ? "FIXED" : "WRONG");
            }
            finally { held.Remove(key); }
        }

        // The ride's own alarm for a Sim who is not selectable; every choice succeeds here, so that no end animation is needed.
        static string SlpGate()
        {
            Sim rider = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (!s.IsSelectable && s.IsHuman && s.SimDescription.TeenOrAbove && s.SkillManager != null && s.MoodManager != null) { rider = s; break; }
            ElectroDanceSphere sphere = null;
            foreach (Sims3.Gameplay.Objects.Tables.TableEnd t in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Tables.TableEnd>())
            {
                sphere = GlobalFunctions.CreateObjectOutOfWorld(t.GetResourceKey(), typeof(ElectroDanceSphere).FullName, null) as ElectroDanceSphere;
                break;
            }
            if (rider == null || sphere == null) { if (sphere != null) sphere.Destroy(); return "rider " + (rider != null) + ", sphere " + (sphere != null) + "; verdict: SETUP"; }
            FieldInfo luck = typeof(ElectroDanceSphere).GetField("kRandomCheck", kSlpStat), alarm = sGreSpin.GetField("mEventAlarm", kInstAll);
            object old = luck.GetValue(null);
            bool athletic = rider.SkillManager.HasElement(SkillNames.Athletic), logic = rider.SkillManager.HasElement(SkillNames.Logic);
            InteractionInstance ride = null;
            try
            {
                ConstructorInfo make = sGreSpin.GetNestedType("Definition", BindingFlags.NonPublic).GetConstructor(new Type[] { typeof(ElectroDanceSphere.RideSpeed) });
                InteractionDefinition def = (InteractionDefinition)make.Invoke(new object[] { ElectroDanceSphere.RideSpeed.DimensionalGate });
                ride = def.CreateInstance(sphere, rider, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
                AlarmTimerCallback ring = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), ride, sGreSpin.GetMethod("AdvantureAlarmCallback", kInstAll));
                luck.SetValue(null, 1000000f);
                ring();
                int level0 = (int)sGreLevel.GetValue(ride), shown = (int)sGreShown.GetValue(ride);
                for (int i = 0; i < 3; i++) { sGreShown.SetValue(ride, 3); ring(); }
                int level = (int)sGreLevel.GetValue(ride);
                return "a message: level " + level0 + ", shown " + shown + "; three choices: level " + level + " of 3"
                    + "; verdict: " + (level0 != 0 || shown != 1 ? "WRONG" : level == 0 ? "BROKEN" : level == 3 ? "FIXED" : "WRONG");
            }
            finally
            {
                luck.SetValue(null, old);
                if (ride != null) AlarmManager.Global.RemoveAlarm((AlarmHandle)alarm.GetValue(ride));
                if (!athletic) rider.SkillManager.RemoveElement(SkillNames.Athletic);
                if (!logic) rider.SkillManager.RemoveElement(SkillNames.Logic);
                sphere.Destroy();
            }
        }

        static string SlpResult(int slot, int[] c)
        {
            return "would " + slot + "=" + (c[slot] > 0 ? 1 : 0) + ", done " + (slot + 1) + "=" + (c[slot + 1] > 0 ? 1 : 0) + ", errors " + (slot + 2) + "=" + c[slot + 2];
        }

        // what: rope, harp, grave, graveread, cheer, gate; "<one of them>-result" for its counters; clear.
        public static object SmallSlipsCheck(string what)
        {
            bool result = what.EndsWith("-result", StringComparison.Ordinal);
            string item = result ? what.Substring(0, what.Length - 7) : what, sw = null;
            int slot = 0;
            switch (item)
            {
                case "rope": sw = "ropeoccultname"; slot = kRonWould; break;
                case "harp": sw = "harpwishdone"; slot = kHwdWould; break;
                case "grave": case "graveread": sw = "holograveturn"; slot = kHgvWould; break;
                case "cheer": sw = "cheermeasured"; slot = kChmWould; break;
                case "gate": sw = "gaterideend"; slot = kGreWould; break;
            }
            string line = "smallslips " + what + (sw == null ? "" : " (switch " + (ShortcutOn(sw) ? "on" : "off") + ")") + ": ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                // the selected Sim can be a child: a grown-up of the family does it
                if (me != null && !me.SimDescription.YoungAdultOrAbove) foreach (Sim s in me.Household.Sims) if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotCurrent == s.LotHome) { me = s; break; }
                if (what == "clear") { for (int i = kRonWould; i < kGreWould + 3; i++) c[i] = 0; line += "counters cleared"; }
                else if (sw == null) line += "unknown word; verdict: SETUP";
                else if (result) line += SlpResult(slot, c);
                else if (item == "graveread") line += sSlpGrave;
                else if (me == null) line += "no selected Sim; verdict: SETUP";
                else line += item == "rope" ? SlpRope() : item == "harp" ? SlpHarp(me) : item == "grave" ? SlpGrave(me) : item == "cheer" ? SlpCheer(me) : SlpGate();
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}

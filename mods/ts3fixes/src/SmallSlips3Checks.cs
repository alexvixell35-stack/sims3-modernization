using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of SmallSlips3.cs (docs/12664). Real: EA's own tests, orders and state machines. Forced: the Sims and the state before them.
    // Test game only, never saved.
    public static partial class Fixes
    {
        delegate string Sl3Step(Sim me, string what);

        static object Sl3Check(string sw, string what, int slot, Sl3Step step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (PizzaDelivery.Instance == null) line += "no service to make Sims with; verdict: SETUP";
                else line += step(me, what);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        // "<switch> <step>"
        public static object SmallSlips3Check(string what)
        {
            string[] w = what.Split(' ');
            if (w.Length == 2)
                switch (w[0])
                {
                    case "askmajor": return Sl3Check(w[0], w[1], kAmjWould, AmjStep);
                    case "cardtrickskill": return Sl3Check(w[0], w[1], kCtkWould, CtkStep);
                    case "onebottle": return Sl3Check(w[0], w[1], kOblWould, OblStep);
                    case "traintrychoice": return Sl3Check(w[0], w[1], kTtcWould, TtcStep);
                }
            return what + ": not found; verdict: SETUP";
        }

        static void Sl3Clear(int slot) { for (int i = 0; i < 3; i++) PatchCounters()[slot + i] = 0; }

        static readonly List<Sim> sSl3Sims = new List<Sim>();

        // A grown Sim outside every family, who does nothing by himself.
        static Sim Sl3Sim(Service service, Vector3 at)
        {
            Sim s = service.CreateNpcSim(Service.CreateSimDescription(service, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female), at);
            if (s == null) return null;
            sSl3Sims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static void Sl3Clean()
        {
            foreach (Sim s in sSl3Sims)
                try { if (!s.HasBeenDestroyed) { SimDescription d = s.SimDescription; s.Destroy(); if (d != null) d.Dispose(); } } catch (ResetException) { throw; } catch (Exception) { }
            sSl3Sims.Clear();
        }

        // ---- askmajor: make (three Sims), force (EA's test of the menu entry, then the talk EA makes for it)
        delegate bool AmjTest(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        static readonly FieldInfo sAmjList = typeof(AskAboutDegree).GetField("mDegreeEntries", kInstAll), sAmjDegrees = AmjValues();

        static FieldInfo AmjValues()
        {
            for (Type t = typeof(AcademicDegreeManager); t != null; t = t.BaseType) { FieldInfo f = t.GetField("mValues", kInstAll | BindingFlags.DeclaredOnly); if (f != null) return f; }
            return null;
        }

        // simler90's core mod has the right rule already. Then EA's rule is worked out here and only our part answers: a SIMULATED proof, and the line says so.
        static bool sAmjCore;
        static bool AmjEa(Sim a, Sim target)
        {
            if (!ActiveTopic.HasTopic(a, "During University") && !ActiveTopic.HasTopic(target, "During University")) return false;
            if (!a.Posture.AllowsNormalSocials() || !target.Posture.AllowsNormalSocials() || a.NeedsToBeGreeted(target)) return false;
            Relationship r = a.GetRelationship(target, false);
            if (r == null) return false;
            foreach (IDegreeEntry d in target.CareerManager.DegreeManager.GetCompletedDegreeEntries())
                if (d.IsDegreeCompleted && !r.InformationAbout(target).KnowsDegree((AcademicDegreeNames)d.DegreeGuid)) return true;
            return false;
        }

        static string AmjOne(string name, Sim a, Sim target, out bool offered, out int majors)
        {
            GreyedOutTooltipCallback tip = null;
            AmjTest test = (AmjTest)Bind(typeof(AmjTest), AskAboutDegree.MajorSingleton, sAmjMajor.GetMethod("Test", kInstAll, null, new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null));
            int[] c = PatchCounters();
            int before = c[kAmjWould] + c[kAmjWould + 1];
            offered = test(a, target, false, ref tip);
            bool ea = AmjEa(a, target);
            if (offered != ea && c[kAmjWould] + c[kAmjWould + 1] == before) { sAmjCore = true; offered = AmjAnswer(a, target, ea); }
            InteractionInstance talk = AskAboutDegree.MajorSingleton.CreateInstance(target, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            majors = ((ICollection)sAmjList.GetValue(talk)).Count;
            return name + ": offered " + offered + ", majors to talk about " + majors;
        }

        static Sim sAmjAsker, sAmjStudent, sAmjGraduate;

        // Without the degrees a made Sim may have by chance.
        static Sim AmjSim(Sim me)
        {
            Sim s = Sl3Sim(PizzaDelivery.Instance, me.Position);
            if (s != null) ((IDictionary)sAmjDegrees.GetValue(s.CareerManager.DegreeManager)).Clear();
            return s;
        }

        static string AmjStep(Sim me, string what)
        {
            if (sAmjDegrees == null) return "field not found; verdict: SETUP";
            if (what == "make")
            {
                Sl3Clean();
                sAmjAsker = AmjSim(me); sAmjStudent = AmjSim(me); sAmjGraduate = AmjSim(me);
                return "three Sims without a degree: " + (sAmjAsker != null && sAmjStudent != null && sAmjGraduate != null);
            }
            Sl3Clear(kAmjWould);
            sAmjCore = false;
            if (sAmjList == null) return "field not found; verdict: SETUP";
            if (AcademicDegreeManager.GetStaticElement(AcademicDegreeNames.Business) == null || AcademicDegreeManager.GetStaticElement(AcademicDegreeNames.Science) == null) return "no degrees in this game; verdict: SETUP";
            try
            {
                Sim a = sAmjAsker, student = sAmjStudent, graduate = sAmjGraduate;
                if (a == null || student == null || graduate == null) return "no Sims could be made; verdict: SETUP";
                Relationship.Get(a, student, true);
                Relationship.Get(a, graduate, true);
                bool before, wrong, study, done, known;
                int n;
                // the topic first: without it EA's test says no before it looks at any degree
                ActiveTopic.AddToSim(student, "During University");
                ActiveTopic.AddToSim(graduate, "During University");
                if (!ActiveTopic.HasTopic(student, "During University") || !ActiveTopic.HasTopic(graduate, "During University")) return "topic not set; verdict: SETUP";
                string line = AmjOne("no degree yet", a, student, out before, out n);
                AcademicDegree first = student.CareerManager.DegreeManager.AddNewDegree(AcademicDegreeNames.Business, 0), last = graduate.CareerManager.DegreeManager.AddNewDegree(AcademicDegreeNames.Science, 100000);
                if (first == null || last == null || first.IsDegreeCompleted || !last.IsDegreeCompleted) return line + "; degrees not set; verdict: SETUP";
                line += "; " + AmjOne("student", a, student, out study, out n);
                int m;
                line += "; " + AmjOne("graduate", a, graduate, out done, out m);
                Relationship.Get(a, student, true).InformationAbout(student).LearnAboutDegree(AcademicDegreeNames.Business);
                int k;
                line += "; " + AmjOne("student, major known", a, student, out known, out k);
                wrong = before || known || n != 1 || m != 0 || k != 0;
                if (sAmjCore) line += "; a core mod has the right rule already, the game's own is worked out here";
                return line + "; verdict: " + (wrong ? "WRONG" : !study && done ? "BROKEN" : study && !done ? "FIXED" : "WRONG");
            }
            finally { Sl3Clean(); sAmjAsker = sAmjStudent = sAmjGraduate = null; }
        }

        // ---- cardtrickskill: show (a hired magician does EA's card trick, a task reads the animation's level), force (that, and a magician of level 0 and 10)
        static Sim sCtkHired;
        static string sCtkRead = "", sCtkGraph = "";

        static string CtkName(StateMachineClient m)
        {
            uint v = m.GetParameter("PerformerSkill");
            foreach (SkillLevel l in new SkillLevel[] { SkillLevel.poor, SkillLevel.novice, SkillLevel.normal, SkillLevel.skilled, SkillLevel.expert })
                if (v == ResourceUtils.HashString32(l.ToString())) return l.ToString();
            return "none";
        }

        static void CtkWatch()
        {
            Sim s = sCtkHired;
            DateAndTime start = SimClock.CurrentTime();
            while (s != null && !s.HasBeenDestroyed && SimClock.ElapsedTime(TimeUnit.Minutes, start) < 120f)
            {
                MagicianCareer.MagicianSoloTricks t = s.CurrentInteraction as MagicianCareer.MagicianSoloTricks;
                // the last value while the trick is on: the level is set some lines after the animation is made
                if (t != null && t.mCurrentStateMachine != null && t.mCurrentStateMachine.IsValid) { sCtkRead = CtkName(t.mCurrentStateMachine); sCtkGraph = "card trick seen"; }
                else if (sCtkGraph.Length > 0) return;
                Simulator.Sleep(0u);
            }
        }

        // The level a magician's trick gives its animation. EA's Run asks the property and, when told so, sets the level of Performance Artist; that one line is repeated here.
        static string CtkPlayed(Sim s)
        {
            MagicianCareer.MagicianSoloTricks t = new MagicianCareer.MagicianSoloTricks();
            t.Actor = s;
            t.mCurrentStateMachine = StateMachineClient.Acquire(s, "PerformInstantCards", AnimationPriority.kAPDefault);
            try
            {
                t.mCurrentStateMachine.SetActor("x", s);
                if (((CtkUse)Bind(typeof(CtkUse), t, typeof(MagicianCareer.MagicianSoloTricks).GetMethod("get_UseJazzSkillLevelParameter", kInstAll)))())
                    t.mCurrentStateMachine.SetParameter("PerformerSkill", s.SkillManager.GetSkillLevelParameterForJazzGraph(SkillNames.PerformanceArtist));
                return CtkName(t.mCurrentStateMachine);
            }
            finally { t.mCurrentStateMachine.Dispose(); t.mCurrentStateMachine = null; }
        }
        delegate bool CtkUse();

        static string CtkStep(Sim me, string what)
        {
            if (Magician.Instance == null) return "no magicians in this game; verdict: SETUP";
            if (what == "show")
            {
                Sl3Clear(kCtkWould);
                Sl3Clean();
                sCtkRead = ""; sCtkGraph = "";
                sCtkHired = Sl3Sim(Magician.Instance, me.Position);
                if (sCtkHired == null) return "no magician could be made; verdict: SETUP";
                sCtkHired.Service = Magician.Instance;
                InteractionInstance trick = new MagicianCareer.MagicianSoloTricks.Definition(PerformanceTricks.InstantCards).CreateInstance(sCtkHired, sCtkHired, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                bool queued = sCtkHired.InteractionQueue.Add(trick);
                Simulator.AddObject(new OneShotFunctionTask(CtkWatch));
                return "hired magician does the card trick: " + queued;
            }
            try
            {
                FieldInfo job = typeof(CareerManager).GetField("mJob", kInstAll);
                Occupation magician = CareerManager.GetStaticOccupation(OccupationNames.MagicianCareer);
                if (sCtkGraph.Length == 0 || job == null || magician == null) return "trick seen: " + (sCtkGraph.Length > 0) + ", career: " + (magician != null) + "; verdict: SETUP";
                Sim s = Sl3Sim(PizzaDelivery.Instance, me.Position);
                if (s == null) return "no Sim could be made; verdict: SETUP";
                s.Service = null;
                string low, high;
                job.SetValue(s.CareerManager, magician);
                try
                {
                    low = CtkPlayed(s);
                    Skill magic = s.SkillManager.AddElement(SkillNames.Magic);
                    if (magic != null) magic.ForceSkillLevelUp(10);
                    if (s.SkillManager.GetSkillLevel(SkillNames.Magic) != 10) return "magic skill " + s.SkillManager.GetSkillLevel(SkillNames.Magic) + "; verdict: SETUP";
                    high = CtkPlayed(s);
                }
                finally { job.SetValue(s.CareerManager, null); }
                return "card trick of a hired magician: " + sCtkRead + ", of a magician without skill: " + low + ", with magic skill 10: " + high + "; verdict: "
                    + (low != "poor" ? "WRONG" : sCtkRead == "poor" && high == "poor" ? "BROKEN" : sCtkRead == "expert" && high == "expert" ? "FIXED" : "WRONG");
            }
            finally { Sl3Clean(); sCtkHired = null; }
        }

        // ---- onebottle: give (a Sim walks to the chair with EA's Give Bottle; on the way another bottle is put on it, as EA's order of a second Sim does), force
        static HighChair sOblAt;
        static Sim sOblGiver;
        static InteractionInstance sOblOrder;
        static string sOblLine = "";

        // A Sim who sits for the toddler: no drinking while the check runs, so the first bottle stays in the world as it does for the 30 minutes EA's toddler drinks.
        [DoesntRequireTuning]
        public class OblSit : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, OblSit>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Bottle check"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return !isAutonomous; }
            }

            protected override bool Run()
            {
                IGameObject first = null;
                bool ended = false;
                int after = 0;
                sOblAt.Toddler = Actor;
                try
                {
                    if (!sOblGiver.InteractionQueue.Add(sOblOrder)) { sOblLine = "Give Bottle was refused; verdict: SETUP"; return false; }
                    DateAndTime start = SimClock.CurrentTime();
                    while (SimClock.ElapsedTime(TimeUnit.Minutes, start) < 90f && after < 30)
                    {
                        if (first == null && sOblGiver.CurrentInteraction == sOblOrder && sOblGiver.IsRouting)
                        {
                            first = GlobalFunctions.CreateObjectOutOfWorld("BabyBottle");
                            sOblAt.BabyBottle = first;
                            OblGiven(sOblAt);
                        }
                        ended = !sOblGiver.InteractionQueue.HasInteraction(sOblOrder);
                        if (ended) after++;
                        Simulator.Sleep(0u);
                    }
                    if (first == null || !ended) { sOblLine = "on the way seen: " + (first != null) + ", order over: " + ended + "; verdict: SETUP"; return true; }
                    bool there = Simulator.GetProxy(first.ObjectId) != null, same = object.ReferenceEquals(sOblAt.BabyBottle, first), idle = sOblGiver.InteractionQueue.Count == 0;
                    bool near = (sOblGiver.Position - sOblAt.Position).Length() < 3f;
                    sOblLine = "bottle given while the second Sim walks: True, he came to the chair: " + near + ", first bottle still there: " + there + ", the chair has the first one: " + same + ", free after it: " + idle
                        + "; verdict: " + (!near || !there || !idle ? "WRONG" : same ? "FIXED" : sOblAt.BabyBottle != null ? "BROKEN" : "WRONG");
                }
                finally
                {
                    IGameObject last = sOblAt.BabyBottle;
                    sOblAt.BabyBottle = null;
                    sOblAt.Toddler = null;
                    if (last != null) last.Destroy();
                    if (first != null && !object.ReferenceEquals(first, last)) first.Destroy();
                }
                return true;
            }
        }

        static string OblStep(Sim me, string what)
        {
            if (what == "give")
            {
                Sl3Clear(kOblWould);
                Sl3Clean();
                sOblLine = "";
                sOblAt = null;
                foreach (HighChair h in Sims3.Gameplay.Queries.GetObjects<HighChair>())
                    if (h.Toddler == null && !OblServed(h) && !h.InUse && h.InWorld && (sOblAt == null || h.LotCurrent == me.LotHome)) sOblAt = h;
                if (sOblAt == null) return "no empty high chair in this world; verdict: SETUP";
                Sim sitter = Sl3Sim(PizzaDelivery.Instance, sOblAt.Position + new Vector3(2f, 0f, 2f));
                sOblGiver = Sl3Sim(PizzaDelivery.Instance, sOblAt.Position + new Vector3(-4f, 0f, -4f));
                if (sitter == null || sOblGiver == null) return "no Sims could be made; verdict: SETUP";
                InteractionDefinition give = (InteractionDefinition)sOblGive.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
                sOblOrder = give.CreateInstance(sOblAt, sOblGiver, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                InteractionInstance sit = new OblSit.Definition().CreateInstance(sitter, sitter, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                return "second Sim is " + (sOblGiver.Position - sOblAt.Position).Length().ToString("0.0") + " m away, order given: " + sitter.InteractionQueue.Add(sit);
            }
            try { return sOblLine.Length > 0 ? sOblLine : "the check has not ended; verdict: SETUP"; }
            finally { Sl3Clean(); sOblGiver = null; sOblOrder = null; }
        }

        // ---- traintrychoice: force (two couples get EA's order in one step; two stations that exist only for that moment stand in for those of Oasis Landing)
        public class TtcStation : HoverTrainStation
        {
            public Vector3 mAt;
            public override Vector3 Position { get { return mAt; } }
            public override bool HasBeenDestroyed { get { return false; } }
        }

        // EA's end of the WooHoo social; gives back the definition of the order it made.
        static object TtcSend(HoverTrainStation from, Sim a, Sim b, bool baby, ref string refused)
        {
            HoverTrainStation.WooHooSocialInteraction social = new HoverTrainStation.WooHooSocialInteraction();
            social.Actor = a;
            social.Target = b;
            social.mStation = from;
            try { if (baby) social.PushTryForBaby(a, b); else social.PushWooHoo(a, b); }
            catch (ResetException) { throw; }
            catch (Exception ex) { refused += ex.GetType().Name + " "; }  // the queue may not like a station without an object; the order is made before that
            foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i.GetType() == sTtcTrip) return i.InteractionDefinition;
            return sTtcShared.GetValue(null);  // the very object EA's code took for the order
        }

        static string TtcStep(Sim me, string what)
        {
            Sl3Clear(kTtcWould);
            if (sTtcShared == null || sTtcBaby == null || sTtcWoo == null) return "fields not found; verdict: SETUP";
            List<HoverTrainStation> all = HoverTrainStation.GetHoverTrainStations();
            List<HoverTrainStation> real = new List<HoverTrainStation>(all);
            object shared = sTtcShared.GetValue(null);
            FieldInfo lot = typeof(GameObject).GetField("mLotCurrent", kInstAll);
            try
            {
                Sim a = Sl3Sim(PizzaDelivery.Instance, me.Position), b = Sl3Sim(PizzaDelivery.Instance, me.Position), c = Sl3Sim(PizzaDelivery.Instance, me.Position), d = Sl3Sim(PizzaDelivery.Instance, me.Position);
                if (a == null || b == null || c == null || d == null) return "no Sims could be made; verdict: SETUP";
                TtcStation near = new TtcStation(), far = new TtcStation();
                near.mAt = me.Position; far.mAt = me.Position + new Vector3(100f, 0f, 100f);
                if (lot != null) { lot.SetValue(near, LotManager.GetWorldLot()); lot.SetValue(far, LotManager.GetWorldLot()); }
                all.Clear(); all.Add(near); all.Add(far);
                sTtcShared.SetValue(null, Activator.CreateInstance(sTtcItem));  // as at the start of a game
                string refused = "";
                object first = TtcSend(near, a, b, true, ref refused);
                bool woo = (bool)sTtcWoo.GetValue(first), chosen = (bool)sTtcBaby.GetValue(first);
                object second = TtcSend(near, c, d, false, ref refused);
                bool woo2 = (bool)sTtcWoo.GetValue(second), plain = !(bool)sTtcBaby.GetValue(second), kept = (bool)sTtcBaby.GetValue(first);
                if (refused.Length > 0) DiagLine("traintrychoice: queue refused: " + refused);
                return "first couple Try for Baby: " + chosen + ", second couple WooHoo: " + plain + ", first couple still Try for Baby: " + kept + "; verdict: "
                    + (!woo || !woo2 || !chosen || !plain ? "SETUP" : kept ? "FIXED" : "BROKEN");
            }
            finally
            {
                all.Clear(); all.AddRange(real);
                sTtcShared.SetValue(null, shared);
                foreach (Sim s in sSl3Sims) if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();
                Sl3Clean();
            }
        }
    }
}

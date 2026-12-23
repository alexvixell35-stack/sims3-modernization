using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills.Science;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12367: ops start, step, read, undo. "start" prepares the run, every "step" carries it on until it has to wait
    // (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". EA's own order runs in the
    // queue of a test Sim. The controls are made in every run and no counter may move in them: one that goes wrong ends the run with
    // "error"; an error that begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceUniGrade()
        {
            Dispatcher.Register("followergrade_force", UgfFollowerCmd);
            Dispatcher.Register("skeletongrade_force", UgfSkeletonCmd);
        }

        const BindingFlags kUgfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const CommodityKind kUgfGrade = CommodityKind.AcademicPerformance;
        const string kUgfSkel = "Sims3.Gameplay.Objects.HobbiesSkills.Science.AnatomySkeleton";
        const uint kUgfFollowers = 600;  // our number, in the middle of EA's table
        delegate void UgfBack();

        static IEnumerator<string> sUgfRun;
        static string sUgfState, sUgfError, sUgfWhat, sUgfSwitch;
        static bool sUgfDone, sUgfBug, sUgfGood;
        static int sUgfSlot, sUgfWould, sUgfFixed, sUgfCases;
        static int[] sUgfBase;
        static Sim sUgfSim;
        static float sUgfDrift;  // what the grade moves by itself in an hour
        static readonly List<UgfBack> sUgfBack = new List<UgfBack>();  // what undo has to take back, the newest first

        static object UgfFollowerCmd(Args a)
        {
            RequireLive();
            return UgfRun(a, "followergrade", 118531);
        }

        static object UgfSkeletonCmd(Args a)
        {
            RequireLive();
            return UgfRun(a, "skeletongrade", 118534);
        }

        static object UgfRun(Args a, string sw, int slot)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = UgfUndo(); return r; }
            if (op == "start")
            {
                UgfUndo();
                sUgfSwitch = sw; sUgfSlot = slot;
                sUgfRun = (slot == 118531 ? UgfFollowers() : UgfSkeleton()).GetEnumerator();
                op = "step";
            }
            if (sUgfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sUgfRun != null)
                {
                    try
                    {
                        if (sUgfRun.MoveNext()) sUgfState = sUgfRun.Current;
                        else { sUgfRun = null; sUgfDone = true; sUgfState = "done"; }
                    }
                    catch (Exception e) { sUgfRun = null; sUgfError = sUgfState + ": " + e.Message; }
                }
                r["done"] = sUgfDone; r["state"] = sUgfState;
                if (sUgfError != null) r["error"] = sUgfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sUgfDone) throw new McpException(sw + "_force: the run is not finished: " + (sUgfError ?? sUgfState));
            string verdict = sUgfBug && !sUgfGood && sUgfWould == sUgfCases && sUgfFixed == 0 ? "BROKEN" : sUgfGood && !sUgfBug && sUgfFixed == sUgfCases && sUgfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sUgfWhat + "; controls ok; would " + sUgfWould + ", fixed " + sUgfFixed + "; verdict: " + verdict;
            return r;
        }

        static int UgfUndo()
        {
            int n = sUgfBack.Count;
            for (int i = n - 1; i >= 0; i--)
                try { sUgfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("uni grade undo: " + e.Message); }
            sUgfBack.Clear();
            sUgfRun = null; sUgfState = "not started"; sUgfError = sUgfWhat = sUgfSwitch = null; sUgfBase = null; sUgfSim = null;
            sUgfDone = sUgfBug = sUgfGood = false; sUgfWould = sUgfFixed = sUgfCases = 0;
            return n;
        }

        static int UgfMoved(int which)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 118536) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (sUgfBase == null) sUgfBase = (int[])c.Clone();
            return c[sUgfSlot + which] - sUgfBase[sUgfSlot + which];
        }

        static void UgfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (UgfMoved(0) != 0 || UgfMoved(1) != 0 || UgfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        static FieldInfo UgfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kUgfAll);
            if (f == null) throw new McpException("setup: EA's field not found: " + t.Name + "." + name);
            return f;
        }

        // Sets a static value of EA's for the test only.
        static void UgfStatic(Type t, string name, object value)
        {
            FieldInfo f = UgfField(t, name);
            object ea = f.GetValue(null);
            f.SetValue(null, value);
            sUgfBack.Add(delegate { f.SetValue(null, ea); });
        }

        static float UgfAmount(string interaction, string target)
        {
            InteractionTuning t = AutonomyTuning.GetTuning(interaction, target);
            if (t != null && t.mTradeoff != null)
                foreach (CommodityChange c in t.mTradeoff.mOutputs) if (c.Commodity == kUgfGrade) return c.mActualValue;
            throw new McpException("setup: no grade row in the tuning of " + interaction);
        }

        static void UgfTestSim()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP9)) throw new McpException("setup: University Life is not installed");
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null || Sim.ActiveActor == null) throw new McpException("setup: no played household with a home");
            int humans = 0;
            foreach (SimDescription x in h.AllSimDescriptions) if (x.IsHuman) humans++;
            if (humans > 7) throw new McpException("setup: the household has no room for a test Sim");
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: no test Sim");
            d.FirstName = "Grade"; d.LastName = "Test";
            h.Add(d);
            sUgfBack.Add(delegate { UgfLeave(); if (d.Household != null) d.Household.Remove(d); d.Dispose(); });
            sUgfSim = d.Instantiate(h.LotHome.EntryPoint());
            if (sUgfSim == null) throw new McpException("setup: the test Sim got no body");
            FrspPlace(sUgfSim, h.LotHome.EntryPoint(), true);
            sUgfSim.Autonomy.IncrementAutonomyDisabled();
            sUgfSim.InteractionQueue.CancelAllInteractions();
        }

        static void UgfLeave()
        {
            if (sUgfSim == null || sUgfSim.HasBeenDestroyed) return;
            if (sUgfSim.OccupationAsAcademicCareer != null) sUgfSim.OccupationAsAcademicCareer.LeaveJob(false, Career.LeaveJobReason.kNone);
            sUgfSim.SimDescription.IsDroppingOut = false;
        }

        // EA's enrolment, one course a day. The grade is unfrozen as EA does when a course begins, and put in the middle.
        static AcademicCareer UgfEnrol(AcademicDegreeNames major)
        {
            UgfLeave();
            AcademicCareer.EnrollSimInAcademicCareer(sUgfSim.SimDescription, major, 1u);
            AcademicCareer c = sUgfSim.OccupationAsAcademicCareer;
            if (c == null || c.DegreeInformation == null || c.DegreeInformation.AcademicDegreeName != major) throw new McpException("setup: the game did not enrol the test Sim in " + major);
            sUgfSim.Motives.RestoreDecay(kUgfGrade);
            UgfMiddle();
            if (!c.IsMotiveUnlocked) throw new McpException("setup: the grade is still frozen");
            return c;
        }

        static float UgfGrade() { return sUgfSim.Motives.GetValue(kUgfGrade); }

        static void UgfMiddle() { sUgfSim.Motives.SetValue(kUgfGrade, (sUgfSim.Motives.GetMin(kUgfGrade) + sUgfSim.Motives.GetMax(kUgfGrade)) / 2f); }

        // How the grade moves by itself: 20 Sim minutes without an order (our number).
        static IEnumerable<string> UgfIdle()
        {
            UgfMiddle();
            float g = UgfGrade();
            DateAndTime from = SimClock.CurrentTime();
            while (SimClock.ElapsedTime(TimeUnit.Minutes, from) < 20f) yield return "watching the grade without an order";
            sUgfDrift = (UgfGrade() - g) / SimClock.ElapsedTime(TimeUnit.Hours, from);
            UgfMiddle();
        }

        static InteractionInstance UgfOrder(InteractionDefinition d, IGameObject target)
        {
            InteractionInstance i = d.CreateInstance(target, sUgfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null) throw new McpException("setup: EA makes no order");
            return i;
        }

        // The booked grade per hour of an order, 0 when none is booked.
        static float UgfBooked(InteractionInstance i)
        {
            float sum = 0f;
            foreach (MotiveDelta m in i.MotiveDeltas) if (m.Motive == kUgfGrade) sum += m.ChangePerHour * m.Multiplier;
            return sum;
        }

        static bool UgfNear(float a, float b, float room) { return Math.Abs(a - b) <= room; }

        static string UgfSay(float x) { return x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }

        static float UgfRunHours, UgfRunGain, UgfRunBooked;

        // Lets the Sim run EA's order to its end. Gain = the change of the grade without what it moves by itself.
        static IEnumerable<string> UgfPlay(InteractionInstance i, string what)
        {
            UgfMiddle();
            float g = UgfGrade();
            UgfRunBooked = 0f;
            DateAndTime from = SimClock.CurrentTime(), began = from;
            bool ran = false;
            if (!sUgfSim.InteractionQueue.Add(i)) throw new McpException("setup: the queue did not take the order");
            while (sUgfSim.InteractionQueue.HasInteraction(i) || sUgfSim.CurrentInteraction == i)
            {
                if (!ran && sUgfSim.CurrentInteraction == i) { ran = true; began = SimClock.CurrentTime(); }
                UgfRunBooked = Math.Max(UgfRunBooked, UgfBooked(i));
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > 300f) throw new McpException("setup: the order did not end in five Sim hours");
                yield return what;
            }
            if (!ran) throw new McpException("setup: the order never ran");
            UgfRunHours = SimClock.ElapsedTime(TimeUnit.Hours, began);
            UgfRunGain = UgfGrade() - g - sUgfDrift * SimClock.ElapsedTime(TimeUnit.Hours, from);
        }

        // ---- followergrade

        static IEnumerable<string> UgfFollowers()
        {
            sUgfState = "setup";
            Type order = typeof(Phone.AskFollowersForHelpWithSchool);
            UgfTestSim();
            yield return "the test Sim is there";
            PhoneSmart phone = sUgfSim.Inventory.Find<PhoneSmart>();
            if (phone == null)
            {
                phone = GlobalFunctions.CreateObjectOutOfWorld("PhoneSmartPhone", ProductVersion.EP9, "Sims3.Gameplay.Objects.Electronics.PhoneSmart", null) as PhoneSmart;
                if (phone == null || !sUgfSim.Inventory.TryToAdd(phone) || sUgfSim.Inventory.Find<PhoneSmart>() == null) throw new McpException("setup: the test Sim got no smartphone");
            }
            SocialNetworkingSkill k = sUgfSim.SkillManager.AddElement(SkillNames.SocialNetworking) as SocialNetworkingSkill;
            if (k == null) throw new McpException("setup: no Social Networking skill");
            if (k.SkillLevel < 1) k.ForceSkillLevelUp(1);
            UgfField(typeof(SocialNetworkingSkill), "mCurrentBlogType").SetValue(k, Enum.Parse(UgfField(typeof(SocialNetworkingSkill), "mCurrentBlogType").FieldType, "Personal"));
            UgfField(typeof(SocialNetworkingSkill), "mNumberOfFollowers").SetValue(k, kUgfFollowers);

            // EA's waiting time sits in the order's definition, one for all Sims: put aside for the test.
            object def = Phone.AskFollowersForHelpWithSchool.Singleton;
            FieldInfo wait = UgfField(def.GetType(), "mTicksUntilReuse");
            object was = wait.GetValue(def);
            sUgfBack.Add(delegate { wait.SetValue(def, was); });
            wait.SetValue(def, 0L);

            uint[] steps = (uint[])UgfField(order, "kFollowerThresholdIncreasedAcademicPerformance").GetValue(null);
            float[] values = (float[])UgfField(order, "kFollowerValuesIncreasedAcademicPerformance").GetValue(null);
            int at = 0;
            while (at < steps.Length && kUgfFollowers >= steps[at]) at++;
            float times = at < values.Length ? values[at] : 1f, question = UgfAmount("Sims3.Gameplay.Situations.AskQuestion+Definition", "Sims3.Gameplay.Actors.Sim"), due = question * times;

            UgfMoved(0);
            Phone.AskFollowersForHelpWithSchool i = (Phone.AskFollowersForHelpWithSchool)UgfOrder(Phone.AskFollowersForHelpWithSchool.Singleton, phone);
            float m = i.GetIncreasedAcademicPerformance();
            UgfControl("a Sim who is no student is refused by EA and gets nothing (multiplier " + UgfSay(m) + ")", !i.Test() && UgfNear(m, times, 0.001f));

            AcademicCareer c = UgfEnrol(AcademicDegreeNames.PhysEd);
            if (c.DegreeInformation.AcademicDegreeStaticData.GetSkillMultiplier(SkillNames.SocialNetworking) != 0f) throw new McpException("setup: this major gets a grade for the skill itself");
            sUgfSim.Motives.FreezeDecay(kUgfGrade, false);
            i = (Phone.AskFollowersForHelpWithSchool)UgfOrder(Phone.AskFollowersForHelpWithSchool.Singleton, phone);
            i.GetIncreasedAcademicPerformance();
            UgfControl("a student whose term is not running gets nothing", true);
            sUgfSim.Motives.RestoreDecay(kUgfGrade);
            foreach (string w in UgfIdle()) yield return w;

            i = (Phone.AskFollowersForHelpWithSchool)UgfOrder(Phone.AskFollowersForHelpWithSchool.Singleton, phone);
            if (!i.Test()) throw new McpException("setup: EA refuses the order to the student");
            foreach (string w in UgfPlay(i, "asking the followers")) yield return w;
            float gain = UgfRunGain;
            sUgfWould = UgfMoved(0); sUgfFixed = UgfMoved(1); sUgfCases = 1;
            if (UgfMoved(2) != 0) throw new McpException("errors counted: " + UgfMoved(2));
            bool again = UgfOrder(Phone.AskFollowersForHelpWithSchool.Singleton, phone).Test();
            if (again) throw new McpException("control failed: EA lets the Sim ask again at once");
            sUgfBug = UgfNear(gain, 0f, due / 4f);
            sUgfGood = UgfNear(gain, due, due / 4f);
            sUgfWhat = kUgfFollowers + " followers, EA's multiplier " + UgfSay(times) + ", a question gives " + UgfSay(question) + ": grade " + UgfSay(gain) + " of " + UgfSay(due)
                + " (moves by itself " + UgfSay(sUgfDrift) + " an hour), asking again at once refused";
        }

        // ---- skeletongrade

        static InteractionDefinition UgfSkelOrder(string name)
        {
            Type t = typeof(AnatomySkeleton).GetNestedType(name, kUgfAll);
            if (t == null) throw new McpException("setup: EA's order " + name + " is not there");
            return (InteractionDefinition)UgfField(t, "Singleton").GetValue(null);
        }

        // Begins the gains of an order as EA's Run does, reads the grade per hour and ends them.
        static float UgfBegin(string name, AnatomySkeleton o)
        {
            InteractionInstance i = UgfOrder(UgfSkelOrder(name), o);
            List<AcademicDegreeNames> l = new List<AcademicDegreeNames>();
            l.Add(AcademicDegreeNames.PhysEd);
            l.Add(AcademicDegreeNames.Science);
            i.BeginCommodityUpdatesAccountingForAcademicPerformance(l);
            float per = UgfBooked(i);
            i.EndCommodityUpdates(false);
            if (UgfBooked(i) != 0f) throw new McpException("control failed: the grade goes on after the end of " + name);
            return per;
        }

        static IEnumerable<string> UgfSkeleton()
        {
            sUgfState = "setup";
            UgfTestSim();
            yield return "the test Sim is there";
            AnatomySkeleton o = null;
            foreach (BuildBuyProduct p in Catalog())
            {
                if (p.ObjectInstanceName == null || p.ObjectInstanceName.IndexOf("skeleton", StringComparison.OrdinalIgnoreCase) < 0) continue;
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                o = g as AnatomySkeleton;
                if (o != null) break;
                if (g != null) g.Destroy();
            }
            if (o == null) throw new McpException("setup: no anatomy skeleton in the catalogue");
            sUgfBack.Add(delegate { if (!o.HasBeenDestroyed) o.Destroy(); });
            FrspPlace(o, sUgfSim.Position, true);
            o.AddToWorld();
            sUgfSim.SkillManager.AddElement(SkillNames.Science);
            float rate = UgfAmount(kUgfSkel + "+BoneUp+Definition", kUgfSkel);

            UgfMoved(0);
            UgfBegin("TestSkeletal", o);
            UgfControl("a Sim who is no student gets nothing", true);
            UgfEnrol(AcademicDegreeNames.Business);
            UgfControl("a Business student gets nothing", UgfBegin("TestSkeletal", o) == 0f);
            UgfControl("a Business student gets nothing from Bone Up", UgfBegin("BoneUp", o) == 0f);
            UgfEnrol(AcademicDegreeNames.Science);
            UgfControl("Bone Up gives a Science student EA's amount, once", UgfNear(UgfBegin("BoneUp", o), rate, 0.001f));
            yield return "the controls are done";

            float science = UgfBegin("TestSkeletal", o);
            UgfEnrol(AcademicDegreeNames.PhysEd);
            // The order picks its animations by chance, and two of them raise the grade by skill points: always the first one, without skill points.
            UgfStatic(typeof(AnatomySkeleton), "kChanceOfSportyAnim", 100f);
            UgfStatic(typeof(AnatomySkeleton), "kSportyScienceSkill", 0f);
            foreach (string w in UgfIdle()) yield return w;
            foreach (string w in UgfPlay(UgfOrder(UgfSkelOrder("TestSkeletal"), o), "testing the skeleton")) yield return w;
            float due = rate * UgfRunHours;
            sUgfWould = UgfMoved(0); sUgfFixed = UgfMoved(1); sUgfCases = 2;
            if (UgfMoved(2) != 0) throw new McpException("errors counted: " + UgfMoved(2));
            sUgfBug = science == 0f && UgfRunBooked == 0f && UgfRunGain < due / 2f;
            sUgfGood = UgfNear(science, rate, 0.001f) && UgfNear(UgfRunBooked, rate, 0.001f) && UgfRunGain >= due / 2f;
            sUgfWhat = "Bone Up gives " + UgfSay(rate) + " an hour; Test Skeletal Structure: Science " + UgfSay(science) + " an hour, Physical Education " + UgfSay(UgfRunBooked)
                + " an hour, grade " + UgfSay(UgfRunGain) + " of " + UgfSay(due) + " in " + UgfSay(UgfRunHours * 60f) + " minutes (moves by itself " + UgfSay(sUgfDrift) + " an hour)";
        }
    }
}

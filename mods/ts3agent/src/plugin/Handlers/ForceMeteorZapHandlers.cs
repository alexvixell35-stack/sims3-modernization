using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Agent
{
    // Forced repros for docs/12322, one command per switch: surgeryexact_force (here), zapself_force and zapwalkfirst_force
    // (ForceMoodletZapHandlers.cs), cloudraystay_force (ForceCloudRayHandlers.cs), meteorindoors_force and meteorwalkaway_force
    // (ForceMeteorHandlers.cs). Ops of all: setup {case}, trigger, read, leave (stops the watching), undo. Only Sims made for the test are touched; undo takes back
    // every step in reverse order.
    // read prints "<switch> force <case> (switch off|on): <what was seen>; would n, fixed n, errors n; verdict: BROKEN|FIXED|CONTROL|NOBUG|VOID".
    // BROKEN and FIXED need both: what was seen, and the counters of this switch alone (would 1 / fixed 1). VOID: the test says nothing.
    public static partial class Handlers
    {
        delegate void MzfDo();
        const BindingFlags kMzfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static string sMzfSwitch, sMzfCase;
        static bool sMzfControl;         // this case must look the same in both arms
        static int sMzfFixedInControl;   // a control in which the switch does its work, but to the same end: so many "fixed" with the switch on
        static int sMzfWould;            // first counter of the switch
        static int[] sMzfBase;
        static int sMzfRun;              // number of the setup: a driver of an older one stops
        static bool sMzfStarted, sMzfDone, sMzfWalking, sMzfBad, sMzfGood;  // seen: the bug / what should happen (in a control: what EA does)
        static string sMzfFacts, sMzfVoid;
        static MzfDo sMzfTrigger;
        static readonly List<MzfDo> sMzfUndo = new List<MzfDo>();
        static readonly List<MzfDo> sMzfTunes = new List<MzfDo>();  // the tuning values; apart, because they also have to go back after a load
        static Household sMzfFamily;

        static void RegisterForceMeteorZap()
        {
            Dispatcher.Register("surgeryexact_force", MzfSurgeryRun);
            Dispatcher.Register("zapself_force", MzfSelfRun);
            Dispatcher.Register("zapwalkfirst_force", MzfZapRun);
            Dispatcher.Register("cloudraystay_force", MzfCloudRun);
            Dispatcher.Register("meteorindoors_force", MzfIndoorsRun);
            Dispatcher.Register("meteorwalkaway_force", MzfWalkRun);
        }

        static object MzfOp(string sw, int would, Args a, string cases, MzfDo setup)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sMzfUndo.Count; MzfUndoAll(); return r; }
            if (op == "setup")
            {
                MzfUndoAll();
                sMzfSwitch = sw; sMzfWould = would; sMzfCase = a.Str("case", cases.Split('|')[0]);
                if (Array.IndexOf(cases.Split('|'), sMzfCase) < 0) throw new McpException(sw + "_force: case " + cases);
                setup();
                r["case"] = sMzfCase;
                return r;
            }
            if (op == "afterload" && sw == "zapwalkfirst") { MzfZapAfterLoad(); r["case"] = sMzfCase; return r; }
            if (sMzfSwitch != sw || sMzfTrigger == null) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= would + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (sMzfStarted) throw new McpException(sw + "_force: this case already ran, run op setup again");
                sMzfBase = (int[])c.Clone(); sMzfStarted = true;
                int run = sMzfRun; MzfDo go = sMzfTrigger;
                RunAsync(sw + "_force", delegate
                {
                    try { go(); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { if (run == sMzfRun) sMzfVoid = DescribeError(e); }
                    finally { if (run == sMzfRun) sMzfDone = true; }
                });
                return r;
            }
            if (op == "leave") { sMzfRun++; return r; }  // the driver stops, the Sims go on: before a save
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|leave|undo" + (sw == "zapwalkfirst" ? "|afterload" : ""));
            if (!sMzfStarted) throw new McpException(sw + "_force: run op trigger before read");
            bool on = ModOn(sw) == true;
            int w = c[would] - sMzfBase[would], f = c[would + 1] - sMzfBase[would + 1], err = c[would + 2] - sMzfBase[would + 2];
            string verdict = sMzfVoid != null ? "VOID" : !sMzfDone || err > 0 ? "NOBUG"
                : sMzfControl ? (sMzfGood && w == 0 && (sMzfCase == "afterload" || f == (on ? sMzfFixedInControl : 0)) ? "CONTROL" : "NOBUG")
                : !on && sMzfBad && w == 1 && f == 0 ? "BROKEN" : on && sMzfGood && w == 0 && f == 1 ? "FIXED" : "NOBUG";
            r["walking"] = sMzfWalking;
            r["done"] = sMzfDone;  // the repro waits for this before it reads the verdict
            r["line"] = sw + " force " + sMzfCase + " (switch " + (on ? "on" : "off") + "): " + (sMzfFacts ?? "nothing seen yet") + ", finished " + (sMzfDone ? "yes" : "no")
                + (sMzfVoid == null ? "" : ", " + sMzfVoid) + "; would " + w + ", fixed " + f + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        // Newest first. One failing step must not keep the others from running.
        static void MzfUndoAll()
        {
            sMzfRun++;
            List<string> failed = new List<string>();
            for (int i = sMzfUndo.Count - 1; i >= 0; i--)
                try { sMzfUndo[i](); } catch (Exception e) { failed.Add(DescribeError(e)); }
            sMzfUndo.Clear();
            MzfClear(failed);
            if (failed.Count > 0) throw new McpException("undo: " + string.Join(" / ", failed.ToArray()));
        }

        static void MzfClear(List<string> failed)
        {
            for (int i = sMzfTunes.Count - 1; i >= 0; i--)
                try { sMzfTunes[i](); } catch (Exception e) { failed.Add(DescribeError(e)); }
            sMzfTunes.Clear();
            sMzfSwitch = sMzfCase = sMzfFacts = sMzfVoid = null; sMzfTrigger = null; sMzfBase = null; sMzfFamily = null;
            sMzfControl = sMzfStarted = sMzfDone = sMzfBad = sMzfGood = false; sMzfWalking = false; sMzfFixedInControl = 0;
        }

        static string MzfYes(bool b) { return b ? "yes" : "no"; }

        // Waits until `over` says true. false: the time (Sim minutes) ran out. Throws when the test was undone meanwhile.
        delegate bool MzfAsk();
        static bool MzfUntil(MzfAsk over, float minutes)
        {
            int run = sMzfRun;
            DateAndTime start = SimClock.CurrentTime();
            while (!over())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, start) > minutes) return false;
                Simulator.Sleep(1u);
                if (run != sMzfRun) throw new McpException("the test was undone");
            }
            return true;
        }

        static bool MzfBusy(Sim s, InteractionInstance order) { return s != null && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(order); }

        static void MzfPut(Sim s, Vector3 at)
        {
            Vector3 f = s.ForwardVector;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref f)) throw new McpException("setup: no free place for a test Sim");
            s.SetPosition(at);
        }

        // A woman made for the test, without free will. member: in the played family (only there the player's orders count), else in a family of her own without a house.
        static Sim MzfSim(string first, Vector3 at, bool member)
        {
            Household family = member ? Household.ActiveHousehold : sMzfFamily;
            if (member && family == null) throw new McpException("setup: no active family");
            if (family == null) { family = sMzfFamily = Household.Create(); family.SetName("Test"); sMzfUndo.Add(delegate { if (Household.sHouseholdList.Contains(family)) family.Dispose(); }); }
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.Adult; spec.Gender = CASAgeGenderFlags.Female; spec.GivenName = first; spec.FamilyName = "Test";
            spec.Normalize();
            SimDescription d = spec.Instantiate();
            d.FirstName = first; d.LastName = "Test";
            family.Add(d);
            SpawnedSims().Add(d.SimDescriptionId);  // remove_sims gets her even when undo is not reached
            sMzfUndo.Add(delegate
            {
                SpawnedSims().Remove(d.SimDescriptionId);
                if (d.CreatedSim != null) { d.CreatedSim.InteractionQueue.CancelAllInteractions(); d.CreatedSim.Destroy(); }
                family.RemoveSimKeepHousehold(d);
                d.Dispose(true, false, true);
            });
            Sim s = d.Instantiate(at);
            if (s == null) throw new McpException("setup: a test Sim got no body");
            s.Autonomy.IncrementAutonomyDisabled();
            s.InteractionQueue.CancelAllInteractions();
            MzfPut(s, at);
            return s;
        }

        // A place outside on the active family's lot, by its street side
        static Vector3 MzfHome()
        {
            Lot l = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (l == null) throw new McpException("setup: no active family with a house");
            return l.EntryPoint();
        }

        static bool MzfHas(Sim s, BuffNames b) { return !s.HasBeenDestroyed && s.BuffManager.HasElement(b); }

        // Sets a static tuning value of EA's for the test and puts the old one back
        static void MzfTune(Type t, string field, object value)
        {
            FieldInfo f = t.GetField(field, kMzfAll);
            if (f == null) throw new McpException("setup: no " + t.Name + "." + field);
            object old = f.GetValue(null);
            sMzfTunes.Add(delegate { f.SetValue(null, old); });
            f.SetValue(null, value);
        }

        // ---- surgeryexact_force ------------------------------------------------------------------------------------------------
        // A test Sim in the played family gets EA's own order for the cheap body surgery at the hospital. Its chance to go wrong is set to 1 in
        // both arms, so that the editor does not open. The family's money is held at the wanted sum until EA takes it, and given back at the end.
        // exact: exactly the price. little: one Simoleon less once the surgery has begun. plus (control): one more than the price.

        static object MzfSurgeryRun(Args a) { RequireLive(); return MzfOp("surgeryexact", 116948, a, "exact|little|plus", MzfSurgerySetup); }

        static void MzfSurgerySetup()
        {
            Household hh = Household.ActiveHousehold;
            Hospital hospital = null;
            foreach (Hospital h in Queries.GetObjects<Hospital>()) { hospital = h; break; }
            if (hospital == null || hh == null) throw new McpException("setup: no hospital in this town, or no active family");
            Type op = typeof(Hospital).GetNestedType("PlasticSurgery", kMzfAll), menu = op.GetNestedType("Definition", kMzfAll);
            int cost = (int)typeof(Hospital).GetField("kCheapSurgeryBodyCost", kMzfAll).GetValue(null);
            int before = hh.FamilyFunds;
            sMzfUndo.Add(delegate { hh.SetFamilyFunds(before); });
            MzfTune(typeof(Hospital), "kCheapSurgeryFailureChance", 1f);
            Sim s = MzfSim("Patient", hospital.LotCurrent.EntryPoint(), true);
            sMzfControl = sMzfCase == "plus";
            sMzfTrigger = delegate { MzfSurgeryGo(s, hh, hospital, menu, cost); };
        }

        static void MzfSurgeryGo(Sim s, Household hh, Hospital hospital, Type menu, int cost)
        {
            InteractionDefinition def = (InteractionDefinition)menu.GetConstructor(new Type[] { typeof(Hospital.SurgeryTypes), typeof(string[]) }).Invoke(new object[] { Hospital.SurgeryTypes.PlasticSurgeryBodyCheap, new string[0] });
            InteractionInstance order = def.CreateInstance(hospital, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            int hold = sMzfCase == "plus" ? cost + 1 : cost;
            hh.SetFamilyFunds(hold);
            if (!s.InteractionQueue.Add(order)) throw new McpException("the order for the surgery was refused");
            DateAndTime begun = DateAndTime.Invalid;
            bool ended = MzfUntil(delegate
            {
                if (!MzfBusy(s, order)) return true;
                if (hh.FamilyFunds > hold) hh.SetFamilyFunds(hold);  // pay of the family's other Sims
                if (sMzfCase == "little" && hold == cost && order.ActiveStage != null && s.SimInRabbitHolePosture)
                {
                    if (begun == DateAndTime.Invalid) begun = SimClock.CurrentTime();
                    else if (SimClock.ElapsedTime(TimeUnit.Minutes, begun) > 2f) { hold = cost - 1; hh.SetFamilyFunds(hold); }  // our own number: 2 Sim minutes inside
                }
                return false;
            }, 300f);
            bool sad = MzfHas(s, BuffNames.Embarrassed);
            int left = hh.FamilyFunds;
            sMzfFacts = "price " + cost + ", family had " + hold + " when the hour was over, has " + left + " now, surgery done " + MzfYes(sad);
            if (!ended) { sMzfVoid = "the order never ended"; return; }
            if (sMzfCase == "little" && hold == cost) { sMzfVoid = "the surgery never began"; return; }
            sMzfBad = !sad && left == hold;
            sMzfGood = sMzfCase == "little" ? !sad && left == hold : sad && left == hold - cost;
        }
    }
}

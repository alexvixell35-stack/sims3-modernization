using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12278 (one agent step per switch; ops setup|trigger|stop|read|undo, for the save test census; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims join the household and get a laptop on a desk of their own; undo takes all of it away. penplayown and talkcastghost
    // make do with EA's playpen class on a base game object (the playpen is Store content).
    public static partial class Handlers
    {
        static void RegisterForceReportsPlaypen()
        {
            Dispatcher.Register("overclockcancel_force", delegate (Args a) { return RpwfRun(a, 0); });
            Dispatcher.Register("reportonce_force", delegate (Args a) { return RpwfRun(a, 1); });
            Dispatcher.Register("reportcount_force", delegate (Args a) { return RpwfRun(a, 2); });
            Dispatcher.Register("talkcastghost_force", delegate (Args a) { return RpwfRun(a, 3); });
            Dispatcher.Register("penplayown_force", delegate (Args a) { return RpwfRun(a, 4); });
            Dispatcher.Register("laptopmouse_force", delegate (Args a) { return RpwfRun(a, 5); });
        }

        static readonly string[] kRpwfSwitch = { "overclockcancel", "reportonce", "reportcount", "talkcastghost", "penplayown", "laptopmouse" };
        const int kRpwfFirst = 115973, kRpwfLast = 115990;
        const BindingFlags kRpwfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate void RpwfVoidFn();
        delegate bool RpwfRunFn();
        static string sRpwfPlay;  // penplayown: null until the toddler's order was looked at, then "" or what went wrong
        static int[] sRpwfBase;
        static bool sRpwfSet, sRpwfBug, sRpwfStopped;
        static string sRpwfWhat;
        static int sRpwfFunds, sRpwfAgain;  // again = how often a lost order was given again
        static readonly List<Sim> sRpwfSims = new List<Sim>();
        static ComputerLaptop sRpwfPc;
        static readonly List<GameObject> sRpwfMade = new List<GameObject>();  // desk and chair
        static PlaypenClassic sRpwfPen;
        static readonly List<KeyValuePair<FieldInfo, object>> sRpwfOld = new List<KeyValuePair<FieldInfo, object>>();  // tuning values changed for the test

        static FieldInfo RpwfF(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kRpwfAll);
            if (f == null) throw new McpException("setup: no field " + t.Name + "." + name);
            return f;
        }

        static void RpwfTune(Type t, string name, object value)
        {
            FieldInfo f = RpwfF(t, name);
            sRpwfOld.Add(new KeyValuePair<FieldInfo, object>(f, f.GetValue(null)));
            f.SetValue(null, value);
        }

        static Sim RpwfMember(CASAgeGenderFlags age, string name, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: the game made no Sim for " + name);
            d.FirstName = name;
            d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("setup: " + name + " did not appear"); }
            sRpwfSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            s.InteractionQueue.CancelAllInteractions();
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("setup: no room for " + name);
            s.SetPosition(at);
            s.SetForward(to);
            return s;
        }

        static void RpwfGive(InteractionDefinition d, IGameObject target, Sim s)
        {
            // a new test Sim can be hungry, and EA's test refuses the order then; he is destroyed with the repro
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            InteractionInstance i = d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("setup: " + s.FirstName + " does not take the order " + d.GetType().FullName + (i == null ? "" : FrspWhy(i, s)));
        }

        // The skill the shipped tuning of this order asks for (EA refuses it below that level). It goes with the test Sim.
        static void RpwfSkill(InteractionDefinition d, IGameObject target, Sim s)
        {
            InteractionTuning t = d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).InteractionObjectPair.Tuning;
            if (t == null || t.Availability.SkillThresholdType == SkillNames.None || s.SkillManager.GetSkillLevel(t.Availability.SkillThresholdType) >= t.Availability.SkillThresholdValue) return;
            Skill k = s.SkillManager.AddElement(t.Availability.SkillThresholdType);
            if (k != null) k.ForceSkillLevelUp(t.Availability.SkillThresholdValue);
            if (s.SkillManager.GetSkillLevel(t.Availability.SkillThresholdType) < t.Availability.SkillThresholdValue) throw new McpException("setup: the Sim did not get " + t.Availability.SkillThresholdType + " " + t.Availability.SkillThresholdValue);
        }

        static InteractionDefinition RpwfDef(Type interaction, Type[] types, params object[] args)
        {
            return (InteractionDefinition)interaction.GetNestedType("Definition", kRpwfAll).GetConstructor(types).Invoke(args);
        }

        static void RpwfLoadPass()
        {
            MethodInfo m = RpwfFixes().GetMethod("RpwWorldLoad", BindingFlags.Public | BindingFlags.Static);
            if (m == null) throw new McpException("this ts3fixes has no RpwWorldLoad");
            m.Invoke(null, null);
        }

        static Type RpwfFixes()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { Type t = asm.GetType("Ts3Fixes.Fixes", false); if (t != null) return t; }
            throw new McpException("ts3fixes is not loaded");
        }

        static object RpwfRun(Args a, int part)
        {
            RequireLive();
            string sw = kRpwfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "census") { r["line"] = RpwfCensus(); return r; }
            if (op == "setup") { if (!a.Bool("keep", false)) RpwfUndo(); sRpwfSet = true; RpwfSetup(part); r["sims"] = sRpwfSims.Count; return r; }
            if (op == "undo") { r["undone"] = sRpwfSet; RpwfUndo(); return r; }
            if (!sRpwfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRpwfLast) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sRpwfBase = (int[])c.Clone(); sRpwfWhat = null; sRpwfStopped = false; sRpwfAgain = 0; RpwfTrigger(part); return r; }
            if (op == "stop" && (part == 0 || part == 5)) { RpwfStop(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|stop|read|undo|census");
            if (sRpwfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kRpwfFirst + 3 * part;
            RpwfRead(part, c[ws] - sRpwfBase[ws]);
            int would = c[ws] - sRpwfBase[ws], fixd = c[ws + 1] - sRpwfBase[ws + 1], err = c[ws + 2] - sRpwfBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sRpwfBug ? "BROKEN" : fixd > 0 && would == 0 && !sRpwfBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sRpwfWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void RpwfSetup(int part)
        {
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home == null) throw new McpException("setup: the player's household has no home");
            if (part == 3 || part == 4)
            {
                foreach (PlaypenClassic p in home.GetObjects<PlaypenClassic>()) if (p.InWorld && !p.HasBeenDestroyed && p.ActorsUsingMe.Count == 0) { sRpwfPen = p; break; }
                if (sRpwfPen == null)
                {
                    // Store content, no installed pack holds it: EA's class on the body of the base game's xylophone. The circle needs no animation.
                    sRpwfPen = RpwfMake(0x593UL, typeof(PlaypenClassic).FullName) as PlaypenClassic;
                    if (sRpwfPen == null) throw new McpException("setup: the game makes no object with the class PlaypenClassic");
                    FrspPlace(sRpwfPen, home.EntryPoint(), false);
                    sRpwfPen.AddToWorld();
                }
                if (part == 3) return;
                if (!Household.ActiveHousehold.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human, 2, true)) throw new McpException("setup: the household has no room for two more Sims");
                RpwfMember(CASAgeGenderFlags.Adult, "Playmate", sRpwfPen.Position);
                RpwfMember(CASAgeGenderFlags.Toddler, "Tot", sRpwfPen.Position);
                return;
            }
            Sim s = RpwfMember(CASAgeGenderFlags.Adult, "Typist", home.EntryPoint());
            if (part == 1 || part == 2)
            {
                if (!s.AcquireOccupation(new AcquireOccupationParameters(OccupationNames.PrivateEye, false, true)) || !(s.Occupation is PrivateEye)) throw new McpException("setup: the game refused the career (Ambitions missing?)");
                if (part == 2) return;
            }
            RpwfDesk(s, home);
            if (part == 0)
            {
                s.TraitManager.AddElement(TraitNames.ComputerWhiz);
                if (!s.HasTrait(TraitNames.ComputerWhiz)) throw new McpException("setup: the Sim did not get the trait Computer Whiz");
                RpwfTune(typeof(Computer.Overclock), "kInteractionTime", 300f);
                RpwfTune(typeof(Computer.Overclock), "kChanceToBreak", 1f);  // one throw is enough to see whether it is thrown
            }
        }

        static GameObject RpwfMake(ulong key, string cls) { return GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(key, 0x319E4F1Du, 0u), cls, null) as GameObject; }

        // A desk, a chair in its slot and the laptop on top (base game, by their keys in the pack), the Sim beside it. Not from the pocket: a free desk of
        // the house may be missing, and EA drops a second order given while the laptop was still in the pocket (InteractionInstance.IsTargetValid).
        static void RpwfDesk(Sim s, Lot home)
        {
            GameObject desk = RpwfMake(0x5A3UL, null), chair = RpwfMake(0x598UL, null);
            if (desk != null) sRpwfMade.Add(desk);
            if (chair != null) sRpwfMade.Add(chair);
            sRpwfPc = RpwfMake(0x40FUL, null) as ComputerLaptop;
            if (desk == null || chair == null || sRpwfPc == null) throw new McpException("setup: no desk, chair or laptop was made");
            FrspPlace(desk, home.EntryPoint(), false);
            desk.AddToWorld();
            chair.AddToWorld();
            sRpwfPc.AddToWorld();
            if (!chair.ParentToSlot(desk, (Slot)ResourceUtils.HashString32("ContainmentSlotChair"))) throw new McpException("setup: the chair does not go to the desk");
            if (!sRpwfPc.ParentToSlot(desk, (Slot)ResourceUtils.HashString32("ContainmentSlotComputer"))) throw new McpException("setup: the laptop does not go on the desk");
            if (!sRpwfPc.IsObjectInFrontOfMe(chair)) sRpwfPc.SetForward(chair.Position - sRpwfPc.Position);
            FrspStand(s, desk.Position);
            if (!sRpwfPc.IsComputerUsable(s, true, false, false)) throw new McpException("setup: EA says the laptop on the desk can't be used (broken " + sRpwfPc.Repairable.Broken + ", chair in front " + sRpwfPc.IsObjectInFrontOfMe(chair) + ")");
        }

        static void RpwfTrigger(int part)
        {
            Sim s = sRpwfSims.Count == 0 ? null : sRpwfSims[0];
            if (part == 0) RpwfGive(Computer.Overclock.Singleton, sRpwfPc, s);
            else if (part == 5) { RpwfSkill(Computer.UpgradeGraphics.Singleton, sRpwfPc, s); RpwfGive(Computer.UpgradeGraphics.Singleton, sRpwfPc, s); }
            else if (part == 1)
            {
                PrivateEye eye = (PrivateEye)s.Occupation;
                eye.ReportsToWrite = 1;
                eye.ReportProgress = 90f;
                sRpwfFunds = s.Household.FamilyFunds;
                for (int k = 0; k < 2; k++)
                    RpwfGive(RpwfDef(typeof(Computer.WriteStakeoutReport), new Type[] { typeof(string), typeof(bool), typeof(bool) }, "Continue Stakeout Report", true, false), sRpwfPc, s);
            }
            else if (part == 2)
            {
                ((PrivateEye)s.Occupation).ReportsToWrite = -1;
                RpwfLoadPass();
            }
            else if (part == 3)
            {
                // two toddlers at once in EA's code: the second circle takes the place of the first in the playpen's memory
                MethodInfo make = typeof(PlaypenClassic).GetMethod("CreateLearnToTalkBroadcaster", kRpwfAll);
                ((RpwfVoidFn)Delegate.CreateDelegate(typeof(RpwfVoidFn), sRpwfPen, make))();  // bind-ok: a concrete method of the playpen
                RpwfF(typeof(PlaypenClassic), "mLearnToTalkBroadcaster").SetValue(sRpwfPen, null);
                RpwfLoadPass();
            }
            else RpwfPlay();
        }

        // SIMULATED: the moment after the other grown-up has stopped, when EA's code has put the playpen's one mark out. The second pair is built by
        // hand: the grown-up's order stands at the head of his queue as the one he is doing, the toddler has him in his use list. Then the Run of the
        // toddler's order (EA's body with our hook) is called: it ends in the same tick, or it waits, and then a second task ends the grown-up's play.
        static void RpwfPlay()
        {
            Sim adult = sRpwfSims[0], child = sRpwfSims[1];
            PlaypenClassic pen = sRpwfPen;
            InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            InteractionInstance plays = RpwfDef(typeof(PlaypenClassic).GetNestedType("PlayWithOutsideSim", kRpwfAll), new Type[] { typeof(Sim), typeof(PlaypenClassic) }, child, pen).CreateInstance(child, adult, p, false, true);
            Type t = typeof(PlaypenClassic).GetNestedType("PlayingWithOutsideSim", kRpwfAll);
            InteractionInstance played = ((InteractionDefinition)RpwfF(t, "Singleton").GetValue(null)).CreateInstance(pen, child, p, false, false);
            RpwfRunFn run = (RpwfRunFn)Delegate.CreateDelegate(typeof(RpwfRunFn), played, t.GetMethod("Run", kRpwfAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null));  // bind-ok: the toddler's own order
            sRpwfPlay = null;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                long start = 0;
                string wrong = "";
                try
                {
                    RpwfF(typeof(PlaypenClassic), "mPlayingWithOutsideSim").SetValue(pen, false);
                    adult.ClearExitReasons();
                    RpwfHead(adult, plays, true);
                    RpwfHead(child, played, true);
                    child.ActorsUsingMe.Add(adult);
                    // ends the grown-up's play as soon as the toddler's order waits
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { RpwfHead(adult, plays, false); child.ActorsUsingMe.Remove(adult); }));
                    start = SimClock.CurrentTicks;
                    run();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { wrong = e.GetType().Name + " in the toddler's order"; }
                finally
                {
                    // EA's loop never waits when the mark is out: the order then ends in the tick it began, before anybody else had a turn
                    sRpwfBug = SimClock.CurrentTicks == start;
                    sRpwfWhat = "the other grown-up has stopped, this one still plays (simulated): his toddler plays on " + !sRpwfBug;
                    sRpwfPlay = wrong;
                    RpwfHead(child, played, false);
                }
            }));
        }

        // Puts an order at the head of a queue as the running one, or takes it out again. Not by Add: nothing may be started.
        static void RpwfHead(Sim s, InteractionInstance order, bool put)
        {
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return;
            IList list = (IList)RpwfF(typeof(InteractionQueue), "mInteractionList").GetValue(s.InteractionQueue);
            if (put) list.Insert(0, order); else list.Remove(order);
            RpwfF(typeof(InteractionQueue), "mIsHeadInteractionActive").SetValue(s.InteractionQueue, put);
        }

        static bool RpwfDoes(Sim s, string what)
        {
            InteractionInstance i = s == null || s.HasBeenDestroyed ? null : s.CurrentInteraction;
            return i != null && i.GetType().Name == what;
        }

        static void RpwfStop(int part)
        {
            Sim s = sRpwfSims[0];
            if (!RpwfDoes(s, part == 0 ? "Overclock" : "UpgradeGraphics") || s.CurrentInteraction.mCurrentStateMachine == null)
            {
                if (s.CurrentInteraction == null && s.InteractionQueue.Count == 0)
                {
                    // the order is gone before the work began (no way to the chair): once more, from beside the desk; after three times it is no accident
                    if (++sRpwfAgain > 3) throw new McpException("the order ended " + sRpwfAgain + " times before the work began (setup failure, no verdict; posture " + s.Posture + ", broken " + sRpwfPc.Repairable.Broken + ")");
                    FrspStand(s, sRpwfPc.Position);
                    RpwfGive(part == 0 ? Computer.Overclock.Singleton : Computer.UpgradeGraphics.Singleton, sRpwfPc, s);
                }
                throw new McpException("setup: the Sim is not at work on the laptop yet (" + (s.CurrentInteraction == null ? "no order" : s.CurrentInteraction.GetType().Name) + ", order given again " + sRpwfAgain + " times)");
            }
            s.AddExitReason(ExitReason.UserCanceled);
            sRpwfStopped = true;
        }

        static void RpwfRead(int part, int left)
        {
            Sim s = sRpwfSims.Count == 0 ? null : sRpwfSims[0];
            if ((part == 0 || part == 5) && !sRpwfStopped) throw new McpException("setup: run op stop before read");
            if (part == 0)
            {
                if (RpwfDoes(s, "Overclock")) throw new McpException("setup: still at the computer");
                sRpwfBug = sRpwfPc.Repairable.Broken;
                sRpwfWhat = "overclock cancelled, the computer is broken " + sRpwfBug;
            }
            else if (part == 5)
            {
                if (RpwfDoes(s, "UpgradeGraphics")) throw new McpException("setup: still at the computer");
                sRpwfBug = left > 0;  // the game can't tell the laptop's shape: this is the hook's count, the look is for the eye
                sRpwfWhat = "upgrade over, by the hook's count the mouse was left beside the laptop " + sRpwfBug;
            }
            else if (part == 1)
            {
                if (RpwfDoes(s, "WriteStakeoutReport")) throw new McpException("setup: still writing");
                PrivateEye eye = (PrivateEye)s.Occupation;
                int paid = s.Household.FamilyFunds - sRpwfFunds;
                if (eye.ReportsToWrite == 1) throw new McpException("setup: no report was written");
                sRpwfBug = eye.ReportsToWrite < 0;
                sRpwfWhat = "one report waiting, ordered twice: paid " + paid + ", waiting now " + eye.ReportsToWrite + ", laptop still on the desk " + (sRpwfPc.Parent != null);
            }
            else if (part == 2)
            {
                int n = ((PrivateEye)s.Occupation).ReportsToWrite;
                sRpwfBug = n < 0;
                sRpwfWhat = "a save with -1 waiting reports, after the load pass " + n;
            }
            else if (part == 3)
            {
                int lost = RpwfCircles();
                sRpwfBug = lost > 0;
                sRpwfWhat = "nobody babbles, talk circles still on " + lost;
            }
            else
            {
                if (sRpwfPlay == null) throw new McpException("setup: the toddler's order was not looked at yet (game paused?)");
                if (sRpwfPlay != "") throw new McpException("setup: " + sRpwfPlay);
            }
        }

        // talk circles of playpens nobody babbles in
        static int RpwfCircles()
        {
            int n = 0;
            FieldInfo saved = RpwfF(typeof(Lot), "mSavedData"), list = RpwfF(saved.FieldType, "mReactions"), call = RpwfF(typeof(ReactionBroadcaster), "mOnEnterCallback");
            foreach (Lot l in LotManager.AllLots)
            {
                IList all = l == null || saved.GetValue(l) == null ? null : list.GetValue(saved.GetValue(l)) as IList;
                if (all == null) continue;
                foreach (object o in all)
                {
                    ReactionBroadcaster b = (ReactionBroadcaster)o;
                    PlaypenClassic pen = b.BroadcastingObject as PlaypenClassic;
                    Delegate d = pen == null ? null : call.GetValue(b) as Delegate;
                    if (d == null || d.Method.Name != "LearnToTalkReaction") continue;
                    bool babbles = false;
                    foreach (Sim s in pen.ActorsUsingMe) if (RpwfDoes(s, "LearnToTalk")) babbles = true;
                    if (!babbles) n++;
                }
            }
            return n;
        }

        static string RpwfCensus()
        {
            int below = 0, eyes = 0;
            foreach (Household h in Household.sHouseholdList)
                foreach (SimDescription d in h.AllSimDescriptions)
                {
                    PrivateEye eye = d.CareerManager == null ? null : d.CareerManager.Occupation as PrivateEye;
                    if (eye == null) continue;
                    eyes++;
                    if (eye.ReportsToWrite < 0) below++;
                }
            return "census: investigators " + eyes + ", below zero " + below + ", lost talk circles " + RpwfCircles();
        }

        static void RpwfUndo()
        {
            foreach (KeyValuePair<FieldInfo, object> p in sRpwfOld) p.Key.SetValue(null, p.Value);
            sRpwfOld.Clear();
            bool playpen = sRpwfPen != null && !sRpwfPen.HasBeenDestroyed;
            foreach (Sim s in sRpwfSims)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.InteractionQueue.CancelAllInteractions();
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sRpwfSims.Clear();
            if (playpen) sRpwfPen.Destroy();  // with it go its marks; the next arm buys a new one
            if (sRpwfPc != null && !sRpwfPc.HasBeenDestroyed) sRpwfPc.Destroy();
            foreach (GameObject o in sRpwfMade) if (!o.HasBeenDestroyed) o.Destroy();
            sRpwfMade.Clear();
            FrspBack();
            sRpwfPen = null; sRpwfPc = null;
            sRpwfSet = false; sRpwfBug = false; sRpwfStopped = false; sRpwfBase = null; sRpwfWhat = null; sRpwfPlay = null;
        }
    }
}

using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Door;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Store.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace;
using Sims3.UI.Hud;
using System.Collections.Generic;
using System.Collections;
using System.Reflection;
using System;

namespace Ts3Agent
{
    // Forced repros for docs/12339, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceHalfDone()
        {
            Dispatcher.Register("karaokeupgrade_force", HfdfKaraoke);
            Dispatcher.Register("paintingstuck_force", HfdfPaint);
            Dispatcher.Register("botstationoff_force", HfdfStation);
            Dispatcher.Register("routineupgrade_force", HfdfRoutine);
        }

        const BindingFlags kHfdfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool HfdfCond();
        delegate bool HfdfWant(Sim s);
        delegate void HfdfBack();
        static IEnumerator<string> sHfdfRun;
        static string sHfdfSwitch, sHfdfState, sHfdfError, sHfdfWhat;
        static bool sHfdfDone, sHfdfBug, sHfdfGood;
        static int[] sHfdfBase;
        static int sHfdfWould, sHfdfFixed;
        static readonly List<HfdfBack> sHfdfBack = new List<HfdfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sHfdfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object HfdfKaraoke(Args a)
        {
            RequireLive();
            return HfdfOp(a, "karaokeupgrade");
        }

        static object HfdfPaint(Args a)
        {
            RequireLive();
            return HfdfOp(a, "paintingstuck");
        }

        static object HfdfStation(Args a)
        {
            RequireLive();
            return HfdfOp(a, "botstationoff");
        }

        static object HfdfRoutine(Args a)
        {
            RequireLive();
            return HfdfOp(a, "routineupgrade");
        }

        static object HfdfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = HfdfUndo(); return r; }
            if (op == "start")
            {
                HfdfUndo();
                sHfdfSwitch = sw;
                sHfdfRun = HfdfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sHfdfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sHfdfRun != null)
                {
                    try
                    {
                        if (sHfdfRun.MoveNext()) sHfdfState = sHfdfRun.Current;
                        else { sHfdfRun = null; sHfdfDone = true; sHfdfState = "done"; }
                    }
                    catch (Exception e) { sHfdfRun = null; sHfdfError = sHfdfState + ": " + e.Message; }
                }
                r["done"] = sHfdfDone; r["state"] = sHfdfState;
                if (sHfdfError != null) r["error"] = sHfdfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sHfdfDone) throw new McpException(sw + "_force: the run is not finished: " + (sHfdfError ?? sHfdfState));
            string verdict = sHfdfBug && !sHfdfGood && sHfdfWould > 0 && sHfdfFixed == 0 ? "BROKEN" : sHfdfGood && !sHfdfBug && sHfdfFixed > 0 && sHfdfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sHfdfWhat + "; controls ok; would " + sHfdfWould + ", fixed " + sHfdfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> HfdfRunOf(string sw)
        {
            switch (sw)
            {
                case "karaokeupgrade": return HfdfKaraokeRun();
                case "paintingstuck": return HfdfPaintRun();
                case "botstationoff": return HfdfStationRun();
                default: return HfdfRoutineRun();
            }
        }

        static int HfdfUndo()
        {
            int n = sHfdfBack.Count;
            sHfdfRun = null; sHfdfSwitch = null; sHfdfState = null; sHfdfError = null; sHfdfWhat = null; sHfdfBase = null;
            sHfdfDone = sHfdfBug = sHfdfGood = false; sHfdfWould = sHfdfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sHfdfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("half done undo: " + e.Message); }
            sHfdfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] HfdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117602) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void HfdfMark() { sHfdfBase = (int[])HfdfCounters().Clone(); }

        static int HfdfMoved(int which)
        {
            string sw = sHfdfSwitch;
            int slot = (sw == "karaokeupgrade" ? 117591 : sw == "paintingstuck" ? 117594 : sw == "botstationoff" ? 117597 : 117600) + which;
            return HfdfCounters()[slot] - sHfdfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void HfdfTake()
        {
            sHfdfWould = HfdfMoved(0); sHfdfFixed = HfdfMoved(1);
            if (HfdfMoved(2) != 0) throw new McpException("errors counted: " + HfdfMoved(2));
        }

        static void HfdfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (HfdfMoved(0) != 0 || HfdfMoved(1) != 0 || HfdfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> HfdfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object HfdfGet(object o, Type t, string f) { return t.GetField(f, kHfdfAll).GetValue(o); }

        static IEnumerable<string> HfdfUntil(string what, float minutes, HfdfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance HfdfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("setup: the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim HfdfPick(HfdfWant want)
        {
            if (sHfdfPicked.Count == 0) sHfdfBack.Add(delegate { sHfdfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sHfdfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sHfdfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sHfdfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    me.SetPosition(was);
                });
                return me;
            }
            throw new McpException("setup: no idle grown-up resident left");
        }

        // Puts a Sim about this far from a thing, on the same lot and out of doors.
        static void HfdfStand(Sim s, GameObject by, float dist)
        {
            for (int i = 0; i < 16; i++)
            {
                double w = Math.PI * i / 8;
                Vector3 p = by.Position + new Vector3((float)(dist * Math.Cos(w)), 0f, (float)(dist * Math.Sin(w))), fwd = Vector3.UnitZ;
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref p, ref fwd)) continue;
                float d = (p - by.Position).Length();
                if (d < dist * 0.6f || d > dist * 1.5f || LotManager.GetLotAtPoint(p) != by.LotCurrent) continue;
                s.SetPosition(p);
                if (s.GetRoomId(eRoomDefinition.LightBlocking) == 0) return;
            }
            throw new McpException("setup: no free place " + dist + " m from the " + by.GetType().Name);
        }

        static void HfdfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        // An order of EA's that tells how it ended: true = done, false = not done, null = still going.
        sealed class HfdfEnd { public InteractionInstance Order; public bool? Done; }

        static HfdfEnd HfdfTold(InteractionDefinition def, GameObject target, Sim s)
        {
            HfdfEnd e = new HfdfEnd();
            e.Order = def.CreateInstanceWithCallbacks(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true, null, delegate { e.Done = true; }, delegate { e.Done = false; });
            if (e.Order == null || !s.InteractionQueue.Add(e.Order)) throw new McpException("setup: the queue refused EA's order");
            return e;
        }

        static string HfdfSay(bool? done) { return done == null ? "still going" : done.Value ? "done" : "not done"; }

        static GameObject HfdfMailbox(Sim s)
        {
            GameObject box = s.LotHome.FindMailbox();
            if (box == null) throw new McpException("setup: no mailbox at the resident's home");
            return box;
        }

        // ---- shared set-up -------------------------------------------------------------------------------------------------

        // An object of the catalogue by its class; the name only narrows the search.
        static T HfdfMake<T>(string part, Sim near) where T : GameObject
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(part) < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                T o = g as T;
                if (o != null) { HfdfPut(o, near); return o; }
                HfdfDestroy(g);
            }
            throw new McpException("setup: no " + typeof(T).Name + " in the catalogue");
        }

        static void HfdfPut(GameObject o, Sim near)
        {
            sHfdfBack.Add(delegate { HfdfDestroy(o); });
            if (!GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(near.Position), false)) throw new McpException("setup: no room for the " + o.GetType().Name);
        }

        static void HfdfTune(Type t, string f, object v)
        {
            FieldInfo i = t.GetField(f, kHfdfAll);
            if (i == null) throw new McpException("setup: " + t.Name + "." + f + " not found");
            object old = i.GetValue(null);
            sHfdfBack.Add(delegate { i.SetValue(null, old); });
            i.SetValue(null, v);
        }

        static Skill HfdfTeach(Sim s, SkillNames name, int level)
        {
            bool had = s.SkillManager.HasElement(name);
            Skill k = s.SkillManager.AddElement(name);
            if (k == null) throw new McpException("setup: the Sim cannot learn " + name);
            if (!had) sHfdfBack.Add(delegate { if (!s.HasBeenDestroyed) s.SkillManager.RemoveElement(name); });
            if (k.SkillLevel < level) k.ForceSkillLevelUp(level);
            return k;
        }

        static Sim HfdfHome()
        {
            Sim s = HfdfPick(delegate (Sim x) { return x.LotHome.FindMailbox() != null && !x.HasTrait(TraitNames.Unlucky) && !x.BuffManager.HasElement(BuffNames.SingedElectricity); });
            HfdfStand(s, HfdfMailbox(s), 6f);
            return s;
        }

        static float HfdfSince(DateAndTime t) { return SimClock.ElapsedTime(TimeUnit.Minutes, t); }

        static void HfdfCancel(Sim s) { s.AddExitReason(ExitReason.UserCanceled); }

        // ---- karaokeupgrade ------------------------------------------------------------------------------------------------

        static InteractionDefinition HfdfKaraokeOrder(string name)
        {
            return (InteractionDefinition)typeof(KaraokeMachine).GetNestedType(name, kHfdfAll).GetField("Singleton", kHfdfAll).GetValue(null);
        }

        static IEnumerable<string> HfdfKaraokeRun()
        {
            Sim s = HfdfHome();
            KaraokeMachine k = HfdfMake<KaraokeMachine>("karaoke", s);
            HfdfTeach(s, SkillNames.Handiness, 8);
            HfdfTune(typeof(Handiness), "UpgradeChanceFailMin", 0f);
            HfdfTune(typeof(Handiness), "UpgradeChanceFailMax", 0f);
            UpgradableComponent c = k.Upgradable;
            FieldInfo began = typeof(UpgradableComponent).GetField("mUpgradeStartTime", kHfdfAll);
            float own = KaraokeMachine.kUpgradeTuningSingingSynth.UpgradeTime, other = k.Repairable.UpgradeTuning.UpgradeTime;
            if (own < 60f || other > 20f) throw new McpException("setup: other upgrade times than shipped (" + own + ", " + other + ")");

            // control: the "unbreakable" upgrade, cancelled in the middle, keeps its own numbers
            HfdfMark();
            string[] names = { "UpgradeKaraokeMachineUnbreakable", "UpgradeKaraokeMachineSingingSynthesizer", "UpgradeKaraokeMachineSingingSynthesizer" };
            int[] pct = new int[3];
            bool[] got = new bool[3];
            float[] wait = { 5f, other + 5f, other * 0.5f + 4f };
            for (int i = 0; i < 3; i++)
            {
                if (i == 2) { c.CurrentUpgrade = Upgrade.None; c.SetPercentageComplete(Upgrade.SingingSynthesizer, 0.5f); }  // started in an old save, half done
                DateAndTime from = SimClock.CurrentTime();
                HfdfEnd e = HfdfTold(HfdfKaraokeOrder(names[i]), k, s);
                foreach (string w in HfdfUntil("the upgrade starts (" + i + ")", 90f, delegate { return e.Done != null || s.CurrentInteraction == e.Order && ((DateAndTime)began.GetValue(c)).Ticks > from.Ticks; })) yield return w;
                if (e.Done != null) throw new McpException("setup: the upgrade order ended before it began");
                DateAndTime t = SimClock.CurrentTime();
                foreach (string w in HfdfUntil("the Sim works (" + i + ")", 60f, delegate { return HfdfSince(t) >= wait[i] || e.Done != null; })) yield return w;
                HfdfCancel(s);
                foreach (string w in HfdfUntil("the cancelled order ends (" + i + ")", 60f, delegate { return e.Done != null; })) yield return w;
                Upgrade goal = i == 0 ? Upgrade.Unbreakable : Upgrade.SingingSynthesizer;
                got[i] = c.CurrentUpgrade == goal;
                pct[i] = c.PercentComplete(goal);
                if (i == 0) { HfdfControl("the other upgrade, cancelled after 5 minutes", !got[0] && pct[0] > 20 && pct[0] < 90); HfdfMark(); }
            }
            HfdfTake();
            sHfdfBug = got[1] && got[2];
            sHfdfGood = !got[1] && pct[1] > 0 && pct[1] < 25 && !got[2] && pct[2] >= 50 && pct[2] < 65;
            sHfdfWhat = "cancelled after " + wait[1] + " of " + own + " minutes: " + (got[1] ? "upgrade finished" : pct[1] + " %") + "; one started before, at 50 %, cancelled after " + wait[2] + " minutes: " + (got[2] ? "upgrade finished" : pct[2] + " %");
        }

        // ---- paintingstuck -------------------------------------------------------------------------------------------------

        static IEnumerable<string> HfdfPaintRun()
        {
            Sim s = HfdfHome();
            PaintingSkill skill = (PaintingSkill)HfdfTeach(s, SkillNames.Painting, 1);
            HfdfTune(typeof(PaintingSkill), "kNumPaintingsNeededForBrushmaster", int.MaxValue);
            FieldInfo spent = typeof(Easel).GetField("mPaintTimeSpent", kHfdfAll), goalNum = typeof(PaintingSkill).GetField("kNumPaintingsNeededForBrushmaster", kHfdfAll);
            if (s.HasTrait(TraitNames.EfficientChip)) throw new McpException("setup: a painter with the Efficient chip");
            string[] said = new string[2];
            bool[] bug = new bool[2], good = new bool[2];
            for (int i = 0; i < 2; i++)
            {
                // 0: started slowly, then he becomes a Brushmaster at 60 %. 1: started at the double speed, which he loses shortly before the end.
                goalNum.SetValue(null, i == 0 ? int.MaxValue : 0);
                Easel easel = HfdfMake<Easel>("easel", s);
                if (!easel.StartPainting(s, PaintingSkill.CanvasSize.Large, PaintingStyle.PaintBasic, false)) throw new McpException("setup: EA's easel refused the canvas");
                float all = Easel.GetTotalPaintTime(s, PaintingSkill.CanvasSize.Large, false);
                spent.SetValue(easel, i == 0 ? all * 0.6f : all - 3f);
                easel.UpdateProgress();
                HfdfMark();
                HfdfControl("the speed has not changed", Math.Abs(easel.GetPercentComplete(s) - (float)spent.GetValue(easel) / all) < 0.001f);
                goalNum.SetValue(null, i == 0 ? 0 : int.MaxValue);
                HfdfEnd e = HfdfTold(Easel.Paint.Singleton, easel, s);
                foreach (string w in HfdfUntil("the Sim goes to the easel (" + i + ")", 90f, delegate { return e.Done != null || easel.ActorsUsingMe.Contains(s); })) yield return w;
                DateAndTime t = SimClock.CurrentTime();
                foreach (string w in HfdfUntil("the Sim paints (" + i + ")", 60f, delegate { return e.Done != null || HfdfSince(t) >= 25f; })) yield return w;
                bool finished = easel.CurrentCanvas == null || easel.IsPaintingComplete();
                if (i == 0)
                {
                    bug[0] = e.Done != null && !finished;
                    bool goesOn = e.Done == null && !finished;
                    if (goesOn)
                    {
                        spent.SetValue(easel, all - 3f);
                        t = SimClock.CurrentTime();
                        foreach (string w in HfdfUntil("the picture gets finished", 60f, delegate { return e.Done != null || HfdfSince(t) >= 25f; })) yield return w;
                        finished = easel.CurrentCanvas == null || easel.IsPaintingComplete();
                        good[0] = e.Done == true && finished;
                    }
                    said[0] = "Brushmaster at 60 %: " + (goesOn ? "paints on, " : "stops by himself, ") + (finished ? "finished" : "not finished");
                }
                else
                {
                    bug[1] = e.Done == null && finished;
                    good[1] = e.Done == true && finished;
                    said[1] = "speed lost 3 minutes before the end: " + (finished ? "finished" : "not finished") + ", order " + HfdfSay(e.Done) + " after 25 minutes";
                }
                s.InteractionQueue.CancelAllInteractions();
                foreach (string w in HfdfUntil("the Sim is free again (" + i + ")", 60f, delegate { return e.Done != null; })) yield return w;
                if (i == 0) { sHfdfWould += HfdfMoved(0); sHfdfFixed += HfdfMoved(1); }
            }
            int w0 = sHfdfWould, f0 = sHfdfFixed;
            HfdfTake();
            sHfdfWould += w0; sHfdfFixed += f0;
            sHfdfBug = bug[0] && bug[1];
            sHfdfGood = good[0] && good[1];
            sHfdfWhat = said[0] + "; " + said[1];
        }

        // ---- botstationoff -------------------------------------------------------------------------------------------------

        // The game gives no way to read an object's look: the verdict rests on the counters and on a station that nobody uses any more.
        static IEnumerable<string> HfdfStationRun()
        {
            Sim s = HfdfHome();
            BotMakingStation b = HfdfMake<BotMakingStation>("bot", s);
            HfdfTeach(s, SkillNames.BotBuilding, 5);
            InsectType kind = InsectType.Undefined;
            foreach (KeyValuePair<InsectType, InsectData> p in InsectData.sData) if (p.Value is NaniteData) { kind = p.Key; break; }
            if (kind == InsectType.Undefined) throw new McpException("setup: no nanites in the game's list");
            InteractionDefinition def = new BotMakingStation.CreateNanites.Definition("nanite", 0, kind, 1);
            // SIMULATED, in one go: EA's order is made but not run; it gets what Run has set when its loop is over (the state machine, the look
            // "on", the exit reason), then EA's own Cleanup of the order is called, which every order runs when it ends.
            for (int i = 0; i < 2; i++)
            {
                HfdfMark();
                InteractionInstance one = def.CreateInstance(b, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (one == null) throw new McpException("setup: EA's order could not be made");
                one.AcquireStateMachine("BotMakingStation");
                StateMachineClient smc = one.mCurrentStateMachine;
                if (smc == null) throw new McpException("setup: no state machine for the station");
                b.SetGeometryState("on");
                s.ClearExitReasons();
                s.AddExitReason(i == 0 ? ExitReason.Finished : ExitReason.UserCanceled);
                try { one.Cleanup(); }
                finally { s.ClearExitReasons(); smc.Dispose(); }
                if (b.ActorsUsingMe.Count != 0) throw new McpException("setup: somebody uses the station");
                if (i == 0) HfdfControl("a nanite worked on to the end", true);
            }
            HfdfTake();
            sHfdfBug = sHfdfWould > 0;
            sHfdfGood = sHfdfFixed > 0;
            sHfdfWhat = "SIMULATED: nanite cancelled, station free: " + (sHfdfGood ? "switched off" : "left on");
            yield break;
        }

        // ---- routineupgrade ------------------------------------------------------------------------------------------------

        // The calls of EA's upgrade order (RoutineMachine.UpgradeBase.Run) in EA's order, without its walk, its animations and the chance to
        // break by use: the Store's animations are missing where the item is not installed.
        public sealed class HfdfRoutineOrder : RoutineMachine.UpgradeSpeakers
        {
            [DoesntRequireTuning]
            internal sealed class Def : InteractionDefinition<Sim, RoutineMachine, HfdfRoutineOrder>
            {
                protected override bool Test(Sim a, RoutineMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, RoutineMachine target, InteractionObjectPair iop) { return "routineupgrade test"; }
            }

            protected override bool Run()
            {
                StandardEntry();
                UpgradableComponent c = Target.UpgradableComponent;
                c.StartUpgrade(UpgradeFeature, this, TuningParams);
                bool ok = DoLoop(ExitReason.Default);
                Target.UpgradeChangedCallback(Upgrade.None, Upgrade.None);  // calls UpdateGeometry, as EA's order does here
                if (c.UpgradeResult == UpgradeResult.Failure) Target.Repairable.BreakObject();
                c.GetUpgradeResult(TuningParams, Actor);
                StandardExit();
                return ok;
            }
        }

        static IEnumerable<string> HfdfRoutineRun()
        {
            Sim s = HfdfHome();
            HfdfTeach(s, SkillNames.Handiness, 5);
            if (s.HasTrait(TraitNames.Handy)) throw new McpException("setup: a handy Sim never fails");
            RoutineMachine m = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), typeof(RoutineMachine).FullName, null) as RoutineMachine;  // on the body of the base game's xylophone
            if (m == null) throw new McpException("setup: the game makes no object with the class RoutineMachine");
            HfdfPut(m, s);
            foreach (string w in HfdfRest("the machine is placed", 2)) yield return w;
            if (m.Upgradable == null || m.Repairable == null) throw new McpException("setup: the machine has no upgrades");
            Handiness.UpgradeTuning t0 = (Handiness.UpgradeTuning)HfdfGet(null, typeof(RoutineMachine.UpgradeSpeakers), "kAddSpeakersTuning");
            if (t0.UpgradeTime < 60f) throw new McpException("setup: the Store's upgrade numbers are not loaded");
            float bad = t0.BadFailureChance;
            bool puddle = t0.ShouldShockInPuddle;
            sHfdfBack.Add(delegate { t0.BadFailureChance = bad; t0.ShouldShockInPuddle = puddle; });
            t0.BadFailureChance = 0f; t0.ShouldShockInPuddle = false;
            foreach (string f in new string[] { "UpgradeChanceFailMin", "UpgradeChanceFailMax", "UpgradePercentFailTimeMin", "UpgradePercentFailTimeMax" }) HfdfTune(typeof(Handiness), f, 100f);
            InteractionTuning tuning = AutonomyTuning.GetTuning(typeof(RoutineMachine.UpgradeSpeakers).FullName + "+Definition", typeof(RoutineMachine).FullName);
            if (tuning == null) throw new McpException("setup: no tuning for EA's upgrade order");
            FieldInfo began = typeof(UpgradableComponent).GetField("mUpgradeStartTime", kHfdfAll);
            bool broke = false;
            int pct = 0;
            for (int i = 0; i < 2; i++)
            {
                HfdfMark();
                HfdfEnd e = HfdfTold(new HfdfRoutineOrder.Def(), m, s);
                typeof(InteractionObjectPair).GetField("mTuning", kHfdfAll).SetValue(e.Order.InteractionObjectPair, tuning);
                DateAndTime from = SimClock.CurrentTime();
                foreach (string w in HfdfUntil("the upgrade runs (" + i + ")", 60f, delegate { return e.Done != null || s.CurrentInteraction == e.Order && HfdfSince(from) >= 6f; })) yield return w;
                if (e.Done != null || m.Upgradable.UpgradeResult != UpgradeResult.Failure) throw new McpException("setup: no attempt that will fail (" + m.Upgradable.UpgradeResult + ")");
                // control: the time of the failure is over, the machine breaks as EA wrote it
                if (i == 0) began.SetValue(m.Upgradable, new DateAndTime(SimClock.CurrentTime().Ticks - SimClock.ConvertToTicks(t0.UpgradeTime + 5f, TimeUnit.Minutes)));
                HfdfCancel(s);
                foreach (string w in HfdfUntil("the order ends (" + i + ")", 60f, delegate { return e.Done != null; })) yield return w;
                broke = m.Repairable.Broken;
                pct = m.Upgradable.PercentComplete(Upgrade.SoupUpSpeakers);
                if (i > 0) continue;
                HfdfControl("a failure that was due breaks the machine", broke);
                typeof(RepairableComponent).GetField("mBroken", kHfdfAll).SetValue(m.Repairable, false);
                if (m.Repairable.Broken) throw new McpException("setup: the machine is still broken");
            }
            HfdfTake();
            sHfdfBug = broke;
            sHfdfGood = !broke && pct > 0 && pct < 25;
            sHfdfWhat = "upgrade cancelled after 6 of " + t0.UpgradeTime + " minutes: machine " + (broke ? "broken" : "whole") + ", " + pct + " % kept";
        }
    }
}

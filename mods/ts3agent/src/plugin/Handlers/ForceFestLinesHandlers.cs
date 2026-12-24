using System;
using System.Collections;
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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12312 (ops setup|trigger|read|undo; read has done=true and the verdict line when the orders have ended).
    // The two lines: real orders, taken back the way the player does it (HudModel); then another Sim must get his turn.
    // Face paint: no real trip. The departure part and the arrival part of the fix are called for the active Sim, and in between the
    // timer is taken away as EA does when it builds the Sim anew. undo puts everything back.
    public static partial class Handlers
    {
        static void RegisterForceFestLines()
        {
            Dispatcher.Register("minifridgeline_force", delegate (Args a) { return FflhRun(a, 0); });
            Dispatcher.Register("deskline_force", delegate (Args a) { return FflhRun(a, 1); });
            Dispatcher.Register("facepainttrip_force", delegate (Args a) { return FflhRun(a, 2); });
        }

        static readonly string[] kFflhSwitch = { "minifridgeline", "deskline", "facepainttrip" };
        static readonly int[] kFflhWould = { 116683, 116686, 116692 };
        const BindingFlags kFflhAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float kFflhWait = 90f;        // Sim minutes one step may take before the run is void (our number)
        const float kFflhPaintHours = 0.5f; // what is left on the face paint's timer at the departure (our number)
        const float kFflhPaintWait = 45f;   // Sim minutes after which paint that is still there counts as staying (our number)
        static GameObject sFflhObj, sFflhFood;
        static Sim sFflhSim;
        static readonly List<Sim> sFflhOthers = new List<Sim>();
        static readonly List<Vector3> sFflhOtherPos = new List<Vector3>();
        static readonly List<int> sFflhFunds = new List<int>();     // active household, then the others
        static readonly List<int[]> sFflhPref = new List<int[]>();  // the active Sim, then the others
        static readonly List<float> sFflhLiking = new List<float>();
        static ulong sFflhSimId;  // from the arm before, so the second arm takes the same Sims
        static ulong[] sFflhOtherIds = new ulong[2];
        static Vector3 sFflhSpot;
        static int[] sFflhBase;
        static bool sFflhSet, sFflhDone, sFflhBug, sFflhSame, sFflhPainted;
        static int sFflhRunNo;  // an older driver task stops when this changes
        static string sFflhWhat, sFflhVoid;

        delegate bool FflhTest();

        sealed class FflhVoid : Exception { public FflhVoid(string m) : base(m) { } }

        static object FflhRun(Args a, int part)
        {
            RequireLive();
            string sw = kFflhSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFflhSet; FflhUndo(); TstgBack(); return r; }
            if (op == "stand")  // the active Sim stops what he does until undo: a Sim who sits or lies gets up with the reset, a moment later
            {
                Sim me = Sim.ActiveActor;
                if (me == null || !me.IsHuman || me.LotHome == null) throw new McpException("the active Sim is not a human with a home");
                bool stood = me.Posture is Sim.StandingPosture;
                TstgHold(me, true);
                if (!stood) me.SetObjectToReset();
                r["stood"] = stood;
                return r;
            }
            if (op == "setup")
            {
                FflhUndo();
                sFflhSet = true;
                try { FflhSetup(part); }
                catch { FflhUndo(); TstgBack(); throw; }
                r["sameSims"] = sFflhSame;
                return r;
            }
            if (!sFflhSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116694) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (sFflhBase != null) throw new McpException(sw + "_force: run op setup before the next trigger");
                sFflhBase = (int[])c.Clone();
                int run = sFflhRunNo;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try { if (part == 0) FflhFridge(run); else if (part == 1) FflhBooth(run); else FflhPaint(run); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { if (run == sFflhRunNo) sFflhVoid = e is FflhVoid ? e.Message : e.ToString(); }
                    if (run == sFflhRunNo) sFflhDone = true;
                }));
                r["started"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFflhBase == null) throw new McpException(sw + "_force: run op trigger before read");
            r["done"] = sFflhDone;
            if (!sFflhDone) return r;
            int ws = kFflhWould[part];
            int would = c[ws] - sFflhBase[ws], fixd = c[ws + 1] - sFflhBase[ws + 1], err = c[ws + 2] - sFflhBase[ws + 2];
            string verdict = sFflhVoid != null || err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFflhBug ? "BROKEN" : fixd > 0 && would == 0 && !sFflhBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + (sFflhVoid != null ? "setup: " + sFflhVoid : sFflhWhat) + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // Waits for a state, not for a time; void when it does not come.
        static void FflhUntil(int run, string what, FflhTest there)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!there())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > kFflhWait) throw new FflhVoid("this did not happen: " + what);
                Simulator.Sleep(0u);
                if (run != sFflhRunNo) throw new FflhVoid("a newer run took over");
            }
        }

        static InteractionInstance FflhOrder(InteractionDefinition d, GameObject target, Sim actor)
        {
            InteractionInstance i = d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!actor.InteractionQueue.Add(i)) throw new FflhVoid("the order was not taken: " + d.GetType().FullName);
            return i;
        }

        static InteractionDefinition FflhBoothOrder(string name)
        {
            return (InteractionDefinition)typeof(KissingBooth).GetNestedType(name, kFflhAll).GetField("Singleton", kFflhAll | BindingFlags.DeclaredOnly).GetValue(null);
        }

        static bool FflhIn(SimQueue line, Sim s) { List<Sim> l = line.SimsInQueue; return l != null && l.Contains(s); }

        static GameObject FflhMake(string part, Type t)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if (p.ObjectInstanceName == null || p.ObjectInstanceName.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                if (g != null && t.IsInstanceOfType(g)) return g;
                if (g != null) g.Destroy();
            }
            throw new McpException("not in the catalog (pack missing?): " + part);
        }

        static bool FflhReach(Sim s, GameObject o, Slot slot)
        {
            Route route = s.CreateRoute();
            return route.PlanToSlot(o, slot).Succeeded();
        }

        // Some metres away, so that the walk can be broken off (6 m tried first, at least 3 m: our numbers).
        static void FflhPlaceAway(GameObject o, Sim a, Slot[] slots)
        {
            o.AddToWorld();
            for (int n = 0; n < 16; n++)
            {
                double ang = n * Math.PI / 4;
                float far = n < 8 ? 6f : 9f;
                Vector3 near = a.Position + new Vector3((float)Math.Cos(ang) * far, 0f, (float)Math.Sin(ang) * far), pos, fwd;
                World.FindGoodLocationParams fp = new World.FindGoodLocationParams(near);
                if (!GlobalFunctions.FindGoodLocation(o, fp, out pos, out fwd) || (pos - a.Position).Length() < 3f) continue;
                o.SetPosition(pos);
                o.SetForward(fwd);
                bool ok = o.LotCurrent == a.LotCurrent;
                foreach (Slot s in slots) ok = ok && FflhReach(a, o, s);
                if (ok) return;
            }
            throw new McpException("no free place some metres from the active Sim: move him to an open spot");
        }

        static readonly FieldInfo sFflhMale = typeof(SimDescription).GetField("mGenderPreferenceMale", kFflhAll), sFflhFemale = typeof(SimDescription).GetField("mGenderPreferenceFemale", kFflhAll);

        static void FflhNoteSim(Sim s)
        {
            sFflhFunds.Add(s.Household.FamilyFunds);
            sFflhPref.Add(new int[] { (int)sFflhMale.GetValue(s.SimDescription), (int)sFflhFemale.GetValue(s.SimDescription) });
            Relationship rel = s == sFflhSim ? null : Relationship.Get(s, sFflhSim, false);
            sFflhLiking.Add(rel == null ? 0f : rel.LTR.Liking);
        }

        static void FflhBackSim(Sim s, int n)
        {
            if (s.Household != null && s.Household.FamilyFunds != sFflhFunds[n]) s.Household.SetFamilyFunds(sFflhFunds[n]);
            sFflhMale.SetValue(s.SimDescription, sFflhPref[n][0]);
            sFflhFemale.SetValue(s.SimDescription, sFflhPref[n][1]);
            Relationship rel = s == sFflhSim ? null : Relationship.Get(s, sFflhSim, false);
            if (rel != null && rel.LTR.Liking != sFflhLiking[n]) rel.LTR.UpdateLiking(sFflhLiking[n] - rel.LTR.Liking);
        }

        static void FflhSetup(int part)
        {
            Sim a = Sim.ActiveActor;
            if (a != null && TstgOf(a) != null) TstgPlace(a, a.LotHome);  // op stand: in the open at home, wherever he was
            if (a == null || a.LotCurrent == null || a.LotCurrent.IsWorldLot || a.InteractionQueue == null || !a.IsHuman) throw new McpException("the active Sim is not a human on a lot");
            if (!(a.Posture is Sim.StandingPosture)) throw new McpException("the active Sim must stand");
            sFflhSim = a;
            a.InteractionQueue.CancelAllInteractions();
            sFflhSame = a.SimDescription.SimDescriptionId == sFflhSimId;
            if (sFflhSame) a.SetPosition(sFflhSpot);
            sFflhSimId = a.SimDescription.SimDescriptionId;
            sFflhSpot = a.Position;
            FflhNoteSim(a);
            if (part == 2)
            {
                if (FflhHasPaint(a.SimDescription)) throw new McpException("the active Sim already has paint on his face: take another Sim");
                foreach (SimDescription d in a.Household.AllSimDescriptions)
                    if (FflhTimers().ContainsKey(d.SimDescriptionId)) throw new McpException("a Sim of the household already has a face paint timer");
                return;
            }
            if (!a.SimDescription.YoungAdultOrAbove) throw new McpException("the active Sim is not an adult");
            int need = part == 0 ? 1 : 2;
            Sim[] pick = new Sim[need];
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost
                    || s.SimDescription.IsRobot || s.SimDescription.IsMummy || s.SimDescription.IsVampire || s.SimDescription.IsImaginaryFriend || s.Service != null || s.SimDescription.AssignedRole != null || s.IsSleeping || s.Household == null
                    || s.Parent != null || s.RabbitHoleCurrent != null || !(s.Posture is Sim.StandingPosture) || s.Genealogy.IsSufficientlyRelatedToRuleOutRomance(a.Genealogy)) continue;
                ulong id = s.SimDescription.SimDescriptionId;
                int at = id == sFflhOtherIds[0] ? 0 : id == sFflhOtherIds[1] && need > 1 ? 1 : -1;
                if (at < 0) for (int n = 0; n < need && at < 0; n++) if (pick[n] == null) at = n;
                if (at < 0) continue;
                Sim moved = pick[at];
                pick[at] = s;
                for (int n = 0; moved != null && n < need; n++) if (pick[n] == null) { pick[n] = moved; moved = null; }
            }
            for (int n = 0; n < need; n++)
            {
                Sim s = pick[n];
                if (s == null) throw new McpException("not enough standing adult townies: " + need + " needed");
                sFflhSame = sFflhSame && s.SimDescription.SimDescriptionId == sFflhOtherIds[n];
                sFflhOtherIds[n] = s.SimDescription.SimDescriptionId;
            }
            if (part == 0)
            {
                sFflhObj = FflhMake("refrigeratorMini", typeof(MiniFridge));
                FflhPlaceAway(sFflhObj, a, new Slot[] { Slot.RoutingSlot_0 });
            }
            else
            {
                float[] open = (float[])typeof(KissingBooth).GetField("kSelectableSimHoursKissingBooth", kFflhAll).GetValue(null);
                if (!SimClock.IsTimeBetweenTimes(open[0], open[1])) throw new McpException("the kissing booth is closed at this hour (open " + open[0] + " to " + open[1] + ")");
                KissingBooth b = (KissingBooth)(sFflhObj = FflhMake("kissingbooth", typeof(KissingBooth)));
                b.SetBoothGender(a.IsFemale);
                FflhPlaceAway(b, a, new Slot[] { Slot.RoutingSlot_0 });
            }
            foreach (Sim s in pick)
            {
                sFflhOthers.Add(s);
                sFflhOtherPos.Add(s.Position);
                FflhNoteSim(s);
                s.InteractionQueue.CancelAllInteractions();
                Vector3 pos, fwd;
                World.FindGoodLocationParams fp = new World.FindGoodLocationParams(a.Position);
                if (!GlobalFunctions.FindGoodLocation(s, fp, out pos, out fwd)) throw new McpException("no free place for the second Sim");
                s.SetPosition(pos);
                s.SetForward(fwd);
            }
        }

        static InteractionInstance FflhSnack(MiniFridge f, Sim s)
        {
            List<Recipe> l = f.GetSnackList(s, f);
            if (l == null || l.Count == 0) throw new FflhVoid("the fridge has no snack for this Sim");
            Type t = typeof(MiniFridge.HaveSnack).GetNestedType("Definition", kFflhAll);
            return FflhOrder((InteractionDefinition)t.GetConstructor(new Type[] { typeof(Recipe) }).Invoke(new object[] { l[0] }), f, s);
        }

        // The active Sim orders a snack and is called back on the way; then a second Sim wants one.
        static void FflhFridge(int run)
        {
            MiniFridge f = (MiniFridge)sFflhObj;
            Sim a = sFflhSim, b = sFflhOthers[0];
            FieldInfo thing = typeof(MiniFridge.HaveSnack).GetField("mThingToPrepareOrEat", kFflhAll);
            InteractionInstance one = FflhSnack(f, a);
            FflhUntil(run, "the first Sim walks to the fridge", delegate { return a.CurrentInteraction == one && f.Line.FirstSim == a && a.IsRouting; });
            if (Sim.ActiveActor != a) throw new FflhVoid("another Sim was selected");
            Sims3.UI.Responder.Instance.HudModel.CancelInteraction(one.Id);
            FflhUntil(run, "the first order ends", delegate { return !a.InteractionQueue.HasInteraction(one); });
            if (one.StandardEntryCalled) throw new FflhVoid("the first Sim was at the fridge before he was called back");
            bool left = FflhIn(f.Line, a);
            InteractionInstance two = FflhSnack(f, b);
            FflhUntil(run, "the second order ends", delegate
            {
                GameObject g = thing.GetValue(two) as GameObject;
                if (g != null) sFflhFood = g;
                return !b.InteractionQueue.HasInteraction(two);
            });
            FflhResult(left, two.StandardEntryCalled && sFflhFood != null, "the snack");
        }

        // The active Sim keeps the booth and leaves it while a customer walks up; then he is back and another customer comes.
        static void FflhBooth(int run)
        {
            KissingBooth k = (KissingBooth)sFflhObj;
            Sim a = sFflhSim, b = sFflhOthers[0], d = sFflhOthers[1];
            InteractionDefinition attend = FflhBoothOrder("AttendToKissingBooth"), ask = FflhBoothOrder("AskToBeKissed");
            FflhOrder(attend, k, a);
            FflhUntil(run, "the active Sim keeps the booth", delegate { return k.GetSimCurrentlyAttendingBooth() == a; });
            InteractionInstance one = FflhOrder(ask, a, b);
            FflhUntil(run, "the first customer walks up", delegate { return b.CurrentInteraction == one && k.Line.FirstSim == b && b.IsRouting; });
            if (Sim.ActiveActor != a) throw new FflhVoid("another Sim was selected");
            Sims3.UI.Responder.Instance.HudModel.CancelPosture();
            FflhUntil(run, "the booth is left and the first order ends", delegate { return !b.InteractionQueue.HasInteraction(one) && k.GetSimCurrentlyAttendingBooth() == null && a.Posture is Sim.StandingPosture; });
            if (one.StandardEntryCalled) throw new FflhVoid("the first customer was kissed before the booth was left");
            bool left = FflhIn(k.Line, b);
            FflhOrder(attend, k, a);
            FflhUntil(run, "the active Sim is back at the booth", delegate { return k.GetSimCurrentlyAttendingBooth() == a; });
            InteractionInstance two = FflhOrder(ask, a, d);
            FflhUntil(run, "the second order ends", delegate { return !d.InteractionQueue.HasInteraction(two); });
            FflhResult(left, two.StandardEntryCalled, "the kiss");
        }

        static void FflhResult(bool left, bool got, string what)
        {
            sFflhWhat = (left ? "the first Sim is still in line" : "the line is free") + ", the second Sim " + (got ? "gets " : "does not get ") + what;
            if (left == got) throw new FflhVoid(sFflhWhat);
            sFflhBug = left;
        }

        static Dictionary<ulong, AlarmHandle> FflhTimers() { return (Dictionary<ulong, AlarmHandle>)typeof(FacePaintingBooth).GetField("sAlarmDictionary", kFflhAll).GetValue(null); }

        static bool FflhHasPaint(SimDescription d)
        {
            SimOutfit o = d.GetOutfit(OutfitCategories.Everyday, 0);
            if (o == null) return false;
            foreach (CASPart p in o.Parts) if (p.BodyType == BodyTypes.CostumeMakeup) return true;
            return false;
        }

        // One of EA's own patterns that fits the Sim, looked up as the booth does it.
        static CASPart FflhPattern(Sim s)
        {
            string[] names = (string[])typeof(FacePaintingBooth).GetField("kFailPatternNames", kFflhAll).GetValue(null);
            ProductVersion[] packs = (ProductVersion[])typeof(FacePaintingBooth).GetField("kFailPatternVersion", kFflhAll).GetValue(null);
            string[] prefix = (string[])typeof(FacePaintingBooth.GetPainted).GetMethod("GetPrefixStrings", kFflhAll).Invoke(null, new object[] { s });
            for (int n = 0; n < names.Length; n++)
                foreach (string p in prefix)
                {
                    CASPart c = new CASPart(new ResourceKey(ResourceUtils.HashString64(p + names[n]), 55242443u, ResourceUtils.ProductVersionToGroupId(packs[n])));
                    if (c.Key != ResourceKey.kInvalidResourceKey && (c.Age & s.SimDescription.Age) == s.SimDescription.Age) return c;
                }
            throw new FflhVoid("no face paint fits the active Sim (Seasons missing?)");
        }

        static void FflhTimer(Sim s, float hours) { FflhTimers()[s.SimDescription.SimDescriptionId] = s.AddAlarm(hours, TimeUnit.Hours, s.SimDescription.RemoveFacePaint, "Remove Facepaint Alarm", AlarmType.AlwaysPersisted); }

        static void FflhFix(string name, object[] args)
        {
            foreach (Assembly x in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = x.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t == null ? null : t.GetMethod(name, kFflhAll);
                if (m != null) { m.Invoke(null, args); return; }
            }
            throw new FflhVoid("not in this ts3fixes: " + name);
        }

        // EA's paint and EA's timer with half an hour left; the fix notes it, EA's timer goes with the old Sim, the fix sets it again.
        static void FflhPaint(int run)
        {
            Sim a = sFflhSim;
            SimDescription d = a.SimDescription;
            CASPart part = FflhPattern(a);
            sFflhPainted = true;
            d.ApplyFacePaintToOutfits(part);
            if (!FflhHasPaint(d)) throw new FflhVoid("the paint did not go on");
            FflhTimer(a, kFflhPaintHours);
            FflhFix("FsqPaintNote", new object[] { a.Household });
            FacePaintingBooth.RemoveTimer(d);
            if (FflhTimers().ContainsKey(d.SimDescriptionId) || !FflhHasPaint(d)) throw new FflhVoid("the state after a trip was not reached");
            FflhFix("FsqPaintResume", null);
            DateAndTime from = SimClock.CurrentTime();
            FflhUntil(run, "the time of the paint is over", delegate { return !FflhHasPaint(d) || SimClock.ElapsedTime(TimeUnit.Minutes, from) >= kFflhPaintWait; });
            sFflhBug = FflhHasPaint(d);
            float took = SimClock.ElapsedTime(TimeUnit.Minutes, from);
            if (!sFflhBug && took < kFflhPaintHours * 60f - 2f) throw new FflhVoid("the paint was gone too early, after " + (int)took + " minutes");
            sFflhWhat = sFflhBug ? "the paint stays" : "the paint wears off by itself";
        }

        static void FflhUndo()
        {
            sFflhRunNo++;
            Sim a = sFflhSim;
            if (a != null && !a.HasBeenDestroyed)
            {
                a.InteractionQueue.CancelAllInteractions();
                if (!(a.Posture is Sim.StandingPosture)) a.SetObjectToReset();
                if (sFflhPainted)
                {
                    if (FflhHasPaint(a.SimDescription))
                    {
                        if (!FflhTimers().ContainsKey(a.SimDescription.SimDescriptionId)) FflhTimer(a, 1f);  // EA's washing asks for a timer
                        a.SimDescription.RemoveFacePaint();
                    }
                    else FacePaintingBooth.RemoveTimer(a.SimDescription);
                }
                if (sFflhFunds.Count > 0) FflhBackSim(a, 0);
                a.SetPosition(sFflhSpot);
            }
            for (int n = 0; n < sFflhOthers.Count; n++)
            {
                Sim s = sFflhOthers[n];
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                if (!(s.Posture is Sim.StandingPosture)) s.SetObjectToReset();
                s.BuffManager.RemoveElement(BuffNames.KissingBoothKiss);
                if (n + 1 < sFflhFunds.Count) FflhBackSim(s, n + 1);
                s.SetPosition(sFflhOtherPos[n]);
            }
            if (sFflhFood != null && !sFflhFood.HasBeenDestroyed) sFflhFood.Destroy();
            if (sFflhObj != null && !sFflhObj.HasBeenDestroyed) sFflhObj.Destroy();
            sFflhOthers.Clear(); sFflhOtherPos.Clear(); sFflhFunds.Clear(); sFflhPref.Clear(); sFflhLiking.Clear();
            sFflhSim = null; sFflhObj = null; sFflhFood = null; sFflhWhat = null; sFflhVoid = null; sFflhBase = null;
            sFflhSet = false; sFflhDone = false; sFflhBug = false; sFflhSame = false; sFflhPainted = false;
        }
    }
}

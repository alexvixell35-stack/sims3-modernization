using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Toys;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Forced repros of the docs/905 sibling leads (docs/950). Test set-up and read-outs only: every step drives EA's own
    // interactions (CreateInstance + InteractionQueue.Add, or EA's own StandardEntry / Cleanup on an instance) and reads
    // their state; nothing here is a fix. Sims by first name in the active household (the repro makes them).
    //   "cleanup"    every cleanup lead: an instance of the EA interaction on the active Sim and its target, put in the state
    //                its Run is in at the cut (StandardEntry as Run calls it, the Run walk style for AcceptOfferToTurnReal),
    //                then EA's own Cleanup as InteractionQueue.OnReset calls it; reads use list and walk style after it
    //   "reset"      resets the active Sim (EA's SetObjectToReset), "after" reads the cleanup pairs again, "undo" clears what is left
    //   "sleep:<first>" / "sleepcut" / "sleepafter": the real Sleep on a sleeping bag, the Sim reset while asleep, the bag after
    //   "hop:<a>,<b>" / "hopcut" / "hopstate": Join on a hopscotch court for two Sims, the Sim taking its turn reset, the queue
    //   "slide:<a>,<b>" / "slidecut" / "slidestate": the same for a slippy slide (WaitToSlide)
    //   "leaves:<a>,<b>" / "leafstate": <b> set beside <a>, three single leaf tiles near them, EA's picker + Rake pushed for each
    //   "absorb:<plant>,<blocker>" / "absorbstate": three puddles, the first under <blocker>, EA's AbsorbPuddle ordered on it
    public static partial class Fixes
    {
        const int kSfReproErrors = 5650;
        static readonly List<KeyValuePair<InteractionInstance, string>> sSfPairs = new List<KeyValuePair<InteractionInstance, string>>();
        static Sim sSfSleeper, sSfHopCut, sSfSlideCut, sSfPlant;
        static int sSfPuddles0;
        static string sSfLast = "";

        static Type SfNested(Type outer, string name) { return outer == null ? null : outer.GetNestedType(name, BindingFlags.Public | BindingFlags.NonPublic); }

        static InteractionDefinition SfSingleton(Type t)
        {
            FieldInfo f = t == null ? null : t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return f == null ? null : f.GetValue(null) as InteractionDefinition;
        }

        static Sim SfSim(string first)
        {
            Household hh = Household.ActiveHousehold;
            if (hh == null) return null;
            foreach (Sim s in hh.AllActors)
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.FirstName == first) return s;
            return null;
        }

        static Sim SfOtherSim(Sim not)
        {
            Household hh = Household.ActiveHousehold;
            if (hh == null) return null;
            foreach (Sim s in hh.AllActors) if (s != null && s != not && !s.HasBeenDestroyed) return s;
            return null;
        }

        static T SfNear<T>(Sim s) where T : GameObject
        {
            T best = null; float bd = float.MaxValue;
            foreach (T o in Sims3.Gameplay.Queries.GetObjects<T>())
            {
                if (o == null || o.HasBeenDestroyed || o.InInventory) continue;
                float d = (o.Position - s.Position).LengthSqr();
                if (d < bd) { bd = d; best = o; }
            }
            return best;
        }

        static InteractionPriority SfPri(bool autonomous) { return new InteractionPriority(autonomous ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected); }

        static bool SfPush(Sim s, InteractionDefinition def, IGameObject target, bool autonomous)
        {
            if (s == null || def == null || target == null) return false;
            InteractionInstance ii = def.CreateInstance(target, s, SfPri(autonomous), autonomous, true);
            return ii != null && s.InteractionQueue.Add(ii);
        }

        static string SfCur(Sim s)
        {
            if (SimGone(s)) return "gone";
            InteractionInstance c = s.InteractionQueue == null ? null : s.InteractionQueue.GetCurrentInteraction();
            return c == null ? "idle" : c.GetType().Name;
        }

        static bool SfRunRequested(Sim s)
        {
            SimRoutingComponent rc = s == null ? null : s.SimRoutingComponent;
            return rc != null && rc.IsWalkStyleRequested(Sim.WalkStyle.Run);
        }

        // ---- cleanup leads: EA's own state at the cut, then EA's own Cleanup ----
        static string SfCleanupAll()
        {
            Sim a = PlumbBob.SelectedActor;
            if (a == null) return "no selected Sim";
            sSfPairs.Clear();
            StringBuilder sb = new StringBuilder("cleanup (actor " + a.FullName + "):");
            Type radio = typeof(MobileRadioStation), glow = typeof(BuffNotSoHealthyGlow), imag = typeof(OccultImaginaryFriend);
            SfOne(sb, a, SfNested(radio, "ReportEvents"), SfNear<MobileRadioStation>(a), 1);
            SfOne(sb, a, SfNested(radio, "ConductInterview"), SfNear<MobileRadioStation>(a), 0);
            SfOne(sb, a, typeof(PlayCatchObject.PlayCatchPlayer2), SfNear<PlayCatchObject>(a), 1);
            SfOne(sb, a, typeof(SleepingBag.Sleep), SfNear<SleepingBag>(a), 1);
            SfOne(sb, a, typeof(Hamper.DropClothes), SfNear<Hamper>(a), 1);
            SfOne(sb, a, SfNested(glow, "Faint"), a, 1);
            SfOne(sb, a, SfNested(imag, "AcceptOfferToTurnReal"), SfOtherSim(a), 2);
            return sb.ToString();
        }

        // entry: 0 StandardEntry(false), 1 StandardEntry(), 2 RequestWalkStyle(Run) (AcceptOfferToTurnReal's DoRoute)
        static void SfOne(StringBuilder sb, Sim a, Type t, IGameObject target, int entry)
        {
            string name = t == null ? "?" : t.DeclaringType.Name + "+" + t.Name;
            try
            {
                InteractionDefinition def = SfSingleton(t);
                if (def == null || target == null) { sb.Append(" | " + name + ": " + (def == null ? "no Singleton" : "no target in the world")); return; }
                InteractionInstance ii = def.CreateInstance(target, a, SfPri(false), false, true);
                if (ii == null) { sb.Append(" | " + name + ": no instance"); return; }
                if (entry == 2) ii.RequestWalkStyle(Sim.WalkStyle.Run); else ii.StandardEntry(entry == 1);
                bool onBefore = ii.Target != null && ii.Target.IsActorUsingMe(a), runBefore = SfRunRequested(a);
                ii.Cleanup();
                bool on = ii.Target != null && ii.Target.IsActorUsingMe(a), run = entry == 2 && SfRunRequested(a);
                sSfPairs.Add(new KeyValuePair<InteractionInstance, string>(ii, name));
                sb.Append(" | " + name + ": at the cut " + (entry == 2 ? "run walk style " + (runBefore ? "requested" : "NOT requested") : "on use list " + onBefore)
                    + "; after EA's Cleanup " + (entry == 2 ? (run ? "run walk style STILL REQUESTED" : "walk style released") : (on ? "STILL ON the use list" : "off the use list")));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PatchCounters()[kSfReproErrors]++; sb.Append(" | " + name + ": " + e.GetType().Name + " " + e.Message); }
        }

        static string SfAfter(bool undo)
        {
            StringBuilder sb = new StringBuilder(undo ? "undo:" : "after the reset:");
            foreach (KeyValuePair<InteractionInstance, string> p in sSfPairs)
            {
                InteractionInstance ii = p.Key;
                Sim a = ii.InstanceActor;
                bool walk = p.Value.EndsWith("AcceptOfferToTurnReal");
                bool on = !walk && ii.Target != null && ii.Target.IsActorUsingMe(a), run = walk && SfRunRequested(a);
                sb.Append(" | " + p.Value + ": " + (walk ? (run ? "run walk style STILL REQUESTED" : "walk style released") : (on ? "STILL ON the use list" : "off the use list")));
                if (!undo) continue;
                if (on) ii.Target.RemoveFromUseList(a);
                if (run) ii.UnrequestWalkStyle(Sim.WalkStyle.Run);
            }
            if (undo) sSfPairs.Clear();
            return sb.ToString();
        }

        // ---- the real Sleep on a sleeping bag, cut by a reset ----
        static string SfSleep(string first)
        {
            Sim s = SfSim(first);
            SleepingBag bag = s == null ? null : SfNear<SleepingBag>(s);
            if (bag == null) return "sleep: no Sim " + first + " or no sleeping bag";
            sSfSleeper = s;
            return "sleep: " + s.FullName + " ordered to sleep in the bag: " + SfPush(s, SleepingBag.Sleep.Singleton, bag, false);
        }

        static string SfSleepCut()
        {
            Sim s = sSfSleeper;
            if (SimGone(s)) return "sleepcut: no sleeper";
            InteractionInstance c = s.InteractionQueue.GetCurrentInteraction();
            bool asleep = c is SleepingBag.Sleep && c.StandardEntryCalled;
            SleepingBag bag = SfNear<SleepingBag>(s);
            string st = "sleepcut: " + s.FullName + " runs " + SfCur(s) + (asleep ? " (after StandardEntry)" : "") + ", on the bag's use list " + (bag != null && bag.IsActorUsingMe(s));
            if (!asleep) return st + ": not asleep yet, no reset";
            s.SetObjectToReset();
            return st + ": reset";
        }

        static string SfSleepAfter()
        {
            Sim s = sSfSleeper;
            if (SimGone(s)) return "sleepafter: no sleeper";
            SleepingBag bag = SfNear<SleepingBag>(s);
            if (bag == null) return "sleepafter: no bag";
            InteractionInstance probe = SleepingBag.Sleep.Singleton.CreateInstance(bag, s, SfPri(true), true, true);
            bool can = probe != null && probe.Test();
            return "sleepafter: " + s.FullName + " runs " + SfCur(s) + "; bag in use " + bag.InUse + ", " + s.FirstName + " STILL ON its use list: " + bag.IsActorUsingMe(s)
                + ", use count " + bag.UseCount + "; autonomous Sleep test for " + s.FirstName + ": " + (can ? "passes" : "FAILS");
        }

        // ---- the real ReportEvents on the mobile radio station, cut by a reset ----
        static Sim sSfReporter;
        static readonly Type sSfReportType = SfNested(typeof(MobileRadioStation), "ReportEvents");

        static string SfReport(string first)
        {
            Sim s = SfSim(first);
            MobileRadioStation st = s == null ? null : SfNear<MobileRadioStation>(s);
            if (st == null) return "report: no Sim " + first + " or no radio station";
            sSfReporter = s;
            return "report: " + s.FullName + " ordered to report events: " + SfPush(s, SfSingleton(sSfReportType), st, false);
        }

        static string SfReportCut()
        {
            Sim s = sSfReporter;
            if (SimGone(s)) return "reportcut: no reporter";
            InteractionInstance c = s.InteractionQueue.GetCurrentInteraction();
            bool live = c != null && c.GetType() == sSfReportType && c.StandardEntryCalled;
            MobileRadioStation st = SfNear<MobileRadioStation>(s);
            string r = "reportcut: " + s.FullName + " runs " + SfCur(s) + (live ? " (after StandardEntry)" : "") + ", on the station's use list " + (st != null && st.IsActorUsingMe(s));
            if (!live) return r + ": not reporting yet, no reset";
            s.SetObjectToReset();
            return r + ": reset";
        }

        static string SfReportAfter(bool undo)
        {
            Sim s = sSfReporter;
            MobileRadioStation st = SimGone(s) ? null : SfNear<MobileRadioStation>(s);
            if (st == null) return "reportafter: no reporter or station";
            bool on = st.IsActorUsingMe(s);
            InteractionInstance probe = SfSingleton(sSfReportType).CreateInstance(st, s, SfPri(false), false, true);
            string r = "reportafter: " + s.FullName + " runs " + SfCur(s) + "; station in use " + st.InUse + ", " + s.FirstName + (on ? " STILL ON" : " off") + " its use list, use count " + st.UseCount
                + "; another Report order would " + (st.InUse && !on ? "find it in use" : "start");
            if (undo && on) st.RemoveFromUseList(s);
            return r + (probe == null ? "" : "");
        }

        // ---- hopscotch and slippy slide queues ----
        static readonly FieldInfo sSfHopQueue = typeof(HopscotchCourt).GetField("mPlayerQueue", kInstAll);
        static readonly FieldInfo sSfSlideQueue = typeof(SlippySlide).GetField("mSliderQueue", kInstAll);

        static string SfTwo(string what, string arg, Type outer, string join)
        {
            string[] n = arg.Split(',');
            if (n.Length < 2) return what + ": need two first names";
            Sim a = SfSim(n[0].Trim()), b = SfSim(n[1].Trim());
            if (a == null || b == null) return what + ": Sim not found";
            GameObject obj = outer == typeof(HopscotchCourt) ? (GameObject)SfNear<HopscotchCourt>(a) : SfNear<SlippySlide>(a);
            if (obj == null) return what + ": no " + outer.Name + " in the world";
            InteractionDefinition def = SfSingleton(SfNested(outer, join));
            return what + ": " + join + " for " + a.FullName + " " + SfPush(a, def, obj, true) + ", " + b.FullName + " " + SfPush(b, def, obj, true);
        }

        static string SfQueue(string what, GameObject obj, FieldInfo f)
        {
            if (obj == null || f == null) return what + ": no object";
            Queue<Sim> q = f.GetValue(obj) as Queue<Sim>;
            StringBuilder sb = new StringBuilder(what + ": queue " + (q == null ? "null" : q.Count.ToString()) + " [");
            if (q != null) foreach (Sim s in q) sb.Append((SimGone(s) ? "GONE" : s.FirstName + " runs " + SfCur(s) + (obj.ReferenceList.Contains(s) ? "" : " NOT-ON-REFLIST")) + "; ");
            sb.Append("]");
            return sb.ToString();
        }

        static string SfCut(string what, Type turn, GameObject obj, ref Sim cut)
        {
            if (obj == null) return what + ": no object";
            foreach (Sim s in obj.ReferenceList.ToArray())
            {
                InteractionInstance c = SimGone(s) ? null : s.InteractionQueue.GetCurrentInteraction();
                if (c == null || c.GetType() != turn || !c.StandardEntryCalled) continue;
                cut = s;
                s.SetObjectToReset();
                return what + ": " + s.FullName + " reset during " + turn.Name;
            }
            return what + ": nobody in " + (turn == null ? "?" : turn.Name) + " after StandardEntry yet";
        }

        // ---- leaves: three single leaf tiles, two rakers pushed at once ----
        static string SfLeaves(string arg)
        {
            string[] n = arg.Split(',');
            Sim a = n.Length > 1 ? SfSim(n[0].Trim()) : null, b = n.Length > 1 ? SfSim(n[1].Trim()) : null;
            if (a == null || b == null) return "leaves: Sim not found";
            Vector3 fwd = a.ForwardVector; fwd.y = 0f; fwd.Normalize();
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            int made = 0;
            ulong home = a.LotCurrent == null ? 0 : a.LotCurrent.LotId;
            b.SetPosition(a.Position + right * 0.6f);  // test set-up: the two rakers side by side, so EA's picker gives both the same tile
            for (int i = 0; i < 6 && made < 3; i++)
            {
                Vector3 p = a.Position + fwd * (i < 3 ? 3f : -3f) + right * (4f * (i % 3 - 1));
                LotLocation l = LotLocation.Invalid;
                ulong lot = World.GetLotLocationAtFloor(p, ref l);
                if (lot == 0 || lot != home || World.HasLeaves(lot, l)) continue;
                World.SetLeaves(lot, l, true);
                if (World.HasLeaves(lot, l)) made++;
            }
            return "leaves: " + made + " leaf tiles made; " + SfRake(a) + "; " + SfRake(b);
        }

        // What AutonomousRake.Run does for the Sim: EA's GetClosestLeafPuddle from its tile, then Rake (autonomous) on that tile.
        static string SfRake(Sim s)
        {
            LotLocation at = LotLocation.Invalid;
            ulong lot = World.GetLotLocationAtFloor(s.Position, ref at);
            LotLocation pick = LeafPile.Rake.GetClosestLeafPuddle(lot, at);
            if (pick == LotLocation.Invalid) return s.FirstName + ": no tile picked";
            LeafPile.Rake rake = LeafPile.Rake.Singleton.CreateInstance(Terrain.Singleton, s, SfPri(true), true, true) as LeafPile.Rake;
            if (rake == null) return s.FirstName + ": no Rake";
            rake.Hit = new GameObjectHit(GameObjectHitType.Terrain);
            World.GetWorldPosition(lot, pick, ref rake.Hit.mPoint);
            bool q = s.InteractionQueue.Add(rake);
            string why = "";
            if (!q)
            {
                LotLocation hl = LotLocation.Invalid;
                ulong hlot = World.GetLotLocationAtFloor(rake.Hit.mPoint, ref hl);
                Lot at2 = LotManager.GetLotAtPoint(rake.Hit.mPoint);
                why = " (leaves at the hit " + World.HasLeaves(hlot, hl) + ", world lot " + (at2 != null && at2.IsWorldLot) + ", routable " + s.CreateRoute().IsPointRoutable(rake.Hit.mPoint)
                    + ", pool " + World.HasPool(hlot, hl) + ", hit type " + rake.Hit.mType + ")";
            }
            return s.FirstName + " picks tile " + pick.mX + "," + pick.mZ + ", Rake queued " + q + why;
        }

        static string SfLeafState()
        {
            Sim a = PlumbBob.SelectedActor;
            int tiles = 0;
            if (a != null && a.LotCurrent != null) { LotLocation[] t = World.GetLeavesTiles(a.LotCurrent.LotId, LotLocation.Invalid); tiles = t == null ? 0 : t.Length; }
            return "leafstate: leaf tiles left on the lot " + tiles;
        }

        // ---- absorb: three puddles, the first under a standing Sim; the plant Sim ordered to absorb that one ----
        static string SfAbsorb(string arg)
        {
            string[] n = arg.Split(',');
            Sim p = n.Length > 1 ? SfSim(n[0].Trim()) : null, b = n.Length > 1 ? SfSim(n[1].Trim()) : null;
            if (p == null || b == null) return "absorb: Sim not found";
            if (!p.SimDescription.IsPlantSim) return "absorb: " + p.FullName + " is not a plant Sim";
            Vector3 fwd = b.ForwardVector; fwd.y = 0f; fwd.Normalize();
            Vector3[] at = { b.Position, b.Position + fwd * 2.5f, b.Position - fwd * 2.5f };
            int made = 0;
            foreach (Vector3 v in at) { LotLocation l = PuddleManager.AddPuddle(v); if (l != LotLocation.Invalid) made++; }
            sSfPlant = p;
            sSfPuddles0 = SfPuddles(b.Position);
            Type t = SfNested(typeof(Terrain), "AbsorbPuddle");
            InteractionDefinition def = SfSingleton(t);
            if (def == null) return "absorb: no AbsorbPuddle";
            InteractionGameObjectHit<Sim, Terrain> ii = def.CreateInstance(Terrain.Singleton, p, SfPri(false), false, true) as InteractionGameObjectHit<Sim, Terrain>;
            if (ii == null) return "absorb: no instance";
            ii.Hit = new GameObjectHit(GameObjectHitType.Terrain);
            ii.Hit.mPoint = b.Position;
            bool pushed = p.InteractionQueue.Add(ii);
            return "absorb: " + made + " puddles made (" + sSfPuddles0 + " on the lot), the first under " + b.FullName + "; AbsorbPuddle on it ordered for " + p.FullName + ": " + pushed;
        }

        static int SfPuddles(Vector3 at)
        {
            LotLocation l = LotLocation.Invalid;
            ulong lot = World.GetLotLocationAtFloor(at, ref l);
            LotLocation[] t = lot == 0 ? null : World.GetPuddles(lot, LotLocation.Invalid);
            return t == null ? 0 : t.Length;
        }

        static string SfAbsorbState()
        {
            Sim p = sSfPlant;
            if (SimGone(p)) return "absorbstate: no plant Sim";
            return "absorbstate: " + p.FullName + " runs " + SfCur(p) + "; puddles at the start " + sSfPuddles0 + ", left " + SfPuddles(p.Position);
        }

        public static object SibFixCheck(string what)
        {
            try
            {
                string op = what ?? "", arg = "";
                int k = op.IndexOf(':');
                if (k >= 0) { arg = op.Substring(k + 1); op = op.Substring(0, k); }
                string r;
                switch (op)
                {
                    case "cleanup": r = SfCleanupAll(); break;
                    case "reset": { Sim a = PlumbBob.SelectedActor; if (a != null) a.SetObjectToReset(); r = "reset " + (a == null ? "none" : a.FullName); break; }
                    case "after": r = SfAfter(false); break;
                    case "undo": r = SfAfter(true); break;
                    case "sleep": r = SfSleep(arg); break;
                    case "report": r = SfReport(arg); break;
                    case "reportcut": r = SfReportCut(); break;
                    case "reportafter": r = SfReportAfter(false); break;
                    case "reportundo": r = SfReportAfter(true); break;
                    case "sleepcut": r = SfSleepCut(); break;
                    case "sleepafter": r = SfSleepAfter(); break;
                    case "hop": r = SfTwo("hop", arg, typeof(HopscotchCourt), "Join"); break;
                    case "hopcut": { Sim a = PlumbBob.SelectedActor; r = SfCut("hopcut", SfNested(typeof(HopscotchCourt), "TakeTurn"), a == null ? null : SfNear<HopscotchCourt>(a), ref sSfHopCut); break; }
                    case "hopstate": { Sim a = PlumbBob.SelectedActor; r = SfQueue("hopstate", a == null ? null : SfNear<HopscotchCourt>(a), sSfHopQueue); break; }
                    case "slide": r = SfTwo("slide", arg, typeof(SlippySlide), "WaitToSlide"); break;
                    case "slidecut": { Sim a = PlumbBob.SelectedActor; r = SfCut("slidecut", SfNested(typeof(SlippySlide), "Slide"), a == null ? null : SfNear<SlippySlide>(a), ref sSfSlideCut); break; }
                    case "slidestate": { Sim a = PlumbBob.SelectedActor; r = SfQueue("slidestate", a == null ? null : SfNear<SlippySlide>(a), sSfSlideQueue); break; }
                    case "leaves": r = SfLeaves(arg); break;
                    case "leafstate": r = SfLeafState(); break;
                    case "absorb": r = SfAbsorb(arg); break;
                    case "absorbstate": r = SfAbsorbState(); break;
                    case "result": r = SfResult(); break;
                    case "stop": { r = "stop:"; foreach (string n in arg.Split(',')) { Sim s = SfSim(n.Trim()); if (s == null) continue; s.InteractionQueue.CancelAllInteractions(); r += " " + s.FirstName; } break; }
                    default: r = "sibfix: ops cleanup reset after undo report reportcut reportafter reportundo sleep sleepcut sleepafter hop hopcut hopstate slide slidecut slidestate leaves leafstate absorb absorbstate result"; break;
                }
                sSfLast = r;
                return r;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PatchCounters()[kSfReproErrors]++; return "sibfix check: " + e.GetType().Name + ": " + e.Message; }
        }
    }
}

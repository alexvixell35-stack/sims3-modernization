using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.SACS;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Drinking and seats (docs/10300). carryseat: a Sim with a glass looks for a seat with a view, as a Sim with empty hands does.
    // drinksit: after the first taste of a drink taken standing up a Sim sits down with it when a seat is near. tvsip: a Sim who
    // watches TV or the Store's movie screen drinks while watching. glassrows (docs/10301): the glasses of the Into the Future bar and
    // of the juice keg get the posture rows of EA's other glasses, so a Sim keeps his seat for them or looks for one.
    // Seats are found by EA's own search (Posture.FindTransitionInteraction) with the values of the game's tuning; the walk and the
    // sitting down are EA's Sit. One search per order to watch or per drink taken, none per tick.
    public static partial class Fixes
    {
        const int kDskCarry = 90000, kDskDrink = 90003, kDskSip = 90006, kDskRows = 90020;
        const BindingFlags kDskAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        delegate InteractionInstance DskFindFn(InteractionInstance interaction, CommodityKind requiredCheck);
        static DskFindFn sDskFind;

        // The search under way: whose, for which target, and which seats count (0 all, 1 the stools of a bar, 2 with a view of sDskTv).
        static Sim sDskSim;
        static IGameObject sDskFor;
        static int sDskKind;
        static TV sDskTv;

        sealed class DskTry { public ulong Id; public IGameObject Seat; }
        static readonly Dictionary<ulong, DskTry> sDskTried = new Dictionary<ulong, DskTry>();  // Sim -> the seat he was last sent to for an order
        static readonly Dictionary<ulong, InteractionInstance> sDskDue = new Dictionary<ulong, InteractionInstance>();  // Sim -> the watch in which a sip is due

        static void ApplyDrinkSeats()
        {
            bool carry = ShortcutOn("carryseat"), drink = ShortcutOn("drinksit");
            if (carry || drink)
            {
                MethodInfo find = typeof(Posture).GetMethod("FindTransitionInteraction", kDskAll, null, new Type[] { typeof(InteractionInstance), typeof(CommodityKind) }, null);
                if (find == null) { AppliedLog().Add("carryseat, drinksit: not found: Posture.FindTransitionInteraction"); carry = drink = false; }
                else sDskFind = (DskFindFn)Delegate.CreateDelegate(typeof(DskFindFn), find);
            }
            if (carry || drink)  // for carryseat and drinksit
                Patch(typeof(Glass.CarryingGlassPosture), "GetAutonomyScoreMultiplierForInteraction", new Type[] { typeof(Sim), typeof(IGameObject), typeof(PosturePreconditionOptionsData) }, typeof(DskScoreHook), "ScoreHook", "ScoreOrig");
            if (carry)  // for carryseat
                Patch(typeof(Posture), "GetTransition", new Type[] { typeof(InteractionInstance) }, typeof(DskPostureHook), "TransitionHook", "TransitionOrig");
            if (drink)  // for drinksit
                Patch(typeof(Glass.DrinkAndReact), "Run", Type.EmptyTypes, typeof(DskTasteHook), "RunHook", "RunOrig");
            if (ShortcutOn("tvsip"))  // for tvsip
            {
                Patch(typeof(Glass), "OnDrink", Type.EmptyTypes, typeof(DskGlassHook), "OnDrinkHook", "OnDrinkOrig");
                Patch(typeof(TV.WatchTV), "WatchTVDelegate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(DskWatchHook), "LoopHook", "LoopOrig");
                Patch(typeof(MovieScreen.WatchMovie), "WatchTVDelegate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(DskMovieHook), "LoopHook", "LoopOrig");
            }
            if (ShortcutOn("glassrows"))  // for glassrows
            {
                Patch(typeof(FutureBar.FutureBarGlass), "PushDrinkAsContinuation", new Type[] { typeof(Sim) }, typeof(DskFutureGlassHook), "PushHook", "PushOrig");
                Patch(typeof(JuiceKeg.Glass), "PushDrinkAsContinuation", new Type[] { typeof(Sim) }, typeof(DskKegGlassHook), "PushHook", "PushOrig");
            }
        }

        // ---- the search

        // How the score of a place counts while a Sim with a glass looks for a seat (1 = EA's score as it is, 0 = not for him). EA's own
        // factor for a full glass is 1 / float.Epsilon, infinity: every seat would score the same.
        static float DskSeatFactor(IGameObject target, PosturePreconditionOptionsData options)
        {
            if (target == sDskFor) return 1f;  // staying on his feet
            bool carrying = false;
            if (options != null) foreach (PosturePreconditionSetData o in options.Options) if (o.Commodity == CommodityKind.CarryingObject) { carrying = true; break; }
            if (!carrying) return 0f;  // he would have to put the glass away first
            if (sDskKind < 0) return 1f;
            GameObject seat = target as GameObject;
            float far = Bar.MakeDrink.kMaxDistanceToMoveAwayWhenFinished;  // EA: how far a Sim goes with his drink
            if (seat == null || seat.RoomId != sDskSim.RoomId || seat.Level != sDskSim.Level || seat.GetDistanceToObjectSquared(sDskSim) > far * far) return 0f;
            if (sDskKind == 1) return DskAtBar(seat as ChairBarStool) ? 1f : 0f;
            if (sDskKind == 2) return GameObject.MutuallyFacing(seat, sDskTv) > 0f ? 1f : 0f;
            return 1f;
        }

        // EA's search for the best way to these postures: a Sit, or null when standing is better or no seat is free.
        static InteractionInstance DskFind(Sim s, InteractionInstance ia, PreconditionOptions rows, int kind, TV tv)
        {
            PreconditionOptions own = ia.PosturePreconditions;
            sDskSim = s; sDskFor = ia.Target; sDskKind = kind; sDskTv = tv;
            try
            {
                ia.PosturePreconditions = rows;
                InteractionInstance r = sDskFind(ia, CommodityKind.None);
                return r != null && s.Posture.Satisfies(r.PosturePreconditions, r.Target, CommodityKind.None) ? r : null;
            }
            finally
            {
                ia.PosturePreconditions = own;
                sDskSim = null; sDskFor = null; sDskTv = null;
                s.Autonomy.InteractionScorer.InteractionModifier = null;
                s.Autonomy.OverrideInteractionParameters = null;
            }
        }

        static bool DskStandsWithGlass(Sim s, Posture p)
        {
            return s != null && p is Glass.CarryingGlassPosture && s.Posture == p && p.PreviousPosture is Sim.StandingPosture;
        }

        // ---- carryseat

        // The Sitting and Standing rows of an order that EA wants done from a seat with a view (WatchTV, WatchTVAutonomously, the movie
        // screen), when sitting is worth more than standing. Null for all other orders.
        static PreconditionOptions DskViewRows(PreconditionOptions all)
        {
            if (all == null) return null;
            PreconditionSet sit = null, stand = null;
            foreach (PreconditionSet r in all.Sets)
            {
                if (r.Commodity == CommodityKind.Sitting && r.ContainsCheck(CommodityKind.MutualFacing)) sit = r;
                else if (r.Commodity == CommodityKind.Standing) stand = r;
            }
            if (sit == null || !DskSitFirst(sit.Value, stand != null ? stand.Value : 0f)) return null;
            PosturePreconditionOptionsData d = new PosturePreconditionOptionsData();
            DskAddRow(d, sit);
            if (stand != null) DskAddRow(d, stand);
            return new PreconditionOptions(d);
        }

        static void DskAddRow(PosturePreconditionOptionsData d, PreconditionSet r)
        {
            PosturePreconditionSetData x = new PosturePreconditionSetData(r.Commodity, r.Value);
            foreach (CommodityKind k in r.Conditions) if (k != r.Commodity) x.AddCheck(k);
            d.AddOption(x);
        }

        internal static bool DskSitFirst(float sit, float stand) { return sit > stand; }

        // The way to a seat for this order, or null: EA's answer stands (he watches on his feet).
        static InteractionInstance DskViewSeat(Posture p, InteractionInstance ia)
        {
            Sim s = ia.InstanceActor as Sim;
            if (!DskStandsWithGlass(s, p) || ia.Target == null || s.Autonomy == null) return null;
            PreconditionOptions rows = DskViewRows(ia.PosturePreconditions);
            if (rows == null) return null;
            if (!ShortcutOn("carryseat")) { PatchCounters()[kDskCarry]++; return null; }
            ulong id = s.ObjectId.Value;
            InteractionInstance r = DskFind(s, ia, rows, -1, null);
            DskTry t;
            if (r == null || (sDskTried.TryGetValue(id, out t) && t.Id == ia.Id && t.Seat == r.Target))
            {
                sDskTried.Remove(id);  // nothing free with a view, or he did not get to this one: he stands, as EA has it
                return null;
            }
            t = new DskTry();
            t.Id = ia.Id; t.Seat = r.Target;
            if (sDskTried.Count > 200) sDskTried.Clear();
            sDskTried[id] = t;
            PatchCounters()[kDskCarry + 1]++;
            return r;
        }

        public class DskPostureHook
        {
            public InteractionInstance TransitionHook(InteractionInstance interaction)
            {
                InteractionInstance seat = null;
                Posture p = (Posture)(object)this;
                if (p is Glass.CarryingGlassPosture && interaction != null)
                {
                    try { seat = DskViewSeat(p, interaction); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kDskCarry + 2]++; }
                }
                return seat ?? TransitionOrig(interaction);
            }
            public InteractionInstance TransitionOrig(InteractionInstance interaction) { return null; }
        }

        public class DskScoreHook
        {
            public float ScoreHook(Sim actor, IGameObject target, PosturePreconditionOptionsData options)
            {
                if (sDskSim != null && actor == sDskSim) return DskSeatFactor(target, options);
                return ScoreOrig(actor, target, options);
            }
            public float ScoreOrig(Sim actor, IGameObject target, PosturePreconditionOptionsData options) { return 0f; }
        }

        // ---- drinksit

        // EA's rows for a juice from the base game's bar (sitting 1, standing 0.3): a Sim looks for a seat to drink that.
        static PosturePreconditionOptionsData DskJuiceRows()
        {
            InteractionTuning t = AutonomyTuning.GetTuning("Sims3.Gameplay.Objects.CookingObjects.EatHeldFood+Definition", "Sims3.Gameplay.Objects.Counters.Bar+Glass");
            return t != null ? t.PosturePreconditions : null;
        }

        // Has this Sim time for a seat? Not with something else to do (also an order of the player), not on duty, not in distress, not
        // where people stand together (a party).
        static bool DskFree(Sim s)
        {
            return s.IsHuman && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !DskMoreToDo(s) && !s.HasExitReason(ExitReason.Default)
                && s.Service == null && s.SimDescription.AssignedRole == null && !s.SimDescription.IsBonehilda && s.Autonomy != null && !s.Motives.InMotiveDistress
                && !s.LotCurrent.IsFireOnLot() && !Party.IsInvolvedInAnyTypeOfParty(s, true);
        }

        // Anything in the queue after the running one, but for his next sip.
        static bool DskMoreToDo(Sim s)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (n++ > 0 && !(i is Glass.IDrinkingInteraction)) return true;
            return false;
        }

        static TV DskRunningTv(Sim s)
        {
            foreach (TV tv in Sims3.Gameplay.Queries.GetObjects<TV>(s.LotCurrent, s.RoomId)) if (tv != null && tv.TurnedOn && tv.InWorld) return tv;
            return null;
        }

        // A stool at a bar, or at a counter that is part of a professional bar.
        static bool DskAtBar(ChairBarStool c)
        {
            if (c == null || c.Parent == null) return false;
            if (c.Parent is IBar) return true;
            if (c.Parent is CounterIsland)
                foreach (BarProfessional b in Sims3.Gameplay.Queries.GetObjects<BarProfessional>(c.LotCurrent, c.RoomId)) if (b.IsParentedExtended(c)) return true;
            return false;
        }

        static bool DskStoolHere(Sim s)
        {
            foreach (ChairBarStool c in Sims3.Gameplay.Queries.GetObjects<ChairBarStool>(s.LotCurrent, s.RoomId)) if (c != null && !c.InUse && DskAtBar(c)) return true;
            return false;
        }

        // In a bar the stools come first, elsewhere the seats before a running TV; then any seat, as EA scores them.
        static void DskSitWithDrink(Glass.DrinkAndReact taste)
        {
            Sim s = taste.Actor;
            Glass g = taste.Target;
            if (s == null || g == null || g.HasBeenDestroyed || g.IsEmpty() || !DskStandsWithGlass(s, s.Posture) || !DskFree(s)) return;
            if (!ShortcutOn("drinksit")) { PatchCounters()[kDskDrink]++; return; }
            PosturePreconditionOptionsData d = DskJuiceRows();
            if (d == null) return;
            PreconditionOptions rows = new PreconditionOptions(d);
            // asked as an autonomous choice: any order of the player goes first
            InteractionInstance ask = Glass.DrinkAndReact.Singleton.CreateInstance(g, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            TV tv = null;
            int kind = s.LotCurrent.IsCommunityLot && DskStoolHere(s) ? 1 : (tv = DskRunningTv(s)) != null ? 2 : 0;
            InteractionInstance sit = DskFind(s, ask, rows, kind, tv);
            if (sit == null && kind != 0) sit = DskFind(s, ask, rows, 0, null);
            if (sit != null && s.InteractionQueue.AddNext(sit)) PatchCounters()[kDskDrink + 1]++;
        }

        public class DskTasteHook
        {
            public bool RunHook()
            {
                bool done = RunOrig();
                if (done)
                {
                    try { DskSitWithDrink((Glass.DrinkAndReact)(object)this); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kDskDrink + 2]++; }
                }
                return done;
            }
            public bool RunOrig() { return false; }
        }

        // ---- tvsip

        // The watch (TV or movie screen) this Sim is in the middle of, or null.
        static InteractionInstance DskWatching(Sim s)
        {
            if (s == null || s.InteractionQueue == null || s.HasExitReason(ExitReason.Default)) return null;
            InteractionInstance w = s.InteractionQueue.RunningInteraction;
            return (w is TV.WatchTV || w is MovieScreen.WatchMovie) && w.StandardEntryCalled && w.mCurrentStateMachine != null && !s.Posture.Satisfies(CommodityKind.Relaxing, null) ? w : null;
        }

        // One sip as EA does it for Sims who watch darts, an arcade machine, the half pipe or the fire walk: the drink runs inside the loop.
        // EA's drink starts with the idle of the seat, so the watching pose is asked for again afterwards.
        static void DskSipNow(InteractionInstance watch, Sim s, Glass g)
        {
            InteractionInstance sip = Glass.Drink.Singleton.CreateInstance(g, s, watch.GetPriority(), true, false);
            sip.Hidden = true;
            if (!sip.RunInteraction()) return;
            PatchCounters()[kDskSip + 1]++;
            if (s.HasExitReason(ExitReason.Default) || watch.mCurrentStateMachine == null) return;
            SittingPosture seat = s.Posture as SittingPosture;
            if (seat != null && seat.Part.Target != null && seat.Part.Target.SitStyle == SitStyle.Living) Seat.EnsureLivingChairPosture(s);
            watch.mCurrentStateMachine.RequestState(true, "x", seat != null ? "Loop_WatchTV_Sitting" : "Loop_WatchTV_Standing", DriverRequestFlags.kNoRedundancyProtection);
        }

        public class DskGlassHook
        {
            // EA's alarm of the glass: the next sip. It queues a drink of the player's rank, which ends a watch he chose himself; after a watch
            // the player ordered it waits until the end.
            public void OnDrinkHook()
            {
                Sim s = null;
                try
                {
                    Glass g = (Glass)(object)this;
                    s = !g.HasBeenDestroyed ? g.Parent as Sim : null;
                    InteractionInstance w = DskWatching(s);
                    if (w != null)
                    {
                        if (ShortcutOn("tvsip")) { sDskDue[s.ObjectId.Value] = w; return; }
                        PatchCounters()[kDskSip]++;
                    }
                    if (s != null) sDskDue.Remove(s.ObjectId.Value);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDskSip + 2]++; }
                OnDrinkOrig();
            }
            public void OnDrinkOrig() { }
        }

        // The due sip, taken inside the loop of this watch.
        static void DskSipDue(InteractionInstance w)
        {
            if (sDskDue.Count == 0) return;
            try
            {
                Sim s = w.InstanceActor as Sim;
                InteractionInstance due;
                if (s == null || !sDskDue.TryGetValue(s.ObjectId.Value, out due)) return;
                sDskDue.Remove(s.ObjectId.Value);
                Glass g = s.GetObjectInRightHand() as Glass;
                if (due == w && g != null && DskWatching(s) == w) DskSipNow(w, s, g);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDskSip + 2]++; }
        }

        public class DskWatchHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                LoopOrig(smc, loopData);
                DskSipDue((InteractionInstance)(object)this);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        public class DskMovieHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                LoopOrig(smc, loopData);
                DskSipDue((InteractionInstance)(object)this);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        // ---- glassrows

        // Does this Sim get the rows? One who sits keeps his seat. One who stands looks for a seat, but not at a party (a keg).
        internal static bool DskRowsFor(bool sits, bool party) { return sits || !party; }

        // The drink just queued for this glass has no posture rows in the tuning: EA then lets the Sim stand up for it. It gets those of
        // the base game's juice, which has the same drinking animation (Loop Drink Glass). The tuning itself is not touched.
        static void DskGiveRows(GameObject glass, Sim s)
        {
            try
            {
                if (s == null || glass == null) return;
                InteractionInstance drink = null;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is EatHeldFood && i.Target == glass) drink = i;
                if (drink == null || drink.PosturePreconditions != null || !DskRowsFor(s.Posture is SittingPosture, Party.IsInvolvedInAnyTypeOfParty(s, true))) return;
                if (!ShortcutOn("glassrows")) { PatchCounters()[kDskRows]++; return; }
                PosturePreconditionOptionsData d = DskJuiceRows();
                if (d == null) return;
                drink.PosturePreconditions = new PreconditionOptions(d);
                PatchCounters()[kDskRows + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDskRows + 2]++; }
        }

        public class DskFutureGlassHook
        {
            public void PushHook(Sim actor)
            {
                PushOrig(actor);
                DskGiveRows((GameObject)(object)this, actor);
            }
            public void PushOrig(Sim actor) { }
        }

        public class DskKegGlassHook
        {
            public void PushHook(Sim actor)
            {
                PushOrig(actor);
                DskGiveRows((GameObject)(object)this, actor);
            }
            public void PushOrig(Sim actor) { }
        }
    }
}

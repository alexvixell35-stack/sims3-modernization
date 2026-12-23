using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Work the player ordered goes on after a need (docs/10102). Two switches, both ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   skillreturn    [88040-88042] painting, writing, practising, gardening, fishing, studying, workouts, alchemy research, spell practice and performing for tips that ended for a need or
    //                                an interruption are taken up again once the Sim is fine and has nothing else to do
    //   baitremember   [88043-88045] a Sim who runs out of bait remembers it for the next time
    //
    // Rules of skillreturn. Only work that began with an order of the player (EA's own flag UserDirected). Nothing is added while
    // anything is in the queue, so no order waits. It is over when the player cancels it, gives another order (a click on a need
    // moodlet is not one), the Sim leaves the lot, or the work is done. What the Sim does for the need is left to EA's autonomy and
    // to the player. The note is kept in memory only.
    public static partial class Fixes
    {
        const int kSkrBack = 88040, kSkrBait = 88043;
        const BindingFlags kSkrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SkrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SkrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SkrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SkrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        const int kSkrPaint = 1, kSkrWrite = 2, kSkrGarden = 3, kSkrFish = 4, kSkrRead = 5, kSkrSame = 6;

        class SkrNote
        {
            public int Kind;
            public InteractionInstanceParameters Order;
            public Type What;
            public Lot Lot;
            public bool Begun;       // there was a canvas, a manuscript, a page
            public ulong Group, Need;  // the actions of the work; of the last click on a need moodlet
        }
        static readonly Dictionary<Sim, SkrNote> sSkrNotes = new Dictionary<Sim, SkrNote>();
        static Sim sSkrTest;         // the forced repro uses a Sim of the town
        static bool sSkrWorld;

        // Work of which the same order on the same thing is given again (outer class + class, base classes count).
        static readonly string[] kSkrAgain = { "Computer+PracticeWriting", "Computer+PlayChess", "Computer+StudyAtComputer", "Phone+StudyWithPhone", "ChessTable+PracticeChess", "Mirror+PracticeSpeech", "VanityDresser+PracticeSpeech",
            "Podium+PracticeSpeech", "BoardBreaker+Practice", "TrainingDummy+Practice", "MartialArts+Meditate", "ArcheryRange+Practice", "SheetMusic+Learn", "AcademicTextBook+StudyFromBook", "Homework+DoHomework", "AthleticGameObject+WorkOut",
            "PerformanceCareer+PerformerPerformForTips", "PoolTable+PerformForTips", "SnakeCharmingBasket+CharmForTips", "AlchemyStation+ResearchAlchemy", "MagicWand+PracticeSpellCasting" };
        static readonly string[] kSkrPlay = { "Play", "PlayForTips", "Learn" };  // on an instrument
        static readonly string[] kSkrGardenWork = { "WaterPlant", "WeedPlant", "DoFertilize", "DisposeDeadPlant" };
        static readonly Type sSkrWell = typeof(WishingWell).GetNestedType("FishHere", kSkrAll), sSkrChooser = typeof(ReadBook).Assembly.GetType("Sims3.Gameplay.Objects.ReadBookChooser");
        static readonly Type sSkrShelfRead = typeof(ReadBook).Assembly.GetType("Sims3.Gameplay.Objects.Bookshelf_Read");
        static readonly FieldInfo sSkrChoose = sSkrChooser == null ? null : sSkrChooser.GetField("Singleton", kSkrAll), sSkrShelf = sSkrShelfRead == null ? null : sSkrShelfRead.GetField("Singleton", kSkrAll);

        static void ApplySkillReturn()
        {
            if (ShortcutOn("skillreturn") && SkrHave("skillreturn", sSkrChoose, "ReadBookChooser.Singleton") && SkrHave("skillreturn", sSkrShelf, "Bookshelf_Read.Singleton"))
            {
                Patch(typeof(InteractionQueue), "DeQueue", new Type[] { typeof(bool) }, typeof(SkrQueueHook), "DeQueueHook", "DeQueueOrig");
                ApplyPlayerClick();
                if (!sSkrWorld)
                {
                    sSkrWorld = true;
                    World.OnWorldQuitEventHandler += delegate { sSkrNotes.Clear(); };
                }
            }
            if (ShortcutOn("baitremember"))
            {
                Patch(typeof(FishHere), "Run", Type.EmptyTypes, typeof(SkrFishHook), "RunHook", "RunOrig");
                if (SkrHave("baitremember", sSkrWell, "WishingWell.FishHere")) Patch(sSkrWell, "Run", Type.EmptyTypes, typeof(SkrWellHook), "RunHook", "RunOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        const ExitReason kSkrOver = ExitReason.UserCanceled | ExitReason.CanceledByScript | ExitReason.CancelledByPosture | ExitReason.Finished | ExitReason.StageComplete | ExitReason.MaxSkillPointsReached | ExitReason.RouteFailed
            | ExitReason.ObjectInUse | ExitReason.FailedToStart | ExitReason.FailedToRemoveFromInventory;

        // Did the work end because something came between? low: a need or the mood is in EA's red range. A garden round ends without
        // a word when the next plant is refused for a need.
        internal static bool SkrCut(ExitReason exit, bool low, bool garden)
        {
            if ((exit & (ExitReason.UserCanceled | ExitReason.CanceledByScript | ExitReason.CancelledByPosture)) != 0) return false;
            if (garden && low) return true;
            if ((exit & kSkrOver) != 0) return false;
            if ((exit & ExitReason.MoodFailure) != 0) return low;  // without a low need: enough fun, EA's own end
            return (exit & (ExitReason.HigherPriorityNext | ExitReason.InterruptionRequested | ExitReason.BuffFailureState)) != 0;
        }

        // Whose cancel was it? EA's own (an answered call, a meteor) leaves the same UserCanceled as the player's click, on the order and on
        // the Sim: that is an interruption. Only on the Sim: the work gave up by itself, as when the player closes the picture frame of a
        // still life; that stays the player's. Lightning adds CanceledByScript, so the work is over then.
        internal static ExitReason SkrWhy(ExitReason exit, bool cancelled, ExitReason reason, bool player)
        {
            return player || !cancelled || (exit & reason & ExitReason.UserCanceled) == 0 ? exit : exit & ~ExitReason.UserCanceled | ExitReason.InterruptionRequested;
        }

        // Does this action in the queue end the matter?
        internal static bool SkrOtherOrder(bool userDirected, bool moodlet, ulong group, ulong work, ulong need) { return userDirected && !moodlet && group != work && group != need; }

        // ---- the note ------------------------------------------------------------------------------------------------------------

        static int SkrKind(InteractionInstance i)
        {
            if (i is Easel.Paint || i is Easel.PaintPortrait) return kSkrPaint;
            if (i is Computer.WriteNovel || i is Computer.WriteComic || i is Computer.WriteScreenplay) return kSkrWrite;
            if (i is Plant.ITendGarden || i is HarvestPlant.Harvest) return kSkrGarden;
            if (i is FishHere) return kSkrFish;
            if (i is ReadBook) return kSkrRead;
            for (Type t = i.GetType(); t != null && t != typeof(InteractionInstance); t = t.BaseType)
            {
                if (t.DeclaringType == null) continue;
                if (i.Target is Plant && Array.IndexOf(kSkrGardenWork, t.Name) >= 0) return kSkrGarden;
                if (i.Target is MusicalInstrument && Array.IndexOf(kSkrPlay, t.Name) >= 0 || Array.IndexOf(kSkrAgain, t.DeclaringType.Name + "+" + t.Name) >= 0) return kSkrSame;
            }
            return 0;
        }

        // EA's own tests, and the needs they do not know (UrgentNeeds.cs)
        static bool SkrLow(Sim s) { return UrgentStress(s) || s.MoodManager.StressInteractionTest() || s.MoodManager.IsInStrongNegativeMood; }

        static WrittenBookData SkrManuscript(Sim s, Type order)
        {
            if (order == typeof(Computer.WriteScreenplay)) { Film f = s.OccupationAsCareer as Film; return f == null ? null : f.CurrentScreenplay; }
            Writing w = s.SkillManager.GetSkill<Writing>(SkillNames.Writing);
            return w == null ? null : order == typeof(Computer.WriteComic) ? w.CurrentComic : w.CurrentWriting;
        }

        static bool SkrBegun(Sim s, SkrNote n)
        {
            if (n.Kind == kSkrPaint) return ((Easel)n.Order.Target).CurrentCanvas != null;
            if (n.Kind == kSkrWrite) return SkrManuscript(s, n.What) != null;
            Book b = n.Order.Target as Book;
            return b != null && b.Data != null && ReadBookData.HasSimStartedBook(s, b.Data.ID, true);
        }

        static bool SkrOrder(InteractionInstance i, SkrNote n)
        {
            return SkrOtherOrder(i.GetInteractionParameters().UserDirected, i.AutoSolve, i.GroupId, n.Group, n.Need);
        }

        // The head of the queue is about to go. Returns a note for work that was cut short.
        static SkrNote SkrLeaves(Sim s, InteractionInstance i)
        {
            SkrNote old;
            if (sSkrNotes.TryGetValue(s, out old))
            {
                if (i.AutoSolve) old.Need = i.GroupId;
                Lot at = i.Target == null || i.Target.InInventory ? null : i.Target.LotCurrent;
                if (SkrOrder(i, old) || s.LotCurrent != old.Lot || at != null && at != old.Lot && !(i is TerrainInteraction)) sSkrNotes.Remove(s);
            }
            InteractionInstanceParameters q = i.GetInteractionParameters();
            if (!q.UserDirected || i.AutoSolve || i.ShouldReenque) return null;  // the last one: EA puts it back itself
            int kind = SkrKind(i);
            if (kind == 0 || s.LotCurrent == null || !SkrCut(SkrWhy(s.ExitReason, i.Cancelled, i.CancelledReason, PlcByPlayer(i)), SkrLow(s), kind == kSkrGarden)) return null;
            SkrNote n = new SkrNote();
            n.Kind = kind; n.Order = q; n.What = i.GetType(); n.Lot = s.LotCurrent; n.Group = i.GroupId;
            foreach (InteractionInstance o in s.InteractionQueue.InteractionList)
                if (o != i && (o.GroupId == i.GroupId && kind == kSkrGarden || SkrOrder(o, n))) return null;  // the round goes on by itself, or the player has other plans
            n.Begun = kind != kSkrGarden && kind != kSkrFish && kind != kSkrSame && SkrBegun(s, n);
            return n;
        }

        // ---- taking it up again ------------------------------------------------------------------------------------------------

        static InteractionInstance SkrGive(Sim s, InteractionDefinition d, IGameObject target, SkrNote n, List<object> picked)
        {
            GameObjectHit hit = n.Order.Hit;
            InteractionInstanceParameters q = new InteractionInstanceParameters(new InteractionObjectPair(d, target), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None,
                target == n.Order.Target ? InteractionFlags.UserDirected : InteractionFlags.UserDirected | InteractionFlags.Continuation, hit, picked, n.Order.WasInventoryStackOfObjectsPicked);
            return d.CreateInstanceFromParameters(ref q);
        }

        // EA's own menu entry for unfinished work ("Continue"): the first of the list while there is some.
        static InteractionInstance SkrMenu(Sim s, InteractionDefinition d, SkrNote n)
        {
            List<InteractionObjectPair> menu = new List<InteractionObjectPair>();
            new InteractionObjectPair(d, n.Order.Target).AddInteractions(s, menu);
            return menu.Count == 0 ? null : SkrGive(s, menu[0].InteractionDefinition, n.Order.Target, n, null);
        }

        // The next plant of the round: the one the Sim was at, else the nearest on this floor, else the nearest.
        static Plant SkrPlant(Sim s, SkrNote n)
        {
            Plant best = null;
            float far = 0f;
            bool level = false;
            foreach (Plant p in n.Lot.GetObjects<Plant>())
            {
                if (!p.InWorld || p.InUse || p is ForbiddenFruitTree && p != n.Order.Target) continue;
                InteractionInstanceParameters q = new InteractionInstanceParameters(new InteractionObjectPair(n.Order.InteractionDefinition, p), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
                GreyedOutTooltipCallback tip = null;
                if (n.Order.InteractionDefinition.Test(ref q, ref tip) != InteractionTestResult.Pass) continue;
                if (p == n.Order.Target) return p;
                float d = p.GetDistanceToObject(s);
                bool same = p.Level == s.Level;
                if (best == null || same && !level || same == level && d < far) { best = p; far = d; level = same; }
            }
            return best;
        }

        // The order that goes on with the work; over: there is nothing left to go on with.
        static InteractionInstance SkrAgain(Sim s, SkrNote n, out bool over)
        {
            over = true;
            IGameObject target = n.Order.Target;
            if (target == null || target.HasBeenDestroyed && n.Kind != kSkrGarden) return null;
            InteractionDefinition same = n.Order.InteractionDefinition;
            switch (n.Kind)
            {
                case kSkrPaint:
                    Easel e = (Easel)target;
                    if (e.LotCurrent != n.Lot || (e.CurrentCanvas != null) != n.Begun) return null;  // finished, sold, or somebody else's
                    over = false;
                    if (!n.Begun) return SkrGive(s, same, e, n, n.Order.SelectedObjects);
                    if (!e.CanPaint(s)) { over = true; return null; }
                    return SkrMenu(s, Easel.Paint.Singleton, n);
                case kSkrWrite:
                    if ((SkrManuscript(s, n.What) != null) != n.Begun) return null;
                    over = false;
                    if (!n.Begun) return SkrGive(s, same, target, n, null);
                    return SkrMenu(s, n.What == typeof(Computer.WriteComic) ? Computer.WriteComic.Singleton : n.What == typeof(Computer.WriteScreenplay) ? Computer.WriteScreenplay.Singleton : Computer.WriteNovel.Singleton, n);
                case kSkrGarden:
                    Plant p = SkrPlant(s, n);
                    if (p == null) return null;
                    over = false;
                    return SkrGive(s, same, p, n, null);
                case kSkrFish:
                    over = false;
                    return SkrGive(s, FishHere.Singleton, target, n, null);  // with the bait he used last, EA remembers it
                case kSkrRead:
                    Book b = (Book)target;
                    GreyedOutTooltipCallback tip = null;
                    if (n.Begun && !SkrBegun(s, n) || !b.TestReadBook(s, false, ref tip)) return null;  // finished, or outgrown
                    over = false;
                    Bookshelf shelf = b.ItemComp == null || b.ItemComp.InventoryParent == null ? null : b.ItemComp.InventoryParent.Owner as Bookshelf;
                    if (shelf != null)
                    {
                        if (shelf.LotCurrent != n.Lot) { over = true; return null; }
                        List<object> pick = new List<object>();
                        pick.Add(b);
                        return SkrGive(s, (InteractionDefinition)sSkrShelf.GetValue(null), shelf, n, pick);
                    }
                    return SkrGive(s, (InteractionDefinition)sSkrChoose.GetValue(null), b, n, null);
                default:
                    over = false;
                    return SkrGive(s, same, target, n, n.Order.SelectedObjects);
            }
        }

        static void SkrBack(Sim s)
        {
            SkrNote n;
            if (!sSkrNotes.TryGetValue(s, out n) || s.InteractionQueue.Count > 0) return;
            if (s.LotCurrent != n.Lot) { sSkrNotes.Remove(s); return; }
            if (s.IsSleeping || SkrLow(s) || s.Autonomy.IsFireOnLot || s.Autonomy.IsOnFire || s.Autonomy.BabyIsComing) return;
            bool over;
            InteractionInstance i = SkrAgain(s, n, out over);
            if (over) { sSkrNotes.Remove(s); return; }
            if (i == null || !i.Test()) return;  // somebody is at it: asked again after the next action
            sSkrNotes.Remove(s);
            if (!SkrTry("skillreturn", kSkrBack)) return;
            SkrDone(s.InteractionQueue.Add(i), kSkrBack);
        }

        public static void SkrPretend(Sim s) { sSkrTest = s; }

        public class SkrQueueHook
        {
            public void DeQueueHook(bool succeeded)
            {
                Sim s = null;
                SkrNote n = null;
                bool mine = false;
                try
                {
                    InteractionInstance i = ((InteractionQueue)(object)this).GetHeadInteraction();
                    s = i == null ? null : i.InstanceActor;
                    mine = s != null && !s.HasBeenDestroyed && (s.IsSelectable || s == sSkrTest) && s.InteractionQueue == (object)this;
                    if (mine) n = SkrLeaves(s, i);
                    else if (s != null && sSkrNotes.Count > 0) sSkrNotes.Remove(s);  // the household was changed
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSkrBack + 2]++; }
                DeQueueOrig(succeeded);
                if (!mine) return;
                try
                {
                    // never in the same step: something has to happen in between
                    if (n != null) sSkrNotes[s] = n;
                    else if (sSkrNotes.Count > 0) SkrBack(s);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSkrBack + 2]++; }
            }
            public void DeQueueOrig(bool succeeded) { }
        }

        // ---- baitremember ------------------------------------------------------------------------------------------------------

        static Fishing SkrFisher(object order)
        {
            Sim s = ((InteractionInstance)order).InstanceActor;
            return s == null || s.SkillManager == null ? null : s.SkillManager.GetSkill<Fishing>(SkillNames.Fishing);
        }

        // had: the bait before this order, null when there was none or the player chose for himself
        static void SkrKeepBait(object order, Fishing.BaitInfo had)
        {
            if (had == null) return;
            try
            {
                Fishing f = SkrFisher(order);
                if (f == null || f.mBaitInfo != null || !SkrTry("baitremember", kSkrBait)) return;
                f.mBaitInfo = had;
                SkrDone(true, kSkrBait);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSkrBait + 2]++; }
        }

        public class SkrFishHook
        {
            public bool RunHook()
            {
                FishHere i = (FishHere)(object)this;
                Fishing f = i.BaitSelected ? null : SkrFisher(i);
                Fishing.BaitInfo had = f == null ? null : f.mBaitInfo;
                try { return RunOrig(); }
                finally { SkrKeepBait(i, had); }
            }
            public bool RunOrig() { return false; }
        }

        // Nobody baits a hook in a wishing well, but the bait of the pond is forgotten there, too.
        public class SkrWellHook
        {
            public bool RunHook()
            {
                Fishing f = SkrFisher(this);
                Fishing.BaitInfo had = f == null ? null : f.mBaitInfo;
                try { return RunOrig(); }
                finally { SkrKeepBait(this, had); }
            }
            public bool RunOrig() { return false; }
        }
    }
}

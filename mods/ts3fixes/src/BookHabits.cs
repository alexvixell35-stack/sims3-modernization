using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Books at home (docs/10103). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   booksputaway  [88060-88062] EA's own order "Put All Books Away" is on the bookshelves at home
    //   bookreturn    [88063-88065] a book from the shelf that is read to the end goes back there, not into the pocket
    //   readstarted   [88066-88068] "Read Something" goes on with the book the Sim has begun and carries
    //   readwritten   [88069-88071] novels by Sims and comics take part when a Sim picks a book by himself
    public static partial class Fixes
    {
        const int kBkhAway = 88060, kBkhBack = 88063, kBkhGoOn = 88066, kBkhNovel = 88069;
        const BindingFlags kBkhAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). BkhDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool BkhTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void BkhDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool BkhHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sBkhAll = typeof(Bookshelf).Assembly.GetType("Sims3.Gameplay.Objects.Bookshelf_PutAllBooksAway"), sBkhAllDef = sBkhAll == null ? null : sBkhAll.GetNestedType("Definition", kBkhAll),
            sBkhReader = typeof(Bookshelf).Assembly.GetType("Sims3.Gameplay.Objects.ReadBookChooser");
        static readonly FieldInfo sBkhOrder = sBkhAll == null ? null : sBkhAll.GetField("Singleton", kBkhAll), sBkhRead = sBkhReader == null ? null : sBkhReader.GetField("Singleton", kBkhAll),
            sBkhPocket = typeof(ReadBook).GetField("FromInventory", kBkhAll);

        // From Apply, before EA's start-up binds every [ScoringFunction] to a delegate (Autonomy.FindAllScoringFunctions); from ApplyTuned the hook is refused as "already compiled". The hook reads the switch per call.
        static void ApplyBookInterest()
        {
            Patch(typeof(Book), "GetInterestInBook", new Type[] { typeof(Sim), typeof(InteractionObjectPair) }, typeof(BkhInterestHook), "InterestHook", "InterestOrig");
        }

        static void ApplyBookHabits()
        {
            Type tip = typeof(GreyedOutTooltipCallback).MakeByRefType();
            if (ShortcutOn("booksputaway") && BkhHave("booksputaway", sBkhOrder, "Bookshelf_PutAllBooksAway.Singleton") && BkhHave("booksputaway", sBkhAllDef, "Bookshelf_PutAllBooksAway.Definition"))
            {
                Patch(typeof(Bookshelf), "OnStartup", Type.EmptyTypes, typeof(BkhShelfHook), "StartHook", "StartOrig");
                Patch(sBkhAllDef, "Test", new Type[] { typeof(Sim), typeof(Bookshelf), typeof(bool), tip }, typeof(BkhAllHook), "TestHook", "TestOrig");
                Patch(typeof(Bookshelf), "MoveBooksFromSimToShelf", new Type[] { typeof(IActor) }, typeof(BkhShelfHook), "MoveHook", "MoveOrig");
            }
            if (ShortcutOn("bookreturn") && BkhHave("bookreturn", sBkhPocket, "ReadBook.FromInventory"))
                Patch(typeof(ReadBook), "ShouldPutInInventory", Type.EmptyTypes, typeof(BkhPocketHook), "PocketHook", "PocketOrig");
            if (ShortcutOn("readstarted") && BkhHave("readstarted", sBkhRead, "ReadBookChooser.Singleton"))
                Patch(typeof(Bookshelf_ReadSomething), "Run", Type.EmptyTypes, typeof(BkhSomeHook), "RunHook", "RunOrig");
            if (ShortcutOn("readwritten"))
            {
                Patch(typeof(Book), "PutBookInInventoryHandler", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(BkhKeepHook), "PocketHook", "PocketOrig");
                Patch(typeof(Book), "StopUsingBook", new Type[] { typeof(Sim), typeof(StateMachineClient), typeof(bool) }, typeof(BkhKeepHook), "StopHook", "StopOrig");
                Patch(typeof(Bookshelf), "ChooseBook", new Type[] { typeof(Sim), typeof(List<IGameObject>) }, typeof(BkhPickHook), "PickHook", "PickOrig");
                Patch(typeof(Bookshelf_ReadSomething.Definition), "Test", new Type[] { typeof(Sim), typeof(Bookshelf), typeof(bool), tip }, typeof(BkhSomeDefHook), "TestHook", "TestOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // May this book leave the pocket? A Sim who tidies up without an order keeps what he has not read yet.
        internal static bool BkhLeaves(bool school, bool begun, bool done, bool autonomous) { return !school && !begun && (done || !autonomous); }

        // Does the book go back to its shelf after reading?
        internal static bool BkhGoesBack(bool pocketed, bool fromPocket, bool done, bool begun, bool shelfHere, bool standsFree, bool ordersWait, bool slob, bool cancelled)
        {
            return pocketed && !fromPocket && done && !begun && shelfHere && standsFree && !ordersWait && !slob && !cancelled;
        }

        // ---- what a Sim knows about a book -------------------------------------------------------------------------------------

        static bool BkhBegun(Sim s, Book b) { return ReadBookData.HasSimStartedBook(s, b.Data.ID, true); }

        // Read to the end, or a skill book that can teach nothing any more.
        static bool BkhRead(Sim s, Book b)
        {
            BookSkillData k = b.Data as BookSkillData;
            return k != null ? k.MaxSkill <= s.SkillManager.GetSkillLevel(k.SkillGuid) : ReadBookData.HasSimFinishedBook(s, b.Data.ID);
        }

        // Things for school and work, and books that are used up by one reading.
        static bool BkhSchool(Book b) { return b is AcademicTextBook || b is MedicalJournal || b is SheetMusic || b is BookAlchemyRecipe || b.IsOneShotDelete; }

        static bool BkhMayLeave(Sim s, Book b, bool autonomous) { return b != null && b.Data != null && BkhLeaves(BkhSchool(b), BkhBegun(s, b), BkhRead(s, b), autonomous); }

        // ---- booksputaway --------------------------------------------------------------------------------------------------------

        public class BkhShelfHook
        {
            public void StartHook()
            {
                StartOrig();
                try
                {
                    if (!BkhTry("booksputaway", kBkhAway)) return;
                    ((Bookshelf)(object)this).AddInteraction((InteractionDefinition)sBkhOrder.GetValue(null), true);
                    BkhDone(true, kBkhAway);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBkhAway + 2]++; }
            }
            public void StartOrig() { }

            public int MoveHook(IActor a)
            {
                Sim s = a as Sim;
                if (s == null || !ShortcutOn("booksputaway")) return MoveOrig(a);
                Inventory shelf = ((Bookshelf)(object)this).Inventory;
                bool auto = s.CurrentInteraction != null && s.CurrentInteraction.Autonomous;
                int left = 0;
                List<Book> mine = s.Inventory.FindAll<Book>(true);
                for (int i = 0; i < mine.Count; i++)
                    if (BkhMayLeave(s, mine[i], auto) && !shelf.TryToMove(mine[i])) left++;
                return left;
            }
            public int MoveOrig(IActor a) { return 0; }
        }

        public class BkhAllHook
        {
            public bool TestHook(Sim s, Bookshelf shelf, bool auto, ref GreyedOutTooltipCallback tip)
            {
                if (!TestOrig(s, shelf, auto, ref tip) || !ShortcutOn("booksputaway")) return false;
                if (shelf.LotCurrent == null || !shelf.LotCurrent.CanSimTreatAsHome(s)) return false;  // not into the library
                List<Book> mine = s.Inventory.FindAll<Book>(true);
                for (int i = 0; i < mine.Count; i++) if (BkhMayLeave(s, mine[i], auto)) return true;
                return false;
            }
            public bool TestOrig(Sim s, Bookshelf shelf, bool auto, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- bookreturn ----------------------------------------------------------------------------------------------------------

        public class BkhPocketHook
        {
            public bool PocketHook()
            {
                bool pocket = PocketOrig();
                if (!pocket) return false;
                try
                {
                    ReadBook i = (ReadBook)(object)this;
                    Sim s = i.Actor;
                    Book b = i.Target;
                    if (s == null || b == null || b.Data == null || BkhSchool(b)) return true;
                    // on a bed, in a rocking chair and on a towel EA's animation ends in the pocket in any case
                    bool free = !s.Posture.Satisfies(CommodityKind.Relaxing, s) && !s.Posture.Satisfies(CommodityKind.InRockingChair, null) && !s.Posture.Satisfies(CommodityKind.BeachTowelPosture, null);
                    bool here = b.MyShelf != null && !b.MyShelf.HasBeenDestroyed && b.MyShelf.InWorld && b.MyShelf.LotCurrent == s.LotCurrent;
                    if (!BkhGoesBack(true, (bool)sBkhPocket.GetValue(i), BkhRead(s, b), BkhBegun(s, b), here, free, s.InteractionQueue.Count > 1, s.HasTrait(TraitNames.Slob), s.HasExitReason(ExitReason.UserCanceled))) return true;
                    if (!BkhTry("bookreturn", kBkhBack)) return true;
                    BkhDone(true, kBkhBack);
                    return false;  // EA's walk to the shelf follows
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBkhBack + 2]++; }
                return true;
            }
            public bool PocketOrig() { return false; }
        }

        // ---- readstarted ---------------------------------------------------------------------------------------------------------

        static Book BkhCarried(Sim s)
        {
            foreach (Book b in s.Inventory.FindAll<Book>(true))
                if ((b is BookGeneral || ShortcutOn("readwritten") && b is BookWritten) && b.Data != null && !b.InUse && ReadBookData.HasSimStartedBook(s, b.Data.ID, false)) return b;
            return null;
        }

        // The order to go on with the begun book in the pocket; false = nothing begun, the order is refused, or the switch is off
        // (readstarted_force calls this too).
        static bool BkhGoOn(Sim s, InteractionPriority priority, bool autonomous)
        {
            Book b = s == null ? null : BkhCarried(s);  // a begun book is worth more to EA than any other
            if (b == null) return false;
            InteractionInstance on = ((InteractionDefinition)sBkhRead.GetValue(null)).CreateInstance(b, s, priority, autonomous, true);
            if (on == null || !on.Test() || !BkhTry("readstarted", kBkhGoOn)) return false;
            bool ok = s.InteractionQueue.PushAsContinuation(on, false);
            BkhDone(ok, kBkhGoOn);
            return ok;
        }

        // Second hook on this method: RunOrig holds bookskipunseen's body (UnseenSkip.cs, applied first), and that one's RunOrig EA's.
        // A Sim who goes on with his own book needs no place in the shelf's line, so this one is asked first.
        public class BkhSomeHook
        {
            public bool RunHook()
            {
                try
                {
                    Bookshelf_ReadSomething i = (Bookshelf_ReadSomething)(object)this;
                    if (BkhGoOn(i.Actor, i.GetPriority(), i.Autonomous)) return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBkhGoOn + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- readwritten ---------------------------------------------------------------------------------------------------------

        static bool BkhNovel(object o) { return o is BookWritten || o is BookComic; }

        // EA's rule for novels from the shop (Book.GetInterestInBook), without its bonus for a favourite genre.
        static float BkhInterest(Sim s, Book b)
        {
            if (b.Data == null) return 0f;
            float n = ReadBookData.HasSimStartedBook(s, b.Data.ID, false) ? 10f : 0f;
            float days = SimClock.ElapsedTime(TimeUnit.Days, ReadBookData.WhenSimFinishedBook(s, b.Data.ID));
            if (days >= 1f) n += 1f + Math.Min(days, 4f);
            n = 0.5f + n * 6.25f * 0.01f;
            if (s.TraitManager.HasElement(TraitNames.NightOwlTrait) && s.BuffManager.HasElement(BuffNames.PastBedTime)) n += Sims3.Gameplay.TuningValues.TraitTuning.NightOwlFunModifier;
            return n;
        }

        public class BkhInterestHook
        {
            // a hooked method shows its hook's attributes: without this EA does not find the score (Autonomy.FindAllScoringFunctions)
            [Sims3.Gameplay.Autonomy.ScoringFunction]
            public static float InterestHook(Sim s, InteractionObjectPair iop)
            {
                float n = InterestOrig(s, iop);
                if (n != 0f || !BkhNovel(iop.Target) || !ShortcutOn("readwritten")) return n;
                try { return BkhInterest(s, (Book)iop.Target); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBkhNovel + 2]++; }
                return n;
            }
            public static float InterestOrig(Sim s, InteractionObjectPair iop) { return 0f; }
        }

        public class BkhPickHook
        {
            public IGameObject PickHook(Sim s, List<IGameObject> books)
            {
                IGameObject ea = PickOrig(s, books);
                try
                {
                    BookGeneral shop = ea as BookGeneral;
                    float top = shop == null ? float.MinValue : Book.GetInterestInBook(s, shop);
                    int same = 0;
                    List<IGameObject> best = new List<IGameObject>();
                    for (int i = 0; i < books.Count; i++)
                    {
                        IGameObject o = books[i];
                        BookGeneral g = o as BookGeneral;
                        float n = g != null ? Book.GetInterestInBook(s, g) : BkhNovel(o) ? BkhInterest(s, (Book)o) : float.MinValue;
                        if (n == float.MinValue || n < top) continue;
                        if (n > top) { top = n; best.Clear(); same = 0; }
                        best.Add(o);
                        if (g == null) same++;
                    }
                    if (same == 0) return ea;
                    IGameObject pick = best[RandomUtil.GetInt(best.Count - 1)];
                    if (!BkhNovel(pick) || !BkhTry("readwritten", kBkhNovel)) return ea;  // EA's own pick is as good as another of the shop books
                    BkhDone(true, kBkhNovel);
                    return pick;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBkhNovel + 2]++; }
                return ea;
            }
            public IGameObject PickOrig(Sim s, List<IGameObject> books) { return null; }
        }

        // A novel in the hand of a Sim who is not played: EA's TryToAdd destroys it at the end of the reading (shop novels are spared).
        static bool BkhWouldLose(Book b, Sim s) { return b != null && s != null && s.IsNPC && BkhNovel(b) && !(b is INonPurgeableFromNPCInventory) && ShortcutOn("readwritten"); }

        // Into the pocket, as EA does it, but it stays whole.
        static void BkhKeep(Book b, Sim s)
        {
            s.Inventory.TryToAddTemporary(b);
            b.UnParent();
            b.ResetBindPose();
            PatchCounters()[kBkhNovel + 1]++;
        }

        public class BkhKeepHook
        {
            public void PocketHook(StateMachineClient sender, IEvent evt)
            {
                Book b = (Book)(object)this;
                Sim s = b.Parent as Sim;
                if (BkhWouldLose(b, s)) BkhKeep(b, s);
                else PocketOrig(sender, evt);
            }
            public void PocketOrig(StateMachineClient sender, IEvent evt) { } // receives Book.PutBookInInventoryHandler

            // On a towel the book goes into the pocket here and not in the handler above.
            public bool StopHook(Sim a, StateMachineClient smc, bool pocket)
            {
                Book b = (Book)(object)this;
                if (b.IsOneShotDelete || !BkhWouldLose(b, a) || a.Posture.Satisfies(CommodityKind.InRockingChair, null) || a.Posture.Satisfies(CommodityKind.Relaxing, a) || !a.Posture.Satisfies(CommodityKind.BeachTowelPosture, null))
                    return StopOrig(a, smc, pocket);
                smc.SetParameter("gainSkill", false);
                smc.RequestState("x", "Idle On Front");
                BkhKeep(b, a);
                return true;
            }
            public bool StopOrig(Sim a, StateMachineClient smc, bool pocket) { return false; } // receives Book.StopUsingBook
        }

        public class BkhSomeDefHook
        {
            public bool TestHook(Sim s, Bookshelf shelf, bool auto, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(s, shelf, auto, ref tip)) return true;
                return ShortcutOn("readwritten") && (shelf.Inventory.Find<BookWritten>() != null || shelf.Inventory.Find<BookComic>() != null);
            }
            public bool TestOrig(Sim s, Bookshelf shelf, bool auto, ref GreyedOutTooltipCallback tip) { return false; }
        }
    }
}

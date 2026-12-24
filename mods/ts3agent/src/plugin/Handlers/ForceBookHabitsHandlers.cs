using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/10103 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Books made for the test and an NPC of the town; undo takes them and the reading notes away.
    public static partial class Handlers
    {
        static void RegisterForceBookHabits()
        {
            Dispatcher.Register("booksputaway_force", delegate (Args a) { return FbhRun(a, 0); });
            Dispatcher.Register("bookreturn_force", delegate (Args a) { return FbhRun(a, 1); });
            Dispatcher.Register("readstarted_force", delegate (Args a) { return FbhRun(a, 2); });
            Dispatcher.Register("readwritten_force", delegate (Args a) { return FbhRun(a, 3); });
        }

        static readonly string[] kFbhSwitch = { "booksputaway", "bookreturn", "readstarted", "readwritten" };
        static readonly int[] kFbhWould = { 88060, 88063, 88066, 88069 };
        const BindingFlags kFbhAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFbhBase;
        static bool sFbhSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FbhPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FbhObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFbhMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFbhMade = new List<GameObject>();
        delegate void FbhVoidFn();
        static object FbhGet(object o, Type t, string f) { return t.GetField(f, kFbhAll).GetValue(o); }
        static void FbhSet(object o, Type t, string f, object v) { t.GetField(f, kFbhAll).SetValue(o, v); }
        static Delegate FbhFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFbhAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FbhMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFbhAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate bool FbhBoolFn();
        static Sim sFbhSim;
        static Bookshelf sFbhShelf;
        static Book sFbhBook;
        static bool sFbhBug;
        static string sFbhWhat;

        static bool FbhBegun(Sim s, Book b) { return b != null && b.Data != null && ReadBookData.HasSimStartedBook(s, b.Data.ID, false); }
        static bool FbhBegunOn(Sim s, Bookshelf shelf)
        {
            foreach (IGameObject o in shelf.Inventory.GetTopStackItems()) if (FbhBegun(s, o as Book)) return true;
            return false;
        }

        // The fix's own decision (BookHabits.cs), what its hook on "Read Something" asks first.
        delegate bool FbhGoOnFn(Sim s, InteractionPriority priority, bool autonomous);
        static FbhGoOnFn FbhGoOn()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("BkhGoOn", kFbhAll);
                if (m != null) return (FbhGoOnFn)Delegate.CreateDelegate(typeof(FbhGoOnFn), m);  // bind-ok: our own static method
            }
            throw new McpException("readstarted_force: BkhGoOn not found (ts3fixes not loaded, or an older package)");
        }

        // An idle NPC; atHome: one with a bookshelf at home that holds a novel and no book he has begun.
        static void FbhReader(bool atHome)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.LotHome == null || s.IsSleeping || s.Parent != null || s.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.Slob)
                    || atHome && (s.LotCurrent != s.LotHome || !(s.Posture is Sim.StandingPosture))) continue;
                sFbhShelf = null;
                if (atHome)
                {
                    foreach (Bookshelf b in s.LotHome.GetObjects<Bookshelf>()) if (b.InWorld && !b.InUse && b.Inventory.Find<BookGeneral>() != null && !FbhBegunOn(s, b)) { sFbhShelf = b; break; }
                    if (sFbhShelf == null) continue;
                }
                s.InteractionQueue.CancelAllInteractions();
                sFbhSim = s;
                return;
            }
            throw new McpException("no idle NPC for the test" + (atHome ? " with a filled bookshelf at home" : ""));
        }

        static Book FbhNovel()
        {
            foreach (BookGeneralData d in BookData.BookGeneralDataList.Values)
            {
                if (sFbhSim.ReadBookDataList.ContainsKey(d.ID)) continue;
                Book b = BookGeneral.CreateOutOfWorld(d);
                sFbhMade.Add(b);
                return b;
            }
            throw new McpException("this Sim has read every novel");
        }

        static void FbhPages(int times, float page)
        {
            ReadBookData r = new ReadBookData();
            r.BookID = sFbhBook.Data.ID; r.TimesRead = times; r.CurrentPage = page; r.TimeFinished = SimClock.CurrentTime();
            sFbhSim.ReadBookDataList[r.BookID] = r;
        }

        static object FbhRun(Args a, int part)
        {
            RequireLive();
            string sw = kFbhSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FbhUndo(); sFbhSet = true; FbhSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFbhSet; FbhUndo(); return r; }
            if (!sFbhSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 88071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFbhBase = (int[])c.Clone(); FbhTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFbhBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFbhWould[part];
            int would = c[ws] - sFbhBase[ws], fixd = c[ws + 1] - sFbhBase[ws + 1], err = c[ws + 2] - sFbhBase[ws + 2];
            bool bug;
            string detail = FbhRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FbhSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFbhSwitch[part];
            switch (sw)
            {
                case "booksputaway":
                {
                    FbhReader(false);
                    break;
                }
                case "bookreturn":
                {
                    FbhReader(true);
                    sFbhBook = FbhNovel();
                    sFbhBook.MyShelf = sFbhShelf;
                    FbhPages(1, 0f);
                    break;
                }
                case "readstarted":
                {
                    FbhReader(true);
                    sFbhBook = FbhNovel();
                    FbhPages(0, 5f);
                    if (!sFbhSim.Inventory.TryToAddTemporary(sFbhBook) || !sFbhSim.Inventory.Contains(sFbhBook)) throw new McpException("readstarted_force: no room for the book");
                    break;
                }
                case "readwritten":
                {
                    FbhReader(true);
                    WrittenBookData w = new WrittenBookData();
                    w.Title = "ts3fixes test"; w.Author = "ts3fixes"; w.NumPages = 80; w.Genre = BookData.BookGenres.Fiction; w.PercentComplete = 100f; w.Value = 100;
                    w.GeoState = "BookMediumThin";
                    w.MaterialState = BookData.WrittenBookMaterials[w.Genre][0];
                    sFbhBook = BookWritten.CreateOutOfWorld(new BookWrittenData(w, false));
                    sFbhMade.Add(sFbhBook);
                    break;
                }
            }
        }

        static void FbhTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFbhSwitch[part];
            switch (sw)
            {
                case "booksputaway":
                {
                    Bookshelf shelf = null;
                    foreach (Bookshelf b in Sims3.Gameplay.Queries.GetObjects<Bookshelf>()) { shelf = GlobalFunctions.CreateObjectOutOfWorld(b.GetResourceKey()) as Bookshelf; if (shelf != null) break; }
                    if (shelf == null) throw new McpException("booksputaway_force: no bookshelf in this world");
                    sFbhMade.Add(shelf);
                    sFbhBug = true;
                    foreach (InteractionObjectPair i in shelf.Interactions) if (i.InteractionDefinition.GetType().FullName.IndexOf("PutAllBooksAway") >= 0) sFbhBug = false;
                    sFbhWhat = "a new bookshelf has no order to put all books away " + sFbhBug;
                    break;
                }
                case "bookreturn":
                {
                    InteractionInstance i = ReadBook.NotFromInventorySingleton.CreateInstance(sFbhBook, sFbhSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    FbhSet(i, typeof(ReadBook), "FromInventory", false);
                    sFbhSim.ClearExitReasons();
                    sFbhBug = ((FbhBoolFn)FbhFn(typeof(FbhBoolFn), i, typeof(ReadBook), "ShouldPutInInventory"))();
                    sFbhWhat = "a finished book from the shelf ends in the pocket " + sFbhBug;
                    break;
                }
                case "readstarted":
                {
                    // SIMULATED: nobody walks or reads. The fix's decision, then, when it leaves the choice to EA, EA's own next
                    // lines (Bookshelf_ReadSomething.Run: the top books of the shelf, ChooseBook); the order is taken back at once.
                    Book book = null;
                    InteractionInstance order = null;
                    if (FbhGoOn()(sFbhSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false))
                    {
                        foreach (InteractionInstance i in sFbhSim.InteractionQueue.InteractionList)
                            if (i.Target is Book && i.GetType().Name == "ReadBookChooser") { order = i; book = (Book)i.Target; break; }
                        if (order == null) throw new McpException("readstarted_force: the fix gave an order, but it is not in the queue");
                        sFbhSim.InteractionQueue.CancelInteraction(order, false);
                    }
                    else book = sFbhShelf.ChooseBook(sFbhSim, sFbhShelf.Inventory.GetTopStackItems()) as Book;
                    if (book == null) throw new McpException("readstarted_force: no book was chosen at all, no verdict");
                    sFbhBug = !FbhBegun(sFbhSim, book);
                    sFbhWhat = "the Sim takes a new book from the shelf " + sFbhBug + (order != null ? " (order for a book in his pocket)" : " (EA's choice at the shelf)");
                    break;
                }
                case "readwritten":
                {
                    List<IGameObject> all = new List<IGameObject>();
                    all.Add(sFbhBook);
                    sFbhBug = sFbhShelf.ChooseBook(sFbhSim, all) == null;
                    sFbhWhat = "a Sim finds nothing to read among novels by Sims " + sFbhBug;
                    break;
                }
            }
        }

        static string FbhRead(int part, out bool bug)
        {
            bug = sFbhBug;
            return sFbhWhat;
        }

        static void FbhUndo()
        {
            if (sFbhSim != null && sFbhBook != null && sFbhBook.Data != null) sFbhSim.ReadBookDataList.Remove(sFbhBook.Data.ID);
            foreach (GameObject g in sFbhMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFbhMade.Clear();
            sFbhSim = null; sFbhShelf = null; sFbhBook = null; sFbhWhat = null; sFbhBug = false;
            sFbhSet = false; sFbhBase = null;
        }
    }
}

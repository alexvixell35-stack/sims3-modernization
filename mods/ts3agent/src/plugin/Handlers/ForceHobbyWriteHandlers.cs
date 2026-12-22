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
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;

namespace Ts3Agent
{
    // Forced repros for docs/8203 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test works by an NPC; their list entries and a skill added for the test are removed.
    public static partial class Handlers
    {
        static void RegisterForceHobbyWrite()
        {
            Dispatcher.Register("novelpartpay_force", delegate (Args a) { return FhwRun(a, 0); });
            Dispatcher.Register("screenplaytitle_force", delegate (Args a) { return FhwRun(a, 1); });
            Dispatcher.Register("bookidclash_force", delegate (Args a) { return FhwRun(a, 2); });
        }

        static readonly string[] kFhwSwitch = { "novelpartpay", "screenplaytitle", "bookidclash" };
        static readonly int[] kFhwWould = { 69080, 69083, 69086 };
        const BindingFlags kFhwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhwBase;
        static bool sFhwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FhwPick(params Sim[] not)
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
        static T FhwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFhwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFhwMade = new List<GameObject>();
        delegate void FhwVoidFn();
        static object FhwGet(object o, Type t, string f) { return t.GetField(f, kFhwAll).GetValue(o); }
        static void FhwSet(object o, Type t, string f, object v) { t.GetField(f, kFhwAll).SetValue(o, v); }
        static Delegate FhwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFhwSim;
        static Computer sFhwPc;
        static bool sFhwBug, sFhwAdded;
        static string sFhwWhat;
        static readonly List<Sim> sFhwNot = new List<Sim>();

        // An NPC with a home who does not write yet gets the skill for the test.
        static void FhwSkill()
        {
            for (int i = 0; i < 40 && (sFhwSim.LotHome == null || sFhwSim.SkillManager.HasElement(SkillNames.Writing)); i++) { sFhwNot.Add(sFhwSim); sFhwSim = FhwPick(sFhwNot.ToArray()); }
            sFhwSim.SkillManager.AddElement(SkillNames.Writing);
            sFhwAdded = true;
        }

        static BookData.BookGenres FhwGenre()
        {
            foreach (BookData.BookGenres g in new BookData.BookGenres[] { BookData.BookGenres.ActionScreenplay, BookData.BookGenres.Fiction }) if (BookData.WrittenBookMaterials.ContainsKey(g)) return g;
            throw new McpException("no written book data");
        }

        static WrittenBookData FhwWork(BookData.BookGenres genre)
        {
            WrittenBookData b = new WrittenBookData();
            b.Title = "ts3fixes test"; b.NumPages = 80; b.Genre = genre; b.PercentComplete = 100f; b.Value = 100;
            return b;
        }

        static object FhwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhwUndo(); sFhwSet = true; FhwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhwSet; FhwUndo(); return r; }
            if (!sFhwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 69088) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhwBase = (int[])c.Clone(); FhwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhwWould[part];
            int would = c[ws] - sFhwBase[ws], fixd = c[ws + 1] - sFhwBase[ws + 1], err = c[ws + 2] - sFhwBase[ws + 2];
            bool bug;
            string detail = FhwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhwSwitch[part];
            sFhwSim = FhwPick();
            switch (sw)
            {
                case "novelpartpay":
                {
                    FhwSkill();
                    break;
                }
                case "bookidclash":
                {
                    FhwSkill();
                    sFhwPc = FhwObj<Computer>("computerCheap", "ComputerCheap");
                    break;
                }
            }
        }

        static void FhwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhwSwitch[part];
            switch (sw)
            {
                case "novelpartpay":
                {
                    Writing w = (Writing)sFhwSim.SkillManager.GetElement(SkillNames.Writing);
                    if (w.WrittenBookDataList == null) w.WrittenBookDataList = new Dictionary<string, WrittenBookData>();
                    WrittenBookData b = FhwWork(BookData.BookGenres.Fiction);
                    b.PercentComplete = 0f;
                    w.CurrentWriting = b;
                    int start = sFhwSim.FamilyFunds;
                    w.PartialWorkPayment();
                    int one = sFhwSim.FamilyFunds - start;
                    if (one <= 0) throw new McpException("novelpartpay_force: a part payment pays nothing");
                    start = sFhwSim.FamilyFunds;
                    float step = 7.3f * (float)b.NumPages / 100f / w.GetWritingRate();  // minutes for 7.3 percent, as at a fast game speed
                    for (int i = 0; i < 13 && b.PercentComplete < 95f; i++) w.UpdateWritingProgress(step);
                    int paid = (sFhwSim.FamilyFunds - start) / one;
                    sFhwBug = paid < 4;
                    sFhwWhat = "part payments for 95 percent of a novel " + paid + " of 4";
                    break;
                }
                case "screenplaytitle":
                {
                    Film f = new Film();
                    f.OwnerDescription = sFhwSim.SimDescription;
                    WrittenBookData p = FhwWork(FhwGenre()), other = FhwWork(p.Genre);
                    p.Author = null; other.Author = null;
                    BookData.BookWrittenDataList[other.Title] = new BookWrittenData(other, false);  // another director's screenplay of the same title
                    f.CurrentScreenplay = p;
                    int before = BookData.BookWrittenDataList.Count;
                    try { f.FinalizeScreenplay(); }
                    catch (ArgumentException) { }  // EA: the key exists already
                    bool done = f.CurrentScreenplay == null && BookData.BookWrittenDataList.Count == before + 1;
                    bool first = f.CreateNewScreenplay("ts3fixes again", p.Genre), again = f.CreateNewScreenplay("ts3fixes again", p.Genre);
                    sFhwBug = !done || !first || !again;
                    sFhwWhat = "screenplay with a taken title finished " + done + ", used title started again " + again;
                    break;
                }
                case "bookidclash":
                {
                    Writing w = (Writing)sFhwSim.SkillManager.GetElement(SkillNames.Writing);
                    if (w.WrittenBookDataList == null) w.WrittenBookDataList = new Dictionary<string, WrittenBookData>();
                    WrittenBookData b = FhwWork(BookData.BookGenres.Fiction), other = FhwWork(BookData.BookGenres.Fiction);
                    other.Author = sFhwSim.FullName;
                    BookData.BookWrittenDataList[other.Title + other.Author] = new BookWrittenData(other, false);  // by a Sim of the same name
                    w.CurrentWriting = b;
                    try { sFhwPc.FinalizeWriting(w); }
                    catch (ArgumentException) { }  // EA: the key exists already
                    sFhwBug = w.CurrentWriting != null;
                    sFhwWhat = "novel with a taken title and author finished " + !sFhwBug;
                    break;
                }
            }
        }

        static string FhwRead(int part, out bool bug)
        {
            bug = sFhwBug;
            return sFhwWhat;
        }

        static void FhwUndo()
        {
            List<string> keys = new List<string>();
            foreach (string k in BookData.BookWrittenDataList.Keys) if (k.StartsWith("ts3fixes ")) keys.Add(k);
            foreach (string k in keys) BookData.BookWrittenDataList.Remove(k);
            foreach (GameObject g in sFhwMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFhwMade.Clear(); sFhwNot.Clear();
            if (sFhwAdded && sFhwSim != null && sFhwSim.SkillManager != null) sFhwSim.SkillManager.RemoveElement(SkillNames.Writing);
            sFhwSim = null; sFhwPc = null; sFhwWhat = null; sFhwBug = false; sFhwAdded = false;
            sFhwSet = false; sFhwBase = null;
        }
    }
}

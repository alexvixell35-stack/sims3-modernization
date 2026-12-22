using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Writers and their unfinished work (docs/10101). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   novelkeepcurrent  [88020-88022] an order to start a book goes on with the unfinished one instead of throwing it away
    //   screenplaynojob   [88023-88025] an order to write a screenplay after the film job is gone does not block the computer
    //   genrecount        [88026-88028] the first book of a genre is judged as the first, not as number minus one
    //   novelgoeson       [88029-88031] a writer who sits down to practise goes on with the open novel
    public static partial class Fixes
    {
        const int kWwkKeep = 88020, kWwkJob = 88023, kWwkGenre = 88026, kWwkOn = 88029;
        const string kWwkText = "Gameplay/Objects/Computer:";
        const BindingFlags kWwkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). WwkDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool WwkTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WwkDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool WwkHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly MethodInfo sWwkQuality = typeof(Writing).GetMethod("SetWritingQuality", kWwkAll);

        static void ApplyWriterWork()
        {
            if (ShortcutOn("novelkeepcurrent"))
            {
                Patch(typeof(Computer), "StartNewWriting", new Type[] { typeof(Writing), typeof(BookData.BookGenres), typeof(Sim) }, typeof(WwkStartHook), "BookHook", "BookOrig");
                Patch(typeof(Computer), "StartNewScreenplay", new Type[] { typeof(Film), typeof(BookData.BookGenres) }, typeof(WwkStartHook), "PlayHook", "PlayOrig");
                Patch(typeof(Writing), "CreateRandomBook", new Type[] { typeof(BookData.BookGenres) }, typeof(WwkStockHook), "StockHook", "StockOrig");
            }
            if (ShortcutOn("screenplaynojob")) Patch(typeof(Computer.WriteScreenplay), "Run", Type.EmptyTypes, typeof(WwkPlayHook), "RunHook", "RunOrig");
            if (ShortcutOn("genrecount") && WwkHave("genrecount", sWwkQuality, "Writing.SetWritingQuality"))
                Patch(typeof(Writing), "SetWritingQuality", new Type[] { typeof(WrittenBookData) }, typeof(WwkGenreHook), "QualityHook", "QualityOrig");
            if (ShortcutOn("novelgoeson")) Patch(typeof(Computer.PracticeWriting), "Run", Type.EmptyTypes, typeof(WwkPracticeHook), "RunHook", "RunOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The work a new order of this kind would throw away; comics and books are two different places.
        internal static WrittenBookData WwkOpen(BookData.BookGenres genre, WrittenBookData book, WrittenBookData comic) { return genre == BookData.BookGenres.Comic ? comic : book; }

        // ---- novelkeepcurrent ----------------------------------------------------------------------------------------------

        // The order in the queue now says what the Sim does: the name and the kind of EA's own "Continue Writing".
        static void WwkRename(Sim s, string key, string title)
        {
            InteractionInstance i = s == null ? null : s.CurrentInteraction;
            if (i == null || !(i is Computer.WriteNovel || i is Computer.WriteComic || i is Computer.WriteScreenplay)) return;
            Type t = i.InteractionDefinition.GetType();
            FieldInfo text = t.GetField("MenuText", kWwkAll), kind = t.GetField("Type", kWwkAll);
            if (text == null || kind == null) return;
            text.SetValue(i.InteractionDefinition, Localization.LocalizeString(kWwkText + key, title));
            kind.SetValue(i.InteractionDefinition, Computer.WritingInteractionType.Continue);
            s.InteractionQueue.FireQueueChanged();
        }

        public class WwkStartHook
        {
            // true: go on writing. EA then writes on what is open.
            public bool BookHook(Writing w, BookData.BookGenres genre, Sim subject)
            {
                try
                {
                    WrittenBookData open = w == null ? null : WwkOpen(genre, w.CurrentWriting, w.CurrentComic);
                    if (open != null && WwkTry("novelkeepcurrent", kWwkKeep))
                    {
                        WwkRename(w.SkillOwner == null ? null : w.SkillOwner.CreatedSim, "ContinueWriting", open.Title);
                        WwkDone(true, kWwkKeep);
                        return true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWwkKeep + 2]++; }
                return BookOrig(w, genre, subject);
            }
            public bool BookOrig(Writing w, BookData.BookGenres genre, Sim subject) { return false; }

            public bool PlayHook(Film film, BookData.BookGenres genre)
            {
                try
                {
                    if (film != null && film.CurrentScreenplay != null && WwkTry("novelkeepcurrent", kWwkKeep))
                    {
                        WwkRename(film.OwnerDescription == null ? null : film.OwnerDescription.CreatedSim, "ContinueScreenplay", film.CurrentScreenplay.Title);
                        WwkDone(true, kWwkKeep);
                        return true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWwkKeep + 2]++; }
                return PlayOrig(film, genre);
            }
            public bool PlayOrig(Film film, BookData.BookGenres genre) { return false; }
        }

        // The consignment shops stock a finished book by a Sim of the town: EA makes it in the place of the open one.
        public class WwkStockHook
        {
            public BookData StockHook(BookData.BookGenres genre)
            {
                Writing w = (Writing)(object)this;
                WrittenBookData open = w.CurrentWriting;
                BookData made = StockOrig(genre);
                try
                {
                    if (open != null && w.CurrentWriting != open && WwkTry("novelkeepcurrent", kWwkKeep)) { w.CurrentWriting = open; WwkDone(true, kWwkKeep); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWwkKeep + 2]++; }
                return made;
            }
            public BookData StockOrig(BookData.BookGenres genre) { return null; }
        }

        // ---- screenplaynojob -------------------------------------------------------------------------------------------------

        public class WwkPlayHook
        {
            public bool RunHook()
            {
                try
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    if (s != null && !(s.OccupationAsCareer is Film) && WwkTry("screenplaynojob", kWwkJob)) { WwkDone(true, kWwkJob); return false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWwkJob + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- genrecount --------------------------------------------------------------------------------------------------------

        public class WwkGenreHook
        {
            public void QualityHook(WrittenBookData done)
            {
                Dictionary<BookData.BookGenres, int> count = null;
                int was = 0;
                bool had = false;
                try
                {
                    Writing w = (Writing)(object)this;
                    // EA asks for the books before this one and takes one off, but this one is only counted later
                    if (done != null && WwkTry("genrecount", kWwkGenre))
                    {
                        if (w.WrittenBookGenreCount == null) w.WrittenBookGenreCount = new Dictionary<BookData.BookGenres, int>();
                        count = w.WrittenBookGenreCount;
                        had = count.TryGetValue(done.Genre, out was);
                        count[done.Genre] = was + 1;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWwkGenre + 2]++; }
                try { QualityOrig(done); }
                finally
                {
                    if (count != null)
                    {
                        if (had) count[done.Genre] = was; else count.Remove(done.Genre);
                        WwkDone(true, kWwkGenre);
                    }
                }
            }
            public void QualityOrig(WrittenBookData done) { }
        }

        // ---- novelgoeson -------------------------------------------------------------------------------------------------------

        // EA's own menu entry "Continue Writing", at the same computer and with the rank of the action it stands for.
        static InteractionInstance WwkContinue(Sim s, Computer c, InteractionPriority rank)
        {
            List<InteractionObjectPair> menu = new List<InteractionObjectPair>();
            new InteractionObjectPair(Computer.WriteNovel.Singleton, c).AddInteractions(s, menu);
            if (menu.Count != 1) return null;  // one entry: there is an open work
            return menu[0].InteractionDefinition.CreateInstance(c, s, rank, false, true);
        }

        public class WwkPracticeHook
        {
            public bool RunHook()
            {
                try
                {
                    Computer.PracticeWriting i = (Computer.PracticeWriting)(object)this;
                    Writing w = !i.Autonomous || i.Actor == null ? null : i.Actor.SkillManager.GetSkill<Writing>(SkillNames.Writing);
                    if (w != null && w.CurrentWriting != null)
                    {
                        InteractionInstance on = WwkContinue(i.Actor, i.Target, i.GetPriority());
                        if (on != null && WwkTry("novelgoeson", kWwkOn))
                        {
                            bool ok = i.Actor.InteractionQueue.PushAsContinuation(on, false);
                            WwkDone(ok, kWwkOn);
                            if (ok) return true;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWwkOn + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }
    }
}

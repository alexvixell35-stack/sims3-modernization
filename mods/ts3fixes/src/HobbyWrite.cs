using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Novels, comics and screenplays (docs/8203). Three switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   novelpartpay     [69080-69082] each part payment for a novel is paid, also when a writing step jumps over its mark
    //   screenplaytitle  [69083-69085] a screenplay with a title that is taken can be finished, and a used title can be started again
    //   bookidclash      [69086-69088] a novel or comic with a title and author that exist already can be finished
    public static partial class Fixes
    {
        const int kHwrPay = 69080, kHwrPlay = 69083, kHwrBook = 69086;
        const BindingFlags kHwrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HwrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HwrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HwrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HwrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sHwrEvery = typeof(Writing).GetField("kPartialWorkSubmitEveryXPercent", kHwrAll);

        static void ApplyHobbyWrite()
        {
            if (ShortcutOn("novelpartpay") && HwrHave("novelpartpay", sHwrEvery, "Writing.kPartialWorkSubmitEveryXPercent"))
                Patch(typeof(Writing), "UpdateWritingProgress", new Type[] { typeof(float) }, typeof(HwrPayHook), "StepHook", "StepOrig");
            if (ShortcutOn("screenplaytitle")
                && Patch(typeof(Film), "FinalizeScreenplay", Type.EmptyTypes, typeof(HwrPlayHook), "DoneHook", "DoneOrig"))
                Patch(typeof(Film), "CreateNewScreenplay", new Type[] { typeof(string), typeof(BookData.BookGenres) }, typeof(HwrPlayHook), "NewHook", "NewOrig");
            if (ShortcutOn("bookidclash")
                && Patch(typeof(Computer), "FinalizeWriting", new Type[] { typeof(Writing) }, typeof(HwrBookHook), "NovelHook", "NovelOrig"))
                Patch(typeof(Computer), "FinalizeComic", new Type[] { typeof(Writing) }, typeof(HwrBookHook), "ComicHook", "ComicOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // How many payment marks (every, 2 * every, ... below 100) lie in this step without EA paying them? EA pays only when the step
        // ends inside the one percent after a mark.
        internal static int HwrMissed(float before, float after, float every)
        {
            if (every < 1f) return 0;
            if (after > 100f) after = 100f;
            int missed = 0;
            for (float m = every; m < 100f; m += every) if (before < m && after >= m && !((int)after == (int)m && after > 1f)) missed++;
            return missed;
        }

        internal delegate bool HwrTakenFn(string title);

        // EA's own numbering for a title that is taken: "Title 2", "Title 3"...
        internal static string HwrFree(string title, HwrTakenFn taken)
        {
            if (!taken(title)) return title;
            int n = 2;
            while (taken(title + " " + n)) n++;
            return title + " " + n;
        }

        // ---- novelpartpay -------------------------------------------------------------------------------------------------

        public class HwrPayHook
        {
            public bool StepHook(float deltaTime)
            {
                Writing w = (Writing)(object)this;
                WrittenBookData b = w.CurrentWriting;
                int missed = 0;
                try
                {
                    if (b != null && b.NumPages > 0 && b.Genre != BookData.BookGenres.Article)  // articles have no part payments
                        missed = HwrMissed(b.PercentComplete, b.PercentComplete + w.GetWritingRate() * deltaTime * 100f / (float)b.NumPages, Convert.ToSingle(sHwrEvery.GetValue(null)));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHwrPay + 2]++; }
                bool r = StepOrig(deltaTime);
                if (missed == 0) return r;
                try
                {
                    if (!HwrTry("novelpartpay", kHwrPay)) return r;
                    for (int i = 0; i < missed; i++) w.PartialWorkPayment();
                    HwrDone(true, kHwrPay);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHwrPay + 2]++; }
                return r;
            }
            public bool StepOrig(float deltaTime) { return false; }
        }

        // ---- screenplaytitle ----------------------------------------------------------------------------------------------

        // The town-wide list of written books is keyed by title and author, and Add throws on a key it has.
        static bool HwrTaken(string title, string author) { return BookData.BookWrittenDataList.ContainsKey(title + author); }

        public class HwrPlayHook
        {
            public void DoneHook()
            {
                Film f = (Film)(object)this;
                WrittenBookData p = f.CurrentScreenplay;
                bool acted = false;
                try
                {
                    Sim s = f.OwnerSim;
                    bool clash = p != null && HwrTaken(p.Title, p.Author);  // EA would throw
                    if (p != null && ShortcutOn("screenplaytitle"))
                    {
                        if (s != null && string.IsNullOrEmpty(p.Author)) p.Author = s.FullName;  // as for every novel
                        acted = clash || HwrTaken(p.Title, p.Author);
                        p.Title = HwrFree(p.Title, delegate (string t) { return HwrTaken(t, p.Author); });
                    }
                    else if (clash) PatchCounters()[kHwrPlay]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHwrPlay + 2]++; }
                DoneOrig();
                if (acted) HwrDone(f.CurrentScreenplay == null && HwrTaken(p.Title, p.Author), kHwrPlay);
            }
            public void DoneOrig() { }

            public bool NewHook(string title, BookData.BookGenres genre)
            {
                Film f = (Film)(object)this;
                // EA refuses a title this Sim used before, scrapped ones too, and the computer goes off without a word
                bool used = title != null && f.ScreenplaysWritten != null && f.ScreenplaysWritten.ContainsKey(title) && HwrTry("screenplaytitle", kHwrPlay);
                if (used) title = HwrFree(title, delegate (string t) { return f.ScreenplaysWritten.ContainsKey(t); });
                bool r = NewOrig(title, genre);
                if (used) HwrDone(r, kHwrPlay);
                return r;
            }
            public bool NewOrig(string title, BookData.BookGenres genre) { return false; }
        }

        // ---- bookidclash --------------------------------------------------------------------------------------------------

        // Before EA files the finished work: a free title when title and author are taken. Two Sims of one name, or a novel and a comic
        // that were begun with the same title.
        static bool HwrClears(Writing w, WrittenBookData b)
        {
            try
            {
                if (w == null || b == null || b.Title == null || w.SkillOwner == null) return false;
                string author = w.SkillOwner.FullName;
                HwrTakenFn taken = delegate (string t) { return HwrTaken(t, author) || w.WrittenBookDataList != null && w.WrittenBookDataList.ContainsKey(t); };
                if (!taken(b.Title) || !HwrTry("bookidclash", kHwrBook)) return false;
                b.Title = HwrFree(b.Title, taken);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHwrBook + 2]++; }
            return false;
        }

        public class HwrBookHook
        {
            public void NovelHook(Writing writingSkill)
            {
                bool acted = HwrClears(writingSkill, writingSkill != null ? writingSkill.CurrentWriting : null);
                NovelOrig(writingSkill);
                if (acted) HwrDone(writingSkill.CurrentWriting == null, kHwrBook);
            }
            public void NovelOrig(Writing writingSkill) { }
            public void ComicHook(Writing writingSkill)
            {
                bool acted = HwrClears(writingSkill, writingSkill != null ? writingSkill.CurrentComic : null);
                ComicOrig(writingSkill);
                if (acted) HwrDone(writingSkill.CurrentComic == null, kHwrBook);
            }
            public void ComicOrig(Writing writingSkill) { }
        }
    }
}

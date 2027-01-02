using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of HairSlices.cs (docs/12772). Makes no Sims. "force" takes the lists it needs out of EA's store, asks EA's own (hooked) methods for them again, and then puts
    // the store back as it was. It runs in a task of its own, because it sleeps: ask again until the answer is there. A second task counts the pictures meanwhile.
    public static partial class Fixes
    {
        delegate CASPart[] BhsWholeFn(CASAgeGenderFlags who, BodyTypes type, uint category);
        delegate CASPart[] BhsSliceFn(CASAgeGenderFlags who, BodyTypes type, uint category, uint ms);

        static readonly uint[] kBhsCats = { (uint)OutfitCategories.Everyday, (uint)OutfitCategories.Formalwear, (uint)OutfitCategories.Sleepwear, (uint)OutfitCategories.Swimwear, (uint)OutfitCategories.Athletic, (uint)OutfitCategories.Career };
        static readonly List<object> sBhsTaken = new List<object>(), sBhsWas = new List<object>();  // keys the check took out, and the list EA had there (or null)
        // Twelve kinds of parts that one birthday may have to replace. The other steps use one or two.
        static readonly BodyTypes[] kBhsWorn = { BodyTypes.Hair, BodyTypes.FullBody, BodyTypes.UpperBody, BodyTypes.LowerBody, BodyTypes.Shoes, BodyTypes.Socks, BodyTypes.Gloves, BodyTypes.Glasses, BodyTypes.Necklace, BodyTypes.Earrings, BodyTypes.Bracelet, BodyTypes.Ring };
        static bool sBhsBusy, sBhsTicking;
        static string sBhsSaid = "", sBhsAsked = "", sBhsPick = "";
        static StopWatch sBhsClock;
        static uint sBhsLast, sBhsLongest, sBhsFirstMs, sBhsMoreMs, sBhsEaMs, sBhsEaLongest, sBhsBest, sBhsRound1, sBhsRound2;
        static int sBhsTicks, sBhsFirstSleeps, sBhsMoreSleeps, sBhsLists, sBhsPartCount, sBhsWrong, sBhsBack, sBhsThrew, sBhsLeft, sBhsStill;
        static CASPart[] sBhsOne, sBhsTwo;

        const CASAgeGenderFlags kBhsGirl = CASAgeGenderFlags.Teen | CASAgeGenderFlags.Female | CASAgeGenderFlags.Human, kBhsBoy = CASAgeGenderFlags.Teen | CASAgeGenderFlags.Male | CASAgeGenderFlags.Human;

        static MethodInfo BhsMethod(bool slices)
        {
            Type[] a = slices ? new Type[] { typeof(CASAgeGenderFlags), typeof(BodyTypes), typeof(uint), typeof(uint) } : new Type[] { typeof(CASAgeGenderFlags), typeof(BodyTypes), typeof(uint) };
            return typeof(OutfitUtils).GetMethod("GetCachedParts", kStaticAll, null, a, null);
        }
        static CASPart[] BhsWhole(CASAgeGenderFlags who, BodyTypes type, uint category) { return ((BhsWholeFn)Bind(typeof(BhsWholeFn), null, BhsMethod(false)))(who, type, category); }
        static CASPart[] BhsSlice(CASAgeGenderFlags who, BodyTypes type, uint category, uint ms) { return ((BhsSliceFn)Bind(typeof(BhsSliceFn), null, BhsMethod(true)))(who, type, category, ms); }

        // Takes one list out of EA's store, so that the next question is a new one.
        static void BhsTake(CASAgeGenderFlags who, BodyTypes type, uint category)
        {
            object key = BhsKey(who, type, category);
            IDictionary d = BhsStore();
            if (!sBhsTaken.Contains(key)) { sBhsTaken.Add(key); sBhsWas.Add(d.Contains(key) ? d[key] : null); }
            d.Remove(key);
        }

        static void BhsPutBack()
        {
            IDictionary d = BhsStore();
            for (int i = 0; i < sBhsTaken.Count; i++)
                if (sBhsWas[i] == null) d.Remove(sBhsTaken[i]); else d[sBhsTaken[i]] = sBhsWas[i];
            sBhsTaken.Clear();
            sBhsWas.Clear();
            BhsForget(0, 0u);
        }

        // One tick per picture. The longest time between two ticks is the longest stretch in which nothing else could run.
        static void BhsTicker()
        {
            sBhsLast = sBhsClock.GetElapsedTime();
            while (sBhsTicking)
            {
                uint now = sBhsClock.GetElapsedTime();
                if (now - sBhsLast > sBhsLongest) sBhsLongest = now - sBhsLast;
                sBhsLast = now;
                sBhsTicks++;
                Simulator.Sleep(0u);
            }
        }

        // EA's own walk in one go, in this same run: what the times of the hooked method are measured against. The first one is not timed, because it may still load the parts.
        static void BhsEaWalk()
        {
            BhsTake(kBhsGirl, BodyTypes.Hair, kBhsCats[0]);
            BhsHook.WholeOrig(kBhsGirl, BodyTypes.Hair, kBhsCats[0]);
            Simulator.Sleep(0u);
            Simulator.Sleep(0u);
            sBhsLongest = 0;
            BhsTake(kBhsGirl, BodyTypes.Hair, kBhsCats[0]);
            uint t = sBhsClock.GetElapsedTime();
            BhsHook.WholeOrig(kBhsGirl, BodyTypes.Hair, kBhsCats[0]);
            sBhsEaMs = sBhsClock.GetElapsedTime() - t;
            Simulator.Sleep(0u);
            Simulator.Sleep(0u);
            sBhsEaLongest = sBhsLongest;
        }

        // Six new lists of the same hair through the hooked method.
        static void BhsSix()
        {
            sBhsFirstMs = sBhsMoreMs = 0;
            sBhsFirstSleeps = sBhsMoreSleeps = 0;
            for (int i = 0; i < kBhsCats.Length; i++) BhsTake(kBhsGirl, BodyTypes.Hair, kBhsCats[i]);
            BhsTake(kBhsGirl, BodyTypes.Hair, 0u);
            Simulator.Sleep(0u);
            sBhsLongest = 0;
            for (int i = 0; i < kBhsCats.Length; i++) { BhsTime(i); Simulator.Sleep(0u); }
            Simulator.Sleep(0u);
            if (sBhsLongest < sBhsBest) sBhsBest = sBhsLongest;
        }

        // A birthday with many kinds of parts to replace, in the game's order: all kinds for one outfit category, then all again for the next. The second round must not walk again.
        static void BhsManyKinds()
        {
            for (int i = 0; i < kBhsWorn.Length; i++)
            {
                BhsTake(kBhsBoy, kBhsWorn[i], 0u);
                BhsTake(kBhsBoy, kBhsWorn[i], kBhsCats[0]);
                BhsTake(kBhsBoy, kBhsWorn[i], kBhsCats[1]);
            }
            sBhsRound1 = BhsRound(kBhsCats[0]);
            for (int i = 0; i < kBhsWorn.Length; i++) if (BhsHas(kBhsBoy, kBhsWorn[i], 0u)) sBhsStill++;
            sBhsRound2 = BhsRound(kBhsCats[1]);
        }
        static uint BhsRound(uint category)
        {
            uint ms = 0;
            for (int i = 0; i < kBhsWorn.Length; i++)
            {
                uint t = sBhsClock.GetElapsedTime();
                BhsWhole(kBhsBoy, kBhsWorn[i], category);
                ms += sBhsClock.GetElapsedTime() - t;
                Simulator.Sleep(0u);
            }
            return ms;
        }

        static void BhsTime(int i)
        {
            uint t = sBhsClock.GetElapsedTime();
            int n = sBhsTicks;
            BhsWhole(kBhsGirl, BodyTypes.Hair, kBhsCats[i]);
            t = sBhsClock.GetElapsedTime() - t;
            n = sBhsTicks - n;
            if (i == 0) { sBhsFirstMs = t; sBhsFirstSleeps = n; } else { sBhsMoreMs += t; sBhsMoreSleeps += n; }
        }

        // The hooked method's answer to a new question against EA's own walk, part by part.
        static void BhsCompare(CASAgeGenderFlags who, BodyTypes type, uint category)
        {
            BhsTake(who, type, category);
            CASPart[] ours = BhsWhole(who, type, category);
            BhsTake(who, type, category);
            CASPart[] ea = BhsHook.WholeOrig(who, type, category);
            bool same = ours != null && ea != null && ours.Length == ea.Length;
            for (int i = 0; same && i < ea.Length; i++)
                same = ours[i].Key == ea[i].Key && ours[i].CategoryFlags == ea[i].CategoryFlags && ours[i].AgeGenderSpecies == ea[i].AgeGenderSpecies && ours[i].BodyType == ea[i].BodyType && ours[i].ParentKey == ea[i].ParentKey;
            sBhsLists++;
            if (ea != null) sBhsPartCount += ea.Length;
            if (!same) sBhsWrong++;
        }

        static void BhsCompareAll()
        {
            for (int age = 0; age < 3; age++)
                for (int girl = 0; girl < 2; girl++)
                    for (int i = 0; i < kBhsCats.Length; i++)
                    {
                        BhsCompare((age == 0 ? CASAgeGenderFlags.Child : age == 1 ? CASAgeGenderFlags.Teen : CASAgeGenderFlags.Elder) | (girl == 1 ? CASAgeGenderFlags.Female : CASAgeGenderFlags.Male) | CASAgeGenderFlags.Human, BodyTypes.Hair, kBhsCats[i]);
                        Simulator.Sleep(0u);
                    }
            for (int i = 0; i < kBhsCats.Length; i++)
            {
                BhsCompare(kBhsGirl, BodyTypes.UpperBody, kBhsCats[i] | 0x200000u);
                Simulator.Sleep(0u);
            }
        }

        // Two tasks that ask for the same new list.
        static void BhsRacer(bool first)
        {
            try
            {
                CASPart[] r = BhsSlice(kBhsBoy, BodyTypes.Hair, kBhsCats[0], 1u);
                if (first) sBhsOne = r; else sBhsTwo = r;
                sBhsBack++;
            }
            catch (ArgumentException) { sBhsThrew++; }
            finally { sBhsLeft--; }
        }

        static void BhsRace()
        {
            sBhsBack = sBhsThrew = 0;
            sBhsOne = sBhsTwo = null;
            sBhsLeft = 2;
            BhsTake(kBhsBoy, BodyTypes.Hair, kBhsCats[0]);
            Simulator.AddObject(new LoopTask(delegate { BhsRacer(true); }));
            Simulator.AddObject(new LoopTask(delegate { BhsRacer(false); }));
            for (int i = 0; i < 3000 && sBhsLeft > 0; i++) Simulator.Sleep(0u);
        }

        // EA's own caller, which picks at random: a boy's hair for a girl. Noted only, because a town may have a hair of its own for it.
        static void BhsRandom()
        {
            BhsTake(kBhsBoy, BodyTypes.Hair, kBhsCats[0]);
            BhsTake(kBhsGirl, BodyTypes.Hair, kBhsCats[0] | 0x200000u);
            CASPart[] boys = BhsWhole(kBhsBoy, BodyTypes.Hair, kBhsCats[0]), girls = BhsWhole(kBhsGirl, BodyTypes.Hair, kBhsCats[0] | 0x200000u);
            CASPart from = new CASPart();
            bool found = false;
            for (int i = 0; i < boys.Length && !found; i++)
                if ((boys[i].AgeGenderSpecies & CASAgeGenderFlags.Female) == 0) { from = boys[i]; found = true; }
            if (!found) { sBhsPick = "no hair for boys only"; return; }
            SimBuilder b = new SimBuilder();
            try
            {
                b.Species = CASAgeGenderFlags.Human;
                b.Age = CASAgeGenderFlags.Teen;
                b.Gender = CASAgeGenderFlags.Female;
                CASPart to = OutfitUtils.FindReplacementPartForGender(b, OutfitCategories.Everyday, from, null);
                sBhsPick = "not in the list";
                for (int i = 0; i < girls.Length; i++) if (girls[i].Key == to.Key) sBhsPick = "in the list";
            }
            finally { b.Dispose(); }
        }

        static void BhsForce()
        {
            sBhsLongest = sBhsRound1 = sBhsRound2 = 0;
            sBhsBest = uint.MaxValue;
            sBhsTicks = sBhsStill = sBhsLists = sBhsPartCount = sBhsWrong = 0;
            sBhsPick = "";
            BhsForget(0, 0u);
            sBhsClock = StopWatch.Create(StopWatch.TickStyles.Milliseconds);
            sBhsClock.Start();
            sBhsTicking = true;
            Simulator.AddObject(new LoopTask(BhsTicker));
            Simulator.Sleep(0u);
            Simulator.Sleep(0u);
            BhsEaWalk();
            // With the fix up to three times, and the best counts: something else in the town may hold up a picture once, a piece of the walk that cannot be split does it every time.
            for (int i = 0; i < (ShortcutOn("hairslices") ? 3 : 1) && sBhsBest * 2 > sBhsEaLongest; i++) BhsSix();
            sBhsTicking = false;
            Simulator.Sleep(0u);
            if (ShortcutOn("hairslices")) BhsManyKinds();
            BhsRandom();
            BhsCompareAll();
            BhsRace();
        }

        static string BhsSay()
        {
            bool race = sBhsLeft == 0 && sBhsBack + sBhsThrew == 2;
            bool equal = sBhsOne != null && sBhsTwo != null && sBhsOne.Length == sBhsTwo.Length && sBhsOne.Length > 0;
            bool slow = sBhsFirstSleeps == 0 && sBhsMoreSleeps == 0 && sBhsMoreMs > sBhsEaMs * 2;
            bool quick = sBhsFirstSleeps > 0 && sBhsMoreMs * 2 < sBhsEaMs && sBhsBest * 2 <= sBhsEaLongest, kept = sBhsStill == kBhsWorn.Length && sBhsRound2 * 2 < sBhsRound1;
            string s = "the game's own walk " + sBhsEaMs + " ms, longest time without a picture " + sBhsEaLongest + " ms; 6 outfit categories: first list " + sBhsFirstMs + " ms with " + sBhsFirstSleeps + " pauses, the other five " + sBhsMoreMs + " ms with " + sBhsMoreSleeps + " pauses, longest time without a picture " + sBhsBest
                + " ms; 12 kinds of parts: lists kept " + sBhsStill + ", first round " + sBhsRound1 + " ms, second round " + sBhsRound2 + " ms; " + sBhsLists + " lists with " + sBhsPartCount + " parts compared with the game's own walk, different " + sBhsWrong + "; the game's random pick " + sBhsPick
                + "; two tasks for one list: back " + sBhsBack + ", threw " + sBhsThrew + ", equal " + equal + "; verdict: ";
            if (sBhsPartCount == 0 || sBhsTicks == 0 || !race) return s + "SETUP (no parts, no ticks or the two tasks did not end)";
            if (sBhsEaMs < 40) return s + "SETUP (the walk is too short here to measure)";
            if (sBhsWrong > 0) return s + "WRONG";
            if (slow) return s + (sBhsThrew == 1 ? "BROKEN" : "SETUP (the two tasks did not meet)");
            if (quick && kept && sBhsThrew == 0 && equal) return s + (PatchCounters()[kBhs + 3] > 0 ? "FIXED" : "SETUP (the two tasks did not meet)");
            return s + "WRONG";
        }

        public static object HairSlicesCheck(string what)
        {
            bool on = ShortcutOn("hairslices");
            string head = "hairslices " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            if (sBhsBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + kBhs + "=" + c[kBhs] + ", done " + (kBhs + 1) + "=" + c[kBhs + 1] + ", errors " + (kBhs + 2) + "=" + c[kBhs + 2];
                DiagLine(line);
                return line;
            }
            if (what == "clean") { sBhsTicking = false; BhsPutBack(); sBhsSaid = ""; return head + "the game's lists are back as they were, failed 0"; }
            if (what != "force") return head + "unknown word; verdict: SETUP";
            if (sBhsSaid.Length > 0 && sBhsAsked == key) return head + sBhsSaid;
            sBhsBusy = true;
            Simulator.AddObject(new LoopTask(delegate { BhsRun(head, key); }));
            return head + "running";
        }

        static void BhsRun(string head, string key)
        {
            try
            {
                for (int i = 0; i < 10; i++) PatchCounters()[kBhs + i] = 0;
                BhsForce();
                sBhsSaid = BhsSay();
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { sBhsSaid = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: SETUP"; }
            finally
            {
                sBhsTicking = false;
                BhsPutBack();
                sBhsAsked = key;
                sBhsBusy = false;
            }
            DiagLine(head + sBhsSaid);
        }
    }
}

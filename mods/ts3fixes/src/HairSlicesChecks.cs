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
    // Harness check of HairSlices.cs (docs/12772). Makes one Sim description without a home and throws it away again. "force" takes the lists it needs out of EA's store, asks EA's own (hooked) methods for them again, and then puts
    // the store back as it was. It runs in a task of its own, because it sleeps: ask again until the answer is there. A second task counts the pictures meanwhile.
    public static partial class Fixes
    {
        delegate CASPart[] BhsWholeFn(CASAgeGenderFlags who, BodyTypes type, uint category);
        delegate CASPart[] BhsSliceFn(CASAgeGenderFlags who, BodyTypes type, uint category, uint ms);

        static readonly uint[] kBhsCats = { (uint)OutfitCategories.Everyday, (uint)OutfitCategories.Formalwear, (uint)OutfitCategories.Sleepwear, (uint)OutfitCategories.Swimwear, (uint)OutfitCategories.Athletic, (uint)OutfitCategories.Career };
        static readonly List<object> sBhsTaken = new List<object>(), sBhsWas = new List<object>();  // keys the check took out, and the list EA had there (or null)
        // Twelve kinds of parts that one birthday may have to replace.
        static readonly BodyTypes[] kBhsWorn = { BodyTypes.Hair, BodyTypes.FullBody, BodyTypes.UpperBody, BodyTypes.LowerBody, BodyTypes.Shoes, BodyTypes.Socks, BodyTypes.Gloves, BodyTypes.Glasses, BodyTypes.Necklace, BodyTypes.Earrings, BodyTypes.Bracelet, BodyTypes.Ring };
        static bool sBhsBusy, sBhsTicking;
        static string sBhsSaid = "", sBhsAsked = "", sBhsPick = "", sBhsReal = "";
        static StopWatch sBhsClock;
        static uint sBhsLast, sBhsLongest, sBhsEaNew, sBhsEaMs, sBhsEaLongest, sBhsBest, sBhsRound1, sBhsRound2;
        static int sBhsTicks, sBhsPauses1, sBhsPauses2, sBhsLists, sBhsPartCount, sBhsWrong, sBhsBack, sBhsThrew, sBhsLeft, sBhsStill;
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
            BhsForget(0, 0u);  // first our own lists, so that one EA had for "any category" comes back after it
            IDictionary d = BhsStore();
            for (int i = 0; i < sBhsTaken.Count; i++)
                if (sBhsWas[i] == null) d.Remove(sBhsTaken[i]); else d[sBhsTaken[i]] = sBhsWas[i];
            sBhsTaken.Clear();
            sBhsWas.Clear();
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

        // Takes the lists of the twelve kinds out of the store: two outfit categories, and "any category".
        static void BhsTakeWorn()
        {
            for (int i = 0; i < kBhsWorn.Length; i++)
            {
                BhsTake(kBhsBoy, kBhsWorn[i], 0u);
                BhsTake(kBhsBoy, kBhsWorn[i], kBhsCats[0]);
                BhsTake(kBhsBoy, kBhsWorn[i], kBhsCats[1]);
            }
        }

        // One outfit of a birthday, in the game's order: all kinds of parts for one outfit category, with no pause of our own in between, like OutfitUtils.MakePartsAgeAppropriate.
        static uint BhsRound(uint category, bool ea)
        {
            uint t = sBhsClock.GetElapsedTime();
            for (int i = 0; i < kBhsWorn.Length; i++)
                if (ea) BhsHook.WholeOrig(kBhsBoy, kBhsWorn[i], category); else BhsWhole(kBhsBoy, kBhsWorn[i], category);
            return sBhsClock.GetElapsedTime() - t;
        }

        // What the game itself needs for one outfit, in this same run. Done twice, and the second time counts. The first time is only a cold reading of the
        // parts when nothing in this game has searched before (every walk reads all parts, whatever it looks for), so never in the second arm; the same number twice proves nothing about a cold reading.
        static void BhsEaOutfit()
        {
            BhsTakeWorn();
            sBhsEaNew = BhsRound(kBhsCats[0], true);
            BhsTakeWorn();
            Simulator.Sleep(0u);
            Simulator.Sleep(0u);
            sBhsLongest = 0;
            sBhsEaMs = BhsRound(kBhsCats[0], true);
            Simulator.Sleep(0u);
            Simulator.Sleep(0u);
            sBhsEaLongest = sBhsLongest;
        }

        // Two outfits through the hooked method. The second must not walk again.
        static void BhsTwoOutfits()
        {
            BhsTakeWorn();
            Simulator.Sleep(0u);
            Simulator.Sleep(0u);
            sBhsLongest = 0;
            sBhsStill = 0;
            int n = sBhsTicks;
            sBhsRound1 = BhsRound(kBhsCats[0], false);
            sBhsPauses1 = sBhsTicks - n;
            for (int i = 0; i < kBhsWorn.Length; i++) if (BhsHas(kBhsBoy, kBhsWorn[i], 0u)) sBhsStill++;
            Simulator.Sleep(0u);
            n = sBhsTicks;
            sBhsRound2 = BhsRound(kBhsCats[1], false);
            sBhsPauses2 = sBhsTicks - n;
            Simulator.Sleep(0u);
            Simulator.Sleep(0u);
            if (sBhsLongest < sBhsBest) sBhsBest = sBhsLongest;
        }

        // The game's own step for a birthday, with a girl of our own who turns from child to teen. Noted only: how many kinds do not fit depends on the clothes she got.
        static void BhsBirthday()
        {
            SimDescription d = null;
            SimBuilder b = null;
            sBhsReal = "not done";
            try
            {
                d = Genetics.MakeSim(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Formalwear);
                if (d == null || d.GetOutfit(OutfitCategories.Everyday, 0) == null || d.GetOutfit(OutfitCategories.Formalwear, 0) == null) { sBhsReal = "no girl with two outfits"; return; }
                b = new SimBuilder();
                sBhsReal = BhsAgeOutfit(b, d, OutfitCategories.Everyday);
                sBhsReal += ", then " + BhsAgeOutfit(b, d, OutfitCategories.Formalwear);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { sBhsReal += ", failed: " + ex.GetType().Name + " " + ex.Message; }
            finally
            {
                if (b != null) b.Dispose();
                if (d != null) d.Dispose();
            }
        }

        static string BhsAgeOutfit(SimBuilder b, SimDescription d, OutfitCategories category)
        {
            BhsGirlLists((uint)category, true);
            b.Clear();
            OutfitUtils.SetOutfit(b, d.GetOutfit(category, 0), null);
            b.Age = CASAgeGenderFlags.Teen;
            Simulator.Sleep(0u);
            Simulator.Sleep(0u);
            sBhsLongest = 0;
            int n = sBhsTicks;
            uint t = sBhsClock.GetElapsedTime();
            OutfitUtils.MakeAgeAppropriate(b, category, d);
            t = sBhsClock.GetElapsedTime() - t;
            n = sBhsTicks - n;
            Simulator.Sleep(0u);
            Simulator.Sleep(0u);
            return category + " " + BhsGirlLists((uint)category, false) + " new lists, " + t + " ms with " + n + " pauses, longest time without a picture " + sBhsLongest + " ms";
        }

        // Takes the teenage girl's lists for this category out of the store, or counts those that are there now. Those that are new then are noted without an old list, so that BhsPutBack removes them.
        static int BhsGirlLists(uint category, bool take)
        {
            int n = 0;
            for (int type = 1; type < 64; type++)
                for (int k = 0; k < 2; k++)
                {
                    uint c = k == 0 ? category : category | 0x200000u;
                    if (!BhsHas(kBhsGirl, (BodyTypes)type, c)) continue;
                    if (take) BhsTake(kBhsGirl, (BodyTypes)type, c);
                    else if (!sBhsTaken.Contains(BhsKey(kBhsGirl, (BodyTypes)type, c))) { sBhsTaken.Add(BhsKey(kBhsGirl, (BodyTypes)type, c)); sBhsWas.Add(null); }
                    n++;
                }
            return n;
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
            sBhsLongest = 0;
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
            BhsEaOutfit();
            // With the fix up to three times, and the best counts: something else in the town may hold up a picture once, walks without a pause between them do it every time.
            for (int i = 0; i < (ShortcutOn("hairslices") ? 3 : 1) && sBhsBest * 2 > sBhsEaLongest; i++) BhsTwoOutfits();
            BhsForget(0, 0u);
            BhsBirthday();
            sBhsTicking = false;
            Simulator.Sleep(0u);
            BhsRandom();
            BhsCompareAll();
            BhsRace();
        }

        static string BhsSay()
        {
            bool race = sBhsLeft == 0 && sBhsBack + sBhsThrew == 2;
            bool equal = sBhsOne != null && sBhsTwo != null && sBhsOne.Length == sBhsTwo.Length && sBhsOne.Length > 0;
            bool slow = sBhsPauses1 == 0 && sBhsPauses2 == 0 && sBhsRound1 * 2 > sBhsEaMs && sBhsRound2 * 2 > sBhsEaMs;
            bool quick = sBhsPauses1 >= kBhsWorn.Length - 2 && sBhsBest * 2 <= sBhsEaLongest, kept = sBhsStill == kBhsWorn.Length && sBhsRound2 * 2 < sBhsEaMs;
            string s = "the game itself, one outfit with 12 kinds of parts: first time " + sBhsEaNew + " ms, again " + sBhsEaMs + " ms, longest time without a picture " + sBhsEaLongest + " ms; through the hook: first outfit " + sBhsRound1 + " ms with " + sBhsPauses1 + " pauses, second outfit " + sBhsRound2 + " ms with " + sBhsPauses2 + " pauses, longest time without a picture " + sBhsBest
                + " ms, lists kept " + sBhsStill + "; a child's birthday: " + sBhsReal + "; " + sBhsLists + " lists with " + sBhsPartCount + " parts compared with the game's own walk, different " + sBhsWrong + "; the game's random pick " + sBhsPick
                + "; two tasks for one list: back " + sBhsBack + ", threw " + sBhsThrew + ", equal " + equal + "; verdict: ";
            if (sBhsPartCount == 0 || sBhsTicks == 0 || !race) return s + "SETUP (no parts, no ticks or the two tasks did not end)";
            if (sBhsEaMs < 40) return s + "SETUP (the walks of one outfit are too short here to measure)";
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
            if (what == "clean") { sBhsTicking = false; BhsPutBack(); sBhsSaid = ""; return head + "the game's lists that the check took out are back, the teenagers' lists it made are gone, failed 0"; }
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

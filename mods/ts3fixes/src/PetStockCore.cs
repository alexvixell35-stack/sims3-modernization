// Which look a pet without a usable outfit gets (Rodney 2026-12-23): the order only, no game calls.
// Step 1 own other outfit, 2 travel copy, 3 own breed, 4 a parent's breed (breed only), 5 an EA breed by a fixed seed. No other Sim is borrowed.
using System;
using System.Collections;
using System.Collections.Generic;

namespace Ts3Fixes
{
    public static class PetStockCore
    {
        public const int kSteps = 5, kSeeded = 5;

        // a CASPart key's group is the package group byte plus the outfit layer in the low 24 bits (EA OutfitUtils.BaseKeyFromResourceKey)
        // mutant: ["the layer stays in the key","return group & 0xFF000000u;","return group;"]
        public static uint BaseGroup(uint group) { return group & 0xFF000000u; }

        public const int kTries = 3, kGap = 60;   // tries of one queued pet, frames between them
        // mutant: ["a failed pet is retried for ever","return failed < kTries;","return true;"]
        public static bool Again(int failed) { return failed < kTries; }

        public delegate T MakeFn<T>(int step, int index) where T : class;   // null = that candidate is not there
        public delegate bool CleanFn<T>(int step, T made) where T : class;  // false = a part of it is CC
        public delegate void ThrewFn(int step, Exception x);

        // healthy = the pet's visible outfit is valid: then nothing is made. counts[step-1] = candidates of that step.
        // step 0 and null = nothing was usable
        // mutant: ["a healthy pet is rebuilt","if (healthy) return null;",""]
        // mutant: ["a CC part is kept","if (made != null && clean(s, made))","if (made != null)"]
        // mutant: ["the seed is ignored","(int)(seed % (ulong)n)","0"]
        // mutant: ["a throwing candidate ends the search","catch (Exception x) { threw(s, x); }","finally { }"]
        public static T Pick<T>(bool healthy, int[] counts, ulong seed, MakeFn<T> make, CleanFn<T> clean, ThrewFn threw, out int step) where T : class
        {
            step = 0;
            if (healthy) return null;
            for (int s = 1; s <= kSteps; s++)
            {
                int n = counts[s - 1];
                int first = s == kSeeded && n > 0 ? (int)(seed % (ulong)n) : 0;
                for (int i = 0; i < n; i++)
                    try
                    {
                        T made = make(s, (first + i) % n);
                        if (made != null && clean(s, made)) { step = s; return made; }
                    }
                    catch (Exception x) { threw(s, x); }
            }
            return null;
        }

        // Sims (Rodney 2026-12-23: "Pick a random cas non cc outfit then that is appropriate for the age and gender of the sim")
        public sealed class Part { public uint Ags, Flags; public int Type; public object Item; }
        public delegate bool PartFn(Part p);
        public const uint kAge = 0x7F, kGender = 0x3000, kSpecies = 0xCF00, kHuman = 0x100, kForRandom = 0x200000, kHat = 0x400000, kHidden = 0x1000000;
        public const int kFull = 4, kUpper = 5, kLower = 6, kShoes = 7;   // EA BodyTypes

        // want = one age, one gender and the species; a part without a species is a human one
        public static bool Fits(uint part, uint want)
        {
            uint species = (part & kSpecies) == 0 ? kHuman : part & kSpecies;
            return (part & want & kAge) == (want & kAge) && (part & want & kGender) == (want & kGender) && species == (want & kSpecies);
        }

        // a seeded pick of clean random-wardrobe clothes: a full body, or a top and a bottom, and shoes if there are any. null = no body clothing
        // mutant: ["a CC part is picked","&& !cc(p)",""]
        // mutant: ["age and gender are ignored","Fits(p.Ags, want) && ",""]
        // mutant: ["a top without a bottom","if (upper == null || lower == null)","if (upper == null && lower == null)"]
        public static List<Part> Clothes(IList<Part> parts, uint want, uint everyday, ulong seed, PartFn cc)
        {
            Part full = One(parts, kFull, want, everyday, seed, cc), upper = One(parts, kUpper, want, everyday, seed >> 8, cc),
                lower = One(parts, kLower, want, everyday, seed >> 16, cc), shoes = One(parts, kShoes, want, everyday, seed >> 24, cc);
            List<Part> got = new List<Part>();
            if (upper == null || lower == null) { if (full == null) return null; got.Add(full); }
            else if (full != null && (seed >> 32) % 3 == 0) got.Add(full);
            else { got.Add(upper); got.Add(lower); }
            if (shoes != null) got.Add(shoes);
            return got;
        }

        static Part One(IList<Part> parts, int type, uint want, uint everyday, ulong seed, PartFn cc)
        {
            List<Part> pool = new List<Part>();
            foreach (Part p in parts)
                if (p.Type == type && Fits(p.Ags, want) && (p.Flags & everyday) != 0 && (p.Flags & kForRandom) != 0 && (p.Flags & (kHat | kHidden)) == 0) pool.Add(p);
            for (int i = 0, n = pool.Count; i < n; i++)
            {
                Part p = pool[(int)((seed % (ulong)n + (ulong)i) % (ulong)n)];
                if (p != null && !cc(p)) return p;
            }
            return null;
        }

        // the random look first, else EA's fixed default. step 0 and null = neither
        // mutant: ["no default","for (int s = 1; s <= 2; s++)","for (int s = 1; s <= 1; s++)"]
        public static T Dress<T>(MakeFn<T> make, CleanFn<T> clean, ThrewFn threw, out int step) where T : class
        {
            step = 0;
            for (int s = 1; s <= 2; s++)
                try
                {
                    T made = make(s, 0);
                    if (made != null && clean(s, made)) { step = s; return made; }
                }
                catch (Exception x) { threw(s, x); }
            return null;
        }

        // a donor's categories: only clean ones are copied, and the first (Everyday) must be one. null = not this donor
        // mutant: ["a CC Everyday is skipped over","if (i == 0) return null;",""]
        // mutant: ["a CC category drops the donor","if (i == 0) return null;","return null;"]
        public static List<T> CleanCopy<T>(int cats, MakeFn<T> make, CleanFn<T> clean) where T : class
        {
            List<T> got = new List<T>();
            for (int i = 0; i < cats; i++)
            {
                T made = make(i, 0);
                if (made != null && clean(i, made)) got.Add(made);
                else if (i == 0) return null;
            }
            return got;
        }

        public delegate bool OkFn(object entry);
        // the readable entries stay; an unreadable one gives way to made (once), else goes; an empty list gets made. null = nothing
        // mutant: ["a readable entry is replaced","if (good) kept.Add(o);","if (good && made == null) kept.Add(o);"]
        // mutant: ["an unreadable entry stays","if (good) kept.Add(o);","kept.Add(o);"]
        public static ArrayList Mend(IList old, object made, OkFn ok)
        {
            ArrayList kept = new ArrayList();
            bool used = made == null;
            if (old != null)
                foreach (object o in old)
                {
                    bool good = false;
                    try { good = ok(o); } catch (Exception) { }
                    if (good) kept.Add(o);
                    else if (!used) { kept.Add(made); used = true; }
                }
            if (kept.Count == 0 && !used) kept.Add(made);
            return kept.Count > 0 ? kept : null;
        }

        // the same pet (id, species, age, gender) always lands on the same number
        public static ulong Seed(ulong id, uint species, uint age, uint gender)
        {
            unchecked
            {
                ulong h = 14695981039346656037UL;
                foreach (ulong v in new ulong[] { id, species, age, gender }) h = (h ^ v) * 1099511628211UL;
                return h ^ (h >> 32);
            }
        }
    }
}

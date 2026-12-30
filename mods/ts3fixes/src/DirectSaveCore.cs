using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/1004: direct Sim save. Pure rules (tools/selftest/directsave runs them offline); DirectSave.cs has the game side.
    public sealed class DirectSaveCore
    {
        public const double kFirstMin = 2, kStepMin = 0.25, kSpanMin = 30;
        // sim-minutes after the write: spread, so EA makes at most a few Sims per tick, and all within half a sim-hour
        public static double FireMin(int i, int n)
        {
            double step = n > 1 && kStepMin * n > kSpanMin ? kSpanMin / n : kStepMin;
            return kFirstMin + i * step;
        }

        // why an NPC is made before the save instead (fallback); 0 = direct. Any doubt counts.
        public const int kDirect = 0, kMidFade = 1, kItems = 2, kSpecial = 3, kHome = 4, kCar = 5, kCareer = 6, kError = 7, kWhy = 8;
        public static readonly string[] kWhyName = { "direct", "midfade", "items", "special", "home", "car", "career", "error" };
        public static int Sort(bool midFade, bool items, bool special, bool homeGone, bool car, bool careerPending)
        {
            return midFade ? kMidFade : items ? kItems : special ? kSpecial : homeGone ? kHome : car ? kCar : careerPending ? kCareer : kDirect;
        }

        // an NPC's items (docs/1004 §8). granted = seen this session as EA's starter set of a Sim just made; mine = in the NPC's own list
        // true = the NPC is made before the save instead
        public static bool ItemsBlock(bool stash, bool on, bool family) { return stash && !(on && family); }
        // the Sim goes: true = into the family inventory; a starter copy goes with the Sim, EA grants the next one
        public static bool ItemStash(bool on, bool granted) { return !(on && granted); }
        // the Sim is back with its own item: true = a same-type copy may go
        public static bool ItemDropCopy(bool on, bool granted, bool mine) { return !mine && (!on || granted); }

        // an alarm of ours found after a load with the clouding on; kTake = held, never built here
        public const int kLeave = 0, kDrop = 1, kTake = 2;
        // player = household, selected or unknown scope: EA's alarm still makes a missing Sim; one already there is not sent home
        public static int LoadRule(bool player, bool hasSim, bool gone)
        {
            if (hasSim) return kDrop;
            if (player) return kLeave;
            return gone ? kDrop : kTake;
        }

        // a taken NPC after the load, clouding on: back to far-held with no Sim. decide = SaveDecide's answer; farOn = the far model
        // runs; late = it did not start in time. Later = made by the normal rules once its home is in. Ea = now a player's: EA's own call
        public const int kHoldDone = 0, kHoldFar = 1, kHoldWait = 2, kHoldLater = 3, kHoldEa = 4, kHoldKinds = 5;
        public static int HoldRule(int decide, bool farOk, bool farOn, bool late)
        {
            if (decide == UnloadDesimCore.kRsUnsure) return kHoldEa;   // no save here: unreadable = unknown scope
            if (decide == UnloadDesimCore.kRsScope) return kHoldEa;
            if (decide == UnloadDesimCore.kRsAway) return kHoldLater;
            if (decide != UnloadDesimCore.kRsYes) return kHoldDone;
            return !farOk ? kHoldLater : farOn ? kHoldFar : late ? kHoldLater : kHoldWait;
        }

        public delegate int Rule(ulong id);                   // UnloadDesimCore.SaveDecide: kRsYes = ours to keep in the file
        public delegate int SortFn(ulong id);                 // Sort
        public delegate bool AddFn(ulong id, double min);     // add the alarm; false = nothing added
        public delegate bool ArmedFn(ulong id);
        public delegate void RemoveFn(ulong id);

        public readonly List<ulong> Ids = new List<ulong>();  // NPCs with an alarm of ours right now
        public readonly int[] Why = new int[kWhy];
        public int Held;

        // before the write; what it arms leaves ids (a set in arrival order), the rest goes to the fallback
        public void Arm(List<ulong> ids, Rule rule, SortFn sort, AddFn add, ArmedFn armed, RemoveFn remove)
        {
            Held = 0; for (int i = 0; i < kWhy; i++) Why[i] = 0;
            List<ulong> ok = new List<ulong>(), seen = new List<ulong>();
            foreach (ulong id in ids)
            {
                if (seen.Contains(id) || Ids.Contains(id)) continue;
                seen.Add(id);
                if (rule(id) != UnloadDesimCore.kRsYes) continue;
                Held++;
                int w = sort(id);
                if (w == kDirect) ok.Add(id); else Why[w]++;
            }
            for (int i = 0; i < ok.Count; i++)
            {
                ulong id = ok[i];
                Ids.Add(id);   // first: a throw in add still ends in Clear
                if (add(id, FireMin(i, ok.Count)) && armed(id)) { Why[kDirect]++; continue; }
                remove(id); Ids.Remove(id); Why[kError]++;
            }
            ids.RemoveAll(delegate(ulong id) { return Ids.Contains(id); });
        }

        // right before the write (the settle may take time): an alarm must match an NPC still missing. Returns those whose alarm is
        // gone though the NPC still has no Sim: they are made now
        // unsure = could not be read: its alarm stays (the file keeps the Sim if EA ignores a refusal), the caller refuses the save
        public List<ulong> Recheck(Rule rule, ArmedFn armed, RemoveFn remove, List<ulong> unsure)
        {
            List<ulong> make = new List<ulong>();
            foreach (ulong id in new List<ulong>(Ids))
            {
                int r = rule(id);
                if (r == UnloadDesimCore.kRsUnsure) { unsure.Add(id); continue; }
                bool yes = r == UnloadDesimCore.kRsYes;
                if (yes && armed(id)) continue;
                remove(id); Ids.Remove(id);
                if (yes) make.Add(id);
            }
            return make;
        }

        // after the write, also when it failed or threw; one bad removal never keeps the others. Returns what is left (tried again)
        public int Clear(RemoveFn remove, ArmedFn armed)
        {
            foreach (ulong id in new List<ulong>(Ids))
                try { remove(id); if (!armed(id)) Ids.Remove(id); } catch (System.Exception) { }
            return Ids.Count;
        }
    }
}

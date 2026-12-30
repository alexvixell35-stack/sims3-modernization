// The lost-Sim list, pure decisions (game side: LostSim.cs, list and file: native/ts3native/lostsim.cpp).
using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // our own save check threw (DsBeforeSave or the household pass): refused once with a warning, then written (Rodney 2026-12-24).
    // broken: a clear stopped halfway, that save stays refused
    public sealed class SaveCheckFault
    {
        readonly bool[] mShared;   // saves can overlap: each has its own object, "told" is shared
        bool mTold { get { return mShared[0]; } set { mShared[0] = value; } }   // since the world load
        public SaveCheckFault() : this(new bool[1]) { }
        public SaveCheckFault(bool[] told) { mShared = told; }
        bool mHousehold;   // the household pass of this save threw
        public bool Fault;   // this save is refused because our own check threw
        public delegate void Act();
        public void Begin() { Fault = mHousehold = false; }   // each save
        // True = refused. A half done clear is refused with its own text, not ours
        // mutant: ["check fault: broken clear gets our text","Fault = refuse && !broken;","Fault = refuse;"]
        // mutant: ["household throw: forgotten","mHousehold |= household;",""]
        public bool Threw(bool broken, bool household)
        {
            bool refuse = Refuses(broken);
            Fault = refuse && !broken;
            mHousehold |= household;
            return refuse;
        }
        // before the list is recorded, refused or not: SaveMake and the load repair skip household scope, so only the list brings those claims back
        // mutant: ["household throw: claims not noted","if (mHousehold) note();",""]
        // mutant: ["household throw: kept for the next save","Fault = mHousehold = false;","Fault = false;"]
        public void NoteHousehold(Act note) { if (mHousehold) note(); }
        // a refusal EA ignores (travel, town move, hold) is written all the same: never silently. It does not count as told, the next game save is still refused
        // mutant: ["check fault: written save silent","return Fault ? LostSimCore.kCheckWritten : null;","return null;"]
        public string WrittenNotice() { return Fault ? LostSimCore.kCheckWritten : null; }
        // mutant: ["check fault: refused for ever","return broken || !mTold;","return true;"]
        // mutant: ["check fault: first throw silent","return broken || !mTold;","return broken;"]
        // mutant: ["check fault: broken clear written","return broken || !mTold;","return !mTold;"]
        public bool Refuses(bool broken) { return broken || !mTold; }
        public void Told() { mTold = true; }
        // mutant: ["check fault: told survives a load","public void Load() { mTold = false; }","public void Load() { }"]
        public void Load() { mTold = false; }
    }

    public static class LostSimCore
    {
        public const int kDrop = 0, kBuilt = 1, kFailed = 2, kKept = 3;   // kDrop and kBuilt end the entry, the others keep it
        public delegate bool Make();

        // one listed Sim found in this world. gone = died, invalid or no household. away = away, no home lot here.
        // held = its home lot is clouded or de-sim has it: a make now would land on a clouded lot or beside the record
        public static int Step(bool hasSim, bool gone, bool away, bool held, Make make)
        {
            if (hasSim || gone) return kDrop;
            if (away || held) return kKept;
            return make() ? kBuilt : kFailed;
        }

        // the save is refused only when the list cannot be written and a household Sim would be lost by that. canRefuse: a game save
        public static bool Refuses(bool canRefuse, bool written, int householdAtRisk) { return canRefuse && !written && householdAtRisk > 0; }
        public static string RefuseText(string names)
        {
            return "The game was not saved: " + names + " has no body and could not be noted down, so saving now would lose them. Free some disk space, check that the Documents folder can be written, and save again.";
        }

        // no clouding native: the list can never be written, so the save is refused once per Sim (Rodney 2026-12-24), not for ever.
        // Prune: a Sim that has a body again is warned again the next time
        public static void Prune(Dictionary<ulong, bool> warned, ICollection<ulong> lost)
        {
            foreach (ulong id in new List<ulong>(warned.Keys)) if (!lost.Contains(id)) warned.Remove(id);
        }
        public static bool GoesOn(Dictionary<ulong, bool> warned, ICollection<ulong> lost)
        {
            foreach (ulong id in lost) if (!warned.ContainsKey(id)) return false;
            return lost.Count > 0;
        }
        public static string WarnText(string names)
        {
            return "The game was not saved: there is no body for " + names + ". The native plugin (ts3native) is not loaded, so this cannot be noted down and no safety copy of your save can be made. The next save will be written and can lose " + names + " for good. To keep them, quit without saving and load your last save, or first copy your save folder in Documents\\Electronic Arts\\The Sims 3\\Saves somewhere else.";
        }

        // lostsimkeep off without the native: the lost Sims are still warned about once, not refused for ever
        // mutant: ["no list: off and no native never warns","return keep || noNative;","return keep;"]
        // mutant: ["no list: off with the native runs it","return keep || noNative;","return true;"]
        public static bool Lists(bool keep, bool noNative) { return keep || noNative; }

        public const string kCheckFailed = "The game was not saved: our check that every Sim has a body failed. The next save will be written, but it may miss a lost Sim. To be safe, quit without saving and load your last save, or first copy your save folder in Documents\\Electronic Arts\\The Sims 3\\Saves somewhere else.";

        public const string kCheckWritten = "Our check that every Sim has a body failed. This save is written all the same and may miss a lost Sim. If someone is missing later, load an earlier save.";

        public delegate string Name(ulong id);
        public static string Names(ICollection<ulong> ids, Name name)
        {
            List<ulong> seen = new List<ulong>();
            List<string> r = new List<string>();
            foreach (ulong id in ids) if (!seen.Contains(id)) { seen.Add(id); r.Add(name(id)); }
            return string.Join(", ", r.ToArray());
        }

        public delegate bool Has(ulong id);

        // no native: an NPC cannot be cleared (no safety copy), so a game save with only NPCs lost is written. household = household,
        // past household or unknown scope; one that cannot be read counts
        public static bool NpcGoesOn(bool noNative, bool canRefuse, bool householdLost, ICollection<ulong> lost, Has household)
        {
            if (!noNative || !canRefuse || householdLost || lost.Count == 0) return false;
            foreach (ulong id in lost) try { if (household(id)) return false; } catch (Exception) { return false; }
            return true;
        }

        // the ids with no body; one that cannot be read counts as without
        public static List<ulong> Bodiless(IEnumerable<ulong> ids, Has hasSim)
        {
            List<ulong> r = new List<ulong>();
            foreach (ulong id in ids) try { if (!hasSim(id)) r.Add(id); } catch (Exception) { r.Add(id); }
            return r;
        }

        // keep = travel or town move: the list in memory is the right one; any other load reads the loaded save's list
        public static string LoadLine(bool travelling, bool moving, string key) { return "lostload " + (travelling || moving ? "1 " : "0 ") + key; }

        // udPending: UdReinstate has not run yet (only ever cleared while the clouded task runs)
        public static bool Ready(bool live, bool travelling, bool household, bool udPending) { return live && !travelling && household && !udPending; }

        // readable: a later load can tell which save it loaded (needs the clouding native). null = nothing to tell
        public static string Notice(string names, bool noted, bool readable)
        {
            if (names.Length == 0 || (noted && readable)) return null;
            return "These Sims have no body and could not be noted down, so the game may not bring them back after loading: " + names + ".";
        }
        public const string kDamaged = "The list of Sims without a body is damaged. Sims on it are not brought back. Check your households.";
    }
}

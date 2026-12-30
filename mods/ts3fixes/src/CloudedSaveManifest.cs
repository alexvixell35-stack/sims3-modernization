using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.SimIFace;
using Sims3.Gameplay.Core;

// The list of a save's clouded lots (native's born manifest) and the save itself belong together: native writes the list before EA's
// write. A player's save goes through all the same (rule 12-27): the write is tried again once; then a full copy of the old save is
// made (one per save) and the save written without the list. No copy: where the SaveHook writes a new name next, the old save is left
// alone; else it is written and the player told that no copy could be made. Never refused. A trip is written at the first try.
// The next save writes the list again (nothing here is kept). Gap: a load of a save written without it takes an earlier list, so lots
// clouded since then come up empty without a word, and a later save prunes their pages. docs/handoff/lot-repair-followup3-1228-c.md.
// node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedSaveManifest.cs --check "node tools/selftest/saveguard/run.ts"
// mutant: ["the refusal is never armed", "try { armed = CloudedIc.Carry(15, strict ? 1u : 0u, 0); }", "try { }"]
// mutant: ["a trip is armed to be refused", "bool strict = !travel && ", "bool strict = "]
// mutant: ["not tried again", "if (strict && res == -1) res = SgManifestTry(true, ea, out w);", ""]
// mutant: ["written without a copy", "if (c == 1 || c == 2 || sSgName.Length == 0 && !SgNewNameFollows(kind))", "if (true)"]
// mutant: ["refused with no new name to come", "int c = SbSafeOld(!SgNewNameFollows(kind));", "int c = SbSafeOld(false);"]
// mutant: ["no hook in the stack is not seen", " && SaveRun.SepHas(Simulator.CurrentTask.Value)", ""]
// mutant: ["a late owner is left unwritten", " && !SbLate()", ""]
// mutant: ["a world change is left unwritten", "&& !CloudedSaveGuardCore.WorldChange(GameStates.IsTravelling, GameStates.WorldMoveRequested ? GameStates.MovingWorldName : null);", ";"]
// mutant: ["a new town in Edit Town counts as a move", "GameStates.WorldMoveRequested ? GameStates.MovingWorldName : null", "GameStates.MovingWorldName"]
// mutant: ["a failed write told as saved", "res == -2 && w == 0", "res == -2"]
// mutant: ["the old save is not kept", "SgNotWritten();   // SaveHook writes", "SgSay(kSgNotSaved);   // SaveHook writes"]
// mutant: ["the travel hold arms it", "kind == CloudedSaveGuardCore.kHold || !CbLive()", "!CbLive()"]
// mutant: ["not live, armed all the same", "kind == CloudedSaveGuardCore.kHold || !CbLive()", "kind == CloudedSaveGuardCore.kHold"]
// mutant: ["an older native's answer is used", "if (armed == 1) try", "try"]
// mutant: ["a good write does not clear it", "else if (w == 0) sSgManifest = 0;", ""]
// mutant: ["told twice", "sSgManifest = 0;   // told", "// told"]
namespace Ts3Fixes
{
    static class CloudedSaveManifestCore
    {
        // res: -2 written without the list, -3 the same after a full copy, -4 the same with no copy possible
        public static string Notice(int res, string lots)
        {
            if (res != -2 && res != -3 && res != -4) return null;
            return "Your game was saved, but the list of clouded lots could not be written. "
                + (lots.Length > 0 ? "Some of these lots may come up empty when this save is loaded: " + lots + ". " : "")
                + (res == -3 ? "A full copy of your earlier save was made first. " : res == -4 ? "No full copy of your earlier save could be made. " : "")
                + "Free some disk space and save again before you quit.";
        }
    }

    public static partial class Fixes
    {
        // after the open: the lots whose page the loaded list did not name (native clouded-stale.inl)
        static void SgStaleTell()
        {
            List<ulong> back = new List<ulong>(), kept = new List<ulong>(), older = new List<ulong>();
            bool twice = false;   // native has no duplicate filter here
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null) continue;
                int r = CloudedIc.Carry(30, Lo(lot.LotId), Hi(lot.LotId));
                if (r == 1) back.Add(lot.LotId); else if (r == 2) kept.Add(lot.LotId); else if (r == 3 || r == 4) { older.Add(lot.LotId); twice |= r == 4; }
            }
            if (back.Count > 0) SgNotice("The list of clouded lots was older than this save. These lots were restored from their saved pages: " + SgLotNames(back) + ".");
            if (older.Count > 0) SgNotice("These clouded lots were restored from an older saved page, because the newest one is damaged. Changes made on them after that page are missing: " + SgLotNames(older) + "." + (twice ? CloudedSaveGuardCore.kRepairTwice : ""));
            if (kept.Count > 0) SgNotice("These clouded lots may be missing contents in this save. Their saved pages were kept: " + SgLotNames(kept) + ".");
        }

        static int sSgManifest { get { return SaveRun.Cur.sSgManifest; } set { SaveRun.Cur.sSgManifest = value; } }   // Notice's res for this save

        // the SaveHook writes under a new name after this write's refusal: its own conditions (CloudedSeparateSave.cs SaveHook)
        static bool SgNewNameFollows(string kind)
        {
            return CloudedSaveGuardCore.RefuseAllowed(kind) && !SaveRun.Cur.sSgNewName && SaveRun.SepHas(Simulator.CurrentTask.Value) && !SbLate()
                && !CloudedSaveGuardCore.WorldChange(GameStates.IsTravelling, GameStates.WorldMoveRequested ? GameStates.MovingWorldName : null);
        }

        // One of the save's writes. Only notes the answer: a failed save may be written again at once (SbRunRedo), SgManifestTell speaks at the end.
        // Inside SgKeepWrite: a second try here does not use up its lot lists.
        static uint SgManifestWrite(bool travel, string kind, SgWriteFn ea)
        {
            if (kind == CloudedSaveGuardCore.kHold || !CbLive()) return ea();   // the hold writes nothing
            // armed = native writes nothing without the list. Not for a trip, a new name or a target EA deleted: nothing older to protect
            bool strict = !travel && !CloudedSaveGuardCore.TargetGone && !SaveRun.Cur.sSgNewName;
            uint w;
            int res = SgManifestTry(strict, ea, out w), said = -2;
            // the armed copy ran inside that write (SgKeepWrite): no second one, and never "no copy"
            // mutant: ["the armed copy is made twice", "SaveRun.Cur.sSgCopied = true;   // armed", ";"]
            try { if (SaveRun.Cur.sSgArmed && CloudedIc.Carry(13, 0, 0) == 1) SaveRun.Cur.sSgCopied = true;   // armed
            } catch (Exception x) { SgThrew(0, "keep result", x); }
            if (strict && res == -1) res = SgManifestTry(true, ea, out w);   // a lock is often short
            if (strict && res == -1)
            {
                // no new name to come (town move, no SaveHook, direct SaveGame): a failed copy sets the old save aside
                int c = SbSafeOld(!SgNewNameFollows(kind));
                // mutant: ["a lot list failure writes over with no copy", "if (c == 1 || c == 2 || sSgName.Length == 0", "if (c != 7 || sSgName.Length == 0"]
                if (c == 1 || c == 2 || sSgName.Length == 0 && !SgNewNameFollows(kind))   // no name: nothing to copy or set aside
                {
                    said = c == 1 ? -3 : c == 2 ? -2 : -4;
                    res = SgManifestTry(false, ea, out w);
                }
                else
                {
                    SgNotWritten();   // SaveHook writes under a new name, and says so
                    sSgManifest = 0;
                    SgManifestLog(kind, travel, "no copy, the old file stays", w);
                    return w;
                }
            }
            if (res == -2 && w == 0)
            {
                sSgManifest = said;
                SgManifestLog(kind, travel, said == -3 ? "full copy, then written without it" : said == -4 ? "no copy possible, written without it" : "written without it", w);
            }
            else if (res == -2) SgManifestLog(kind, travel, "the write failed too", w);
            else if (w == 0) sSgManifest = 0;   // a later write went well
            return w;
        }

        static int SgManifestTry(bool strict, SgWriteFn ea, out uint w)
        {
            int armed = -1, res = 0;
            try { armed = CloudedIc.Carry(15, strict ? 1u : 0u, 0); } catch (Exception x) { SgThrew(0, "lot list arm", x); }   // also clears an older save's answer
            w = ea();
            if (armed == 1) try { res = CloudedIc.Carry(16, 0, 0); } catch (Exception x) { SgThrew(0, "lot list result", x); }
            return res;
        }

        static void SgManifestLog(string kind, bool travel, string what, uint w)
        {
            string l = "save-guard: the list of clouded lots could not be written kind=" + kind + (travel ? " travel" : "") + ": " + what + " write=" + w;
            ShortcutLog(l); DiagLine(l);
        }

        // the end of the whole save: one notice, whatever the number of writes
        static void SgManifestTell()
        {
            int res = sSgManifest;
            sSgManifest = 0;   // told
            if (res == 0 || CbListSaveFailed(res)) return;
            string lots = "";
            try
            {
                List<ulong> ids = new List<ulong>();
                for (int i = 0; i < CloudedIc.Count(); i++) ids.Add(CloudedIc.Id(i));
                if (ids.Count > 0) lots = SgLotNames(ids);
            }
            catch (Exception x) { SgThrew(0, "lot list names", x); }
            SgNotice(CloudedSaveManifestCore.Notice(res, lots));
        }
    }
}

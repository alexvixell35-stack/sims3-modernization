using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // "disposespread" (docs/74 §12, default off): world-object clean-up bursts spread over ticks. GameObject.Destroy only
    // queues the native destroy; the expensive part is the ScriptProxy.Dispose task the engine runs for it afterwards (~100 ms
    // for a world-lot object, docs/74 §11 a). When several Sims leave the world or several traffic cars despawn in one tick,
    // those Disposes land in one tick (BP 148 + 139 ms, SV 497 ms). Three burst callers queue their object instead of calling
    // Destroy, and our one task destroys kDisposeSpreadPerTick per tick, oldest first:
    //   1. GameObject.DestroyObjectOnFadeOutCallBack (FadeOut(.., destroyObject: true)) for a Sim only: townies leaving through
    //      Sim.GoToVirtualHome(Internal), alarm fades of NPCs. The Sim is at opacity 0 when it runs; every caller sleeps
    //      forever or returns after it (none reads the Sim again).
    //   2. Sim.DestroyMyself.Run: service Sims whose assignment ended (Service.OnAssignmentFinished), already out of the world.
    //   3. CarNpcWithNoDriver.DriveOffscreenAndRelease: a traffic car at the end of its drive, out of the world after Release.
    // Only non-active-household, non-selectable objects that are out of the world, or off screen and FarFromViewers. Anything
    // else, a full queue, or a non-live game state takes the game's path. The queue is destroyed at once at a save
    // (OptionsModel.SaveGame hook and a per-tick check), travel and build/buy; dropped at world unload (the world destroys
    // everything then). Counters [280-289] (registry).
    public static partial class Fixes
    {
        const int kDisposeSpreadPerTick = 1;  // Destroys per tick: the Dispose cost lands after our slice, so a count, not a time budget
        const int kDisposeSpreadMax = 16;     // queue cap: more waiting = the game's immediate Destroy
        static readonly SliceQueue<GameObject> sDisposeQueue = new SliceQueue<GameObject>();
        static ObjectGuid sDisposeTask = ObjectGuid.InvalidObjectGuid;
        static StopWatch sDisposeWatch;

        static bool sQuitHooksHeld;

        static void ApplyDisposeSpread()
        {
            Patch(typeof(GameObject), "DestroyObjectOnFadeOutCallBack", Type.EmptyTypes, typeof(FadeDestroyHook), "CallbackHook", "CallbackOrig");
            Patch(typeof(Sim.DestroyMyself), "Run", Type.EmptyTypes, typeof(DestroyMyselfHook), "RunHook", "RunOrig");
            Patch(typeof(CarNpcWithNoDriver), "DriveOffscreenAndRelease", Type.EmptyTypes, typeof(TrafficReleaseHook), "ReleaseHook", "ReleaseOrig");
            Patch(typeof(OptionsModel), "SaveGame", new Type[] { typeof(bool), typeof(bool), typeof(bool) }, typeof(DisposeSaveHook), "SaveHook", "SaveOrig");
            sQuitHooksHeld = Patch(typeof(GameStates), "TransitionToLeaveInWorld", Type.EmptyTypes, typeof(QuitSaveHook), "LeaveHook", "LeaveOrig")
                & Patch(typeof(GameStates), "TransitionToGameStateQuit", Type.EmptyTypes, typeof(QuitSaveHook), "QuitHook", "QuitOrig")
                & Patch(typeof(GameStates), "TransitionToGameStateQuitNoCheck", Type.EmptyTypes, typeof(QuitSaveHook), "QuitNowHook", "QuitNowOrig")
                & Patch(typeof(InWorldState), "ExplorerExitToLauncher", Type.EmptyTypes, typeof(QuitSaveHook), "LauncherHook", "LauncherOrig")
                & Patch(typeof(GameStates), "TransitionToLoadMovingSave", Type.EmptyTypes, typeof(QuitSaveHook), "MovingHook", "MovingOrig")
                & Patch(typeof(GameStates), "TransitionToGameStateReloadWorld", new Type[] { typeof(string), typeof(Sims3.UI.GameEntry.SaveGameMetadata), typeof(InWorldState.SubState), typeof(bool) }, typeof(QuitSaveHook), "ReloadHook", "ReloadOrig");
        }

        // 0 run, 1 destroy everything now (save, travel, build/buy or any other non-live state), 2 drop (world going away)
        static int DisposeSpreadState()
        {
            if (WorldGone()) return 2;
            if (SaveInProgress() || GameStates.IsTravelling || !GameStates.IsLiveState) return 1;
            return 0;
        }

        // Not visible and not near anything the player watches: out of the world, or off screen and FarFromViewers.
        static bool DisposeSpreadUnseen(GameObject o)
        {
            long t = UcBegin(kUcDispose, o is Sim && !o.HasBeenDestroyed ? o.ObjectId.Value : 0);  // docs/227 probe
            bool r = DisposeSpreadUnseenBody(o);
            UcEnd(kUcDispose, t);
            return r;
        }
        static bool DisposeSpreadUnseenBody(GameObject o)
        {
            if (o == null || o.HasBeenDestroyed) return false;
            Sim s = o as Sim;
            if (s != null && IsPlayerSim(s)) return false;  // household rule (PlayerSims.cs)
            if (!o.InWorld) return true;
            int b = s != null ? UtbBits(s) : -1;  // docs/227 §6 central table (Sims only; objects keep the old rule)
            if (b >= 0) return sUtbCheck ? UtbCompare(UtbUnseen(b), !UcOnScreen(o.ObjectId) && FarFromViewers(o.Position)) : UtbUnseen(b);
            return !UcOnScreen(o.ObjectId) && FarFromViewers(o.Position);
        }

        // True when queued; false = the caller destroys now (the game's path).
        static bool DisposeSpreadDefer(GameObject o)
        {
            if (!ShortcutOn("disposespread")) return false;
            int[] c = PatchCounters();
            if (DisposeSpreadState() != 0 || !DisposeSpreadUnseen(o)) { c[283]++; return false; }
            if (!TaskAlive(sDisposeTask))
            {
                c[288] += sDisposeQueue.Clear(); // left over from a task the world unload killed
                sDisposeTask = Simulator.AddObject(new LoopTask(DisposeSpreadDrain));
            }
            if (sDisposeQueue.Count >= kDisposeSpreadMax) { c[287]++; return false; }
            sDisposeQueue.Add(o, Simulator.TicksElapsed());
            c[280]++;
            if (sDisposeQueue.MaxDepth > c[284]) c[284] = sDisposeQueue.MaxDepth;
            return true;
        }

        static void DisposeSpreadDrain()
        {
            int[] c = PatchCounters();
            if (sDisposeWatch == null) sDisposeWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            try
            {
                while (sDisposeQueue.Count > 0)
                {
                    int state = DisposeSpreadState();
                    if (state == 2) { c[288] += sDisposeQueue.Clear(); return; }
                    // docs/205 §2.3c: live but paused or the clock stopped: hold (state 1, a save or leaving live mode, still flushes)
                    if (state == 0 && SimFrozenOrNotLive()) { c[1740]++; Simulator.Sleep(0); continue; }
                    sDisposeWatch.Restart();
                    GameObject o;
                    for (int n = 0; (state == 1 || n < kDisposeSpreadPerTick) && sDisposeQueue.Next(Simulator.TicksElapsed(), out o); n++)
                        DisposeSpreadDestroy(o, state == 1 ? 282 : 281);
                    uint us = sDisposeWatch.GetElapsedTime();
                    if (us > (uint)c[285]) c[285] = (int)Math.Min(us, int.MaxValue);
                    if (sDisposeQueue.MaxWait > c[289]) c[289] = (int)sDisposeQueue.MaxWait;
                    if (sDisposeQueue.Count > 0) Simulator.Sleep(0);
                }
            }
            finally { sDisposeTask = ObjectGuid.InvalidObjectGuid; }
        }

        static void DisposeSpreadDestroy(GameObject o, int counter)
        {
            int[] c = PatchCounters();
            if (o.HasBeenDestroyed) { c[286]++; return; } // someone else destroyed it meanwhile
            try { o.Destroy(); c[counter]++; }
            catch (Exception) { c[288]++; }
        }

        // Everything waiting, destroyed now (before a save writes, or from the agent).
        public static int DisposeSpreadFlush()
        {
            int n = 0;
            GameObject o;
            while (sDisposeQueue.Next(Simulator.TicksElapsed(), out o)) { DisposeSpreadDestroy(o, 282); n++; }
            return n;
        }

        public class FadeDestroyHook
        {
            public void CallbackHook()
            {
                Sim sim = (object)this as Sim; // `this` is really the faded GameObject (swapped body)
                if (sim != null && DisposeSpreadDefer(sim)) return;
                CallbackOrig();
            }
            public void CallbackOrig() { } // receives GameObject.DestroyObjectOnFadeOutCallBack's original header
        }

        public class DestroyMyselfHook
        {
            public bool RunHook()
            {
                Sim actor = ((object)this as InteractionInstance).IInstanceActor as Sim; // `this` is really a Sim.DestroyMyself
                if (actor == null || !ShortcutOn("disposespread")) return RunOrig();
                // the game's own Run, Destroy queued instead; the Sim waits out of the world until our task destroys it
                actor.FadeOut();
                actor.RemoveFromWorld();
                Simulator.Sleep(30u);
                if (!DisposeSpreadDefer(actor)) { actor.Destroy(); return true; }
                Simulator.Sleep(uint.MaxValue);
                return true;
            }
            public bool RunOrig() { return false; } // receives Sim.DestroyMyself.Run's original header
        }

        public abstract class TrafficReleaseHook : CarNpcWithNoDriver
        {
            public void ReleaseHook()
            {
                // unseentraffic (UnseenTraffic.cs, docs/855) shares this hook: an unseen traffic car is released where it stands
                bool inPlace = ShortcutOn("unseentraffic") && UtReleaseInPlace(this, PatchCounters());
                bool spread = ShortcutOn("disposespread");
                if (!inPlace && !spread) { ReleaseOrig(); return; }
                if (inPlace)
                {
                    // DriveAwayInNpcCar's finally without its wait and its drive
                    Sims3.Gameplay.Core.Lot lot = LotCurrent;
                    if (lot != null && lot.StreetParking != null) lot.StreetParking.FreeParkingSpotForCar(this);
                }
                else CarNpcManager.Singleton.DriveAwayInNpcCar(this, null, LotCurrent);  // the game's own body
                base.Release(true);
                // disposespread: Destroy queued instead (Release(fadeOut) already took the car out of the world)
                if (!spread || !DisposeSpreadDefer(this)) Destroy();
            }
            public void ReleaseOrig() { } // receives CarNpcWithNoDriver.DriveOffscreenAndRelease's original header
        }

        // rule 12-27: a save asked outside a task (a menu click) over a running one is asked again from one task, which waits its turn
        // one record per file asked for, the newest request wins; it leaves the list only when written or told, so a destroyed task loses none
        class SbReq
        {
            public string Name;   // the file (CloudedSaveGuardCore.File), null = none yet: EA's dialog asks
            public bool SaveAs;
            public bool Owed;     // held back by a trip: waits until saving is allowed
            public bool NewName;  // lost its own file: written under a name that is free at the write
        }
        static readonly List<SbReq> sSbList = new List<SbReq>();
        static ObjectGuid sSbTask;   // the one worker that writes the list
        static SbReq sSbNow;         // the worker's record; another one or null = the worker was given up
        // docs/1061 section 7: SaveName has at most one owner task, from before EA's SaveGameSynchronous until all that reads it has run
        static bool sSbHeld;
        static readonly List<ulong> sSbGone = new List<ulong>();   // tasks whose claim the ceiling dropped, until their outermost release
        static ObjectGuid sSbBy;     // the owner (value 0 = a caller outside a task)
        static string sSbReal;       // the player's own SaveName while the owner has another in it, null = unchanged
        static int sSbBroken;        // claims dropped by SbWait's ceiling
        static bool sSbProbed, sSbBlind;   // blind: GetTask is null even for the running task, so null proves no owner dead
        // another task owns SaveName: whoever reads or sets it waits
        // mutant: ["a destroyed owner holds SaveName for good", "SbRestore(); return false;", "return true;"]
        static bool SbLent()
        {
            if (!sSbHeld || sSbBy.Value == Simulator.CurrentTask.Value) return false;
            if (sSbBy.Value == 0 || sSbBlind || Simulator.GetTask(sSbBy) != null) return true;
            SbRestore(); return false;   // destroyed, its finally never ran
        }
        // true = owned from here, give it to SbRelease. false = owned already: by this task (nested call), or by another
        static bool SbClaim()
        {
            if (SbLate() || SbLent() || sSbHeld) return false;
            sSbHeld = true; sSbBy = Simulator.CurrentTask; sSbReal = null;
            if (!sSbProbed && sSbBy.Value != 0)
            {   // once, at the first claim inside a task
                sSbProbed = true; sSbBlind = Simulator.GetTask(sSbBy) == null;
                ShortcutLog("save-barrier: GetTask(current) ok=" + (sSbBlind ? 0 : 1));
            }
            return true;
        }
        // mutant: ["a dead or reset owner leaves its temporary name", "if (sSbReal == null) sSbReal = m.SaveName ?? \"\"; ", ""]
        static void SbSet(Sims3.UI.IOptionsModel m, string name) { if (sSbReal == null) sSbReal = m.SaveName ?? ""; m.SaveName = name; }
        static void SbRelease(bool mine) { if (!mine) return; sSbGone.Remove(Simulator.CurrentTask.Value); if (sSbBy.Value == Simulator.CurrentTask.Value) { sSbHeld = false; sSbReal = null; } }
        // true = this task's claim was dropped under it, nested calls too: it writes no name and no file any more
        static bool SbLate() { return sSbGone.Contains(Simulator.CurrentTask.Value); }
        static void SbDrop() { if (sSbBy.Value != 0) sSbGone.Add(sSbBy.Value); SbRestore(); sSbBroken++; }
        static void SbRestore()
        {
            if (sSbReal != null) try { Sims3.UI.Responder.Instance.OptionsModel.SaveName = sSbReal; } catch (Exception) { }
            sSbHeld = false; sSbReal = null;
        }

        // mutant: ["a file asked for twice is written twice", "sSbList.RemoveAll(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));", ""]
        static void SbAdd(string name, bool saveAs, bool owed)
        {
            sSbList.RemoveAll(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
            sSbList.Add(new SbReq { Name = name, SaveAs = saveAs, Owed = owed });
        }

        // waits for the running save and for the owner, then owns SaveName. A save asked inside a task is written under the name it was
        // asked for, whatever SaveName became while it waited. Returns the name to put back, null = SaveName left alone
        // mutant: ["a save behind a Save As is written to the new name", "SbSet(m, want);", ""]
        // mutant: ["a save that keeps its name claims nothing", "mine = SbClaim();", "if (!string.Equals(want, m.SaveName)) mine = SbClaim();"]
        // mutant: ["a call outside a task reads the owner's name", "m.SaveName = want ?? sSbReal ?? held;", ""]
        static string SbLend(Sims3.UI.IOptionsModel m, string want, ref bool synchronous, ref bool useSaveName, out bool mine)
        {
            mine = false;
            string kind = SgSaveKind();
            bool ignored = CloudedSaveGuardCore.Ignored(false, kind);
            if (SbBusy() || SbLent())   // the pre-work yields too
            {
                if (ignored) SbWait(kind, System.Environment.TickCount, false, want); else SbQueue(kind, want);
            }
            // outside a task the owner is stopped, so this call gets its name and the owner's is put back after it. In a task never:
            // the owner is live, and its restore would leave this name for the next save (the claim below fails instead)
            if (Simulator.CurrentTask.Value == 0 && SbLent())
            {
                string held = m.SaveName ?? "";
                m.SaveName = want ?? sSbReal ?? held;
                synchronous = useSaveName = true;
                return held;
            }
            mine = SbClaim();
            if (!mine || SbBusy() || want == null || ignored || string.Equals(want, SbTarget(useSaveName), StringComparison.OrdinalIgnoreCase)) return null;
            string now = m.SaveName ?? "";
            SbSet(m, want);
            synchronous = useSaveName = true;   // EA's async form would read SaveName after it is put back
            return now;
        }
        static void SbBack(Sims3.UI.IOptionsModel m, string back) { if (back != null && !SbLate()) m.SaveName = back; }
        static void SbGiveBack(Sims3.UI.IOptionsModel m, string back, bool mine) { SbBack(m, back); SbRelease(mine); }

        static bool SbLater(DisposeSaveHook save, bool synchronous, bool forceUseSaveName, bool forceSaveAs)
        {
            // SbLent: the owner may not have reached the gate yet, and SaveName is its business
            if (!Instantiator.kCloudedSaveQueue || synchronous || !SbBusy() && !SbLent() || Simulator.CheckYieldingContext(false)) return false;
            return SbQueueLater(forceSaveAs ? null : SbTarget(forceUseSaveName), forceSaveAs, false);
        }

        // lists a save for the worker, to be written when the running one is done. false = the queue is off
        static bool SbQueueLater(string name, bool saveAs, bool newName)
        {
            if (!Instantiator.kCloudedSaveQueue) return false;
            // a new-name request never replaces one the player made for that file: that one saves the game
            if (!newName || !sSbList.Exists(x => x != sSbNow && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                SbAdd(name, saveAs, false);
                sSbList[sSbList.Count - 1].NewName = newName;
            }
            if (!SbPending())
            {
                SbStart();
                ShortcutLog("save-barrier: queued behind the running save");
            }
            return true;
        }

        static void SbStart()
        {
            sSbThen = null;   // a destroyed task's held quit is not the next one's
            sSbNow = null;
            sSbTask = Simulator.AddObject(new LoopTask(SbWork));
        }

        // EA refuses a save while a modal window is open. The "Saving..." window of the save before this one closes after its write, and
        // a refused try was taken for a failed save: the game went to a second file and the player read "Your save did not work"
        static bool SbWindow()
        {
            try { return Sims3.UI.UIManager.GetModalWindow() != null || Sims3.UI.ScreenGrabController.InProgress; }
            catch (Exception) { return false; }
        }

        static void SbWork()
        {
            SbReq r;
            // a request made while one is written runs after it
            while ((r = sSbList.Find(x => !x.Owed || !SbSaveOff() && !SgSaveRefused((Sims3.Gameplay.UI.OptionsModel)(object)Sims3.UI.Responder.Instance.OptionsModel))) != null)
            {
                sSbNow = r;
                // before SaveName changes: the running save and the other waiters still read it
                int last = System.Environment.TickCount, waited = 0; ulong by = sSbBy.Value;
                // mutant: ["a queued save starts under the first save's window", "(SbBusy() || SbLent() || SbWindow())", "(SbBusy() || SbLent())"]
                while ((SbBusy() || SbLent() || SbWindow()) && !SbTurn("save", ref last, ref waited, ref by)) Simulator.Sleep(0);
                if (sSbNow != r) return;
                if (!sSbList.Contains(r)) continue;   // asked again meanwhile
                sSbToldLate = sSbRelisted = 0;
                // mutant: ["a new-name save is written over whatever took the name", "r.NewName ? SbRetry(r) : ", ""]
                bool ok = r.NewName ? SbRetry(r) : SbWrite(r.Name, r.SaveAs);
                // once more under a new name, never a third time. A held quit failing that stays in the game, as EA's save-and-quit does
                // mutant: ["a relisted save is written a second time", "&& sSbRelisted != Simulator.CurrentTask.Value", ""]
                if (!ok && !r.NewName && sSbList.Contains(r) && sSbRelisted != Simulator.CurrentTask.Value) ok = SbRetry(r);
                if (sSbNow != r) return;   // the ceiling or a world quit gave this one up and told it
                sSbNow = null;
                if (!sSbList.Remove(r) || ok || sSbRelisted == Simulator.CurrentTask.Value) continue;   // asked, owed or listed again: still coming
                if (sSbToldLate != Simulator.CurrentTask.Value) SgNotice(kSbLaterLost);   // else told inside the write already
                if (sSbThen != null && sSbStays != null) sSbStays();
                sSbThen = null;   // EA stays
            }
            Sims3.Gameplay.Function then = sSbThen; sSbThen = null;
            sSbTask = ObjectGuid.InvalidObjectGuid;   // the quit's own hook must let it through
            if (then != null) then();
        }

        // the held quit or load has a ceiling (that of a save gone over, kSbOverMs): a hung save or a destroyed task lets it go, with a warning
        const int kSbHeldMs = 600000;
        static int sSbHeldAt;
        // mutant: ["a hung save holds the quit for ever", "&& unchecked(now - sSbHeldAt) < kSbHeldMs", ""]
        // mutant: ["a destroyed queued save drops the held quit", "SbPending() && ", ""]
        static void SbHeldStep(int now)
        {
            if (sSbThen == null || SbPending() && unchecked(now - sSbHeldAt) < kSbHeldMs) return;
            Sims3.Gameplay.Function then = sSbThen; sSbThen = null;
            // the save it waits for; the others stay listed: a quit tells them (SbHold), edit town writes them later
            SbReq r = sSbNow ?? (sSbList.Count > 0 ? sSbList[0] : null);
            sSbNow = null; sSbTask = ObjectGuid.InvalidObjectGuid;
            if (r != null)
            {
                sSbList.Remove(r);
                SbNoteWrite(r.Name);   // the warning below is drawn over a closing world
                SgNotice(kSbLaterLost);
            }
            Simulator.AddObject(new LoopTask(then));
        }

        const string kSbLaterLost = "Your last save did not happen. Please save again.";
        static ulong sSbToldLate;   // the task a late save already told, so SbWork does not say it twice
        const string kSbNotMade = "This save was not made. Save again.";
        // mutant: ["a late task is told and not tried again", "SbQueueLater(SbAsked(), false, true)", "false"]
        static void SbTellLate(string text = null)
        {
            ulong me = Simulator.CurrentTask.Value;
            if (text != null) { sSbToldLate = me; SgNotice(text); return; }   // a move or trip: told, never queued again
            if (sSbToldLate == me) return;
            sSbToldLate = me;
            if (sSbRelisted == me) return;
            if (!SbQueueLater(SbAsked(), false, true)) { SgNotice(kSbLaterLost); return; }
            sSbRelisted = me;
            SgNotice("Your last save did not finish. It is saved under a new name as soon as that is possible.");
        }
        const string kSbQuitHeld = "Your game is still saving. It quits or loads as soon as the save is done.";

        static bool SbWrite(string name, bool saveAs)
        {
            Sims3.UI.IOptionsModel m = Sims3.UI.Responder.Instance.OptionsModel;
            string now = m.SaveName;
            sSbCancelledBy = 0;
            bool mine = SbClaim();   // SbWork just waited, SbRetry follows with no yield
            if (!mine && SbLent()) return false;   // a dropped worker sets no name under the new owner
            try
            {
                // mutant: ["a queued save lands under whatever name the running one left", "if (name != null) SbSet(m, name);", "if (name != null) { }"]
                if (name != null) SbSet(m, name);
                // synchronous: EA's async form only starts a task and says true, so the held quit would not wait and a failure is never seen
                return m.SaveGame(true, name != null, saveAs) || sSbCancelledBy == Simulator.CurrentTask.Value;
            }
            catch (ResetException) { throw; }
            catch (Exception x) { ShortcutLog("save-barrier: queued save threw " + x.GetType().Name); return false; }
            finally { if (name != null && !SbLate()) m.SaveName = now; SbRelease(mine); }
        }

        static bool SbRetry(SbReq r)
        {
            string name = null;
            try { name = CloudedSaveGuardCore.SepNameIn(r.Name ?? SbTarget(false), CnAny); }
            catch (Exception x) { ShortcutLog("save-barrier: name test threw " + x.GetType().Name); }
            int broken = sSbBroken;
            if (name == null || !SbWrite(name + ".sims3", false)) return false;
            if (broken == sSbBroken) Sims3.UI.Responder.Instance.OptionsModel.SaveName = name + ".sims3";
            SgNotice("Your save did not work, so your game was saved as \"" + name + "\" instead.");
            return true;
        }

        static Sims3.Gameplay.Function sSbThen;   // the quit held back until the queued save is written
        static bool sSbOwnLoad;   // compaction is reloading: its own load is not the player's, never held

        // EA's quits without saving do not wait, so the queued save would die with the world. No hook here may sleep: a save writes task
        // stacks, and a frame of ours must not be in it. So the request is held, and the queued save's task makes it again when it is done.
        static bool sSbLost;   // lost notice still to show
        static bool SbPending() { return Simulator.GetTask(sSbTask) != null; }
        static bool SbHold(Sims3.Gameplay.Function quit)
        {   // these quits end this game: an owed save cannot be written into another one, so it is told
            if (sSbList.Count > 0 && !sSbOwnLoad && !SbPending()) { SgNotice(kSbLaterLost); SbDropAll(); }
            return SbHold(quit, null);
        }
        static Sims3.Gameplay.Function sSbStays;   // undo for a held caller's UI, when the queued save fails and EA stays
        static bool SbHold(Sims3.Gameplay.Function quit, Sims3.Gameplay.Function stays)
        {
            if (sSbOwnLoad || !SbPending()) return false;
            if (sSbThen == null) { SgNotice(kSbQuitHeld); sSbHeldAt = System.Environment.TickCount; }
            sSbThen = quit; sSbStays = stays;   // the newest wins
            return true;
        }

        public static class QuitSaveHook
        {
            public static void LeaveHook() { if (!SbHold(GameStates.TransitionToLeaveInWorld)) LeaveOrig(); }
            public static void LeaveOrig() { } // receives GameStates.TransitionToLeaveInWorld's original header
            public static void QuitHook() { if (!SbHold(GameStates.TransitionToGameStateQuit)) QuitOrig(); }
            public static void QuitOrig() { } // receives GameStates.TransitionToGameStateQuit's original header
            public static void QuitNowHook() { if (!SbHold(GameStates.TransitionToGameStateQuitNoCheck)) QuitNowOrig(); }
            public static void QuitNowOrig() { } // receives GameStates.TransitionToGameStateQuitNoCheck's original header
            public static void LauncherHook() { if (!SbHold(InWorldState.ExplorerExitToLauncher)) LauncherOrig(); }
            public static void LauncherOrig() { } // receives InWorldState.ExplorerExitToLauncher's original header
            // back to the old town after a move: EA allows saves here (PlayFlowState.OnModelInitComplete cleared WorldMoveRequested)
            public static void MovingHook() { if (!SbHold(GameStates.TransitionToLoadMovingSave)) MovingOrig(); }
            public static void MovingOrig() { } // receives GameStates.TransitionToLoadMovingSave's original header
            // Load of another save from inside the game: the world goes too
            public static void ReloadHook(string file, Sims3.UI.GameEntry.SaveGameMetadata meta, InWorldState.SubState state, bool flag) { if (!SbHold(delegate { GameStates.TransitionToGameStateReloadWorld(file, meta, state, flag); })) ReloadOrig(file, meta, state, flag); }
            public static void ReloadOrig(string file, Sims3.UI.GameEntry.SaveGameMetadata meta, InWorldState.SubState state, bool flag) { } // receives GameStates.TransitionToGameStateReloadWorld's original header
        }

        public class DisposeSaveHook
        {
            public bool SaveHook(bool synchronous, bool forceUseSaveName, bool forceSaveAs)
            {
                // save guard R6.1: waits or refuses before any pre-work (CloudedSaveBarrier.cs)
                if (SbLater(this, synchronous, forceUseSaveName, forceSaveAs)) return true;
                string want = forceSaveAs ? null : SbTarget(forceUseSaveName);   // as asked, before any wait
                if (SbOptionsRefused(forceUseSaveName, forceSaveAs)) return false;
                try { PatchCounters(); DisposeSpreadFlush(); } catch (Exception) { } // never block a save
                try { SeasonImposterFlush(); } catch (Exception) { } // seasonimposter: the save holds fresh imposters (SeasonImposter.cs)
                try { PreferredServiceSweep(); } catch (Exception) { } // preferredservice (EaFixes.cs)
                try { FirePitChairSweep(); } catch (Exception) { } // firepitchair (EaFixes.cs)
                try { OdFlushAll(); } catch (Exception) { } // unseenoutfitdefer: every waiting outfit is on its Sim before the save (UnseenOutfitDefer.cs)
                try { DeadRefSavePass(); } catch (Exception) { } // deadrefsweep: cheap final pass, the rest is spread hourly (DeadRefs.cs)
                SaveFreeze("options"); // docs/412 §3.1: no clouding step starts in EA's pre-write yield (G3); the save barrier (LoadSaveManager forwarders) settles
                try { BsSavePageIn(); } catch (Exception) { } // born script state: logs what is still held; pages nothing in (docs/370 §64.6, CloudedBornScript.cs)
                try { FpSaveFlush(); } catch (Exception) { } // farsimt3: every parked Sim unparked and woken, no task saved inside our sleep (FarSimPark.cs)
                try { FarSaveFlush(); } catch (Exception) { } // farobjlot: no lot is parked while EA writes (FarSidecar.cs, docs/358 §10)
                try { BuSaveAttach(); } catch (Exception) { } // born cemeteries: parked urn logics ride in the write as vanilla's (CloudedBornUrn.cs)
                bool saved;
                string back = null;
                bool mine = false;
                try
                {
                    try
                    {
                        back = SbLend(Sims3.UI.Responder.Instance.OptionsModel, want, ref synchronous, ref forceUseSaveName, out mine);
                        saved = SaveOrig(synchronous, forceUseSaveName, forceSaveAs);
                    }
                    finally { if (!SbBusy()) SaveThaw(); } // not for a save refused inside a running one; a save cancelled before EA's write (G3 gate) thaws too; a travel save stays frozen
                    try { if (!SbLate()) FarSaveDone(saved); } catch (Exception) { } // far sidecar block of this save (FarSidecar.cs); late = a newer save owns the current key
                    try { BuSaveDetach(); } catch (Exception) { } // no-op while EA's save is still in progress (CbStep detaches later)
                    try { if (saved) StoneSidecarSave(); } catch (Exception) { } // docs/924 §4: the stone lot into the same per-save sidecar (CloudedWeatherStone.cs)
                }
                finally
                {
                    SbBack(Sims3.UI.Responder.Instance.OptionsModel, back);
                    try { PlayedSyncKey(); } catch (Exception) { } // Save As: the played-household sidecar follows the new name (PlayedHouseholds.cs)
                    SbGiveBack(Sims3.UI.Responder.Instance.OptionsModel, back, mine);
                }
                return saved;
            }
            // v0.3.5 body of SaveHook, kept for saves with a Sim asleep in it (SsRemap lands the frame here by IL checksum; docs/1021 §5)
            public bool SaveHook_v035(bool synchronous, bool forceUseSaveName, bool forceSaveAs)
            {
                try { PatchCounters(); DisposeSpreadFlush(); } catch (Exception) { } // never block a save
                try { SeasonImposterFlush(); } catch (Exception) { } // seasonimposter: the save holds fresh imposters (SeasonImposter.cs)
                try { PreferredServiceSweep(); } catch (Exception) { } // preferredservice (EaFixes.cs)
                try { FirePitChairSweep(); } catch (Exception) { } // firepitchair (EaFixes.cs)
                try { OdFlushAll(); } catch (Exception) { } // unseenoutfitdefer: every waiting outfit is on its Sim before the save (UnseenOutfitDefer.cs)
                try { DeadRefSavePass(); } catch (Exception) { } // deadrefsweep: cheap final pass, the rest is spread hourly (DeadRefs.cs)
                try { RecloudSavePageIn(); } catch (Exception) { } // re-cloud D3: changed re-clouded lots page in before EA writes (CloudedRecloud.cs; no-op without re-clouded lots)
                try { BsSavePageIn(); } catch (Exception) { } // born script state: born lots page in while a world-file logic is held (CloudedBornScript.cs)
                try { BuSaveAttach(); } catch (Exception) { } // born cemeteries: parked urn logics ride in the write as vanilla's (CloudedBornUrn.cs)
                bool saved = SaveOrig(synchronous, forceUseSaveName, forceSaveAs);
                try { BuSaveDetach(); } catch (Exception) { } // no-op while EA's save is still in progress (CbStep detaches later)
                try { PlayedSyncKey(); } catch (Exception) { } // Save As: the played-household sidecar follows the new name (PlayedHouseholds.cs)
                return saved;
            }
            public bool SaveOrig(bool synchronous, bool forceUseSaveName, bool forceSaveAs) { return false; } // OptionsModel.SaveGame(bool, bool, bool)
        }

        // Agent trigger (repros.json *-disposespread-*). "fade": up to n unseen homeless NPC Sims fade out and are destroyed in
        // one alarm tick (stress: forced burst through hook 1); "gohome": the same Sims sent home through Sim.MakeSimGoHome
        // (the game's own leave path, bursts only where they arrive together); "cars": up to n traffic cars told to drive off
        // (their own cleanup alarm's flag). Returns how many it picked.
        public static string DisposeSpreadNow(string mode, int n)
        {
            int picked = 0;
            if (mode == "cars")
            {
                System.Reflection.MethodInfo off = typeof(CarNpcWithNoDriver).GetMethod("TriggerRouteAwayAndDestroy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                foreach (CarNpcWithNoDriver car in Sims3.Gameplay.Queries.GetObjects<CarNpcWithNoDriver>())
                {
                    if (picked >= n) break;
                    if (car.InWorld && !car.ShouldDriveOff) { off.Invoke(car, null); picked++; }
                }
                return "cars told to drive off: " + picked;
            }
            if (mode != "fade" && mode != "gohome") return "unknown mode " + mode + " (fade, gohome, cars)";
            foreach (Sim sim in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (picked >= n) break;
                if (sim.LotHome != null || sim.SimDescription.IsBonehilda || !sim.InWorld || !DisposeSpreadUnseen(sim) || !TownieUnseen(sim, null)) continue;
                if (mode == "fade") sim.FadeOut(false, true);
                else if (!Sim.MakeSimGoHome(sim, false)) continue;
                picked++;
            }
            return mode + ": " + picked + " Sims";
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12264 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The repro's buy_object step puts the jukebox (the stereo, the DJ booth) on the home lot; undo puts back what the step changed.
    public static partial class Handlers
    {
        static void RegisterForceJukebox()
        {
            Dispatcher.Register("jukestay_force", delegate (Args a) { return FjbRun(a, 0); });
            Dispatcher.Register("playlistcancel_force", delegate (Args a) { return FjbRun(a, 1); });
            Dispatcher.Register("playlistfirst_force", delegate (Args a) { return FjbRun(a, 2); });
            Dispatcher.Register("jukecouples_force", delegate (Args a) { return FjbRun(a, 3); });
            Dispatcher.Register("jukesilent_force", delegate (Args a) { return FjbRun(a, 4); });
            Dispatcher.Register("djsilent_force", delegate (Args a) { return FjbRun(a, 5); });
        }

        static readonly string[] kFjbSwitch = { "jukestay", "playlistcancel", "playlistfirst", "jukecouples", "jukesilent", "djsilent" };
        const int kFjbFirstSlot = 115553;
        const BindingFlags kFjbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate void FjbLotFn(Sim s, Lot from, Lot to);
        delegate void FjbVoidFn();
        delegate void FjbClickFn(Sims3.UI.WindowBase sender, Sims3.UI.UIButtonClickEventArgs e);
        delegate void FjbUpgradeFn(Upgrade a, Upgrade b);
        static int[] sFjbBase;
        static bool sFjbSet, sFjbShown;
        static Jukebox sFjbBox;
        static Stereo sFjbStereo, sFjbOwn;  // sFjbOwn: bought by the test
        static DJTurntable sFjbDj;
        static List<ISongData> sFjbOld;
        static readonly List<Sim> sFjbHeld = new List<Sim>();
        static Lot sFjbLot;
        static Vector3 sFjbBack;
        static Vector3 sFjbBoxBack;
        static string sFjbWhat;
        static bool sFjbBug;

        static object FjbGet(object o, Type t, string f) { return t.GetField(f, kFjbAll).GetValue(o); }
        static Delegate FjbFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFjbAll)); }  // bind-ok: EA's concrete methods

        static T FjbHome<T>() where T : class, IGameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse) return t;
            throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
        }

        // A stereo that sends music itself: the radio of a beach towel is a Stereo too, and EA gives it no broadcast.
        static Stereo FjbRealStereo()
        {
            foreach (Stereo s in Sims3.Gameplay.Queries.GetObjects<Stereo>(Household.ActiveHousehold.LotHome))
                if (s.InWorld && !s.InUse && !s.IsCheapVariant && !s.IsCommunityVariant && !s.Repairable.Broken) return s;
            foreach (Sims3.SimIFace.BuildBuy.BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("stereo") < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                Stereo s = g as Stereo;
                if (s == null || s.IsCheapVariant || s.IsCommunityVariant) { if (g != null) g.Destroy(); continue; }
                sFjbOwn = s;
                FjbTo(s, sFjbBox.Position);
                return s;
            }
            throw new McpException("setup: no ordinary stereo in the catalogue");
        }

        static void FjbTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        // A grown human of the household; his own choices are off until undo.
        static Sim FjbMember()
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsPregnant || s.LotCurrent != s.LotHome || sFjbHeld.Contains(s)) continue;
                return FjbHold(s);
            }
            throw new McpException("no grown Sim of the household at home");
        }

        static Sim FjbHold(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            s.Autonomy.IncrementAutonomyDisabled();
            sFjbHeld.Add(s);
            return s;
        }

        static Sim FjbNpc()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !sFjbHeld.Contains(s) && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.IsSleeping && s.Household != null && s.Parent == null)
                    return FjbHold(s);
            throw new McpException("no idle adult NPC in the world");
        }

        static List<ISongData> FjbSongs(int n)
        {
            List<ISongData> l = new List<ISongData>();
            foreach (ISongData s in Jukebox.SongData.sAllSongs) { if (l.Count == n) break; l.Add(s); }
            if (l.Count < n) throw new McpException("the game has only " + l.Count + " jukebox songs");
            return l;
        }

        static object FjbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFjbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FjbUndo(); sFjbSet = true; FjbSetup(part); return r; }
            if (op == "undo") { r["undone"] = sFjbSet; FjbUndo(); return r; }
            if (!sFjbSet) throw new McpException(sw + "_force: run op setup first");
            if (op == "cancel" && part == 1) { FjbCancel(true); r["closed"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int ws = kFjbFirstSlot + 3 * part;
            if (c == null || c.Length <= ws + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFjbBase = (int[])c.Clone(); FjbTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo" + (part == 1 ? "|cancel" : ""));
            if (sFjbBase == null) throw new McpException(sw + "_force: run op trigger before read");
            FjbRead(part);
            int would = c[ws] - sFjbBase[ws], fixd = c[ws + 1] - sFjbBase[ws + 1], err = c[ws + 2] - sFjbBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFjbBug ? "BROKEN" : fixd > 0 && would == 0 && !sFjbBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFjbWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FjbSetup(int part)
        {
            if (part == 5)
            {
                sFjbDj = FjbHome<DJTurntable>();
                if (sFjbDj.TurnedOn) throw new McpException("setup: the DJ booth is on");
                if (sFjbDj.SoundBroadcaster != null) FjbDjQuiet();
                return;
            }
            sFjbBox = FjbHome<Jukebox>();
            sFjbBox.TurnOff(false);
            switch (part)
            {
                case 0:
                    foreach (Lot l in LotManager.AllLots)
                        if (l.IsCommunityLot && !l.IsWorldLot && l.GetObjects<Jukebox>().Length == 0 && l.GetSimsCount() == 0) { sFjbLot = l; break; }
                    if (sFjbLot == null) throw new McpException("no empty community lot without a jukebox");
                    Sim m = FjbMember();
                    sFjbBack = m.Position; sFjbBoxBack = sFjbBox.Position;
                    Vector3 mid = sFjbLot.GetCenterPosition();
                    FjbTo(sFjbBox, mid);
                    FjbTo(m, mid);
                    break;  // the lots of both are read at the trigger, one step later
                case 1:
                case 2:
                    sFjbOld = sFjbBox.JukeBoxPlayList;
                    sFjbBox.JukeBoxPlayList = FjbSongs(3);
                    break;
                case 3:
                    Sim x = FjbMember(), y = FjbNpc();
                    FjbTo(x, sFjbBox.Position); FjbTo(y, sFjbBox.Position);
                    foreach (Sim s in sFjbHeld) { s.Motives.MaxEverything(); s.Motives.SetValue(Sims3.Gameplay.Autonomy.CommodityKind.Fun, -40f); }  // with full fun a dance can end by itself
                    sFjbBox.TurnOn(false);
                    if (!sFjbBox.IsTurnedOn()) throw new McpException("the jukebox does not turn on");
                    if (!x.InteractionQueue.Add(new Stereo.DanceTogetherA.Definition(sFjbBox).CreateInstance(y, x, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true)))
                        throw new McpException("the dance was not put on the list");
                    break;
                case 4:
                    sFjbStereo = FjbRealStereo();
                    if (sFjbStereo.IsTurnedOn()) sFjbStereo.TurnOff();
                    break;
            }
        }

        static void FjbTrigger(int part)
        {
            Jukebox j = sFjbBox;
            switch (part)
            {
                case 0:
                {
                    Sim m = sFjbHeld[0], other = null;
                    if (j.LotCurrent != sFjbLot || m.LotCurrent != sFjbLot) throw new McpException("setup: the jukebox or the Sim is not on the community lot");
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.Household != m.Household) { other = s; break; }
                    if (other == null) throw new McpException("setup: no NPC in the world");
                    FjbLotFn left = (FjbLotFn)FjbFn(typeof(FjbLotFn), j, typeof(Jukebox), "OnLotChanged");
                    j.TurnOn(false);
                    if (!j.IsTurnedOn()) throw new McpException("setup: the jukebox does not turn on");
                    left(other, sFjbLot, null);  // EA's event for an NPC who leaves
                    sFjbBug = !j.IsTurnedOn();
                    j.TurnOn(false);
                    left(m, sFjbLot, null);  // the same for the last one of the household
                    if (j.IsTurnedOn()) throw new McpException("control: the jukebox stays on after the last Sim of the household has left");
                    sFjbWhat = "an NPC leaves, a Sim of the household stays: the music stops " + sFjbBug;
                    break;
                }
                case 1:
                    sFjbShown = false;
                    RunAsync("Set Playlist", delegate
                    {
                        // what EA's order does with the answer
                        Jukebox box = sFjbBox;
                        List<ISongData> got = Sims3.UI.View.SetPlayListDialog.Show(box.ObjectId, Jukebox.SongData.sAllSongs, box.JukeBoxPlayList);
                        if (sFjbBox == box) box.JukeBoxPlayList = got;  // not after undo
                        sFjbShown = true;
                    });
                    break;
                case 2:
                {
                    // what "Play Playlist" sets, then the one call in it that picks the song
                    j.TurnOnNoPlayState();
                    j.PlayListPointer = 0;
                    j.JukeboxState = Jukebox.JukeBoxStates.SongsPlaylistStart;
                    ((FjbVoidFn)FjbFn(typeof(FjbVoidFn), j, typeof(Jukebox), "Play_PlayList"))();
                    sFjbBug = j.PlayListPointer != 0;
                    sFjbWhat = "the first song played is number " + (j.PlayListPointer + 1) + " of " + j.JukeBoxPlayList.Count;
                    break;
                }
                case 3:
                    if (!(sFjbHeld[0].CurrentInteraction is Stereo.DanceTogetherA)) throw new McpException("setup: the couple does not dance yet");
                    j.TurnOff(false);
                    break;
                case 4:
                {
                    // the reset of the jukebox, and the wiring of a stereo that is off
                    j.SetObjectToReset();
                    ((FjbUpgradeFn)FjbFn(typeof(FjbUpgradeFn), sFjbStereo, typeof(Stereo), "UpgradeChangedCallback"))(Upgrade.None, Upgrade.WireHouseWithSpeakers);
                    break;
                }
                case 5:
                    sFjbDj.SetObjectToReset();
                    break;
            }
        }

        static void FjbRead(int part)
        {
            Jukebox j = sFjbBox;
            switch (part)
            {
                case 1:
                {
                    if (!sFjbShown) throw new McpException("setup: the dialog is still open");
                    int n = j.JukeBoxPlayList == null ? 0 : j.JukeBoxPlayList.Count;
                    sFjbBug = n == 0;
                    sFjbWhat = "after Cancel the playlist of 3 songs has " + n;
                    break;
                }
                case 3:
                    // off: the dance goes on and nobody has told him to stop; on: he was told to
                    sFjbBug = sFjbHeld[0].CurrentInteraction is Stereo.DanceTogetherA && !sFjbHeld[0].HasExitReason(ExitReason.Default);
                    if (!sFjbBug && ModOn("jukecouples") != true) throw new McpException("setup: the dance ended by itself, no verdict");
                    sFjbWhat = "with the jukebox off the couple still dances " + sFjbBug;
                    break;
                case 4:
                {
                    if (j.IsTurnedOn() || sFjbStereo.IsTurnedOn()) throw new McpException("setup: one of the two is on");
                    bool box = j.SoundBroadcaster != null, st = sFjbStereo.SoundBroadcaster != null;
                    if (box != st) throw new McpException("only one of the two: jukebox off sends music " + box + ", stereo off (" + sFjbStereo.GetType().Name + ") sends music " + st);
                    sFjbBug = box;
                    sFjbWhat = "a jukebox and a stereo that are off count as music " + sFjbBug;
                    break;
                }
                case 5:
                    if (sFjbDj.TurnedOn) throw new McpException("setup: the DJ booth is on");
                    sFjbBug = sFjbDj.SoundBroadcaster != null;
                    sFjbWhat = "a DJ booth that was reset and is off counts as music " + sFjbBug;
                    break;
            }
        }

        static void FjbDjQuiet() { ((FjbVoidFn)FjbFn(typeof(FjbVoidFn), sFjbDj, typeof(DJTurntable), "ResetBroadcaster"))(); }

        // "Set Playlist" while it is on screen, else null. Found through its own event handlers: DialogButtons did not list this window's
        // Cancel and OK (they sit in a Sims3CustomDialog inside the window), so respond_dialog could not press them.
        static Sims3.UI.View.SetPlayListDialog FjbWindow()
        {
            IDictionary all = typeof(Sims3.UI.UIManager).GetField("mEventRegistry", kFjbAll).GetValue(null) as IDictionary;
            if (all == null) return null;
            FieldInfo handlers = typeof(Sims3.UI.UIManager).Assembly.GetType("Sims3.UI.UIEventHandlerGlueBase").GetField("mEventHandlers", kFjbAll);
            foreach (object data in all.Values)
            {
                IDictionary calls = data == null ? null : data.GetType().GetField("EventTypesAndCallbacks").GetValue(data) as IDictionary;
                if (calls == null) continue;
                foreach (object glue in calls.Values)
                    foreach (Delegate d in (List<Delegate>)handlers.GetValue(glue))
                    {
                        Sims3.UI.View.SetPlayListDialog w = d == null ? null : d.Target as Sims3.UI.View.SetPlayListDialog;
                        if (w != null && w.ModalDialogWindow != null) return w;
                    }
            }
            return null;
        }

        // What a click on Cancel runs.
        static void FjbCancel(bool must)
        {
            Sims3.UI.View.SetPlayListDialog w = FjbWindow();
            if (w == null) { if (must) throw new McpException("\"Set Playlist\" is not open"); return; }
            Sims3.UI.WindowBase win = w.ModalDialogWindow;
            Sims3.UI.UIButtonClickEventArgs e = new Sims3.UI.UIButtonClickEventArgs();
            e.Init(kButtonClick, win, win, (int)w.CancelID, 0, 0, 0f, 0f, 0f, 0f, false, null);
            ((FjbClickFn)FjbFn(typeof(FjbClickFn), w, typeof(Sims3.UI.View.SetPlayListDialog), "OnCancel"))(win, e);
            if (FjbWindow() != null) throw new McpException("\"Set Playlist\" is still open after Cancel");
        }

        static void FjbUndo()
        {
            FjbCancel(false);
            if (sFjbDj != null && !sFjbDj.HasBeenDestroyed && !sFjbDj.TurnedOn) FjbDjQuiet();
            if (sFjbBox != null && !sFjbBox.HasBeenDestroyed)
            {
                sFjbBox.TurnOff(false);
                if (sFjbOld != null) sFjbBox.JukeBoxPlayList = sFjbOld;
                if (sFjbLot != null) FjbTo(sFjbBox, sFjbBoxBack);
                if (sFjbBox.SoundBroadcaster != null) ((FjbVoidFn)FjbFn(typeof(FjbVoidFn), sFjbBox, typeof(Jukebox), "ResetBroadcaster"))();
            }
            if (sFjbStereo != null && !sFjbStereo.HasBeenDestroyed && !sFjbStereo.IsTurnedOn()) sFjbStereo.TurnOffMusicBroadcaster();
            foreach (Sim s in sFjbHeld)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.Autonomy.DecrementAutonomyDisabled();
                if (sFjbLot != null) FjbTo(s, sFjbBack);
            }
            sFjbHeld.Clear();
            if (sFjbOwn != null && !sFjbOwn.HasBeenDestroyed) sFjbOwn.Destroy();
            sFjbOwn = null;
            sFjbBox = null; sFjbStereo = null; sFjbDj = null; sFjbOld = null; sFjbLot = null; sFjbWhat = null;
            sFjbBug = sFjbSet = false; sFjbBase = null;
        }
    }
}

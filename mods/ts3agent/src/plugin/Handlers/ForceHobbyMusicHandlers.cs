using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;

namespace Ts3Agent
{
    // Forced repros for docs/8204 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, test objects are new; both are cleaned up at the end.
    public static partial class Handlers
    {
        static void RegisterForceHobbyMusic()
        {
            Dispatcher.Register("lasttip_force", delegate (Args a) { return FhmRun(a, 0); });
            Dispatcher.Register("harpcolorkeep_force", delegate (Args a) { return FhmRun(a, 1); });
            Dispatcher.Register("jamstereofree_force", delegate (Args a) { return FhmRun(a, 2); });
            Dispatcher.Register("violinsoundstop_force", delegate (Args a) { return FhmRun(a, 3); });
            Dispatcher.Register("readsleepgain_force", delegate (Args a) { return FhmRun(a, 4); });
            Dispatcher.Register("sheetrelearn_force", delegate (Args a) { return FhmRun(a, 5); });
        }

        static readonly string[] kFhmSwitch = { "lasttip", "harpcolorkeep", "jamstereofree", "violinsoundstop", "readsleepgain", "sheetrelearn" };
        static readonly int[] kFhmWould = { 69100, 69103, 69106, 69109, 69112, 69115 };
        const BindingFlags kFhmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhmBase;
        static bool sFhmSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FhmPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FhmObj<T>(ProductVersion pack, params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n, pack) as GameObject;
                T t = g as T;
                if (t != null) { sFhmMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFhmMade = new List<GameObject>();
        delegate void FhmVoidFn();
        static object FhmGet(object o, Type t, string f) { return t.GetField(f, kFhmAll).GetValue(o); }
        static void FhmSet(object o, Type t, string f, object v) { t.GetField(f, kFhmAll).SetValue(o, v); }
        static Delegate FhmFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhmAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhmMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhmAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFhmSim, sFhmB;
        static Sims3.Gameplay.Objects.HobbiesSkills.Guitar sFhmGuitar;
        static StereoCommunity sFhmStereo;
        static bool sFhmBug, sFhmAdded, sFhmGuitarSkill, sFhmAuto;
        static string sFhmWhat, sFhmSong;
        static readonly List<Sim> sFhmNot = new List<Sim>();

        // lasttip, SIMULATED: EA's own Watch order with the values it has when the music ends (decided to tip, finished, the case is out).
        // It runs in the watcher's own task because EA's two ending calls, and our hook in the first, act for the Sim whose task it is.
        // Nobody plays, and nobody walks to a performer.
        public class FhmEnd : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();
            [DoesntRequireTuning]
            public class Definition : InteractionDefinition<Sim, Sim, FhmEnd>
            {
                protected override string GetInteractionName(Sim a, Sim t, InteractionObjectPair iop) { return "Test: end of a concert"; }
                protected override bool Test(Sim a, Sim t, bool auto, ref GreyedOutTooltipCallback tip) { return true; }
            }

            protected override bool Run()
            {
                try { FhmEndNow(Actor); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFhmBug = false; sFhmWhat = "test failed: " + e.GetType().Name + (e.TargetSite != null ? " in " + e.TargetSite.Name : ""); }
                return true;
            }
        }

        static void FhmEndNow(Sim a)
        {
            Type gt = typeof(Sims3.Gameplay.Objects.HobbiesSkills.Guitar);
            InteractionInstance w = FhmMake(gt.GetNestedType("Watch", kFhmAll), sFhmGuitar, a);
            FhmDeep(w, "mPlayer").SetValue(w, sFhmSim);
            FhmDeep(w, "mPlayInstance").SetValue(w, FhmMake(gt.GetNestedType("PlayForTips", kFhmAll), sFhmGuitar, sFhmSim));
            FieldInfo st = FhmDeep(w, "mTippingStatus");
            st.SetValue(w, Enum.ToObject(st.FieldType, 1));  // decided to tip
            FhmVoidFn add = (FhmVoidFn)FhmFn(typeof(FhmVoidFn), sFhmGuitar, typeof(MusicalInstrument), "AddWatcher"), leave = (FhmVoidFn)FhmFn(typeof(FhmVoidFn), sFhmGuitar, typeof(MusicalInstrument), "RemoveWatcher");
            FhmEndFn end = (FhmEndFn)FhmFn(typeof(FhmEndFn), w, st.DeclaringType, "SongFinished");
            List<InteractionInstance> q = (List<InteractionInstance>)FhmDeep(a.InteractionQueue, "mInteractionList").GetValue(a.InteractionQueue);
            InteractionInstance mine = a.CurrentInteraction;
            int had = sFhmSim.FamilyFunds;
            q[0] = w;  // the watching is his current order
            try
            {
                w.AcquireStateMachine("Guitar", AnimationPriority.kAPNormal);
                w.SetActorAndEnter("x", a, "Enter");
                w.AnimateSim("Watch");
                add();
                a.AddExitReason(ExitReason.Finished);  // as PerformerDone does
                leave();
                end(true, true);
            }
            finally
            {
                int at = q.IndexOf(w);
                if (at >= 0) q[at] = mine;
                w.Cleanup();
            }
            int got = sFhmSim.FamilyFunds - had;
            if (got != 0) sFhmSim.ModifyFunds(-got);
            sFhmBug = got <= 0;
            sFhmWhat = "watcher who had decided to tip left without tipping " + sFhmBug + " (SIMULATED end of a concert)";
        }

        delegate void FhmEndFn(bool stopWatching, bool ableToTip);

        static FieldInfo FhmDeep(object o, string name)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, kFhmAll | BindingFlags.DeclaredOnly); if (f != null) return f; }
            throw new McpException("force step: field " + name + " not found");
        }

        static object FhmRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhmSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhmUndo(); sFhmSet = true; FhmSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhmSet; FhmUndo(); return r; }
            if (!sFhmSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 69117) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhmBase = (int[])c.Clone(); FhmTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhmBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhmWould[part];
            int would = c[ws] - sFhmBase[ws], fixd = c[ws + 1] - sFhmBase[ws + 1], err = c[ws + 2] - sFhmBase[ws + 2];
            bool bug;
            string detail = FhmRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhmSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhmSwitch[part];
            sFhmSim = FhmPick();
            switch (sw)
            {
                case "lasttip":
                {
                    sFhmB = FhmPick(sFhmSim);
                    Lot far = null;
                    foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && (far == null || new List<Sim>(l.GetSims()).Count < new List<Sim>(far.GetSims()).Count)) far = l;
                    if (far == null) throw new McpException("lasttip_force: no community lot");
                    TstgHold(sFhmSim, true);
                    TstgHold(sFhmB, true);
                    TstgPlace(sFhmSim, far);
                    TstgBeside(sFhmB, sFhmSim, 4f);
                    if (!sFhmSim.SkillManager.HasElement(SkillNames.Guitar)) { sFhmSim.SkillManager.AddElement(SkillNames.Guitar); sFhmGuitarSkill = true; }
                    sFhmGuitar = GlobalFunctions.CreateObjectOutOfWorld("musicalInstrumentGuitar", ProductVersion.BaseGame) as Sims3.Gameplay.Objects.HobbiesSkills.Guitar;
                    if (sFhmGuitar == null) sFhmGuitar = FhmObj<Sims3.Gameplay.Objects.HobbiesSkills.Guitar>(ProductVersion.BaseGame);
                    else sFhmMade.Add(sFhmGuitar);
                    break;
                }
                case "jamstereofree":
                {
                    foreach (StereoCommunity s in Sims3.Gameplay.Queries.GetObjects<StereoCommunity>())
                    {
                        if (!s.InWorld || s.LotCurrent == null || !s.LotCurrent.IsCommunityLot) continue;
                        bool busy = false;
                        foreach (Sim a in s.LotCurrent.GetSims()) if (a.CurrentInteraction != null && a.CurrentInteraction.Target is MusicalInstrument) busy = true;
                        if (!busy) { sFhmStereo = s; break; }
                    }
                    if (sFhmStereo == null) throw new McpException("jamstereofree_force: no community stereo on a lot without a player");
                    sFhmAuto = (bool)FhmGet(sFhmStereo, typeof(StereoCommunity), "mUserHasAutoEnabled");
                    break;
                }
                case "readsleepgain":
                {
                    sFhmB = FhmPick(sFhmSim);
                    for (int i = 0; i < 40 && sFhmB.SkillManager.HasElement(SkillNames.Logic); i++) { sFhmNot.Add(sFhmB); sFhmNot.Add(sFhmSim); sFhmB = FhmPick(sFhmNot.ToArray()); }
                    sFhmB.SkillManager.AddElement(SkillNames.Logic);
                    sFhmAdded = true;
                    break;
                }
                case "sheetrelearn":
                {
                    for (int i = 0; i < 40 && sFhmSim.SkillManager.HasElement(SkillNames.Guitar); i++) { sFhmNot.Add(sFhmSim); sFhmSim = FhmPick(sFhmNot.ToArray()); }
                    sFhmSim.SkillManager.AddElement(SkillNames.Guitar);
                    sFhmGuitarSkill = true;
                    break;
                }
            }
        }

        static void FhmTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhmSwitch[part];
            switch (sw)
            {
                case "lasttip":
                {
                    if (!sFhmSim.Inventory.TryToAddTemporary(sFhmGuitar)) throw new McpException("lasttip_force: the guitar was refused");
                    GameObject box = GlobalFunctions.CreateObjectOutOfWorld("GuitarCase") as GameObject;
                    if (box == null) throw new McpException("lasttip_force: no guitar case");
                    sFhmMade.Add(box);
                    // EA's GiveTip wants him 1.25 m or more from the case, facing it
                    box.SetPosition(sFhmB.Position + sFhmB.ForwardVector * 1.3f);
                    box.SetForward(-sFhmB.ForwardVector);
                    box.AddToWorld();
                    FhmDeep(sFhmGuitar, "mTipJar").SetValue(sFhmGuitar, box);
                    sFhmWhat = "the test order has not ended";
                    sFhmBug = false;
                    if (!sFhmB.InteractionQueue.AddNext(FhmEnd.Singleton.CreateInstance(sFhmB, sFhmB, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("lasttip_force: the test order was not queued");
                    break;
                }
                case "harpcolorkeep":
                {
                    LaserHarp h = FhmObj<LaserHarp>(ProductVersion.EP11, "harpLaser");
                    Vector3 blue = new Vector3(0.1f, 0.2f, 0.9f), red = new Vector3(0.9f, 0.1f, 0.1f);
                    h.LaserColor = blue; h.LaserIdleColor = red;
                    h.OnStartup();  // as at a load
                    sFhmBug = (h.LaserColor - blue).LengthSqr() > 0.01f || (h.LaserIdleColor - red).LengthSqr() > 0.01f;
                    sFhmWhat = "picked laser colours lost at the start of the object " + sFhmBug;
                    break;
                }
                case "jamstereofree":
                {
                    FhmSet(sFhmStereo, typeof(StereoCommunity), "mUserHasAutoEnabled", true);
                    FhmSet(sFhmStereo, typeof(StereoCommunity), "mNumJammersInRoom", 1);  // what a player who was reset leaves behind
                    sFhmBug = !sFhmStereo.AutoTurnOnOffEnabled();
                    sFhmWhat = "community stereo kept silent although nobody plays " + sFhmBug;
                    break;
                }
                case "violinsoundstop":
                {
                    Type vt = typeof(Sims3.Store.Objects.Violin), pt = vt.GetNestedType("Play", kFhmAll);
                    // the class is there without the Store content; any model will do
                    Sims3.Store.Objects.Violin v = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Store.Objects.Violin,Sims3StoreObjects", null) as Sims3.Store.Objects.Violin;
                    if (v == null) v = FhmObj<Sims3.Store.Objects.Violin>(ProductVersion.BaseGame, "violin", "Violin");
                    else sFhmMade.Add(v);
                    InteractionInstance play = FhmMake(pt, v, sFhmSim);
                    ObjectSound s = new ObjectSound(v.ObjectId, "guitar_loop_lvl1");
                    FhmSet(v, vt, "mSoundHandle", s);  // as while a piece is playing
                    FhmMake(pt, v, sFhmSim).Cleanup();  // a second order that waited and is cancelled
                    if (FhmGet(v, vt, "mSoundHandle") == null) throw new McpException("violinsoundstop_force: a waiting order that was cancelled silenced the violin");
                    FieldInfo st = typeof(InteractionInstance).GetField("mInteractionState", kFhmAll);
                    st.SetValue(play, Enum.Parse(st.FieldType, "StandardEntry"));  // the one who plays
                    play.Cleanup();
                    sFhmBug = FhmGet(v, vt, "mSoundHandle") != null;
                    sFhmWhat = "violin sound left on after the player was cut off " + sFhmBug;
                    break;
                }
                case "readsleepgain":
                {
                    Type t = typeof(Sims3.Gameplay.Objects.Beds.Bed).GetNestedType("Bed_ReadToSleep", kFhmAll);
                    InteractionInstance read = FhmMake(t, sFhmB, sFhmSim);
                    FieldInfo st = typeof(InteractionInstance).GetField("mInteractionState", kFhmAll);
                    st.SetValue(read, Enum.Parse(st.FieldType, "StandardEntry"));  // the reading has begun
                    sFhmB.SkillManager.StartSkillGain(SkillNames.Logic, 1f);  // as BookSkill.ReadPreLoop does for the listener
                    read.Cleanup();  // a reset of the reader
                    sFhmBug = sFhmB.SkillManager.GetElement(SkillNames.Logic).SkillGainRate > 0f;
                    sFhmWhat = "listener still learns after the reader was cut off " + sFhmBug;
                    break;
                }
                case "sheetrelearn":
                {
                    SheetMusicData song = null;
                    foreach (SheetMusicData d in BookData.SheetMusicDataList.Values) if (d.SkillName == SkillNames.Guitar && d.Composition != null && d.SkillLevel > 1 && !sFhmSim.ReadBookDataList.ContainsKey(d.ID)) { song = d; break; }
                    if (song == null) throw new McpException("sheetrelearn_force: no song sheet for the guitar");
                    ReadBookData b = new ReadBookData();
                    b.BookID = song.ID; b.TimesRead = 1;  // finished, but the reset came before EA taught the song
                    sFhmSim.ReadBookDataList[song.ID] = b;
                    sFhmSong = song.ID;
                    sFhmBug = ReadBookData.HasSimFinishedBook(sFhmSim, song.ID);
                    sFhmWhat = "sheet of a song that was never learned counts as done " + sFhmBug;
                    break;
                }
            }
        }

        static string FhmRead(int part, out bool bug)
        {
            bug = sFhmBug;
            return sFhmWhat;
        }

        static void FhmUndo()
        {
            foreach (Sim s in new Sim[] { sFhmSim, sFhmB }) if (sFhmGuitar != null && s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            TstgBack();
            if (sFhmGuitar != null && !sFhmGuitar.HasBeenDestroyed) FhmDeep(sFhmGuitar, "mTipJar").SetValue(sFhmGuitar, null);
            if (sFhmStereo != null && !sFhmStereo.HasBeenDestroyed) { FhmSet(sFhmStereo, typeof(StereoCommunity), "mNumJammersInRoom", 0); FhmSet(sFhmStereo, typeof(StereoCommunity), "mUserHasAutoEnabled", sFhmAuto); }
            if (sFhmAdded && sFhmB != null && sFhmB.SkillManager != null) sFhmB.SkillManager.RemoveElement(SkillNames.Logic);
            if (sFhmSong != null && sFhmSim != null) sFhmSim.ReadBookDataList.Remove(sFhmSong);
            if (sFhmGuitarSkill && sFhmSim != null && sFhmSim.SkillManager != null) sFhmSim.SkillManager.RemoveElement(SkillNames.Guitar);
            foreach (GameObject g in sFhmMade) if (g != null && !g.HasBeenDestroyed) { if (g.InInventory && sFhmSim != null) sFhmSim.Inventory.RemoveByForce(g); g.Destroy(); }
            sFhmMade.Clear(); sFhmNot.Clear();
            sFhmSim = null; sFhmB = null; sFhmGuitar = null; sFhmStereo = null; sFhmWhat = null; sFhmSong = null; sFhmBug = false; sFhmAdded = false; sFhmGuitarSkill = false;
            sFhmSet = false; sFhmBase = null;
        }
    }
}

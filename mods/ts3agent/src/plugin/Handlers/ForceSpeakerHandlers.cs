using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12271 (one agent step per switch; ops setup|trigger|read|undo, for the save test census|play; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The repro's buy_object steps put a stereo and wall speakers on the home lot.
    public static partial class Handlers
    {
        static void RegisterForceSpeaker()
        {
            Dispatcher.Register("speakerghost_force", delegate (Args a) { return FwpRun(a, 0); });
            Dispatcher.Register("speakersparks_force", delegate (Args a) { return FwpRun(a, 1); });
            Dispatcher.Register("speakersilent_force", delegate (Args a) { return FwpRun(a, 2); });
            Dispatcher.Register("kegvenuehome_force", delegate (Args a) { return FwpRun(a, 3); });
            Dispatcher.Register("speakernostereo_force", delegate (Args a) { return FwpRun(a, 4); });
        }

        static readonly string[] kFwpSwitch = { "speakerghost", "speakersparks", "speakersilent", "kegvenuehome", "speakernostereo" };
        const int kFwpFirstSlot = 115763;
        const BindingFlags kFwpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate void FwpVoidFn();
        static int[] sFwpBase;
        static bool sFwpSet, sFwpBug;
        static string sFwpWhat;
        static Stereo sFwpStereo;
        static WallMountedSpeaker sFwpA, sFwpB;
        static bool sFwpNewSilent;
        static readonly List<VisualEffect> sFwpSparks = new List<VisualEffect>();
        static readonly List<Sim> sFwpSims = new List<Sim>();  // host, guest, stranger
        static readonly List<Vector3> sFwpBack = new List<Vector3>();
        static Lot sFwpLot;
        static JuiceKeggerParty sFwpParty;

        static object FwpGet(object o, Type t, string f) { return t.GetField(f, kFwpAll).GetValue(o); }

        static List<T> FwpHome<T>() where T : GameObject
        {
            List<T> l = new List<T>();
            foreach (T t in Household.ActiveHousehold.LotHome.GetObjects<T>()) if (t.InWorld && !t.HasBeenDestroyed) l.Add(t);
            if (l.Count == 0) throw new McpException("setup: no " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
            return l;
        }

        static void FwpTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("setup: no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        // Onto the community lot of the test: the free place nearest to its middle can be beyond its edge, then the entry is tried.
        static void FwpVisit(Sim s)
        {
            foreach (Vector3 near in new Vector3[] { sFwpLot.GetCenterPosition(), sFwpLot.EntryPoint() })
            {
                FwpTo(s, near);
                if (LotManager.GetLotAtPoint(s.Position) == sFwpLot) return;
            }
            throw new McpException("setup: no room for a Sim on the community lot");
        }

        static void FwpHold(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            s.Autonomy.IncrementAutonomyDisabled();
            s.BuffManager.RemoveElement(BuffNames.CrashedParty);
            sFwpSims.Add(s); sFwpBack.Add(s.Position);
        }

        // The music broadcasts of this speaker in the lot's list; lost = those that the speaker no longer knows.
        static int FwpCasts(WallMountedSpeaker w) { int lost, other; return FwpCasts(w, out lost, out other); }

        static int FwpCasts(WallMountedSpeaker w, out int lost, out int other)
        {
            lost = other = 0;
            FieldInfo saved = typeof(Lot).GetField("mSavedData", kFwpAll);
            int n = 0;
            foreach (ReactionBroadcaster r in (List<ReactionBroadcaster>)saved.FieldType.GetField("mReactions", kFwpAll).GetValue(saved.GetValue(w.LotCurrent)))
            {
                if (r == null || !object.ReferenceEquals(r.BroadcastingObject, w)) continue;
                if (r.OnEnterCallback == null || !(r.OnEnterCallback.Target is Stereo)) { other++; continue; }
                n++;
                if (!object.ReferenceEquals(r, w.SoundBroadcaster)) lost++;
            }
            return n;
        }

        // All wall speakers of the home lot, for the save test. "of another kind" = no stereo in the callback (broken, haunted).
        static string FwpCensus()
        {
            int speakers = 0, all = 0, gone = 0, rest = 0;
            foreach (WallMountedSpeaker w in FwpHome<WallMountedSpeaker>())
            {
                int lost, other;
                all += FwpCasts(w, out lost, out other);
                speakers++; gone += lost; rest += other;
            }
            return "speakers " + speakers + ", music broadcasts " + all + ", lost " + gone + ", of another kind " + rest;
        }

        // Music on and off again, as a Sim does it.
        static string FwpPlay()
        {
            Stereo stereo = null;
            foreach (Stereo s in FwpHome<Stereo>()) if (!s.IsCommunityVariant && s.CurrentLotStereoRanking == 0) stereo = s;
            if (stereo == null) throw new McpException("setup: no first stereo on the home lot");
            foreach (WallMountedSpeaker w in FwpHome<WallMountedSpeaker>()) if (!w.IsOn) w.TurnOn();
            stereo.TurnOn();
            if (!stereo.IsTurnedOn()) throw new McpException("setup: the stereo does not start");
            string on = FwpCensus();
            stereo.TurnOff();
            return "while it plays: " + on + "; after it: " + FwpCensus();
        }

        static object FwpRun(Args a, int part)
        {
            RequireLive();
            string sw = kFwpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FwpUndo(); sFwpSet = true; FwpSetup(part); return r; }
            if (op == "census" || op == "play")
            {
                FwpForget();  // the save test loads another world: nothing of the setup is undone
                r["line"] = sw + " " + op + ": " + (op == "play" ? FwpPlay() : FwpCensus());
                return r;
            }
            if (op == "undo") { r["undone"] = sFwpSet; FwpUndo(); return r; }
            if (!sFwpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int ws = kFwpFirstSlot + 3 * part;
            if (c == null || c.Length <= ws + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFwpBase = (int[])c.Clone(); FwpTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo|census|play");
            if (sFwpBase == null) throw new McpException(sw + "_force: run op trigger before read");
            FwpRead(part);
            int would = c[ws] - sFwpBase[ws], fixd = c[ws + 1] - sFwpBase[ws + 1], err = c[ws + 2] - sFwpBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFwpBug ? "BROKEN" : fixd > 0 && would == 0 && !sFwpBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFwpWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FwpSetup(int part)
        {
            if (part == 3)
            {
                foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && !l.IsDivingLot && !l.IsHouseboatLot() && l.GetSimsCount() == 0) { sFwpLot = l; break; }
                if (sFwpLot == null) throw new McpException("setup: no empty community lot");
                foreach (Sim s in Household.ActiveHousehold.Sims)
                    if (!s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && s.LotCurrent == s.LotHome) { FwpHold(s); break; }
                if (sFwpSims.Count == 0) throw new McpException("setup: no grown Sim of the household at home");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (sFwpSims.Count == 3) break;
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                        && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.IsSleeping && s.Household != null && s.Household != Household.ActiveHousehold && s.Parent == null) FwpHold(s);
                }
                if (sFwpSims.Count < 3) throw new McpException("setup: fewer than 2 idle adult NPCs in the world");
                foreach (Sim s in sFwpSims) FwpVisit(s);
                return;  // their lots are read at the trigger, one step later
            }
            foreach (Stereo s in FwpHome<Stereo>()) if (!s.IsCommunityVariant && s.CurrentLotStereoRanking == 0) sFwpStereo = s;
            if (sFwpStereo == null) throw new McpException("setup: no first stereo on the home lot");
            if (sFwpStereo.Repairable.Broken) sFwpStereo.Repairable.ForceRepaired(null);
            foreach (Stereo s in FwpHome<Stereo>()) if (s.IsTurnedOn()) s.TurnOff();
            List<WallMountedSpeaker> w = FwpHome<WallMountedSpeaker>();
            foreach (WallMountedSpeaker x in w) { if (x.Repairable.Broken) x.Repairable.ForceRepaired(null); x.TurnOff(); }
            sFwpA = w[0];
            if (!object.ReferenceEquals(sFwpA.StereoMaster, sFwpStereo)) throw new McpException("setup: the speaker has another stereo");
            if (part == 0)
            {
                if (w.Count < 2) throw new McpException("setup: only one speaker on the home lot");
                sFwpB = w[1];
                sFwpB.SetPosition(sFwpA.Position);
            }
        }

        static void FwpTrigger(int part)
        {
            WallMountedSpeaker w = sFwpA;
            switch (part)
            {
                case 0:
                {
                    if (w.RoomId != sFwpB.RoomId || w.LotCurrent != sFwpB.LotCurrent) throw new McpException("setup: the two speakers are not in one room");
                    int before = FwpCasts(w);
                    w.TurnOn(); sFwpB.TurnOn();
                    sFwpStereo.TurnOn();
                    if (!sFwpStereo.IsTurnedOn() || FwpCasts(w) != before + 1) throw new McpException("setup: the speaker does not play (" + FwpCasts(w) + " broadcasts, " + before + " before)");
                    // what the game calls each time an object is moved
                    for (int i = 0; i < 3; i++) w.InternalOnSetRoomAndLevel(w.RoomId, w.Level, w.RoomId, w.LotCurrent);
                    sFwpStereo.TurnOff();
                    int left = FwpCasts(w);
                    sFwpBug = left > 0;
                    sFwpWhat = "speaker moved 3 times beside another one, then the stereo is turned off: " + left + " music broadcasts go on";
                    break;
                }
                case 1:
                {
                    w.TurnOn();
                    w.Repairable.BreakObject(null, true);
                    if (!w.IsBroken) throw new McpException("setup: the speaker does not break");
                    for (int i = 0; i < 3; i++)
                    {
                        VisualEffect v = (VisualEffect)FwpGet(w, typeof(WallMountedSpeaker), "mBrokenVfxHandle");
                        if (v == null) throw new McpException("setup: the broken speaker has no sparks");
                        sFwpSparks.Add(v);
                        w.StartMusic(null);  // what each change of the station calls
                    }
                    w.Repairable.ForceRepaired(null);
                    int left = 0;
                    foreach (VisualEffect v in sFwpSparks) if (!(bool)FwpGet(v, v.GetType(), "mDisposed")) left++;
                    sFwpBug = left > 0;
                    sFwpWhat = "broken speaker, 3 station changes, repaired: " + left + " spark effects were never stopped";
                    break;
                }
                case 2:
                {
                    // as new: no stereo, nothing played yet
                    w.StereoMaster = null;
                    typeof(WallMountedSpeaker).GetField("mAudioFilename", kFwpAll).SetValue(w, null);
                    w.TurnOn();
                    sFwpStereo.TurnOn();
                    if (!sFwpStereo.IsTurnedOn() || FwpGet(sFwpStereo, typeof(Stereo), "mSoundHandle") == null) throw new McpException("setup: the stereo plays nothing");
                    w.StereoMaster = sFwpStereo;  // what the game does when a speaker is placed
                    sFwpNewSilent = FwpGet(w, typeof(WallMountedSpeaker), "mSoundHandle") == null;
                    w.SetObjectToReset();
                    break;
                }
                case 3:
                {
                    foreach (Sim s in sFwpSims)
                        if (s.LotCurrent != sFwpLot)
                        {
                            string does = s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name, at = s.LotCurrent == null ? "nowhere" : s.LotCurrent == s.LotHome ? "at home" : "elsewhere";
                            s.InteractionQueue.CancelAllInteractions();
                            FwpVisit(s);
                            throw new McpException("setup: a Sim is not on the community lot yet, but " + at + " (does " + does + "); he was put there again");
                        }
                    // a party without its start: only what the "no keg" alarm uses
                    sFwpParty = new JuiceKeggerParty();
                    typeof(RootSituation).GetField("mLot", kFwpAll).SetValue(sFwpParty, sFwpLot);
                    sFwpParty.Host = sFwpSims[0];
                    sFwpParty.Guests.Add(sFwpSims[1]);
                    ((FwpVoidFn)Delegate.CreateDelegate(typeof(FwpVoidFn), sFwpParty, typeof(JuiceKeggerParty).GetMethod("NoKegReaction", kFwpAll)))();  // bind-ok: EA's concrete method
                    bool host = sFwpSims[0].BuffManager.HasElement(BuffNames.CrashedParty), guest = sFwpSims[1].BuffManager.HasElement(BuffNames.CrashedParty), stranger = sFwpSims[2].BuffManager.HasElement(BuffNames.CrashedParty);
                    if (!guest) throw new McpException("control: the guest of the party is not sent home");
                    if (host != stranger) throw new McpException("only one of the two: host sent home " + host + ", stranger sent home " + stranger);
                    sFwpBug = stranger;
                    sFwpWhat = "no keg at a party in town: the guest is sent home, host and a stranger too " + sFwpBug;
                    break;
                }
                case 4:
                    foreach (Stereo s in FwpHome<Stereo>()) s.Destroy();
                    break;  // the game's own alarm ranks what is left
            }
        }

        static void FwpRead(int part)
        {
            WallMountedSpeaker w = sFwpA;
            if (part == 2)
            {
                bool silent = FwpGet(w, typeof(WallMountedSpeaker), "mSoundHandle") == null, quiet = w.SoundBroadcaster == null;
                if (!sFwpStereo.IsTurnedOn() || !w.IsOn) throw new McpException("setup: stereo or speaker is off");
                if (silent != quiet || silent != sFwpNewSilent) throw new McpException("only a part of it: new speaker silent " + sFwpNewSilent + ", after the reset silent " + silent + ", without broadcast " + quiet);
                sFwpBug = silent;
                sFwpWhat = "a new speaker and one that was reset are silent " + sFwpBug;
            }
            if (part == 4)
            {
                if (w.LotCurrent.GetObjects<Stereo>().Length > 0) throw new McpException("setup: there is still a stereo");
                string error = null;
                try { w.TurnOn(); } catch (Exception e) { error = e.GetType().Name; }
                sFwpBug = error != null;
                sFwpWhat = "the only stereo is gone, the speaker is turned on: error " + (error == null ? "none" : error);
            }
        }

        static void FwpUndo()
        {
            if (sFwpStereo != null && !sFwpStereo.HasBeenDestroyed && sFwpStereo.IsTurnedOn()) sFwpStereo.TurnOff();
            foreach (WallMountedSpeaker w in new WallMountedSpeaker[] { sFwpA, sFwpB })
            {
                if (w == null || w.HasBeenDestroyed) continue;
                if (w.Repairable.Broken) w.Repairable.ForceRepaired(null);
                w.TurnOff();
                w.LotCurrent.OnDisposeReaction(w);  // the lost broadcasts of the off arm
            }
            foreach (VisualEffect v in sFwpSparks) if (!(bool)FwpGet(v, v.GetType(), "mDisposed")) { v.Stop(VisualEffect.TransitionType.HardTransition); v.Dispose(); }
            if (sFwpParty != null) { Situation.sAllSituations.Remove(sFwpParty); sFwpParty.Guests.Clear(); sFwpParty.Dispose(); }
            for (int i = 0; i < sFwpSims.Count; i++)
            {
                Sim s = sFwpSims[i];
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.BuffManager.RemoveElement(BuffNames.CrashedParty);
                s.Autonomy.DecrementAutonomyDisabled();
                FwpTo(s, sFwpBack[i]);
            }
            FwpForget();
        }

        static void FwpForget()
        {
            sFwpSparks.Clear();
            sFwpSims.Clear(); sFwpBack.Clear();
            sFwpStereo = null; sFwpA = sFwpB = null; sFwpLot = null; sFwpParty = null; sFwpWhat = null;
            sFwpBug = sFwpNewSilent = sFwpSet = false; sFwpBase = null;
        }
    }
}

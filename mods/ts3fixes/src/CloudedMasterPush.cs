using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §166: master re-push after a page-in. A wall speaker (IPeripheralStereoSpeaker) sets its own default effect in
    // OnStartup and takes the lot stereo's effect only through Stereo.AddPeripheralStereoSpeaker, which its StereoMaster setter
    // calls only when the master reference changes [verified, decompiled WallMountedSpeaker.StereoMaster / OnStartup /
    // InternalOnSetLotCurrent, Stereo.RankStereosInLot]. A page-in that leaves the reference equal never pushes: EA Starlight Shores
    // lot 0x5DE50042E9F4D110 came back with 3 speakers on ep6SpeakerWallMounted_main (2A7BABD3) instead of the stereo's
    // stereoCheapContemporaryFx (80475205). The other master / dependent relations: docs/370 §166.1 (none else affected).
    //   Fix (kCloudedMasterPush, default off, needs cloudedborn): CbFinish, after EA's post-load step and before the census, replays
    //   EA's own push per dependent (CloudedMasterPushCore.SpeakerReplay picks the whole call, or for a broken speaker its list and
    //   effect steps: back on the kept master's list as EA keeps it through a break and a repair).
    //   Check (always with cloudedborn, switch or not): the dependent rows (master's effect or not, on, broken, broadcaster, master
    //   live / on / broken) at the mark / re-cloud page-out against the page-in; with the re-push on, the page-out rows as EA's push
    //   leaves them (CloudedMasterPushCore.Expect: a save-loaded game starts with EA's own reload loss, which the re-push repairs);
    //   a difference fails that page-in's census (k.ReplayFail, as a failed replay step).
    // Household / selected / unknown (CloudedMasterPushCore.Scope): the active household's lot and a lot of the selected Sim's
    // household are never re-pushed and not checked (never paged either); a lot with a household while there is no active household
    // yet (unknown scope, a pre-Play page-in) waits: re-pushed and checked once the scope is known (MrpLaterStep, CbStep). Memory only, nothing in a save. Counters 1952-1956.
    public static partial class Fixes
    {
        const int kMrpPushed = 6460, kMrpListFx = 6461, kMrpNoMaster = 6462, kMrpScope = 6463, kMrpDiffers = 6464;   // registry fixes-6460 (1208p fold; was 1952-1956, which overlapped cloudedborn)

        // born marks live as the mark's own class lists (cleared at the next mark pass, FpClear; game 1 marks, game 2 pages in);
        // re-cloud marks live for the world session; Later = page-ins whose scope was unknown (re-pushed once there is an active household)
        static readonly Dictionary<ulong, List<string>> sMrpBorn = new Dictionary<ulong, List<string>>(), sMrpRc = new Dictionary<ulong, List<string>>();
        static readonly List<ulong> sMrpLater = new List<ulong>();
        static FieldInfo sMrpFx, sMrpMasterFx, sMrpList; static bool sMrpFxLooked;

        static bool MrpOn() { return Instantiator.kCloudedMasterPush && ShortcutOn("cloudedborn"); }
        static void MrpWorldReset() { sMrpRc.Clear(); sMrpLater.Clear(); }
        static void MrpBornClear() { sMrpBorn.Clear(); }

        static int MrpScope(Lot lot)
        {
            Household act = Household.ActiveHousehold, h = lot.Household;
            Sim sel = PlumbBob.SelectedActor;
            return CloudedMasterPushCore.Scope(act == null, h != null, h != null && h == act, h != null && sel != null && sel.Household == h);
        }

        // the effect key of a speaker's music effect (mMusicVfxHandle) or of its master's own speaker effect (Stereo
        // mVfxHandleMusicLeftSpeaker, made from the same SpeakerVfxName); the census FX line's key; 0 when none
        static uint MrpFx(object o, bool master)
        {
            if (!sMrpFxLooked)
            {
                sMrpFxLooked = true;
                try { sMrpFx = typeof(WallMountedSpeaker).GetField("mMusicVfxHandle", kInstAll); sMrpMasterFx = typeof(Stereo).GetField("mVfxHandleMusicLeftSpeaker", kInstAll); sMrpList = typeof(Stereo).GetField("mAdditionalSpeakers", kInstAll); } catch (Exception) { }
            }
            FieldInfo f = master ? sMrpMasterFx : sMrpFx;
            if (o == null || f == null || !f.DeclaringType.IsInstanceOfType(o)) return 0;
            Sims3.SimIFace.VisualEffect v = f.GetValue(o) as Sims3.SimIFace.VisualEffect;
            if (v == null) return 0;
            try { return (uint)World.ObjectGetProductKey(v.ObjectId).InstanceId; } catch (Exception) { return 0; }
        }

        // the master's speaker list (Stereo.mAdditionalSpeakers; every IStereo is a Stereo [verified: the only implementors are Stereo
        // and its subclass StereoCheapBeachTowel]); null when unreadable
        static List<IPeripheralStereoSpeaker> MrpList(IStereo m)
        {
            MrpFx(null, false);   // the field lookups
            return m is Stereo && sMrpList != null ? sMrpList.GetValue(m) as List<IPeripheralStereoSpeaker> : null;
        }

        static bool MrpListed(IStereo m, IPeripheralStereoSpeaker sp)
        {
            List<IPeripheralStereoSpeaker> l = MrpList(m);
            return l != null && l.Contains(sp);
        }

        static bool MrpMasterLive(IStereo m)
        {
            GameObject g = m as GameObject;
            return m != null && (g == null || (!g.HasBeenDestroyed && g.Proxy != null));
        }

        static List<string> MrpRows(Lot lot)
        {
            List<string> r = new List<string>();
            foreach (GameObject g in lot.GetObjects<WallMountedSpeaker>())   // the only IPeripheralStereoSpeaker (§166.1); a typed query, no lot walk
            {
                IPeripheralStereoSpeaker sp = g as IPeripheralStereoSpeaker;
                if (sp == null || g.HasBeenDestroyed) continue;
                IStereo m = sp.StereoMaster;
                bool live = MrpMasterLive(m);
                uint fx = MrpFx(g, false), mfx = live ? MrpFx(m, true) : 0;
                r.Add(CloudedMasterPushCore.Row(g.GetType().Name, fx != 0 && fx == mfx, sp.IsOn, sp.IsBroken, sp.SoundBroadcaster != null, live,
                    live && m.IsTurnedOn(), live && m.Repairable != null && m.Repairable.Broken, live && MrpListed(m, sp)));
            }
            return r;
        }

        // harness (CloudedBornCheck "masterpush:<hex lot id>", also with clouded off: the vanilla save / reload arm): each wall
        // speaker's row with the raw effect keys (speaker, its master's own speaker effect), logged and returned
        static string MrpOp(string op)
        {
            ulong id; Lot lot = null;
            string hex = op.Substring("masterpush:".Length);
            if (hex == "setup") hex = sMrpSetupLot.ToString("X16");   // the lot MrpSetup picked
            if (hex.StartsWith("0x")) hex = hex.Substring(2);
            if (ulong.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out id)) lot = LotManager.GetLot(id);
            if (lot == null) return "clouded-masterpush: rows lot=" + op + " REFUSED no such lot";
            List<string> l = new List<string>();
            foreach (GameObject g in lot.GetObjects<WallMountedSpeaker>())
            {
                IPeripheralStereoSpeaker sp = g as IPeripheralStereoSpeaker;
                IStereo m = sp.StereoMaster;
                bool live = MrpMasterLive(m);
                l.Add(g.GetType().Name + " fx=" + MrpFx(g, false).ToString("X8") + " mfx=" + (live ? MrpFx(m, true) : 0).ToString("X8") + " master=" + (live ? m.GetType().Name : "none")
                    + " on=" + (sp.IsOn ? 1 : 0) + " bc=" + (sp.SoundBroadcaster != null ? 1 : 0) + " mon=" + (live && m.IsTurnedOn() ? 1 : 0) + " ml=" + (live && MrpListed(m, sp) ? 1 : 0));
            }
            string r = "clouded-masterpush: rows lot=0x" + id.ToString("X16") + " n=" + l.Count + " fxm=" + MrpRows(lot).FindAll(delegate (string x) { return x.Contains(" fxm=1 "); }).Count + " [" + string.Join("; ", l.ToArray()) + "]";
            DiagLine(r);
            return r;
        }

        // harness only (CloudedBornCheck "masterpush-setup", paused, before the save-load stage; docs/370 §166.6): no Steam world file
        // holds a wall speaker (static coverage 1208: Starlight Shores and the Rivervue save only), so the Steam job places EA's own
        // objects on the first lot the save-load stage would defer (CslStage's own rule: community, no household, not owned, Decide
        // cloudable; never a household lot): a StereoCheap (base 0x49B), ranked by EA's RankStereosInLot, turned on, then one wall
        // speaker (EP6 0x98D149), linked by its own placement push, then broken (OnBroken). One speaker only: a same-room peer turns a
        // re-created speaker on at placement (InternalOnSetRoomAndLevel, §166.1 R3), which gives a broken one a broadcaster. Line
        // "clouded-masterpush: setup lot=0x.. stereo=0|1 speakers=N linked=N broken=N on=0|1"; speakers=0 makes the job HOLLOW.
        static ulong sMrpSetupLot;
        static string MrpSetup()
        {
            Household hh = Household.ActiveHousehold;
            Lot active = LotManager.ActiveLot, pick = null;
            Vector3 cam = CameraController.GetTarget();
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            bool refsKnown, scriptKnown;
            Dictionary<ulong, bool> refs = CldSimRefs(sims, out refsKnown), scriptRefs = CldScriptRefs(out scriptKnown);
            bool future = GameUtils.IsFutureWorld(), vacantOn = CbVacantOn();
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || !lot.IsCommunityLot || lot.Household != null || lot == active) continue;
                if (lot.GetObjects<WallMountedSpeaker>().Length > 0 || lot.GetObjects<Stereo>().Length > 0) continue;   // a lot of its own
                CloudedCore.LotFacts f = new CloudedCore.LotFacts();
                CldFacts(f, lot, hh, active, cam, sims, refs, refsKnown, future);
                CldScriptFact(f, lot, scriptRefs, scriptKnown);
                int owned = f.PurchasableVenue != CloudedCore.kNo ? CloudedCore.kYes : CloudedCore.kNo;
                if (CloudedCore.DeferListable(CloudedCore.Decide(f, vacantOn), CloudedCore.kYes, owned, false) && MrpScope(lot) == CloudedMasterPushCore.kScopeOk) { pick = lot; break; }
            }
            if (pick == null) { string n = "clouded-masterpush: setup lot=none stereo=0 speakers=0 linked=0 broken=0 on=0 (no deferrable community lot)"; DiagLine(n); return n; }
            sMrpSetupLot = pick.LotId;
            Stereo st = null; WallMountedSpeaker sp = null;
            try
            {
                st = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x49BuL, 0x319E4F1Du, 0u)) as Stereo;
                Vector3 pos = pick.GetCenterPosition(), fwd = Vector3.UnitZ;
                if (st != null && GlobalFunctions.FindGoodLocationNearby(st, ref pos, ref fwd) && LotManager.GetLotAtPoint(pos) == pick)
                {
                    st.SetPosition(pos); st.SetForward(fwd); st.AddToWorld();
                    MethodInfo rank = typeof(Stereo).GetMethod("RankStereosInLot", BindingFlags.Static | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                    if (rank != null) rank.Invoke(null, null);   // EA's 0 s StereoChangedLotsAlarm body, run now (paused)
                    sp = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98D149uL, 0x319E4F1Du, 0x58000000u)) as WallMountedSpeaker;
                    if (sp != null) { sp.SetPosition(pos + new Vector3(1.5f, 0f, 0f)); sp.SetForward(fwd); sp.AddToWorld(); }   // InternalOnSetLotCurrent -> StereoMaster -> EA's push
                    st.TurnOn();
                    if (sp != null && sp.Repairable != null) sp.Repairable.BreakObject();
                }
                else if (st != null) { st.Destroy(); st = null; }
            }
            catch (Exception x) { DiagLine("clouded-masterpush: setup lot=0x" + pick.LotId.ToString("X16") + " threw " + x.GetType().Name); }
            bool placed = sp != null && !sp.HasBeenDestroyed && sp.LotCurrent == pick;
            string r = "clouded-masterpush: setup lot=0x" + pick.LotId.ToString("X16") + " stereo=" + (st != null && st.LotCurrent == pick ? 1 : 0) + " speakers=" + (placed ? 1 : 0)
                + " linked=" + (placed && sp.StereoMaster == st ? 1 : 0) + " broken=" + (placed && sp.IsBroken ? 1 : 0) + " on=" + (st != null && st.TurnedOn ? 1 : 0);
            DiagLine(r);
            return r;
        }

        // at the born mark (FpMark) and the re-cloud page-out (RcOut, once the row is written): the dependents as they are now
        static void MrpMark(Lot lot, ulong id, bool rc)
        {
            if (lot == null || !ShortcutOn("cloudedborn")) return;
            Dictionary<ulong, List<string>> d = rc ? sMrpRc : sMrpBorn;
            try { List<string> r = MrpRows(lot); if (r.Count > 0) d[id] = r; else d.Remove(id); }
            catch (Exception x) { DiagLine("clouded-masterpush: mark lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
        }

        // CbFinish, after EA's post-load step, before the census: the re-push (switch on), then the dependent check; returns 1 when
        // the check differs (the caller adds it to k.ReplayFail so the census of this page-in fails), else 0
        static int MrpPageIn(Lot lot, ulong id) { return MrpRun(lot, id, false); }

        // CbStep: page-ins whose scope was unknown (no active household yet, the lot has a household) once the scope is known
        static void MrpLaterStep()
        {
            if (sMrpLater.Count == 0 || Household.ActiveHousehold == null) return;
            List<ulong> l = new List<ulong>(sMrpLater); sMrpLater.Clear();
            foreach (ulong id in l)
                try { MrpRun(LotManager.GetLot(id), id, true); }
                catch (Exception x) { DiagLine("clouded-masterpush: later lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
        }

        // EA's master-change push replayed for every wall speaker of the lot (SpeakerReplay); shared by the page-in re-push and the
        // plain save-load fix (kSpeakerReloadFix, SpeakerReload.cs). The caller decides the scope (MrpRun: household refused; reload: all lots).
        static void MrpPushLot(Lot lot, ulong id, ref int pushed, ref int listFx, ref int noMaster)
        {
            foreach (GameObject g in lot.GetObjects<WallMountedSpeaker>())   // the only IPeripheralStereoSpeaker (§166.1); a typed query, no lot walk
            {
                IPeripheralStereoSpeaker sp = g as IPeripheralStereoSpeaker;
                if (sp == null || g.HasBeenDestroyed) continue;
                try
                {
                    IStereo m = sp.StereoMaster;
                    bool live = MrpMasterLive(m);
                    int how = CloudedMasterPushCore.SpeakerReplay(m != null, !live, sp.IsOn, sp.IsBroken, sp.SoundBroadcaster != null,
                        live && m.IsTurnedOn(), live && m.Repairable != null && m.Repairable.Broken);
                    // a page-out speaker still listed (its Dispose did not run, §166.1 R2) is no speaker in EA's list: dropped first
                    List<IPeripheralStereoSpeaker> dead = how != CloudedMasterPushCore.kSkipNoMaster ? MrpList(m) : null;
                    if (dead != null) dead.RemoveAll(delegate (IPeripheralStereoSpeaker x) { GameObject xg = x as GameObject; return xg != null && xg.HasBeenDestroyed; });
                    if (how == CloudedMasterPushCore.kAdd) { m.AddPeripheralStereoSpeaker(sp); pushed++; }   // EA's master-change push
                    else if (how == CloudedMasterPushCore.kAddDrop)
                    {
                        m.AddPeripheralStereoSpeaker(sp); pushed++;
                        ReactionBroadcaster bc = sp.SoundBroadcaster;   // TurnOff's own cleanup of the broadcaster the push made
                        if (bc != null) { bc.Dispose(); sp.SoundBroadcaster = null; }
                    }
                    else if (how == CloudedMasterPushCore.kListFx)
                    {
                        // a broken speaker: the call's list and effect steps, EA's own state of a broken speaker (break / repair never
                        // touch the list; OnRepaired then starts it as in a never-paged game)
                        PropertyInfo p = m.GetType().GetProperty("SpeakerVfxName", kInstAll);
                        string name = p != null ? p.GetValue(m, null) as string : null;
                        List<IPeripheralStereoSpeaker> ml = MrpList(m);
                        if (name != null && ml != null)
                        {
                            if (!ml.Contains(sp)) ml.Add(sp);   // Stereo.AddPeripheralStereoSpeaker step 1
                            sp.SetupEffects(name);              // step 2; step 3 (broadcaster + StartMusic) is what OnBroken undoes
                            listFx++;
                        }
                        else noMaster++;
                    }
                    else noMaster++;
                }
                catch (Exception x) { DiagLine("clouded-masterpush: lot=0x" + id.ToString("X16") + " " + g.GetType().Name + " threw " + x.GetType().Name); }
            }
        }

        static int MrpRun(Lot lot, ulong id, bool late)
        {
            if (lot == null) { sMrpBorn.Remove(id); sMrpRc.Remove(id); return 0; }
            int[] c = PatchCounters();
            int pushed = 0, listFx = 0, noMaster = 0;
            bool on = MrpOn();
            if (on)
            {
                int scope = MrpScope(lot);
                if (scope == CloudedMasterPushCore.kScopeHousehold)
                {
                    // never paged (household lots stay in); nothing pushed and nothing expected of its speakers
                    c[kMrpScope]++; sMrpBorn.Remove(id); sMrpRc.Remove(id);
                    DiagLine("clouded-masterpush: lot=0x" + id.ToString("X16") + " scope=household pushed=0 check=skipped");
                    return 0;
                }
                if (scope == CloudedMasterPushCore.kScopeLater)
                {
                    if (!sMrpLater.Contains(id)) sMrpLater.Add(id);
                    DiagLine("clouded-masterpush: lot=0x" + id.ToString("X16") + " deferred scope=unknown (no active household yet)");
                    return 0;
                }
                MrpPushLot(lot, id, ref pushed, ref listFx, ref noMaster);
                c[kMrpPushed] += pushed; c[kMrpListFx] += listFx; c[kMrpNoMaster] += noMaster;
                if (pushed + listFx + noMaster > 0) DiagLine("clouded-masterpush: lot=0x" + id.ToString("X16") + " pushed=" + pushed + " list-fx=" + listFx + " no-master=" + noMaster + (late ? " late=1" : ""));
            }
            List<string> was;
            if (sMrpRc.TryGetValue(id, out was)) sMrpRc.Remove(id);
            else if (sMrpBorn.TryGetValue(id, out was)) sMrpBorn.Remove(id);
            else return 0;
            List<string> d;
            try { d = CloudedMasterPushCore.Diff(on ? CloudedMasterPushCore.Expect(was) : was, MrpRows(lot)); }
            catch (Exception x) { DiagLine("clouded-masterpush: check lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); return 1; }
            DiagLine("clouded-masterpush: check lot=0x" + id.ToString("X16") + " dependents=" + was.Count + (late ? " late=1" : "") + (d.Count == 0 ? " equal" : " differs [" + string.Join("; ", d.ToArray()) + "]"));
            if (d.Count == 0) return 0;
            c[kMrpDiffers]++;
            return 1;
        }
    }
}

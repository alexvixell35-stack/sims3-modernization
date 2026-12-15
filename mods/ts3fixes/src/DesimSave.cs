using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using UD = Ts3Fixes.UnloadDesimCore;
using FC = Ts3Fixes.FarCareerCore;

namespace Ts3Fixes
{
    // docs/handoff/desimsave-1211.md: a save must not depend on this mod, so every NPC WE made Sim-less (far takes, stub and other
    // UdFade fades, fades still in flight) has a Sim again when EA writes. Called from SbRun (CloudedSaveBarrier.cs), EA's two static
    // save forwarders, before the settle. The Sim stands on the footpath beside its home, so the home does not page in. After a
    // game save the far take resumes (DsResumeTick). Household, selected, unknown scope: never (IsPlayerDesc).
    public static partial class Fixes
    {
        sealed class DsRec { public SimDescription D; public Sim Old; public bool Far; public bool HasAt; public Vector3 At; }
        static readonly Dictionary<ulong, DsRec> sDs = new Dictionary<ulong, DsRec>();         // NPCs we removed (or are fading) this world
        static readonly Dictionary<ulong, DsRec> sDsResume = new Dictionary<ulong, DsRec>();   // made for the save in progress

        static readonly List<ulong> sDsEver = new List<ulong>();   // every NPC removed in this process, kept over loads (load census)

        // at each removal by us, before EA's fade destroys the Sim
        static void DsNote(Sim s)
        {
            try
            {
                if (s == null || s.SimDescription == null || UdPlayer(s)) return;
                DsClaim(s.SimDescription, s);
                FnrRaceNote(s.SimDescription);   // harness only (FarReproChecks.cs, return table F9); returns at once unless a repro armed it
                if (!sDsEver.Contains(s.SimDescription.SimDescriptionId)) sDsEver.Add(s.SimDescription.SimDescriptionId);
            }
            catch (Exception) { }
        }
        // this NPC has no Sim because of us. old = its Sim if that one still fades, else null
        static void DsClaim(SimDescription d, Sim old)
        {
            DsRec r = new DsRec(); r.D = d; r.Old = old;
            if (!sDs.ContainsKey(d.SimDescriptionId)) DrNote(d);
            sDs[d.SimDescriptionId] = r;
        }
        // any creation of the Sim ends our claim: if EA removes it later, that is EA's
        static void DsBuilt(SimDescription d)
        {
            DsRec r;
            if (d != null && sDvHold.Contains(d)) sDvBuilt++;
            if (d == null || !sDs.TryGetValue(d.SimDescriptionId, out r)) return;
            if (r.Old != null && d.CreatedSim == r.Old) return;   // EA's Instantiate gave back the Sim still fading: the fade alarm will take it, so the claim stays
            sDs.Remove(d.SimDescriptionId);
            DrBuilt(d);
            sHeldBack[d.SimDescriptionId] = d;   // relinked by HeldBackTick: OnCreation's hook comes here before the Sim is complete
            ClwElder(d);
        }
        // destroyed, but EA's Dispose (it clears CreatedSim) only runs in the next script tick's drain (docs/51 V-631-10): not a Sim for a save
        static bool DsDoomed(SimDescription d) { Sim s = d.CreatedSim; return s != null && !Sims3.SimIFace.Objects.IsValid(s.ObjectId); }
        static bool DsHasSim(SimDescription d) { return d.CreatedSim != null && !DsDoomed(d); }
        static void DsReset() { sDsNoActive = 0; sDs.Clear(); sDsResume.Clear(); sDsHhUs = 0; sDsHhLines = 0; DvReset(); HeldReset(); }

        static Lot DsHome(SimDescription d) { return d.LotHome ?? (d.Household == null ? null : d.Household.LotHome); }

        // F9 (docs/handoff/far-household-1212.md): once a frame (UdTick), in every game state: the switch happens in Edit Town. A claim
        // whose description the player plays now: its fading Sim is ended as DsBeforeSave ends one (destroy, EA's alarm cleanup), and
        // once EA's Dispose has run the member is made at the home's entry point and reset, as EA's own
        // Household.PrepareToBecomeActiveHousehold makes a missing member [verified, EA 1.69 and Steam 1.67 IL]; EA makes it itself
        // when its pass comes after the disposal. The stash and the reserved car come back in the Instantiate hook. One act a frame,
        // one make a second. NPCs are not touched here; with no active household (unknown scope) nothing is.
        static long sDsHhUs;
        static int sDsHhLines;
        static void DsHouseholdTick()
        {
            if (sDs.Count == 0 || sSaveBarrier || SaveInProgress() || GameStates.IsGameShuttingDown || GameStates.IsWorldShuttingDown) return;
            Household act = Household.ActiveHousehold;
            if (act == null) return;
            DsRec hit = null;
            int a = UD.kHhNone;
            foreach (DsRec r in sDs.Values)
                try
                {
                    SimDescription d = r.D;
                    Sim c = d.CreatedSim;
                    bool active = d.Household == act || (c != null && c == PlumbBob.SelectedActor);
                    if (!active) continue;
                    Lot home = DsHome(d);
                    bool held = !GameStates.IsLiveState || GameStates.IsTravelling || GameStates.IsCasState || GameStates.IsBuildBuyLikeState || GameStates.IsEditTownState
                        || GameStates.IsPlayFlowState || CbNowUs() < sDsHhUs;
                    a = UD.HouseholdClaim(active, c != null && c == r.Old, DsDoomed(d), c != null,
                        DsHhSkip(d, home), held);
                    if (a == UD.kHhEnd || a == UD.kHhMake) { hit = r; break; }
                }
                catch (Exception) { }
            if (hit == null) return;
            string l;
            if (a == UD.kHhEnd)
            {
                Sim s = hit.Old;
                try { s.Destroy(); AlarmManager.Global.OnDispose(s); } catch (Exception) { }   // as DsBeforeSave: the fade alarm goes with it
                l = "desimsave: switched-to sim=" + hit.D.FullName + " fade ended";
            }
            else
            {
                sDsHhUs = CbNowUs() + 1000000;
                Sim s = null;
                sNoYield++;
                try { s = hit.D.Instantiate(DsHome(hit.D).EntryPoint()); if (s != null) s.SetObjectToReset(); }
                catch (Exception x) { ShortcutLog("desimsave: switched-to make threw " + x.GetType().Name + " sim=" + hit.D.FullName); }
                finally { sNoYield--; }
                l = "desimsave: switched-to sim=" + hit.D.FullName + (s != null ? " made at home" : " make FAILED, again in 1 s");
            }
            if (sDsHhLines++ < 60) { ShortcutLog(l); DiagLine(l); }
        }

        static bool DsHhSkip(SimDescription d, Lot home) { return home == null || !d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost) || UdAway(d, home); }

        // F-D (docs/handoff/cand-review-1213.md): a save between the switch and the tick's make (Edit Town, buy mode, one make a second)
        // wrote a household member with no Sim; the save leaves household scope alone and nothing makes the member after the load.
        // The save does the tick's own two steps for every claim of the active household, nothing held: make false ends the fades
        // (before the drain), make true makes the members (after it). Only our claims; with no active household nothing is done.
        static void DsHouseholdSave(bool make)
        {
            Household act = Household.ActiveHousehold;
            if (act == null) return;
            foreach (DsRec r in new List<DsRec>(sDs.Values))
                try
                {
                    SimDescription d = r.D;
                    Sim c = d.CreatedSim;
                    bool active = d.Household == act || (c != null && c == PlumbBob.SelectedActor);
                    if (!active) continue;
                    Lot home = DsHome(d);
                    int a = UD.HouseholdClaim(active, c != null && c == r.Old, DsDoomed(d), c != null, DsHhSkip(d, home), false);
                    if (a == UD.kHhEnd && !make) { c.Destroy(); AlarmManager.Global.OnDispose(c); }
                    if (!make || a == UD.kHhNone) continue;
                    if (a == UD.kHhMake)
                    {
                        sNoYield++;
                        try { Sim s = d.Instantiate(home.EntryPoint()); if (s != null) s.SetObjectToReset(); }
                        finally { sNoYield--; }
                    }
                    string l = DsHasSim(d) ? "desimsave: switched-to sim=" + d.FullName + " made at home for the save" : "desimsave: ERROR household member has no Sim in this save sim=" + d.FullName;
                    ShortcutLog(l); DiagLine(l);
                }
                catch (Exception x) { ShortcutLog("desimsave: switched-to save step threw " + x.GetType().Name); }
        }

        // G2: the save's scope answer (UD.SaveScope). Only for the ids of sDs / sFt4Desc, NPCs when we took them; every other site keeps IsPlayerDesc
        static int sDsNoActive;   // NPCs made in saves with no active household (counter kDsNoActive)
        const int kDsNoActive = 9363;
        static bool DsPlayer(SimDescription d)
        {
            try { return UD.SaveScope(Household.ActiveHousehold == null, d == null, d != null && d.Household == null, IsPlayerDesc(d)); }
            catch (Exception) { return true; }   // unreadable = unknown scope = household
        }

        // UdRsDecide's rules without the clouded-home one; no home = EA's service / townie pool
        static int DsDecide(SimDescription d)
        {
            try
            {
                Lot home = d == null ? null : DsHome(d);
                return UD.SaveDecide(d == null || DsHasSim(d), DsPlayer(d), home != null && UdAway(d, home), d != null && (!d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost)),
                    d != null && (home == null || d.AssignedRole != null || d.IsGenie || d.IsImaginaryFriend));
            }
            catch (Exception) { return UD.kRsScope; }   // unreadable = unknown scope = household: EA's
        }

        // try 1: footpath beside the home; later tries: the home's entry point (the Instantiate hook pages a clouded home in)
        static bool DsMake(SimDescription d, int attempt)
        {
            sNoYield++;
            try
            {
                Lot home = DsHome(d);
                Vector3 at;
                if (attempt != 1) at = home.EntryPoint();   // the last try stays as it was: a save never fails over the view
                else if (!FrbAt(d, Vector3.Zero, false, "save", out at)) at = Service.GetPositionInRandomLot(home);
                d.Instantiate(at);
            }
            catch (Exception x) { ShortcutLog("desimsave: make threw " + x.GetType().Name + " sim=" + d.FullName + " try=" + attempt); }
            finally { sNoYield--; }
            if (DsHasSim(d)) return true;
            if (attempt == 2) { try { Simulator.Sleep(0); } catch (Exception) { } }
            return DsHasSim(d);
        }

        // the far career's pay and level apply now: the normal hand-back pass waits out a save, so the write would miss them
        static void DsCareer(ulong id, SimDescription d)
        {
            FC.Rec r;
            if (!sFc.TryGetValue(id, out r) || !FcReflect()) return;
            Career c = d.Occupation as Career;
            int a = FC.ReattachRule(d.IsValidDescription, c != null && c == sFcJob[id] && c.CurLevel != null, FcPlayer(d), d.CreatedSim != null, FcHeld(id), FcOn(), r.Handed);
            if (a == FC.AHanded) r.Late = !FcSimReady(d);
            if (a != FC.AStay) FcReattach(id, a, FcNowH());
        }

        // returns the names still without a Sim (null = all made)
        static string DsBeforeSave(bool travel, string kind)
        {
            sDsResume.Clear();
            long t0 = CbNowUs();
            sDvFading.Clear();
            int placeholders = 0;
            // FS-16 placeholders (no clouding take): EA's own Rematerialize. EA's travel paths reach this with no other flush
            try { if (sFt4.Count > 0) { Ft4DropHomeLost(); placeholders = sFt4.Flush(sFt4Ops, true, sUhNoPh); } } catch (Exception) { sFt4.Errors++; }   // G3 first: no body for an evicted household
            // a fade still in flight: its destroy alarm is in the write (EA: AlwaysPersisted) and would remove the Sim after the load
            foreach (KeyValuePair<ulong, DsRec> e in new Dictionary<ulong, DsRec>(sDs))
                try
                {
                    Sim s = e.Value.Old;
                    if (s == null || e.Value.D.CreatedSim != s || DsPlayer(e.Value.D)) continue;   // G2: s is this description's Sim, so DsPlayer covers UdPlayer(s)
                    sDvFading.Add(e.Key);
                    if (!DsDoomed(e.Value.D)) s.Destroy();
                    AlarmManager.Global.OnDispose(s);   // EA's own cleanup, run again by its Dispose: the fade alarm is never in the file
                }
                catch (Exception) { }
            try { DsHouseholdSave(false); } catch (Exception) { }   // F-D: a switched-to member that still fades ends with them
            // Instantiate returns a CreatedSim that is not disposed yet, so the remake needs the drain. Still doomed after this = refused, never silent
            for (int k = 0; k < 3 && new List<DsRec>(sDs.Values).Exists(r => DsDoomed(r.D)); k++)
                try { Simulator.Sleep(0); } catch (Exception) { break; }
            try { DhTick(true); } catch (Exception x) { ShortcutLog("desimrefs: save pass threw " + x.GetType().Name); }   // S1: the bodies just ended let go of their dead references before the write (budget: DH.SaveStep); before SaveMake, and it reads the old Sim object only
            UhTick();   // a far take whose Sim just went becomes a far record (its car with it)
            try { DsHouseholdSave(true); } catch (Exception) { }   // F-D: after the drain
            if (sUdStash.Loose > 0) try { sUdStash.Settle(sUdStashOps, true); } catch (Exception) { }   // no item outside an inventory in the file
            HeldSaveScan();   // before DvBeforeSave: a giver or father needs its body in the file
            Dictionary<ulong, SimDescription> desc = new Dictionary<ulong, SimDescription>();
            foreach (KeyValuePair<ulong, SimDescription> e in sFt4Desc) desc[e.Key] = e.Value;
            List<ulong> far = new List<ulong>(desc.Keys), gone = new List<ulong>(sDs.Keys);
            foreach (KeyValuePair<ulong, DsRec> e in sDs) desc[e.Key] = e.Value.D;
            List<ulong> all = new List<ulong>(desc.Keys);
            bool direct = DvOn(travel);
            DvBeforeSave(travel, all, desc);   // kDirectSimSave: an armed NPC needs no Sim in the file
            far.RemoveAll(delegate(ulong id) { return sDv.Ids.Contains(id); });
            gone.RemoveAll(delegate(ulong id) { return sDv.Ids.Contains(id); });
            string names = "";
            UD.SaveCount n = UD.SaveMake(far, gone, delegate (ulong id) { return DsDecide(desc[id]); }, delegate (ulong id, int attempt)
            {
                SimDescription d = desc[id];
                DsRec r = new DsRec(); r.D = d; r.Far = sFt4Desc.ContainsKey(id); r.HasAt = sFt4Pos.TryGetValue(id, out r.At);
                if (!DsMake(d, attempt)) { if (attempt == UD.kSaveTries) names += (names.Length > 0 ? ", " : "") + d.FullName; return false; }
                sFt4.Drop(id, sFt4Ops);   // the record ends, its car goes to the new Sim
                try { DsCareer(id, d); } catch (Exception x) { ShortcutLog("desimsave: career threw " + x.GetType().Name + " sim=" + d.FullName); }
                r.Old = d.CreatedSim; sDsResume[id] = r;
                return true;
            });
            if (n.Left == 0 || travel) HeldSaveEnd();   // a refused save writes nothing: nothing to clean
            if (far.Count + gone.Count > 0) Ft4Counters();
            bool noActive = false;
            try { noActive = Household.ActiveHousehold == null; } catch (Exception) { }
            if (noActive) { sDsNoActive += n.Made; PatchCounters()[kDsNoActive] = sDsNoActive; }
            string l = "desimsave: held " + n.Held + " made " + n.Made + " refused " + n.Refused + " simless-by-us " + n.Left + " kind=" + kind + " placeholders-left=" + placeholders
                + " not-ours scope=" + n.Skip[UD.kRsScope] + " away=" + n.Skip[UD.kRsAway] + " dead=" + n.Skip[UD.kRsDead] + " odd=" + n.Skip[UD.kRsOdd] + " ms=" + ((CbNowUs() - t0) / 1000.0).ToString("F1") + (noActive ? " no-active-household=1" : "");   // appended: older regexes still match
            ShortcutLog(l); DiagLine(l);
            if (direct)
            {
                l = "directsave: held " + sDv.Held + " direct " + sDv.Ids.Count + " fallback " + n.Held + " refused " + n.Left + " ms " + ((CbNowUs() - t0) / 1000.0).ToString("F1");
                ShortcutLog(l); DiagLine(l);
                l = "directsave: why";
                for (int w = 1; w < DirectSaveCore.kWhy; w++) l += " " + DirectSaveCore.kWhyName[w] + "=" + sDv.Why[w];
                ShortcutLog(l); DiagLine(l);
            }
            return n.Left == 0 ? null : names;
        }

        // refused save: EA's travel ignores the result and leaves the world, so only a game save can be refused
        static bool DsRefuse(bool travel, string names)
        {
            string l = "desimsave: " + (travel ? "TRAVEL save written with" : "save REFUSED,") + " no Sim for " + names;
            ShortcutLog(l); DiagLine(l);
            if (!UD.SaveRefuses(travel, names != null)) return false;
            try
            {
                SimpleMessageDialog.Show("Save not written", "These Sims could not be put back in the world: " + names + ". Saving now would lose them, so your last save was left as it is. Play on for a moment and save again.", ModalDialog.PauseMode.PauseSimulator);
            }
            catch (Exception) { }
            return true;
        }

        // once a frame (UdTick), after a game save: the NPCs made for it go far again if unseen; the home stays out
        static void DsResumeTick()
        {
            if (sDsResume.Count == 0 || sSaveBarrier || SaveInProgress() || !GameStates.IsLiveState) return;
            List<KeyValuePair<ulong, DsRec>> l = new List<KeyValuePair<ulong, DsRec>>(sDsResume);
            sDsResume.Clear();
            int n = 0;
            foreach (KeyValuePair<ulong, DsRec> e in l)
                try
                {
                    DsRec r = e.Value;
                    Sim s = r.D.CreatedSim;
                    Lot home = DsHome(r.D);
                    bool ours = s != null && s == r.Old && !s.HasBeenDestroyed && home != null;
                    if (!UD.SaveResume(ours, UdPlayer(s), ours && !TownieUnseen(s, null), r.Far, ours && CbIndex(home.LotId) >= 0)) continue;
                    UdHandOff(s, home, "recloud"); n++;
                    if (r.HasAt) foreach (UhTake t in sUhTakes) if (t.S == s) t.At = r.At;   // its old spot, not the footpath
                }
                catch (Exception) { }
            UdLog("desimsave: resumed " + n + " of " + l.Count);
        }
    }
}

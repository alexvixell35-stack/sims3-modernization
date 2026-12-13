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
        static void DsReset() { sDs.Clear(); sDsResume.Clear(); DvReset(); HeldReset(); }

        static Lot DsHome(SimDescription d) { return d.LotHome ?? (d.Household == null ? null : d.Household.LotHome); }

        // UdRsDecide's rules without the clouded-home one; no home = EA's service / townie pool
        static int DsDecide(SimDescription d)
        {
            try
            {
                Lot home = d == null ? null : DsHome(d);
                return UD.SaveDecide(d == null || DsHasSim(d), IsPlayerDesc(d), home != null && UdAway(d, home), d != null && (!d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost)),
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
            try { if (sFt4.Count > 0) placeholders = sFt4.Flush(sFt4Ops, true, sUhNoPh); } catch (Exception) { sFt4.Errors++; }
            // a fade still in flight: its destroy alarm is in the write (EA: AlwaysPersisted) and would remove the Sim after the load
            foreach (KeyValuePair<ulong, DsRec> e in new Dictionary<ulong, DsRec>(sDs))
                try
                {
                    Sim s = e.Value.Old;
                    if (s == null || e.Value.D.CreatedSim != s || UdPlayer(s)) continue;
                    sDvFading.Add(e.Key);
                    if (!DsDoomed(e.Value.D)) s.Destroy();
                    AlarmManager.Global.OnDispose(s);   // EA's own cleanup, run again by its Dispose: the fade alarm is never in the file
                }
                catch (Exception) { }
            // Instantiate returns a CreatedSim that is not disposed yet, so the remake needs the drain. Still doomed after this = refused, never silent
            for (int k = 0; k < 3 && new List<DsRec>(sDs.Values).Exists(r => !IsPlayerDesc(r.D) && DsDoomed(r.D)); k++)
                try { Simulator.Sleep(0); } catch (Exception) { break; }
            UhTick();   // a far take whose Sim just went becomes a far record (its car with it)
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
            string l = "desimsave: held " + n.Held + " made " + n.Made + " refused " + n.Refused + " simless-by-us " + n.Left + " kind=" + kind + " placeholders-left=" + placeholders
                + " not-ours scope=" + n.Skip[UD.kRsScope] + " away=" + n.Skip[UD.kRsAway] + " dead=" + n.Skip[UD.kRsDead] + " odd=" + n.Skip[UD.kRsOdd] + " ms=" + ((CbNowUs() - t0) / 1000.0).ToString("F1");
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

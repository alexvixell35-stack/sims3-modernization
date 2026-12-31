using System.Reflection;
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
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
        sealed class DsRec { public SimDescription D; public Sim Old; public bool Far; public bool HasAt; public Vector3 At; public bool Lost; public int Fails; public long NextUs; }   // Fails, NextUs: switched-to makes that left no Sim. Lost: our rebuild failed (Ft4Ops.Lost), At = its last spot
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
        static int sDsMaking;   // Instantiate calls running (PosHook): OnCreation comes before OnStartup can destroy the new Sim
        // any creation of the Sim ends our claim: if EA removes it later, that is EA's
        static void DsBuilt(SimDescription d)
        {
            if (sDsStrict.Holds(d)) return;   // judged first: DsBuild calls again for a body that passed
            DsRec r;
            if (d != null && sDvHold.Contains(d)) sDvBuilt++;
            if (d != null && sDsMaking == 0 && !DsFades(d)) sCn.Good(d.SimDescriptionId);   // inside an Instantiate the hook tells it, once the Sim stayed
            if (d == null || !sDs.TryGetValue(d.SimDescriptionId, out r)) return;
            if (r.Old != null && d.CreatedSim == r.Old) return;   // EA's Instantiate gave back the Sim still fading: the fade alarm will take it, so the claim stays
            sDs.Remove(d.SimDescriptionId);
            DrBuilt(d);
            sHeldBack[d.SimDescriptionId] = d;   // relinked by HeldBackTick: OnCreation's hook comes here before the Sim is complete
            ClwElder(d);
        }
        // EA's creation hooks end the claim before OnStartup can destroy the new Sim (bad outfit): still no Sim = still ours
        static DsRec DsRecOf(ulong id) { DsRec r; return sDs.TryGetValue(id, out r) ? r : null; }
        static void DsKeep(SimDescription d, DsRec had)
        {
            if (had == null || DsHasSim(d) || sDs.ContainsKey(d.SimDescriptionId)) return;
            sDs[d.SimDescriptionId] = had;
            if (DrReturnable(d)) DrAdd(kDrRemoved);   // DrBuilt counted it back
        }
        // destroyed, but EA's Dispose (it clears CreatedSim) only runs in the next script tick's drain (docs/51 V-631-10): not a Sim for a save
        static bool DsDoomed(SimDescription d) { Sim s = d.CreatedSim; return s != null && !Sims3.SimIFace.Objects.IsValid(s.ObjectId); }
        static bool DsHasSim(SimDescription d) { return d.CreatedSim != null && !DsDoomed(d); }
        // PosHook's claim, held by number: its frame can sleep and must not hold our record (waitinglocals). The number is not reset,
        // so a frame from before a load finds nothing or another Sim's id.
        static readonly Dictionary<int, KeyValuePair<ulong, DsRec>> sDsHeld = new Dictionary<int, KeyValuePair<ulong, DsRec>>();
        static int sDsHeldLast;
        static int DsHold(ulong id)
        {
            DsRec r = DsRecOf(id);
            if (r == null) return 0;
            sDsHeld[++sDsHeldLast] = new KeyValuePair<ulong, DsRec>(id, r);
            return sDsHeldLast;
        }
        static void DsRelease(SimDescription d, int key)
        {
            KeyValuePair<ulong, DsRec> had;
            if (!sDsHeld.TryGetValue(key, out had) || had.Key != d.SimDescriptionId) return;
            sDsHeld.Remove(key);
            DsKeep(d, had.Value);
        }
        static void DsReset() { sDsHeld.Clear(); sDsNoActive = 0; sDs.Clear(); sDsResume.Clear(); sDsBuilds.Late = false; sDsWatch.Clear(); sDsShort.Clear(); sDsBeds.Clear(); sDsDeselected = null; sDsReselect = null; sDsWishes.Clear(); DsPetReset(); sDsHhUs = 0; sDsMaking = 0; sDsHhLines = 0; sCn.Reset(GameStates.IsTravelling); DvReset(); HeldReset(); }

        // every Sim build of a save goes through DsBuild (UD.SaveBuilds): the late Dispose of a failed body must not unlink the good one
        static readonly UD.SaveBuilds sDsBuilds = new UD.SaveBuilds();
        sealed class DsWatched { public Sim S; public int Left; }
        static readonly Dictionary<SimDescription, DsWatched> sDsWatch = new Dictionary<SimDescription, DsWatched>();   // good bodies a late Dispose can still unlink
        const int kDsWatch = 60;   // DsWatchTick calls outside a save (one a frame); the Dispose comes with the game's next tick
        // lets EA's queued Disposes run. In a nested native-to-managed call a sleep aborts the game, so there it does nothing (docs/18)
        static void DsWait() { try { if (CanYield()) SaveSleep(0); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception x) { ShortcutLog("desimsave: wait threw " + x.GetType().Name); } }
        static bool DsRelink(SimDescription d, Sim s)
        {
            if (d.CreatedSim != null || s == null || s.HasBeenDestroyed || s.SimDescription != d || !Sims3.SimIFace.Objects.IsValid(s.ObjectId)) return false;
            d.CreatedSim = s;
            ShortcutLog("desimsave: linked again after a late cleanup sim=" + DsName(d));
            return true;
        }
        delegate Sim DsMakeFn();   // EA's Instantiate, returning what it returned
        static readonly ClearNpcCore sDsStrict = new ClearNpcCore();
        static bool DsBuild(SimDescription d, string what, Vector3 at, DsMakeFn build)
        {
            OsPregCount(d);
            Sim made = null;
            DsRec had = DsRecOf(d.SimDescriptionId);
            bool ok;
            try
            {
            ok = sDsBuilds.Build(delegate
            {
                // enforced only with repairlostsim: the part list is not yet checked live (I-LR-3), so without it a miss is only logged
                // household Sims are dropped and repaired too (Rodney 2026-12-22), but like DsRepair only after the safety copy; without it
                // the body is kept, as with the switch off
                bool fresh = d.CreatedSim == null, strict = fresh && ShortcutOn("repairlostsim") && (!ClearNpcCore.NeedsCopy(delegate(ulong i) { return CnScope(d); }, d.SimDescriptionId, delegate { return CnPast(d); })
                    || sHhbGame && CnSureNow() && sCn.CopyThere(sCnName, CloudedIc.Carry)), threw = false;
                List<FailureObject> fails = strict ? DsFailures() : null;
                Sim back = null;
                Exception late = null;
                if (!sDsStrict.Strict(d, strict, delegate
                {
                    sNoYield++;
                    sDsAt = "build";
                    try { int y = SaveRun.Yield(); try { back = build(); } finally { SaveRun.Back(y); } }
                    catch (Sims3.SimIFace.ResetException)
                    {   // never judged now: a strict build's half body goes, a kept one is judged by the next DsShortSave
                        if (strict) { DsDropBody(d); FcBodyDropped(d); }
                        else if (fresh && ShortcutOn("repairlostsim") && DsHasSim(d)) sDsShort[d] = d.CreatedSim;
                        throw;
                    }
                    catch (Exception x) { threw = true; late = x; ShortcutLog("desimsave: make threw " + x.GetType().Name + " sim=" + DsName(d) + " " + what + " at=" + sDsAt + " " + x.Message + " " + x.StackTrace); }
                    finally { sNoYield--; }
                    string others, miss = fresh ? DsMissing(d, back, threw, out others) : (others = null);
                    if (late != null && DsHasSim(d)) DsLateThrow(d, late, others, what);
                    if (miss != null) ShortcutLog("desimsave: body incomplete part=" + miss + " sim=" + DsName(d) + " " + what);
                    // no copy, so not dropped: kept, and remembered for DsShortSave
                    if (miss != null && !strict && ShortcutOn("repairlostsim") && DsHasSim(d)) sDsShort[d] = d.CreatedSim;
                    return miss == null;
                }, delegate { DsCount(kDsReDrop); DsDropBody(d); DsDropFailure(fails, at); FcBodyDropped(d); }, delegate { DsAccept(d); })) return false;
                if (!DsHasSim(d)) return false;
                made = d.CreatedSim;
                return true;
            }, DsWait, delegate { return DsHasSim(d); }, delegate { return DsRelink(d, made); }, delegate { sDsWatch[d] = new DsWatched { S = made, Left = kDsWatch }; });
            }
            finally { DsKeep(d, had); }   // a reset in a wait must not lose the claim EA's creation hook took
            return ok;
        }
        // what the hooks skipped while the body was judged: the claim, the stashed items, the car
        static void DsAccept(SimDescription d)
        {
            if (!DsHasSim(d)) return;
            FcOnCreation(d);   // DsBuilt and the far career hand-back
            OppResume(d, d.CreatedSim);
            if (sUdStash.Count > 0) UdRestore(d.CreatedSim);
            if (sUdCar.Count > 0) UdCarBack(d, d.CreatedSim);
            DsBedsBack(d);
            HeldBackTick();
        }
        // facts d: only for a body just built. Older bodies keep DsHasSim
        // others = after a throw, every other part that is missing ("none" = the body is complete), else null
        static string DsMissing(SimDescription d, Sim back, bool threw, out string others)
        {
            Sim s = d.CreatedSim;
            string[] names = new string[] { "returned", "object", "moodmanager", "buffmanager", "autonomy", "motives", "queue", "idle", "balloon", "social", "commoditymap", "lookat", "routing", "inventory", "household", "roster", "skills", "traits", "career", "occult" };
            ClearNpcCore.PartFn[] parts = new ClearNpcCore.PartFn[] {
                    delegate { return !threw && back != null && back == s; },
                    delegate { return !s.HasBeenDestroyed && Sims3.SimIFace.Objects.IsValid(s.ObjectId) && s.SimDescription == d; },
                    delegate { return s.MoodManager != null; }, delegate { return s.BuffManager != null; },
                    delegate { return s.Autonomy != null; }, delegate { return s.Motives != null; },
                    delegate { return s.InteractionQueue != null; }, delegate { return s.IdleManager != null; },
                    delegate { return s.ThoughtBalloonManager != null; }, delegate { return s.SocialComponent != null; },
                    delegate { return s.SimCommodityInteractionMap != null; }, delegate { return s.LookAtManager != null; },
                    delegate { return s.SimRoutingComponent != null; }, delegate { return s.InventoryComp != null; },
                    delegate { return d.Household != null; },
                    delegate { return d.Household.AllSimDescriptions.Contains(d); },
                    delegate { return d.SkillManager != null; }, delegate { return d.TraitManager != null; },
                    delegate { return d.CareerManager != null; }, delegate { return d.OccultManager != null; } };
            others = null;
            if (threw)
            {
                for (int i = 1; i < parts.Length; i++)
                    if (ClearNpcCore.Missing(new string[] { names[i] }, new ClearNpcCore.PartFn[] { parts[i] }) != null) others = others == null ? names[i] : others + "," + names[i];
                if (others == null) others = "none";
            }
            return ClearNpcCore.Missing(names, parts);
        }
        // EA's Instantiate threw after the body was linked (switch on or off): counted apart from other misses. The detail once a Sim
        static int sDsLateThrows;
        const int kDsLateCap = 20;
        static readonly List<ulong> sDsLateLogged = new List<ulong>();   // at most kDsLateCap
        static void DsLateThrow(SimDescription d, Exception x, string others, string what)
        {
            sDsLateThrows++;
            if (sDsLateLogged.Count >= kDsLateCap || sDsLateLogged.Contains(d.SimDescriptionId)) return;
            sDsLateLogged.Add(d.SimDescriptionId);
            string l = "desimsave: late throw sim=" + DsName(d) + " " + what + " others=" + others + " " + x.GetType().Name + ": " + x.Message + " at " + x.StackTrace;
            ShortcutLog(l); DiagLine(l);
        }
        // the half-built body of a failed build goes; the description stays as it is. Through the proxy, so the engine's own later
        // Dispose does nothing to a new link
        static void DsDropBody(SimDescription d)
        {
            Sim s = d.CreatedSim;
            if (s == null) return;
            try { if (s.Proxy != null) s.Proxy.Dispose(); else s.Dispose(); } catch (Exception x) { ShortcutLog("desimsave: half body cleanup threw " + x.GetType().Name); }
            try { AlarmManager.Global.OnDispose(s); } catch (Exception x) { ShortcutLog("desimsave: half body alarms threw " + x.GetType().Name); }
            try { EventTracker.RemoveSimReferences(s); } catch (Exception x) { ShortcutLog("desimsave: half body events threw " + x.GetType().Name); }
            try { s.Destroy(); } catch (Exception x) { ShortcutLog("desimsave: half body destroy threw " + x.GetType().Name); }
            d.CreatedSim = null;
        }
        // null = could not be read: then no FailureObject is ours
        static List<FailureObject> DsFailures()
        {
            try { return new List<FailureObject>(Sims3.Gameplay.Queries.GetObjects<FailureObject>()); }
            catch (Exception x) { ShortcutLog("desimsave: failure list threw " + x.GetType().Name); return null; }
        }
        // EA's Instantiate drops the FailureObject of an engine create failure without destroying it: ours goes, never an older one
        static void DsDropFailure(List<FailureObject> had, Vector3 at)
        {
            if (had == null) return;
            try
            {
                foreach (FailureObject f in Sims3.Gameplay.Queries.GetObjects<FailureObject>())
                    if (ClearNpcCore.OurFailure(had.Contains(f), (f.Position - at).Length(), f.mErrorText)) f.Destroy();
            }
            catch (Exception x) { ShortcutLog("desimsave: failure cleanup threw " + x.GetType().Name); }
        }
        // once a frame, before DsResumeTick reads the links, and right before the write. The frames of a save do not count
        static void DsWatchTick(bool count)
        {
            if (sDsWatch.Count == 0) return;
            foreach (KeyValuePair<SimDescription, DsWatched> e in new List<KeyValuePair<SimDescription, DsWatched>>(sDsWatch))
                try
                {
                    Sim s = e.Value.S, now = e.Key.CreatedSim;
                    if (now != null && now != s && !s.HasBeenDestroyed && Sims3.SimIFace.Objects.IsValid(s.ObjectId))
                    {
                        sDsWatch.Remove(e.Key);
                        ShortcutLog("desimsave: second body sim=" + DsName(e.Key));
                        continue;
                    }
                    DsRelink(e.Key, s);
                    if (count && --e.Value.Left <= 0) sDsWatch.Remove(e.Key);
                }
                catch (Exception x) { sDsWatch.Remove(e.Key); ShortcutLog("desimsave: watch threw " + x.GetType().Name); }
        }

        // EA's write, every path (CloudedSaveBarrier.cs): the steps before it may yield, so a late Dispose can come after the last
        // tick there. Nothing here throws into the save
        static uint DsWriteLinked(SaveBarrierCore.Write write)
        {
            try { DsWatchTick(false); } catch (Exception x) { ShortcutLog("desimsave: watch threw " + x.GetType().Name); }
            uint r = write();
            try { foreach (SimDescription d in sDsWatch.Keys) if (d.CreatedSim == null) ShortcutLog("desimsave: no link after the write sim=" + DsName(d)); }
            catch (Exception x) { ShortcutLog("desimsave: link check threw " + x.GetType().Name); }
            return r;
        }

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
            long now = CbNowUs();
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
                    int w = UD.HouseholdClaim(active, c != null && c == r.Old, DsDoomed(d), c != null,
                        DsHhSkip(d, home, false), held);
                    if (w == UD.kHhEnd) { hit = r; a = w; break; }
                    // a claim whose make failed waits longer each time, behind the others; the save tries every claim anyway
                    if (w == UD.kHhMake && UD.HhNext(r.NextUs, now, hit == null ? long.MaxValue : hit.NextUs)) { hit = r; a = w; }
                }
                catch (Exception) { }
            if (hit == null) return;
            string l;
            if (a == UD.kHhEnd)
            {
                Sim s = hit.Old;
                try { s.Destroy(); AlarmManager.Global.OnDispose(s); } catch (Exception) { }   // as DsBeforeSave: the fade alarm goes with it
                l = "desimsave: switched-to sim=" + DsName(hit.D) + " fade ended";
            }
            else
            {
                sDsHhUs = CbNowUs() + 1000000;
                Sim s = null;
                sNoYield++;
                try { s = hit.D.Instantiate(DsHome(hit.D).EntryPoint()); if (s != null) s.SetObjectToReset(); }
                catch (Exception x) { ShortcutLog("desimsave: switched-to make threw " + x.GetType().Name + " sim=" + DsName(hit.D)); }
                finally { sNoYield--; }
                bool made = s != null && DsHasSim(hit.D);
                if (made) { hit.Fails = 0; hit.NextUs = 0; }
                else hit.NextUs = CbNowUs() + UD.HhRetryUs(++hit.Fails);
                l = "desimsave: switched-to sim=" + DsName(hit.D) + (made ? " made at home" : " make FAILED, again in " + UD.HhRetryUs(hit.Fails) / 1000000 + " s");
            }
            if (sDsHhLines++ < 60) { ShortcutLog(l); DiagLine(l); }
        }

        static bool DsHhSkip(SimDescription d, Lot home, bool hb) { return UD.HhSkip(hb, home == null, delegate { return !d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost) || UdAway(d, home); }); }

        // F-D (docs/handoff/cand-review-1213.md): a save between the switch and the tick's make (Edit Town, buy mode, one make a second)
        // wrote a household member with no Sim; the save leaves household scope alone and nothing makes the member after the load.
        // The save does the tick's own two steps for every claim of the active household, nothing held: make false ends the fades
        // (before the drain), make true makes the members (after it). Only our claims; with no active household nothing is done.
        // Returns the members the file would miss, joined into names: the save refuses for them as for an NPC. A switched-to member is
        // made only by Household.PrepareToBecomeActiveHousehold, so after a load it would stay without a Sim.
        static List<ulong> DsHouseholdSave(bool make, ref string names)
        {
            Household act = Household.ActiveHousehold;
            bool hb = HhbOn();   // with it the pass runs with no active household too, but DsPlayer then takes only a Sim without a household: SaveMake tries the others
            if (act == null && !hb) return new List<ulong>();
            Dictionary<ulong, DsRec> recs = new Dictionary<ulong, DsRec>(sDs);   // a copy: the make ends the claim
            if (hb)
                foreach (KeyValuePair<ulong, SimDescription> e in sFt4Desc)   // far records the flush did not rebuild
                    if (e.Value != null && !recs.ContainsKey(e.Key)) { DsRec r = new DsRec(); r.D = e.Value; r.Far = true; recs[e.Key] = r; }
            if (!make)
            {
                foreach (DsRec r in recs.Values)
                    try { if (DsHhClaim(r, act) == UD.kHhEnd) { r.Old.Destroy(); AlarmManager.Global.OnDispose(r.Old); } }
                    catch (Sims3.SimIFace.ResetException) { throw; }
                    catch (Exception x) { ShortcutLog("desimsave: switched-to save step threw " + x.GetType().Name); }   // the make pass asks again
                return new List<ulong>();
            }
            if (hb) return HhbSave(act, recs, ref names);
            List<ulong> lost = UD.HouseholdMake(recs.Keys, delegate (ulong id) { return DsHhClaim(recs[id], act); }, delegate (ulong id)
            {
                SimDescription d = recs[id].D;
                Vector3 door = DsHome(d).EntryPoint();
                if (!DsBuild(d, "switched-to", door, delegate { Sim s = d.Instantiate(door); if (s != null) s.SetObjectToReset(); return s; })) return;
                string l = "desimsave: switched-to sim=" + DsName(d) + " made at home for the save";
                ShortcutLog(l); DiagLine(l);
            });
            if (ShortcutOn("repairlostsim")) lost.RemoveAll(delegate (ulong id)
            {
                try
                {
                    DsRec r = recs[id];
                    if (DsHhClaim(r, act) != UD.kHhMake) return false;
                    Vector3 at; bool haveAt;
                    return (DsMake(r.D, 2, out at, out haveAt) || DsRepair(r.D, at, haveAt)) && DsHhClaim(r, act) == UD.kHhNone;
                }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception x) { ShortcutLog("desimsave: switched-to repair threw " + x.GetType().Name); return false; }
            });
            foreach (ulong id in lost)
            {
                DsAddName(ref names, recs[id].D);
                string l = "desimsave: ERROR household member has no Sim in this save sim=" + DsName(recs[id].D);
                ShortcutLog(l); DiagLine(l);
            }
            return lost;
        }
        static int DsHhClaim(DsRec r, Household act)
        {
            SimDescription d = r.D;
            Sim c = d.CreatedSim;
            bool hb = HhbOn(), ours = hb ? DsPlayer(d) : d.Household == act;
            // before the reads that can throw: a throw means lost, and an NPC would get the household's refusal. SaveMake handles it
            if (hb && !ours && (c == null || c != PlumbBob.SelectedActor)) return UD.kHhNone;
            Lot home = DsHome(d);
            // with hhbodiless a member with no home lot is not skipped: it is repaired or the save says so
            bool skip = DsHhSkip(d, home, hb);
            return UD.HouseholdClaim(ours || (c != null && c == PlumbBob.SelectedActor), c != null && c == r.Old, DsDoomed(d), c != null, skip, false);
        }

        static bool HhbOn() { return ShortcutOn("hhbodiless"); }
        static string sHhbNames { get { return SaveRun.Cur.sHhbNames; } set { SaveRun.Cur.sHhbNames = value; } }   // household members the last DsBeforeSave could not put back
        static bool sHhbCopy { get { return SaveRun.Cur.sHhbCopy; } set { SaveRun.Cur.sHhbCopy = value; } }   // every one of them waits only for the copy of the old save
        static bool sHhbGame { get { return SaveRun.Cur.sHhbGame; } set { SaveRun.Cur.sHhbGame = value; } }   // this save is the player's own, so a copy of the old save counts
        static List<ulong> sRpWait { get { return SaveRun.Cur.sRpWait; } set { SaveRun.Cur.sRpWait = value; } }   // repairlostsim: Sims whose repair waits for that copy
        static string sRpNames { get { return SaveRun.Cur.sRpNames; } set { SaveRun.Cur.sRpNames = value; } }
        static bool sRpOldTold;   // once a process

        // hhbodiless: repair, then reset after the old save is copied, else lost (DsRefuse only tells)
        static List<ulong> HhbSave(Household act, Dictionary<ulong, DsRec> recs, ref string names)
        {
            List<ulong> lost = new List<ulong>();
            List<int> all = new List<int>();
            foreach (ulong one in recs.Keys)
            {
                ulong id = one;
                UD.SaveAsk copied = delegate { return sHhbGame && (sCn.CoveredStill(id, CloudedIc.Carry) || CnSureNow() && sCn.CopyIs(sCnName) && sCn.Recheck(ClearNpcCore.kClear, CloudedIc.Carry) == ClearNpcCore.kClear); };
                DsRec r = recs[id];
                SimDescription d = r.D;
                Lot home = null;
                try { home = DsHome(d); } catch (Exception) { }
                UD.SaveAct reset = null;
                if (home != null) reset = delegate (ulong x) { Vector3 door = home.EntryPoint(); DsBuild(d, "reset", door, delegate { Sim s = d.Instantiate(door); if (s != null) s.SetObjectToReset(); return s; }); };
                int o = UD.HouseholdFix(id, delegate (ulong x) { return DsHhClaim(r, act); }, delegate (ulong x) { Vector3 at; bool haveAt; if (!DsMake(d, 1) && !DsMake(d, 2, out at, out haveAt)) DsRepair(d, at, haveAt); }, reset, copied);
                all.Add(o);
                if (o == UD.kHbFine) continue;
                string name = DsName(d), l;
                if (o == UD.kHbRepaired || o == UD.kHbReset)
                {
                    try { if (sFt4Desc.ContainsKey(id)) { sFt4.Drop(id, sFt4Ops); if (sFt4Desc.ContainsKey(id)) sFt4Ops.Forget(id); DsCareer(id, d); } }
                    catch (Exception x) { ShortcutLog("hhbodiless: far record threw " + x.GetType().Name + " sim=" + name); }
                    l = "hhbodiless: " + (o == UD.kHbReset ? "reset" : "repaired") + " sim=" + name;
                    if (o == UD.kHbReset) SgNotice(name + " lost their body and was reset at home.");
                }
                else
                {
                    lost.Add(id);
                    DsAddName(ref names, d);
                    DsAddName(ref SaveRun.Cur.sHhbNames, d);
                    l = "hhbodiless: lost sim=" + name + " why=" + (o == UD.kHbNeedCopy ? "no copy of the old save yet" : home == null ? "no home lot" : "repair and reset failed");
                }
                ShortcutLog(l); DiagLine(l);
            }
            sHhbCopy = UD.HbCopy(all);
            return lost;
        }
        // never empty and never throws: a refusal must not get lost over a name
        static string DsName(SimDescription d) { try { string s = d.FullName; return string.IsNullOrEmpty(s) ? "?" : s; } catch (Exception) { return "?"; } }
        static void DsAddName(ref string names, SimDescription d) { names += (names.Length > 0 ? ", " : "") + DsName(d); }

        // G2: the save's scope answer (UD.SaveScope). Only for the ids of sDs / sFt4Desc, NPCs when we took them; every other site keeps IsPlayerDesc
        static int sDsNoActive;   // NPCs made in saves with no active household (counter kDsNoActive)
        const int kDsNoActive = 9363;
        static bool DsPlayer(SimDescription d)
        {
            try { return DsScope(d); }
            catch (Exception) { return true; }   // unreadable = unknown scope = household
        }
        static bool DsScope(SimDescription d) { return UD.SaveScope(DsActive() == null, d == null, d != null && d.Household == null, PlayerDescRead(d)); }   // throws when unreadable
        // our fade still runs: its destroy alarm would go into the file and take the Sim after the load
        static bool DsFades(SimDescription d) { DsRec r; return d != null && sDs.TryGetValue(d.SimDescriptionId, out r) && r.Old != null && d.CreatedSim == r.Old && !DsDoomed(d); }

        // UdRsDecide's rules without the clouded-home one; no home = EA's service / townie pool
        static int DsDecide(SimDescription d) { int why; return DsDecide(d, out why); }
        // why: when the save has no Sim for it, what stopped it (ClearNpcCore)
        static int DsDecide(SimDescription d, out int why)
        {
            why = ClearNpcCore.kScopeUnreadable;
            try
            {
                bool player = DsScope(d);
                why = ClearNpcCore.kReadThrew;
                Lot home = d == null ? null : DsHome(d);
                why = ClearNpcCore.kFadeStuck;
                if (!player && DsFades(d)) return UD.kRsUnsure;   // DsBeforeSave could not end it
                why = ClearNpcCore.kReadThrew;
                DsRec c;
                bool lost = d != null && sDs.TryGetValue(d.SimDescriptionId, out c) && c.Lost;
                return UD.SaveDecide(d == null || DsHasSim(d), player, home != null && UdAway(d, home), d != null && (!d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost)),
                    FarSimT4Core.OddAtSave(lost, d != null && (home == null || d.AssignedRole != null || (d.IsGenie && !OsFreeGenie(d)) || d.IsImaginaryFriend)));
            }
            catch (Exception) { return UD.kRsUnsure; }   // unreadable: not touched, and the save refuses (it may be an NPC we removed)
        }

        // try 1: footpath beside the home; later tries: the home's entry point (the Instantiate hook pages a clouded home in)
        static bool DsMake(SimDescription d, int attempt) { Vector3 spot; bool have; return DsMake(d, attempt, out spot, out have); }
        // have = a spot was found, spot = that one (DsRepair)
        static bool DsMake(SimDescription d, int attempt, out Vector3 spot, out bool have)
        {
            bool real = false;   // EA's Instantiate was reached with its lot in the world (ClearNpcCore.Tried)
            bool noSpot = false, haveAt = false;
            Vector3 at = Vector3.Zero;
            sNoYield++;
            try
            {
                Lot home = DsHome(d);
                if (home == null)
                {   // only a lost rebuild comes here (DsDecide): its last spot, never on a lot that is out
                    DsRec c;
                    if (!sDs.TryGetValue(d.SimDescriptionId, out c) || !c.HasAt) noSpot = true;
                    else
                    {
                        bool lotOut = CbOut(LotManager.GetLotAtPoint(c.At));
                        if (!FrbAt(d, c.At, !lotOut, "save", out at)) { if (lotOut) noSpot = true; else at = c.At; }
                    }
                }
                else if (attempt != 1) at = home.EntryPoint();   // the last try stays as it was: a save never fails over the view
                else if (!FrbAt(d, Vector3.Zero, false, "save", out at)) at = Service.GetPositionInRandomLot(home);
                haveAt = !noSpot;
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { ShortcutLog("desimsave: make threw " + x.GetType().Name + " sim=" + DsName(d) + " try=" + attempt); }
            finally { sNoYield--; }
            spot = at; have = haveAt;
            if (noSpot) return false;   // no spot: not a try (ClearNpcCore.Tried)
            if (haveAt ? DsBuild(d, "try=" + attempt, at, delegate { real = CnReal(d, at); return DsTestFails(d) ? null : d.Instantiate(at); }) : DsHasSim(d)) return true;
            sCn.Tried(d.SimDescriptionId, ClearNpcCore.kMakeFailed, real);
            return false;
        }

        // test only (queue repairlostsim-smoke-1223): the normal tries of one never-played NPC skip EA's Instantiate, so only DsRepair can build it.
        // Inert until reflect_call arms it; never a household, selected or unknown-scope Sim
        static bool sRpTest;
        static ulong sRpTestId;
        static int sRpTestSkips;
        static bool sRpNoRepair, sRpNoCopy;   // test faults: DsRepair fails for the picked NPC; the native copy is never armed
        static ClearNpcCore.Carry CnCarry()
        {
            if (!sRpNoCopy) return CloudedIc.Carry;
            return delegate(int op, uint lo, uint hi) { return op == 12 ? 0 : CloudedIc.Carry(op, lo, hi); };
        }
        static bool DsTestFails(SimDescription d)
        {
            if (!sRpTest) return false;
            if (ClearNpcCore.NeedsCopy(delegate(ulong i) { return CnScope(d); }, d.SimDescriptionId, delegate { return CnPast(d); })) return false;
            if (sRpTestId == 0) sRpTestId = d.SimDescriptionId;
            if (d.SimDescriptionId != sRpTestId) return false;
            sRpTestSkips++;
            return true;
        }

        public static string RepairLostSimTest(string op)
        {
            if (op == "arm" || op == "arm-off" || op == "arm-norepair" || op == "arm-nocopy" || op == "arm-nolist" || op == "arm-nonative")
            {
                sLsTest = op == "arm-nolist" ? 1 : op == "arm-nonative" ? 2 : 0;
                if (op == "arm-off") Instantiator.kRepairLostSim = false;   // control arm
                sRpTest = true; sRpTestId = 0; sRpTestSkips = 0;
                sRpNoRepair = op == "arm-norepair" || op == "arm-nocopy" || sLsTest != 0; sRpNoCopy = op == "arm-nocopy";
                return "repairtest: armed on=" + ShortcutOn("repairlostsim");
            }
            sRpTest = sRpNoRepair = sRpNoCopy = false; sLsTest = 0;   // any other op ends the fault: later saves and loads build normally
            SimDescription d = sRpTestId == 0 ? null : SimDescription.Find(sRpTestId);
            string l = "repairtest: skipped=" + sRpTestSkips + " picked=" + (sRpTestId != 0 ? 1 : 0) + " exists=" + (d != null && d.IsValidDescription && !d.IsDead && d.Household != null ? 1 : 0)
                + " body=" + (d != null && DsHasSim(d) ? 1 : 0) + " sim=" + (d == null ? "?" : DsName(d));
            ShortcutLog(l); DiagLine(l);
            return l;
        }

        // every valid outfit but the default one, Everyday first; no Supernatural
        static List<ResourceKey> DsOtherOutfits(SimDescription d)
        {
            List<ResourceKey> keys = new List<ResourceKey>();
            foreach (OutfitCategories cat in new OutfitCategories[] { OutfitCategories.Everyday, OutfitCategories.Formalwear, OutfitCategories.Athletic, OutfitCategories.Sleepwear, OutfitCategories.Swimwear, OutfitCategories.Outerwear })
                try
                {
                    for (int i = cat == OutfitCategories.Everyday ? 1 : 0; i < d.GetOutfitCount(cat); i++)
                    {
                        SimOutfit o = d.GetOutfit(cat, i);
                        if (o != null && o.IsValid) keys.Add(o.Key);
                    }
                }
                catch (Exception x) { ShortcutLog("desimsave: outfits threw " + x.GetType().Name + " sim=" + DsName(d)); }
            return keys;
        }

        // bodies kept incomplete for want of the copy (DsBuild). The first save asks for the copy and refuses; with the copy there the
        // next one rebuilds the Sim in the session and is written when the new body passes (ClearNpcCore.ShortRepair)
        // the value is the body that was remembered, null once we dropped it
        static readonly Dictionary<SimDescription, Sim> sDsShort = new Dictionary<SimDescription, Sim>();
        static bool sDsShortBusy { get { return SaveRun.Cur.sDsShortBusy; } set { SaveRun.Cur.sDsShortBusy = value; } }
        static string sDsShortLeft { get { return SaveRun.Cur.sDsShortLeft; } set { SaveRun.Cur.sDsShortLeft = value; } }   // what could not be set aside, for the refusal
        // the beds a dropped short body owned: given to its new body (DsAccept)
        static readonly Dictionary<ulong, List<KeyValuePair<Bed, BedData>>> sDsBeds = new Dictionary<ulong, List<KeyValuePair<Bed, BedData>>>();
        static void DsBedsOff(Sim s)
        {
            try
            {
                if (s == null || s.LotHome == null) return;
                List<KeyValuePair<Bed, BedData>> owned = new List<KeyValuePair<Bed, BedData>>();
                foreach (Bed b in s.LotHome.GetObjects<Bed>())
                {
                    foreach (BedData p in b.PartComp.PartDataList.Values) if (p.Owner == s) owned.Add(new KeyValuePair<Bed, BedData>(b, p));
                    if (s.Bed == b) sUdBeds++;
                    b.RelinquishOwnership(s, s.Household);
                }
                if (owned.Count == 0) return;
                sDsBeds[s.SimDescription.SimDescriptionId] = owned;
                ShortcutLog("desimsave: short beds released=" + owned.Count + " sim=" + DsName(s.SimDescription));
            }
            catch (Exception x) { ShortcutLog("desimsave: short beds threw " + x.GetType().Name); }
        }
        static void DsBedsBack(SimDescription d)
        {
            List<KeyValuePair<Bed, BedData>> owned;
            if (!sDsBeds.TryGetValue(d.SimDescriptionId, out owned)) return;
            sDsBeds.Remove(d.SimDescriptionId);
            foreach (KeyValuePair<Bed, BedData> e in owned)
                try { if (!e.Key.HasBeenDestroyed && e.Value.Owner == null) e.Key.ClaimOwnership(d.CreatedSim, e.Value); }   // not one given away since
                catch (Exception x) { ShortcutLog("desimsave: short bed back threw " + x.GetType().Name + " sim=" + DsName(d)); }
        }
        static List<ulong> sDsShortRefused { get { return SaveRun.Cur.sDsShortRefused; } }
        // ForceSelectActor(null) makes ActiveHousehold null. The household it was stays the answer (DsActive) until someone of it is
        // selected again; sDsReselect = the Sim that was selected. Both outlive a failed rebuild in a one-Sim household
        static Household sDsDeselected;
        static SimDescription sDsReselect;
        static Household DsActive() { return Household.ActiveHousehold ?? sDsDeselected; }
        // wishes live on the body: exported before the drop, set up again on the next one
        static readonly Dictionary<ulong, bool> sDsWishes = new Dictionary<ulong, bool>();
        static bool DsDeselect(SimDescription d)
        {
            sDsDeselected = DsActive();
            sDsReselect = d;
            PlumbBob.ForceSelectActor(null);
            return PlumbBob.SelectedActor == null;
        }
        // EA's force select returns true even after a swallowed exception: the answer is what is selected now
        static bool DsSelect(Sim s)
        {
            try { if (s == null || s.HasBeenDestroyed) return false; PlumbBob.ForceSelectActor(s); return PlumbBob.SelectedActor == s; }
            catch (Exception x) { ShortcutLog("desimsave: select threw " + x.GetType().Name); return false; }
        }
        static void DsReselect(SimDescription d)
        {
            Sim now = PlumbBob.SelectedActor;
            // the player selected someone since: a kept choice would switch the household back in a later save
            if (now != null && !now.HasBeenDestroyed) { sDsDeselected = null; sDsReselect = null; return; }
            bool ok = DsHasSim(d) && DsSelect(d.CreatedSim);
            if (!ok && sDsDeselected != null)
                try { foreach (Sim o in sDsDeselected.Sims) if (ok = DsSelect(o)) break; }
                catch (Exception x) { ShortcutLog("desimsave: reselect threw " + x.GetType().Name); }
            if (ok) { sDsDeselected = null; sDsReselect = null; }
            else ShortcutLog("desimsave: nobody could be selected sim=" + DsName(d));
        }
        static void DsWishesBack(SimDescription d)
        {
            if (!sDsWishes.ContainsKey(d.SimDescriptionId) || !DsHasSim(d)) return;
            Sim s = d.CreatedSim;
            try { s.NullDnPManager(); s.SetUpDnPManagerFromExport(); sDsWishes.Remove(d.SimDescriptionId); }
            catch (Exception x)
            {
                ShortcutLog("desimsave: wishes back threw " + x.GetType().Name + " sim=" + DsName(d));
                try { s.NullDnPManager(); } catch (Exception) { }   // EA then makes a fresh one
            }
        }
        static void DsShortSave(ref string names)
        {
            sDsShortBusy = false;
            sDsShortRefused.Clear();
            sDsShortLeft = "";
            foreach (KeyValuePair<SimDescription, Sim> e in new List<KeyValuePair<SimDescription, Sim>>(sDsShort))
            {
                SimDescription d = e.Key;
                try
                {
                    // dead, culled, moved, faded or replaced since: not ours to rebuild (the normal save step still sees it)
                    if (ClearNpcCore.ShortStale(delegate { return DsShortLeft(d); }, e.Value == null, delegate { return d.CreatedSim == e.Value && DsHasSim(d); }))
                    { sDsShort.Remove(d); ShortcutLog("desimsave: short body forgotten sim=" + DsName(d)); continue; }
                    int r = DsShortRepair(d);
                    if (r == ClearNpcCore.kShDone) { sDsShort.Remove(d); continue; }
                    if (r == ClearNpcCore.kShWait && ClearNpcCore.ShortWrites(sHhbGame, CnFileThere(), delegate { return sCn.CannotConfirm(sCnName, CloudedIc.Carry); }))
                    {   // no copy can ever come, so refusing would lock the town: written as it is, the body stays for a later repair
                        ShortcutLog("desimsave: short body saved as it is, no safety copy possible sim=" + DsName(d));
                        SgNotice(ClearNpcCore.AsItIsText(DsName(d)));
                        continue;
                    }
                    if (r == ClearNpcCore.kShWait) DsNoCopy(d);
                    if (r == ClearNpcCore.kShBusy) sDsShortBusy = true;
                    ShortcutLog("desimsave: short body stays refused sim=" + DsName(d) + " why=" + r);
                    DsAddName(ref names, d);
                    sDsShortRefused.Add(d.SimDescriptionId);
                    sCnNamed++;   // RepairText's "only": every name counted
                }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception x) { names = "?"; sDsShortRefused.Add(e.Key.SimDescriptionId); ShortcutLog("desimsave: incomplete body check threw " + x.GetType().Name); }
            }
        }
        static bool DsShortLeft(SimDescription d) { return DsShortGone(d) || sFt4Desc.ContainsKey(d.SimDescriptionId); }
        static bool DsShortGone(SimDescription d)
        {
            return !d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost) || d.Household == null || UdAway(d, DsHome(d));
        }

        // a far record whose Sim is built again: the record ends and the resume pass takes the Sim
        static void DsHandBack(DsRec r)
        {
            ulong id = r.D.SimDescriptionId;
            sFt4.Drop(id, sFt4Ops);   // the record ends, its car goes to the new Sim
            if (sFt4Desc.ContainsKey(id)) sFt4Ops.Forget(id);   // a take without a record
            try { DsCareer(id, r.D); } catch (Exception x) { ShortcutLog("desimsave: career threw " + x.GetType().Name + " sim=" + DsName(r.D)); }
            r.Old = r.D.CreatedSim; sDsResume[id] = r;
        }

        // the short body has lived: it goes only after its items and car are verifiably in the stash and car records, which the
        // accepted new body takes back (DsAccept). Household included (Rodney 2026-12-22), behind the same copy as DsRepair
        static int DsShortRepair(SimDescription d)
        {
            Sim s = DsHasSim(d) ? d.CreatedSim : null;
            bool selected = false, haveAt = false;
            Vector3 at = Vector3.Zero;
            // a read that throws on a broken body holds nothing (logged, the safety copy has it): else every save is refused
            ClearNpcCore.ThrewFn threw = ClearNpcCore.Rethrowing(delegate(string step, Exception x) { ShortcutLog("desimsave: short " + step + " threw " + x.GetType().Name + " sim=" + DsName(d)); });
            try
            {
                return ClearNpcCore.ShortRepair(
                    delegate { string others; return DsHasSim(d) && DsMissing(d, d.CreatedSim, false, out others) == null; },
                    delegate { return !ClearNpcCore.NeedsCopy(delegate(ulong i) { return CnScope(d); }, d.SimDescriptionId, delegate { return CnPast(d); })
                        || sHhbGame && CnSureNow() && sCn.CopyThere(sCnName, CloudedIc.Carry); },
                    delegate
                    {
                        if (s == null) return true;
                        // carried, riding, in a vehicle, ridden or carrying: what is held would go with the body
                        if (ClearNpcCore.Holds(delegate { return s.Parent != null; }, "parent", threw)
                            || ClearNpcCore.Holds(delegate { return s.Posture is Sims3.Gameplay.ActorSystems.SimCarryingObjectPosture; }, "posture", threw)
                            || ClearNpcCore.Holds(delegate { foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (o.Parent == s) return true; return false; }, "riders", threw)) return false;
                        selected = PlumbBob.SelectedActor == s;
                        return true;
                    },
                    delegate
                    {
                        if (s == null) return true;
                        haveAt = ClearNpcCore.Holds(delegate { at = s.Position; return !CbOut(LotManager.GetLotAtPoint(at)); }, "position", threw);   // never onto a clouded lot
                        UdKeepState(s, false);
                        UdCarOff(s, true);
                        List<string> left = new List<string>();
                        if (ClearNpcCore.Holds(delegate { return s.GetReservedVehicle() != null; }, "car", threw)) left.Add("their car");
                        ClearNpcCore.Holds(delegate
                        {
                            Inventory inv = s.Inventory;
                            if (inv != null)
                                foreach (Sims3.Gameplay.Interfaces.IGameObject o in inv.FindAll<Sims3.Gameplay.Interfaces.IGameObject>(false))
                                    if (DirectSaveCore.ItemStash(DvItemsOn(), DvGranted(inv, d.SimDescriptionId, o))) left.Add(DsItemName(o));
                            return left.Count > 0;
                        }, "items", threw);
                        if (left.Count == 0) return !selected || DsDeselect(d);   // last: nothing but the drop and the rebuild follows
                        string what = DsName(d) + ": " + string.Join(", ", left.ToArray());
                        sDsShortLeft += (sDsShortLeft.Length > 0 ? "; " : "") + what;
                        ShortcutLog("desimsave: short body keeps " + what);
                        return false;
                    },
                    delegate { if (s != null) { sUdStash.Back(d.SimDescriptionId, s.Inventory, sUdStashOps, null); UdCarBack(d, s); } },
                    delegate
                    {
                        DsClaim(d, null);   // a failed rebuild stays ours: made again later
                        DsBedsOff(s);
                        try { if (s != null && s.DreamsAndPromisesManager != null) { d.DnPExportData = new DnPExportData(d); sDsWishes[d.SimDescriptionId] = true; } }
                        catch (Exception x) { ShortcutLog("desimsave: wishes of " + DsName(d) + " " + x.GetType().Name); }
                        DsDropBody(d);
                        sDsShort[d] = null;
                        FcBodyDropped(d);
                        sDsBuilds.Late = true;   // the old body's queued Dispose must not unlink the new one
                    },
                    delegate { return DsRepair(d, at, haveAt); },   // recreate inside, when the repair fails
                    threw);
            }
            finally
            {
                // the new body, or the old one when it was kept; also a Sim still waiting from an earlier failed rebuild
                if (sDsReselect == d) DsReselect(d);
                DsWishesBack(d);
            }
        }

        static string DsItemName(Sims3.Gameplay.Interfaces.IGameObject o)
        {
            try { return o.GetLocalizedName(); }
            catch (Exception) { return o.GetType().Name; }
        }

        // nothing of the Sim is touched without the copy; the save that wants one asks for it and refuses
        static void DsNoCopy(SimDescription d)
        {
            // waits for the copy only where one can come: the player's own save, and not one already known to have no old file
            bool cannot = sHhbGame && sCn.CannotConfirm(sCnName, CloudedIc.Carry);
            if (cannot && !sRpOldTold) { sRpOldTold = true; SgNotice("A broken Sim is not repaired: the mod's native part is too old to confirm the safety copy."); }
            bool wait = sHhbGame && !cannot && !(sCn.CopyIs(sCnName) && !sCn.HasCopy);
            if (wait && !sRpWait.Contains(d.SimDescriptionId)) { sRpWait.Add(d.SimDescriptionId); DsAddName(ref SaveRun.Cur.sRpNames, d); }
            DsCount(kDsReNoCopy);
            ShortcutLog("desimsave: no repair for sim=" + DsName(d) + " why=" + (cannot ? "the native cannot confirm the copy" : wait ? "no copy of the old save yet" : sHhbGame ? "no old save to copy" : "travel or move save"));
        }

        // counters: fixes slots 9680-9687
        const int kDsRe = 9680, kDsReTried = 0, kDsReOk = 1, kDsReFailed = 2, kDsReOutfit = 3, kDsReJob = 4, kDsReDrop = 5, kDsReRefused = 6, kDsReNoCopy = 7;
        static readonly int[] sDsRe = new int[8];
        static void DsCount(int i) { PatchCounters()[kDsRe + i] = ++sDsRe[i]; }

        // the repair failed: build the Sim again with a borrowed outfit and/or no job (switch recreatelostsim). Same record, same ID
        static bool DsRecreate(SimDescription d, Vector3 at, bool haveAt)
        {
            bool on = ShortcutOn("recreatelostsim");
            if (!on) return false;
            ClearNpcCore.ThrewFn threw = ClearNpcCore.Rethrowing(delegate(string step, Exception x) { ShortcutLog("desimsave: recreate " + step + " threw " + x.GetType().Name + " sim=" + DsName(d)); });
            // a link left over (a destroyed body not yet unlinked) or no spot on a loaded lot: nothing to build on
            if (d.CreatedSim != null || !haveAt || CbOut(LotManager.GetLotAtPoint(at))) { ShortcutLog("desimsave: no recreate for sim=" + DsName(d) + " why=" + (d.CreatedSim != null ? "old body still linked" : "no spot")); return false; }
            DsSwap outfit = new DsSwap(), job = new DsSwap(), school = new DsSwap();
            ClearNpcCore.RePart[] parts = new ClearNpcCore.RePart[] { DsOutfitPart(d, outfit), DsJobPart(d, "job", "mJob", job), DsJobPart(d, "school", "mSchool", school) };
            List<string> lost = new List<string>();
            int r = sCn.Recreate(on, delegate { return sHhbGame && CnSureNow() && sCn.CopyThere(sCnName, CloudedIc.Carry); }, parts,
                delegate(ClearNpcCore.RepairFn aside, ClearNpcCore.RepairFn keep)
                {
                    DsCount(kDsReTried);
                    return DsBuild(d, "recreate", at, delegate
                    {
                        bool ready = false, kept = false;
                        Sim made = null;
                        try { sDsAt = "aside"; ready = aside(); if (ready) { sDsAt = "instantiate"; made = d.Instantiate(at, sDsDeselected == null); } }
                        finally { sDsAt += ",keep"; kept = keep(); }   // before the body is judged
                        return ready && kept ? made : null;
                    });
                }, delegate
                {
                    try { Sim s = d.CreatedSim; if (s != null) s.Destroy(); d.CreatedSim = null; }
                    finally { foreach (ClearNpcCore.RePart part in parts) part.Back(); }
                }, threw, lost);
            if (r == ClearNpcCore.kReWait) { DsNoCopy(d); return false; }
            if (r != ClearNpcCore.kReDone)
            {
                DsCount(kDsReFailed);
                string f = "desimsave: recreate failed for sim=" + DsName(d) + (outfit.Note != null ? " outfit=" + outfit.Note : "");
                ShortcutLog(f); DiagLine(f);
                return false;
            }
            DsCount(kDsReOk);
            if (lost.Contains("outfit")) DsCount(kDsReOutfit);
            if (lost.Contains("job")) DsLeaveJob(d, job);
            if (lost.Contains("school")) DsLeaveSchool(d, school);
            string l = "desimsave: recreated sim=" + DsName(d) + " lost=" + (lost.Count > 0 ? string.Join(",", lost.ToArray()) : "none")
                + (lost.Contains("outfit") ? " outfit-from=" + outfit.Note : "") + (lost.Contains("job") ? " job-was=" + job.Note : "") + (lost.Contains("school") ? " school-was=" + school.Note : "");
            ShortcutLog(l); DiagLine(l);
            string say = ClearNpcCore.RecreatedText(DsName(d), lost.Contains("outfit"), lost.Contains("job"), lost.Contains("school"));
            if (say != null) SgNotice(say);
            return true;
        }

        // one part set aside: the original values while the default is in (Aside twice keeps the first original), Note for the log
        sealed class DsSwap { public bool In, NoDonor; public object[] Was; public object Made; public string Note; }

        static readonly FieldInfo sDsOutfits = typeof(SimDescriptionCore).GetField("mOutfits", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sDsDefaultKey = typeof(SimDescription).GetField("mDefaultOutfitKey", BindingFlags.Instance | BindingFlags.NonPublic);

        // no usable outfit = own copies of a matching resident's. The other Sim is only read
        static ClearNpcCore.RePart DsOutfitPart(SimDescription d, DsSwap w)
        {
            FieldInfo[] f = new FieldInfo[] { sDsOutfits, sCtMaternity, sDsDefaultKey };
            ClearNpcCore.RePart p = new ClearNpcCore.RePart { Name = "outfit" };
            p.Read = delegate { SimOutfit o = d.GetOutfit(OutfitCategories.Everyday, 0); return o != null && o.IsValid; };
            p.Back = delegate
            {
                if (!w.In) return;
                for (int i = 0; i < f.Length; i++) f[i].SetValue(d, w.Was[i]);
                w.In = false;
            };
            p.Aside = delegate
            {
                if (w.In) return true;
                bool reads = ClearNpcCore.Holds(p.Read, "read outfit", delegate(string step, Exception x) { ShortcutLog("desimsave: " + step + " threw " + x.GetType().Name + " sim=" + DsName(d)); });
                if (d.IsPet)
                {   // a working outfit is never replaced, nothing is borrowed; a save does not build, the frame after it does
                    if (reads) return false;
                    if (sDsInSave) { DsPetQueue(d); return false; }
                    if (w.Made == null) w.Made = DsPetStock(d, out w.Note);
                }
                else if (w.Made == null)
                {   // a clean donor, else stock EA clothes: a Sim is not refused for lack of an outfit
                    if (!w.NoDonor) w.Made = DsBorrow(d, out w.Note);
                    w.NoDonor = w.Made == null;
                    if (w.Made == null) w.Made = DsHumanStock(d, out w.Note);
                }
                if (w.Made == null) return false;
                w.Was = new object[] { f[0].GetValue(d), f[1].GetValue(d), f[2].GetValue(d) };
                w.In = true;
                List<KeyValuePair<OutfitCategories, ResourceKey>> made = (List<KeyValuePair<OutfitCategories, ResourceKey>>)w.Made;
                // an outfit that reads is swapped whole only to test the build (it is put back); one that does not keeps every valid other
                f[0].SetValue(d, DsMend(reads ? null : w.Was[0] as OutfitCategoryMap, made));
                f[1].SetValue(d, DsMend(reads ? null : w.Was[1] as OutfitCategoryMap, null));
                if (reads || !(w.Was[2] is ResourceKey) || !new SimOutfit((ResourceKey)w.Was[2]).IsValid) f[2].SetValue(d, made[0].Value);
                return true;
            };
            return p;
        }

        // copies for d of the first matching resident's clean outfits, one a category, Everyday first and required. null = no match
        static List<KeyValuePair<OutfitCategories, ResourceKey>> DsBorrow(SimDescription d, out string from)
        {
            from = "no match";
            OutfitCategories[] cats = new OutfitCategories[] { OutfitCategories.Everyday, OutfitCategories.Naked, OutfitCategories.Formalwear, OutfitCategories.Athletic, OutfitCategories.Sleepwear, OutfitCategories.Swimwear, OutfitCategories.Outerwear };
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.LotHome == null) continue;
                foreach (SimDescription src in h.AllSimDescriptions)
                    try
                    {
                        if (src == d || src.Age != d.Age || src.Gender != d.Gender || src.Species != d.Species) continue;
                        List<List<KeyValuePair<OutfitCategories, ResourceKey>>> got;
                        SimBuilder b = new SimBuilder();
                        try
                        {
                            b.TextureSize = 1024u;
                            b.UseCompression = true;
                            got = PetStockCore.CleanCopy<List<KeyValuePair<OutfitCategories, ResourceKey>>>(cats.Length,
                                delegate(int i, int unused)
                                {
                                    OutfitCategories cat = cats[i];
                                    SimOutfit o = src.GetOutfit(cat, 0);
                                    // the donor's parts first: nothing is built from a CC outfit
                                    if (o == null || !o.IsValid || !DsPetClean(DsOne(cat, o.Key))) return null;
                                    b.Clear();
                                    OutfitUtils.SetOutfit(b, o, d, false);   // no yield
                                    ResourceKey k = b.CacheOutfit("ts3fixes_recreate_" + d.SimDescriptionId + "_" + cat);
                                    if (k == o.Key || !new SimOutfit(k).IsValid) throw new InvalidOperationException("no own copy");
                                    return DsOne(cat, k).Made;
                                },
                                delegate(int i, List<KeyValuePair<OutfitCategories, ResourceKey>> made) { return DsPetClean(new DsLook { Made = made }); });
                        }
                        finally { b.Dispose(); }
                        if (got == null) continue;
                        from = DsName(src);
                        List<KeyValuePair<OutfitCategories, ResourceKey>> all = new List<KeyValuePair<OutfitCategories, ResourceKey>>();
                        foreach (List<KeyValuePair<OutfitCategories, ResourceKey>> l in got) all.AddRange(l);
                        return all;
                    }
                    catch (Exception x) { ShortcutLog("desimsave: outfit of " + DsName(src) + " threw " + x.GetType().Name); }
            }
            return null;
        }

        static DsLook DsOne(OutfitCategories cat, ResourceKey k)
        {
            return new DsLook { Made = new List<KeyValuePair<OutfitCategories, ResourceKey>> { new KeyValuePair<OutfitCategories, ResourceKey>(cat, k) } };
        }

        // unreadable job or school = none. The field only, so a failed recreate can put it back
        static ClearNpcCore.RePart DsJobPart(SimDescription d, string name, string field, DsSwap w)
        {
            FieldInfo f = typeof(CareerManager).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            ClearNpcCore.RePart p = new ClearNpcCore.RePart { Name = name };
            p.Read = delegate
            {
                Occupation o = d.CareerManager == null ? null : (Occupation)f.GetValue(d.CareerManager);
                if (o == null) return true;
                Career c = o as Career;
                return o.OwnerDescription == d && (c == null || c.CurLevel != null);
            };
            p.Back = delegate { if (w.In) { f.SetValue(d.CareerManager, w.Was[0]); w.In = false; } };
            p.Aside = delegate
            {
                if (w.In) return true;
                if (d.CareerManager == null) return false;
                w.Was = new object[] { f.GetValue(d.CareerManager) };
                w.In = true;
                f.SetValue(d.CareerManager, null);
                try { w.Note = w.Was[0] == null ? "none" : ((Occupation)w.Was[0]).Guid.ToString(); } catch (Exception) { w.Note = "unreadable"; }
                return true;
            };
            return p;
        }

        // the body passed: EA's own leave for what was dropped, so bosses and coworkers let go; the field ends empty either way
        static void DsLeaveJob(SimDescription d, DsSwap w)
        {
            DsCount(kDsReJob);
            w.In = false;
            FieldInfo f = typeof(CareerManager).GetField("mJob", BindingFlags.Instance | BindingFlags.NonPublic);
            try { f.SetValue(d.CareerManager, w.Was[0]); ((Occupation)w.Was[0]).LeaveJob(false, Career.LeaveJobReason.kDebug); }
            catch (Exception x) { ShortcutLog("desimsave: leave job threw " + x.GetType().Name + " sim=" + DsName(d)); }
            finally { f.SetValue(d.CareerManager, null); }
        }
        static void DsLeaveSchool(SimDescription d, DsSwap w)
        {
            DsCount(kDsReJob);
            w.In = false;
            try { d.AssignSchool(); }
            catch (Exception x) { ShortcutLog("desimsave: school threw " + x.GetType().Name + " sim=" + DsName(d)); }
        }

        // the Sim could not be rebuilt: repair what stops it (switch repairlostsim). Nothing is removed; recreatelostsim (DsRecreate) may change outfits, job and school
        static bool DsRepair(SimDescription d, Vector3 at, bool haveAt)
        {
            if (!ShortcutOn("repairlostsim")) return false;
            if (sRpNoRepair && d.SimDescriptionId == sRpTestId) { string rl = "repairtest: repair failed on purpose sim=" + DsName(d); ShortcutLog(rl); DiagLine(rl); return false; }
            ClearNpcCore.ThrewFn threw = ClearNpcCore.Rethrowing(delegate(string step, Exception x) { ShortcutLog("desimsave: " + step + " threw " + x.GetType().Name + " sim=" + DsName(d)); });
            if (ClearNpcCore.NeedsCopy(delegate(ulong i) { return CnScope(d); }, d.SimDescriptionId, delegate { return CnPast(d); })
                && !(sHhbGame && (sCn.CoveredStill(d.SimDescriptionId, CloudedIc.Carry) || CnSureNow() && sCn.CopyThere(sCnName, CloudedIc.Carry))))
            {
                DsNoCopy(d);
                return false;
            }
            string what = "";
            // a leftover link to a destroyed body: EA's Instantiate hands that one back instead of building
            if (DsDoomed(d)) DsWait();
            if (!ClearNpcCore.NoBody(delegate { return DsHasSim(d); }, threw)) return false;
            Sim before = d.CreatedSim;
            bool stale = DsDoomed(d), cut = false;
            bool ok = ClearNpcCore.Repair(delegate
            {
                sNoYield++;
                try
                {
                    if (!haveAt)
                    {   // no spawn spot: by the lot corners of its home, else of the active home; never on a clouded lot
                        Lot lot = DsHome(d);
                        if (lot == null || CbOut(lot)) lot = DsActive() == null ? null : DsActive().LotHome;
                        if (lot == null || CbOut(lot)) return false;
                        at = Service.GetPositionNearLotCorners(lot);
                        haveAt = true;
                        what += " spot";
                    }
                    if (CbOut(LotManager.GetLotAtPoint(at))) { what += " (lot is out)"; return false; }   // a try's own spot too
                    if (stale)
                    {   // its cleanup runs now, while the link is still its own (it unlinks whatever the description points at)
                        what += " link";
                        cut = true;
                        // through the proxy: it always drops the old Sim, so the engine's own later Dispose does nothing to the new link
                        try { if (before.Proxy != null) before.Proxy.Dispose(); else before.Dispose(); }
                        catch (Exception x) { ShortcutLog("desimsave: old body cleanup threw " + x.GetType().Name + " sim=" + DsName(d)); }
                        d.CreatedSim = null;
                    }
                    if (DsBuild(d, "repair", at, delegate { return d.Instantiate(at, sDsDeselected == null); })) return true;
                    // EA destroys the new Sim when the visible outfit is invalid: build in another valid one. The description is not changed
                    foreach (ResourceKey key in DsOtherOutfits(d))
                    {
                        ResourceKey k = key;
                        if (!DsBuild(d, "repair outfit", at, delegate { return d.Instantiate(at, k, sDsDeselected == null); })) continue;
                        what += " outfit";
                        return true;
                    }
                    return false;
                }
                finally { sNoYield--; }
            }, delegate
            {
                Sim s = d.CreatedSim;
                try { if (s != null && s != before) s.Destroy(); }   // a half-built one
                finally { d.CreatedSim = cut ? null : before; }   // never back to a disposed body, also when the destroy threw: the next save builds again
            }, threw);
            if (!ok && DsRecreate(d, at, haveAt)) { ok = true; what += " recreated"; }
            if (ok) try { d.CreatedSim.SetObjectToReset(); } catch (Exception x) { ShortcutLog("desimsave: reset threw " + x.GetType().Name + " sim=" + DsName(d)); }   // nothing running; the far record and claims end in the caller's success path
            string l = "desimsave: " + (ok ? "repaired" : "repair failed for") + " sim=" + DsName(d) + " reset=" + (what.Length > 0 ? what : "none");
            ShortcutLog(l); DiagLine(l);
            return ok;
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

        // a save step that threw: with no Sim removed or armed by us there is nothing to lose, so the save goes on; else SbRunOnce refuses
        static bool DsStepGoesOn(string step, Exception x)
        {
            if (x is Sims3.SimIFace.ResetException) return false;   // destroyed task: the caller rethrows, nothing is written
            if (!UD.SaveStepGoesOn(sDs.Count, sFt4Desc.Count, sUhTakes.Count, sDv.Ids.Count)) return false;
            ShortcutLog("desimsave: " + step + " threw " + x.GetType().Name + ", no claims: saving");
            return true;
        }

        // our own check threw. True = this save is refused; after one warning it is written
        static bool DsCheckThrew(string what, Exception x, bool household)
        {
            bool refuse = sLsFault.Threw(sCn.Broken != null, household);
            string l = "desimsave: " + what + " threw " + x.GetType().Name + (refuse ? "" : ", warned before: save goes on")
                + ": " + x.Message + " at " + (x.StackTrace ?? "?").Replace("\r", "").Replace("\n", " |");
            ShortcutLog(l); DiagLine(l);
            return refuse;
        }

        // the throw skipped these: without them the file can point at a dead body. What stays skipped only makes bodies (a missed Sim)
        static void DsThrowCleanup()
        {
            try { DhTick(true); } catch (Exception x) { ShortcutLog("desimrefs: save pass threw " + x.GetType().Name); }
            if (sUdStash.Loose > 0) try { sUdStash.Settle(sUdStashOps, true); } catch (Exception x) { ShortcutLog("desimsave: stash threw " + x.GetType().Name); }
            try { HeldSaveScan(); HeldSaveEnd(); } catch (Exception x) { ShortcutLog("heldrefs: cleanup threw " + x.GetType().Name); }
        }

        // returns the names still without a Sim (null = all made)
        static string DsBeforeSave(bool travel, string kind)
        {
            sDsResume.Clear();
            sDsBuilds.Late = false;
            sCnCopy = sCnAsk = sCnOver = false;
            sHhbNames = ""; sHhbCopy = sCnSureAsked = false;
            sRpNames = ""; sRpWait.Clear();
            sCnGo = false; sCnGoRes = 0; sCnWarn = null;
            sHhbGame = !travel && kind == CloudedSaveGuardCore.kGame && !sCarryRedo;
            sCn.Begin();
            sLsRefused = null; sLsWarn = null; sLsGo = false;   // LostSim.cs: no old list text on the returns before LsRecord
            sLsFault.Begin();
            if (sCn.Broken != null && !(travel || sSgMove || kind == CloudedSaveGuardCore.kHold)) return "?";   // a clear stopped halfway: EA ignores a refusal of the other kinds
            long t0 = CbNowUs();
            sDvFading.Clear();
            int placeholders = 0;
            // FS-16 placeholders (no clouding take): EA's own Rematerialize. EA's travel paths reach this with no other flush
            try { if (sFt4.Count > 0) { Ft4DropHomeLost(); placeholders = sFt4.Flush(sFt4Ops, true, sUhNoPh); } } catch (Exception) { sFt4.Errors++; sDsBuilds.Late = true; }   // G3 first: no body for an evicted household
            if (placeholders > 0) sDsBuilds.Late = true;   // the flush can leave a failed build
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
            string names = "";
            List<ulong> hhLost = new List<ulong>();
            try { DsHouseholdSave(false, ref names); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { }   // F-D: a switched-to member that still fades ends with them
            // sFt4Desc: a far take made just before this save (ScnSaveFlush) must not use up try 1 of a travel save, which cannot be refused
            // Instantiate returns a CreatedSim that is not disposed yet, so the remake needs the drain. Still doomed after this = refused, never silent
            for (int k = 0; k < 3 && (new List<DsRec>(sDs.Values).Exists(r => DsDoomed(r.D)) || new List<SimDescription>(sFt4Desc.Values).Exists(DsDoomed)); k++)
                try { if (!CanYield()) break; SaveSleep(0); } catch (Sims3.SimIFace.ResetException) { throw; } catch (Exception) { break; }
            try { DhTick(true); } catch (Exception x) { ShortcutLog("desimrefs: save pass threw " + x.GetType().Name); }   // S1: the bodies just ended let go of their dead references before the write (budget: DH.SaveStep); before SaveMake, and it reads the old Sim object only
            try { UhTick(); }   // a far take whose Sim just went becomes a far record (its car with it)
            catch (Exception x) { if (!DsStepGoesOn("UhTick", x)) throw; }
            bool hhThrew = false;   // then who is lost is not known: refused once for that (DsCheckThrew), then as if nobody of the household was
            try { hhLost = DsHouseholdSave(true, ref names); }   // F-D: after the drain
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception x) { if (DsCheckThrew("switched-to save pass", x, true)) { names = "?"; hhThrew = true; } }
            if (sUdStash.Loose > 0) try { sUdStash.Settle(sUdStashOps, true); } catch (Exception) { }   // no item outside an inventory in the file
            try { HeldSaveScan(); }   // before DvBeforeSave: a giver or father needs its body in the file
            catch (Exception x) { if (!DsStepGoesOn("HeldSaveScan", x)) throw; }
            Dictionary<ulong, SimDescription> desc = new Dictionary<ulong, SimDescription>();
            foreach (KeyValuePair<ulong, SimDescription> e in sFt4Desc) desc[e.Key] = e.Value;
            List<ulong> far = new List<ulong>(desc.Keys), gone = new List<ulong>(sDs.Keys);
            foreach (KeyValuePair<ulong, DsRec> e in sDs) desc[e.Key] = e.Value.D;
            List<ulong> all = new List<ulong>(desc.Keys);
            bool direct = DvOn(travel);
            try { DvBeforeSave(travel, all, desc); }   // kDirectSimSave: an armed NPC needs no Sim in the file
            catch (Exception x) { if (!DsStepGoesOn("DvBeforeSave", x)) throw; }
            // a save that arms nothing makes every Sim, also one a save underneath armed (DvRecheck then drops that alarm)
            if (direct) far.RemoveAll(delegate(ulong id) { return sDv.Ids.Contains(id); });
            if (direct) gone.RemoveAll(delegate(ulong id) { return sDv.Ids.Contains(id); });
            Dictionary<ulong, int> why = new Dictionary<ulong, int>();
            UD.SaveRule rule = delegate (ulong id) { int w, r = DsDecide(desc[id], out w); why[id] = r == UD.kRsYes ? ClearNpcCore.kMakeFailed : w; return r; };
            UD.SaveTry make = delegate (ulong id, int attempt)
            {
                SimDescription d = desc[id];
                DsRec r = new DsRec(); r.D = d; r.Far = sFt4Desc.ContainsKey(id); r.HasAt = sFt4Pos.TryGetValue(id, out r.At);
                Vector3 at; bool haveAt;
                if (!DsMake(d, attempt, out at, out haveAt) && !(CnPageIn(d) && DsMake(d, attempt, out at, out haveAt))   // a try with its lot out is made again with the lot in
                    && !(attempt == 2 && DsRepair(d, at, haveAt))) return false;   // only after the normal tries
                DsHandBack(r);
                return true;
            };
            UD.SaveCount n = UD.SaveMake(far, gone, rule, make);
            // EA ignores a refusal of these: a trip is never blocked. UdReinstate at the home world's load is the last repair
            if (travel || sSgMove || kind == CloudedSaveGuardCore.kHold)
            {
                List<ulong> again = new List<ulong>(hhLost);
                foreach (ulong id in n.Lost) if (!again.Contains(id) && rule(id) == UD.kRsYes) again.Add(id);
                again.RemoveAll(delegate (ulong id) { return !desc.ContainsKey(id); });
                List<ulong> built = UD.SaveRounds(again, delegate
                {
                    try { if (!CanYield()) return false; SaveSleep(0); return true; }
                    catch (Sims3.SimIFace.ResetException) { throw; }
                    catch (Exception) { return false; }
                }, make);
                if (built.Count > 0)
                {
                    n.Lost.RemoveAll(built.Contains); n.Left = n.Lost.Count;
                    if (hhLost.RemoveAll(built.Contains) > 0)
                    {
                        bool hbn = sHhbNames.Length > 0;
                        names = sHhbNames = "";
                        foreach (ulong id in hhLost) { SimDescription d; if (!desc.TryGetValue(id, out d)) continue; DsAddName(ref names, d); if (hbn) DsAddName(ref SaveRun.Cur.sHhbNames, d); }
                    }
                    string more = "desimsave: built in a later round n=" + built.Count + " kind=" + kind;
                    ShortcutLog(more); DiagLine(more);
                }
            }
            bool hh = names.Length > 0 || hhLost.Count > 0;
            sCnNamed = hhLost.Count + n.Lost.FindAll(delegate(ulong id) { return !hhLost.Contains(id); }).Count;   // a save that clears some shows no number
            if (!travel && kind == CloudedSaveGuardCore.kGame && !sCarryRedo && CnOn()) sCnCopy = CnPlan(hh, n.Lost, why, desc);   // a cleared NPC leaves n.Lost
            if (sHhbCopy && sHhbGame && CnSureNow()) sCnCopy = true;   // hhbodiless: the old save is copied now, the next save resets
            DsShortSave(ref names);
            if (sRpWait.Count > 0 && CnSureNow()) sCnCopy = true;   // repairlostsim: the next save repairs
            // repairlostsim, Rodney 2026-12-23: any lost Sim, household too: refused once with a copy of the old save, later saves go on. One copy per lost Sim
            if (!travel && kind == CloudedSaveGuardCore.kGame && ShortcutOn("repairlostsim"))
            {
                List<ulong> lost = new List<ulong>(n.Lost);
                foreach (ulong id in hhLost) if (!lost.Contains(id)) lost.Add(id);
                // a short body still refused is a failed repair too: refused once behind a copy, then written (else refused for ever)
                foreach (ulong id in sDsShortRefused) if (!lost.Contains(id)) lost.Add(id);
                sCn.Keep(lost);
                if (!hhThrew && sCn.Broken == null && lost.Count > 0 && (sCn.AllCovered(lost) || CnSureNow()))
                {
                    if (sCn.AllWarned(lost) && !SaveRun.Cur.sSgNewName) { sCnGo = true; sCnCopy = false; sCnLostNow = lost; }
                    else if (sHhbGame) { sCnWarn = lost; sCnCopy = true; }
                }
            }
            foreach (ulong id in n.Lost) if (!hhLost.Contains(id)) DsAddName(ref names, desc[id]);
            // LostSim.cs. A refusal for the list beats "warned before, go on"; a throw is a list not written
            bool canRefuse = !travel && !sSgMove && kind != CloudedSaveGuardCore.kHold;
            string listRisk = null;
            try { sLsFault.NoteHousehold(LsRecordThrown); }
            catch (Exception x) { ShortcutLog("lostsim: household record threw " + x.GetType().Name); }
            try { listRisk = LsRecord(hhLost, n.Lost, desc, canRefuse); }
            catch (Exception x)
            {
                ShortcutLog("lostsim: record threw " + x.GetType().Name);
                // household, earlier listed or unknown scope; an NPC that cannot be read counts
                List<ulong> risk = new List<ulong>(hhLost);
                risk.AddRange(sLsNames.Keys);
                risk.AddRange(n.Lost.FindAll(delegate (ulong id) { try { return !desc.ContainsKey(id) || LsHousehold(id, desc[id]); } catch (Exception) { return true; } }));
                if (canRefuse && risk.Count > 0)
                {   // no native: once here too, never for ever
                    bool noNative = sLsTest == 2 || !CbLive();
                    if (noNative && LostSimCore.GoesOn(sLsWarned, risk)) sLsGo = true;
                    else
                    {
                        if (noNative) sLsWarn = risk;
                        listRisk = sLsRefused = LostSimCore.Names(risk, delegate (ulong id)
                        {   // everyone marked warned is named
                            SimDescription d; string s;
                            return desc.TryGetValue(id, out d) ? DsName(d) : sLsNames.TryGetValue(id, out s) ? s : id.ToString();
                        });
                    }
                }
            }
            if (listRisk != null) { sCnGo = false; sCnWarn = null; if (names.Length == 0) names = listRisk; }
            if (sLsWarn != null) sCnCopy = false;   // no native: the copy path would refuse without ever counting as told
            if (sLsGo && !hhThrew && sDsShortRefused.Count == 0) { names = ""; sCnCopy = sCnGo = false; sCnWarn = null; }   // warned before: written
            // Rodney 2026-12-22: an unreadable NPC never blocks saves. Clearing it needs the native's safety copy, so without it the save is written.
            // With the ASI absent this cannot fire: the played store is never ready, so LsHousehold is true for every Sim
            if (listRisk == null && sDsShortRefused.Count == 0 && LostSimCore.NpcGoesOn(sLsTest == 2 || !CbLive(), canRefuse, hh || hhThrew, n.Lost, delegate (ulong id) { return LsHousehold(id, desc[id]); }))
            {
                names = ""; sCnCopy = sCnGo = false; sCnWarn = null;
                LsLog("clearnpc: no native, cannot clear, saved with NPCs without a body n=" + n.Lost.Count);
            }
            if (sLsFault.Fault) { sCnCopy = sCnGo = false; sCnWarn = null; }   // the fault warning first; the other warnings stay unsaid and come next save
            if (names.Length == 0 || travel || sCnGo) HeldSaveEnd();   // a refused save writes nothing: nothing to clean
            if (far.Count + gone.Count > 0) Ft4Counters();
            bool noActive = false;
            try { noActive = Household.ActiveHousehold == null; } catch (Exception) { }
            if (noActive) { sDsNoActive += n.Made; PatchCounters()[kDsNoActive] = sDsNoActive; }
            string l = "desimsave: held " + n.Held + " made " + n.Made + " refused " + n.Refused + " simless-by-us " + n.Left + " kind=" + kind + " placeholders-left=" + placeholders
                + " not-ours scope=" + n.Skip[UD.kRsScope] + " away=" + n.Skip[UD.kRsAway] + " dead=" + n.Skip[UD.kRsDead] + " odd=" + n.Skip[UD.kRsOdd] + " ms=" + ((CbNowUs() - t0) / 1000.0).ToString("F1") + (noActive ? " no-active-household=1" : "")
                + (hhLost.Count + n.Skip[UD.kRsUnsure] > 0 ? " household-lost=" + hhLost.Count + " unsure=" + n.Skip[UD.kRsUnsure] : "");   // appended: older regexes still match
            ShortcutLog(l); DiagLine(l);
            if (direct)
            {
                l = "directsave: held " + sDv.Held + " direct " + sDv.Ids.Count + " fallback " + n.Held + " refused " + n.Left + " ms " + ((CbNowUs() - t0) / 1000.0).ToString("F1");
                ShortcutLog(l); DiagLine(l);
                l = "directsave: why";
                for (int w = 1; w < DirectSaveCore.kWhy; w++) l += " " + DirectSaveCore.kWhyName[w] + "=" + sDv.Why[w];
                ShortcutLog(l); DiagLine(l);
            }
            return names.Length == 0 ? null : names;
        }

        static bool sCnGo { get { return SaveRun.Cur.sCnGo; } set { SaveRun.Cur.sCnGo = value; } }   // this save is written although an NPC is lost (warned before)
        static int sCnGoRes { get { return SaveRun.Cur.sCnGoRes; } set { SaveRun.Cur.sCnGoRes = value; } }   // GoRun's answer; 0 = it did not run
        static List<ulong> sCnWarn { get { return SaveRun.Cur.sCnWarn; } set { SaveRun.Cur.sCnWarn = value; } }   // refused once now: warned after the player was told
        static List<ulong> sCnLostNow { get { return SaveRun.Cur.sCnLostNow; } set { SaveRun.Cur.sCnLostNow = value; } }   // who the go-on save is written without

        // EA ignores the result of this save (trip, town move, hold), so nothing is refused: notices only
        static void DsRefuse(string names)
        {
            string l = "desimsave: TRAVEL save written with no Sim for " + names;
            ShortcutLog(l); DiagLine(l);
            string w = sLsFault.WrittenNotice();
            if (w != null) SgNotice(w);
            if (CloudedSaveGuardCore.TargetGone && sSgMove && names != null) SgNotice(CloudedSaveGuardCore.GoneSims(names));
            else if (sHhbNames.Length > 0) SgNotice(UD.HbWarnText(sHhbNames));
        }

        // right after a notice that names the lost Sims: they count as told, so the next save goes on without them (behind a copy)
        static void DsTold()
        {
            if (sLsFault.Fault) { sLsFault.Told(); return; }
            if (sLsWarn != null) foreach (ulong id in sLsWarn) sLsWarned[id] = true;
            if (sCnWarn != null && sCnAsk) sCn.Warn(sCnWarn);
        }

        // once a frame (UdTick), after a game save: the NPCs made for it go far again if unseen; the home stays out
        static void DsResumeTick()
        {
            bool running = GameStates.IsLiveState && Sims3.Gameplay.Gameflow.CurrentGameSpeed != Sims3.SimIFace.Gameflow.GameSpeed.Pause;
            if (running) DsWatchTick(!sSaveBarrier && !SaveInProgress());   // before the queue below compares the links
            if (running && !sSaveBarrier && !SaveInProgress()) try { DsPetTick(); } catch (Exception x) { ShortcutLog("desimsave: pet tick threw " + x.GetType().Name); }
            else if (sDsWatch.Count > 0) return;   // paused: no relink, so the queue waits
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

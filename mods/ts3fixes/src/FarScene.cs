using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // farscene (F2 of the far-Sim liveness design, 2026-12-18, the scene proof of concept; default on, needs farview and the live
    // far driver). Rules: FarSceneCore.cs (selftest tools/selftest/farview). [not compiled] NOT RUN.
    // Once a real second (the farview sample), when the view is settled and close, not held (DrHeld: save, travel, build/buy, CAS;
    // the far frame itself does not run while paused) and an open community lot in view has fewer than 2 NPC Sims on screen:
    //   1. pick one far Sim by farsimfloor's rule (LivenessCore.Order): a T4 record the far model places at this venue, then T4
    //      records nearest first, then residents of a home that is out (farsimaway's list). Human young adult or adult, not
    //      occult (Ft4AgeOk), no role or service, idle in the far model (LgIdle), not woken by the floor or the crowd. Parked T3
    //      Sims are not cast [shortcut]: FS-7 owns their hide and unhide.
    //   2. build it at a hidden footpath spot near the lot (EcSpot, UfPosUnseen) with EcMake, as festival crowds are built, and
    //      SetOpacity(0, 0) (EA's low-detail hide, as FarSimPark) in the same step; the docs/325 budget shared with the floor
    //      (one build per 3 sim frames) and FS-11's go-live unit, as LaBring.
    //   3. move it, invisible, to a routable spot 2-6 m from an object of the lot (EA's FindGoodLocation), never on the active
    //      household's home lot, never within 3 m of a household-scope Sim; go-live rule 2 (FarSceneCore.Rule2) decides whether
    //      that spot may be in view.
    //   4. nothing is pushed: EA's own idle loop runs the Sim's autonomy [inferred: a new live NPC with an empty queue runs
    //      autonomy on its first idle pass]; go-live rule 3 holds.
    //   5. every far frame for at most 10 real s: the fade test (ScnLooksRight, facts 1 and 2: outfit loaded, the interaction on
    //      its target by PR #3 Read 1's signals, not a walk, its target on this lot); true = SetOpacityTransition(0, 1, 1), a
    //      one-second fade. Until then SetOpacity(0, 0) is asked again each frame and EA's low-detail hide flag is cleared, so
    //      EA's own restore (next high-detail tick, route start) does not show it early (PR #3 Read 2). Script has no opacity
    //      getter: the phase is our own flag. At opacity 0 the map tag still shows (Read 2): a hidden Sim is given up when the
    //      map view opens. Balloons, shadow, picking, footsteps, carried props and the transition's time unit: [awaiting test].
    //   6. no fade in 10 s: back to far with FS-16's take steps (Ft4Demote, FarTake: car, moodlets, items, cancel, destroy) as a
    //      record without placeholder at its build spot; never shown. After the fade it is an ordinary live NPC.
    //      The give-up uses F4's hold (Rodney 2026-12-18, PR #3 question 6): while a household-scope Sim is within 80 m or a viewer
    //      is inside FS-16's wake distance (UhHoldStays false: a take there is rebuilt on the next near wake), the hidden Sim stays
    //      hidden and the fade test keeps running; at most 30 real s (FarSceneCore.Hold), then the take runs as before. The map
    //      view, household scope and the save flush are never held.
    // Limits: 4 scene Sims, one scene per 5 real s. Scene Sims are live NPCs within the floor radius, so farsimfloor counts them
    // toward its 8 and wakes fewer (LgFloor's own count; no change there).
    // Save (DisposeSaveHook, ScnSaveFlush): mid-fade = fully visible; still invisible = taken far before EA writes. Switch off:
    // the same flush; a new world: the list is dropped (its Sims went with the world). Nothing of ours is in a save.
    // Household, selected, unknown scope: never cast, hidden, moved or taken (IsPlayerDesc at the pick, IsPlayerSim at the build,
    // the move, each frame and the take). A Sim that turns household scope while hidden is shown at once and left to EA (Player,
    // must be 0). HouseholdToo is not read.
    // Lines "farscene: cast|shown|far|..." (capped) and "farscene: sum" with each farview tick. Counter slots 119131-119152
    // (kScnSlots, docs/registry.md `fixes-119131`, PR #3 question 1): FarSceneCore.K slot i.
    public static partial class Fixes
    {
        // Phase: our opacity flag (no getter). Ia, IaUs: the current interaction seen settled (no transition, not routing) since IaUs.
        // Key: the outfit key we re-set for a held outfit (fact 2), invalid = none.
        // HoldUs: since when the give-up is held (F4's hold), -1 = not held.
        sealed class ScnRec { public Sim S; public SimDescription D; public Lot L; public Vector3 Spot; public long Us; public int Phase; public InteractionInstance Ia; public long IaUs; public ResourceKey Key = ResourceKey.kInvalidResourceKey; public long HoldUs = -1; }
        static readonly FarSceneCore sScn = new FarSceneCore();
        static readonly List<ScnRec> sScnL = new List<ScnRec>();
        static readonly EcEvent sScnAt = new EcEvent();   // EcSpot's probe state for the lot asked last
        static int sScnProbe, sScnLines;
        const int kScnSlots = 119131, kScnLogCap = 400;

        static bool ScnOn() { return ShortcutOn("farscene") && VwOn() && FsoLive(); }
        static bool ScnHidden(Sim s) { foreach (ScnRec r in sScnL) if (r.S == s && r.Phase == FarSceneCore.PHidden) return true; return false; }

        // every far frame, from VwFrame (sampled: farview took its once-a-second sample in this frame)
        static void ScnFrame(bool sampled)
        {
            if (!ScnOn()) { if (sScnL.Count > 0) ScnSaveFlush(); return; }
            long us = CbNowUs();
            try
            {
                for (int i = sScnL.Count - 1; i >= 0; i--)
                {
                    ScnRec r = sScnL[i];
                    // one record's throw drops only that record, shown (ScnShow never throws); the others are still stepped
                    // mutant: ["one scene record starves the others", "sScnL.Remove(r); ScnShow(r.S); }", "throw; }"]
                    try { ScnStep(r, i, us); }
                    catch (ResetException) { throw; }
                    catch (Exception) { sScn.K[FarSceneCore.Errors]++; sScnL.Remove(r); ScnShow(r.S); }
                }
                if (sampled) { FsaWatch(); ScnTry(us); }   // FsaWatch (FarSceneAct.cs): the end of a non-autonomous row push, read only
            }
            catch (ResetException) { throw; }
            catch (Exception) { sScn.K[FarSceneCore.Errors]++; }
            // mutant: ["the repair counters written over farwalk's slots", "KMirror(sScn.K, kScnSlots, FarSceneCore.kSlots);", "KMirror(sScn.K, kScnSlots, FarSceneCore.kK);"]
            if (kScnSlots >= 0) KMirror(sScn.K, kScnSlots, FarSceneCore.kSlots);   // the take's repair counters are in the line only (no slot)
            if (sampled && sVw.K[FarViewCore.Samples] % kVwTickS == 0) ScnLog(sScn.Line("sum", sScnL.Count));
        }

        static void ScnStep(ScnRec r, int i, long us)
        {
            Sim s = r.S;
            if (s == null || s.HasBeenDestroyed || r.D.CreatedSim != s) { sScnL.RemoveAt(i); sScn.K[FarSceneCore.Lost]++; return; }
            if (r.Phase == FarSceneCore.PFading) { if (us - r.Us >= FarSceneCore.kFadeDoneUs) { sScnL.RemoveAt(i); FlsLease(s, r.D, r.L, false); } return; }   // FlsLease: farscenelease (F4, FarLease.cs) takes it over
            if (IsPlayerSim(s)) { sScnL.RemoveAt(i); s.SetOpacity(1f, 0f); sScn.K[FarSceneCore.Player]++; ScnLog("player", r); return; }
            if (CameraController.IsMapViewModeEnabled()) { sScnL.RemoveAt(i); sScn.K[FarSceneCore.MapView]++; ScnGiveUp(r, "map-view"); return; }   // its map tag ignores opacity (PR #3 Read 2)
            // an unload take or a desim walk has it now (as YrdWatch hands off): F2 neither hides, fades nor takes it
            bool walking = false;
            foreach (UdWalk w in sUdWalks) if (w.S == s) walking = true;
            if (walking || UhTaken(s)) { sScnL.RemoveAt(i); ScnShow(s); sScn.K[FarSceneCore.Lost]++; ScnLog("handed", r); return; }
            s.SetOpacity(0f, 0f);
            ScnLowLod(s);
            int st = FarSceneCore.Step(us - r.Us, ScnLooksRight(r, us));
            if (st == FarSceneCore.Wait) return;
            if (st == FarSceneCore.GiveUp)
            {
                if (ScnHeld(r, us)) return;
                sScnL.RemoveAt(i); ScnGiveUp(r, r.HoldUs >= 0 ? "no-activity-held" : "no-activity"); return;
            }
            ScnLowLod(s);
            s.SetOpacityTransition(0f, 1f, 1f);
            r.Phase = FarSceneCore.PFading;   // kept for the fade: a save mid-fade sets it fully visible
            sScn.K[FarSceneCore.Shown]++;
            ScnLog("shown ms=" + (us - r.Us) / 1000 + " ia=" + (s.CurrentInteraction != null ? s.CurrentInteraction.GetType().Name : "-"), r);
            r.Us = us;
        }

        // design F2 step 6, facts 1 and 2 (FarSceneCore.LooksRight, OnTarget, OutfitLoaded). Walk: Terrain.GoHere or a target that is
        // the terrain or the Sim itself [guess].
        static bool ScnLooksRight(ScnRec r, long us)
        {
            Sim s = r.S;
            bool row; if (FsaLooksRight(s, out row)) return row;   // a farsceneact row Sim fades on its row's own test (FarSceneAct.cs)
            InteractionInstance ii = s.CurrentInteraction;
            InteractionQueue q = s.InteractionQueue;
            bool trans = q != null && q.TransitionInteraction != null, routing = s.IsRouting;
            if (ii == null || trans || routing) r.Ia = null;
            else if (r.Ia != ii) { r.Ia = ii; r.IaUs = us; }
            long settled = r.Ia != null && r.Ia == ii ? us - r.IaUs : 0;
            bool on = ii != null && FarSceneCore.OnTarget(true, trans, routing, ScnApproachDone(ii), ii.StandardEntryCalled, ii.StandardExitCalled, settled);
            GameObject t = ii != null ? ii.Target as GameObject : null;
            return FarSceneCore.LooksRight(ScnOutfitOk(s), on, ii is Terrain.GoHere || t is Terrain || t == s, t != null && t.LotCurrent == r.L);
        }

        // PR #3 Read 1 rounds 2 and 3: a social's approach route is done. The flag is the A side's protected field (B waits on its
        // linked A); found by name once and cached; not found or unreadable = not yet (fail safe).
        static System.Reflection.FieldInfo sScnApproach;
        static bool sScnApproachMissing;
        static bool ScnApproachDone(InteractionInstance ii)
        {
            Sims3.Gameplay.Socializing.SocialInteraction a = ii as Sims3.Gameplay.Socializing.SocialInteraction;
            if (a is Sims3.Gameplay.Socializing.SocialInteractionB) a = ii.LinkedInteractionInstance as Sims3.Gameplay.Socializing.SocialInteraction;
            if (a == null || sScnApproachMissing) return false;
            try
            {
                if (sScnApproach == null)
                    for (Type t = a.GetType(); t != null && sScnApproach == null; t = t.BaseType)
                        sScnApproach = t.GetField("mbApproachRoute", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly);
                if (sScnApproach == null || sScnApproach.FieldType != typeof(bool)) { sScnApproach = null; sScnApproachMissing = true; return false; }
                return (bool)sScnApproach.GetValue(a);
            }
            catch (ResetException) { throw; }
            catch (Exception) { return false; }
        }

        // fact 2 (PR #3 Read 1 §2, Read 1+2 rounds 2 and 3): no spin swap open (Sim.IsOutfitPending), no instant set held by
        // unseenoutfitdefer, and a held set we re-ran has landed. A held set is re-run at once, only for a Sim we hold (round 3: on
        // a Sim with no held entry the read-back answers the old key): OdPrebuild sets the held key, the one the read-back answers,
        // plus EA's body-shape step. Then the native read-back keeps the old key until the swap lands (round 3 §2).
        static bool ScnOutfitOk(Sim s)
        {
            ScnRec r = null;
            foreach (ScnRec x in sScnL) if (x.S == s) { r = x; break; }
            ulong id = s.ObjectId.Value;
            if (r != null && sOdPending.Count != 0 && sOdPending.ContainsKey(id))
            {
                r.Key = CASUtils.GetOutfitInGameObject(s.ObjectId);   // our hook answers the held key
                if (OdPrebuild(id)) sScn.K[FarSceneCore.OutfitSet]++;
            }
            bool held = sOdPending.Count != 0 && sOdPending.ContainsKey(id);
            bool landed = r == null || r.Key == ResourceKey.kInvalidResourceKey || CASUtils.GetOutfitInGameObject(s.ObjectId) == r.Key;
            if (landed && r != null) r.Key = ResourceKey.kInvalidResourceKey;
            return FarSceneCore.OutfitLoaded(s.IsOutfitPending(), held, landed);
        }

        // PR #3 Read 2: EA's low-detail hide sets this flag with opacity 0 and later restores opacity 1 when the flag is set (next
        // high-detail tick, route start). A scene Sim's opacity is ours: the flag is cleared while it is hidden and before its fade.
        static void ScnLowLod(Sim s)
        {
            if (!s.WasHiddenForLowAutonomy) return;
            s.WasHiddenForLowAutonomy = false;
            sScn.K[FarSceneCore.LowLod]++;
        }

        static void ScnTry(long us)
        {
            // no cast in a save yield: the save flush already ran, a hidden Sim would be written
            if (sSaveBarrier || !sScn.MayCast(us, sScnL.Count) || !FlsRoom()) return;   // FlsRoom (FarLease.cs): leased scene Sims count with F4, cap 8 with F5; both off: true below 4
            Household act = Household.ActiveHousehold;
            Lot home = act != null ? act.LotHome : null, lot = null;
            float h = SimClock.HoursPassedOfDay;
            bool held = DrHeld();
            for (int i = 0; i < sVwLots.Count && lot == null; i++)
            {   // one lot's throw passes only that lot
                try { if (FarSceneCore.Trigger(sVw.Settled, sVw.Close, held, VwOpenAt(sVwLots[i], h), sVwLots[i] == home, sVwLotOn[i])) lot = sVwLots[i]; }
                catch (ResetException) { throw; }
                catch (Exception) { sScn.K[FarSceneCore.Errors]++; }
            }
            if (lot == null) return;
            sScn.K[FarSceneCore.Triggers]++;
            if (!sLg.BudgetOk(sLgFrame)) { sScn.K[FarSceneCore.Budget]++; return; }
            SimDescription d = ScnPick(lot);
            if (d == null) { sScn.K[FarSceneCore.NoCand]++; return; }
            if (sScnAt.L != lot) { sScnAt.L = lot; sScnAt.Probe = 0; }
            Vector3 spot;
            if (!EcSpot(sScnAt, out spot) || !UfPosUnseen(spot, kUfSimRadiusM)) { sScn.K[FarSceneCore.NoSpot]++; return; }
            if (FrOn() && !sFr.TakeGoLive()) { sScn.K[FarSceneCore.Budget]++; return; }   // FS-11's go-live unit, last: none spent on a refusal
            sLg.Spent(sLgFrame);
            sScn.Cast(us);   // the 5 s gap counts from a build, made or not
            Sim s = EcMake(d, true, spot);
            if (s == null || s.HasBeenDestroyed || d.CreatedSim != s) { sScn.K[FarSceneCore.Errors]++; return; }
            if (IsPlayerSim(s)) { sScn.K[FarSceneCore.Player]++; return; }   // must be 0: scope was asked at the pick; never hidden
            // mutant: ["a throw at the cast leaves it hidden", "finally { if (!kept) ScnShow(s); }", "finally { }"]
            bool kept = false;   // until the Sim is listed or given up, a throw shows it
            ScnRec r;
            try
            {
                s.SetOpacity(0f, 0f);   // the same step as the build
                sScn.K[FarSceneCore.Built]++;
                r = new ScnRec(); r.S = s; r.D = d; r.L = lot; r.Spot = spot; r.Us = us;
                if (!FsaPlace(r, act) && !ScnMove(s, lot, act)) { sScn.K[FarSceneCore.NoPlace]++; ScnGiveUp(r, "no-place"); kept = true; return; }   // farsceneact first (FarSceneAct.cs)
                sScnL.Add(r);
                kept = true;
            }
            finally { if (!kept) ScnShow(s); }
            ScnLog("cast", r);
            FsgLead(r, us);   // farscenegroup (F5, FarGroup.cs): the lead's friends and household follow on later frames
        }

        // farsimfloor's pick rule (LgFloor), for this lot; null = nobody now
        static SimDescription ScnPick(Lot lot)
        {
            SimDescription back = FlsBack(lot);   // farscenelease (F4, FarLease.cs): pick rule 2, a Sim taken far from this lot comes back first
            if (back != null) return back;
            List<LivenessCore.Cand> c = new List<LivenessCore.Cand>();
            YrdVisitors(lot, c);   // farsceneyard (FarSceneYard.cs, F12 bullet 2): visitors the unload took from this lot first; nothing while it is off
            foreach (ulong id in sFt4.Ids())
            {
                int dist;
                if (sLg.IsPending(id) || sEc.Has(id) || !LgIdle(id) || LgT4(id, out dist) == null) continue;
                FM.Rec r = sFs.Find(id);
                c.Add(new LivenessCore.Cand(id, r != null && r.State == FM.FarVenue && r.Place == lot.LotId ? LivenessCore.CVenue : LivenessCore.CT4, dist));
            }
            List<EventCrowdCore.Cand> away = LaCands(lot.GetCenterPosition(), true);
            if (away != null) foreach (EventCrowdCore.Cand a in away) if (!sLg.IsPending(a.Id) && !sEc.Has(a.Id)) c.Add(new LivenessCore.Cand(a.Id, LivenessCore.CAway, a.DistCm));
            foreach (LivenessCore.Cand x in LivenessCore.Order(c))
            {
                SimDescription d = SimDescription.Find(x.Id);
                if (d != null && d.CreatedSim == null && !IsPlayerDesc(d) && Ft4AgeOk(d) && !FsgOdd(d) && !FsgRole(d)) return d;
            }
            return null;
        }

        // design F2 step 4: EA's placement beside an object of the lot; false = no spot (the caller gives up)
        static bool ScnMove(Sim s, Lot lot, Household act)
        {
            GameObject[] all = lot.GetObjects<GameObject>();
            if (all == null || all.Length == 0 || IsPlayerSim(s)) return false;
            for (int n = 0; n < FarSceneCore.kPlaceTries; n++)
            {
                int k = sScnProbe++ & 0x7FFFFFFF;
                GameObject o = all[k % all.Length];
                if (o == null || o.HasBeenDestroyed || o is Sim) continue;
                double a = k % 8 * Math.PI / 4;
                World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(new Vector3(o.Position.x + (float)Math.Cos(a) * 3f, o.Position.y, o.Position.z + (float)Math.Sin(a) * 3f));
                fgl.BooleanConstraints = FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.PreferEmptyTiles;
                Vector3 pos, fwd;
                if (!GlobalFunctions.FindGoodLocation(s, fgl, out pos, out fwd)) continue;
                if (!FarSceneCore.SpotOk(LotManager.GetLotAtPoint(pos) == lot, act != null && lot == act.LotHome, ScnCm(pos, o.Position), ScnHhCm(pos))) continue;
                bool inView = VwInView(pos, kUfSimRadiusM);
                if (!FarSceneCore.Rule2(inView, true)) continue;
                if (inView) sScn.K[FarSceneCore.InViewHidden]++;
                try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
                s.SetPosition(pos);
                s.SetForward(fwd);
                sScn.K[FarSceneCore.Moved]++;
                return true;
            }
            return false;
        }

        // never leaves a Sim of ours invisible: full opacity, never throws, a destroyed Sim is skipped
        static void ScnShow(Sim s) { try { if (s != null && !s.HasBeenDestroyed) s.SetOpacity(1f, 0f); } catch (Exception) { } }

        static int ScnCm(Vector3 a, Vector3 b) { double dx = a.x - b.x, dz = a.z - b.z; return (int)(Math.Sqrt(dx * dx + dz * dz) * 100); }

        // the nearest household-scope Sim (IsPlayerSim: household, selected, unknown scope), cm; int.MaxValue = none
        static int ScnHhCm(Vector3 p)
        {
            int best = int.MaxValue;
            foreach (Sim a in LotManager.Actors) if (a != null && !a.HasBeenDestroyed && IsPlayerSim(a)) best = Math.Min(best, ScnCm(p, a.Position));
            return best;
        }

        // F4's hold value of a Sim, shared with farscenelease (FarLease.cs): 0 while a viewer is inside FS-16's wake distance
        // (UhHoldStays false), else the nearest household-scope Sim in cm (int.MaxValue = none). Held: below FarSceneCore.kHhNearCm.
        static int ScnHoldCm(Sim s) { return UhHoldStays(s) ? ScnHhCm(s.Position) : 0; }

        // the give-up waits while F4's hold holds, at most FarSceneCore.kHoldMaxUs from the first held frame (a clock that went back
        // starts it again); false = give up now (not near, or the maximum reached)
        static bool ScnHeld(ScnRec r, long us)
        {
            if (r.HoldUs >= 0 && us < r.HoldUs) r.HoldUs = us;
            int h = FarSceneCore.Hold(ScnHoldCm(r.S), r.HoldUs < 0 ? 0 : us - r.HoldUs);
            if (h != FarSceneCore.HoldWait) return false;
            if (r.HoldUs < 0) { r.HoldUs = us; sScn.K[FarSceneCore.Held]++; ScnLog("held", r); }
            return true;
        }

        // mutant: ["a throw in the give-up leaves it hidden", "finally { if (!done) ScnShow(r.S); }", "finally { }"]
        // design F2 step 7: back to far, never shown; a refused take leaves EA's Sim, shown now (early when on screen, must be 0)
        static void ScnGiveUp(ScnRec r, string why)
        {
            sScn.K[FarSceneCore.GaveUp]++;
            bool done = false;   // taken (a taken Sim keeps its fade) or shown below; a throw shows it
            try
            {
                if (ScnTake(r)) { done = true; sScn.K[FarSceneCore.Taken]++; ScnLog("far why=" + why, r); return; }
                sScn.K[FarSceneCore.TakeNo]++;
                if (r.S != null && !r.S.HasBeenDestroyed)
                {
                    if (!IsPlayerSim(r.S) && World.IsObjectOnScreen(r.S.ObjectId)) sScn.K[FarSceneCore.ShownEarly]++;
                    r.S.SetOpacity(1f, 0f);
                }
                done = true;
                ScnLog("kept why=" + why, r);
            }
            finally { if (!done) ScnShow(r.S); }
        }

        // the third fold's take rules (FarTake.FxTakeForUnload) a scene take also asks: not held or fading by an unload take, no
        // exclusion, no running situation naming it
        // mutant: ["a Sim an unload take holds", "if (UhTaken(s)) return false;", ""]
        // mutant: ["a Sim a desim walk holds", "if (w.S == s) return false;", ";"]
        // mutant: ["the exclusions not asked", "LgTakeExcl(s, d) == FM.XNone && ", ""]
        // mutant: ["a situation's Sim taken", "&& !DhKeeps(s);", ";"]
        static bool ScnMayTake(Sim s, SimDescription d)
        {
            if (UhTaken(s)) return false;
            foreach (UdWalk w in sUdWalks) if (w.S == s) return false;
            return LgTakeExcl(s, d) == FM.XNone && !DhKeeps(s);
        }

        // FS-16's take steps (Ft4Demote, FarTake.FxTakeForUnload) inline: the reservation leaves the Sim, moodlets and items are
        // kept, the queue is cancelled, the Sim destroyed; the description stays as a far record without placeholder at its
        // build spot (a footpath, unseen when built), rebuilt by FS-16 like any clouding take. False = refused (scope) or error
        // with the Sim kept. The steps run in FarSceneCore.Take (PR #3 7949041439 item 1, 2026-12-22): the record is written right
        // after the destroy, and a throw anywhere is repaired there: a Sim still here gets the car, the moodlet record and its
        // items back (ScnUndo); a Sim gone ends held, else claimed for the save (DsClaim), never neither (takeLost, must be 0).
        // mutant: ["a gone Sim counts as refused", "return k != FarSceneCore.TkUndone;", "return k == FarSceneCore.TkTaken;"]
        // mutant: ["the take before the scope checks", "|| IsPlayerSim(s) || IsPlayerDesc(d)) return false;", ") return false;"]
        // mutant: ["no claim when the record fails", "delegate { ScnClaim(d, r.Spot); }", "delegate { }"]
        // mutant: ["a reset swallowed", "return e is ResetException;", "return false;"]
        static bool ScnTake(ScnRec r)
        {
            Sim s = r.S;
            SimDescription d = r.D;
            // no save hook = nothing makes the Sim again for a save (DsBeforeSave): refused, the caller shows it
            // mutant: ["a take without the save hook", "if (!sCbSaveHooked) return false;", ""]
            if (!sCbSaveHooked) return false;
            if (s == null || d == null || s.HasBeenDestroyed || d.CreatedSim != s || IsPlayerSim(s) || IsPlayerDesc(d)) return false;
            if (!Ft4AgeOk(d)) return FsgTakeAway(s, d);   // farscenegroup (F5, FarGroup.cs): FS-16 holds young adults and adults only; F2's own picks are those
            ulong id = d.SimDescriptionId;
            if (sFt4.Has(id)) return false;
            // mutant: ["farsimt4 off takes", "if (!Ft4On() || ", "if ("]
            // mutant: ["the take rules not asked", "!ScnMayTake(s, d) || ", ""]
            // mutant: ["a career the take refuses", " || !FbpCareerOk(d, true)) return false;", ") return false;"]
            if (!Ft4On() || !ScnMayTake(s, d) || !FbpCareerOk(d, true)) return false;
            int k = sScn.Take(
                delegate
                {
                    Sims3.Gameplay.Objects.Vehicles.Vehicle car = s.GetReservedVehicle();
                    if (car != null) { sFt4Car[id] = car; s.SetReservedVehicle(null); }
                    List<FbRec> buffs = FbTake(s);
                    if (buffs != null) sFbHeld[id] = buffs;
                    try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
                    DhScrub(s);
                    UdKeepState(s);
                    if (sFpCore != null && Fp.Parked(id)) { Fp.Drop(id, FpOpsFor(s)); sFpSims.Remove(id); }   // no T3 park left (as FarTake.cs)
                    FchAtTake(d); FbpAtTake(d);   // FarChildBeeper.cs (docs/1041 B1, B6); FchAtTake is child only
                },
                delegate { s.Destroy(); },
                delegate { sFt4Desc[id] = d; sFt4Pos[id] = r.Spot; sUhNoPh[id] = true; sFt4.Held(id, SimClock.CurrentTicks); },
                delegate { sFsSims.Remove(id); FsOffHhLot(id); sFs.Gone(id); Ft4Counters(); },
                delegate { return s.HasBeenDestroyed || d.CreatedSim != s || DsDoomed(d); },
                delegate { ScnUndo(s, d, id); },
                delegate { ScnClaim(d, r.Spot); },
                delegate(Exception e) { return e is ResetException; });
            if (k != FarSceneCore.TkTaken) ScnLog("take repaired " + (k == FarSceneCore.TkUndone ? "undone" : k == FarSceneCore.TkHeldLate ? "held-late" : k == FarSceneCore.TkClaimed ? "claimed" : "LOST"), r);
            return k != FarSceneCore.TkUndone;
        }

        // DsClaim for a Sim we destroyed and could not record. Lost, at its spot: with no home the save would else skip it as odd
        // (DsDecide, OddAtSave) and write the description with no Sim.
        // mutant: ["a claim with no home written without a Sim", "c.Lost = true; ", ""]
        // mutant: ["a claim with no spot", "c.HasAt = true; ", ""]
        static void ScnClaim(SimDescription d, Vector3 at)
        {
            DsClaim(d, null);
            DsRec c = sDs[d.SimDescriptionId];
            c.Lost = true; c.HasAt = true; c.At = at;
        }

        // the take threw and the Sim is still here: what its first step took goes back. A record of ours ends with FS-16's own Forget
        // (car and moodlets back to this Sim); else the car goes back as Forget gives it, the moodlet record goes (FbTake only read
        // the moodlets, they are still on the Sim), the items come back from the family inventory. Not given back: the bed and
        // the references DhScrub cleared (neither is remembered), the cancelled queue. Each step on its own.
        static void ScnUndo(Sim s, SimDescription d, ulong id)
        {
            try { if (sFt4.Has(id)) sFt4.Drop(id, sFt4Ops); } catch (Exception) { sScn.K[FarSceneCore.Errors]++; }
            try
            {
                Sims3.Gameplay.Objects.Vehicles.Vehicle car;
                if (sFt4Car.TryGetValue(id, out car))
                {
                    sFt4Car.Remove(id);
                    if (FarSimT4Core.CarBack(car != null, car != null && !car.HasBeenDestroyed, s.GetReservedVehicle() != null)) s.SetReservedVehicle(car);
                }
            }
            catch (Exception) { sScn.K[FarSceneCore.Errors]++; }
            sFbHeld.Remove(id);
            sFchTaken.Remove(id); sFbpTaken.Remove(id);   // the closed beeper page is not given back
            try { sUdRestored += sUdStash.Back(id, s.Inventory, sUdStashOps, null); } catch (Exception) { sScn.K[FarSceneCore.Errors]++; }   // no placing: a same-type copy here is the Sim's own
            try { sFt4Desc.Remove(id); sFt4Pos.Remove(id); sUhNoPh.Remove(id); } catch (Exception) { }
        }

        // a travel save (or one that cannot be refused) has no second chance for a failed body build: show, never destroy
        static void ScnTravelShow() { foreach (ScnRec r in sScnL) { ScnShow(r.S); r.Phase = FarSceneCore.PFading; } }

        // DisposeSaveHook before EA writes, switch off: mid-fade = fully visible, still invisible = taken far; the list empties
        // mutant: ["a throw in the save flush leaves it hidden", "Errors]++; ScnShow(r.S); }", "Errors]++; }"]
        // mutant: ["a reset lost in the save flush", "if (reset != null) throw reset;", ""]
        static void ScnSaveFlush()
        {
            ResetException reset = null;   // thrown after every record is done (no try inside a catch on old Mono)
            // farsceneyard (FarSceneYard.cs): its hidden Sims left to a clouding take are not in sScnL
            // mutant: ["a yard reset skips the scene records", "try { YrdFlushHanded(\"save\"); } catch (ResetException e) { reset = e; }", "YrdFlushHanded(\"save\");"]
            try { YrdFlushHanded("save"); } catch (ResetException e) { reset = e; }
            if (sScnL.Count != 0)
            {
                foreach (ScnRec r in sScnL.ToArray())
                    try
                    {
                        if (r.S == null || r.S.HasBeenDestroyed || r.D.CreatedSim != r.S) continue;
                        if (FarSceneCore.AtSave(r.Phase) == FarSceneCore.AtSaveShow) { r.S.SetOpacity(1f, 0f); sScn.K[FarSceneCore.SaveShown]++; continue; }
                        if (ScnTake(r)) { sScn.K[FarSceneCore.SaveTaken]++; continue; }
                        r.S.SetOpacity(1f, 0f);   // refused: never an invisible Sim in the file
                        sScn.K[FarSceneCore.TakeNo]++;
                    }
                    catch (ResetException e) { reset = e; ScnShow(r.S); }
                    catch (Exception) { sScn.K[FarSceneCore.Errors]++; ScnShow(r.S); }
                // a Sim the flush takes out of the scene is not a failure of its activity row (FsaSweep counts those)
                // mutant: ["a save counts as a row failure", "sFsaL.RemoveAll(delegate(FsaRec a) { return a.S == r.S; });", ""]
                foreach (ScnRec r in sScnL) sFsaL.RemoveAll(delegate(FsaRec a) { return a.S == r.S; });
                sScnL.Clear();
                ScnLog(sScn.Line("flush", 0));
            }
            if (reset != null) throw reset;
        }

        // harness (reflect_call Ts3Fixes.Fixes.FarSceneCheck "<what>", tour farsim-live-view-scene-1218): "expect broken" = farscene
        // off, nothing cast; "arm" = base counts; "expect fixed" = since "arm" a scene was shown and the hard fails stayed 0
        // (sceneShownEarly, household scope, farsimLateOnScreen of FS-11 [5303]). A WRONG answer throws, so the repro step fails.
        static long[] sScnArm;
        static int sScnArmLate;
        public static string FarSceneCheck(string what)
        {
            string r;
            long[] k = sScn.K;
            int late = PatchCounters()[kFsr + 3];
            if (what == "expect broken") r = !ScnOn() && sScnL.Count == 0 && k[FarSceneCore.Built] == 0 ? "as expected: farscene off, nothing cast" : "WRONG: farscene on=" + ScnOn() + " built=" + k[FarSceneCore.Built];
            else if (what == "arm") { sScnArm = (long[])k.Clone(); sScnArmLate = late; r = "armed: " + FarViewStatus(); }
            else if (what != "expect fixed" || sScnArm == null) r = "WRONG: unknown check or not armed";
            else
            {
                long shown = k[FarSceneCore.Shown] - sScnArm[FarSceneCore.Shown], early = k[FarSceneCore.ShownEarly] - sScnArm[FarSceneCore.ShownEarly];
                long player = k[FarSceneCore.Player] - sScnArm[FarSceneCore.Player];
                bool ok = shown > 0 && early == 0 && player == 0 && late == sScnArmLate && sScnL.Count <= (FsgOn() ? FarLeaseCore.kCapGroup : FarSceneCore.kMaxLive);   // 8 with farscenegroup (F5)
                r = (ok ? "as expected: " : "WRONG: ") + "shown " + shown + " sceneShownEarly " + early + " player " + player + " farsimLateOnScreen +" + (late - sScnArmLate) + " live " + sScnL.Count;
            }
            DiagLine("farscene check: " + r + " (" + what + ")");
            if (r.StartsWith("WRONG")) throw new InvalidOperationException("farscene check: " + r);
            return r;
        }

        static void ScnLog(string what, ScnRec r)
        {
            ScnLog("farscene: " + what + " sim=0x" + r.D.SimDescriptionId.ToString("X16") + " lot=0x" + (r.L != null ? r.L.LotId : 0UL).ToString("X16"));
        }
        static void ScnLog(string l) { if (sScnLines++ < kScnLogCap) DiagLine(l); }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;
using FM = Ts3Fixes.FarSimModel;
using T4 = Ts3Fixes.FarSimT4Core;
using UD = Ts3Fixes.UnloadDesimCore;
using FRC = Ts3Fixes.FarReproCore;

namespace Ts3Fixes
{
    // Harness only (docs/handoff/far-newrepros-1212.md): the arms and checks of the far-Sim repros that had none (far-review M6,
    // far-test-review 1.9, return table F9 / F10). Nothing here runs unless a repro step calls FarReproCheck; no switch, no hook
    // of its own. One line in DsNote (FnrRaceNote) pauses the game at a stub removal while the F9 arm is set, else it returns at once.
    // Every arm picks NPCs only (IsPlayerSim / IsPlayerDesc refuse household, selected and unknown scope) and each "expect fixed"
    // line also says that no household Sim was touched. Verdict rules without game types: FarReproCore.cs (tools/selftest/farrepro).
    public static partial class Fixes
    {
        public static ulong FarReproHousehold;   // the household "switch-mark" chose: ts3agent switch_household "@fixes:FarReproHousehold"

        static Sim sFnrSim, sFnrSim2;
        static ulong sFnrId, sFnrId2, sFnrLot, sFnrRace, sFnrAwayLot;   // sFnrAwayLot: the first away-arm pick, later arms reuse it
        static LongTermRelationshipTypes sFnrLtr;
        static float sFnrLiking, sFnrLeft0, sFnrMin0;
        static bool sFnrHadRel, sFnrPaused;
        static BuffNames sFnrPlain, sFnrEnd;
        static int sFnrBase, sFnrBase2;
        sealed class FnrMember { public ulong Id; public string Name, Job; public int Rels, Inv, Skills, Traits; }
        const float kFnrBuffMin = 2880f;   // two sim days: the forced park runs at ultra speed for 90 real seconds
        static readonly List<FnrMember> sFnrSnap = new List<FnrMember>();

        // the Sim "farnpc-teen" placed is still a body of ours to tie, on the lot it was put on (FRC.PlacedState); off the lot by
        // itself: put back, the step asks again until its limit
        static string FnrPlacedNpc()
        {
            Sim s = sUhPlaced;
            Lot lot = sRcNpcPrepared == 0 ? null : LotManager.GetLot(sRcNpcPrepared);
            if (s == null || lot == null) return "WRONG: no Sim placed (hollow; run farnpc-teen first)";
            bool body = !s.HasBeenDestroyed, taken = UhTaken(s) || sFt4.Has(sUhPlacedId) || sDs.ContainsKey(sUhPlacedId);
            int st = FRC.PlacedState(body, taken, body && s.LotCurrent == lot);
            string who = sUhPlacedName + " lot=0x" + sRcNpcPrepared.ToString("X16");
            if (st == 2) return "WRONG: the placed Sim " + who + " was removed: body " + body + ", taken by our code " + taken;
            try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
            if (st == 1) { s.SetPosition(lot.EntryPoint()); return "armed: putting back " + who; }
            return "armed: npc on " + who + " age=" + s.SimDescription.Age;
        }

        public static string FarReproCheck(string what)
        {
            string r;
            try { r = FnrCheck(what ?? ""); }
            catch (Exception e) { r = "error " + e.GetType().Name + ": " + e.Message; }
            r = r + " (" + what + ")";
            DiagLine("far repro check: " + r);
            if (!r.StartsWith("as expected") && !r.StartsWith("armed")) throw new InvalidOperationException("far repro check: " + r);
            return r;
        }

        // DsNote: the F9 arm stops the clock at the removal, so the switch lands inside the one sim minute of the fade
        static void FnrRaceNote(SimDescription d)
        {
            if (sFnrRace == 0 || sFnrPaused || d == null || d.Household == null || d.Household.HouseholdId != sFnrRace) return;
            sFnrPaused = true;
            Sims3.Gameplay.Gameflow.SetGameSpeed(Sims3.SimIFace.Gameflow.GameSpeed.Pause, Sims3.Gameplay.Gameflow.SetGameSpeedContext.GameStates);
        }

        static int FnrBodies(ulong id)
        {
            int n = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.SimDescriptionId == id) n++;
            return n;
        }

        // household Sims our tables hold: must be 0 in every repro
        static int FnrHouseholdHeld()
        {
            int n = 0;
            Household h = Household.ActiveHousehold;
            if (h == null) return 0;
            foreach (SimDescription d in h.SimDescriptions)
            {
                if (d == null) continue;
                ulong id = d.SimDescriptionId;
                if (sFt4.Has(id) || sDs.ContainsKey(id) || Fp.Parked(id) || sFbHeld.ContainsKey(id) || sEc.Has(id)) n++;
            }
            return n;
        }

        // farsimaway: Sims removed with a home that is out, and how many of them the placeholder pickers could take (the cause: 0)
        static int sFnrAway, sFnrAwayT4;
        static string FnrAwayCount()
        {
            int takes = 0, claims = 0, t4 = 0, dist;
            foreach (KeyValuePair<ulong, SimDescription> e in sFt4Desc)
                if (e.Value != null && e.Value.CreatedSim == null && sUhNoPh.ContainsKey(e.Key) && !IsPlayerDesc(e.Value) && CbOut(DsHome(e.Value))) { takes++; if (LgT4(e.Key, out dist) != null) t4++; }
            foreach (KeyValuePair<ulong, DsRec> e in sDs)
                if (e.Value.D != null && e.Value.D.CreatedSim == null && !sFt4Desc.ContainsKey(e.Key) && !IsPlayerDesc(e.Value.D) && CbOut(DsHome(e.Value.D))) { claims++; if (LgT4(e.Key, out dist) != null) t4++; }
            sFnrAway = takes + claims; sFnrAwayT4 = t4;
            return "away takes=" + takes + " claims=" + claims + " placeholder-pickable=" + t4;
        }
        static ulong FnrHex(string line, string key)
        {
            int i = line != null ? line.IndexOf(key) : -1;
            ulong v;
            return i >= 0 && line.Length >= i + key.Length + 16 && ulong.TryParse(line.Substring(i + key.Length, 16), System.Globalization.NumberStyles.HexNumber, null, out v) ? v : 0;
        }

        static bool FnrFarState(ulong id) { FM.Rec r = sFs == null ? null : sFs.Find(id); return r != null && FarSimShadowCore.Far(r.State); }

        // an NPC the far model would take now, lowest id first; never household, selected or unknown scope
        static Sim FnrPick(ulong not)
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.SimDescriptionId != not
                    && FarSimCorrectCore.Candidate(true, s.SimDescription.IsHuman, s.InWorld, IsPlayerSim(s), s.SimInRabbitHolePosture, Fp.Parked(s.SimDescription.SimDescriptionId))
                    && !IsPlayerDesc(s.SimDescription) && Ft4AgeOk(s.SimDescription) && Ft4CareerOk(s.SimDescription)
                    && FsExcl(s) == FM.XNone && FsDistCm(s.Position) > sFs.C.FarRadiusCm) l.Add(s);
            l.Sort(FsCmpSim);
            foreach (Sim s in l) if (s.LotCurrent != null && s.LotCurrent == s.LotHome) return s;   // T4 demotes a Sim on its home lot
            return l.Count > 0 ? l[0] : null;
        }

        static void FnrRelSet(SimDescription d, LongTermRelationshipTypes t)
        {
            Sim a = Sim.ActiveActor;
            Relationship r = Relationship.Get(d, a.SimDescription, false);
            sFnrHadRel = r != null && r.LTR != null;
            sFnrLtr = sFnrHadRel ? r.LTR.CurrentLTR : LongTermRelationshipTypes.Stranger;
            sFnrLiking = sFnrHadRel ? r.LTR.Liking : 0f;
            r = Relationship.Get(d, a.SimDescription, true);
            r.LTR.ForceChangeState(t);
        }
        // shortcut: a relationship that did not exist before stays as a stranger row; remove the row if a census ever counts it
        static void FnrRelBack(SimDescription d)
        {
            Relationship r = Relationship.Get(d, Sim.ActiveActor.SimDescription, false);
            if (r == null || r.LTR == null) return;
            r.LTR.ForceChangeState(sFnrHadRel && sFnrLtr != LongTermRelationshipTypes.Undefined ? sFnrLtr : LongTermRelationshipTypes.Stranger);
            r.LTR.SetLiking(sFnrLiking);
        }

        static string FnrRebuildState()
        {
            int[] k = PatchCounters();
            return "farrebuild: state unseen=" + (FrbOn() ? 1 : 0) + " wake=" + (ShortcutOn("clouddesimwake") ? 1 : 0) + " tied=" + (ShortcutOn("clouddesimtied") ? 1 : 0)
                + " spot=" + k[kFrb] + " waits=" + k[kFrb + 1] + " least=" + k[kFrb + 2] + " claims-woken=" + k[kFrb + 3] + " claim-failed=" + k[kFrb + 4]
                + " tied-lots=" + k[kFrb + 5] + " elders=" + k[kFrb + 6] + " old=" + k[kFrb + 7] + " claims=" + sDs.Count + " household-held=" + FnrHouseholdHeld() + " watched=" + sDsWatch.Count + " short=" + sDsShort.Count + " late-throws=" + sDsLateThrows + " petwait=" + sDsPetWait.Count;
        }

        static BuffInstance FnrBuff(Sim s, BuffNames n)
        {
            if (s == null || s.BuffManager == null) return null;
            foreach (BuffInstance b in s.BuffManager.Buffs) if (b != null && b.Guid == n) return b;
            return null;
        }

        // a timed EA moodlet of the wanted class (FarBuffCore.kCarry or kEnd) as the game's own FbOver reads it. End effect: only
        // from a short list of harmless classes (most end effects start a next moodlet; some kill).
        static bool FnrFindBuff(int want, out BuffNames name)
        {
            string[] safeEnd = { "BuffEmbarrassed", "BuffStuffed", "BuffHorrified", "BuffGarlicBreath", "BuffCoffeeBreath" };
            List<ulong> keys = new List<ulong>(BuffManager.BuffDictionary.Keys);
            keys.Sort();
            foreach (ulong key in keys)
            {
                BuffInstance b = BuffManager.BuffDictionary[key];
                if (b == null || b.mBuff == null) continue;
                Type t = b.mBuff.GetType();
                if (want == FarBuffCore.kEnd && Array.IndexOf(safeEnd, t.Name) < 0) continue;
                if (want == FarBuffCore.kCarry && t != typeof(Buff)) continue;   // no class of its own: no code at all
                int o = FbOver(t, true) | FbOver(b.GetType(), false);
                if (b.mBuff.AttemptAutoSolve && b.mBuff.SolveCommodity != CommodityKind.None) o |= 2;
                if (FarBuffCore.One(kFnrBuffMin, (o & 4) == 0, (o & 1) != 0, (o & 2) != 0) != want) continue;
                name = b.Guid;
                return true;
            }
            name = BuffNames.Undefined;
            return false;
        }

        static string FnrJob(SimDescription d) { Occupation o = d.Occupation; return o == null ? "none" : o.Guid + ":" + o.CareerLevel; }
        static int FnrRels(SimDescription d) { int n = 0; foreach (Relationship r in Relationship.Get(d)) if (r != null) n++; return n; }

        static string FnrCheck(string what)
        {
            int[] k = PatchCounters();
            string[] w = what.Split(' ');
            string mode = w[0];
            long now = SimClock.CurrentTicks;
            string hh = ", household held " + FnrHouseholdHeld();

            // ---- farrebuildunseen (9300-9302)
            if (mode == "rebuild")
            {
                string st = FnrRebuildState();
                if (what.EndsWith("expect broken")) return (FRC.RebuildOff(FrbOn(), k[kFrb], k[kFrb + 1], k[kFrb + 2]) ? "as expected: " : "WRONG: ") + st;
                if (what.EndsWith("expect fixed")) return (FRC.RebuildOk(FrbOn(), k[kFrb], k[kFrb + 2], FnrHouseholdHeld()) ? "as expected: " : "WRONG: ") + st;
                return "armed: " + st;
            }
            if (mode == "rebuild-wake-arm")
            {
                foreach (ulong id in sFt4.Ids())
                {
                    SimDescription d;
                    if (!sFt4Desc.TryGetValue(id, out d) || d == null || d.CreatedSim != null || IsPlayerDesc(d)) continue;
                    Ft4Wake(d, T4.KAlarm);   // the wake-first entry a due alarm uses: it never waits
                    return "armed: woke " + d.FullName + ", has a Sim " + (d.CreatedSim != null) + "; " + FnrRebuildState();
                }
                return "WRONG: no held far Sim to wake (hollow)";
            }
            if (mode == "rebuild-wait") return (FRC.RebuildWaitOk(FrbOn(), k[kFrb], k[kFrb + 1], k[kFrb + 2], FnrHouseholdHeld()) ? "as expected: " : "WRONG: ") + FnrRebuildState();

            // ---- clouddesimwake (9303, 9304): an NPC the unload stub removed gets its body before EA's code reads it
            if (mode == "claim-arm")
            {
                if (!ClwAny()) return "WRONG: clouddesimwake off or no open claim (hollow); " + FnrRebuildState();
                SimDescription pick = null;
                foreach (DsRec r in sDs.Values)
                {
                    if (r.D == null || IsPlayerDesc(r.D) || r.D.CreatedSim != null || DrFar(r) || !DrReturnable(r.D)) continue;
                    if (pick == null || (r.D.Occupation is Career && !(pick.Occupation is Career))) pick = r.D;
                }
                if (pick == null) return "WRONG: no claim of the stub that may return (hollow); " + FnrRebuildState();
                sFnrId = pick.SimDescriptionId; sFnrBase = k[kFrb + 3]; sFnrBase2 = k[kFrb + 4];
                bool ea = pick.Occupation is Career;
                if (ea) ((Career)pick.Occupation).PromoteIfShould();   // EA's own call: the FS-8 level hook wakes first
                else Ft4Wake(pick, T4.KAlarm);                         // no job: the wake-first entry itself (labelled in the repro)
                return "armed: claim wake of " + pick.FullName + " by " + (ea ? "EA career level" : "direct wake") + ", has a Sim " + (pick.CreatedSim != null);
            }
            if (mode == "claim")
            {
                SimDescription d = SimDescription.Find(sFnrId);
                if (d == null) return "WRONG: nothing armed (hollow)";
                return (FRC.ClaimOk(d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed, FnrBodies(sFnrId), k[kFrb + 3] - sFnrBase, k[kFrb + 4] - sFnrBase2, sDs.ContainsKey(sFnrId), IsPlayerDesc(d), FnrHouseholdHeld()) ? "as expected: " : "WRONG: ")
                    + d.FullName + " has a Sim " + (d.CreatedSim != null) + ", bodies " + FnrBodies(sFnrId) + ", claims woken +" + (k[kFrb + 3] - sFnrBase) + ", failed +" + (k[kFrb + 4] - sFnrBase2) + ", still a claim " + sDs.ContainsKey(sFnrId) + hh;
            }

            // ---- clouddesimtied (9305): a romance of a household Sim keeps its body; the lot under it stays loaded
            if (mode == "tied-npc") return FnrPlacedNpc();
            if (mode == "tied-arm")
            {
                if (sUhPlaced != null)
                {
                    string on = FnrPlacedNpc();
                    if (!on.StartsWith("armed: npc on")) return "WRONG: " + on;
                }
                ulong lotId = RcPickNpc();
                Lot lot = lotId == 0 ? null : LotManager.GetLot(lotId);
                if (lot == null || Sim.ActiveActor == null) return "WRONG: no NPC home to re-cloud, or no active Sim (hollow)";
                Sim x = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.LotCurrent == lot && !UdPlayer(s) && !IsPlayerSim(s) && s.SimDescription != null && s.SimDescription.TeenOrAbove) { x = s; if (s == sUhPlaced || sUhPlaced == null) break; }
                if (x == null) return "WRONG: no NPC on lot 0x" + lotId.ToString("X16") + " (hollow; run farnpc first)";
                sFnrSim = x; sFnrId = x.SimDescription.SimDescriptionId; sFnrLot = lotId; sFnrBase = k[kFrb + 5];
                FnrRelSet(x.SimDescription, LongTermRelationshipTypes.RomanticInterest);
                int why = UdTieWhy(x);
                return (why == UD.kTieRomance ? "armed: " : "WRONG: ") + "tied " + x.FullName + " lot=0x" + lotId.ToString("X16") + " why=" + UD.TieName(why) + " (romance with " + Sim.ActiveActor.FullName + ")";
            }
            if (mode == "tied-clear-arm")
            {
                if (sFnrSim == null || sFnrSim.HasBeenDestroyed) return "WRONG: the tied Sim is gone";
                FnrRelBack(sFnrSim.SimDescription);
                sUhWokeFrom.Remove(sFnrId);   // rerun13: the control counts only a home wake after this point
                // gap2 rerun6: the NPC walked off the lot in rerun5 (control saw lot out, Sim not taken); stop its plans and put it back on the lot
                sFnrSim.InteractionQueue.CancelAllInteractions();
                Lot tl = LotManager.GetLot(sFnrLot);
                if (tl != null) sFnrSim.SetPosition(tl.EntryPoint());
                int why = UdTieWhy(sFnrSim);
                bool on = tl != null && sFnrSim.LotCurrent == tl;
                return (why == 0 && on ? "armed: " : "WRONG: ") + "tie cleared on " + sFnrSim.FullName + " why=" + UD.TieName(why) + " on lot " + on;
            }
            if (mode == "tied-where")
            {   // sim_where for the runtime-picked tied NPC (sim_where needs a name): still on its lot right before the control re-cloud
                if (sFnrSim == null || sFnrSim.HasBeenDestroyed) return "WRONG: the tied Sim is gone";
                Lot tl = LotManager.GetLot(sFnrLot);
                var cur = sFnrSim.CurrentInteraction;
                bool on = tl != null && sFnrSim.LotCurrent == tl, routing = sFnrSim.SimRoutingComponent != null && sFnrSim.SimRoutingComponent.IsRouting;
                return (on ? "as expected: where " : "WRONG: ") + sFnrSim.FullName + " on lot " + on + " lot=" + (sFnrSim.LotCurrent != null ? sFnrSim.LotCurrent.Name : "none") + " routing " + routing + " interaction " + (cur != null ? cur.GetInteractionName() : "none");
            }
            if (mode == "tied-recloud-arm")
            {
                if (sFnrLot == 0) return "WRONG: nothing armed (hollow)";
                return "armed: " + RcHarness("recloud:0x" + sFnrLot.ToString("X16"));
            }
            if (mode == "tied" || mode == "tied-control")
            {
                if (sFnrSim == null) return "WRONG: nothing armed (hollow)";
                bool body = !sFnrSim.HasBeenDestroyed && FnrBodies(sFnrId) == 1, loaded = CbIndex(sFnrLot) < 0, taken = sFt4.Has(sFnrId) || sDs.ContainsKey(sFnrId) || sUhTakes.Exists(t => t.S == sFnrSim);
                ulong wf;   // rerun13: taken, then woken at its own home by unloaddesimhomewake once this lot was out (tied-clear-arm drops an older entry)
                bool woke = mode == "tied-control" && sUhWokeFrom.TryGetValue(sFnrId, out wf) && wf == sFnrLot;
                bool ok = mode == "tied" ? FRC.TiedOk(body, loaded, taken, k[kFrb + 5] - sFnrBase, sTieN[UD.kTieRomance], FnrHouseholdHeld()) : FRC.TiedControlOk(loaded, taken, woke, FnrHouseholdHeld());
                return (ok ? "as expected: " : "WRONG: ") + sFnrSim.FullName + " body " + body + ", lot loaded " + loaded + ", taken " + (taken || woke) + ", lots kept +" + (k[kFrb + 5] - sFnrBase) + " (" + UdTieState() + ")"
                    + (mode == "tied-control" ? ", held " + taken + ", woken home from the lot " + woke : "") + hh;
            }

            // ---- NPC party hosts put back (Liveness.cs LgHostsBack): EA's own RemoveInvalidHosts on the far hosts
            if (mode == "party-back")
            {
                List<SimDescription> l = new List<SimDescription>();
                foreach (SimDescription d in sFt4Desc.Values) if (d != null && d.CreatedSim == null && !IsPlayerDesc(d)) l.Add(d);
                int n = l.Count;
                if (n == 0) return "WRONG: no held far Sim to offer as a host (hollow)";
                MethodInfo ri = typeof(NpcParty).GetMethod("RemoveInvalidHosts", BindingFlags.Static | BindingFlags.NonPublic);
                if (ri == null) return "WRONG: no NpcParty.RemoveInvalidHosts";
                ri.Invoke(null, new object[] { l, Party.PartyType.NpcParty });
                int back = 0, player = 0;
                foreach (SimDescription d in l) { if (d.CreatedSim == null) back++; if (IsPlayerDesc(d)) player++; }
                bool on = ShortcutOn("npcpartyhost");
                bool ok = what.EndsWith("expect broken") ? FRC.PartyOff(on, back) : FRC.PartyOk(on, back, player, FnrHouseholdHeld());
                return (ok ? "as expected: " : "WRONG: ") + "far hosts offered " + n + ", kept by EA's list " + l.Count + ", put back " + back + ", player " + player + ", npcpartyhost " + on + hh;
            }

            // ---- farsimaway (return table F2): residents of a home that stays out visit, fill a venue, host a party
            if (mode == "away-arm")
            {   // the camera looks at a community lot EA wants more Sims on, away from the household, as a player would
                Household act = Household.ActiveHousehold;
                Lot hhLot = act != null ? act.LotHome : null, best = null;
                float h = SimClock.HoursPassedOfDay, gap = 0.999f;
                foreach (object o in LotManager.AllLots)
                {
                    Lot l = o as Lot;
                    if (l == null || !l.IsCommunityLot || l.IsWorldLot || l.Household != null || CbOut(l)) continue;
                    MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType());
                    if (t == null || (hhLot != null && EcDistCm(l.GetCenterPosition(), hhLot.GetCenterPosition()) < 2 * LgRadiusCm())) continue;
                    float g = t.DesiredNumSims(l, h, false) - LgOnLot(l);
                    if (l.LotId == sFnrAwayLot && g > 0.999f) { gap = g; best = l; break; }   // same venue as the first arm while EA still wants Sims there
                    if (g > gap) { gap = g; best = l; }
                }
                if (best == null) return "WRONG: no community lot EA wants Sims on now, away from the household (hollow)";
                CameraController.FocusOnLot(best.LotId, 20f, 45f, 0f);
                sFnrLot = sFnrAwayLot = best.LotId;
                return "armed: away venue lot=0x" + best.LotId.ToString("X16") + " venue=" + best.GetMetaAutonomyVenueType() + " want=" + (int)gap + " hour=" + (int)h + " " + FnrAwayCount() + " away-on=" + (LaOn() ? 1 : 0);
            }
            if (mode == "away")
            {
                int brought = (int)(sLg.A[LivenessCore.AVenue] + sLg.A[LivenessCore.AVisit] + sLg.A[LivenessCore.AHost]), paged = (int)sLg.A[LivenessCore.APaged],
                    failed = (int)sLg.A[LivenessCore.AFailed], player = (int)sLg.K[LivenessCore.Player];
                string st = LaStatus() + "; " + FnrAwayCount();
                if (what.EndsWith("expect broken")) return (FRC.AwayOff(LaOn(), brought, sFnrAway, sFnrAwayT4) ? "as expected: " : "WRONG: ") + st + hh;
                // the Sim of the last bring (sLaLast: "... sim=0x<id> for=<venue|visit|host> ... to=0x<lot> home=0x<lot> ...")
                ulong id = FnrHex(sLaLast, " sim=0x"), to = FnrHex(sLaLast, " to=0x"), homeId = FnrHex(sLaLast, " home=0x");
                string want = w.Length > 1 ? w[1] : "";
                bool poll = what.EndsWith(" wait");   // the queue polls the arrival: never WRONG (a WRONG answer throws), the verdict is "expect fixed"
                if (sLaLast == null || !sLaLast.Contains(" for=" + want + " ")) return "WRONG: the last bring is not a " + want + ": " + st;
                SimDescription d = SimDescription.Find(id);
                Sim s = d != null ? d.CreatedSim : null;
                bool body = s != null && !s.HasBeenDestroyed;
                if (d != null && IsPlayerDesc(d)) player++;
                if (want == "host")
                {
                    FieldInfo cur = typeof(NpcParty).GetField("sNpcParty", BindingFlags.Static | BindingFlags.NonPublic);
                    NpcParty p = cur != null ? cur.GetValue(null) as NpcParty : null;
                    return (FRC.AwayHostOk(LaOn(), body, FnrBodies(id), body && p != null && p.Host == s, (int)sLg.A[LivenessCore.AHost], paged, failed, player, FnrHouseholdHeld()) ? "as expected: " : "WRONG: ")
                        + "host body " + (body ? 1 : 0) + ", hosts EA's party " + (body && p != null && p.Host == s ? 1 : 0) + ", home out now " + (CbOut(LotManager.GetLot(homeId)) ? 1 : 0) + "; " + st + hh;
                }
                bool onLot = body && s.LotCurrent != null && s.LotCurrent.LotId == to, homeOut = CbOut(LotManager.GetLot(homeId));
                return (poll ? "armed: " : FRC.AwayOk(LaOn(), body, FnrBodies(id), onLot, homeOut, paged, failed, player, FnrHouseholdHeld()) ? "as expected: " : "WRONG: ")
                    + want + " body " + (body ? 1 : 0) + ", on the lot " + (onLot ? 1 : 0) + ", home out " + (homeOut ? 1 : 0) + "; " + st + hh;
            }

            // ---- festival crowd (eventcrowd): the camera looks at the festival lot, as a player would
            if (mode == "festival-arm")
            {
                foreach (object o in LotManager.AllLots)
                {
                    Lot l = o as Lot;
                    if (l == null || !l.IsCommunityLot || !EcFestival(l.GetMetaAutonomyVenueType())) continue;
                    MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType());
                    CameraController.FocusOnLot(l.LotId, 20f, 45f, 0f);
                    float h = SimClock.HoursPassedOfDay;
                    return "armed: festival lot=0x" + l.LotId.ToString("X16") + " venue=" + l.GetMetaAutonomyVenueType() + " open=" + (t != null && EcOpenAt(t, h, 0f) ? 1 : 0)
                        + " out=" + (CbIndex(l.LotId) >= 0 ? 1 : 0) + " hours=" + (t != null && t.HasHours() ? t.HourOpen + "-" + t.HourClose : "none") + " hour=" + (int)h + " crowd-on=" + (EcOn() ? 1 : 0);
                }
                return "WRONG: no festival lot (hollow: Seasons, and the season must have run a day)";
            }
            if (mode == "festival")
            {
                int brought = 0;
                foreach (EcEvent e in sEcEv.Values) brought += e.Far + e.Removed + e.Parked + e.Townies;
                return (FRC.CrowdOk(EcOn(), sEcEv.Count, brought, (int)sEc.K[EventCrowdCore.Errors], (int)sEc.K[EventCrowdCore.Player], FnrHouseholdHeld()) ? "as expected: " : "WRONG: ")
                    + "brought " + brought + "; " + EcStatus() + hh;
            }

            // ---- household switch to a family that is far, removed or parked (return table F10; F9 = inside the fade)
            if (mode == "switch-mark")
            {
                ulong lotId = RcPickNpc();
                Lot lot = lotId == 0 ? null : LotManager.GetLot(lotId);
                Household h = lot == null ? null : lot.Household;
                if (h == null || h == Household.ActiveHousehold || h.IsSpecialHousehold) return "WRONG: no NPC home with a family to re-cloud (hollow)";
                FarReproHousehold = h.HouseholdId; sFnrLot = lotId; sFnrRace = 0; sFnrPaused = false;
                sFnrSnap.Clear();
                foreach (SimDescription d in h.SimDescriptions)
                {
                    if (d == null || d.IsDead || d.IsEnrolledInBoardingSchool()) continue;
                    FnrMember m = new FnrMember();
                    Sim s = d.CreatedSim;
                    m.Id = d.SimDescriptionId; m.Name = d.FullName; m.Job = FnrJob(d); m.Rels = FnrRels(d);
                    m.Inv = s != null && !s.HasBeenDestroyed && s.Inventory != null ? s.Inventory.FindAll<IGameObject>(false).Count : -1;
                    m.Skills = d.SkillManager != null ? d.SkillManager.List.Count : 0;
                    m.Traits = d.TraitManager != null ? d.TraitManager.List.Count : 0;
                    sFnrSnap.Add(m);
                }
                return "armed: switch target " + h.Name + " lot=0x" + lotId.ToString("X16") + " members " + sFnrSnap.Count;
            }
            if (mode == "switch-race-arm") { if (FarReproHousehold == 0) return "WRONG: nothing marked (hollow)"; sFnrRace = FarReproHousehold; sFnrPaused = false; return "armed: the next stub removal in the marked family pauses the game"; }
            if (mode == "switch-recloud-arm")
            {
                if (sFnrLot == 0) return "WRONG: nothing marked (hollow)";
                return "armed: " + RcHarness("recloud:0x" + sFnrLot.ToString("X16"));
            }
            if (mode == "switch-state" || mode == "switch")
            {
                if (FarReproHousehold == 0) return "WRONG: nothing marked (hollow)";
                Household h = Household.Find(FarReproHousehold);
                if (h == null) return "WRONG: the marked household is gone";
                int far = 0, claim = 0, parked = 0, fading = 0, bodies = 0, atHome = 0, twins = 0, jobDiff = 0, relDiff = 0, invDiff = 0, skillDiff = 0, motives = 0;
                foreach (FnrMember m in sFnrSnap)
                {
                    SimDescription d = SimDescription.Find(m.Id);
                    Sim s = d == null ? null : d.CreatedSim;
                    DsRec r;
                    if (sFt4.Has(m.Id) || FnrFarState(m.Id)) far++;
                    if (sDs.TryGetValue(m.Id, out r)) { claim++; if (r.Old != null && !r.Old.HasBeenDestroyed) fading++; }
                    if (Fp.Parked(m.Id)) parked++;
                    int n = FnrBodies(m.Id);
                    if (n > 1) twins++;
                    if (n >= 1 && s != null && !s.HasBeenDestroyed)
                    {
                        bodies++;
                        if (s.LotCurrent == h.LotHome) atHome++;
                        if (s.Motives != null && s.Autonomy != null) motives++;
                        if (m.Inv >= 0 && s.Inventory != null && s.Inventory.FindAll<IGameObject>(false).Count != m.Inv) invDiff++;
                    }
                    if (d == null || FnrJob(d) != m.Job) jobDiff++;
                    if (d == null || FnrRels(d) < m.Rels) relDiff++;
                    if (d == null || d.SkillManager == null || d.SkillManager.List.Count != m.Skills || d.TraitManager == null || d.TraitManager.List.Count != m.Traits) skillDiff++;
                }
                string line = h.Name + ": members " + sFnrSnap.Count + " bodies " + bodies + " at-home " + atHome + " twins " + twins + " far " + far + " claims " + claim + " fading " + fading
                    + " parked " + parked + " job-diff " + jobDiff + " rel-diff " + relDiff + " inv-diff " + invDiff + " skill-trait-diff " + skillDiff + " motives " + motives
                    + " active " + (Household.ActiveHousehold == h ? 1 : 0) + " home-loaded " + (h.LotHome != null && CbIndex(h.LotHome.LotId) < 0 ? 1 : 0) + " paused-at-removal " + (sFnrPaused ? 1 : 0);
                if (mode == "switch-state") return "armed: " + line + " ready " + (FRC.SwitchReady(Household.ActiveHousehold == h, far, claim, parked) ? 1 : 0);   // never throws: a step polls it
                sFnrRace = 0;
                return (FRC.SwitchOk(Household.ActiveHousehold == h, sFnrSnap.Count, bodies, atHome, twins, far, claim, parked, jobDiff, relDiff, invDiff, skillDiff, motives, h.LotHome != null && CbIndex(h.LotHome.LotId) < 0) ? "as expected: " : "WRONG: ") + line;
            }

            // the rest needs the live far driver
            if (sFs == null || !FsoLive()) return "WRONG: live driver not running (farsim + farsimt3 + farhold on, farsimshadow off, FarSimShadow start)";

            // ---- far-tie-bp: a best friend of the selected Sim never goes far (FsExcl FTie); without the tie the same Sim does
            if (mode == "tie-arm")
            {
                if (Sim.ActiveActor == null) return "WRONG: no active Sim";
                if (sFsViewers.Count == 0) return "WRONG: no boundary pass yet (no viewer points)";
                Sim x = FnrPick(0);
                if (x == null) return "WRONG: no NPC the far model would take now (hollow)";
                sFnrSim = x; sFnrId = x.SimDescription.SimDescriptionId;
                FnrRelSet(x.SimDescription, LongTermRelationshipTypes.BestFriend);
                return "armed: tie on " + x.FullName + " (best friend of " + Sim.ActiveActor.FullName + ", was " + (sFnrHadRel ? sFnrLtr.ToString() : "no relationship") + "), excl " + FM.kExclName[FsExcl(x)];
            }
            if (mode == "tie" || mode == "tie-keep")
            {
                if (sFnrSim == null) return "WRONG: nothing armed (hollow)";
                bool body = !sFnrSim.HasBeenDestroyed && FnrBodies(sFnrId) == 1;
                string no = mode == "tie" && body ? FscForce(sFnrSim, now) : "excluded tie";
                bool gone = Fp.Parked(sFnrId) || sFt4.Has(sFnrId) || FnrFarState(sFnrId);
                return (FRC.TieOk(body, no, gone, FnrHouseholdHeld()) ? "as expected: " : "WRONG: ") + sFnrSim.FullName + " body " + body + ", forced go-far answered \"" + (no ?? "accepted") + "\", far or parked " + gone + hh;
            }
            if (mode == "tie-clear-arm")
            {
                if (sFnrSim == null || sFnrSim.HasBeenDestroyed) return "WRONG: the tied Sim is gone";
                FnrRelBack(sFnrSim.SimDescription);
                string no = FscForce(sFnrSim, now);
                if (no != null) return "WRONG: control refused without the tie: " + no + " (hollow when \"not far\")";
                if (sFnrSim.InteractionQueue != null) sFnrSim.InteractionQueue.CancelAllInteractions();   // as force-arm: the park needs an idle pass
                return "armed: control, forced go-far of " + sFnrSim.FullName + " without the tie";
            }
            if (mode == "tie-control")
            {
                if (sFnrSim == null) return "WRONG: nothing armed (hollow)";
                bool gone = Fp.Parked(sFnrId) || sFt4.Has(sFnrId) || FnrFarState(sFnrId);
                return (gone && FnrHouseholdHeld() == 0 ? "as expected: " : "WRONG: ") + sFnrSim.FullName + " without the tie: parked " + Fp.Parked(sFnrId) + ", held " + sFt4.Has(sFnrId) + ", far record " + FnrFarState(sFnrId) + hh;
            }

            // ---- farsimbuffs (9324-9329): a plain timed moodlet is carried over the far hold, one with an end effect refuses the Sim
            if (mode == "buff-arm")
            {
                if (!ShortcutOn("farsimbuffs")) return "WRONG: farsimbuffs is off";
                if (sFsViewers.Count == 0) return "WRONG: no boundary pass yet (no viewer points)";
                if (!FnrFindBuff(FarBuffCore.kCarry, out sFnrPlain) || !FnrFindBuff(FarBuffCore.kEnd, out sFnrEnd)) return "WRONG: no plain or no end-effect moodlet found (plain " + sFnrPlain + ", end " + sFnrEnd + ", read errors " + k[kFb + 5] + ")";
                Sim a = FnrPick(0), b = a == null ? null : FnrPick(a.SimDescription.SimDescriptionId);
                if (a == null || b == null) return "WRONG: fewer than two NPCs the far model would take now (hollow)";
                sFnrSim = a; sFnrId = a.SimDescription.SimDescriptionId; sFnrSim2 = b; sFnrId2 = b.SimDescription.SimDescriptionId;
                sFnrBase = k[kFb + 3]; sFnrBase2 = k[kFb + 5];
                if (!a.BuffManager.AddElement(sFnrPlain, kFnrBuffMin, Origin.None) || !b.BuffManager.AddElement(sFnrEnd, kFnrBuffMin, Origin.None)) return "WRONG: EA refused the moodlet (" + sFnrPlain + " on " + a.FullName + " or " + sFnrEnd + " on " + b.FullName + ")";
                BuffInstance bi = FnrBuff(a, sFnrPlain);
                sFnrLeft0 = bi != null ? bi.TimeoutCount : 0f; sFnrMin0 = SimClock.ElapsedTime(TimeUnit.Minutes);
                string noA = FscForce(a, now), noB = FscForce(b, now);
                if (noA == null && a.InteractionQueue != null) a.InteractionQueue.CancelAllInteractions();
                return (FRC.BuffArmOk(noA, noB, FbClass(a), FbClass(b)) ? "armed: " : "WRONG: ") + a.FullName + " with " + sFnrPlain + " (class " + FbClass(a) + ", left " + (int)sFnrLeft0 + " min) forced \"" + (noA ?? "accepted")
                    + "\"; " + b.FullName + " with " + sFnrEnd + " (class " + FbClass(b) + ") forced \"" + (noB ?? "accepted") + "\"";
            }
            if (mode == "buff-held")
            {
                List<FbRec> l;
                bool held = sFt4.Has(sFnrId), rec = sFbHeld.TryGetValue(sFnrId, out l) && l != null && l.Exists(r => r.B != null && r.B.Guid == sFnrPlain);
                SimDescription d = SimDescription.Find(sFnrId);
                return (held && rec && d != null && d.CreatedSim == null ? "as expected: " : "WRONG: ") + (d != null ? d.FullName : "?") + " held " + held + ", moodlet kept " + rec + ", has a Sim " + (d != null && d.CreatedSim != null)
                    + (held ? "" : " (hollow when it never parked: parked " + Fp.Parked(sFnrId) + ")") + hh;
            }
            if (mode == "buff-wake-arm")
            {
                SimDescription d = SimDescription.Find(sFnrId);
                if (d == null || !sFt4.Has(sFnrId)) return "WRONG: the moodlet Sim is not held (hollow)";
                Ft4Wake(d, T4.KAlarm);   // the wake-first entry a due alarm uses
                return "armed: woke " + d.FullName + ", has a Sim " + (d.CreatedSim != null);
            }
            if (mode == "buff-back")
            {
                SimDescription d = SimDescription.Find(sFnrId);
                Sim s = d == null ? null : d.CreatedSim;
                BuffInstance bi = FnrBuff(s, sFnrPlain);
                float away = SimClock.ElapsedTime(TimeUnit.Minutes) - sFnrMin0, left = bi != null ? bi.TimeoutCount : -1f;
                bool bBody = sFnrSim2 != null && !sFnrSim2.HasBeenDestroyed && !sFt4.Has(sFnrId2) && !Fp.Parked(sFnrId2), bBuff = FnrBuff(sFnrSim2, sFnrEnd) != null;
                bool ok = FRC.BuffBackOk(s != null && !s.HasBeenDestroyed, FnrBodies(sFnrId), left, sFnrLeft0, away, k[kFb + 3] - sFnrBase, k[kFb + 5] - sFnrBase2, bBody, bBuff, sFbHeld.ContainsKey(sFnrId), FnrHouseholdHeld());
                return (ok ? "as expected: " : "WRONG: ") + (d != null ? d.FullName : "?") + " back " + (s != null) + " with " + sFnrPlain + " left " + (int)left + " min, want " + (int)(sFnrLeft0 - away) + " (was " + (int)sFnrLeft0 + ", away " + (int)away
                    + "), put back +" + (k[kFb + 3] - sFnrBase) + ", errors +" + (k[kFb + 5] - sFnrBase2) + "; end-effect Sim kept its body " + bBody + " and its moodlet " + bBuff + hh;
            }
            // ---- forced unloaddesimhomewake test (docs/handoff/homewake-force-test-1230.md): a far resident held as a placeholder on
            // the home lot, the lot clouded (the placeholder becomes a take without one) and paged in again, camera and household far
            if (mode.StartsWith("homewake-")) return FnrHomeWake(mode, what);

            return "WRONG: unknown mode " + mode;
        }

        static Vector3 sHwAt;
        static int sHwWakes;

        // refusal-release job: who was held before the re-cloud, the takes it made, those the release knows, those it woke
        static readonly Dictionary<ulong, bool> sHwBefore = new Dictionary<ulong, bool>(), sHwRelWoke = new Dictionary<ulong, bool>();
        static readonly List<ulong> sHwTakes = new List<ulong>();
        static int sHwKnown, sHwStuck = -1;   // -1 = the final refusal not seen yet
        static void HwReset() { sHwBefore.Clear(); sHwRelWoke.Clear(); sHwTakes.Clear(); sHwKnown = 0; sHwStuck = -1; }
        static int HwKnownNow() { int n = 0; foreach (ulong id in sHwTakes) if (sUhRelease.Knows(id)) n++; return n; }

        static int HwWakes(ulong id) { int n; return sFt4Wakes.TryGetValue(id, out n) ? n : 0; }   // golive lines of this Sim

        // forced final refusal after the takes: the re-cloud answered "placeholder taken (retry)", the second ask is cancelled in
        // its frozen phase by the guard test (an outside write), so the lot stays in and the release must give the takes back
        static int HwRelCount() { int n = 0; foreach (ulong id in sHwTakes) if (sHwRelWoke.ContainsKey(id)) n++; return n; }
        static string FnrHomeRefuse(string mode)
        {
            bool lotIn = !UD.HomeNotIn(CbIndex(sFnrLot) >= 0, SpiLoading(sFnrLot));
            string st = RcHarness("recloud-poll");
            int ask = FRC.HomeWakeAnswer(st);
            if (mode == "homewake-kept")
            {
                if (sHwTakes.Count > 0) return "armed: kept takes=" + sHwTakes.Count + " known=" + sHwKnown + " woke=" + HwRelCount();
                if (!lotIn || ask != FRC.kHwAskRetry) return "WRONG: HOLLOW: in=" + (lotIn ? 1 : 0) + " " + st;
                foreach (ulong id in new List<ulong>(sUhNoPh.Keys))
                {
                    string why;
                    SimDescription d = SimDescription.Find(id);
                    // only Sims whose home is in: the release never wakes one whose home is out
                    if (sHwBefore.ContainsKey(id) || !sUhWhy.TryGetValue(id, out why) || why != "placeholder-take" || d == null || IsPlayerDesc(d)
                        || d.LotHome == null || UD.HomeNotIn(CbIndex(d.LotHome.LotId) >= 0, SpiLoading(d.LotHome.LotId))) continue;
                    sHwTakes.Add(id);
                    if (sUhRelease.Knows(id)) sHwKnown++;
                }
                if (!sHwTakes.Contains(sFnrId)) { sHwTakes.Clear(); sHwKnown = 0; return "WRONG: HOLLOW: the armed Sim was not taken; " + st; }
                return "armed: kept takes=" + sHwTakes.Count + " known=" + sHwKnown + " woke=" + HwRelCount();
            }
            if (sHwTakes.Count == 0) return "WRONG: HOLLOW: no takes recorded";
            bool refused = ask == FRC.kHwAskRefused;
            if (mode == "homewake-refuse")
            {
                if (!lotIn) return "WRONG: HOLLOW: the lot went out; " + st;
                if (refused)
                {
                    if (sHwStuck < 0) sHwStuck = HwKnownNow();
                    return "armed: refused for good; stuck=" + sHwStuck + " " + st;
                }
                if (ask == FRC.kHwAskRunning) return "armed: waiting";
                if (!FRC.HomeWakeMayAsk(HwKnownNow(), sHwKnown)) return "WRONG: a take was released before the guard ask; " + st;
                return "armed: asked " + RcHarness("recloud-guard:move:F:0x" + sFnrLot.ToString("X16"));
            }
            int bodies = 0, twins = 0, woke = 0;
            foreach (ulong id in sHwTakes)
            {
                SimDescription d = SimDescription.Find(id);
                if (d != null && IsPlayerDesc(d)) return "WRONG: a taken Sim counts as household now";
                int n = FnrBodies(id);
                if (n > 0) bodies++;
                if (n > 1) twins++;
                if (sHwRelWoke.ContainsKey(id)) woke++;
            }
            bool forced = refused || sHwStuck >= 0;   // a later re-cloud job replaces the poll answer
            int v = FRC.HomeWakeRelease(forced && lotIn, ShortcutOn("recloudrefusalrelease"), sHwTakes.Count, sHwKnown, woke, bodies, twins, sHwStuck);
            return (v == FRC.kHwPass ? "as expected: " : v == FRC.kHwHollow ? "WRONG: HOLLOW: " : "WRONG: ") + "takes=" + sHwTakes.Count + " known=" + sHwKnown
                + (sHwStuck > 0 ? " stuck=" + sHwStuck : "") + " releasewoke=" + woke + " bodies=" + bodies + " twins=" + twins + " in=" + (lotIn ? 1 : 0) + " refused=" + (forced ? 1 : 0) + ", household held " + FnrHouseholdHeld();
        }

        static string FnrHomeWake(string mode, string what)
        {
            if (sFsViewers.Count == 0) return "WRONG: HOLLOW: no boundary pass yet (no viewer points)";
            if (mode == "homewake-arm")
            {
                Household act = Household.ActiveHousehold;
                int held = 0, near = 0, refused = 0;
                List<ulong> ids = new List<ulong>(sFt4.Ids());
                ids.Sort();
                foreach (ulong id in ids)
                {
                    SimDescription d;
                    Sim.Placeholder p;
                    if (!sFt4Desc.TryGetValue(id, out d) || d == null || d.CreatedSim != null || sUhNoPh.ContainsKey(id) || IsPlayerDesc(d) || !Ft4AgeOk(d)
                        || !sFt4Ph.TryGetValue(id, out p) || p == null || p.HasBeenDestroyed || d.LotHome == null || p.LotCurrent != d.LotHome || d.Household == null || d.Household.IsSpecialHousehold) continue;
                    held++;
                    int cm = FsDistCm(p.Position);
                    if (!FRC.HomeWakeFar(cm)) { near++; continue; }
                    if (RcHomeRefusal(d.LotHome, act) != null) { refused++; continue; }
                    if (sUhRelease.Knows(id)) continue;   // an older entry would hide a take that never registers
                    sFnrId = id; sFnrLot = d.LotHome.LotId; sHwAt = p.Position;
                    return "armed: homewake " + d.FullName + " lot=0x" + sFnrLot.ToString("X16") + " dist=" + cm / 100 + "m, household held " + FnrHouseholdHeld();
                }
                return "WRONG: HOLLOW: no placeholder to use: eligible " + held + ", under 310 m " + near + ", home refuses a re-cloud " + refused;
            }
            if (sFnrId == 0) return "WRONG: HOLLOW: nothing armed";
            if ((mode == "homewake-recloud" || mode == "homewake-pagein") && (SimDescription.Find(sFnrId) == null || IsPlayerDesc(SimDescription.Find(sFnrId))))
                return "WRONG: HOLLOW: armed Sim gone or household";
            if (mode == "homewake-recloud")
            {
                HwReset();
                foreach (ulong id in sUhNoPh.Keys) sHwBefore[id] = true;
                return "armed: " + RcHarness("recloud:0x" + sFnrLot.ToString("X16"));
            }
            if (mode == "homewake-kept" || mode == "homewake-refuse" || mode == "homewake-release") return FnrHomeRefuse(mode);
            if (mode == "homewake-pagein")
            {
                sUhWokeFrom.Remove(sFnrId);
                sHwWakes = HwWakes(sFnrId);
                return "armed: " + RcHarness("recloud-in:0x" + sFnrLot.ToString("X16"));
            }

            SimDescription t = SimDescription.Find(sFnrId);
            Sim s = t == null ? null : t.CreatedSim;
            bool sw = ShortcutOn("unloaddesimhomewake"), noph = sUhNoPh.ContainsKey(sFnrId), woke = sUhWokeFrom.ContainsKey(sFnrId);
            bool lotIn = !UD.HomeNotIn(CbIndex(sFnrLot) >= 0, SpiLoading(sFnrLot)), heldNow = sFt4.Has(sFnrId) || sDs.ContainsKey(sFnrId) || Fp.Parked(sFnrId);
            int bodies = FnrBodies(sFnrId), wakes = HwWakes(sFnrId) - sHwWakes, dist = FsDistCm(sHwAt);
            if (s != null && s.HasBeenDestroyed) s = null;
            string line = (t != null ? t.FullName : "?") + " switch=" + (sw ? 1 : 0) + " in=" + (lotIn ? 1 : 0) + " noph=" + (noph ? 1 : 0) + " seenout=" + (sUhHomeOut.ContainsKey(sFnrId) ? 1 : 0)
                + " bodies=" + bodies + " woke=" + (woke ? 1 : 0) + " wakes=" + wakes + " held=" + (heldNow ? 1 : 0) + " dist=" + dist / 100 + "m, household held " + FnrHouseholdHeld();
            if (mode == "homewake-state") return "armed: homewake " + line;   // never throws: the queue polls it
            if (mode == "homewake-taken")
            {
                string why;
                sUhWhy.TryGetValue(sFnrId, out why);
                if (!FRC.HomeWakeFar(dist)) return "WRONG: HOLLOW: harness: a viewer came near; " + line;
                return (!lotIn && noph && why == "placeholder-take" && bodies == 0 && (!sw || sUhHomeOut.ContainsKey(sFnrId)) ? "as expected: " : "WRONG: HOLLOW: ") + line + " why=" + (why ?? "none");
            }
            if (t != null && IsPlayerDesc(t)) return "WRONG: the picked Sim counts as household now; " + line;
            int v = mode == "homewake-on" ? FRC.HomeWakeOn(dist, sw, lotIn, bodies, woke, wakes, heldNow)
                : mode == "homewake-stay" ? FRC.HomeWakeStay(dist, sw, lotIn, bodies, woke, wakes, heldNow)
                : mode == "homewake-off" ? FRC.HomeWakeOff(dist, sw, lotIn, bodies, woke, wakes, heldNow) : -1;
            if (v < 0) return "WRONG: unknown mode " + mode;
            if (mode == "homewake-on") sUhWokeFrom.Remove(sFnrId);   // homewake-stay: an entry again = a second home wake
            return (v == FRC.kHwPass ? "as expected: " : v == FRC.kHwHollow ? "WRONG: HOLLOW: " : "WRONG: ") + line;
        }
    }
}

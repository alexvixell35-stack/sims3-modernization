using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // petidlerearm (docs/891, default off). A standing pet briefly takes a tall, thin, Sim-like shape (EA forum reports, unmodded
    // games too). [verified, static] Pets share the Sims' standing idle machine (idle.jazz "Idle"), whose defaults are AnimationName
    // a_idle_neutral_loop_1 and ProductVersion 0; no pack has a pet clip under that name. EA writes the pet values
    // (a_idle_stand_breathe_x, EP5) only in StandingPosture.SetDefaultIdleAnim, and Sim.OnLoad calls it only for a new game. Which
    // event leaves a pet's machine on the defaults in play is open, so the check keys on the state, not on a path.
    // Step in Sim.LoopIdle (LoopIdleHook.cs), before the idle, so the bad clip is not asked for in that loop: a pet whose standing
    // machine holds the default name or a version other than EP5 is logged and counted; with the switch on it also gets EA's own
    // SetDefaultIdleAnim. One pass at each world load does the same for every pet. Not a swap of StandingPosture.Idle: it is
    // virtual and PetStandingPosture overrides it (a swap drops the virtual flag, docs/67 §33), and LoopIdle is swapped already.
    // Household pets included: this restores the values EA itself writes for every pet; no skip, cap, teleport or fake, nothing
    // written to saves. Cost: two parameter reads per pet idle loop. Check: PetIdleCheck.
    public static partial class Fixes
    {
        static int sPiChecked, sPiSeen, sPiRearmed, sPiErrors;  // shortcut: plain fields, no counter slots (contributor range full); move to PatchCounters() once slots are assigned
        static readonly LineCapCore sPiCap = new LineCapCore(20, 60000, 300);
        static string sPiLast = "", sPiLastError = "";
        static uint sPiDefault, sPiEp5;

        // Sim.LoopIdle step, before the idle (LoopIdleHook, LoopIdleHook.cs)
        static void PiIdleBefore(Sim me) { if (me.IsPet) PiCheck(me, "Idle"); }

        // Instantiator, every world load (UfTpCleanupWorldLoad): Sim.OnLoad re-arms only a new game's machines
        static void PetIdleWorldLoad()
        {
            PetIdleVersionWorldLoad();  // petidleversion (PetIdleVersion.cs): EA's idle tags first, then the pets' machines
            PetReactionClipsWorldLoad();  // petreactionclips (PetReactionClips.cs): EA's reaction rows naming missing pet clips
            try { foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.IsPet) PiCheck(s, "load"); }
            catch (ResetException) { throw; }
            catch (Exception e) { PiError(e); }
        }

        // true = the pet's standing machine held a bad state (re-armed when the switch is on)
        static bool PiCheck(Sim s, string from)
        {
            try
            {
                Sim.StandingPosture p = s.Standing as Sim.StandingPosture;
                StateMachineClient smc = p != null ? p.CurrentStateMachine : null;
                if (smc == null) return false;
                if (sPiDefault == 0) { sPiDefault = ResourceUtils.HashString32("a_idle_neutral_loop_1"); sPiEp5 = ResourceUtils.HashString32("EP5"); }
                sPiChecked++;
                uint name = smc.GetParameter("AnimationName"), pv = smc.GetParameter("ProductVersion");
                // [verified, run 2026-12-08] EA's writers leave the plain enum value (every healthy pet read 512 = EP5); a script
                // SetParameter with the enum stores its name's hash ((ProductVersion)0 read back as HashString32("Undefined")), so both count
                if (name != sPiDefault && (pv == sPiEp5 || pv == (uint)ProductVersion.EP5)) return false;
                sPiSeen++;
                bool on = ShortcutOn("petidlerearm");
                if (on) { p.SetDefaultIdleAnim(); sPiRearmed++; }
                sPiLast = "petidle default: " + PiStamp() + " " + s.FullName + " name=" + name.ToString("X8") + " pv=" + pv + " from=" + from + " " + PiContext(s) + (on ? ", re-armed" : "");
                if (sPiCap.Take(System.Environment.TickCount)) DiagLine(sPiLast);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PiError(e); return false; }
        }

        static void PiError(Exception e)
        {
            int n = sPiErrors++;
            sPiLastError = "petidle: error: " + e.GetType().Name + ": " + e.Message;
            if (n < 3) DiagLine(sPiLastError);
        }

        static string PiParams(Sim s)
        {
            Sim.StandingPosture p = s.Standing as Sim.StandingPosture;
            StateMachineClient smc = p != null ? p.CurrentStateMachine : null;
            if (smc == null) return "no standing machine";
            uint name = smc.GetParameter("AnimationName");
            uint pv = smc.GetParameter("ProductVersion");
            return "name=" + name.ToString("X8") + (name == ResourceUtils.HashString32("a_idle_stand_breathe_x") ? " (breathe)" : name == ResourceUtils.HashString32("a_idle_neutral_loop_1") ? " (default)" : "")
                + " pv=" + pv + (pv == ResourceUtils.HashString32("EP5") ? " (EP5 name hash)" : pv == (uint)ProductVersion.EP5 ? " (EP5 value)" : "");
        }

        // Repro check (tools/harness/repros.json pet-idle-rearm). "state": switch, counts, last line. "pets": every pet's posture and
        // parameters. "set": on the first standing adult cat, sets its standing machine to the graph defaults (a_idle_neutral_loop_1,
        // version 0); the cat's own idle loop then meets them (from=Idle; LoopIdle refuses a call from another task). "broken" / "fixed":
        // set, then the same check the hook runs; "broken" (switch off) throws unless it counted the cat, "fixed" (switch on) throws
        // unless it re-armed it to a good state. "read": the kept cat's parameters (after a save and reload: does the machine keep them?).
        // "happy-base" / "happy-ep5" (§8 on screen): the cat on ac_idle_stand_perkUpHappy_x with version 1 / 512. The selected cat first.
        // "reset" (§2 open question): what StandingPosture.Idle does after a SacsErrorException (Reset, then EnterState standing_idle)
        // on the selected idle cat, with both parameters read before, after Reset and after EnterState: does a reset drop them?
        static ulong sPiCat;
        public static string PetIdleCheck(string what)
        {
            string state = "switch " + ShortcutOn("petidlerearm") + ", checked " + sPiChecked + ", seen " + sPiSeen + ", re-armed " + sPiRearmed + ", errors " + sPiErrors + ", last: " + sPiLast
                + (sPiLastError.Length > 0 ? ", " + sPiLastError : "");
            if (what == "state") return state;
            if (what == "picks") return PtPicks() + " " + state;  // petidletrace (PetIdleTrace.cs)
            if (what == "version") return PvCheck();  // petidleversion (PetIdleVersion.cs)
            if (what == "reactions") return PrCheck();  // petreactionclips (PetReactionClips.cs)
            if (what == "pets")
            {
                string all = "";
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && s.IsPet) all += s.FullName + " (" + (s.Posture == null ? "no posture" : s.Posture.GetType().Name) + "): " + PiParams(s) + "; ";
                return all + state;
            }
            Sim cat = null, sel = PlumbBob.SelectedActor;  // the selected cat first, so the player knows which one to watch
            if (what != "read" && sel != null && sel.IsCat && (sel.SimDescription.Age & CASAgeGenderFlags.Adult) != 0 && sel.Standing is Sim.StandingPosture && sel.Posture == sel.Standing) cat = sel;
            if (cat == null) foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || !s.IsCat || (s.SimDescription.Age & CASAgeGenderFlags.Adult) == 0 || !(s.Standing is Sim.StandingPosture)) continue;
                if (what == "read" ? s.SimDescription.SimDescriptionId == sPiCat : s.Posture == s.Standing) { cat = s; break; }
            }
            if (cat == null) throw new InvalidOperationException("petidle " + what + ": no " + (what == "read" ? "kept" : "standing adult") + " cat; " + state);
            // the happy modes are filmed: only the selected cat, and only while its own idle loop runs (no interaction), else refuse
            if ((what == "happy-base" || what == "happy-ep5" || what == "reset") && (cat != sel || cat.CurrentInteraction != null))
                throw new InvalidOperationException("petidle " + what + ": not ready: " + (cat != sel ? "the selected Sim is not a standing adult cat" : cat.FullName + " is in " + cat.CurrentInteraction.GetType().Name));
            if (what == "read") return cat.FullName + ": " + PiParams(cat) + "; " + state;
            bool happy = what == "happy-base" || what == "happy-ep5";
            if (what != "broken" && what != "fixed" && what != "set" && what != "reset" && !happy) return "unknown mode " + what + " (state, pets, picks, version, reactions, broken, fixed, set, read, happy-base, happy-ep5, reset)";
            sPiCat = cat.SimDescription.SimDescriptionId;
            int seen0 = sPiSeen, rearmed0 = sPiRearmed;
            StateMachineClient smc = ((Sim.StandingPosture)cat.Standing).CurrentStateMachine;
            if (smc == null) throw new InvalidOperationException("petidle " + what + ": " + cat.FullName + " has no standing machine; " + state);
            if (what == "reset")
            {
                string before = PiParams(cat), afterReset, after;
                smc.Reset();
                afterReset = PiParams(cat);
                try { smc.EnterState("x", "standing_idle"); after = PiParams(cat); }
                catch (ResetException) { throw; }
                catch (Exception e) { after = "EnterState threw " + e.GetType().Name + ": " + e.Message; }
                return PiStamp() + " " + cat.FullName + ": before " + before + "; after Reset " + afterReset + "; after EnterState " + after + "; " + state;
            }
            if (happy)
            {   // §8 on screen: the happy idle as EA's tuning writes it (version 1, BaseGame) or as petidleversion makes it (512, EP5);
                // the cat's own idle loop plays it until its next pick. The (uint name hash, uint value) overload stores the number;
                // the string-keyed ones with an enum or a number store the hash of its text.
                smc.SetParameter("AnimationName", "ac_idle_stand_perkUpHappy_x");
                smc.SetParameter(ResourceUtils.HashString32("ProductVersion"), what == "happy-base" ? 1u : (uint)ProductVersion.EP5);
                return PiStamp() + " " + cat.FullName + ": set " + PiParams(cat) + "; " + state;
            }
            smc.SetParameter("AnimationName", "a_idle_neutral_loop_1");
            smc.SetParameter("ProductVersion", (ProductVersion)0);
            string set = PiParams(cat);
            if (what == "set") return cat.FullName + ": set " + set + "; " + state;
            PiCheck(cat, "check");
            string r = cat.FullName + ": set " + set + ", after the check " + PiParams(cat) + ", seen +" + (sPiSeen - seen0) + ", re-armed +" + (sPiRearmed - rearmed0);
            if (what == "broken" && sPiSeen - seen0 < 1) throw new InvalidOperationException("petidle broken: wrong outcome: detector did not fire: " + r + "; " + state);
            if (what == "fixed")
            {
                uint name = smc.GetParameter("AnimationName"), pv = smc.GetParameter("ProductVersion");
                if (sPiRearmed - rearmed0 < 1 || name == sPiDefault || (pv != sPiEp5 && pv != (uint)ProductVersion.EP5))
                    throw new InvalidOperationException("petidle fixed: wrong outcome: " + r + "; " + state);
            }
            return r;
        }
    }
}

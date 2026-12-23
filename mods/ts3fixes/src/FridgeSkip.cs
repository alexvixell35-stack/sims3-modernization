using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // fridgeskip / fridgeskiphh (docs/895 §6, default off; hh only with fridgeskip). Put Away Leftovers tried one fridge
    // three times and never another.
    //
    // [verified, decompiled] ServingContainer.PutAwayLeftovers.Run tries up to 3 times: each try takes
    // GlobalFunctions.GetClosestObject<Fridge>(Actor, ..., objectsToIgnore: null, ...) into its field FridgeUsed and calls
    // Fridge.RouteToOpen (wait in the fridge's line, plan to its routing slot, walk). A fridge the Sim cannot reach is the
    // closest every time, so the same unreachable fridge is planned three times and a second, reachable fridge is never
    // tried; the plate ends on a counter or the floor. GetClosestObject takes an ignore list; EA passes none.
    //
    // Fix: Fridge.RouteToOpen swapped. Inside one Put Away Leftovers (the interaction instance is the scope of
    // TendSkipCore's memo), a failed RouteToOpen (not an ObjectStateChanged retry, which EA means to repeat) remembers the
    // fridge. When the next try comes to a remembered fridge, the closest fridge with the remembered ones as EA's ignore
    // list (same lot test as EA's loop) is taken instead: the Sim leaves the failed fridge's line, FridgeUsed is set to it
    // (EA's own field, so the rest of Run and Cleanup use it) and the route goes there. No other fridge: the try fails at
    // once, as EA's route fails (no plan, no walk). Every other RouteToOpen caller keeps EA's code. Not a redirect of an
    // order: the order's target is the plate; which fridge is EA's "closest" pick.
    // Scope: fridgeskip = Sims the player does not control, fridgeskiphh = household and selected Sims (needs fridgeskip).
    // Off = compare mode ("would"). Installed only when fridgeskip is on at load (ApplyTuned).
    // Counters 8640-8645: other fridge taken / failed at once (no other) / would / exempt / remembered / errors.
    public static partial class Fixes
    {
        const int kFskOther = 8640, kFskNone = 8641, kFskWould = 8642, kFskExempt = 8643, kFskRemembered = 8644, kFskErrors = 8645;
        static readonly TendSkipCore sFsk = new TendSkipCore();
        static FieldInfo sFskField;
        static bool sFskPatched;
        static string sFskLast = "none";

        static void ApplyFridgeSkip()
        {
            if (!Instantiator.kFridgeSkip) return;
            sFskField = typeof(ServingContainer.PutAwayLeftovers).GetField("FridgeUsed", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (sFskField == null || sFskField.FieldType != typeof(Fridge)) { TunedLog("kFridgeSkip", false, "fridgeskip: PutAwayLeftovers.FridgeUsed not found"); return; }
            sFskPatched = Patch(typeof(Fridge), "RouteToOpen", new Type[] { typeof(InteractionInstance), typeof(bool) }, typeof(FskHook), "OpenHook", "OpenOrig");
        }

        // EA's lot test of PutAwayLeftovers.Run: a fridge on a household's lot or on one the active household owns
        static bool FskLotOk(Fridge f)
        {
            if (f == null || f.HasBeenDestroyed || f.LotCurrent == null) return false;
            if (f.LotCurrent.Household != null) return true;
            Household h = Household.ActiveHousehold;
            return h != null && h.RealEstateManager != null && h.RealEstateManager.FindProperty(f.LotCurrent) != null;
        }

        // The closest fridge with the remembered ones ignored; null = none.
        static Fridge FskOther(Sim sim, int run)
        {
            ulong[] ids = new ulong[TendSkipCore.kPerSim];
            int n = sFsk.Failures(sim.ObjectId.Value, run, ids);
            List<Fridge> ignore = new List<Fridge>();
            for (int i = 0; i < n; i++)
            {
                Fridge f = GameObject.GetObject(new ObjectGuid(ids[i])) as Fridge;
                if (f != null) ignore.Add(f);
            }
            Fridge other = GlobalFunctions.GetClosestObject<Fridge>(sim, false, true, ignore, null);
            return other != null && !ignore.Contains(other) && FskLotOk(other) ? other : null;
        }

        static void FskLine(string s)
        {
            sFskLast = s;
            if (sTsLines++ < kTsLineMax) DiagLine("fridgeskip: " + s);
        }

        public class FskHook
        {
            public bool OpenHook(InteractionInstance ii, bool playRouteFail)
            {
                ServingContainer.PutAwayLeftovers pa = ii as ServingContainer.PutAwayLeftovers;
                if (pa == null) return OpenOrig(ii, playRouteFail);
                Fridge me = (Fridge)(object)this;
                Sim sim = null;
                int run = 0;
                try
                {
                    sim = pa.InstanceActor;
                    if (sim != null && !sim.HasBeenDestroyed) run = RuntimeHelpers.GetHashCode(pa);
                    if (run != 0 && sFsk.Count != 0 && sFsk.Skip(sim.ObjectId.Value, run, me.ObjectId.Value))
                    {
                        int[] c = PatchCounters();
                        int d = TendSkipCore.Decide(ShortcutOn("fridgeskip"), ShortcutOn("fridgeskiphh"), IsPlayerSim(sim));
                        if (d == TendSkipCore.kWould) c[kFskWould]++;
                        else if (d == TendSkipCore.kExempt) c[kFskExempt]++;
                        else
                        {
                            Fridge other = FskOther(sim, run);
                            string head = BuWho(sim) + " " + sim.FullName + ": fridge 0x" + me.ObjectId.Value.ToString("X") + " failed earlier in this Put Away";
                            if (other == null)
                            {
                                c[kFskNone]++;
                                FskLine(head + ", no other fridge: fails at once");
                                return false;
                            }
                            if (me.Line != null) me.Line.RemoveFromQueue(sim);  // out of the failed fridge's line (EA's Cleanup only leaves FridgeUsed's)
                            sFskField.SetValue(pa, other);
                            c[kFskOther]++;
                            FskLine(head + ", goes to fridge 0x" + other.ObjectId.Value.ToString("X"));
                            return other.RouteToOpen(ii, playRouteFail);  // through this hook again: other is not remembered
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFskErrors]++; run = 0; }
                bool ok = OpenOrig(ii, playRouteFail);
                if (run != 0)
                {
                    try
                    {
                        if (ok) { if (sFsk.Count != 0) sFsk.Reached(sim.ObjectId.Value, run, me.ObjectId.Value); }
                        else if (!sim.HasExitReason(ExitReason.ObjectStateChanged) && sFsk.Failed(sim.ObjectId.Value, run, me.ObjectId.Value)) PatchCounters()[kFskRemembered]++;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kFskErrors]++; }
                }
                return ok;
            }
            public bool OpenOrig(InteractionInstance ii, bool playRouteFail) { return false; }  // receives Fridge.RouteToOpen
        }

        // repro fridgeskip-check: "run" the rule with controls, "result" counters and the last line
        public static string FridgeSkipCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
                return "fridgeskip: patched=" + sFskPatched + " on=" + ShortcutOn("fridgeskip") + " hh=" + ShortcutOn("fridgeskiphh") + " other=" + c[kFskOther]
                    + " none=" + c[kFskNone] + " would=" + c[kFskWould] + " exempt=" + c[kFskExempt] + " remembered=" + c[kFskRemembered] + " errors=" + c[kFskErrors] + " last: " + sFskLast;
            TendSkipCore m = new TendSkipCore();
            m.Failed(1, 7, 9);
            ulong[] f = new ulong[TendSkipCore.kPerSim];
            bool controls = m.Skip(1, 7, 9) && !m.Skip(1, 7, 10) && m.Failures(1, 7, f) == 1 && f[0] == 9 && !m.Skip(1, 8, 9);
            int d = TendSkipCore.Decide(ShortcutOn("fridgeskip"), ShortcutOn("fridgeskiphh"), true);
            return "fridgeskip check: controls ok=" + controls + ", members found=" + sFskPatched + ", household decision " + d + ", verdict: " + (controls && d == TendSkipCore.kGo ? "FIXED" : "BROKEN");
        }
    }
}

using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // fairyauraoverlap harness check (docs/3300).
    public static partial class Fixes
    {
        delegate void FaoExitFn(Sim sim, ReactionBroadcaster rb);
        // FairyAuraOverlapCheck
        //   run     pure rows of FaoKeep and the live projecting auras (fairies, Sims each holds)
        //   force   two NPCs A and B get EA's Creative aura (BuffManager.AddElement, EA's OnAddition makes their broadcasters); a third
        //           NPC X gets EA's effect buff and is put into B's held set (the state "B's aura covers X"); then A's own exit
        //           callback runs for X (EA's method, hooked). Off: X loses the buff (would 33401); on: X keeps it (33400). Everything is
        //           undone after the read (X out of B's set, the buffs removed with EA's RemoveElement).
        //           Line "fairyauraoverlap force (switch on|off): ...; verdict: BROKEN|FIXED|UNEXPECTED"
        //   result  "fairyauraoverlap result (switch on|off): would 33401=, fixed 33400=, errors 33402=" (also to ts3native.log)
        public static object FairyAuraOverlapCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("fairyauraoverlap");
            if (what == "result")
            {
                string line = "fairyauraoverlap result (switch " + (on ? "on" : "off") + "): would 33401=" + c[kFaoWould] + ", fixed 33400=" + c[kFaoKept] + ", errors 33402=" + c[kFaoErrors];
                DiagLine(line);
                return line;
            }
            if (what == "force") return FaoForce(on);
            if (what != "run") return "fairyauraoverlap <run|force|result>";
            bool rows = FaoKeep(true, true) && !FaoKeep(true, false) && !FaoKeep(false, true);
            int fairies = 0, held = 0;
            foreach (Sim f in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (f == null || f.BuffManager == null) continue;
                foreach (BuffNames p in kFaoProjecting)
                {
                    BuffInstance bi = f.BuffManager.GetElement(p);
                    if (bi == null || !sFaoBase.IsInstanceOfType(bi)) continue;
                    fairies++;
                    ReactionBroadcaster rb = sFaoRb.GetValue(bi) as ReactionBroadcaster;
                    IDictionary d = rb == null ? null : sFaoConsidered.GetValue(rb) as IDictionary;
                    if (d != null) held += d.Count;
                }
            }
            return "fairyauraoverlap check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; projecting auras " + fairies + ", Sims held " + held;
        }

        static string FaoForce(bool on)
        {
            int[] c = PatchCounters();
            int w0 = c[kFaoWould], f0 = c[kFaoKept], e0 = c[kFaoErrors];
            Sim a = null, b = null, x = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                    || s.SimDescription.ChildOrBelow || s.BuffManager == null || (s.Household != null && s.Household == Household.ActiveHousehold)) continue;
                if (s.BuffManager.HasElement(BuffNames.FairyAuraProjectingCreative) || s.BuffManager.HasElement(BuffNames.FairyAuraEffectCreative)) continue;
                if (a == null) a = s; else if (b == null) b = s; else { x = s; break; }
            }
            string arm = "fairyauraoverlap force (switch " + (on ? "on" : "off") + "): ";
            if (x == null) return arm + "fewer than three NPC adults; verdict: UNEXPECTED";
            IDictionary bHeld = null;
            bool kept = false, setup = false;
            try
            {
                a.BuffManager.AddElement(BuffNames.FairyAuraProjectingCreative, Origin.FromFairy);  // EA's OnAddition: broadcaster around A
                b.BuffManager.AddElement(BuffNames.FairyAuraProjectingCreative, Origin.FromFairy);  // and around B
                BuffInstance ai = a.BuffManager.GetElement(BuffNames.FairyAuraProjectingCreative), bi = b.BuffManager.GetElement(BuffNames.FairyAuraProjectingCreative);
                ReactionBroadcaster arb = ai == null ? null : sFaoRb.GetValue(ai) as ReactionBroadcaster, brb = bi == null ? null : sFaoRb.GetValue(bi) as ReactionBroadcaster;
                bHeld = brb == null ? null : sFaoConsidered.GetValue(brb) as IDictionary;
                if (arb == null || bHeld == null) return arm + "aura buffs or broadcasters missing after EA's AddElement; verdict: UNEXPECTED";
                if (!bHeld.Contains(x.ObjectId)) bHeld.Add(x.ObjectId, Activator.CreateInstance(bHeld.GetType().GetGenericArguments()[1], true));  // B covers X
                x.BuffManager.AddElement(BuffNames.FairyAuraEffectCreative, Origin.FromFairy);
                setup = x.BuffManager.HasElement(BuffNames.FairyAuraEffectCreative);
                MethodInfo exit = sFaoBase.GetMethod("OnExitBroadcastCallback", BindingFlags.Instance | BindingFlags.NonPublic);
                ((FaoExitFn)Delegate.CreateDelegate(typeof(FaoExitFn), ai, exit))(x, arb);  // bind-ok: A's aura lets X go (EA's own concrete callback); Invoke on the hooked method threw TargetException (12-22 load)
                kept = x.BuffManager.HasElement(BuffNames.FairyAuraEffectCreative);
            }
            finally
            {
                if (bHeld != null && bHeld.Contains(x.ObjectId)) bHeld.Remove(x.ObjectId);
                if (x.BuffManager.HasElement(BuffNames.FairyAuraEffectCreative)) x.BuffManager.RemoveElement(BuffNames.FairyAuraEffectCreative);
                a.BuffManager.RemoveElement(BuffNames.FairyAuraProjectingCreative);
                b.BuffManager.RemoveElement(BuffNames.FairyAuraProjectingCreative);
            }
            int would = c[kFaoWould] - w0, fixd = c[kFaoKept] - f0, err = c[kFaoErrors] - e0;
            string verdict = err > 0 || !setup ? "UNEXPECTED" : !on && !kept && would > 0 ? "BROKEN" : on && kept && fixd > 0 ? "FIXED" : "UNEXPECTED";
            return arm + x.FullName + " in two Creative auras, A's exit callback ran: effect buff " + (kept ? "kept" : "removed") + "; would 33401 +" + would + ", fixed 33400 +" + fixd + ", errors 33402 +" + err + "; verdict: " + verdict;
        }
    }
}

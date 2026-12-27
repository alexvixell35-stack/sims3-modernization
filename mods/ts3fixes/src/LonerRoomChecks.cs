using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lonerroom harness check (docs/3207), on the sim thread.
    //   run     pure rows of LrFactor.
    //   force   finds a lot with an instantiated Sim (the actor) and an object in another room whose Sim count differs from
    //           the actor's room (household lots first), gives the actor the Loner trait for the call when missing (removed
    //           again), and scores up to 40 of that object's pairs with Autonomy.CalculateScoreForObjectInteraction (the swap).
    //           Line "lonerroom check (switch off|on): actor <name>, object <type>, Sims in actor room <a>, in object room <b>,
    //           pairs <n>; corrected +f, would +w, errors +e; verdict: BROKEN|FIXED|NOCASE|UNEXPECTED". BROKEN = EA's
    //           actor-room count stood (would); FIXED = the object's-room count was used (corrected).
    //   result  one line "lonerroom result (switch on|off): corrected 32872=, would 32873=, seen 32874=, errors 32875="
    public static partial class Fixes
    {
        public static object LonerRoomCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("lonerroom");
            sLrCalls = 0;
            string sw = "(switch " + (on ? "on" : "off") + ")";
            string counts = "corrected 32872=" + c[kLrFixed] + ", would 32873=" + c[kLrWould1520] + ", seen 32874=" + c[kLrSeen] + ", errors 32875=" + c[kLrErrors];
            string line;
            if (what == "result") { line = "lonerroom result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what == "run")
            {
                bool rows = LrFactor(1f, 0, 0, 0.05f, 0.2f) == 1f && Math.Abs(LrFactor(1f, 4, 0, 0.05f, 0.2f) - 1f / 0.8f) < 1e-5f
                    && Math.Abs(LrFactor(1f, 0, 4, 0.05f, 0.2f) - 0.8f) < 1e-5f && LrFactor(0.1f, 4, 0, 0.05f, 0.2f) == 1f && LrFactor(1f, 5, 9, 0.05f, 0.2f) == 1f;
                return "lonerroom check " + sw + ": rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
            }
            if (what != "force") return "lonerroom <run|force|result>";
            List<Lot> lots = new List<Lot>();
            if (Sim.ActiveActor != null && Sim.ActiveActor.LotCurrent != null) lots.Add(Sim.ActiveActor.LotCurrent);
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && !lots.Contains(l)) lots.Add(l);
            foreach (Lot lot in lots)
            {
                List<Sim> sims = new List<Sim>(lot.GetAllActors());
                if (sims.Count < 2) continue;
                foreach (Sim actor in sims)
                {
                    if (actor == null || actor.HasBeenDestroyed || actor.TraitManager == null || actor.Autonomy == null || !actor.SimDescription.IsHuman || !actor.SimDescription.TeenOrAbove) continue;
                    int ar = actor.RoomId, nA = 0;
                    foreach (Sim s in sims) if (s != actor && s.RoomId == ar) nA++;
                    foreach (GameObject o in lot.GetObjects<GameObject>())
                    {
                        if (o is Sim || o.Interactions == null || o.Interactions.Count == 0) continue;
                        int tr = o.RoomId;
                        if (tr == ar) continue;
                        int nB = 0;
                        foreach (Sim s in sims) if (s != actor && s.RoomId == tr) nB++;
                        float per = Sims3.Gameplay.TuningValues.TraitTuning.LonerTraitAdvertisingMultiplierForSims, mx = Sims3.Gameplay.TuningValues.TraitTuning.LonerTraitAdvertisingMultiplierForSimsMax;
                        if (Math.Min(nA * per, mx) == Math.Min(nB * per, mx)) continue;
                        bool added = false;
                        if (!actor.TraitManager.HasElement(TraitNames.Loner)) { added = actor.TraitManager.AddElement(TraitNames.Loner); if (!added) break; }
                        try
                        {
                            int f0 = c[kLrFixed], w0 = c[kLrWould1520], e0 = c[kLrErrors], n = 0;
                            foreach (InteractionObjectPair iop in o.Interactions)
                            {
                                if (iop == null || iop.Tradeoff == null) continue;
                                if (++n > 40) break;
                                try { actor.Autonomy.CalculateScoreForObjectInteraction(iop); } catch (ResetException) { throw; } catch (Exception) { }
                            }
                            int f = c[kLrFixed] - f0, w = c[kLrWould1520] - w0, e = c[kLrErrors] - e0;
                            if (f == 0 && w == 0 && e == 0) continue; // every pair scored 0 here: try another object
                            string v = e > 0 ? "UNEXPECTED" : !on && w > 0 && f == 0 ? "BROKEN" : on && f > 0 && w == 0 ? "FIXED" : "UNEXPECTED";
                            line = "lonerroom check " + sw + ": actor " + actor.FullName + (added ? " (trait added)" : "") + ", object " + o.GetType().Name + ", Sims in actor room " + nA + ", in object room " + nB
                                + ", pairs " + Math.Min(n, 40) + "; corrected +" + f + ", would +" + w + ", errors +" + e + "; verdict: " + v;
                            DiagLine(line);
                            return line;
                        }
                        finally { if (added) actor.TraitManager.RemoveElement(TraitNames.Loner); }
                    }
                }
            }
            line = "lonerroom check " + sw + ": no lot with Sims in two rooms and a scoring object; verdict: NOCASE";
            DiagLine(line);
            return line;
        }
    }
}

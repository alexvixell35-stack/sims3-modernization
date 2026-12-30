// No interaction object of ours in a save (rule "no mod data in saves"). InteractionQueue is persisted with its
// mInteractionList, so a queued RhHhWaitWork or HsHelmHandOff would be written and no reset clears it on a load without
// the mod. For the write only, each is swapped for the EA interaction it stands for (the Sim still goes to work, school or
// the helm after a load, with or without the mod: EA's load fixup only re-arms the day alarms). A trip whose lot is still
// out at the write is left out of the file (lot-out; no lot is paged in for a save). Lot in but no EA interaction can be
// made: ours stays in the queue and in the file, as before this fix (kept; with the mod the trip survives the load,
// without it EA removes the null entry [inferred]). Right after the write, also a failed one, ours go back where they were. Rodney,
// 2026-12-28: applies to household, selected and unknown-scope Sims too, an exception to the household exemption for this
// fix only (docs/1024 "Own interaction swap"). No OnReset, so no other queued action is touched.
// FsbDrive has its own flush (FsbSaveFlush). Switch "saveown" (kSaveOwnSwap), on.
#if !AUTONLY
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Island;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        static readonly List<SaveOwnCore.Taken> sSoTaken = new List<SaveOwnCore.Taken>();
        static bool sSoSaidOn;

        static int sSoLotOut, sSoKept;
        static string sSoWhy;

        static bool SoOurs(object o) { return o is RhHhWaitWork || o is HsHelmHandOff; }

        // the job's building is not in the world: its lot is clouded
        static bool SoLotIsOut(Career c)
        {
            ObjectGuid g = (ObjectGuid)sRhOwner.GetValue(c);
            return g != ObjectGuid.InvalidObjectGuid && GameObject.GetObject(g) == null;
        }

        // SaveOwnCore.LeaveOut = clouded lot; null (reason in sSoWhy) or a throw = ours stays
        static object SoStand(object o)
        {
            sSoWhy = "no EA interaction";
            RhHhWaitWork w = o as RhHhWaitWork;
            if (w != null)
            {
                RhHhCarDef cd = w.InteractionDefinition as RhHhCarDef;
                Career job = w.Job != null ? w.Job : cd != null ? cd.Job : null;
                if (job == null) { sSoWhy = "no job"; return null; }
                if (RhHhParkedOcc(job))
                {
                    // the lot can be in before RhTick rebinds: EA's bind step only, no page-in; RhTick finishes the rebind
                    // mutant: ["no bind before the lot-out drop", "RhHhBind(job.OwnerDescription);", ";"]
                    RhHhBind(job.OwnerDescription);
                    if (RhHhParkedOcc(job))
                    {
                        // mutant: ["clouded lot not counted", "sSoLotOut++;", ";"]
                        if (SoLotIsOut(job)) { sSoLotOut++; return SaveOwnCore.LeaveOut; }
                        sSoWhy = "job not bound"; return null;
                    }
                }
                InteractionInstance i = null;
                try { i = w.Then != null ? w.Then() : cd != null ? RhHhCarThen(w, cd) : null; }
                catch (Exception e) { DiagLine("save-own: first stand-in threw " + e.GetType().Name); }
                if (i == null)
                {
                    if (job.CareerLoc == null || job.CareerLoc.Owner == null) { sSoWhy = "no rabbit hole"; return null; }
                    i = job.CreateWorkInteractionInstance();
                }
                if (i == null) return null;
                // mutant: ["stand-in keeps EA's default priority", "i.SetPriority(w.GetPriority());", ";"]
                i.SetPriority(w.GetPriority());
                // mutant: ["stand-in keeps EA's default cancel flag", "i.CancellableByPlayer = w.CancellableByPlayer;", ";"]
                i.CancellableByPlayer = w.CancellableByPlayer;
                return i;
            }
            HsHelmHandOff h = (HsHelmHandOff)o;
            HsHelmHandOff.Definition d = h.InteractionDefinition as HsHelmHandOff.Definition;
            Sim a = h.InstanceActor;
            if (d == null || d.Ea == null || a == null) return null;
            Houseboat hull = h.Target as Houseboat;
            Helm helm = hull == null ? null : Helm.GetPreferredHelm(a, hull.GetHouseboatLot());
            if (helm == null) { sSoWhy = "no helm"; return null; }
            // EA's definition directly: listing the helm's interactions would run every Test on it during a save
            return d.Ea.CreateInstance(helm, a, h.GetPriority(), h.Autonomous, h.CancellableByPlayer);
        }

        static void SoKeep(object o, string why)
        {
            sSoKept++;
            InteractionInstance i = o as InteractionInstance;
            Sim s = i == null ? null : i.InstanceActor as Sim;
            DiagLine("save-own: kept sim=" + (s == null ? "?" : s.FullName) + " why=" + (why ?? sSoWhy));
        }

        // hh-allow: docs/1024 "Own interaction swap": our class is left out of the file for every Sim
        static void SoOut()
        {
            SoBack();   // nothing is left from a save before this one
            try
            {
                if (!ShortcutOn("saveown")) { DiagLine("save-own: off"); return; }
                if (!sSoSaidOn) { sSoSaidOn = true; DiagLine("save-own: on"); }
                FieldInfo fl = typeof(InteractionQueue).GetField("mInteractionList", kInstAll);
                FieldInfo fr = typeof(InteractionQueue).GetField("mRunningInteractions", kInstAll);
                FieldInfo ft = typeof(InteractionQueue).GetField("mCurrentTransitionInteraction", kInstAll);
                if (fl == null || fr == null || ft == null) { DiagLine("save-own: queue fields not found"); return; }
                int left = 0;
                sSoLotOut = sSoKept = 0;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    InteractionQueue q = s == null ? null : s.InteractionQueue;
                    // mutant: ["household exempted", "if (q == null) continue;", "if (q == null || IsPlayerSim(s)) continue;"]
                    if (q == null) continue;
                    try
                    {
                        SaveOwnCore.Out(fl.GetValue(q) as IList, SoOurs, delegate(object o)
                        {
                            // read at each call: SoBack asks again
                            if (o == ft.GetValue(q)) return true;
                            foreach (object r in (IEnumerable)fr.GetValue(q)) if (r == o) return true;
                            return false;
                        }, SoStand, SoKeep, sSoTaken, ref left);
                    }
                    catch (Exception e) { DiagLine("save-own: queue threw " + e.GetType().Name); }
                }
                // mutant: ["left-out trip not logged", "sSoTaken.Count > 0 || left > 0 || sSoKept > 0", "left > 0"]
                if (sSoTaken.Count > 0 || left > 0 || sSoKept > 0) DiagLine("save-own: out=" + sSoTaken.Count + " lot-out=" + sSoLotOut + " running-left=" + left + " kept=" + sSoKept);
            }
            catch (Exception e) { DiagLine("save-own: threw " + e.GetType().Name); }
        }

        static void SoBack()
        {
            try
            {
                int lost = SaveOwnCore.Back(sSoTaken);
                if (lost > 0) DiagLine("save-own: not put back=" + lost + " (stand-in moved or started)");
            }
            catch (Exception e) { DiagLine("save-own: back threw " + e.GetType().Name); sSoTaken.Clear(); }
        }
    }
}
#endif

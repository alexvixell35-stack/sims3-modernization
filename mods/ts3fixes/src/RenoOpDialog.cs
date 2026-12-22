using System;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // renoopdialog (tuning kRenoOpDialog, ON by default, restores EA intent; docs/4802). The Architect's "Perform Job" button
    // opens the offer dialog of the renovation whose button was pressed, and a second renovation's button is no longer dropped.
    //
    // [verified, decompiled InteriorDesigner] ShowOpportunityDialog.Run reads `renovation = Singleton.Renovation`, a field on
    // the one shared static Definition. Three paths write it: Renovation.PushPerformJob (the "Perform Job" TNS button: makes
    // the instance, writes the field, queues it with AddAfterCheckingForDuplicates), AddInteractionsForJobMapTag (writes it while
    // a job map tag's menu is built) and EnterRenovationMode.Run (writes it, then runs the dialog at once: safe). A pushed dialog
    // waits in the queue while the Sim is busy, so when it runs it shows whichever renovation wrote last: the player accepts
    // job B from job A's button, and the dialog may even belong to another designer's career. AddAfterCheckingForDuplicates
    // compares the Definition type only, so the second renovation's push (a player's button press) is dropped as a duplicate
    // of the first. The static also keeps a finished renovation referenced.
    // Fix: PushPerformJob makes the instance as EA does and stores its renovation in the instance's own `renovation` field; it
    // queues it unless a dialog for the same renovation is already queued. Run uses the instance's renovation when one was
    // stored (EA's own body then runs with that renovation), and clears the static afterwards. The map-tag menu and
    // EnterRenovationMode paths stay EA's (they run the dialog right after writing the static).
    //
    // Counters: [42420] would: switch off at runtime, a pushed dialog for one renovation was dropped as a duplicate of another
    // renovation's dialog, or a queued dialog ran with another renovation than the one pushed, [42421] fixed: such a push
    // queued or such a dialog given its own renovation, [42422] errors.
    // Check: RenoOpDialogChecks.cs.
    public static partial class Fixes
    {
        const int kRodWould = 42420, kRodFixed = 42421, kRodErrors = 42422;
        const BindingFlags kRodInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sRodDialog = typeof(InteriorDesigner).GetNestedType("ShowOpportunityDialog", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sRodSingleton = sRodDialog == null ? null : sRodDialog.GetField("Singleton", kStaticAll);
        static readonly FieldInfo sRodInstRen = sRodDialog == null ? null : sRodDialog.GetField("renovation", kRodInst);
        static readonly FieldInfo sRodDefRen = sRodSingleton == null ? null : sRodSingleton.FieldType.GetField("Renovation", kRodInst);

        static void ApplyRenoOpDialog()
        {
            if (!ShortcutOn("renoopdialog")) return;
            if (sRodDialog == null || sRodSingleton == null || sRodInstRen == null || sRodDefRen == null) { AppliedLog().Add("tuned: kRenoOpDialog on: ShowOpportunityDialog fields MISSING"); return; }
            bool a = Patch(typeof(InteriorDesigner).GetNestedType("ShowOpportunityDialog", BindingFlags.Public | BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(RodRunHook), "RunHook", "RunOrig");
            bool b = Patch(typeof(InteriorDesigner.Renovation), "PushPerformJob", Type.EmptyTypes, typeof(RodPushHook), "PushHook", "PushOrig");
            AppliedLog().Add("tuned: kRenoOpDialog on: ShowOpportunityDialog.Run, Renovation.PushPerformJob " + (a && b ? "patched" : "MISSING"));
        }

        // Pure (also used by the check): the renovation a dialog shows. EA: always the static; fixed: the instance's own when the
        // push stored one.
        internal static object RodShown(object instanceOwn, object staticNow, bool on)
        {
            return on && instanceOwn != null ? instanceOwn : staticNow;
        }

        // Pure: does the queue need this push? EA: no when any dialog is queued (type compare); fixed: no only when a dialog for
        // the same renovation is queued.
        internal static bool RodQueue(bool anyDialogQueued, bool sameRenovationQueued, bool on)
        {
            return on ? !sameRenovationQueued : !anyDialogQueued;
        }

        static object RodStatic() { return sRodDefRen.GetValue(sRodSingleton.GetValue(null)); }

        public class RodRunHook
        {
            public bool RunHook()
            {
                int[] c = PatchCounters();
                bool on = ShortcutOn("renoopdialog"), set = false;
                try
                {
                    object own = sRodInstRen.GetValue(this), now = RodStatic();
                    if (own != null && !ReferenceEquals(own, now))
                    {
                        if (on) { sRodDefRen.SetValue(sRodSingleton.GetValue(null), own); c[kRodFixed]++; }
                        else c[kRodWould]++;
                    }
                    set = on;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRodErrors]++; set = false; }
                try { return RunOrig(); }
                finally
                {
                    if (set)
                    {
                        try { sRodDefRen.SetValue(sRodSingleton.GetValue(null), null); }  // no finished renovation kept alive by the static
                        catch (Exception) { c[kRodErrors]++; }
                    }
                }
            }
            public bool RunOrig() { return false; } // the original
        }

        public class RodPushHook
        {
            public void PushHook()
            {
                int[] c = PatchCounters();
                InteriorDesigner.Renovation ren = (InteriorDesigner.Renovation)(object)this;
                InteractionInstance inst = null;
                Sim sim = null;
                bool on = ShortcutOn("renoopdialog");
                try
                {
                    sim = ren.Occupation.OwnerDescription.CreatedSim;
                    InteractionDefinition def = sRodSingleton.GetValue(null) as InteractionDefinition;
                    if (sim == null || def == null || sim.InteractionQueue == null) { PushOrig(); return; }
                    inst = def.CreateInstance(sim, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (inst == null) { PushOrig(); return; }
                    sRodDefRen.SetValue(def, ren);   // EA writes the static too
                    sRodInstRen.SetValue(inst, ren); // the dialog's own renovation (EA's Run overwrites it from the static)
                    bool any = false, same = false;
                    foreach (InteractionInstance q in sim.InteractionQueue.InteractionList)
                    {
                        if (q == null || q.GetType() != sRodDialog || q.InstanceActor != sim) continue;
                        any = true;
                        if (ReferenceEquals(sRodInstRen.GetValue(q), ren)) same = true;
                    }
                    bool eaQueues = RodQueue(any, same, false), fixQueues = RodQueue(any, same, true);
                    if (fixQueues != eaQueues) c[on ? kRodFixed : kRodWould]++;  // both answers, whatever the switch: off counts what EA got wrong
                    if (on ? fixQueues : eaQueues) sim.InteractionQueue.Add(inst);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRodErrors]++; if (inst == null) PushOrig(); }
            }
            public void PushOrig() { } // the original
        }
    }
}

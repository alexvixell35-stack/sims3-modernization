using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // partylistenload (docs/12649), ON by default (EA bug). No tuning change, nothing new in a save.
    // Every load starts with an empty event tracker; a listener kept in a field is dead until somebody adds it again. Three situations add theirs only when they
    // are made: an autograph session (fans no longer enter the building, 300 each; its "cancel" entry on the building and the star is gone too), a vaccination
    // session and free clinic (treated patients are not sent home), a slumber party (guests stay when the host ages up).
    // Here: once after a load the saved listener of a running situation is added when the tracker does not have it.
    public static partial class Fixes
    {
        const int kPtlWould = 121228;  // dead listeners left (off) / added again (on) / errors / cancel entries looked after
        static readonly FieldInfo sPtlStar = typeof(AutographSessionSituation).GetField("mLeaveConversationListener", kInstAll);
        static readonly FieldInfo sPtlDoctor = typeof(VaccinationSessionSituation).GetField("mLeaveConversationListener", kInstAll);
        static readonly FieldInfo sPtlParty = typeof(SlumberParty).GetField("mOnSlumberPartyHostAgedUpListener", kInstAll);
        static readonly FieldInfo sPtlAged = typeof(SlumberParty).GetField("mHostAgedUp", kInstAll);

        static void ApplyPartyListenLoad()
        {
            if (sPtlStar == null || sPtlDoctor == null || sPtlParty == null || sPtlAged == null) { AppliedLog().Add("partylistenload: a listener field was not found"); return; }
            World.OnWorldLoadFinishedEventHandler -= PtlLoaded;
            World.OnWorldLoadFinishedEventHandler += PtlLoaded;
        }

        // The listener a running situation needs; null when it is another kind, or has no more use for it.
        static EventListener PtlOf(Situation s)
        {
            if (s is AutographSessionSituation) return ((AutographSessionSituation)s).Autographer == null ? null : sPtlStar.GetValue(s) as EventListener;
            if (s is VaccinationSessionSituation) return ((VaccinationSessionSituation)s).Vaccinator == null ? null : sPtlDoctor.GetValue(s) as EventListener;  // FreeClinicSessionSituation too
            if (s is SlumberParty) return (bool)sPtlAged.GetValue(s) ? null : sPtlParty.GetValue(s) as EventListener;
            return null;
        }

        static void PtlReadd(Situation s)
        {
            if (s == null || s.SituationExited) return;
            PtlEntries(s as AutographSessionSituation);  // on its own: another fix may have added the listener already (sessionlisten, PR 2363)
            EventListener l = PtlOf(s);
            if (l == null || l.IsCompleted || EventTracker.ContainsListener(l)) return;
            if (!ShortcutOn("partylistenload")) { PatchCounters()[kPtlWould]++; return; }
            EventTracker.AddListener(l);
            PatchCounters()[kPtlWould + 1]++;
        }

        // The "cancel" entries of an autograph session. EA adds none twice when asked to look first.
        static void PtlEntries(AutographSessionSituation a)
        {
            if (a == null || a.Autographer == null || !ShortcutOn("partylistenload")) return;
            a.Autographer.AddInteraction(Sim.CancelAutographSession.Singleton, true);
            if (a.RabbitHole != null) a.RabbitHole.AddInteraction(Sim.CancelAutographSession.Singleton, true);
            PatchCounters()[kPtlWould + 3]++;
        }

        static void PtlLoaded(object sender, EventArgs e)
        {
            if (EventTracker.Instance == null || Situation.sAllSituations == null) return;
            foreach (Situation s in new List<Situation>(Situation.sAllSituations))
            {
                try { PtlReadd(s); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPtlWould + 2]++; }
            }
        }
    }
}

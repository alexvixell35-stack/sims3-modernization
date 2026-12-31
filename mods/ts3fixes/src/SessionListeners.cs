using System;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // sessionlisten (docs/2289, tuning kSessionListen, on). Every load starts with an empty EventTracker, and these three register their saved listener
    // only when they begin. After a load an autograph session gets no more fans into the building (300 simoleons each), a free clinic or vaccination session
    // sends nobody home after a talk, and a genie goes back into the lamp 30 sim minutes after the last talk before the save, even in the middle of one.
    // The saved listeners are registered again once per load (LrReadd, LoadRelisten.cs).
    public static partial class Fixes
    {
        static readonly FieldInfo sSlnAutograph = typeof(AutographSessionSituation).GetField("mLeaveConversationListener", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sSlnClinic = typeof(VaccinationSessionSituation).GetField("mLeaveConversationListener", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sSlnGenie = typeof(GenieLamp).GetField("mGenieSocializingEvent", BindingFlags.Instance | BindingFlags.NonPublic);
        static string sSlnLast = "not run yet";

        static void ApplySessionListen()
        {
            World.OnWorldLoadFinishedEventHandler -= SlnWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += SlnWorldLoaded;
        }

        static int SlnOne(FieldInfo f, object owner)
        {
            return f != null && LrReadd(f.GetValue(owner) as EventListener, true) == kLrReadded ? 1 : 0;
        }

        static void SlnWorldLoaded(object sender, EventArgs e)
        {
            sSlnLast = "sessionlisten: off";
            if (!ShortcutOn("sessionlisten")) return;
            try
            {
                int sessions = 0, genies = 0;
                foreach (Situation s in Situation.sAllSituations)
                    if (s is AutographSessionSituation) sessions += SlnOne(sSlnAutograph, s);
                    else if (s is VaccinationSessionSituation) sessions += SlnOne(sSlnClinic, s);
                foreach (GenieLamp lamp in Sims3.Gameplay.Queries.GetObjects<GenieLamp>())
                    if (lamp.mGenieDescription != null && lamp.mGenieDescription.CreatedSim != null) genies += SlnOne(sSlnGenie, lamp);
                sSlnLast = "sessionlisten: " + sessions + " session(s) and " + genies + " genie(s) listen again";
                if (sessions + genies > 0) DiagLine(sSlnLast);
            }
            catch (Exception ex) { DiagLine(sSlnLast = "sessionlisten: error " + ex.GetType().Name + " " + ex.Message); }
        }

        // Check: reflect_call Ts3Fixes.Fixes.SessionListenState
        public static string SessionListenState() { return sSlnLast; }
    }
}

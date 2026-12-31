using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // bonehildaspawn (docs/12652), ON by default (EA bug). No tuning change, nothing new in a save.
    // Bonehilda comes out of her coffin with her autonomy off; an alarm of 3 minutes (BonehildaSituation.Spawn) lets her begin to work. That alarm is never
    // saved. In a save from those minutes she stands beside the coffin for ever, and no other Bonehilda comes while she is there.
    // Here: once after a load, when that step has no alarm left, she is made visible and goes on to EA's next step, Working.
    public static partial class Fixes
    {
        const int kBspWould = 121290;  // left standing (off) / sent to work (on) / errors
        static readonly FieldInfo sBspAlarm = typeof(BonehildaSituation.Spawn).GetField("mAlarmHandle", kInstAll);

        static void ApplyBonehildaSpawn()
        {
            if (sBspAlarm == null) { AppliedLog().Add("bonehildaspawn: Spawn.mAlarmHandle was not found"); return; }
            World.OnWorldLoadFinishedEventHandler -= BspLoaded;
            World.OnWorldLoadFinishedEventHandler += BspLoaded;
        }

        static void BspOne(BonehildaSituation s)
        {
            if (s == null || s.SituationExited || s.Bonehilda == null || s.Bonehilda.HasBeenDestroyed) return;
            BonehildaSituation.Spawn step = s.GetLeaf() as BonehildaSituation.Spawn;
            if (step == null || AlarmManager.Global.GetTimeLeft((AlarmHandle)sBspAlarm.GetValue(step), TimeUnit.Minutes) > 0f) return;
            if (!ShortcutOn("bonehildaspawn")) { PatchCounters()[kBspWould]++; return; }
            s.Bonehilda.SetOpacity(1f, 0f);  // she leaves the coffin unseen; a save from the first moments has her so
            s.SetState(new BonehildaSituation.Working(s));
            PatchCounters()[kBspWould + 1]++;
        }

        static void BspLoaded(object sender, EventArgs e)
        {
            if (Situation.sAllSituations == null || AlarmManager.Global == null) return;
            foreach (Situation s in new List<Situation>(Situation.sAllSituations))
            {
                try { BspOne(s as BonehildaSituation); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBspWould + 2]++; }
            }
        }
    }
}

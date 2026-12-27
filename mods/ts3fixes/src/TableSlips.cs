using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12568, two EA bug fixes, on by default. [read in decompiled BeekeepingBox.ProduceHoney, ThoughtBalloonManager.GetBalloonData;
    // both tables read from the installed GameplayData.package]
    // Two of EA's tables do not fit the code that reads them. Only the tables in memory change; no EA method is replaced.
    // honeyquality: ProduceHoney gives (Quality)(i + 1) for the first level the bees do not reach, so the list needs ten levels. EA ships
    //   nine and says "Anything below the first index is Putrid", but the code starts at Horrifying: every jar is one step too low and
    //   Outstanding never comes. A level 0, which nothing is below, goes in front. [120582-120584] would / fixed / errors
    // balloonnames: the balloons of three conversations stand under a misspelled name, so the bubble stays empty. The right name gets the
    //   same list. [120585-120587] would / fixed / errors
    // Counted once per change, not per jar or bubble. Nothing of this is in a save; jars made before keep their quality.
    public static partial class Fixes
    {
        const int kHqSlot = 120582, kBnSlot = 120585;
        const int kHqShipped = 9;
        static readonly FieldInfo sHqLevels = typeof(BeekeepingBox).GetField("kHappinessLevelsForHoneyQualities", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static float[] sHqPlain;  // EA's list, to put it back
        static readonly string[] kBnNames =
        {
            "Complain About Roommate", "Complain about Roommate",
            "Dare To Rant About Death", "Dare Sim To Rant About Death",
            "Servo Cheer Up", "Servo Cheep Up"
        };  // right name, name in the table
        static readonly List<string> sBnAdded = new List<string>();

        // from ApplyTuned; again after a world load, in case a table was not read yet
        static void ApplyTableSlips()
        {
            if (sHqLevels == null) AppliedLog().Add("honeyquality: kHappinessLevelsForHoneyQualities not found, not changed");
            TslAll();
            World.OnWorldLoadFinishedEventHandler -= TslLoaded;
            World.OnWorldLoadFinishedEventHandler += TslLoaded;
        }

        static void TslLoaded(object sender, EventArgs e) { TslAll(); }

        static void TslAll()
        {
            HqApply();
            BnApply();
        }

        static void HqApply()
        {
            if (sHqLevels == null) return;
            try
            {
                float[] now = sHqLevels.GetValue(null) as float[];
                if (now == null) return;
                if (!ShortcutOn("honeyquality"))
                {
                    HqBack();
                    if (((float[])sHqLevels.GetValue(null)).Length == kHqShipped) PatchCounters()[kHqSlot]++;
                    return;
                }
                if (now.Length != kHqShipped) return;  // done already, or a tuning mod with a full list
                float[] full = new float[kHqShipped + 1];
                for (int i = 0; i < kHqShipped; i++) full[i + 1] = now[i];
                sHqPlain = now;
                sHqLevels.SetValue(null, full);
                PatchCounters()[kHqSlot + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHqSlot + 2]++; }
        }

        static void HqBack()
        {
            if (sHqPlain == null) return;
            sHqLevels.SetValue(null, sHqPlain);
            sHqPlain = null;
        }

        static void BnApply()
        {
            try
            {
                Dictionary<string, List<ThoughtBalloonManager.WeightedBalloon>> table = ThoughtBalloonManager.sBalloons;
                if (table == null || table.Count == 0) return;
                bool on = ShortcutOn("balloonnames"), any = false;
                if (!on) BnBack();
                for (int i = 0; i < kBnNames.Length; i += 2)
                {
                    List<ThoughtBalloonManager.WeightedBalloon> list;
                    if (table.ContainsKey(kBnNames[i]) || !table.TryGetValue(kBnNames[i + 1], out list)) continue;
                    any = true;
                    if (!on) continue;
                    table.Add(kBnNames[i], list);
                    sBnAdded.Add(kBnNames[i]);
                }
                if (any) PatchCounters()[on ? kBnSlot + 1 : kBnSlot]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBnSlot + 2]++; }
        }

        static void BnBack()
        {
            foreach (string name in sBnAdded) ThoughtBalloonManager.sBalloons.Remove(name);
            sBnAdded.Clear();
        }
    }
}

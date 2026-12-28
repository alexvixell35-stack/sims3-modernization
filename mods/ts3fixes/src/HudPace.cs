using System;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // hudpace (docs/2974, tuning kHudPace, on): every motive or mood change of every household Sim fills that Sim's whole panel data again and calls the
    // panels (SimInfo.OnMotivesChanged / OnMoodChanged -> HudModel.UpdateSimInfo), once per Sim and tick: 10 ms a second at ultra speed
    // [measured: Icopolis, 8 Sims], for bars that move a pixel a minute.
    // Fix: the shown Sim's data is filled at most 5 times a second, the others' once a second. Nothing is lost: each fill reads all motives
    // and the mood as they are, and motives change all the time, so the next fill follows; while the
    // game is paused they do not (a cheat fills the needs then), so nothing waits. Other changes (moodlets, relationships) are not paced.
    public static partial class Fixes
    {
        static readonly int kSwHudPace = SwSlot("hudpace");
        static readonly SimInfo[] sHudOf = new SimInfo[16];
        static readonly uint[] sHudAt = new uint[16];
        static int sHudNext;

        static void ApplyHudPace()
        {
            Patch(typeof(SimInfo), "OnMotivesChanged", new Type[0], typeof(HudPaceHook), "MotivesHook", "MotivesOrig");
            Patch(typeof(SimInfo), "OnMoodChanged", new Type[0], typeof(HudPaceHook), "MoodHook", "MoodOrig");
        }

        // true = this Sim's data was filled a moment ago
        static bool HudWait(SimInfo info)
        {
            if (!SwOn(kSwHudPace)) return false;
            uint now = SrcNowUs();
            int i = 0;
            while (i < sHudOf.Length && (object)sHudOf[i] != (object)info) i++;
            if (i == sHudOf.Length) { i = sHudNext; sHudNext = (i + 1) & 15; sHudOf[i] = info; }
            else if (unchecked(now - sHudAt[i]) < (info.mIsCurrent ? 200000u : 1000000u) && !GameUtils.IsPaused()) return true;
            sHudAt[i] = now;
            return false;
        }

        public class HudPaceHook
        {
            public void MotivesHook() { if (!HudWait((SimInfo)(object)this)) MotivesOrig(); }
            public void MotivesOrig() { } // receives SimInfo.OnMotivesChanged's original body
            public void MoodHook() { if (!HudWait((SimInfo)(object)this)) MoodOrig(); }
            public void MoodOrig() { }    // receives SimInfo.OnMoodChanged's original body
        }
    }
}

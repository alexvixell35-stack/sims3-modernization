using System;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // camlotpace / spawncapmemo (docs/2986), both on by default. Two questions that the game asks far more often than the answer changes.
    //
    // camlotpace: while the camera moves, Camera.Simulate asks on every pass which lot is under it, and each answer goes through all lots with
    // their opening hours. [measured, Icopolis: 0.9 ms a pass] An answer now holds 200 ms while the camera stays within 10 m of the place it is
    // for. The camera's last target is cleared then, so a camera that has stopped gets its own answer as soon as the 200 ms are over.
    //
    // spawncapmemo: the spawners of insects, stones, seeds and wildflowers ask on every try whether the town has room for one more, and each
    // answer lists every such object in the world. [measured, Icopolis: 0.75% of all script time] A "no" now holds for 60 sim minutes, so a
    // spawner may fill the place of a picked flower up to an hour later. A "yes" is never kept.
    public static partial class Fixes
    {
        static readonly int kSwCamLotPace = SwSlot("camlotpace"), kSwSpawnCapMemo = SwSlot("spawncapmemo");
        const uint kClpUs = 200000;
        const float kClpDistSqr = 100f, kScMemoMin = 60f;
        static readonly FieldInfo fClpTarget = typeof(Camera).GetField("mPreviousTarget", kInstAll);
        static readonly object kClpNowhere = new Vector3(-1e6f, -1e6f, -1e6f);  // boxed once
        static Lot sClpLot, sClpHome;
        static Vector3 sClpAt;
        static uint sClpUs;
        static readonly float[] sScNoUntil = new float[2];

        static void ApplyAskLess()
        {
            World.OnWorldQuitEventHandler += delegate { sClpLot = sClpHome = null; sScNoUntil[0] = sScNoUntil[1] = 0f; };
        }

        // true: "kept" is the answer. False: the game's method must run, and the caller stores its answer in sClpLot.
        static bool CamLotKept(object camera, Lot home, ref Vector3 at, out Lot kept)
        {
            kept = sClpLot;
            uint now = SrcNowUs();
            if (kept != null && kept == LotManager.ActiveLot && home == sClpHome && unchecked(now - sClpUs) < kClpUs && (at - sClpAt).LengthSqr() < kClpDistSqr
                && fClpTarget != null && SwOn(kSwCamLotPace))
            {
                fClpTarget.SetValue(camera, kClpNowhere);
                return true;
            }
            sClpUs = now; sClpHome = home; sClpAt = at;
            return false;
        }

        // kind 0 = minor pets, 1 = wildflowers
        static bool ScMemoNo(int kind)
        {
            float left = sScNoUntil[kind] - SimClock.ElapsedTime(TimeUnit.Minutes);
            return left > 0f && left <= kScMemoMin && SwOn(kSwSpawnCapMemo);  // more than 60: the clock of another save
        }

        static bool ScMemo(int kind, bool ea)
        {
            sScNoUntil[kind] = !ea && SwOn(kSwSpawnCapMemo) ? SimClock.ElapsedTime(TimeUnit.Minutes) + kScMemoMin : 0f;
            return ea;
        }
    }
}

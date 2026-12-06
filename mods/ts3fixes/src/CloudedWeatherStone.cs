using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Gameplay.UI;

namespace Ts3Fixes
{
    // docs/370 §63 kCloudedWeatherStone (default off, needs cloudedborn): EA's WeatherStone.TrySpawnWeatherStone draws a random
    // community lot (not a port) and places the stone near it with FindGoodLocation. A born lot answers with terrain only, so the
    // spot would differ and the stone would sit by a lot that never pages in. When a candidate lot is out, this runs EA's loop
    // with one change: each drawn lot pages in (only that lot) before its spot is searched. EA's draws, EA's placement call, EA's
    // retry count; random-equal (Rodney 2026-12-05). No candidate out: EA's body unchanged. Community lots only (no household).
    public static partial class Fixes
    {
        static int sCbStonePaged, sCbStonePlaced;

        static bool CbStoneOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedWeatherStone && CbCount() > 0; }

        static void ApplyCloudedWeatherStone()
        {
            Patch(typeof(WeatherStone), "TrySpawnWeatherStone", Type.EmptyTypes, typeof(CbStoneHook), "SpawnHook", "SpawnOrig");
        }

        // true = handled here; false = EA's body runs (guards fail, no candidate out, or a reflection miss)
        static bool CbStoneSpawn()
        {
            WeatherStone live = WeatherStone.Instance;
            if (!WeatherStone.ShouldSpawn || GameUtils.IsAnyTravelBasedWorld() || Responder.Instance.TutorialModel.IsTutorialRunning() || (live != null && !live.HasBeenDestroyed)) return false;
            FieldInfo inst = typeof(WeatherStone).GetField("sInstance", BindingFlags.NonPublic | BindingFlags.Static);
            if (inst == null) return false;
            List<Lot> list = new List<Lot>();
            bool anyOut = false;
            foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
                if (l.IsCommunityLot && l.CommercialLotSubType != CommercialLotSubType.kEP10_Port) { list.Add(l); anyOut |= CbIndex(l.LotId) >= 0; }
            if (!anyOut) return false;
            WeatherStone s = GlobalFunctions.CreateObjectOutOfWorld("WeatherStone", ProductVersion.EP8) as WeatherStone;
            inst.SetValue(null, s);
            bool placed = false;
            for (int tries = 10; !placed && list.Count > 0 && tries > 0; tries--)
            {
                Lot lot = RandomUtil.GetRandomObjectFromList(list);
                if (CbIndex(lot.LotId) >= 0 && CbPageIn(lot.LotId, "weather stone")) sCbStonePaged++;
                Vector3 pos = lot.Position, fwd = lot.ForwardVector;
                FindGoodLocationBooleans c = FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.LocatorMustBeOnGrassDirtOrSand | FindGoodLocationBooleans.AllowOnSlopes;
                if (s != null && GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(pos, c), out pos, out fwd))
                {
                    Vector3 dir = (pos - lot.Position).Normalize();
                    if (dir == Vector3.Zero) dir = fwd;
                    s.SetPosition(pos);
                    s.SetForward(dir);
                    s.AddToWorld();
                    placed = true;
                    sCbStonePlaced++;
                    DiagLine("cloudedborn: weather stone lot=0x" + lot.LotId.ToString("X16") + " paged " + sCbStonePaged + " placed " + sCbStonePlaced);
                    break;
                }
                list.Remove(lot);
            }
            if (!placed)
            {
                if (s != null) s.Destroy();
                inst.SetValue(null, null);
            }
            return true;
        }

        public class CbStoneHook
        {
            public static void SpawnHook()
            {
                bool done = false;
                try { done = CbStoneOn() && CbStoneSpawn(); }
                catch (Exception x) { DiagLine("cloudedborn: weather stone threw " + x.GetType().Name + ": " + x.Message); done = WeatherStone.Instance != null; }
                if (!done) SpawnOrig();
                try { CbKeepLate(WeatherStone.Instance); } catch (Exception) { }   // a stone placed on a lot whose check is pending
            }
            public static void SpawnOrig() { } // receives WeatherStone.TrySpawnWeatherStone's original body
        }
    }
}

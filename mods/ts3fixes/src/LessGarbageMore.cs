using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lessgarbagemore (docs/12587, on): the next places of the [GcWho] list (docs/12585) after lessgarbage (docs/12586). Same results, less memory thrown away.
    //   sleepy check: EA builds an array of 11 moodlet names at each question whether a coffee moodlet keeps a Sim awake. One kept array.
    //   conversation moods: three tables keyed by CommodityTypes compare through boxed values. They get a comparer that does not box (as docs/625 does for three
    //   other enums), with EA's own hash, so the order and the answers stay.
    //   doors (Batch591Logic.cs): doorprivacynull reads a yes/no field of every lot on every lot tick, which boxes it. A lot without a privacy handler goes straight to EA's method.
    //   idle (BridgeGuard.cs): the yes/no field is read only when a link of the bridge can be a bad one at all.
    // Counters: [120727] would (off) / [120728] sleepy checks / [120729] tables given the comparer / [120730] doors straight to EA / [120731] idles without the field / [120732] errors.
    public static partial class Fixes
    {
        const int kLmSlot = 120727;
        static readonly BuffNames[] sLmAwake = { BuffNames.OrganicSlappucinoBuzz, BuffNames.OrganicOldJoeBuzz, BuffNames.OrganicMidnightMudBuzz, BuffNames.OrganicKonaLiftBuzz, BuffNames.OrganicCatCreationBuzz, BuffNames.Buzzed, BuffNames.Pumped, BuffNames.HadANiceNap, BuffNames.WideAwake, BuffNames.HerbGinseng, BuffNames.LiquidEnergy };
        static bool sLmAsEa;     // the harness check asks for EA's own answer
        static FieldInfo[] sLmTables, sLmCmp;
        static object[] sLmEaCmp;

        sealed class LmTypes : IEqualityComparer<CommodityTypes>
        {
            public bool Equals(CommodityTypes x, CommodityTypes y) { return x == y; }
            public int GetHashCode(CommodityTypes v) { return ((short)v).GetHashCode(); }
        }
        static readonly LmTypes sLmTypes = new LmTypes();

        static void ApplyLessGarbageMore()
        {
            Patch(typeof(Sim), "HasBuffsToPreventSleepiness", Type.EmptyTypes, typeof(LmAwakeHook), "AwakeHook", "AwakeOrig");
            const BindingFlags f = BindingFlags.Static | BindingFlags.NonPublic;
            sLmTables = new FieldInfo[] { typeof(CommodityData).GetField("sData", f), typeof(CommodityData).GetField("sMin", f), typeof(CommodityData).GetField("sMax", f) };
            sLmCmp = new FieldInfo[3];
            sLmEaCmp = new object[3];
            for (int i = 0; i < 3; i++) if (sLmTables[i] != null) sLmCmp[i] = sLmTables[i].FieldType.GetField("hcp", BindingFlags.Instance | BindingFlags.NonPublic);
            World.OnWorldLoadFinishedEventHandler += delegate { LmTables(); };
        }

        // EA's comparer out and ours in, or back: both give every key the same hash, so the filled tables stay valid.
        static void LmTables()
        {
            int[] c = PatchCounters();
            try
            {
                bool on = ShortcutOn("lessgarbagemore") && !sLmAsEa;
                for (int i = 0; i < 3; i++)
                {
                    object d = sLmCmp[i] == null ? null : sLmTables[i].GetValue(null);
                    if (d == null) continue;
                    object now = sLmCmp[i].GetValue(d);
                    if (on && !ReferenceEquals(now, sLmTypes) && now != null && now.GetType().Name == "DefaultComparer") { sLmEaCmp[i] = now; sLmCmp[i].SetValue(d, sLmTypes); c[kLmSlot + 2]++; }
                    else if (!on && ReferenceEquals(now, sLmTypes) && sLmEaCmp[i] != null) sLmCmp[i].SetValue(d, sLmEaCmp[i]);
                }
            }
            catch (Exception) { c[kLmSlot + 5]++; }
        }

        static bool LmOn()
        {
            if (sLmAsEa) return false;
            if (ShortcutOn("lessgarbagemore")) return true;
            PatchCounters()[kLmSlot]++;
            return false;
        }

        // true = no link of this chain can be disposed or busy, so BgCheck has nothing to do (BgDoomed's own first test)
        static bool LmBridgeFine(BridgeOrigin b)
        {
            for (; b != null; b = b.PreviousOrigin) if (b.StateMachineClient != null && !b.StateMachineClient.HandleEventsAsynchronously) return false;
            return true;
        }

        public class LmAwakeHook
        {
            public bool AwakeHook()
            {
                if (!LmOn()) return AwakeOrig();
                Sim me = (Sim)(object)this;
                PatchCounters()[kLmSlot + 1]++;
                return me.BuffManager.HasAnyElement(sLmAwake);
            }
            public bool AwakeOrig() { return false; } // receives Sim.HasBuffsToPreventSleepiness
        }
    }
}

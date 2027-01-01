using System;
using System.Reflection;

namespace Ts3Fixes
{
    // docs/2300: ts3native [TuneCache] refuses the first question for the tuning cache, which is TuningControl's: its part of the cache gives
    // wrong values. EA keeps that answer for the whole session, so the game is made to ask again here, while TuningControl reads the XML
    // (that is what runs our static constructor). Interaction tuning, wish parts and wish trees are read later and use the cache.
    public static partial class Fixes
    {
        public static void TuneCacheAsk()
        {
            object cache = AppDomain.CurrentDomain.GetData("CacheManager");
            FieldInfo asked = cache == null ? null : cache.GetType().GetField("mIsCacheVerified", BindingFlags.Instance | BindingFlags.NonPublic);
            if (asked == null) return;
            asked.SetValue(cache, false);
            // no: the cache belonged to other mods. It is empty now and has the new signature, so the next question gets a yes and this start fills it
            if (!Sims3.SimIFace.CacheManager.IsCachingEnabled) asked.SetValue(cache, false);
        }
    }
}

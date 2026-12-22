using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // relicsetbonus (tuning kRelicSetBonus, ON by default, restores EA intent; docs/5902 section 1).
    //
    // [verified, decompiled CollectableRelic] A room that holds every piece of a relic collection gets a broadcaster on one of
    // the pieces; it gives each Sim in the room the Wondrous Collection moodlet (repeated every 10 sim minutes, no end time).
    // EA checks the set again only in OnHandToolPickup / OnHandToolPlacement. A piece that a Sim takes (PickupRelic, a
    // PutInInventory interaction) or that is destroyed another way leaves the broadcaster running on its own piece: the room
    // keeps the bonus of a complete collection for good, across saves.
    // Fix: each time the broadcaster is about to give the moodlet, count the set in its room, by EA's rule (one of each piece).
    // Incomplete: EA's StopBroadcasterInRoom (which takes the moodlet back through EA's exit callback), then EA's
    // StartBroadcasterIfNecessary, so another complete set in the room still counts. Complete: EA's body.
    //
    // Counters: [49020] would (switch off, moodlet given for an incomplete set), [49021] fixed, [49022] errors (EA's body ran).
    public static partial class Fixes
    {
        const int kRsbWould = 49020, kRsbFixed = 49021, kRsbErrors = 49022;
        const BindingFlags kRsbAll = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
        static readonly MethodInfo sRsbStop = typeof(CollectableRelic).GetMethod("StopBroadcasterInRoom", kRsbAll, null, new Type[] { typeof(Lot), typeof(int) }, null);
        static readonly MethodInfo sRsbStart = typeof(CollectableRelic).GetMethod("StartBroadcasterIfNecessary", kRsbAll, null, new Type[0], null);

        static void ApplyRelicSetBonus()
        {
            if (!ShortcutOn("relicsetbonus")) return;
            if (sRsbStop == null || sRsbStart == null) { AppliedLog().Add("tuned: kRelicSetBonus on: CollectableRelic's broadcaster methods MISSING"); return; }
            Patch(typeof(CollectableRelic), "OnEnteredRoomWithCompleteCollection", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(RsbHook), "EnterHook", "EnterOrig");
        }

        // Pure (also used by the check): is the set incomplete? pieces: the kinds of this collection in the room; seen: the
        // broadcasting piece itself was among them (if not, the room list is not to be trusted and EA's answer stands).
        internal static bool RsbIncomplete(ICollection<uint> pieces, bool seen, int needed) { return seen && needed > 0 && pieces.Count < needed; }

        static bool RsbStale(CollectableRelic r)
        {
            RelicCollectionData data;
            if (r == null || r.LotCurrent == null || !Relic.sCollectionToRelicDataMap.TryGetValue((uint)r.CollectionType, out data)) return false;
            List<uint> pieces = new List<uint>();
            bool seen = false;
            foreach (CollectableRelic o in r.LotCurrent.GetObjectsInRoom<CollectableRelic>(r.RoomId))
            {
                if (o == r) seen = true;
                if (o.CollectionType == r.CollectionType && !pieces.Contains((uint)o.RelicGuid)) pieces.Add((uint)o.RelicGuid);
            }
            return RsbIncomplete(pieces, seen, data.Relics.Count);
        }

        public class RsbHook
        {
            public static void EnterHook(Sim s, ReactionBroadcaster broadcaster)
            {
                int[] c = PatchCounters();
                bool ended = false;
                try
                {
                    CollectableRelic r = broadcaster.BroadcastingObject as CollectableRelic;
                    if (RsbStale(r))
                    {
                        if (!ShortcutOn("relicsetbonus")) c[kRsbWould]++;  // switch flipped off after load
                        else
                        {
                            sRsbStop.Invoke(null, new object[] { r.LotCurrent, r.RoomId });
                            ended = broadcaster.BroadcastingObject == null;  // disposed: EA's PulseSims ends on that
                            if (ended) { c[kRsbFixed]++; sRsbStart.Invoke(r, null); }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRsbErrors]++; }
                if (!ended) EnterOrig(s, broadcaster);
            }
            public static void EnterOrig(Sim s, ReactionBroadcaster broadcaster) { }  // receives EA's body
        }

        // RelicSetBonusCheck run|result (read-only). result: one line, also logged.
        public static object RelicSetBonusCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "relicsetbonus result (switch " + (ShortcutOn("relicsetbonus") ? "on" : "off") + "): would " + kRsbWould + "=" + c[kRsbWould]
                    + ", fixed " + kRsbFixed + "=" + c[kRsbFixed] + ", errors " + kRsbErrors + "=" + c[kRsbErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "relicsetbonus <run|result>";
            uint[] two = { 1, 2 };
            bool rows = RsbIncomplete(two, true, 3) && !RsbIncomplete(two, true, 2) && !RsbIncomplete(two, false, 3) && !RsbIncomplete(two, true, 0);
            int swaps = EpSwapCount(typeof(RsbHook));
            return "relicsetbonus check: rows=" + rows + "; swaps=" + swaps + "/1; verdict: " + (rows && swaps == 1 ? "OK" : "UNEXPECTED");
        }
    }
}

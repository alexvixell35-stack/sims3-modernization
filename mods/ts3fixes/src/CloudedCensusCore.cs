using System.Collections.Generic;

namespace Ts3Fixes
{
    // Pure census rules behind CloudedCensus.cs (docs/370, test audit docs/393 gap 4): the lot facts the shell reads from the game
    // fold into CloudedCore.LotFacts here, the per-lot pins and the census totals. No game types; tools/selftest/cloudedcensusflags.
    public static class CloudedCensusCore
    {
        public static int B(bool b) { return b ? CloudedCore.kYes : CloudedCore.kNo; }

        // rule 1: the active lot, or the lot the game is switching to (ActiveLotPending), is must-load
        public static int ActiveLot(bool isActive, bool isPending) { return B(isActive || isPending); }
        // a Sim walk that threw leaves the fact unknown (Decide stops at unknown: must-load), never "no"
        public static int SimRefers(bool refsKnown, bool refers) { return refsKnown ? B(refers) : CloudedCore.kUnknown; }
        public static int Purchasable(bool community, bool purchasableType) { return B(community && purchasableType); }
        public static int Untagged(bool residentialType, bool commercialUndefined) { return B(!residentialType && commercialUndefined); }
        // tomb rooms (TombRoomMarker objects) or apartment slots / public-room shells
        public static int TombOrShell(bool tombMarker, bool aptSlots) { return B(tombMarker || aptSlots); }

        // the object walk goes on after the first pin only when every pin is collected (the mark)
        public static bool ScanOn(CloudedCore.LotFacts f, bool allPins) { return f.PinnedObject == null || allPins; }
        // first pin decides (PinnedObject); with allPins every distinct key is listed once
        public static void NotePin(CloudedCore.LotFacts f, string pin, string key, bool allPins)
        {
            if (pin == null) return;
            if (f.PinnedObject == null) f.PinnedObject = pin;
            if (!allPins) return;
            if (f.Pins == null) f.Pins = new List<string>();
            if (f.Pins.IndexOf(key) < 0) f.Pins.Add(key);
        }

        // census totals; c = the patch counters (1975 cloudable lots, 1976 objects, 1977 cloudable objects, 1978 unknown), may be null
        public sealed class Tally
        {
            public int Cloudable, Objects, CloudObjects, Vacant, VacantObjects;
            public readonly int[] ByReason = new int[CloudedCore.kReasonCount];
            public void Add(int r, bool vacantLater, int objects, int[] c)
            {
                if (vacantLater) { Vacant++; VacantObjects += objects; }
                ByReason[r]++;
                if (r == CloudedCore.kUnknownFact && c != null) c[1978]++;
                if (objects > 0) { Objects += objects; if (c != null) c[1976] += objects; }
                if (r == CloudedCore.kCloudable) { Cloudable++; CloudObjects += objects; if (c != null) { c[1975]++; c[1977] += objects; } }
            }
            public string Mix()
            {
                string mix = "";
                for (int i = 0; i < ByReason.Length; i++) if (ByReason[i] > 0) mix += (mix.Length > 0 ? ", " : "") + CloudedCore.Name(i) + " " + ByReason[i];
                return mix;
            }
        }
    }
}

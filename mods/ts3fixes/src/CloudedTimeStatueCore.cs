namespace Ts3Fixes
{
    // docs/370 §72 kCloudedTimeStatue: pure rules of the time-statue hold (no game types; tools/selftest/cloudedtimestatue compiles it).
    // A future-world lot whose only extra pin is a time statue is born with the statue's types in its skip-list row (ext bits 8-12,
    // only on rows without the descendant pick record, whose cost uses those bits). The arrival pass (CauseEffectService.BuildTimeStatues)
    // buffs each record holder from the row; the statue object itself is built at page-in with the holder the pass used.
    public static class CloudedTimeStatueCore
    {
        public const string kPinPickLot = "time statue on a descendant-pick lot (row bits taken by the cost)";
        public const string kPinUsed = "time statue used by a household, selected or unknown-scope Sim";
        public const int kMaxType = 5;                 // TimeStatueType TimeKeeper 1 .. Trendsetter 5 (0 Undefined, 6 Count)
        public const int kMaskShift = 8;
        public const uint kMaskBits = 0x1Fu << kMaskShift;
        public const uint kRowPick = 0x20;             // = CloudedWorldTypes.kRowPick (selftest checks both)

        public static uint TypeBit(int type) { return type >= 1 && type <= kMaxType ? 1u << (type - 1) : 0u; }

        // ext word bits for a mark mask (types held on the lot)
        public static uint Row(uint mask) { return (mask & 0x1Fu) << kMaskShift; }

        // the types a born row holds; 0 for an unread row (~0) or a pick row (bits 8-31 are its cost there)
        public static uint RowMask(uint ext)
        {
            if ((ext & kRowPick) != 0) return 0;   // an unread row (~0) has the pick bit too
            return (ext & kMaskBits) >> kMaskShift;
        }

        // mark: null = the statue pin is lifted (the type goes into the row), else the reason the pin stays
        public static string Pin(bool pickLot, int type, bool controlledUsing)
        {
            if (controlledUsing) return kPinUsed;
            if (pickLot) return kPinPickLot;
            return TypeBit(type) == 0 ? "time statue of unknown type " + type : null;
        }

        // EA's BuildStatue branch: no create task pending and another Sim than the one shown = build (create); else re-add the proxy
        public static bool Create(bool createPending, ulong holder, ulong represented) { return !createPending && holder != represented; }

        // page-in replay of the arrival pass on one live statue: only when the pass (or the load, when no pass runs) left the lot born,
        // the holder is known, and the statue has neither a sculpture nor a create pending (EA's pass already handled it otherwise)
        public static bool Replay(bool on, bool future, bool known, ulong holder, bool hasSculpture, bool createPending)
        {
            return on && future && known && holder != 0 && !hasSculpture && !createPending;
        }

        // proxy interactions (StatueInteractionProxy) a sculpture has in vanilla: EA adds one per BuildStatue call of this world
        // (CreateStatue at the first, the re-add branch at each later one) and none on a load. A replay leaves one per pass that ran
        // this world (none on a reload, or before the arrival pass, which then adds its own)
        public static int ProxiesAfterReplay(int passes) { return passes < 0 ? 0 : passes; }

        // a held lot pages in when a type it shows changes holder: vanilla keeps showing the holder of the last pass until the next one
        public static bool PageInOnChange(bool known, ulong last, ulong now) { return known && last != now; }
    }
}

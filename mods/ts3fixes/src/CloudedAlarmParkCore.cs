namespace Ts3Fixes
{
    // Pure rules behind CloudedAlarmPark.cs (docs/376 §11.2 GC-9, test audit docs/393 gap 4). Household / selected / unknown:
    // a Sim target is never local (never parked, never fired by the catch-up).
    public static class CloudedAlarmParkCore
    {
        // the callback's object is the owner, one of its components (resolved by the shell) or another object on the same lot
        public static bool TargetLocal(bool isObject, bool isSim, bool isOwner, bool lotKnown, Lazy sameLot)
        {
            if (!isObject || isSim) return false;
            return isOwner || (lotKnown && sameLot());
        }

        // before the IL walk: null = go on; else why the callback reaches outside
        public static string Pre(bool hasCallback, bool hasTarget)
        {
            if (!hasCallback) return "no callback";
            if (!hasTarget) return "static callback";
            return null;
        }
        // AlarmRead: +1 local (null), -1 out, 0 = walk the IL (kWalk)
        public const string kWalk = "walk";
        public static string ReadVerdict(int read) { return read > 0 ? null : read < 0 ? "read reaches outside" : kWalk; }

        // IL opcode -> member-reference kind the walk follows (null = not followed)
        public static string OpKind(int op)
        {
            return op == 0x28 || op == 0x6F || op == 0x73 ? "call" : op == 0xFE06 || op == 0xFE07 ? "ftn" : op == 0x80 || op == 0x7F ? "stsfld" : null;
        }

        public delegate bool Lazy();
        // catch-up: fire once only with the switch on, a callback, a local target and code that stays on the lot
        public static bool Once(bool on, bool hasCallback, bool targetLocal, Lazy reachLocal)
        {
            return on && hasCallback && targetLocal && reachLocal();
        }
    }
}

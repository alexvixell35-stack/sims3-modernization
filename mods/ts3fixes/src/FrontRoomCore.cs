namespace Ts3Fixes
{
    // Game-independent rules of frontroomonce (FrontRoom.cs, docs/737). Offline selftest: tools/selftest/frontroomonce.
    public static class FrontRoomCore
    {
        public delegate uint RoomSize(int room);
        public delegate int[] RoomLinks(int room);

        public const int kOutside = 36863;

        // The walk Lot.ValidateRoomForFrontDoor makes from the door's room: rooms are popped from a stack until `cap` tile
        // quadrants are summed; a linked room (not outside, not room 0) is pushed when it is not yet in the visited table.
        // once = false is the game's order: a room enters the table when it is popped, so a room linked from two rooms still
        // on the stack is pushed, popped and summed twice, and each push counts as a connected room. once = true marks a
        // room when it is pushed (EA's table check meant each room once). total: quadrants summed; first: the door room's
        // own size; connected: rooms pushed after the first. maxSteps bounds the walk (the game's has no bound but cap).
        public static void Walk(int start, RoomSize size, RoomLinks links, uint cap, bool once, int maxSteps,
            out uint total, out uint first, out int connected, out int twice)
        {
            total = 0; first = 0; connected = 0; twice = 0;
            System.Collections.Generic.Dictionary<int, bool> seen = new System.Collections.Generic.Dictionary<int, bool>();
            System.Collections.Generic.Dictionary<int, bool> popped = new System.Collections.Generic.Dictionary<int, bool>();
            System.Collections.Generic.Stack<int> stack = new System.Collections.Generic.Stack<int>();
            stack.Push(start);
            if (once) seen[start] = true;
            int steps = 0;
            while (total < cap && stack.Count > 0 && steps++ < maxSteps)
            {
                int r = stack.Pop();
                if (popped.ContainsKey(r)) twice++;
                popped[r] = true;
                uint sz = size(r);
                total += sz;
                if (connected == 0) first = sz;
                if (!once) seen[r] = true;
                int[] l = links(r);
                for (int i = 0; l != null && i < l.Length; i++)
                {
                    int n = l[i];
                    if (n == kOutside || n == 0 || seen.ContainsKey(n)) continue;
                    if (once) seen[n] = true;
                    connected++;
                    stack.Push(n);
                }
            }
        }

        // The score the game gives a door's room from that walk (lower = better front door); float.MaxValue = not a front
        // room. The weights are the game's tunables (Lot.kFrontRoom*), passed in.
        public static float Score(uint total, uint first, int connected, uint minTotal, uint minConnected, float wFirst, float wTotal,
            float wConnected, float desiredFirst, uint desiredTotal, float desiredConnected, float suitability)
        {
            float sum = wFirst + wTotal + wConnected;
            if (sum == 0f) return 0f;
            if (total < minTotal || connected < minConnected) return float.MaxValue;
            float a = desiredFirst != 0f ? System.Math.Min(first / desiredFirst, 1f) * wFirst : 0f;
            float b = desiredTotal != 0 ? System.Math.Min((float)total / desiredTotal, 1f) * wTotal : 0f;
            float c = desiredConnected != 0f ? System.Math.Min(connected / desiredConnected, 1f) * wConnected : 0f;
            return -suitability + (1f - (a + b + c) / sum) * (2f * suitability);
        }

        public const int kGame = 0, kGo = 1, kWould = 2, kExempt = 3;

        // Off = the game's value (compare counts only); the player's household lot needs the household switch.
        public static int Decide(bool on, bool hhOn, bool householdLot)
        {
            if (!on) return kWould;
            if (householdLot && !hhOn) return kExempt;
            return kGo;
        }
    }
}
// mutant: ["room still pushed twice","if (once) seen[n] = true;",""]
// mutant: ["outside counted as a room","if (n == kOutside || n == 0 || seen.ContainsKey(n)) continue;","if (n == 0 || seen.ContainsKey(n)) continue;"]
// mutant: ["small front room accepted","if (total < minTotal || connected < minConnected) return float.MaxValue;",""]
// mutant: ["household lot without the hh switch","if (householdLot && !hhOn) return kExempt;",""]
// mutant: ["off still acts","if (!on) return kWould;",""]

using System;

namespace Ts3Fixes
{
    // jazzparamremap (docs/2211): the game-independent part. EA code sets these animation (jazz) parameters by a name
    // the named state machine does not define (FNV-32 of the name checked against every JAZZ resource of the installed
    // game, 2026-12-19), so the engine drops the value and the state machine keeps the parameter's default. The state
    // machine defines the parameter under the name in the third column; the sibling interactions of the same object
    // use that name, or its default value is one of the values the code sets.
    public static class JazzParamRemapCore
    {
        // state machine, parameter EA sets (in no state machine), parameter the state machine defines (docs/2211 §2).
        public static readonly string[,] kPairs = new string[,]
        {
            // PoolTable.PerformForTips: the trick's success roll. PracticeTrickShot and the trick-shot interaction set
            // "trick shot success"; its default is yes, so a failed trick for tips plays the success animation.
            { "PoolTableTricks", "TrickSuccess", "trick shot success" },
            // PetStone.Play: where the pet rock sits (SurfaceHeight enum). The machine's height parameter is
            // PetStoneHeight, default Counter, so a rock in the inventory or on the floor gets the counter animation.
            { "PetStone", "SurfaceHeight", "PetStoneHeight" },
        };

        // The parameter name to send: the defined name for a listed (machine, name) pair when on, else EA's name.
        public static string Pick(bool on, string machine, string param)
        {
            if (!on || machine == null || param == null) return param;
            for (int i = 0; i < kPairs.GetLength(0); i++)
            {
                if (string.Equals(kPairs[i, 1], param, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(kPairs[i, 0], machine, StringComparison.OrdinalIgnoreCase))
                    return kPairs[i, 2];
            }
            return param;
        }
    }
}

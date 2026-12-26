using System;

namespace Ts3Fixes
{
    // The dice of Genetics.InheritWings, shared by wingshapeinherit (docs/6402) and wingcolorseed (docs/6504). This file is the same, byte
    // for byte, on both branches, so they merge in any order. Passes the rolls on. First: the mutation roll, -1 when none was made
    // (no fairy parent). noMutation: that roll never hits. Dice can be changed for others by a hook further in: First still sees the roll.
    public static partial class Fixes
    {
        internal sealed class WingDice : Random
        {
            public Random Dice;
            readonly bool mNoMutation;
            public double First = -1.0;
            public WingDice(Random dice, bool noMutation) : base(0) { Dice = dice; mNoMutation = noMutation; }
            public override double NextDouble()
            {
                double d = Dice.NextDouble();
                if (First >= 0.0) return d;
                First = d;
                return mNoMutation ? 0.9999999 : d;
            }
            public override int Next() { return Dice.Next(); }
            public override int Next(int max) { return Dice.Next(max); }
            public override int Next(int min, int max) { return Dice.Next(min, max); }
        }
    }
}

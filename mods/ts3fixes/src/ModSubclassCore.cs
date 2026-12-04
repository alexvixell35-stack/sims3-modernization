using System;

namespace Ts3Fixes
{
    // Pure rule of the by-name interaction checks (docs/948 §2). Several fixes recognise an EA interaction by its class name
    // because the class is private or internal (Toilet+UseToilet, Bed EnterRelaxing, StrayGoToLot). A mod that replaces the
    // interaction with its own subclass (NRaas Shooless UseToiletEx, Woohooer EnterRelaxingEx, GoHere StrayGoToLotEx) then
    // does not match. Match answers: kNone, kSelf (the class itself has the name, as before) or kSub (a base class from an EA
    // assembly has it: a mod's subclass). A base class of the same name from a non-EA assembly is not EA's and never matches.
    public static class ModSubclassCore
    {
        public const int kNone = 0, kSelf = 1, kSub = 2;
        const int kMaxDepth = 16;  // interaction chains are 3-6 deep; bounds the walk on a broken type

        public delegate bool EaTest(Type t);

        public static int Match(Type t, string name, EaTest isEa)
        {
            if (t == null || name == null) return kNone;
            if (t.Name == name) return kSelf;
            int depth = 0;
            for (Type b = t.BaseType; b != null && depth < kMaxDepth; b = b.BaseType, depth++)
                if (b.Name == name) return isEa != null && isEa(b) ? kSub : kNone;
            return kNone;
        }

        // EA's script assemblies (Sims3GameplaySystems, Sims3GameplayObjects, Sims3StoreObjects)
        public static bool IsEaAssemblyName(string asm)
        {
            return asm != null && (asm.StartsWith("Sims3Gameplay", StringComparison.Ordinal) || asm == "Sims3StoreObjects");
        }
    }
}

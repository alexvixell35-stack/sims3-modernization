using System;
using Ts3Fixes;

// "EA" classes: the test marks them EA through the EaTest delegate (their names start with "Ea" below)
class EaInteraction { }
class UseToilet : EaInteraction { }
class StrayGoToLot : EaInteraction { }
// a mod's subclasses
class UseToiletEx : UseToilet { }
class UseToiletEx2 : UseToiletEx { }
// a mod's own class that happens to share the EA name, and its subclass
class ModBase { }
namespace Other { class UseToilet : ModBase { } class Child : UseToilet { } }
// an EA subclass of an EA class (stays excluded from exact type tests), and a mod subclass of it
class EaUseToiletSpecial : UseToilet { }
class ModOfSpecial : EaUseToiletSpecial { }

// Offline self-check of ModSubclassCore (docs/948 §2).
static class ModSubclassTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }
    static bool IsEa(Type t) { return t == typeof(EaInteraction) || t == typeof(UseToilet) || t == typeof(StrayGoToLot) || t == typeof(EaUseToiletSpecial); }
    static bool DenyToilet(string n) { return n != null && n.IndexOf("UseToilet", StringComparison.Ordinal) >= 0 && n.IndexOf("Ex", StringComparison.Ordinal) < 0 && n.IndexOf("Special", StringComparison.Ordinal) < 0; }

    static void Main()
    {
        ModSubclassCore.EaTest ea = IsEa;
        Check(ModSubclassCore.Match(typeof(UseToilet), "UseToilet", ea) == ModSubclassCore.kSelf, "EA class itself: self (unchanged)");
        Check(ModSubclassCore.Match(typeof(UseToiletEx), "UseToilet", ea) == ModSubclassCore.kSub, "mod subclass: sub");
        Check(ModSubclassCore.Match(typeof(UseToiletEx2), "UseToilet", ea) == ModSubclassCore.kSub, "subclass of a subclass: sub");
        Check(ModSubclassCore.Match(typeof(UseToiletEx), "StrayGoToLot", ea) == ModSubclassCore.kNone, "other name: none");
        Check(ModSubclassCore.Match(typeof(Other.Child), "UseToilet", ea) == ModSubclassCore.kNone, "non-EA base of the same name: none");
        Check(ModSubclassCore.Match(typeof(Other.UseToilet), "UseToilet", ea) == ModSubclassCore.kSelf, "same-named class itself: self (as the old Name check)");
        Check(ModSubclassCore.Match(null, "UseToilet", ea) == ModSubclassCore.kNone, "null type");
        Check(ModSubclassCore.Match(typeof(UseToiletEx), "UseToilet", null) == ModSubclassCore.kNone, "no EA test: none");
        Check(ModSubclassCore.IsEaAssemblyName("Sims3GameplaySystems") && ModSubclassCore.IsEaAssemblyName("Sims3GameplayObjects")
            && ModSubclassCore.IsEaAssemblyName("Sims3StoreObjects"), "EA assemblies");
        Check(!ModSubclassCore.IsEaAssemblyName("NRaasShooless") && !ModSubclassCore.IsEaAssemblyName("NRaasWoohooer")
            && !ModSubclassCore.IsEaAssemblyName("Ts3Fixes") && !ModSubclassCore.IsEaAssemblyName(null), "mod assemblies are not EA");
        // exact type tests: t == typeof(ea)
        Check(ModSubclassCore.TypeMatch(typeof(UseToilet), typeof(UseToilet), ea) == ModSubclassCore.kSelf, "type: exact");
        Check(ModSubclassCore.TypeMatch(typeof(UseToiletEx), typeof(UseToilet), ea) == ModSubclassCore.kSub, "type: mod subclass");
        Check(ModSubclassCore.TypeMatch(typeof(EaUseToiletSpecial), typeof(UseToilet), ea) == ModSubclassCore.kNone, "type: EA subclass stays excluded");
        Check(ModSubclassCore.TypeMatch(typeof(ModOfSpecial), typeof(UseToilet), ea) == ModSubclassCore.kSub, "type: mod subclass of an EA subclass");
        Check(ModSubclassCore.TypeMatch(typeof(StrayGoToLot), typeof(UseToilet), ea) == ModSubclassCore.kNone, "type: unrelated");
        Check(ModSubclassCore.TypeMatch(typeof(UseToiletEx), null, ea) == ModSubclassCore.kNone, "type: null EA type (not resolved)");
        // deny lists by name
        ModSubclassCore.NameTest deny = DenyToilet;
        Check(ModSubclassCore.DeniedOrSub(typeof(UseToilet), deny, ea) == ModSubclassCore.kSelf, "deny: EA name denied");
        Check(ModSubclassCore.DeniedOrSub(typeof(UseToiletEx2), deny, ea) == ModSubclassCore.kSub, "deny: mod subclass of a denied EA type denied");
        Check(ModSubclassCore.DeniedOrSub(typeof(EaUseToiletSpecial), deny, ea) == ModSubclassCore.kNone, "deny: an EA type not in the list stays allowed");
        Check(ModSubclassCore.DeniedOrSub(typeof(Other.Child), deny, ea) == ModSubclassCore.kNone, "deny: mod class over a non-EA base not denied by its base");
        Check(ModSubclassCore.DeniedOrSub(typeof(StrayGoToLot), deny, ea) == ModSubclassCore.kNone, "deny: allowed EA type");
        Console.WriteLine(sFails == 0 ? "modsubclass self-check: ok" : "modsubclass self-check: " + sFails + " failures");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

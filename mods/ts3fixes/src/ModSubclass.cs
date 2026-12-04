using System;

namespace Ts3Fixes
{
    // modsubclass (tuning kModSubclass, default off; docs/948 §2). Our by-name checks of private EA interactions
    // (ModSubclassCore) miss a mod's subclass of the same interaction, so two default-ON fixes silently skip it:
    //   woohoosnap   the Sim waiting in a bed for its WooHoo partner (EA EnterRelaxing; NRaas Woohooer: EnterRelaxingEx)
    //   facilityplan toilet lines (EA Toilet+UseToilet; NRaas Shooless: UseToiletEx)
    // With the switch on, those checks also accept the mod's subclass; off, they count what they would accept. The mod's
    // own Run is never changed or skipped; only our existing decision is made for its Sim as for an EA one.
    // strayleave (off by default) always accepts a subclass in its "already on a trip" test (NRaas GoHere StrayGoToLotEx):
    // that only makes the switch leave more strays alone, so it needs no switch.
    // Counters [6140] strayleave trips seen through a subclass, [6141] woohoosnap subclass accepted / [6142] would (off),
    // [6143] facilityplan subclass accepted / [6144] would (off). 6145-6179 spare (counter slots 6140-6179).
    public static partial class Fixes
    {
        static readonly ModSubclassCore.EaTest sMscIsEa = MscIsEa;

        static bool MscIsEa(Type t)
        {
            return t != null && ModSubclassCore.IsEaAssemblyName(t.Assembly.GetName().Name);
        }

        // the EA interaction by name, or a mod's subclass of it (always; for tests that only make a fix more careful)
        static bool IaNamedOrSub(object ia, string name, int slot)
        {
            if (ia == null) return false;
            int m = ModSubclassCore.Match(ia.GetType(), name, sMscIsEa);
            if (m == ModSubclassCore.kSub) PatchCounters()[slot]++;
            return m != ModSubclassCore.kNone;
        }

        // the EA interaction by name; a mod's subclass of it only with modsubclass on (counted at onSlot, or onSlot + 1 when off)
        static bool IaNamedMod(object ia, string name, int onSlot)
        {
            if (ia == null) return false;
            int m = ModSubclassCore.Match(ia.GetType(), name, sMscIsEa);
            if (m != ModSubclassCore.kSub) return m == ModSubclassCore.kSelf;
            bool on = ShortcutOn("modsubclass");
            PatchCounters()[on ? onSlot : onSlot + 1]++;
            return on;
        }

        // agent read-back: Ts3Fixes.Fixes.ModSubclassCheck
        public static string ModSubclassCheck(string what)
        {
            int[] c = PatchCounters();
            return "modsubclass " + (ShortcutOn("modsubclass") ? "on" : "off") + ": strayleave trips via subclass 6140=" + c[6140]
                + ", woohoosnap accepted 6141=" + c[6141] + " would 6142=" + c[6142] + ", facilityplan accepted 6143=" + c[6143]
                + " would 6144=" + c[6144];
        }
    }
}

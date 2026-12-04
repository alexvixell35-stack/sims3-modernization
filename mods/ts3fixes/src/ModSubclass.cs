using System;
using System.Collections.Generic;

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
    // Sweep of every by-name / exact-type check in ts3fixes (docs/948 §2.1) routed the other confirmed sites here:
    //   always (they only make a fix skip more): unseen fallback and unseen boat deny lists also deny a mod's subclass of a
    //   denied EA interaction; objfailmemo leaves a subclass of DisposeOutside / EmptyTrash to trashoutsidefallback;
    //   residentspawnslot judges a Turnstile subclass by its own rules like EA's Turnstile.
    //   with modsubclass: sharelanes portal kinds (stairs, door, gate, ladder, spiral, pool ladder) and the ladder climb;
    //   stairflow portal kinds; unseenservice88 bar orders and bartender step; fridgeshare's put-leftovers-away short use.
    // Counters [6140] strayleave trips seen through a subclass, [6141] woohoosnap subclass accepted / [6142] would (off),
    // [6143] facilityplan subclass accepted / [6144] would (off), [6145] deny-list hits through a mod subclass,
    // [6146] objfailmemo / residentspawnslot subclass judged as its EA base, [6147]/[6148] sharelanes accepted / would,
    // [6149]/[6150] stairflow, [6151]/[6152] unseenservice88, [6153]/[6154] fridgeshare. 6155-6179 spare.
    public static partial class Fixes
    {
        static readonly ModSubclassCore.EaTest sMscIsEa = MscIsEa;

        static readonly Dictionary<Type, bool> sMscEa = new Dictionary<Type, bool>();

        static bool MscIsEa(Type t)
        {
            if (t == null) return false;
            bool ea;
            if (sMscEa.TryGetValue(t, out ea)) return ea;
            ea = ModSubclassCore.IsEaAssemblyName(t.Assembly.GetName().Name);
            if (sMscEa.Count >= 1024) sMscEa.Clear();
            sMscEa[t] = ea;
            return ea;
        }

        // `t == typeof(ea)`, and a mod's subclass of ea only with modsubclass on (counted at onSlot / onSlot + 1 when off)
        static bool TypeIsMod(Type t, Type ea, int onSlot)
        {
            int m = ModSubclassCore.TypeMatch(t, ea, sMscIsEa);
            if (m != ModSubclassCore.kSub) return m == ModSubclassCore.kSelf;
            bool on = ShortcutOn("modsubclass");
            PatchCounters()[on ? onSlot : onSlot + 1]++;
            return on;
        }

        // a deny list by type name that also denies a mod's subclass of a denied EA type (always: it only skips more) [6145]
        static bool DeniedOrSub(Type t, ModSubclassCore.NameTest denied)
        {
            int m = ModSubclassCore.DeniedOrSub(t, denied, sMscIsEa);
            if (m == ModSubclassCore.kSub) PatchCounters()[6145]++;
            return m != ModSubclassCore.kNone;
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
                + " would 6144=" + c[6144] + ", deny via subclass 6145=" + c[6145] + ", objfailmemo/turnstile 6146=" + c[6146]
                + ", sharelanes 6147=" + c[6147] + "/" + c[6148] + ", stairflow 6149=" + c[6149] + "/" + c[6150]
                + ", unseenservice88 6151=" + c[6151] + "/" + c[6152] + ", fridgeshare 6153=" + c[6153] + "/" + c[6154];
        }
    }
}

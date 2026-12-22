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
    // Counters [5820] strayleave trips seen through a subclass, [5821] woohoosnap subclass accepted / [5822] would (off),
    // [5823] facilityplan subclass accepted / [5824] would (off), [5825] deny-list hits through a mod subclass,
    // [5826] objfailmemo / residentspawnslot subclass judged as its EA base, [5827]/[5828] sharelanes accepted / would,
    // [5829]/[5830] stairflow, [5831]/[5832] unseenservice88, [5833]/[5834] fridgeshare. 5835-5859 spare.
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

        // a deny list by type name that also denies a mod's subclass of a denied EA type (always: it only skips more) [5825]
        static bool DeniedOrSub(Type t, ModSubclassCore.NameTest denied)
        {
            int m = ModSubclassCore.DeniedOrSub(t, denied, sMscIsEa);
            if (m == ModSubclassCore.kSub) PatchCounters()[5825]++;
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
            return "modsubclass " + (ShortcutOn("modsubclass") ? "on" : "off") + ": strayleave trips via subclass 5820=" + c[5820]
                + ", woohoosnap accepted 5821=" + c[5821] + " would 5822=" + c[5822] + ", facilityplan accepted 5823=" + c[5823]
                + " would 5824=" + c[5824] + ", deny via subclass 5825=" + c[5825] + ", objfailmemo/turnstile 5826=" + c[5826]
                + ", sharelanes 5827=" + c[5827] + "/" + c[5828] + ", stairflow 5829=" + c[5829] + "/" + c[5830]
                + ", unseenservice88 5831=" + c[5831] + "/" + c[5832] + ", fridgeshare 5833=" + c[5833] + "/" + c[5834];
        }
    }
}

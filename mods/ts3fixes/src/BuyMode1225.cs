using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Moving things in Buy mode (docs/12495). No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   barndoorproxy  [120321-120323] ON: the upstairs half of a two-storey barn door goes when the door is put down elsewhere or sold.
    //     EA: BarnDoorHelper.DestroyProxyObject destroys the half only when it HAS been destroyed, and forgets it either way.
    //     Picking the door up changes nothing here (EA clears there), so a move cancelled with Esc keeps its upstairs half.
    //   phoneslotreg   [120324-120326] ON: a landline put down on a table gets calls again.
    //     EA: Phone.OnHandToolPickup takes the phone off PhoneService's list; only the placement on the ground puts it back.
    public static partial class Fixes
    {
        const int kBymDoor = 120321, kBymPhone = 120324;
        // doors picked up in this Buy mode with their upstairs half; empty after the mode and at world quit
        static readonly Dictionary<GameObject, GameObject> sBymHeld = new Dictionary<GameObject, GameObject>();
        static FieldInfo sBymService, sBymPhones;

        static void ApplyBuyMode1225()
        {
            Type r = typeof(GameObject).MakeByRefType();
            Patch(typeof(BarnDoorHelper), "SharedOnHandToolPlacement", new Type[] { typeof(GameObject), r }, typeof(BymDoorHook), "PlaceHook", "PlaceOrig");
            Patch(typeof(BarnDoorHelper), "SharedOnHandToolPickup", new Type[] { typeof(GameObject), r }, typeof(BymDoorHook), "PickupHook", "PickupOrig");
            Patch(typeof(BarnDoorHelper), "DestroyProxyObject", new Type[] { r }, typeof(BymDoorHook), "GoneHook", "GoneOrig");
            Patch(typeof(LotManager), "OnHandToolPlacementInSlot", new Type[] { typeof(object), typeof(World.HandToolEventArgs) }, typeof(BymSlotHook), "SlotHook", "SlotOrig");
            LotManager.ExitingBuildBuyMode += BymExit;
            World.OnWorldQuitEventHandler += delegate { sBymHeld.Clear(); };
        }

        static bool BymLive(GameObject g) { return g != null && !g.HasBeenDestroyed; }

        // true: the half was there and is destroyed (or would be: switch off)
        static bool BymDrop(ref GameObject half)
        {
            if (!BymLive(half) || GameStates.IsWorldShuttingDown) return false;  // a world that closes takes every object with it
            if (!ShortcutOn("barndoorproxy")) { PatchCounters()[kBymDoor]++; return false; }
            half.Destroy();
            half = null;
            PatchCounters()[kBymDoor + 1]++;
            return true;
        }

        // A door that went into the family inventory has no upstairs either. One that is back in its place keeps it.
        static void BymExit()
        {
            try
            {
                foreach (KeyValuePair<GameObject, GameObject> p in sBymHeld)
                {
                    GameObject half = p.Value;
                    if (!BymLive(half) || BymLive(p.Key) && p.Key.InWorld) continue;
                    BymDrop(ref half);  // the door's own reference then points to a destroyed object, which every caller tests for
                }
            }
            catch (Exception) { PatchCounters()[kBymDoor + 2]++; }
            sBymHeld.Clear();
        }

        public class BymDoorHook
        {
            // EA overwrites the reference with a new half: the old one goes first
            public static void PlaceHook(GameObject barnDoor, ref GameObject proxyObjectCreated)
            {
                try { BymDrop(ref proxyObjectCreated); if (barnDoor != null) sBymHeld.Remove(barnDoor); }
                catch (Exception) { PatchCounters()[kBymDoor + 2]++; }
                PlaceOrig(barnDoor, ref proxyObjectCreated);
            }
            public static void PlaceOrig(GameObject barnDoor, ref GameObject proxyObjectCreated) { }  // receives BarnDoorHelper.SharedOnHandToolPlacement

            public static void PickupHook(GameObject barnDoor, ref GameObject proxyObjectCreated)
            {
                if (ShortcutOn("barndoorproxy"))
                {
                    if (barnDoor != null && BymLive(proxyObjectCreated)) sBymHeld[barnDoor] = proxyObjectCreated;
                    return;  // the half and the reference stay until the door is put down, sold or put away
                }
                PickupOrig(barnDoor, ref proxyObjectCreated);
            }
            public static void PickupOrig(GameObject barnDoor, ref GameObject proxyObjectCreated) { }  // receives BarnDoorHelper.SharedOnHandToolPickup

            public static void GoneHook(ref GameObject proxyObjectCreated)
            {
                try { BymDrop(ref proxyObjectCreated); }
                catch (Exception) { PatchCounters()[kBymDoor + 2]++; }
                GoneOrig(ref proxyObjectCreated);
            }
            public static void GoneOrig(ref GameObject proxyObjectCreated) { }  // receives BarnDoorHelper.DestroyProxyObject
        }

        // Is the phone on the list PhoneService offers calls to?
        internal static bool BymListed(IPhone phone)
        {
            const BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            if (sBymService == null) sBymService = typeof(PhoneService).GetField("sPhoneService", all);
            if (sBymPhones == null) sBymPhones = typeof(PhoneService).GetField("mPhones", all);
            object service = sBymService.GetValue(null);
            return service == null || ((List<IPhone>)sBymPhones.GetValue(service)).Contains(phone);
        }

        public class BymSlotHook
        {
            public static void SlotHook(object sender, World.HandToolEventArgs args)
            {
                SlotOrig(sender, args);
                try
                {
                    PhoneHome phone = args == null ? null : GameObject.GetObject(args.ObjectId) as PhoneHome;
                    if (phone == null || phone.HasBeenDestroyed || BymListed(phone)) return;
                    if (!ShortcutOn("phoneslotreg")) { PatchCounters()[kBymPhone]++; return; }
                    PhoneService.RegisterPhone(phone);
                    PatchCounters()[kBymPhone + (BymListed(phone) ? 1 : 2)]++;
                }
                catch (Exception) { PatchCounters()[kBymPhone + 2]++; }
            }
            public static void SlotOrig(object sender, World.HandToolEventArgs args) { }  // receives LotManager.OnHandToolPlacementInSlot
        }

        // Harness checks: "result" gives one line (also to ts3native.log for the queue)
        public static object BarndoorproxyCheck(string what) { return BymCheck("barndoorproxy", kBymDoor); }
        public static object PhoneslotregCheck(string what) { return BymCheck("phoneslotreg", kBymPhone); }
        static object BymCheck(string sw, int would)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1] + ", errors " + (would + 2) + "=" + c[would + 2];
            DiagLine(line);
            return line;
        }
    }
}

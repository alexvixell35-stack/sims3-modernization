using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // smartapphand (tuning kSmartAppHand, ON by default, EA bug fix; docs/3600).
    //
    // [verified, decompiled PhoneSmart / Phone] PhoneSmart.CreateHandObject sets HandsetPickedUp; only RemoveHandObject clears
    // it. The 19 smartphone apps that take the hand object out (Phone.cs BrowseTheWeb, StreamVideo, UploadResume, BlogApp,
    // RepairPhone, Transmorgrifier, SimFinder, AskFollowersForHelpWithSchool, AskFollowersForMoreDonations, StudyWithPhone,
    // LookForTestAnswersPhone, MakeCheatSheetPhone, TakeSelfPhoto; Sim.cs TakeSelfPhotoWithA, TakeRomanticSelfPhotoWithA,
    // AnalyzeStatistics, NegotiateContract, GottaBlogAbout; Photograph's post-to-blog) call RemoveHandObject only at the end
    // of Run; none of their Cleanup methods does (Sim.ShowVideos is the one EA app that does, so EA meant it). A reset during
    // the app (ErrorTrap, a stuck-Sim reset, a route failure reset) runs Cleanup only, and a save during it stores the hand
    // object, whose PhoneSmart.OnLoad sets HandsetPickedUp again. From then on Phone.GetCallValidity answers LineBusy to every
    // incoming call (PhoneService.PlaceCallInternal aborts it as missed: boss, opportunity, party, random calls) and every
    // outgoing call fails (PlaceCall refuses a tied-up phone), until the player happens to finish another app.
    // Fix, one shared guard for all 19 (and any later app): CreateHandObject remembers the interaction that took the hand
    // object out (the owner's current interaction); RemoveHandObject forgets it. When the phone is asked whether it is free
    // (GetCallValidity for incoming calls, PhoneCell.RouteToPhone at the start of an outgoing call) and that interaction no
    // longer runs or waits in the owner's queue, EA's own RemoveHandObject puts the hand object away. At world load no
    // interaction survives, so a smartphone that still holds a hand object is put away the same way. A normal call on a
    // smartphone never makes a hand object (PlaceCall only sets HandsetPickedUp), so it is never touched. No Sim is moved.
    //
    // Counters: [35200] would (stale hand object seen, runtime switch off), [35201] put away at a call check,
    // [35202] put away at world load, [35203] errors. Check: SmartAppHandCheck below.
    public static partial class Fixes
    {
        const int kSahWould = 35200, kSahFixed = 35201, kSahLoad = 35202, kSahErrors = 35203;

        struct SahUse { public Sim Owner; public InteractionInstance Use; }
        static readonly Dictionary<PhoneSmart, SahUse> sSahUses = new Dictionary<PhoneSmart, SahUse>();

        static void ApplySmartAppHand()
        {
            if (!ShortcutOn("smartapphand")) return;
            Patch(typeof(PhoneSmart), "CreateHandObject", typeof(SahHook), "CreateHook", "CreateOrig");
            Patch(typeof(PhoneSmart), "RemoveHandObject", typeof(SahHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(Phone), "GetCallValidity", typeof(SahValidityHook), "ValidityHook", "ValidityOrig");
            Patch(typeof(PhoneCell), "RouteToPhone", typeof(SahRouteHook), "RouteHook", "RouteOrig");
        }

        // Pure (also used by the check): is the phone's hand object left over from an app that is gone?
        //   worldLoad: no interaction survives a load, so any hand object is left over.
        //   else: only a hand object an app took out (recorded) whose interaction no longer runs or waits.
        internal static bool SahStale(bool worldLoad, bool handObject, bool recorded, bool useLive)
        {
            if (worldLoad) return handObject;
            return recorded && !useLive;
        }

        static bool SahLive(SahUse u)
        {
            if (u.Owner == null || u.Use == null || u.Owner.HasBeenDestroyed || u.Owner.InteractionQueue == null) return false;
            return u.Owner.InteractionQueue.IsRunning(u.Use, true) || u.Owner.InteractionQueue.HasInteraction(u.Use);
        }

        // The call check: true when a left-over hand object was put away.
        internal static bool SahHeal(PhoneSmart p)
        {
            if (p == null || sSahUses.Count == 0) return false;
            int[] c = PatchCounters();
            try
            {
                SahUse u;
                if (!sSahUses.TryGetValue(p, out u)) return false;
                if (!SahStale(false, p.HandSet != null, true, SahLive(u))) return false;
                if (!ShortcutOn("smartapphand")) { c[kSahWould]++; return false; }
                p.RemoveHandObject();  // EA's own put-away; RemoveHook forgets the record
                sSahUses.Remove(p);
                c[kSahFixed]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSahErrors]++; }
            return false;
        }

        // Every smartphone the world holds: PhoneService's list plus the instantiated Sims' inventories.
        static List<PhoneSmart> SahPhones()
        {
            List<PhoneSmart> r = new List<PhoneSmart>();
            try
            {
                object service = sPhService == null ? null : sPhService.GetValue(null);
                List<IPhone> phones = service == null || sPhPhones == null ? null : sPhPhones.GetValue(service) as List<IPhone>;
                if (phones != null)
                    foreach (IPhone ip in phones) { PhoneSmart p = ip as PhoneSmart; if (p != null && !r.Contains(p)) r.Add(p); }
            }
            catch (Exception) { }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.Inventory == null) continue;
                foreach (PhoneSmart p in s.Inventory.FindAll<PhoneSmart>(false))
                    if (p != null && !r.Contains(p)) r.Add(p);
            }
            return r;
        }

        // World load finished (Instantiator).
        public static void SmartAppHandWorldLoad()
        {
            sSahUses.Clear();
            if (!Instantiator.kSmartAppHand) return;  // the hooks are in only when on at load; the sweep follows the same rule
            int[] c = PatchCounters();
            try
            {
                foreach (PhoneSmart p in SahPhones())
                {
                    try
                    {
                        if (p.HasBeenDestroyed || !SahStale(true, p.HandSet != null, false, false)) continue;
                        if (!ShortcutOn("smartapphand")) { c[kSahWould]++; continue; }
                        p.RemoveHandObject();
                        c[kSahLoad]++;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kSahErrors]++; }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSahErrors]++; }
        }

        public class SahHook
        {
            public IGameObject CreateHook()
            {
                IGameObject r = CreateOrig();
                try
                {
                    PhoneSmart p = (PhoneSmart)(object)this;
                    Sim owner = p.Owner as Sim;
                    SahUse u; u.Owner = owner; u.Use = owner == null ? null : owner.CurrentInteraction;
                    if (r != null && u.Use != null) sSahUses[p] = u;
                    else sSahUses.Remove(p);  // no app to wait for: never put away by the call check
                }
                catch (Exception) { PatchCounters()[kSahErrors]++; }
                return r;
            }
            public IGameObject CreateOrig() { return null; } // the original

            public void RemoveHook()
            {
                try { sSahUses.Remove((PhoneSmart)(object)this); } catch (Exception) { }
                RemoveOrig();
            }
            public void RemoveOrig() { } // the original
        }

        public class SahValidityHook
        {
            public PhoneCallValidity ValidityHook(PhoneCall call)
            {
                if (sSahUses.Count != 0) SahHeal(((object)this) as PhoneSmart);
                return ValidityOrig(call);
            }
            public PhoneCallValidity ValidityOrig(PhoneCall call) { return PhoneCallValidity.Invalid; } // the original
        }

        public class SahRouteHook
        {
            public bool RouteHook(Sim actor)
            {
                if (sSahUses.Count != 0) SahHeal(((object)this) as PhoneSmart);
                return RouteOrig(actor);
            }
            public bool RouteOrig(Sim actor) { return false; } // the original
        }

        // SmartAppHandCheck run: the pure rows plus the live smartphones; result: the counter line (also to ts3native.log).
        public static object SmartAppHandCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "smartapphand result (switch " + (ShortcutOn("smartapphand") ? "on" : "off") + "): would 35200=" + c[kSahWould]
                    + ", fixed 35201=" + c[kSahFixed] + ", fixed at load 35202=" + c[kSahLoad] + ", errors 35203=" + c[kSahErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "smartapphand <run|result>";
            bool on = ShortcutOn("smartapphand");
            bool rows = SahStale(true, true, false, false) && !SahStale(true, false, false, false)
                && SahStale(false, true, true, false) && SahStale(false, false, true, false)
                && !SahStale(false, true, true, true) && !SahStale(false, true, false, false);
            int phones = 0, held = 0;
            foreach (PhoneSmart p in SahPhones()) { phones++; if (p.HandSet != null) held++; }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "smartapphand check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + phones + " smartphones, " + held
                + " holding a hand object, " + sSahUses.Count + " recorded app uses; verdict: " + verdict + "; would 35200=" + c[kSahWould]
                + ", fixed 35201=" + c[kSahFixed] + ", fixed at load 35202=" + c[kSahLoad] + ", errors 35203=" + c[kSahErrors];
        }
    }
}

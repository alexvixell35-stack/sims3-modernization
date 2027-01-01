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
    // longer runs or waits in the owner's queue, EA's own RemoveHandObject puts the hand object away. A running app is saved
    // and goes on after a load (docs/242): at world load a hand object whose app still runs stays in the hand and is
    // remembered again, so the call check frees it if that app ends without putting it away or did not come back. A hand
    // object that no running app uses is put away at once. A normal call on a
    // smartphone never makes a hand object (PlaceCall only sets HandsetPickedUp), so it is never touched. No Sim is moved.
    //
    // Counters: [35200] would (stale hand object seen, runtime switch off), [35201] put away at a call check,
    // [35202] put away at world load, [35203] errors. Checks: SmartAppHandCheck and SmartAppGoesOnCheck below.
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
        //   worldLoad: our records are gone; a hand object no running app uses is left over.
        //   else: only a hand object an app took out (recorded) whose interaction no longer runs or waits.
        internal static bool SahStale(bool worldLoad, bool handObject, bool recorded, bool useLive)
        {
            if (worldLoad) return handObject && !useLive;
            return recorded && !useLive;
        }

        static bool SahLive(SahUse u)
        {
            if (u.Owner == null || u.Use == null || u.Owner.HasBeenDestroyed || u.Owner.InteractionQueue == null) return false;
            return u.Owner.InteractionQueue.IsRunning(u.Use, true) || u.Owner.InteractionQueue.HasInteraction(u.Use);
        }

        // The apps that do not target the phone but take it out of the Sim's pocket (Sim.cs, Photograph.cs).
        static readonly string[] kSahOther = { "TakeSelfPhotoWithA", "TakeRomanticSelfPhotoWithA", "AnalyzeStatistics", "NegotiateContract", "GottaBlogAbout", "ShowVideos", "AddPhotoToBlog" };
        static string sSahSaid = "";  // what the last world-load pass decided, phone by phone (the check prints it)

        // The action of the phone's owner that runs now and uses the phone; null = none. A waiting one has not taken it out yet.
        static InteractionInstance SahAppOf(PhoneSmart p)
        {
            Sim owner = p.Owner as Sim;
            if (owner == null || owner.HasBeenDestroyed || owner.InteractionQueue == null) return null;
            InteractionInstance[] now = { owner.InteractionQueue.RunningInteraction, owner.InteractionQueue.GetCurrentInteraction() };
            foreach (InteractionInstance i in now)
                if (i != null && (i.Target == p || Array.IndexOf(kSahOther, i.GetType().Name) >= 0)) return i;
            return null;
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
            sSahSaid = "";
            if (!Instantiator.kSmartAppHand) return;  // the hooks are in only when on at load; the sweep follows the same rule
            int[] c = PatchCounters();
            try
            {
                foreach (PhoneSmart p in SahPhones())
                {
                    try
                    {
                        if (p.HasBeenDestroyed || p.HandSet == null) continue;
                        InteractionInstance app = SahAppOf(p);
                        if (!SahStale(true, true, false, app != null))
                        {
                            SahUse u; u.Owner = p.Owner as Sim; u.Use = app;
                            sSahUses[p] = u;  // as CreateHook does: the call check looks after it from here
                            sSahSaid += " " + SahName(p) + "=kept for " + app.GetType().Name;
                            continue;
                        }
                        if (!ShortcutOn("smartapphand")) { c[kSahWould]++; continue; }
                        p.RemoveHandObject();
                        c[kSahLoad]++;
                        sSahSaid += " " + SahName(p) + "=put away";
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kSahErrors]++; }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSahErrors]++; }
        }

        static string SahName(PhoneSmart p) { return p.GetType().Name + "#" + p.ObjectId.Value.ToString("X"); }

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

        // SmartAppGoesOnCheck run: two smartphones made for the check in the selected Sim's pocket, both taken out. EA's Stream
        //   Video runs on the first, no action is on the second. Then our own world-load pass: the first must stay in the hand
        //   and be remembered, the second must be put away. When the app is gone without putting the phone away, the call
        //   check must free the first. Everything in one step; both phones are destroyed again.
        public static object SmartAppGoesOnCheck(string what)
        {
            if (what != "run") return "smartappgoeson <run>";
            string head = "smartappgoeson (switch " + (ShortcutOn("smartapphand") ? "on" : "off") + "): ";
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.Inventory == null) return head + "no case: no selected Sim";
            PhoneSmart a = null, b = null;
            InteractionInstance run = null;
            bool pushed = false;
            int[] c = PatchCounters();
            int load0 = c[kSahLoad], heal0 = c[kSahFixed], err0 = c[kSahErrors];
            try
            {
                a = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("PhoneSmartPhone", ProductVersion.EP9, "Sims3.Gameplay.Objects.Electronics.PhoneSmart", null) as PhoneSmart;
                b = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("PhoneSmartPhone", ProductVersion.EP9, "Sims3.Gameplay.Objects.Electronics.PhoneSmart", null) as PhoneSmart;
                if (a == null || b == null || !sim.Inventory.TryToAdd(a) || !sim.Inventory.TryToAdd(b)) return head + "no case: no two smartphones (University Life)";
                a.CreateHandObject(); b.CreateHandObject();
                run = a.StreamVideoInteraction.CreateInstance(a, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sim.InteractionQueue.PushRunningInteraction(run); pushed = true;
                IGameObject hand = a.HandSet;
                bool premise = hand != null && b.HandSet != null && SahAppOf(a) == run && SahAppOf(b) == null;
                SmartAppHandWorldLoad();
                SahUse u;
                bool keepA = hand != null && a.HandSet == hand, known = sSahUses.TryGetValue(a, out u) && u.Use == run, freeB = b.HandSet == null;
                bool early = SahHeal(a);  // a call that comes in while the app runs must not take the phone away
                sim.InteractionQueue.PopRunningInteraction(run); pushed = false;
                bool late = SahHeal(a) && a.HandSet == null;
                int err = c[kSahErrors] - err0;
                bool ok = keepA && known && freeB && !early && late && err == 0;
                string line = head + "premise " + premise + " (" + SahName(a) + " with an app, " + SahName(b) + " without); load:" + sSahSaid
                    + "; stays in the hand " + keepA + ", remembered " + known + ", other phone put away " + freeB + "; call during the app takes it " + early
                    + "; app gone, next call frees it " + late + "; at load " + kSahLoad + "=" + (c[kSahLoad] - load0) + ", at a call " + kSahFixed + "=" + (c[kSahFixed] - heal0)
                    + ", errors " + kSahErrors + "=" + err + "; verdict: " + (!premise ? "UNEXPECTED" : ok ? "FIXED" : "BROKEN");
                DiagLine(line);
                return line;
            }
            finally
            {
                if (pushed) sim.InteractionQueue.PopRunningInteraction(run);
                foreach (PhoneSmart p in new PhoneSmart[] { a, b }) if (p != null) { p.RemoveHandObject(); p.Destroy(); }
            }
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
            bool rows = SahStale(true, true, false, false) && !SahStale(true, false, false, false) && !SahStale(true, true, false, true)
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

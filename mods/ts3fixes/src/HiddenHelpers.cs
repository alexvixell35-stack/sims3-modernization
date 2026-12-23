using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12343: invisible helper objects ("jigs", they mark the spot a Sim walks to) that EA creates and never removes. All ON by
    // default, read per call; the hooks always go in. [verified, decompiled] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   plannerwatchjig [117751-117753] each watcher of a business plan presentation, and once after a load the old ones of idle Sims
    //   wormholejig     [117754-117756] each wormhole jump out of the Store stasis chamber
    //   stormjig        [117757-117759] each lightning bolt of a meteor shower
    //
    // Nothing of ours is kept in a static over a yield: the helper object itself names its Sim (SocialJig.SimA, saved with it).
    public static partial class Fixes
    {
        const int kHdnWatch = 117751, kHdnWorm = 117754, kHdnBolt = 117757;
        const BindingFlags kHdnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sHdnWatchOrder = typeof(AcademicBusinessPlanner).GetNestedType("WatchPresentation", kHdnAll);
        static readonly FieldInfo sHdnSimA = typeof(SocialJig).GetField("SimA", kHdnAll), sHdnSimB = typeof(SocialJig).GetField("SimB", kHdnAll);
        static readonly FieldInfo sHdnPartner = typeof(SocialJigOnePerson).GetField("mSimBJig", kHdnAll);
        static ResourceKey sHdnKey;
        static MeteorShower sHdnShower;  // set and cleared within one tick

        static bool HdnCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void HdnError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyHiddenHelpers()
        {
            if (sHdnSimA == null || sHdnSimB == null || sHdnPartner == null) { AppliedLog().Add("plannerwatchjig, wormholejig: a field of SocialJig not found, not patched"); }
            else
            {
                if (sHdnWatchOrder == null) AppliedLog().Add("plannerwatchjig: AcademicBusinessPlanner.WatchPresentation not found, not patched");
                else Patch(sHdnWatchOrder, "Run", Type.EmptyTypes, typeof(HdnWatchHook), "Hook", "Orig");
                Patch(typeof(StasisChamber.WormholeSelf), "Run", Type.EmptyTypes, typeof(HdnWormHook), "Hook", "Orig");
                Patch(typeof(SocialJigOnePerson), "RouteToJigA", new Type[] { typeof(Sim) }, typeof(HdnRouteHook), "Hook", "Orig");
                World.OnWorldLoadFinishedEventHandler += delegate { HdnHeal(); };
            }
            Patch(typeof(MeteorShower), "MeteorShowerLightningCallback", Type.EmptyTypes, typeof(HdnBoltHook), "Hook", "Orig");
            Patch(typeof(MeteorShower), "GetRandomPositionInBlastZone", new Type[] { typeof(GameObject) }, typeof(HdnSpotHook), "Hook", "Orig");
        }

        // The one-person helpers of this Sim that no other helper owns. EA makes them all from the same object, so class and key must fit.
        static List<SocialJigOnePerson> HdnOf(Sim s)
        {
            if (sHdnKey == default(ResourceKey)) sHdnKey = GlobalFunctions.CreateProductKey("SocialJigOnePerson");
            List<SocialJigOnePerson> found = new List<SocialJigOnePerson>(), owned = new List<SocialJigOnePerson>();
            foreach (SocialJigOnePerson j in Sims3.Gameplay.Queries.GetObjects<SocialJigOnePerson>())
            {
                if (j == null || j.HasBeenDestroyed) continue;
                SocialJigOnePerson partner = sHdnPartner.GetValue(j) as SocialJigOnePerson;  // the second place of a social, removed with the first
                if (partner != null) owned.Add(partner);
                Sim a = sHdnSimA.GetValue(j) as Sim;
                if (a == null || (s != null && !object.ReferenceEquals(a, s)) || sHdnSimB.GetValue(j) != null) continue;
                if (j.GetType() != typeof(SocialJigOnePerson) || j.GetResourceKey() != sHdnKey || j.Parent != null) continue;
                found.Add(j);
            }
            foreach (SocialJigOnePerson j in owned) found.Remove(j);
            return found;
        }

        // The planner hides the model once the spot is found. Without a spot EA itself has just destroyed the helper; it goes at the end of the tick.
        static bool HdnPlaced(SocialJigOnePerson j) { return (j.GetHiddenFlags() & HiddenFlags.Model) != 0; }

        // The end of the Sim's order, also by a cancel or a reset. Never throws anything but a reset.
        static void HdnEnd(string sw, int slot, Sim s, bool planner)
        {
            try
            {
                if (s == null) return;
                foreach (SocialJigOnePerson j in HdnOf(s)) if ((!planner || HdnPlaced(j)) && HdnCase(sw, slot)) j.Destroy();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { HdnError(sw, slot, e); }
        }

        public class HdnWatchHook  // `this` is the order of the watcher; EA's route has registered him with the helper
        {
            protected bool Hook()
            {
                try { return Orig(); }
                finally { HdnEnd("plannerwatchjig", kHdnWatch, ((InteractionInstance)(object)this).InstanceActor as Sim, true); }
            }
            protected bool Orig() { return false; }
        }

        // ---- old leftovers of presentations

        // Every helper with a registered Sim belongs to an order in that Sim's own queue (or to the helper of the Sim he talks to, left out
        // above). A Sim who stands with an empty queue has no order, so his helper is unused for certain.
        internal static bool HdnUnused(int orders, bool standing) { return orders == 0 && standing; }

        // Once after a load. A busy Sim's helper is left; his next presentation takes it along. Returns the number removed (or that would be).
        static int HdnHeal()
        {
            int n = 0;
            try
            {
                foreach (SocialJigOnePerson j in HdnOf(null))
                {
                    Sim s = sHdnSimA.GetValue(j) as Sim;
                    if (s.HasBeenDestroyed || s.InteractionQueue == null || !HdnUnused(s.InteractionQueue.Count, s.Posture != null && object.ReferenceEquals(s.Posture, s.Standing))) continue;
                    if (!HdnPlaced(j)) continue;
                    n++;
                    if (HdnCase("plannerwatchjig", kHdnWatch)) j.Destroy();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { HdnError("plannerwatchjig", kHdnWatch, e); }
            return n;
        }

        // ---- wormholejig

        // EA doesn't register the jumping Sim with his helper. Done here, so that the end of his order knows it again, also after a save.
        public class HdnRouteHook  // `this` is the helper
        {
            public Route Hook(Sim actorA)
            {
                try
                {
                    if (actorA != null && actorA.CurrentInteraction is StasisChamber.WormholeSelf && sHdnSimA.GetValue(this) == null && ShortcutOn("wormholejig"))
                        ((SocialJig)(object)this).RegisterParticipants(actorA, null);
                    else if (actorA != null && actorA.CurrentInteraction is StasisChamber.WormholeSelf) HdnCase("wormholejig", kHdnWorm);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { HdnError("wormholejig", kHdnWorm, e); }
                return Orig(actorA);
            }
            public Route Orig(Sim actorA) { return null; }
        }

        public class HdnWormHook  // `this` is the order
        {
            protected bool Hook()
            {
                try { return Orig(); }
                finally { if (ShortcutOn("wormholejig")) HdnEnd("wormholejig", kHdnWorm, ((InteractionInstance)(object)this).InstanceActor as Sim, false); }
            }
            protected bool Orig() { return false; }
        }

        // ---- stormjig

        // EA's callback makes a helper, asks for a spot with it and never uses it again. The two other callers of the search remove theirs.
        // From the callback's start to the search nothing yields, so the static can't meet another shower.
        public class HdnBoltHook  // `this` is the shower
        {
            public void Hook()
            {
                sHdnShower = (MeteorShower)(object)this;
                Orig();
            }
            public void Orig() { }
        }

        public class HdnSpotHook  // `this` is the shower
        {
            Vector3 Hook(GameObject placeObj)
            {
                bool bolt = object.ReferenceEquals(sHdnShower, this);
                sHdnShower = null;
                Vector3 spot = Orig(placeObj);
                try { if (bolt && placeObj is SocialJigOnePerson && HdnCase("stormjig", kHdnBolt)) placeObj.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { HdnError("stormjig", kHdnBolt, e); }
                return spot;
            }
            Vector3 Orig(GameObject placeObj) { return Vector3.Invalid; }
        }

        // ---- harness check: "run" and "result" change nothing, "heal" does what a load does
        public static object HiddenHelpersCheck(string what)
        {
            if (what == "result") return HdnLine("plannerwatchjig", kHdnWatch) + "\n" + HdnLine("wormholejig", kHdnWorm) + "\n" + HdnLine("stormjig", kHdnBolt);
            if (what == "heal") return "hiddenhelpers heal: " + HdnHeal();
            if (what != "run") return "hiddenhelpers <run|result|heal>";
            string gone = "";
            foreach (Type t in new Type[] { typeof(HdnWatchHook), typeof(HdnWormHook), typeof(HdnRouteHook), typeof(HdnBoltHook), typeof(HdnSpotHook) })
                if (EpSwapCount(t) == 0) gone += " " + t.Name;
            bool rules = HdnUnused(0, true) && !HdnUnused(1, true) && !HdnUnused(0, false);
            return "hiddenhelpers check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "wrong") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string HdnLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

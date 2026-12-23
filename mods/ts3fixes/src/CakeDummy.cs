using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12378. cakedummy [118864-118866 would / fixed / errors, 118867 stand-ins removed at load, 118868 cakes freed], ON. A Sim who celebrates at a
    // cake on a table animates a second, invisible cake. EA removes it after the candles, but not when he is reset before: it stays in the save. EA's
    // wedding cake does the same and removes it in Cleanup. The real cake also stays reserved for the birthday that never came. [verified, decompiled and IL]
    //
    // Chains with #1724 (turnqueued), which hooks the same two Cleanups: it leaves out EA's body for an order that never ran, this one acts only on orders
    // that did, so either order of installing is right.
    public static partial class Fixes
    {
        const int kCdm = 118864;
        const BindingFlags kCdmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const uint kCdmHidden = 0x200 | 0x400 | 0x2000;  // GameObject.FlagField: footprint, model, dark lot. Only SetHiddenFlags(Everything) sets all three
        delegate void CdmVoid();
        static readonly Type sCdmOwn = typeof(Cake).GetNestedType("CelebrateBirthday", kCdmAll);
        static readonly FieldInfo sCdmSim = typeof(Cake).GetField("mBirthdaySim", kCdmAll), sCdmServed = typeof(Cake).GetField("mbIsServed", kCdmAll), sCdmLeft = typeof(Cake).GetField("mNumSlicesLeft", kCdmAll),
            sCdmSlices = typeof(Cake).GetField("kNumSlices", kCdmAll), sCdmFlame = typeof(Cake).GetField("mFxHandlerConstantFlame", kCdmAll), sCdmFlags = typeof(GameObject).GetField("mFlags", kCdmAll);
        static readonly MethodInfo sCdmPlain = typeof(Cake).GetMethod("SetGeoStates", kCdmAll, null, Type.EmptyTypes, null);

        static bool CdmReady() { return sCdmOwn != null && sCdmSim != null && sCdmServed != null && sCdmLeft != null && sCdmSlices != null && sCdmFlame != null && sCdmFlags != null && sCdmPlain != null; }

        static void ApplyCakeDummy()
        {
            if (!CdmReady()) { AppliedLog().Add("cakedummy: not found: a member of Cake or GameObject"); return; }
            Patch(sCdmOwn, "Cleanup", Type.EmptyTypes, typeof(CdmOwnHook), "EndHook", "EndOrig");
            Patch(typeof(Cake.PickBabyOrToddlerForBirthday), "Cleanup", Type.EmptyTypes, typeof(CdmForHook), "EndHook", "EndOrig");
            World.OnWorldLoadFinishedEventHandler -= CdmWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += CdmWorldLoaded;
        }

        static void CdmError(Exception e) { if (PatchCounters()[kCdm + 2]++ < 5) DiagLine("cakedummy: error " + e.GetType().Name + ": " + e.Message); }

        // EA's stand-in and nothing else: a birthday cake hidden by the script's own marks, standing free in the world, whole, never served, nobody's.
        // A cake in an inventory or in somebody's hands lacks the marks: leaving the world hides it in the engine only.
        internal static bool CdmStandIn(Cake c)
        {
            if (c == null || c.HasBeenDestroyed || c.GetType() != typeof(Cake) || !c.InWorld || c.InInventory || c.Parent != null) return false;
            if (((uint)(GameObject.FlagField)sCdmFlags.GetValue(c) & kCdmHidden) != kCdmHidden) return false;
            return sCdmSim.GetValue(c) == null && !(bool)sCdmServed.GetValue(c) && (int)sCdmLeft.GetValue(c) == (int)sCdmSlices.GetValue(null);
        }

        // Is a birthday going on at this place? Then the stand-in is in use.
        static bool CdmBusy(Cake dummy, List<Cake> all)
        {
            foreach (Cake c in all) if (c != dummy && !c.HasBeenDestroyed && c.IsSomeSimCurrentlyAgingUp() && (c.Position - dummy.Position).LengthSqr() < 0.01f) return true;
            return false;
        }

        // near: only stand-ins at that cake's place. Returns how many there are (gone when the switch is on).
        static int CdmSweep(Cake near)
        {
            int n = 0;
            List<Cake> all = new List<Cake>(Sims3.Gameplay.Queries.GetObjects<Cake>());
            foreach (Cake c in all)
            {
                if (c == near || !CdmStandIn(c) || (near != null && (c.Position - near.Position).LengthSqr() >= 0.01f) || CdmBusy(c, all)) continue;
                n++;
                if (ShortcutOn("cakedummy")) c.Destroy();
            }
            return n;
        }

        // The order ran and is over: no age-up came of it, the cake was neither served nor burnt.
        static void CdmEnd(Cake cake, Sim birthday)
        {
            try
            {
                if (cake == null || cake.HasBeenDestroyed) return;
                int[] c = PatchCounters(); bool on = ShortcutOn("cakedummy");
                int n = CdmSweep(cake);
                c[on ? kCdm + 1 : kCdm] += n;
                if (birthday == null || sCdmSim.GetValue(cake) != (object)birthday || (bool)sCdmServed.GetValue(cake) || cake.CookingProcess == null || cake.CookingProcess.IsSpoiled) return;
                if (!birthday.HasBeenDestroyed && birthday.InteractionQueue != null && birthday.InteractionQueue.HasInteractionOfType(AgeUp.Singleton)) return;
                if (!on) { c[kCdm]++; return; }
                sCdmSim.SetValue(cake, null);
                VisualEffect flame = sCdmFlame.GetValue(cake) as VisualEffect;
                if (flame != null) { flame.Stop(); flame.Dispose(); sCdmFlame.SetValue(cake, null); }
                ((CdmVoid)Bind(typeof(CdmVoid), cake, sCdmPlain))();  // no candles, as EA's new cake
                c[kCdm + 1]++; c[kCdm + 4]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CdmError(e); }
        }

        static void CdmWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                int n = CdmSweep(null);
                if (n == 0) return;
                bool on = ShortcutOn("cakedummy");
                PatchCounters()[on ? kCdm + 1 : kCdm] += n;
                if (on) PatchCounters()[kCdm + 3] += n;
                DiagLine("cakedummy: " + n + " invisible birthday cake(s) of a broken off birthday " + (on ? "removed" : "found, switch off"));
            }
            catch (ResetException) { throw; }
            catch (Exception x) { CdmError(x); }
        }

        public class CdmOwnHook
        {
            public void EndHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                bool ran = i.StandardEntryCalled; Cake cake = i.Target as Cake; Sim s = i.InstanceActor;
                EndOrig();
                if (ran) CdmEnd(cake, s);
            }
            public void EndOrig() { }
        }

        public class CdmForHook
        {
            public void EndHook()
            {
                Cake.PickBabyOrToddlerForBirthday i = (Cake.PickBabyOrToddlerForBirthday)(object)this;
                bool ran = i.StandardEntryCalled; Cake cake = i.TargetCake; Sim s = ((InteractionInstance)i).Target as Sim;
                EndOrig();
                if (ran) CdmEnd(cake, s);
            }
            public void EndOrig() { }
        }

        // CakeDummyCheck run: hooks and members. result: the counters (also to ts3native.log). load: what the world load does, now.
        public static object CakeDummyCheck(string what)
        {
            if (what == "load") { int was = PatchCounters()[kCdm + 3]; CdmWorldLoaded(null, null); return "cakedummy load: removed " + (PatchCounters()[kCdm + 3] - was); }
            if (what == "result") return MgcLine("cakedummy", kCdm) + ", at load " + PatchCounters()[kCdm + 3] + ", freed " + PatchCounters()[kCdm + 4];
            int n = EpSwapCount(typeof(CdmOwnHook)) + EpSwapCount(typeof(CdmForHook));
            return "cakedummy check: hooks " + n + " of 2; members " + CdmReady() + "; verdict: " + (n == 2 && CdmReady() ? "OK" : "UNEXPECTED");
        }
    }
}

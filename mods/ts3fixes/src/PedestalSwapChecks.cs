using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of PedestalSwap.cs (docs/12640). Real: a shop pedestal, EA's purchase order and EA's timer method. Forced: the moment of the alarm and
    // its 50 % draw (100 % here, put back). make: pedestal and order. force: the alarm in use and with the order running. Nothing is bought.
    public static partial class Fixes
    {
        static ObjectPedestal sPdsTest;

        static bool PdsRing(ObjectPedestal p)  // EA's alarm; true: another item is shown
        {
            string was = p.ObjectName;
            ((AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), p, typeof(ObjectPedestal).GetMethod("UpdateDisplayedObject", kInstAll)))();
            return p.ObjectName != was;
        }
        static string PdsMake(Sim me)
        {
            Vector3 a = me.LotHome.EntryPoint(), b = me.LotHome.Position;
            Vector3 at = (a - me.Position).LengthSqr() > (b - me.Position).LengthSqr() ? a : b;
            sPdsTest = GlobalFunctions.CreateObject("ShoppingPedestalTall1x1", ProductVersion.EP11, at, 0, Vector3.UnitZ, null, null) as ObjectPedestal;
            if (sPdsTest == null) return "no pedestal; verdict: SETUP";
            me.InteractionQueue.CancelAllInteractions();
            InteractionInstance buy = ShoppingPedestal.Purchase.Singleton.CreateInstance(sPdsTest, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            return "pedestal with an item: " + (sPdsTest.CurrentObject() != null) + ", ordered: " + me.InteractionQueue.Add(buy);
        }
        static string PdsForce(Sim me)
        {
            ObjectPedestal p = sPdsTest;
            if (p == null || p.CurrentObject() == null) return "no pedestal with an item; verdict: SETUP";
            FieldInfo chance = typeof(ObjectPedestal).GetField("kChanceToChangeObject", BindingFlags.Static | BindingFlags.NonPublic);
            object old = chance.GetValue(null);
            chance.SetValue(null, 100f);
            try
            {
                if (!p.IsSafeToDelete() || !PdsOrdered(p)) return "free " + p.IsSafeToDelete() + ", order running " + PdsOrdered(p) + "; verdict: SETUP";
                bool walk = PdsRing(p), used, armed, later = false;
                p.AddToUseList(me);
                try { used = PdsRing(p); } finally { p.RemoveFromUseList(me); }
                armed = !sPdsAlarm.GetValue(p).Equals(AlarmHandle.kInvalidHandle);
                for (int i = 0; i <= kPdsMax && !later; i++) later = PdsRing(p);
                return "other item while the buyer walks: " + walk + ", while in use: " + used + ", next alarm set: " + armed + ", changes in the end: " + later
                    + "; verdict: " + (!armed || !later ? "WRONG" : walk && used ? "BROKEN" : !walk && !used ? "FIXED" : "WRONG");
            }
            finally
            {
                chance.SetValue(null, old);
                me.InteractionQueue.CancelAllInteractions();
                GameObject item = p.CurrentObject() as GameObject;
                if (item != null) { item.UnParent(); item.Destroy(); }
                p.Destroy();
                sPdsTest = null;
            }
        }

        public static object PedestalSwapCheck(string what)
        {
            string line = "pedestalswap " + what + " (switch " + (ShortcutOn("pedestalswap") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + kPdsWould + "=" + (c[kPdsWould] > 0 ? 1 : 0) + ", done " + (kPdsWould + 1) + "=" + (c[kPdsWould + 1] > 0 ? 1 : 0) + ", errors " + (kPdsWould + 2) + "=" + c[kPdsWould + 2];
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (what == "make")
                {
                    for (int i = 0; i < 4; i++) c[kPdsWould + i] = 0;
                    line += PdsMake(me);
                }
                else line += PdsForce(me);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}

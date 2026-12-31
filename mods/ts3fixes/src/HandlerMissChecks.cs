using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks for handlers that a fix did not find again (docs/12668): they drive the live lists, not a model. Each puts back what it changed.
    public static partial class Fixes
    {
        static LmcSpec HdmSpec(string name) { foreach (LmcSpec s in sLmcSpecs) if (s.Name == name) return s; return null; }

        // One more world load for this list: the fix's step before EA's PreWorldLoad, then EA's "+=" (a handler made now). Answers how many copies are there then.
        static int HdmLoad(LmcSpec s, bool on, out int before)
        {
            bool readable;
            object owner = s.Event.DeclaringType == typeof(World) ? null : sLmcLsm.GetValue(null);
            before = LmcCount(LmcRead(s, out readable), s.Handler);
            if (on) LmcRemoveAll(s);
            Delegate now = Delegate.CreateDelegate(s.Event.EventHandlerType, s.Handler);
            s.Event.AddEventHandler(null, now);
            int after = LmcCount(LmcRead(s, out readable), s.Handler);
            // back to one copy, by the entries themselves
            Delegate list = LmcRead(s, out readable);
            int extra = after - 1;
            if (list != null) foreach (Delegate d in list.GetInvocationList()) if (extra > 0 && LmcIs(d, s.Handler)) { s.Event.RemoveEventHandler(null, d); extra--; }
            return readable ? after : -1;
        }

        static string HdmLots(bool on)
        {
            LmcSpec door = HdmSpec("OnPortalLockedCallback"), save = HdmSpec("ObjectGroupSaving");
            if (door == null || save == null) return "lists not found; verdict: SETUP";
            int d0, s0, dn = HdmLoad(door, on, out d0), sn = HdmLoad(save, on, out s0);
            bool readable;
            int dLeft = LmcCount(LmcRead(door, out readable), door.Handler), sLeft = LmcCount(LmcRead(save, out readable), save.Handler);
            return "door question: copies now " + d0 + ", after one more world load " + dn + "; object group save: " + s0 + ", " + sn + "; put back to " + dLeft + " and " + sLeft
                + "; verdict: " + (d0 < 1 || s0 < 1 || dLeft != 1 || sLeft != 1 ? "SETUP" : dn == 1 && sn == 1 ? "FIXED" : dn == d0 + 1 && sn == s0 + 1 ? "BROKEN" : "WRONG");
        }

        delegate void HdmVoid();

        static int HdmCopies(TreasureSpawnPoint sp, ItemComponent ic)
        {
            Delegate d = sTspEvent.GetValue(ic) as Delegate;
            int n = 0;
            if (d != null) foreach (Delegate x in d.GetInvocationList()) if (ReferenceEquals(x.Target, sp) && x.Method.Name == "OnObjectAddedToInventory") n++;
            return n;
        }

        static string HdmTreasure()
        {
            GameObject coin = null; TreasureSpawnPoint sp = null;
            try
            {
                coin = GlobalFunctions.CreateObjectOutOfWorld("AncientCoinPile") as GameObject;
                ITreasureSpawnableObject t = coin as ITreasureSpawnableObject;
                if (t == null || t.ItemComp == null) return "no treasure could be made (" + (coin == null ? "none" : coin.GetType().Name) + "); verdict: SETUP";
                sp = GlobalFunctions.CreateObjectOutOfWorld(coin.GetResourceKey(), typeof(TreasureSpawnPoint).FullName, null) as TreasureSpawnPoint;
                if (sp == null) return "no treasure place could be made; verdict: SETUP";
                sTspSpawned.SetValue(sp, t);
                HdmVoid setup = (HdmVoid)Bind(typeof(HdmVoid), sp, typeof(TreasureSpawnPoint).GetMethod("SetupEventListening", kInstAll));
                setup(); int one = HdmCopies(sp, t.ItemComp);
                setup(); int two = HdmCopies(sp, t.ItemComp);
                setup(); int three = HdmCopies(sp, t.ItemComp);
                return "times the place hears that its treasure is taken: after the load " + one + ", after the arrival " + two + ", after one more step " + three
                    + "; verdict: " + (one != 1 ? "SETUP" : two == 1 && three == 1 ? "FIXED" : two == 2 && three == 3 ? "BROKEN" : "WRONG");
            }
            finally
            {
                if (sp != null) { sTspSpawned.SetValue(sp, null); sp.Destroy(); }
                if (coin != null) coin.Destroy();
            }
        }

        public static object HandlerMissCheck(string what)
        {
            string[] w = what.Split(' ');
            bool on = ShortcutOn(w[0]);
            string line = w[0] + " " + (w.Length > 1 ? w[1] : "") + " (switch " + (on ? "on" : "off") + "): ";
            int[] c = PatchCounters();
            try
            {
                if (what == "lotmgrcallbacks force") line += HdmLots(on);
                else if (what == "tspawninvdup force") { c[3388] = c[3389] = c[3390] = 0; line += HdmTreasure(); }
                else if (what == "tspawninvdup result") line += "would 3389=" + c[3389] + ", done 3388=" + c[3388] + ", errors 3390=" + c[3390];
                else line += "not known; verdict: SETUP";
            }
            catch (Exception e) { line += "threw " + e.GetType().Name + " " + e.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }
    }
}

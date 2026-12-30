using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // docs/376 §11.2 GC-9 (clouded = away, rule 4 "time stands still"): every alarm on a clouding object is ended or parked.
    //   Born lot: the alarm never exists while out (the object is made at page-in). Re-cloud: it ends with the object's own
    //   GameObject.Dispose (EA's path). Either way the page-in's own OnCreation / OnStartup sets it again, and the catch-up
    //   (CloudedCatchUp.cs) fires each lot-local alarm once if vanilla would have fired it at least once over the time out
    //   (random-equal, Rodney 12-05; D3 GalleryShop daily sale = one fire). Out-reaching alarms keep the lot loaded.
    //   Per alarm, first match wins: catch-up list (CxAllowed) = Known; callback target not this object / its component / an
    //   object on the same lot, a static callback, a Sim target, a yielding alarm = Out; CloudedCore.AlarmRead (callbacks read in
    //   the decompile) +1 local / -1 out; else the static IL walk CloudedCore.ReachWalk over the callback and its callees
    //   (depth 4, 64 methods; unreadable or cap = Out). Verdict cached per callback method, logged once per method:
    //   cloudedalarm: cb=<Type.Method> asm=<assembly> verdict=local|out[ why=<reason>]
    //   Switch kCloudedAlarmPark (default off, sub-switch of cloudedcatchup; needs cloudedcatchup + cloudedborn).
    // Mark side: CloudedGeneric.GnFacts (GC-2, kCloudedGenericClass) counts an alarm Local only when ApTargetLocal and, with this
    // switch on, ApReach says local; BehaviourOf then parks TIMED-LOCAL (ParkOn) instead of pinning.
    // Household / selected / unknown: Sim owners and Sim targets are Out (never parked, never fired); the catch-up itself skips
    // the active household's lot and an unknown scope (CxRun). Alarms of controlled Sims are never touched.
    public static partial class Fixes
    {
        static int sApFired;   // proof line cap (first 5 per session)

        internal static bool ApOn() { return Instantiator.kCloudedAlarmPark && CxOn(); }

        static readonly Dictionary<MethodBase, string> sApVerdict = new Dictionary<MethodBase, string>();   // "" = local
        static readonly Dictionary<Module, Dictionary<int, MemberInfo>> sApTokens = new Dictionary<Module, Dictionary<int, MemberInfo>>();

        internal static string ApKey(Delegate cb)
        {
            if (cb == null || cb.Method == null) return null;
            for (Type t = cb.Method.DeclaringType; t != null && t != typeof(object); t = t.BaseType)
                if (CloudedCore.AlarmRead(t.Name + "." + cb.Method.Name) != 0) return t.Name + "." + cb.Method.Name;
            return (cb.Method.DeclaringType != null ? cb.Method.DeclaringType.Name : "?") + "." + cb.Method.Name;
        }

        // null = lot-local by its code; else why it reaches outside. Target checks are the caller's (ApTargetLocal).
        internal static string ApReach(Delegate cb)
        {
            string pre = CloudedAlarmParkCore.Pre(cb != null && cb.Method != null, cb != null && cb.Target != null);
            if (pre != null) return pre;
            MethodBase m = cb.Method;
            string v;
            if (sApVerdict.TryGetValue(m, out v)) return v.Length == 0 ? null : v;
            string key = ApKey(cb);
            int read = CloudedCore.AlarmRead(key);
            try { v = CloudedAlarmParkCore.ReadVerdict(read); if (v == CloudedAlarmParkCore.kWalk) v = CloudedCore.ReachWalk(m, ApRefs, 4, 64); }
            catch (Exception x) { v = "walk threw " + x.GetType().Name; }
            sApVerdict[m] = v ?? "";
            CbDiag("cloudedalarm: cb=" + key + " asm=" + (m.DeclaringType != null ? m.DeclaringType.Assembly.GetName().Name : "?")
                + " verdict=" + (v == null ? "local" : "out why=" + v));
            return v;
        }

        // a callback on the object itself, one of its components, or another object on the same lot (never a Sim)
        internal static bool ApTargetLocal(object target, GameObject owner, Lot lot)
        {
            ObjectComponent c = target as ObjectComponent;
            GameObject g = c != null ? c.Owner : target as GameObject;
            return CloudedAlarmParkCore.TargetLocal(g != null, g is Sim, g != null && g == owner, lot != null, delegate { return g.LotCurrent == lot; });
        }

        // IL member references of one method (call / callvirt / newobj / ldftn / ldvirtftn / stsfld / ldsflda); null = unreadable
        static List<CloudedCore.ReachRef> ApRefs(object o)
        {
            MethodBase m = o as MethodBase;
            if (m == null || DescWriterScan.NoBody(m)) return null;
            MethodBody body = m.GetMethodBody();
            byte[] il = body != null ? body.GetILAsByteArray() : null;
            if (il == null) return null;
            DescWriterScan.Resolver res = DescWriterScan.For(m, sApTokens);
            List<CloudedCore.ReachRef> l = new List<CloudedCore.ReachRef>();
            int p = 0;
            while (p < il.Length)
            {
                int op = il[p++];
                if (op == 0xFE) op = 0xFE00 | il[p++];
                int n = AutShadowCore.Operand(op);
                if (n == -2) { p += 4 + 4 * BitConverter.ToInt32(il, p); continue; }
                if (n != -1) { p += n; continue; }
                int tok = BitConverter.ToInt32(il, p); p += 4;
                string kind = CloudedAlarmParkCore.OpKind(op);
                if (kind == null) continue;
                MemberInfo mi = res(tok);
                CloudedCore.ReachRef r = new CloudedCore.ReachRef();
                r.Op = kind; r.Member = mi != null ? mi.Name : "token 0x" + tok.ToString("X8");
                r.Type = mi != null && mi.DeclaringType != null ? mi.DeclaringType.FullName : null;
                MethodBase cm = mi as MethodBase;
                if (cm != null)
                {
                    foreach (ParameterInfo pi in cm.GetParameters()) if (typeof(Lot).IsAssignableFrom(pi.ParameterType)) r.LotArg = true;
                    r.Callee = cm;
                }
                l.Add(r);
            }
            return l;
        }

        // catch-up (CxRun): a lot-local alarm of an object on the paged-in lot fires once (CloudedCore.CatchUpAlarm.Once)
        internal static bool ApOnce(Delegate cb, GameObject owner, Lot lot)
        {
            return CloudedAlarmParkCore.Once(ApOn(), cb != null, cb != null && ApTargetLocal(cb.Target, owner, lot), delegate { return ApReach(cb) == null; });
        }
    }
}

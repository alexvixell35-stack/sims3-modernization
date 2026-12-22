using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Objects.Vehicles;
using QueriesG = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // bcastorder harness check (docs/3208), on the sim thread.
    //   force   a temporary base-class broadcaster on the active Sim (radius 30, room only, line of sight and could-see on,
    //           a no-op enter callback; disposed afterwards), GetInRadiusSims called 20 times with EA's body and 20 times
    //           with ours (sBoForce), timed, the two sets compared key by key in order. Line "bcastorder check (switch
    //           off|on): sims <n>, same set and order <bool>, raycast pairs skipped +<k>, us EA <a> ours <b>; ours +o,
    //           errors +e; verdict: BROKEN|FIXED|NOCASE|UNEXPECTED". BROKEN = the switch is off (EA's order runs in game);
    //           FIXED = on, same set, skips counted. NOCASE = no active Sim.
    //   result  "bcastorder result (switch on|off): ours 32880=, skipped 32881=, would 32882=, chained 32883=, errors 32884="
    public static partial class Fixes
    {
        delegate Dictionary<ObjectGuid, Sim> BoRadiusFn(float radius);
        static void BoNoop(Sim s, ReactionBroadcaster b) { }

        public static object BcastOrderCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("bcastorder");
            sBoCalls = 0;
            string sw = "(switch " + (on ? "on" : "off") + ")";
            string line;
            if (what == "result")
            {
                line = "bcastorder result " + sw + ": ours 32880=" + c[kBoOurs] + ", skipped 32881=" + c[kBoSkipped] + ", would 32882=" + c[kBoWould]
                    + ", chained 32883=" + c[kBoChained] + ", errors 32884=" + c[kBoErrors];
                DiagLine(line); return line;
            }
            if (what != "force") return "bcastorder <force|result>";
            Sim a = Sim.ActiveActor;
            MethodInfo m = typeof(ReactionBroadcaster).GetMethod("GetInRadiusSims", BindingFlags.Instance | BindingFlags.NonPublic);
            if (a == null || m == null) { line = "bcastorder check " + sw + ": no active Sim; verdict: NOCASE"; DiagLine(line); return line; }
            ReactionBroadcasterParams p = new ReactionBroadcasterParams();
            p.PulseRadius = 30f; p.AffectBroadcasterRoomOnly = true; p.ReactorLineOfSight = true; p.ReactorCouldSeeCheck = true;
            p.SpeciesToEffect = new CASAgeGenderFlags[] { CASAgeGenderFlags.Human, CASAgeGenderFlags.Dog, CASAgeGenderFlags.Cat, CASAgeGenderFlags.Horse, CASAgeGenderFlags.LittleDog };
            ReactionBroadcaster rb = new ReactionBroadcaster(a, p, new ReactionBroadcaster.BroadcastCallback(BoNoop));
            int o0 = c[kBoOurs], e0 = c[kBoErrors], s0 = c[kBoSkipped];
            try
            {
                object[] args = new object[] { 30f };
                Dictionary<ObjectGuid, Sim> ea = null, ours = null;
                StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                sBoForce = -1; w.Start();
                BoRadiusFn call = (BoRadiusFn)Delegate.CreateDelegate(typeof(BoRadiusFn), rb, m);  // bind-ok: EA's concrete GetInRadiusSims (hooked: Invoke threw TargetException in the 12-22 load)
                for (int i = 0; i < 20; i++) ea = call(30f);
                w.Stop(); long usEa = w.GetElapsedTime(); w.Reset();
                sBoForce = 1; w.Start();
                for (int i = 0; i < 20; i++) ours = call(30f);
                w.Stop(); long usOurs = w.GetElapsedTime(); w.Dispose();
                sBoForce = 0;
                bool same = ea != null && ours != null && ea.Count == ours.Count;
                if (same)
                {
                    Dictionary<ObjectGuid, Sim>.KeyCollection.Enumerator e = ours.Keys.GetEnumerator();
                    foreach (ObjectGuid g in ea.Keys) { e.MoveNext(); same &= e.Current == g; }
                }
                int sk = c[kBoSkipped] - s0, oc = c[kBoOurs] - o0, er = c[kBoErrors] - e0;
                int n = QueriesG.GetObjects<Sim>(a.Position, 30.01f).Length;
                string v = er > 0 || !same ? "UNEXPECTED" : !on ? "BROKEN" : oc == 20 && sk > 0 ? "FIXED" : "UNEXPECTED";
                line = "bcastorder check " + sw + ": sims " + n + ", same set and order " + same + ", raycast pairs skipped +" + sk + ", us EA " + usEa + " ours " + usOurs
                    + "; ours +" + oc + ", errors +" + er + "; verdict: " + v;
            }
            finally { sBoForce = 0; rb.Dispose(); }
            DiagLine(line);
            return line;
        }
    }
}

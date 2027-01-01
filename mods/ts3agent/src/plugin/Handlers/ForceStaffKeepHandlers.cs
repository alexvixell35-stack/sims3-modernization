using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // staffkeep_force (docs/2293): the hired resort staff over a save and a load.
    //   {op: "note"}    every resort post with a hired Sim gets uniform 1 and is remembered (post, Sim)
    //   {op: "verdict"} are the same Sims and the uniform still there?
    public static partial class Handlers
    {
        static void RegisterForceStaffKeep() { Dispatcher.Register("staffkeep_force", StkForce); }

        static readonly Dictionary<ulong, ulong> sStkNoted = new Dictionary<ulong, ulong>();

        static object StkForce(Args a)
        {
            RequireLive();
            bool note = a.Str("op", "verdict") == "note";
            FieldInfo f = typeof(ResortWorker).GetField("mWorkerInfo", BindingFlags.Instance | BindingFlags.NonPublic);
            if (note) sStkNoted.Clear();
            int posts = 0, same = 0, uniform = 0, empty = 0;
            foreach (Service s in Services.AllServices)
            {
                ResortWorker w = s as ResortWorker;
                if (w == null) continue;
                foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> r in (Dictionary<ObjectGuid, ResortWorker.WorkerInfo>)f.GetValue(w))
                {
                    ulong sim;
                    if (note && r.Value.DesiredSimDescriptionID != 0 && SimDescription.Find(r.Value.DesiredSimDescriptionID) != null)
                    {
                        r.Value.AssignedUniformIndex = 1;
                        sStkNoted[r.Key.Value] = r.Value.DesiredSimDescriptionID;
                    }
                    if (!sStkNoted.TryGetValue(r.Key.Value, out sim)) continue;
                    posts++;
                    if (r.Value.DesiredSimDescriptionID == sim) same++;
                    if (r.Value.DesiredSimDescriptionID == 0) empty++;
                    if (r.Value.AssignedUniformIndex == 1) uniform++;
                }
            }
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["posts"] = posts;
            string text = "posts " + posts + " of " + sStkNoted.Count + ", same Sim " + same + ", nobody " + empty + ", uniform kept " + uniform;
            if (!note) d["verdict"] = posts == 0 ? "verdict: NOT TESTED" : same == posts && uniform == posts ? "verdict: FIXED" : uniform == 0 ? "verdict: BROKEN" : "verdict: HALF";
            d["line"] = "staffkeep " + (note ? "note" : "verdict") + ": " + text;
            return d;
        }
    }
}

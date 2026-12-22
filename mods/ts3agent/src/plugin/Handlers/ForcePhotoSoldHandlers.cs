using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.HobbiesSkills;

namespace Ts3Agent
{
    // photosold_force (repro photosold-force, docs/3104): GameObject.SendObjectSoldEvent(Sim, float) sends a plain Event
    // for kSoldObject, and the wish "make $n simoleons from photos" only counts an IncrementalEvent with a Photograph target.
    //   {op: "sell", value: 25}  listens on kSoldObject for the active Sim, calls SendObjectSoldEvent(activeSim, value) on a
    //       bare Photograph object (never placed in the world, nothing is sold or destroyed), and reports what the listener
    //       saw. Line "photosold force (switch off|on): event <type>, increment <n>; would .., sent .., errors ..;
    //       verdict: BROKEN|FIXED|NOBUG". BROKEN = a plain Event (the wish cannot count it), would 32232 +1;
    //       FIXED = an IncrementalEvent whose Increment is the value, sent 32233 +1.
    public static partial class Handlers
    {
        static void RegisterForcePhotoSold() { Dispatcher.Register("photosold_force", ForcePhotoSold); }

        static string sPsfType;
        static float sPsfInc;
        static object sPsfTarget;

        static ListenerAction PsfSeen(Event e)
        {
            if (e == null || !object.ReferenceEquals(e.TargetObject, sPsfTarget)) return ListenerAction.Keep;
            sPsfType = e.GetType().Name;
            IncrementalEvent ie = e as IncrementalEvent;
            sPsfInc = ie != null ? ie.Increment : -1f;
            return ListenerAction.Keep;
        }

        static object ForcePhotoSold(Args a)
        {
            RequireLive();
            if (a.Str("op", "sell") != "sell") throw new McpException("photosold_force: op sell");
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.HasBeenDestroyed) throw new McpException("photosold_force: no active Sim");
            int[] live = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (live == null || live.Length <= 32234) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            float value = 25f;
            Photograph photo = (Photograph)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Photograph));
            int[] before = (int[])live.Clone();
            EventListener l = null;
            sPsfType = "none"; sPsfInc = -1f; sPsfTarget = photo;
            try
            {
                l = EventTracker.AddListener(EventTypeId.kSoldObject, PsfSeen, sim);
                photo.SendObjectSoldEvent(sim, value);
            }
            finally
            {
                if (l != null) EventTracker.RemoveListener(l);
                sPsfTarget = null;
            }
            int would = live[32232] - before[32232], sent = live[32233] - before[32233], err = live[32234] - before[32234];
            bool? on = ModOn("photosold");
            string verdict = err > 0 ? "NOBUG" : sPsfType == "Event" && would == 1 && sent == 0 ? "BROKEN"
                : sPsfType == "IncrementalEvent" && sPsfInc == value && sent == 1 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "photosold force (switch " + (on == true ? "on" : "off") + "): event " + sPsfType + ", increment " + (int)sPsfInc
                + "; would " + would + ", sent " + sent + ", errors " + err + "; verdict: " + verdict;
            res["would_32232"] = would; res["sent_32233"] = sent; res["errors_32234"] = err;
            return res;
        }
    }
}

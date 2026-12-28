using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Repro for docs/12576 (the friend count of the friendship wishes looks up everyone the Sim has met).
    // friendcountorder_force: every Sim in town, humans / cats / dogs: the game's count against EA's own order done here; then the time of the count.
    // Line: "friendcountorder force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        static void RegisterForceFriendCountOrder() { Dispatcher.Register("friendcountorder_force", ForceFriendCountOrder); }

        static int FcoEa(SimDescription me, CASAGSAvailabilityFlags flags, ref int known)
        {
            int n = 0;
            foreach (IMiniRelationship r in Relationship.GetMiniRelationships(me))
            {
                known++;
                IMiniSimDescription o = SimDescription.GetIMiniSimDescription(r.GetOtherSimDescriptionId(me));
                if (o != null && r.AreFriends() && 0 != (CASUtils.CASAGSAvailabilityFlagsFromCASAgeGenderFlags(o.Age | o.Species) & flags)) n++;
            }
            return n;
        }

        static object ForceFriendCountOrder(Args a)
        {
            RequireLive();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120638) throw new McpException("setup: ts3fixes counters missing or too short");
            bool on = ModOn("friendcountorder") == true;
            CASAGSAvailabilityFlags[] kinds = { CASAGSAvailabilityFlags.HumanAgeMask, CASAGSAvailabilityFlags.AllCatsMask, CASAGSAvailabilityFlags.AllDogsMask | CASAGSAvailabilityFlags.AllLittleDogsMask };
            List<Sim> all = new List<Sim>(LotManager.Actors);
            int w0 = c[120633], f0 = c[120634], e0 = c[120635] + c[120637], l0 = c[120638];
            int asked = 0, wrong = 0, friends = 0, known = 0;
            foreach (Sim s in all)
            {
                if (s == null || s.SimDescription == null) continue;
                foreach (CASAGSAvailabilityFlags k in kinds)
                {
                    int want = FcoEa(s.SimDescription, k, ref known), got = DreamsAndPromisesDelegateFunctions.FriendFeedbackCounter(s, k);
                    asked++;
                    friends += got;
                    if (want != got) wrong++;
                }
            }
            int would = c[120633] - w0, done = c[120634] - f0, err = c[120635] + c[120637] - e0, left = c[120638] - l0;
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            int n = 0;
            foreach (Sim s in all) if (s != null && s.SimDescription != null) { DreamsAndPromisesDelegateFunctions.FriendFeedbackCounter(s, kinds[0]); n++; }
            float us = n == 0 ? 0f : w.GetElapsedTimeFloat() / n;
            w.Dispose();
            bool right = wrong == 0 && err == 0 && friends > 0 && known > friends;
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "friendcountorder force (switch " + (on ? "on" : "off") + "): " + n + " Sims, " + asked + " counts over " + known + " acquaintances, " + friends + " friends, wrong " + wrong + "; " + us.ToString("0.0")
                + " us a count; would " + would + ", fixed " + done + ", look-ups left out " + left + ", errors " + err + "; verdict: "
                + (!right ? "NOBUG" : on ? (done == asked && left > 0 && would == 0 ? "FIXED" : "NOBUG") : (done == 0 && would == asked ? "BROKEN" : "NOBUG"));
            return r;
        }
    }
}

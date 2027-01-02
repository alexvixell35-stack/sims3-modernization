using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro for docs/12541. Two test Sims of the NPC household say yes to the selected Sim one after the other: EA's
    // callback of "Ask to be Roommate" is called for each, with the roommate service off before. Set-up, calls, reading and
    // clean-up are one command. The line: "secondroommate force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        const int kScrmWould = 120500;
        delegate void SrfAsk(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i);

        static void RegisterForceSecondRoommate() { Dispatcher.Register("secondroommate_force", SecondRoommateForce); }

        static Sim SrfMake(Sim near, string name, List<SimDescription> made)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("secondroommate_force: the game made no test Sim");
            made.Add(d);
            d.FirstName = name; d.LastName = "Test";
            Household.NpcHousehold.Add(d);
            Sim s = d.Instantiate(near.Position);
            if (s == null) throw new McpException("secondroommate_force: the test Sim got no body");
            return s;
        }

        static object SecondRoommateForce(Args a)
        {
            RequireLive();
            Sim me = PlumbBob.SelectedActor;
            Household h = me != null ? me.Household : null;
            RoommateManager rm = Household.RoommateManager;
            if (h == null || h != Household.ActiveHousehold || h.LotHome == null || rm == null) throw new McpException("secondroommate_force: no selected Sim with a home");
            if (rm.AcceptingRoommates || h.GetNumberOfRoommates() > 0) throw new McpException("secondroommate_force: the household has the roommate service already");
            if (!h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human, 2, true)) throw new McpException("secondroommate_force: no room for two more Sims");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kScrmWould + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            SrfAsk ask = (SrfAsk)Delegate.CreateDelegate(typeof(SrfAsk), typeof(SocialCallback).GetMethod("OnAskToBeRoommateAccepted", BindingFlags.Static | BindingFlags.Public));  // bind-ok: the hooked method, called as the social does
            int w = c[kScrmWould], f = c[kScrmWould + 1], x = c[kScrmWould + 2], maxWas = rm.MaxNumRoommates, max1, max2;
            bool party = rm.mHasThrownWelcomeParty, in1, in2, npc2;
            RoommateManager.RoommateTypes type = rm.RoommateType;
            List<SimDescription> made = new List<SimDescription>();
            try
            {
                Sim one = SrfMake(me, "First", made), two = SrfMake(me, "Second", made);
                ask(me, one, "", null, null);
                in1 = one.Household == h && rm.IsNPCRoommate(one);
                max1 = rm.MaxNumRoommates;
                ask(me, two, "", null, null);
                in2 = two.Household == h && rm.IsNPCRoommate(two);
                npc2 = two.Household == Household.NpcHousehold;
                max2 = rm.MaxNumRoommates;
            }
            finally
            {
                foreach (SimDescription d in made)
                {
                    Sim s = d.CreatedSim;
                    if (s != null) rm.HouseholdSimChanged(HouseholdEvent.kSimRemoved, s, h);  // no roommate any more
                    if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                    if (s != null) s.Destroy();
                    d.Dispose();
                }
                rm.StopAcceptingRoommates(false);
                rm.SetMaxRoommateNumber(maxWas);
                rm.SetRoommateType(type);
                rm.mHasThrownWelcomeParty = party;
            }
            w = c[kScrmWould] - w; f = c[kScrmWould + 1] - f; x = c[kScrmWould + 2] - x;
            bool? on = ModOn("secondroommate");
            bool setUp = in1 && max1 == 1 && x == 0;
            string verdict = setUp && on != true && w == 1 && f == 0 && !in2 && npc2 && max2 == 1 ? "BROKEN"
                : setUp && on == true && f == 1 && w == 0 && in2 && max2 == 2 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "secondroommate force (switch " + (on == true ? "on" : "off") + "): first in " + in1 + " (max " + max1 + "), second in " + in2 + " (max " + max2
                + "); would " + w + ", fixed " + f + ", errors " + x + "; verdict: " + verdict;
            r["would"] = w; r["fixed"] = f; r["errors"] = x;
            return r;
        }
    }
}

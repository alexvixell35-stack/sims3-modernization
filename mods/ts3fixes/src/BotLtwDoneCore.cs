namespace Ts3Fixes
{
    // Game-independent rules of BotLtwDone.cs (botltwdone / botltwdonehh, docs/2146).
    public static class BotLtwDoneCore
    {
        public const int kNone = 0, kWould = 1, kExempt = 2, kGo = 3;

        // A promised wish is about to run EA's ActiveDreamNode.OnCompletion:
        //   firstLtw: promised, a lifetime wish, and the Sim has not completed a lifetime wish yet (EA's very-fulfilled branch);
        //   refused:  BuffManager would refuse the Fulfilled moodlet for this Sim (EA's AddBuff bot rule: a robot with
        //             none of the buff's NeededTraitList traits), so EA's GetElement(Fulfilled) is null and
        //             SetVeryFulfilledText throws;
        //   player:   a household or selected Sim (unknown counts as household).
        // kNone: EA's body runs as it is (it works). kGo: EA's body runs on its regular-wish branch (lifetime wish
        // already marked completed), then the lifetime-wish notice is shown. kExempt / kWould: counted only.
        public static int Decide(bool on, bool hhOn, bool player, bool firstLtw, bool refused)
        {
            if (!firstLtw || !refused) return kNone;
            if (!on && !hhOn) return kWould;
            if (player) return hhOn ? kGo : kExempt;
            return on ? kGo : kWould;
        }
    }
}

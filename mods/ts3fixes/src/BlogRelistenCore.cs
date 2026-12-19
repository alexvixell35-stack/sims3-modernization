namespace Ts3Fixes
{
    // Game-independent rules of BlogRelisten.cs (blogrelisten / blogrelistenhh, docs/2116).
    public static class BlogRelistenCore
    {
        public const int kNone = 0, kWould = 1, kExempt = 2, kGo = 3;

        // What to do with a blogger's saved listener object (SocialNetworkingSkill.sBlogAppEventListener):
        //   hasListener: the field is set (EA's AddEventListeners returns early when it is);
        //   registered:  this session's EventTracker holds a kGetMailSuccess listener whose target is that object;
        //   player:      the blogger is a household or selected Sim (unknown counts as household).
        // kNone: nothing stale (no listener object yet: EA registers it when the blog app opens; or it is registered).
        // kGo: drop the stale object so EA's own AddEventListeners registers it again. kExempt / kWould: counted only.
        public static int Decide(bool on, bool hhOn, bool player, bool hasListener, bool registered)
        {
            if (!hasListener || registered) return kNone;
            if (!on && !hhOn) return kWould;
            if (player) return hhOn ? kGo : kExempt;
            return on ? kGo : kWould;
        }
    }
}

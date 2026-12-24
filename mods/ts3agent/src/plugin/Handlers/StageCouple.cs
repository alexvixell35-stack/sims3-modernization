using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Two test Sims become a couple, unmarried, the way EA's first kiss and "Go Steady" leave them. EA asks for all of it: a proposal, a wedding
    // and Exchange Rings only pass between partners when both live in this world (SocialTest.CanGetMarried), and WooHoo only after a kiss
    // (Sim.CanGetRomantic). The same file on every branch that needs it: change it on all of them or on none.
    public static partial class Handlers
    {
        static void TstgCouple(Sim a, Sim b)
        {
            LongTermRelationship r = Relationship.Get(a, b, true).LTR;
            r.SetLiking(100f);
            r.AddInteractionBit(LongTermRelationship.InteractionBits.HasMet | LongTermRelationship.InteractionBits.Romantic | LongTermRelationship.InteractionBits.Kissed);
            a.SimDescription.SetPartner(b.SimDescription);
            bool partners = a.Partner == b.SimDescription && b.Partner == a.SimDescription, woohoo = a.CanGetRomantic(b, true);
            if (!partners || !woohoo)
                throw new McpException("setup: the two test Sims are no couple (partners " + partners + ", EA allows WooHoo " + woohoo + ", liking " + Util.Round(r.Liking) + ", state " + r.CurrentLTR
                    + ", kissed " + r.HasInteractionBit(LongTermRelationship.InteractionBits.Kissed) + ")");
        }
    }
}

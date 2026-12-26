namespace Ts3Fixes
{
    // Game-independent rules of SeasonsFix1215.cs (docs/2064). Self-check: tools/selftest/ssnfix1215.
    public static class SeasonsFix1215Core
    {
        // springdancemail: EA calls FestivalTicket.GrantFestivalTickets only after Mailbox.AddMail delivered the sculpture. When the grant
        // fails (full inventory) EA's else-branch then puts the mailed sculpture into the inventory or destroys it and sends no win event.
        // Inside the judging, treat the failed grant as done so the sculpture stays in the mailbox and the win event goes out.
        public static bool GrantResult(bool grantOk, bool judging, bool on)
        {
            return grantOk || (judging && on);
        }
    }
}

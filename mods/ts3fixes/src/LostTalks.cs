using System;
using System.Collections.Generic;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // askrecipe, dismissrude (docs/12595, both on): of EA's 1,001 talks these two are complete and in no mood's or topic's list, so no Sim can ever use them. Each is
    // added to every list that holds its nearest relative. The lists are read from the game's data at start-up and never saved. Counters [120777] lists with
    // "Ask for Recipe" / [120778] lists with "Dismiss Rudely" / [120779] errors.
    public static partial class Fixes
    {
        const int kLtSlot = 120777;
        static readonly string[] sLtSwitch = { "askrecipe", "dismissrude" }, sLtTalk = { "Ask for Recipe", "Dismiss Rudely" }, sLtRelative = { "Trade Kitchen Secrets", "Insult" };

        // Instantiator, every world load, and the check after a switch changed
        internal static void LostTalksSync()
        {
            try
            {
                Dictionary<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>> stcs = sSavStcField == null ? null
                    : sSavStcField.GetValue(null) as Dictionary<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>>;
                Dictionary<string, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>> topics = sSavTopicField == null ? null
                    : sSavTopicField.GetValue(null) as Dictionary<string, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>>;
                for (int i = 0; i < sLtTalk.Length; i++)
                {
                    bool on = ShortcutOn(sLtSwitch[i]) && SavAdds(sLtTalk[i]);
                    int n = 0;
                    if (stcs != null) foreach (Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> d in stcs.Values) n += LtLists(d, sLtTalk[i], sLtRelative[i], on);
                    if (topics != null) foreach (Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> d in topics.Values) n += LtLists(d, sLtTalk[i], sLtRelative[i], on);
                    PatchCounters()[kLtSlot + i] = n;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLtSlot + 2]++; }
        }

        static int LtLists(Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> groups, string talk, string relative, bool on)
        {
            int n = 0;
            foreach (Dictionary<bool, List<string>> byTurn in groups.Values)
                foreach (List<string> list in byTurn.Values)
                {
                    if (!on) { list.Remove(talk); continue; }
                    int at = list.IndexOf(relative);
                    if (at < 0) continue;
                    if (!list.Contains(talk)) list.Insert(at + 1, talk);
                    n++;
                }
            return n;
        }
    }
}

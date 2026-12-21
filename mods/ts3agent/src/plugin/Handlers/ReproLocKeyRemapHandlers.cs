using System.Collections.Generic;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // repro_lockeyremap {key} (repro lockeyremap-forced, docs/2202). Test step: asks EA's Localization.LocalizeString for one
    // of the keys lockeyremap maps (a key EA code asks for that has no text; LocKeyRemapCore lists them), a compiled call, so
    // the swapped Localization.GetLocalizeSpeciesString runs as in game. Answer: {key, text, empty}. Switch off: EA's lookup
    // of the empty key (the would counter rises); on: the sibling key's text.
    public static partial class Handlers
    {
        static void RegisterReproLocKeyRemap() { Dispatcher.Register("repro_lockeyremap", ReproLocKeyRemap); }

        static object ReproLocKeyRemap(Args a)
        {
            RequireLive();
            string key = a.Str("key");
            string text = Localization.LocalizeString(key);
            Dictionary<string, object> r = Util.Obj();
            r["key"] = key;
            r["text"] = text;
            r["empty"] = string.IsNullOrEmpty(text) || text == key;
            return r;
        }
    }
}

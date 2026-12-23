using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // repro_lockeyremap {which: bff | game} (repro lockeyremap-forced, docs/2202). Test step: calls the private LocalizeString EA's
    // own code calls for the dropped-BFF notice (LongTermRelationship) or the console's Nerd tooltip
    // (VideoGameSystemBase.PlayVideoGameSystem), through a delegate, so the hooked method runs as in game. The notice and the tooltip
    // themselves are not shown. Answer: {which, text, empty}. Switch off: EA's empty text (the would counter rises); on: the
    // sibling key's text.
    public static partial class Handlers
    {
        delegate string LkrTextFn(string name, params object[] parameters);

        static void RegisterReproLocKeyRemap() { Dispatcher.Register("repro_lockeyremap", ReproLocKeyRemap); }

        static object ReproLocKeyRemap(Args a)
        {
            RequireLive();
            string which = a.Str("which");
            bool game = which == "game";
            Type t = game ? typeof(VideoGameSystemBase).GetNestedType("PlayVideoGameSystem", BindingFlags.NonPublic) : typeof(LongTermRelationship);
            MethodInfo m = t.GetMethod("LocalizeString", BindingFlags.Static | BindingFlags.NonPublic, null, new Type[] { typeof(string), typeof(object[]) }, null);
            LkrTextFn fn = (LkrTextFn)Delegate.CreateDelegate(typeof(LkrTextFn), m);  // bind-ok: private static methods with a body
            string text = fn(game ? "NotNerdyEnough" : "GaveUpBFF");
            Dictionary<string, object> r = Util.Obj();
            r["which"] = game ? "game" : "bff";
            r["text"] = text;
            r["empty"] = string.IsNullOrEmpty(text);
            return r;
        }
    }
}

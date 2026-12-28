using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // logichome (docs/2974, tuning kLogicHome, on): the script class of a new object is found at once.
    // ScriptProxy.TryCreateLogic makes a list of all loaded script assemblies and asks one after the other for the class, for every object
    // the game makes: a plate, a car, each object of a new world [measured, Icopolis: 6.5 ms a second at ultra speed]. The assembly that
    // had a class is asked alone the next time. Every script assembly is loaded before the first object is made, so the answer stays.
    public static partial class Fixes
    {
        static readonly int kSwLogicHome = SwSlot("logichome");
        static readonly Dictionary<string, Assembly> sLogicHome = new Dictionary<string, Assembly>();

        static void ApplyLogicHome()
        {
            Patch(typeof(ScriptCore.ScriptProxy), "TryCreateLogic", new[] { typeof(string) }, typeof(LogicHomeHook), "LogicHook", "LogicOrig");
        }

        public class LogicHomeHook
        {
            public IScriptLogic LogicHook(string className)
            {
                if (className == null || !SwOn(kSwLogicHome) || OnWorker()) return LogicOrig(className);
                Assembly home;
                if (sLogicHome.TryGetValue(className, out home)) return (IScriptLogic)home.CreateInstance(className);
                IScriptLogic made = LogicOrig(className);
                if (made != null) sLogicHome[className] = made.GetType().Assembly;
                return made;
            }
            public IScriptLogic LogicOrig(string className) { return null; }  // receives TryCreateLogic's original body
        }
    }
}

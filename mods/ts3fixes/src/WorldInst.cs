using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // worldinst (tuning kWorldInst, default on): each search for a Sim of another town asks the engine whether that Sim's world is installed. For a world made
    // by a player the engine looks through its folders: 70-86 ms in one step, twice in half an hour [measured, Icopolis, 1224bb and bc].
    // Worlds are not installed while the game runs: each world is asked for once, those of the known Sims while the world loads.
    partial class Fixes
    {
        static readonly int kSwWorldInst = SwSlot("worldinst");
        static readonly Dictionary<uint, bool> sWinKnown = new Dictionary<uint, bool>();
        static int sWinAsked;

        static void ApplyWorldInst()
        {
            if (!Patch(typeof(GameUtils), "IsWorldInstalled", new Type[] { typeof(WorldName) }, typeof(WinHook), "InstHook", "InstOrig")) return;
            World.OnWorldLoadFinishedEventHandler += delegate
            {
                if (!SwOn(kSwWorldInst)) return;
                WinHook.InstHook(WorldName.UserCreated);
                WinHook.InstHook(GameUtils.GetCurrentWorld());
                FieldInfo f = typeof(MiniSimDescription).GetField("sMiniSims", BindingFlags.Static | BindingFlags.NonPublic);
                Dictionary<ulong, MiniSimDescription> all = f == null ? null : f.GetValue(null) as Dictionary<ulong, MiniSimDescription>;
                if (all != null) foreach (MiniSimDescription m in all.Values) if (m != null) WinHook.InstHook(m.HomeWorld);
                DiagLine("worldinst: worlds known after the load " + sWinKnown.Count);
            };
        }

        public static class WinHook
        {
            public static bool InstHook(WorldName id)
            {
                bool r;
                if (!SwOn(kSwWorldInst) || OnWorker()) return InstOrig(id);
                if (sWinKnown.TryGetValue((uint)id, out r)) { if ((++sWinAsked & 0xFFFF) == 1024) DiagLine("worldinst: answered from memory " + sWinAsked); return r; }
                r = InstOrig(id);
                sWinKnown[(uint)id] = r;
                return r;
            }
            public static bool InstOrig(WorldName id) { return false; }  // receives GameUtils.IsWorldInstalled
        }
    }
}

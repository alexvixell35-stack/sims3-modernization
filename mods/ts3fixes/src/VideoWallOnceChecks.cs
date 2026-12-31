using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of VideoWallOnce.cs (docs/12640). Real: a video wall on the home lot and EA's own turn-on (twice) and turn-off, as "This House" does.
    // Forced: a forgotten broadcaster as an old save has it, then (load, a later step: the game must know the new wall) the step that runs at load.
    // The wall is deleted, which ends whatever is left.
    public static partial class Fixes
    {
        static FuturisticWall sVwoTest;
        static int sVwoOnce, sVwoTwice, sVwoOff;

        static FuturisticWall VwoMake(Sim me, string name)
        {
            return GlobalFunctions.CreateObject(name, ProductVersion.EP11, me.LotHome.EntryPoint(), 0, Vector3.UnitZ, null, null) as FuturisticWall;
        }
        static string VwoForce(Sim me)
        {
            string name = "futuristicWall6x1";
            FuturisticWall w = VwoMake(me, name);
            if (w == null) w = VwoMake(me, name = "futuristicWall3x1");
            if (w == null) return "no video wall; verdict: SETUP";
            {
                w.EnableDisableWall(true);
                int once = VwoOf(w, null).Count;
                w.EnableDisableWall(true);
                int twice = VwoOf(w, null).Count;
                w.EnableDisableWall(false);
                int off = VwoOf(w, null).Count;
                new ReactionBroadcaster(w, w.SceneryReactionBroadcastParams, (ReactionBroadcaster.BroadcastCallback)Bind(typeof(ReactionBroadcaster.BroadcastCallback), null,
                    typeof(FuturisticWall).GetMethod("SceneryReactionEnterCallback", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
                int save = VwoOf(w, null).Count;
                sVwoTest = w; sVwoOnce = once; sVwoTwice = twice; sVwoOff = off;
                return name + ", ready: " + (once == 1 && save == off + 1);
            }
        }
        static string VwoLoad()
        {
            FuturisticWall w = sVwoTest;
            if (w == null) return "no wall; verdict: SETUP";
            bool known = false;
            try
            {
                int once = sVwoOnce, twice = sVwoTwice, off = sVwoOff, save = VwoOf(w, null).Count;
                foreach (FuturisticWall o in Sims3.Gameplay.Queries.GetObjects<FuturisticWall>()) known |= ReferenceEquals(o, w);
                VwoLoaded(null, null);
                int loaded = VwoOf(w, null).Count;
                return "known to the game: " + known + ", broadcasters on: " + once + ", turned on again: " + twice + ", off: " + off + ", with one from a save: " + save + ", after load: " + loaded
                    + "; verdict: " + (!known || once != 1 || save != off + 1 ? "SETUP" : twice == 2 && off == 1 && loaded == 2 ? "BROKEN" : twice == 1 && off == 0 && loaded == 0 ? "FIXED" : "WRONG");
            }
            finally
            {
                foreach (ReactionBroadcaster rb in VwoOf(w, null)) rb.Dispose();
                w.Destroy();
                sVwoTest = null;
            }
        }

        public static object VideoWallOnceCheck(string what)
        {
            string line = "videowallonce " + what + " (switch " + (ShortcutOn("videowallonce") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + kVwoWould + "=" + (c[kVwoWould] > 0 ? 1 : 0) + ", done " + (kVwoWould + 1) + "=" + (c[kVwoWould + 1] > 0 ? 1 : 0) + ", errors " + (kVwoWould + 2) + "=" + c[kVwoWould + 2];
                else if (what == "load") line += VwoLoad();
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 4; i++) c[kVwoWould + i] = 0;
                    line += VwoForce(me);
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}

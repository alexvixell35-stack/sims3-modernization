using System;
using System.IO;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Harness check of BotStationPack.cs (docs/12647). Real: two Bot Making Stations, EA's StartScreenVFX/StopScreenVFX (what the animation events 210/220
    // call), EA's export into a real stream and its import into the second station. Forced: no Sim works there. make: the stations; force: the exports.
    public static partial class Fixes
    {
        static readonly BotMakingStation[] sBspTest = new BotMakingStation[2];

        // EA's export into a stream, as GameObject.CloneScriptData does it. null: EA said no; an exception of EA's comes through.
        static MemoryStream PackOut(GameObject o)
        {
            MemoryStream data = new MemoryStream();
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(new BinaryWriter(data));
            bool ok;
            try { ok = o.ExportContent(new ResKeyTable(), new ObjectIdTable(), w); }
            finally { w.Close(); }
            return ok ? data : null;
        }
        static bool PackIn(GameObject o, MemoryStream data)
        {
            PropertyStreamReader r = new PropertyStreamReader();
            data.Position = 0L;
            r.Open(new BinaryReader(data));
            try { return o.ImportContent(new ResKeyTable(), new ObjectIdTable(), r); }
            finally { r.Close(); }
        }

        static string BspTry(BotMakingStation from, BotMakingStation to)
        {
            try
            {
                MemoryStream data = PackOut(from);
                return data == null ? "refused" : PackIn(to, data) ? "ok" : "import refused";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { return ex.GetType().Name; }
        }
        static void BspDrop()
        {
            for (int i = 0; i < sBspTest.Length; i++)
            {
                if (sBspTest[i] != null) sBspTest[i].Destroy();
                sBspTest[i] = null;
            }
        }
        static string BspMake(Sim me)
        {
            BspDrop();
            for (int i = 0; i < sBspTest.Length; i++)
            {
                sBspTest[i] = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98DE0BuL, 0x319E4F1Du, 0xA0000000u), null, null) as BotMakingStation;
                if (sBspTest[i] == null) { BspDrop(); return "no station (Into the Future missing?); verdict: SETUP"; }
                sBspTest[i].SetPosition(me.LotHome.EntryPoint());
                sBspTest[i].AddToWorld();
            }
            return "two stations placed";
        }
        static string BspForce()
        {
            BotMakingStation a = sBspTest[0], b = sBspTest[1];
            if (a == null || b == null) return "no stations, run make first; verdict: SETUP";
            try
            {
                string fresh = BspTry(a, b);
                a.StartScreenVFX(false);
                object working = sBspContext.GetValue(a);
                string busy = BspTry(a, b);
                bool kept = ReferenceEquals(sBspContext.GetValue(a), working);
                a.StopScreenVFX();
                bool left = sBspContext.GetValue(a) != null && sBspDesign.GetValue(a) == null;
                if (working == null || !left || fresh != "ok") return "unused station: " + fresh + ", effect made " + (working != null) + ", left behind " + left + "; verdict: SETUP";
                string used = BspTry(a, b);
                kept &= ReferenceEquals(sBspContext.GetValue(a), working);
                return "unused: " + fresh + ", at work: " + busy + ", used: " + used + ", field kept: " + kept
                    + "; verdict: " + (!kept ? "WRONG" : used == "ok" && busy == "ok" ? "FIXED" : used == "NullReferenceException" ? "BROKEN" : "WRONG");
            }
            finally { b.StopScreenVFX(); BspDrop(); }  // the import starts the screen of b
        }

        public static object BotStationPackCheck(string what)
        {
            string line = "botstationpack " + what + " (switch " + (ShortcutOn("botstationpack") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + kBspWould + "=" + (c[kBspWould] > 0 ? 1 : 0) + ", done " + (kBspWould + 1) + "=" + (c[kBspWould + 1] > 0 ? 1 : 0) + ", errors " + (kBspWould + 2) + "=" + c[kBspWould + 2];
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (what == "make")
                {
                    for (int i = 0; i < 4; i++) c[kBspWould + i] = 0;
                    line += BspMake(me);
                }
                else line += BspForce();
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}

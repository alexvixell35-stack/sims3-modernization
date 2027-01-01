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
        static readonly BotMakingStation[] sBspdmlTest = new BotMakingStation[2];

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

        static string BspdmlTry(BotMakingStation from, BotMakingStation to)
        {
            try
            {
                MemoryStream data = PackOut(from);
                return data == null ? "refused" : PackIn(to, data) ? "ok" : "import refused";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { return ex.GetType().Name; }
        }
        static void BspdmlDrop()
        {
            for (int i = 0; i < sBspdmlTest.Length; i++)
            {
                if (sBspdmlTest[i] != null) sBspdmlTest[i].Destroy();
                sBspdmlTest[i] = null;
            }
        }
        static string BspdmlMake(Sim me)
        {
            BspdmlDrop();
            for (int i = 0; i < sBspdmlTest.Length; i++)
            {
                sBspdmlTest[i] = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98DE0BuL, 0x319E4F1Du, 0xA0000000u), null, null) as BotMakingStation;
                if (sBspdmlTest[i] == null) { BspdmlDrop(); return "no station (Into the Future missing?); verdict: SETUP"; }
                sBspdmlTest[i].SetPosition(me.LotHome.EntryPoint());
                sBspdmlTest[i].AddToWorld();
            }
            return "two stations placed";
        }
        static string BspdmlForce()
        {
            BotMakingStation a = sBspdmlTest[0], b = sBspdmlTest[1];
            if (a == null || b == null) return "no stations, run make first; verdict: SETUP";
            try
            {
                string fresh = BspdmlTry(a, b);
                a.StartScreenVFX(false);
                object working = sBspdmlContext.GetValue(a);
                string busy = BspdmlTry(a, b);
                bool kept = ReferenceEquals(sBspdmlContext.GetValue(a), working);
                a.StopScreenVFX();
                bool left = sBspdmlContext.GetValue(a) != null && sBspdmlDesign.GetValue(a) == null;
                if (working == null || !left || fresh != "ok") return "unused station: " + fresh + ", effect made " + (working != null) + ", left behind " + left + "; verdict: SETUP";
                string used = BspdmlTry(a, b);
                kept &= ReferenceEquals(sBspdmlContext.GetValue(a), working);
                return "unused: " + fresh + ", at work: " + busy + ", used: " + used + ", field kept: " + kept
                    + "; verdict: " + (!kept ? "WRONG" : used == "ok" && busy == "ok" ? "FIXED" : used == "NullReferenceException" ? "BROKEN" : "WRONG");
            }
            finally { b.StopScreenVFX(); BspdmlDrop(); }  // the import starts the screen of b
        }

        public static object BotStationPackCheck(string what)
        {
            string line = "botstationpack " + what + " (switch " + (ShortcutOn("botstationpack") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + kBspdmlWould + "=" + (c[kBspdmlWould] > 0 ? 1 : 0) + ", done " + (kBspdmlWould + 1) + "=" + (c[kBspdmlWould + 1] > 0 ? 1 : 0) + ", errors " + (kBspdmlWould + 2) + "=" + c[kBspdmlWould + 2];
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (what == "make")
                {
                    for (int i = 0; i < 4; i++) c[kBspdmlWould + i] = 0;
                    line += BspdmlMake(me);
                }
                else line += BspdmlForce();
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Objects.HobbiesSkills;

namespace Ts3Agent
{
    // Forced repros for docs/6001 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   artsoldnull_force: a canvas (one in the world, or a small one made for the test) whose painter id is unknown to this
    //                      world for the test, as after a library or Exchange import; trigger calls EA's NotifySellBase as
    //                      the consignment register does. BROKEN = it throws, so the caller never pays (would up); FIXED = it returns.
    // undo gives the canvas its painter back, or destroys the one made for the test.
    public static partial class Handlers
    {
        static void RegisterForceArtSoldNull()
        {
            Dispatcher.Register("artsoldnull_force", delegate (Args a) { return AsfqRun(a, 0); });
        }

        static readonly string[] kAsfqSwitch = { "artsoldnull" };
        static readonly int[] kAsfqWould = { 49620 };
        const BindingFlags kAsfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sAsfqBase;
        static bool sAsfqSet;
        static readonly FieldInfo sAsfqPainter = typeof(ImageObject).GetField("mPainterSimDescription", kAsfqAll);
        static EaselCanvas sAsfqCanvas;
        static SimDescription sAsfqOld;
        static ulong sAsfqOldId;
        static bool sAsfqMade;
        static string sAsfqThrew;

        static object AsfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kAsfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { AsfqUndo(); sAsfqSet = true; AsfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sAsfqSet; AsfqUndo(); return r; }
            if (!sAsfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 49622) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sAsfqBase = (int[])c.Clone(); AsfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sAsfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kAsfqWould[part];
            int would = c[ws] - sAsfqBase[ws], fixd = c[ws + 1] - sAsfqBase[ws + 1], err = c[ws + 2] - sAsfqBase[ws + 2];
            bool bug;
            string detail = AsfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void AsfqSetup(int part, Dictionary<string, object> r)
        {
            if (sAsfqPainter == null) throw new McpException("artsoldnull_force: ImageObject.mPainterSimDescription not found");
            foreach (EaselCanvas e in Sims3.Gameplay.Queries.GetObjects<EaselCanvas>()) if (e != null && !e.HasBeenDestroyed && e.UseCount == 0) { sAsfqCanvas = e; break; }
            if (sAsfqCanvas == null)
            {
                sAsfqCanvas = GlobalFunctions.CreateObjectOutOfWorld("EaselCanvasSmall") as EaselCanvas;
                sAsfqMade = sAsfqCanvas != null;
            }
            if (sAsfqCanvas == null) throw new McpException("artsoldnull_force: no canvas in the world and EaselCanvasSmall could not be created");
            sAsfqOld = sAsfqPainter.GetValue(sAsfqCanvas) as SimDescription; sAsfqOldId = sAsfqCanvas.PainterSimId;
            sAsfqPainter.SetValue(sAsfqCanvas, null); sAsfqCanvas.PainterSimId = 0x7fffffff00000001uL;  // no Sim has it
            if (sAsfqCanvas.Artist != null) throw new McpException("artsoldnull_force: the painter id is known");
            r["canvas"] = sAsfqCanvas.GetType().Name; r["made"] = sAsfqMade;
        }

        static void AsfqTrigger(int part, Dictionary<string, object> r)
        {
            sAsfqThrew = "";
            try { sAsfqCanvas.NotifySellBase(null, 100); }  // no seller: SoldFor runs, the seller's skills and events do not
            catch (Exception e) { sAsfqThrew = e.GetType().Name; }
            r["threw"] = sAsfqThrew;
        }

        static string AsfqRead(int part, out bool bug)
        {
            bug = sAsfqThrew.Length > 0;
            return sAsfqCanvas.GetType().Name + " with an unknown painter, sale notice " + (bug ? "threw " + sAsfqThrew : "completed");
        }

        static void AsfqUndo()
        {
            if (sAsfqCanvas != null && !sAsfqCanvas.HasBeenDestroyed)
            {
                if (sAsfqMade) sAsfqCanvas.Destroy();
                else { sAsfqPainter.SetValue(sAsfqCanvas, sAsfqOld); sAsfqCanvas.PainterSimId = sAsfqOldId; }
            }
            sAsfqCanvas = null; sAsfqOld = null; sAsfqOldId = 0; sAsfqMade = false; sAsfqThrew = "";
            sAsfqSet = false; sAsfqBase = null;
        }
    }
}

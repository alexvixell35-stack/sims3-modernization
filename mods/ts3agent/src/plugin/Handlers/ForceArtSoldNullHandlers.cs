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
            Dispatcher.Register("artsoldnull_force", delegate (Args a) { return AsfRun(a, 0); });
        }

        static readonly string[] kAsfSwitch = { "artsoldnull" };
        static readonly int[] kAsfWould = { 49620 };
        const BindingFlags kAsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sAsfBase;
        static bool sAsfSet;
        static readonly FieldInfo sAsfPainter = typeof(ImageObject).GetField("mPainterSimDescription", kAsfAll);
        static EaselCanvas sAsfCanvas;
        static SimDescription sAsfOld;
        static ulong sAsfOldId;
        static bool sAsfMade;
        static string sAsfThrew;

        static object AsfRun(Args a, int part)
        {
            RequireLive();
            string sw = kAsfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { AsfUndo(); sAsfSet = true; AsfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sAsfSet; AsfUndo(); return r; }
            if (!sAsfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 49622) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sAsfBase = (int[])c.Clone(); AsfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sAsfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kAsfWould[part];
            int would = c[ws] - sAsfBase[ws], fixd = c[ws + 1] - sAsfBase[ws + 1], err = c[ws + 2] - sAsfBase[ws + 2];
            bool bug;
            string detail = AsfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void AsfSetup(int part, Dictionary<string, object> r)
        {
            if (sAsfPainter == null) throw new McpException("artsoldnull_force: ImageObject.mPainterSimDescription not found");
            foreach (EaselCanvas e in Sims3.Gameplay.Queries.GetObjects<EaselCanvas>()) if (e != null && !e.HasBeenDestroyed && e.UseCount == 0) { sAsfCanvas = e; break; }
            if (sAsfCanvas == null)
            {
                sAsfCanvas = GlobalFunctions.CreateObjectOutOfWorld("EaselCanvasSmall") as EaselCanvas;
                sAsfMade = sAsfCanvas != null;
            }
            if (sAsfCanvas == null) throw new McpException("artsoldnull_force: no canvas in the world and EaselCanvasSmall could not be created");
            sAsfOld = sAsfPainter.GetValue(sAsfCanvas) as SimDescription; sAsfOldId = sAsfCanvas.PainterSimId;
            sAsfPainter.SetValue(sAsfCanvas, null); sAsfCanvas.PainterSimId = 0x7fffffff00000001uL;  // no Sim has it
            if (sAsfCanvas.Artist != null) throw new McpException("artsoldnull_force: the painter id is known");
            r["canvas"] = sAsfCanvas.GetType().Name; r["made"] = sAsfMade;
        }

        static void AsfTrigger(int part, Dictionary<string, object> r)
        {
            sAsfThrew = "";
            try { sAsfCanvas.NotifySellBase(null, 100); }  // no seller: SoldFor runs, the seller's skills and events do not
            catch (Exception e) { sAsfThrew = e.GetType().Name; }
            r["threw"] = sAsfThrew;
        }

        static string AsfRead(int part, out bool bug)
        {
            bug = sAsfThrew.Length > 0;
            return sAsfCanvas.GetType().Name + " with an unknown painter, sale notice " + (bug ? "threw " + sAsfThrew : "completed");
        }

        static void AsfUndo()
        {
            if (sAsfCanvas != null && !sAsfCanvas.HasBeenDestroyed)
            {
                if (sAsfMade) sAsfCanvas.Destroy();
                else { sAsfPainter.SetValue(sAsfCanvas, sAsfOld); sAsfCanvas.PainterSimId = sAsfOldId; }
            }
            sAsfCanvas = null; sAsfOld = null; sAsfOldId = 0; sAsfMade = false; sAsfThrew = "";
            sAsfSet = false; sAsfBase = null;
        }
    }
}

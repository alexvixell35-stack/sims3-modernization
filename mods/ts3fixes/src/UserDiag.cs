using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;


namespace Ts3Fixes
{
    // docs/188 (ts3native [UserDiag]): at every world load a few lines for ts3native.log, so a player's log answers the
    // first triage questions: this mod's version and settings in effect, world size, the script assemblies loaded.
    // Transport: ts3native's text channel, Route.GetOption2 with RouteOption2 bits 63 + 58 + 57 + 56 (top byte 0x87; 0x86 is the stuck-check PROBE mark), op in
    // bits 48-55 (0 begin, 1 four ASCII bytes in bits 0-31, 2 end), bits 32-47 free for an op's second value (the scope ops'
    // routefail interaction id, RouteFailLog.cs RflIaId). Without ts3native (or with [UserDiag] off) the first
    // message is answered false and nothing more is sent. Logging only: reads, never writes game state.
    public static partial class Fixes
    {
        const ulong kDiagBits = 0x8700000000000000UL;

        static bool DiagSend(int op, uint v, ushort hi = 0) { return sYieldProbe.GetOption2((ScriptCore.Route.RouteOption2)(kDiagBits | (ulong)(uint)op << 48 | (ulong)hi << 32 | v)); }

        // One log line (ASCII; anything else becomes '?' on the native side), at most 470 characters.
        static bool DiagLine(string s)
        {
            if (!DiagSend(0, 0)) return false;
            int n = Math.Min(s.Length, 470);
            for (int i = 0; i < n; i += 4)
            {
                uint v = 0;
                for (int k = 0; k < 4 && i + k < n; k++) v |= (uint)(s[i + k] & 0xFF) << (8 * k);
                if (!DiagSend(1, v)) return false;
            }
            return DiagSend(2, 0);
        }

        // Items joined by ", " into lines that start with head (a long list becomes several lines).
        static bool DiagList(string head, List<string> items)
        {
            StringBuilder b = new StringBuilder(head);
            int start = b.Length;
            foreach (string it in items)
            {
                if (b.Length > start && b.Length + it.Length + 2 > 460)
                {
                    if (!DiagLine(b.ToString())) return false;
                    b.Length = start;
                }
                if (b.Length > start) b.Append(", ");
                b.Append(it);
            }
            return b.Length == start || DiagLine(b.ToString());
        }

        static readonly string[] kEaAssemblies = { "mscorlib", "System", "System.Xml", "ScriptCore", "SimIFace", "Sims3Metadata",
            "Sims3GameplaySystems", "Sims3GameplayObjects", "Sims3StoreObjects", "UI" };

        static string ShortMvid(Assembly a)  // AutShadow.cs Mvid, first 8 hex
        {
            try { return Mvid(a).Substring(0, 8); } catch (Exception) { return "?"; }
        }

        // Called from Instantiator's world-quit handler (menu, travel, another save, exit): ts3native [GC] BlackListCapKB
        // puts the lenient black-list cap back for the load screen (gcgrow.cpp; "world:" below makes it strict again).
        public static void DiagWorldQuit() { FarSurfaceWorld(false); try { LotHubWorldQuit(); } catch (Exception) { } RflSummary("world quit"); sRflCmds.Clear(); BtForget(0); AfcClear(); DiagLine("world quit"); }

        // Called from Instantiator's world-load handler.
        public static void DiagWorldLoad()
        {
            try { LotHubWorldLoad(); } catch (Exception) { }  // LotHub.cs (CP-2): first, so OnWorldChange runs without ts3native too; its poll task starts next frame, after the "world:" line below cleared the native lot queue
            RflWorldLoad();  // docs/197 §7
            AfcClear();  // autonomyfailcooldown: in memory only, never carried into another world
            try { DoorGenWorldLoad(); } catch (Exception) { }  // DoorGen.cs: arm ts3native DoorMemoX=3 when switch doorgen is on
            try { DoorShareWorldLoad(); } catch (Exception) { }  // DoorShare.cs (docs/674): after doorgen, which it needs
            try { ActDelayWorldLoad(); } catch (Exception) { }  // ActDelay.cs (docs/684): open records of the world just left
            try { RhExitShareWorldLoad(); } catch (Exception) { }  // RhExitShare.cs: exit-slot grant times of the world just left (switch rhexitshareclear)
            try { RouteRelaxWorldLoad(); } catch (Exception) { }  // RouteRelax.cs (docs/675): followerlasttry's per-Sim try memo
            try { FglFamilyWorldLoad(); } catch (Exception) { }  // FglFamily.cs (docs/931): fglnmemo entries
            try { LaneAWorldLoad(); } catch (Exception) { }  // LaneA.cs (docs/321 §10, CP-3/CP-4): lot hub consumers, all switches off by default
            sFglWaits.Clear();  // FridgeBusy.cs: fridgeline's open waits of the world just left
            sFglFills.Clear();  // FridgeBusy.cs: fridgelinefill's per-Sim fill counts
            // settings in effect: every tunable of Instantiator (the player's tuning), then any runtime test switch
            try { BathroomWaitWorldLoad(); } catch (Exception) { }  // BathroomWait.cs: toilet retrigger when switch bathroomwait is on
            List<string> on = new List<string>(), off = new List<string>();
            foreach (FieldInfo f in typeof(Instantiator).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (f.IsLiteral) continue;
                object v = f.GetValue(null);
                if (v is bool) ((bool)v ? on : off).Add(f.Name);
                else on.Add(f.Name + "=" + v);
            }
            if (!DiagLine("ts3fixes " + Instantiator.Version + " build " + ShortMvid(typeof(Fixes).Assembly) + ", " + on.Count + " settings on/valued, " + off.Count + " off")) return;
            DiagList("settings on: ", on);
            List<string> sw = new List<string>();
            Dictionary<string, bool> d = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (d != null) foreach (KeyValuePair<string, bool> kv in d) sw.Add(kv.Key + "=" + (kv.Value ? "on" : "off"));
            if (sw.Count > 0) DiagList("test switches (override the settings): ", sw);
            if (sRsTuned != null) DiagLine(sRsTuned);   // docs/370 §154: the readslice tuned line (AppliedLog never reaches ts3native.log)

            // world size
            int lots = 0, residential = 0, occupied = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                lots++;
                if (lot.IsResidentialLot) residential++;
                if (lot.Household != null) occupied++;
            }
            int households = 0, members = 0, active = 0;
            foreach (Household h in Household.sHouseholdList) { households++; members += h.NumMembers; }
            Household ah = Household.ActiveHousehold;
            if (ah != null) active = ah.NumMembers;
            uint objects = 0;
            try { objects = Sims3.Gameplay.Queries.CountObjects<GameObject>(); } catch (Exception) { }
            string world = "?";
            try { world = Sims3.SimIFace.World.GetWorldFileName(); } catch (Exception) { }
            DiagLine("world: " + world + ", lots " + lots + " (residential " + residential + ", with a household " + occupied + "), households "
                + households + " with " + members + " Sims (active household " + active + "), Sims in the world " + LotManager.Actors.Count
                + ", objects " + objects);

            // script assemblies other than the game's (NRaas and other script mods), name version mvid
            List<string> asm = new List<string>();
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                AssemblyName n = a.GetName();
                if (Array.IndexOf(kEaAssemblies, n.Name) >= 0) continue;
                asm.Add(n.Name + " " + n.Version + " " + ShortMvid(a));
            }
            DiagList("script assemblies (" + asm.Count + "): ", asm);
            FarSurfaceWorld(true);  // docs/900 FX-1 (FarSurface.cs): last, after the lot hub and the world line; [Far] Surface=0: one question per session, no line
        }
    }
}

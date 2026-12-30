using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // Test-only ops for the forced clouding tests A2 (kCloudedTimeStatue, kCloudedHolidayLights, kCloudedProtestPage), docs/handoff/clouding-gaps-a2-1219.md.
    // Reached only through CloudedBornCheck("gapa2-..."), never by the game. Each op only makes the situation; EA's and our product code do
    // the work under test. Household, selected and unknown-scope Sims and lots are refused (UdPlayer / TlHousehold).
    public static partial class Fixes
    {
        static ulong sGa2LightsLot, sGa2ProtestLot;
        static int sGa2Protest6163;
        static ImprovedProtestSituation sGa2Protest;
        static object sGa2LastDay;

        static string GapsA2Check(string op)
        {
            string r;
            try { r = GapsA2Run(op); } catch (Exception x) { r = "gapa2: " + op + " threw " + x.GetType().Name + ": " + x.Message; }
            DiagLine("cloudedborn: " + r);
            return r;
        }

        static string GapsA2Run(string op)
        {
            if (op == "gapa2-portal") return Ga2Portal();
            if (op == "gapa2-lights-set") return Ga2LightsSet();
            if (op == "gapa2-lights-out") return Ga2LightsOut();
            if (op == "gapa2-lights-poll") return Ga2LightsPoll();
            if (op == "gapa2-protest") return Ga2Protest(false);
            if (op == "gapa2-protest-poll") return Ga2Protest(true);
            if (op.StartsWith("gapa2-pin:")) return Ga2Pin(op.Substring(10));
            if (op == "gapa2-unpin") return Ga2Unpin("op");
            return "gapa2: REFUSED unknown op " + op;
        }

        // Test-only protest-lot pin (from build 55703f334, lost on 432e3fe13): ProtestPage pins its picked lot, since the must-load scan
        // pages it in once the situation exists; the pin ends at the protest hook (CatchupTimed.cs) or the gapa2-unpin op. While set it makes
        // CbBackedOff true for that one lot, so must-load / fill / holder page-ins skip it. Armed only by a repro op; a lot that is not a
        // non-household community lot when consulted is never held (unknown scope = household). Players never reach it.
        static ulong sGa2Pin;
        static bool Ga2Pinned(ulong id)
        {
            Lot l = LotManager.GetLot(id);
            return l != null && l.IsCommunityLot && !TlHousehold(l);
        }
        static bool Ga2Held(ulong id) { return sGa2Pin != 0 && id == sGa2Pin && Ga2Pinned(id); }   // CbBackedOff and the fill scan
        static string Ga2Pin(string arg)
        {
            ulong id;
            if (!RcParse(arg, out id) || id == 0) return "gapa2: pin REFUSED bad lot id";
            Lot l = LotManager.GetLot(id);
            if (l != null && !Ga2Pinned(id)) return "gapa2: pin REFUSED not a non-household community lot";
            sGa2Pin = id;
            return "gapa2: pin lot=0x" + id.ToString("X16") + " armed loaded=" + (l != null ? 1 : 0);
        }
        static string Ga2Unpin(string why)
        {
            ulong was = sGa2Pin;
            sGa2Pin = 0;
            return "gapa2: unpin lot=0x" + was.ToString("X16") + " why=" + why + " born=" + (was != 0 && CbIndex(was) >= 0 ? 1 : 0);
        }

        // TimeStatue: EA's own portal intro (near the home mailbox), now instead of 12:00-14:00 of day 1. TrySpawnTimePortal Sleeps, so it
        // never runs inline here (2026-12-20: inline it threw at Simulator.Sleep after clearing EA's alarm and left an out-of-world portal
        // per poll). As the repro's game-1 steps: intro hour 0 (test tuning, in memory only), then EA's ClearIntroAlarm + SetupIntroAlarm,
        // which queue TrySpawnTimePortal on EA's own OneShotFunction task. Queued again only after a sim hour or in a new game (clock went back),
        // so a spawn still sleeping is never doubled. Later polls report the portal EA made.
        static float sGa2PortalAt = -1f;
        static string Ga2Portal()
        {
            if (GameUtils.IsFutureWorld()) return "gapa2: portal REFUSED future world";
            if (Sims3.Gameplay.Objects.Miscellaneous.TimePortal.TimePortalExists()) return "gapa2: portal exists before=1 spawned=0";
            float h = SimClock.ElapsedTime(TimeUnit.Hours);
            if (sGa2PortalAt >= 0f && h >= sGa2PortalAt && h - sGa2PortalAt < 1f) return "gapa2: portal exists before=0 spawned=0 queued=wait";
            Type tp = typeof(Sims3.Gameplay.Objects.Miscellaneous.TimePortal);
            const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo f = tp.GetField("kPortalIntroStartTime", st);
            MethodInfo clear = tp.GetMethod("ClearIntroAlarm", st, null, Type.EmptyTypes, null);
            MethodInfo setup = tp.GetMethod("SetupIntroAlarm", st, null, Type.EmptyTypes, null);
            if (f == null || clear == null || setup == null) return "gapa2: portal FAIL members not found field=" + (f != null ? 1 : 0) + " clear=" + (clear != null ? 1 : 0) + " setup=" + (setup != null ? 1 : 0);
            f.SetValue(null, 0);
            clear.Invoke(null, null);   // drop EA's pending RepeatSpawnPortalAlarm: one spawn task only
            setup.Invoke(null, null);   // CanRunIntroSpawn now true: EA queues OneShotFunction(TrySpawnTimePortal)
            sGa2PortalAt = h;
            return "gapa2: portal exists before=0 spawned=0 queued=1";
        }

        // HolidayLights: light one loaded NPC home (EA's own SetHolidayHouseLightsColor, our hook records it), then force its re-cloud
        // as a normal re-cloud job ("recloud:<lot>", RcBegin) so its answer is kept; "lights-poll" reads it. The household guard of the
        // frozen page-out may cancel the job (a household reader of the lot: "REFUSED frozen lot cancelled (household)"); the poll then
        // lights the next candidate and begins again, at most kGa2LightsTries homes, then HOLLOW naming every refusal.
        // "recloud-in" then pages the lot in (the hook's out/in lines), "lights-read" reads the engine.
        const int kGa2LightsTries = 5;
        static readonly Dictionary<ulong, bool> sGa2LightsTried = new Dictionary<ulong, bool>();
        static string sGa2LightsJob, sGa2LightsRefused = "";

        static string Ga2LightsSet()
        {
            sGa2LightsTried.Clear(); sGa2LightsRefused = ""; sGa2LightsJob = null;
            return Ga2LightsPick();
        }

        // a loaded NPC home with no household link: not the active household's, no household / selected / unknown-scope Sim on it
        // (FarLotExempt), no Sim on it in a situation with the household or linked to a household interaction (HhLinkedNpc);
        // an empty lot first (a Sim at home can refuse the take-out). Lots tried in this repro are skipped.
        static string Ga2LightsPick()
        {
            sGa2LightsLot = 0;
            Lot pick = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsResidentialLot || l.Household == null || TlHousehold(l) || CbIndex(l.LotId) >= 0) continue;
                if (sGa2LightsTried.ContainsKey(l.LotId) || FarLotExempt(l)) continue;
                bool linked = false, empty = true;
                foreach (Sim s in l.GetAllActors()) { empty = false; if (HhLinkedNpc(s, null)) { linked = true; break; } }
                foreach (Sims3.Gameplay.CAS.SimDescription d in l.Household.AllSimDescriptions) if (d.CreatedSim != null && HhLinkedNpc(d.CreatedSim, null)) { linked = true; break; }
                if (linked) continue;
                if (pick == null || empty) pick = l;
                if (empty) break;
            }
            if (pick == null) return "gapa2: lights-set FAIL no loaded NPC home" + (sGa2LightsRefused.Length > 0 ? " left; refused " + sGa2LightsRefused : "");
            sGa2LightsLot = pick.LotId;
            sGa2LightsTried[pick.LotId] = true;
            pick.SetHolidayHouseLightsColor(true, false, 1, 1f, 1f, 1f);
            sTlCheckLot = sGa2LightsLot;   // lights-read of CloudedSpawnerCheck reads the same lot
            return "gapa2: lights-set ok lot=0x" + sGa2LightsLot.ToString("X16") + " recorded=" + (sTlLights.ContainsKey(sGa2LightsLot) ? 1 : 0);   // no suffix: repro and queue regexes end at recorded=1$
        }

        static string Ga2LightsOut()
        {
            if (sGa2LightsLot == 0) return "gapa2: lights-out FAIL no lot lit";
            Lot l = LotManager.GetLot(sGa2LightsLot);
            if (l == null || TlHousehold(l)) return "gapa2: lights-out REFUSED household or gone";
            string op = "recloud:0x" + sGa2LightsLot.ToString("X16");
            string a = RcHarness(op);
            if (a != "recloud: begun " + op) return "gapa2: lights-out lot=0x" + sGa2LightsLot.ToString("X16") + " answer=" + a;
            sGa2LightsJob = op;
            return "gapa2: lights-out lot=0x" + sGa2LightsLot.ToString("X16") + " begun try=" + sGa2LightsTried.Count;
        }

        // the kept answer of the lights job: running, out, or a refusal; a household cancel moves to the next candidate
        static string Ga2LightsPoll()
        {
            if (sGa2LightsJob == null) return "gapa2: lights-poll FAIL no job begun";
            string id = "lot=0x" + sGa2LightsLot.ToString("X16");
            string a = RcAnswerOf(sGa2LightsJob);
            if (a == null) return "gapa2: lights-poll " + id + " running" + (sRcJob == sGa2LightsJob ? "" : " (slot " + (sRcJob ?? "none") + ")");
            if (!a.StartsWith("recloud: REFUSED frozen lot cancelled (household)")) return "gapa2: lights-poll " + id + " answer=" + a;
            sGa2LightsRefused += (sGa2LightsRefused.Length > 0 ? "; " : "") + "0x" + sGa2LightsLot.ToString("X16") + " (household cancel)";
            sGa2LightsJob = null;
            if (sGa2LightsTried.Count >= kGa2LightsTries) return "gapa2: lights-poll HOLLOW " + sGa2LightsTried.Count + " homes refused: " + sGa2LightsRefused;
            string set = Ga2LightsPick();
            DiagLine("cloudedborn: " + set);   // the next lights-set line: the repro's out/in log_match pairs on it
            if (!set.StartsWith("gapa2: lights-set ok")) return "gapa2: lights-poll HOLLOW " + set.Substring(7) + "; refused " + sGa2LightsRefused;
            string o = Ga2LightsOut();
            if (sGa2LightsJob == null) return "gapa2: lights-poll HOLLOW next " + o.Substring(7) + "; refused " + sGa2LightsRefused;
            return "gapa2: lights-poll " + id + " household cancel, next " + o.Substring(7);
        }

        // ProtestPage: EA's ImprovedProtestSituation.Create on a born community lot for an NPC organizer, starting in one sim hour. EA's own
        // alarm then runs StartImprovedProtest.Run, whose hook (kCloudedProtestPage) pages the lot in: counter 6163. Poll reads the counter delta.
        static string Ga2Protest(bool poll)
        {
            int[] c = PatchCounters();
            if (poll)
            {
                Lot lp = sGa2ProtestLot == 0 ? null : LotManager.GetLot(sGa2ProtestLot);
                int d = c[6163] - sGa2Protest6163;
                if (d > 0 && sGa2Protest != null) { try { sGa2Protest.Exit(); } catch (Exception) { } sGa2Protest = null; }
                return "gapa2: protest-poll lot=0x" + sGa2ProtestLot.ToString("X16") + " 6163delta=" + d + " born=" + (CbIndex(sGa2ProtestLot) >= 0 ? 1 : 0) + " loaded=" + (lp != null ? 1 : 0);
            }
            Lot target = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || CbIndex(l.LotId) < 0 || TlHousehold(l)) continue;
                string st = l.CommercialLotSubType.ToString();
                if (st.IndexOf("Park", StringComparison.OrdinalIgnoreCase) >= 0 || st.IndexOf("City", StringComparison.OrdinalIgnoreCase) >= 0) { target = l; break; }
                if (target == null) target = l;
            }
            if (target == null) return "gapa2: protest FAIL no born community lot";
            Sim organizer = null;
            foreach (Sim s in LotManager.Actors)
                if (!UdPlayer(s) && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsServicePerson) { organizer = s; break; }
            if (organizer == null) return "gapa2: protest FAIL no NPC organizer";
            if (ImprovedProtestSituation.FindProtest(target) != null) return "gapa2: protest FAIL a protest is planned there";
            sGa2Protest6163 = c[6163];
            sGa2ProtestLot = target.LotId;
            sGa2Pin = target.LotId;   // test-only pin: the must-load scan pages the lot in as soon as the situation exists; ends at the protest hook
            DateAndTime start = SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 1f);
            sGa2Protest = ImprovedProtestSituation.Create(organizer, target, start, 0, ImprovedProtestSituationType.StandardProtest, ImprovedProtestCauses.AgainstAtoms);
            return "gapa2: protest created=" + (sGa2Protest != null ? 1 : 0) + " lot=0x" + sGa2ProtestLot.ToString("X16") + " sub=" + target.CommercialLotSubType + " organizer=" + organizer.FullName;
        }
    }
}

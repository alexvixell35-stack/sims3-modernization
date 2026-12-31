// docs/12392 section 1: "is this Sim the player's?" for the clouding question only (may it keep a far, unseen lot loaded, may it leave).
// Narrower than IsPlayerSim, which is unchanged and stays the test for teleports, faked results and save-data changes elsewhere.
using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        const int kCqMemoMax = 4096, kCqLinesPerMin = 32;
        static readonly Dictionary<ulong, Household> sCqWas = new Dictionary<ulong, Household>();   // description id: the active household it was seen in. Memory only
        static readonly Dictionary<ulong, byte> sCqLast = new Dictionary<ulong, byte>();
        static long sCqMinute; static int sCqLines, sCqMore;

        // true = household scope for the clouding question; why is never null. Sim thread only
        internal static bool CqHousehold(Sim s, out string why)
        {
            int code;
            SimDescription d = null;
            try
            {
                if (s == null || s.HasBeenDestroyed) code = CloudScopeCore.kGone;
                else { d = s.SimDescription; code = CqCode(d, s); }
            }
            catch (Exception) { code = CloudScopeCore.kThrew; }
            why = CloudScopeCore.Name(code);
            if (Instantiator.kCloudedScopeLog) CqLog(d, s, code);
            return CloudScopeCore.Household(code);
        }

        // the same for a Sim without a body (page-in, save)
        internal static bool CqHouseholdDesc(SimDescription d, out string why)
        {
            int code;
            try { code = CqCode(d, d == null ? null : d.CreatedSim); }
            catch (Exception) { code = CloudScopeCore.kThrew; }
            why = CloudScopeCore.Name(code);
            return CloudScopeCore.Household(code);
        }

        // world load and world unload only
        internal static void CqReset() { sCqWas.Clear(); sCqLast.Clear(); sCqMinute = 0; sCqLines = sCqMore = 0; }

        static int CqCode(SimDescription d, Sim s)
        {
            bool live = GameStates.IsLiveState;
            Household act = Household.ActiveHousehold;
            bool selected = s != null && (s == PlumbBob.SelectedActor || (d != null && s.IsSelectable));
            if (!live || act == null || selected || d == null)
                return CloudScopeCore.Decide(false, live, act == null, selected, d == null, false, false, false, false, false, false);
            Household hh = d.Household;
            ulong id = d.SimDescriptionId;
            bool same = hh != null && (hh == act || hh == GameStates.TravelHousehold);
            bool dead = d.IsDead || d.DeathStyle != SimDescription.DeathType.None, genie = d.IsGenie;
            // EA parks urn ghosts (Urnstone.GhostSpawn) and lamp genies (CreateGenie) in the NPC household: that names no owner,
            // so they are asked like a Sim without a household [verified, EA 1.69 S:1292501-1292504, S:552485-552498]
            bool none = hh == null || (!same && (dead || genie) && hh == Household.NpcHousehold);
            if (same)
            {
                if (sCqWas.Count >= kCqMemoMax) sCqWas.Clear();
                sCqWas[id] = act;
            }
            else if (!none) sCqWas.Remove(id);
            if (!none) return CloudScopeCore.Decide(false, true, false, false, false, false, same, false, false, false, false);
            Household was;
            bool wasHh = sCqWas.TryGetValue(id, out was) && was == act;
            bool kin = !wasHh && CqKin(d, act);
            bool linked = !wasHh && !kin && s != null && HhLinkedNpc(s, s.CurrentInteraction);
            bool record = !wasHh && !kin && !linked && CqRecord(d, dead, genie);
            return CloudScopeCore.Decide(false, true, false, false, false, true, false, wasHh, kin, linked, record);
        }

        static bool CqKin(SimDescription d, Household act)
        {
            if (CqIn(d.Partner, act)) return true;
            Genealogy g = d.Genealogy;
            if (g == null) return false;
            if (g.Spouse != null && CqIn(g.Spouse.SimDescription, act)) return true;
            return CqAnyIn(g.Parents, act) || CqAnyIn(g.Children, act) || CqAnyIn(g.GetSiblings(), act);
        }
        static bool CqAnyIn(IEnumerable<Genealogy> l, Household act)
        {
            if (l != null) foreach (Genealogy g in l) if (g != null && CqIn(g.SimDescription, act)) return true;
            return false;
        }
        static bool CqIn(SimDescription d, Household act) { return d != null && d.Household == act; }

        // whose dead is this: the born-urn rule (BuOwnId); no grave found = the player's
        static bool CqRecord(SimDescription d, bool dead, bool genie)
        {
            Urnstone u = dead ? Urnstone.FindGhostsGrave(d) : null;
            return CloudScopeCore.Record(dead, u != null, u != null && u.PlayerMoveable, u != null && BuOwnId(u.mOriginalHouseholdId), genie);
        }

        // one line per Sim and change of answer; over the limit only counted
        static void CqLog(SimDescription d, Sim s, int code)
        {
            try
            {
                ulong id = d == null ? 0 : d.SimDescriptionId;
                byte last;
                if (sCqLast.TryGetValue(id, out last) && last == code) return;
                if (sCqLast.Count >= kCqMemoMax) sCqLast.Clear();
                sCqLast[id] = (byte)code;
                long min = CbNowUs() / 60000000;
                if (min != sCqMinute)
                {
                    if (sCqMore > 0) DiagLine("cloudscope-more: " + sCqMore);
                    sCqMinute = min; sCqLines = sCqMore = 0;
                }
                if (sCqLines >= kCqLinesPerMin) { sCqMore++; return; }
                sCqLines++;
                DiagLine(CqLine(d, s, code));
            }
            catch (Exception) { }   // a log line never decides anything
        }
        static string CqLine(SimDescription d, Sim s, int code)
        {
            Lot lot = s == null || s.HasBeenDestroyed ? null : s.LotCurrent;
            return "cloudscope: sim=" + (d == null ? 0 : d.SimDescriptionId).ToString("X") + " name=" + (d == null ? "?" : OtherSimsCore.OneLine(d.FullName))
                + " household=" + (CloudScopeCore.Household(code) ? "1" : "0") + " why=" + CloudScopeCore.Name(code) + " lot=" + (lot == null ? 0 : lot.LotId).ToString("X");
        }

        // agent: reflect_call Ts3Fixes.Fixes.CloudScopeCheck <sim id hex>. Read-only; the line of docs/12392 1.3 whatever the log switch says
        public static string CloudScopeCheck(string simId)
        {
            Sim s = OsFind(simId);
            string why;
            bool hh = CqHousehold(s, out why);
            string r = s == null ? "cloudscope: no such Sim " + simId : CqLine(s.SimDescription, s, CqCodeOf(why));
            DiagLine(r);
            return r + (hh ? "" : " may-leave");
        }
        static int CqCodeOf(string why) { for (int i = 0; i <= CloudScopeCore.kNoHh; i++) if (CloudScopeCore.Name(i) == why) return i; return CloudScopeCore.kThrew; }
    }
}
// mutant: ["selectable Sim not selected"," || (d != null && s.IsSelectable)",""]
// mutant: ["selected Sim asked for its household","if (!live || act == null || selected || d == null)","if (!live || act == null || d == null)"]
// mutant: ["travel household let go"," || hh == GameStates.TravelHousehold",""]
// mutant: ["no household read as other household","bool none = hh == null || (","bool none = ("]
// mutant: ["kin never asked","bool kin = !wasHh && CqKin(d, act);","bool kin = false;"]
// mutant: ["household link never asked","bool linked = !wasHh && !kin && s != null && HhLinkedNpc(s, s.CurrentInteraction);","bool linked = false;"]
// mutant: ["record never asked","bool record = !wasHh && !kin && !linked && CqRecord(d, dead, genie);","bool record = false;"]
// mutant: ["partner not kin","if (CqIn(d.Partner, act)) return true;",""]
// mutant: ["spouse not kin","if (g.Spouse != null && CqIn(g.Spouse.SimDescription, act)) return true;",""]
// mutant: ["children not kin"," || CqAnyIn(g.Children, act)",""]
// mutant: ["siblings not kin"," || CqAnyIn(g.GetSiblings(), act)",""]
// mutant: ["destroyed Sim read as no household","code = CloudScopeCore.kGone;","code = CloudScopeCore.kNoHh;"]
// mutant: ["death style not dead"," || d.DeathStyle != SimDescription.DeathType.None",""]
// mutant: ["memo never written","sCqWas[id] = act;","sCqWas.Remove(id);"]
// mutant: ["no description without a body let go","code = CqCode(d, d == null ? null : d.CreatedSim);","code = d == null ? CloudScopeCore.kNoHh : CqCode(d, d.CreatedSim);"]
// mutant: ["moveable grave ignored","u != null && u.PlayerMoveable","false"]
// mutant: ["own grave id ignored","u != null && BuOwnId(u.mOriginalHouseholdId)","false"]

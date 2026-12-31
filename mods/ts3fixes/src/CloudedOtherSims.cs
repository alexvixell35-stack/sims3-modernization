// docs/12392 section 2: one question per Sim for the types the visitor clear leaves out, the exits' bookkeeping and the test pass.
// A Sim leaves by EA's own exit for its type; no record of ours goes into a save; nothing here clouds a lot, makes a body or waits.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        internal struct OsAnswer { public int Type; public int Act; public string Why; }
        static OsAnswer OsHold(int type, string why) { OsAnswer a = new OsAnswer(); a.Type = type; a.Act = OtherSimsCore.kHold; a.Why = why; return a; }

        sealed class OsExit { public Sim S; public Lot L; public int Type; public double T0; public ulong Id; public string Name; }
        sealed class OsRound { public RtMovers M; public Dictionary<Sim, bool> Carriers; public List<Lot> Lots = new List<Lot>(); public int Next; public List<Vector3> Anchors; public Vector3 Cam, Eye; }
        const long kOsRoundUs = 10000000;
        const int kOsLinesPerMin = 64;
        static readonly List<OsExit> sOsExits = new List<OsExit>();
        static readonly Dictionary<ulong, int> sOsLeaving = new Dictionary<ulong, int>();   // lot: round of its last exit
        static readonly Dictionary<string, bool> sOsFailed = new Dictionary<string, bool>();   // Sim + lot: its exit timed out, held this session
        static readonly Dictionary<ulong, string> sOsSaid = new Dictionary<ulong, string>();
        static OsRound sOsRound; static long sOsNext, sOsMinute; static int sOsLines;

        // world load and unload
        static void OsReset() { sOsVisitSeen.Clear(); sOsExits.Clear(); sOsLeaving.Clear(); sOsFailed.Clear(); sOsSaid.Clear(); sOsPairs.Clear(); sOsVhCars.Clear(); sOsVhDrivers.Clear(); sOsVhAsked.Clear(); sOsRound = null; sOsNext = sOsMinute = 0; sOsLines = 0; CqReset(); OsRhReset(); OsHeldReset(); OsFvReset(); OsDeathReset(); OsBuReset(); MuReset(); }

        static int OsNow() { return (int)(CbNowUs() / kOsRoundUs); }   // rounds by the clock: they go on when the pass is off
        // for the trigger: the lot is not paged out in the round of an exit nor in the next one
        internal static bool OsLeavingHolds(ulong lotId)
        {
            int r;
            return sOsLeaving.TryGetValue(lotId, out r) && OtherSimsCore.LeavingHolds(r, OsNow());
        }

        // the same for the trigger step and the page-out job: null = free, else the reason. A throw refuses the lot
        internal static string OsLeavingHolds(Lot lot)
        {
            try { return OsLeavingHolds(lot.LotId) ? "a Sim is leaving (retry)" : null; }
            catch (Exception x) { return "leaving check threw " + x.GetType().Name + " (retry)"; }
        }

        // read-only. The household question comes first
        internal static OsAnswer OsAsk(Sim s, Lot lot, Dictionary<Sim, bool> carriers)
        {
            OsAnswer a;
            try { a = OsAskBody(s, lot, carriers); }
            catch (Exception x) { a = OsHold(OtherSimsCore.kNotMine, "threw " + x.GetType().Name); }
            OsLog(s, lot, a.Type, OtherSimsCore.ActName(a.Act), a.Why, false);
            return a;
        }

        static OsAnswer OsAskBody(Sim s, Lot lot, Dictionary<Sim, bool> carriers)
        {
            string why;
            if (CqHousehold(s, out why)) return OsHold(OtherSimsCore.kNotMine, "household:" + why);
            int type = OsType(s, carriers, why == CloudScopeCore.Name(CloudScopeCore.kNoHh));
            if (!Instantiator.kCloudedOtherSims) return OsHold(type, "off");
            foreach (OsExit e in sOsExits) if (e.S == s) return OsHold(e.Type, "leaving");
            OsAnswer a = OsTiedAsk(s, lot);
            if (a.Act == OtherSimsCore.kPass)
            {
                if (type == OtherSimsCore.kNotMine) { a.Type = type; a.Why = "not one of these types"; return a; }
                OsAnswer h;
                // mummy and vehicle have no service situation: asked before the type rules; the checks below still apply
                if (type != OtherSimsCore.kService && type != OtherSimsCore.kMummy && type != OtherSimsCore.kGhost && OsHeldAsk(s, lot, out h)) a = h;
                else
                {
                    string by = OsHeldBy(s, type);
                    if (by == null && !TownieUnseen(s, null)) return OsHold(type, "seen");
                    a = type == OtherSimsCore.kMummy ? OsMummyAsk() : type == OtherSimsCore.kService ? OsServiceAsk(s, lot) : type == OtherSimsCore.kGhost ? OsGhostAsk(s, lot, type) : OsIsMover(type) ? OsMoverAsk(s, lot, type, carriers) : type == OtherSimsCore.kGenie ? OsGenieAsk(s) : OsRoleAsk(s, lot, type);
                    if (by != null) return OsHold(type, "held back: " + by + ", " + a.Why);
                }
            }
            if (a.Act != OtherSimsCore.kLeave && a.Act != OtherSimsCore.kPush) return a;
            why = OsHeldBy(s, a.Type);
            if (why != null) return OsHold(a.Type, "held back: " + why + ", " + a.Why);
            if (!TownieUnseen(s, null)) return OsHold(a.Type, "seen");
            if (a.Act == OtherSimsCore.kPush) return a;   // in a slot by nature, nobody is destroyed
            if (OsInSlot(s, carriers)) return OsHold(a.Type, "slot");
            if (sOsFailed.ContainsKey(s.SimDescription.SimDescriptionId + "/" + lot.LotId)) return OsHold(a.Type, "an exit failed here");
            return a;
        }

        // the hold list entry for this Sim: its type, or the kind in it (service.<EA ServiceType>, staff.<EA RoleType>)
        static string OsHeldBy(Sim s, int type)
        {
            string sub = null;
            if (type == OtherSimsCore.kService)
            {
                ServiceSituation ss = ServiceSituation.FindServiceSituationInvolving(s);
                if (ss != null && ss.Service != null) sub = ss.Service.ServiceType.ToString();
            }
            else if (type == OtherSimsCore.kStaff && s.SimDescription.AssignedRole != null) sub = s.SimDescription.AssignedRole.Type.ToString();
            return OtherSimsCore.HeldBy(type, sub, Instantiator.kCloudedOtherSimsHold);
        }

        static bool OsIsMover(int t) { return t == OtherSimsCore.kUnicorn || t == OtherSimsCore.kVehicle || t == OtherSimsCore.kRider || t == OtherSimsCore.kCarrier || t == OtherSimsCore.kHomeless; }

        // the Sim's own type; a tie is OsTiedAsk's answer and is asked first
        static int OsType(Sim s, Dictionary<Sim, bool> carriers, bool noHh)
        {
            SimDescription d = s.SimDescription;
            Household hh = d.Household;
            Role role = d.AssignedRole;
            Sim on = s.Parent as Sim;
            bool carries = carriers.ContainsKey(s), special = hh == null || hh.IsSpecialHousehold;
            bool rides = (on != null && on.SimDescription.IsHorse) || (carries && d.IsHorse);
            return OtherSimsCore.Mummy(OtherSimsCore.Type(false, ServiceSituation.FindServiceSituationInvolving(s) != null, OsIsGhost(d), d.IsGenie, d.IsDeer, d.IsRaccoon, d.IsUnicorn && special,
                role != null && role.Type == Role.RoleType.Paparazzi, role != null && (role.Type == Role.RoleType.Tourist || role.Type == Role.RoleType.Explorer), role != null,
                rides, carries || on != null, s.Parent is Sims3.Gameplay.Objects.Vehicles.Vehicle, noHh || (!special && hh.LotHome == null)), d.IsTombMummy);
        }

        // a destroy takes the Sim in the slot with it: nobody in a slot or with a Sim in one leaves
        static bool OsInSlot(Sim s, Dictionary<Sim, bool> carriers) { return s.Parent != null || carriers.ContainsKey(s); }

        static Dictionary<Sim, bool> OsCarriers(Sim[] all)
        {
            Dictionary<Sim, bool> c = new Dictionary<Sim, bool>();
            foreach (Sim s in all) { Sim p = s == null || s.HasBeenDestroyed ? null : s.Parent as Sim; if (p != null) c[p] = true; }
            return c;
        }

        // starts the exit of the type; false = could not start, the lot stays
        internal static bool OsLeave(Sim s, Lot lot, OsAnswer a)
        {
            string why;
            if (CqHousehold(s, out why)) { OsLog(s, lot, a.Type, "failed", "household-touched", true); return false; }
            bool ok = false; string no = "not started";
            try
            {
                if (a.Act != OtherSimsCore.kLeave || !Instantiator.kCloudedOtherSims) no = "not asked to leave";
                else if (OsInSlot(s, OsCarriers(Sims3.Gameplay.Queries.GetObjects<Sim>()))) no = "slot";
                else
                {
                    OsExit e = new OsExit();
                    e.S = s; e.L = lot; e.Type = a.Type; e.T0 = SimClock.ElapsedTime(TimeUnit.Minutes); e.Id = s.SimDescription.SimDescriptionId; e.Name = s.FullName;
                    // both noted before the exit: a rule that throws half way still keeps the lot loaded
                    sOsLeaving[lot.LotId] = OsNow();
                    sOsExits.Add(e);
                    ok = a.Type == OtherSimsCore.kMummy ? MuTake(s, lot, out no) : a.Type == OtherSimsCore.kTied ? OsTiedLeave(s, lot) : a.Type == OtherSimsCore.kService ? OsServiceLeave(s, lot)
                       : a.Type == OtherSimsCore.kGhost ? OsGhostLeave(s, lot) : OsIsMover(a.Type) ? OsMoverLeave(s, lot, a.Type) : OsRoleLeave(s, lot, a.Type);
                    if (!ok) sOsExits.Remove(e);
                }
            }
            catch (Exception x) { ok = false; no = "threw " + x.GetType().Name; }   // the exit stays noted: the time-out holds the type here
            OsLog(s, lot, a.Type, ok ? "leave" : "failed", ok ? "started" : no, true);
            return ok;
        }

        // sim step. The exits are followed whoever started them; the pass itself is the test driver until the fold
        static void OsStep()
        {
            OsRhStep();   // before the switch test: ends what RH started
            OsBuStep();   // before the switch test: brings back a butler who left
            if (!Instantiator.kCloudedOtherSims) return;
            try
            {
                OsPollExits();
                OsPollPairs();
                if (Instantiator.kCloudedOtherSimsOwnPass) OsPass(CbNowUs());
            }
            catch (Exception x) { sOsRound = null; DiagLine("other-sims-pass: threw " + x.GetType().Name); }
        }

        static void OsPollExits()
        {
            for (int i = sOsExits.Count - 1; i >= 0; i--)
            {
                OsExit e = sOsExits[i];
                bool gone = e.S.HasBeenDestroyed;
                int r = OtherSimsCore.Exit(gone, !gone && e.S.LotCurrent == e.L, SimClock.ElapsedTime(TimeUnit.Minutes) - e.T0, Instantiator.kCloudedOtherSimsLeaveMin);
                if (r == OtherSimsCore.kExitWait) { sOsLeaving[e.L.LotId] = OsNow(); continue; }   // the round the body goes in counts, not the round of the ask
                sOsExits.RemoveAt(i);
                if (r == OtherSimsCore.kExitTimeout) sOsFailed[e.Id + "/" + e.L.LotId] = true;
                OsWrite(e.Type, e.Name, e.Id, e.L.LotId, r == OtherSimsCore.kExitLeft ? "left" : "failed", r == OtherSimsCore.kExitLeft ? (gone ? "body gone" : "off the lot") : "timeout");
            }
        }

        static void OsPass(long now)
        {
            if (!RtGate(now, false)) { sOsRound = null; return; }
            OsRound r = sOsRound;
            if (r == null)
            {
                if (now < sOsNext) return;
                sOsNext = now + kOsRoundUs;
                r = new OsRound(); r.Anchors = RtAnchors();
                if (r.Anchors == null) return;
                r.Cam = CameraController.GetTarget(); r.Eye = CameraController.GetPosition();
                foreach (Lot l in LotManager.AllLots) r.Lots.Add(l);
                Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>();
                r.M = RtScan(all); r.Carriers = OsCarriers(all);
                sOsRound = r;
                return;
            }
            long until = now + RecloudTriggerCore.kSliceUs;
            // shortcut: the slice bound applies between lots only, as in the visitor counter; slice inside a lot if step times show it
            while (r.Next < r.Lots.Count)
            {
                Lot lot = r.Lots[r.Next++];
                List<Sim> push = new List<Sim>();
                bool clear = OsFarUnseen(r, lot) && !OsDeathPass(lot) && OsMayClear(lot, r.M, r.Carriers, null, push);
                List<Vehicle> pushed = new List<Vehicle>();
                for (int i = 0; i < push.Count && i < Instantiator.kCloudedOtherSimsPerRound; i++)
                {
                    Vehicle v = push[i].HasBeenDestroyed ? null : OsVhOf(push[i]);
                    if (v == null) OsPairPush(push[i], lot, r.Carriers);
                    else if (!pushed.Contains(v)) { pushed.Add(v); OsVhPush(v, lot); }
                }
                if (clear)
                {
                    // the round's scan can be old: whoever arrived since is asked too, then the exits start in this step. One lot per round
                    sOsRound = null;
                    Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>();
                    List<KeyValuePair<Sim, OsAnswer>> go = new List<KeyValuePair<Sim, OsAnswer>>();
                    if (!OsMayClear(lot, RtScan(all), OsCarriers(all), go, null)) return;
                    for (int i = 0; i < go.Count && i < Instantiator.kCloudedOtherSimsPerRound; i++) OsLeave(go[i].Key, lot, go[i].Value);
                    return;
                }
                if (CbNowUs() >= until) return;
            }
            sOsRound = null;
        }

        static bool OsFarUnseen(OsRound r, Lot lot)
        {
            if (lot == null || lot.IsWorldLot) return false;
            ulong id = lot.LotId;
            if (CbIndex(id) >= 0 || RcIsOut(id) || PlHeld(id) || FarLotExempt(lot) || RtSeen(lot)) return false;
            float dA = float.MaxValue;
            foreach (Vector3 a in r.Anchors) dA = Math.Min(dA, CldDist(a, lot));
            return RecloudTriggerCore.Far(dA, CldDist(r.Cam, lot), CldDist(r.Eye, lot), RtOutM(), RtCamM());
        }

        // every holder is asked, by RtNpcHold's holder tests; one hold, one pass or one household Sim and nobody is asked to leave
        static bool OsMayClear(Lot lot, RtMovers m, Dictionary<Sim, bool> carriers, List<KeyValuePair<Sim, OsAnswer>> go, List<Sim> push)
        {
            float[] b = new float[4];
            float[] box = HpBox(lot, out b[0], out b[1], out b[2], out b[3]) ? b : null;
            int holders = 0, hold = 0, household = 0;
            RkScanBegin();
            try
            {
                foreach (RtMover x in m.L)
                {
                    Sim s = x.S;
                    if (s.HasBeenDestroyed) continue;
                    if (CloudedRhCloudCore.StaysInside(RkHiddenOn(s, lot), false, RkStays(lot.LotId, s))) continue;
                    bool on = s.LotCurrent == lot || RcSimUses(s, lot) != null;
                    bool far = !on && box != null && (x.Routing || x.V != null) && !RecloudTriggerCore.BlindHolds(x.At.x, x.At.z, box, x.Hh, kCldFarM);
                    if (!on && (far || !(RtRouteTo(x, lot, CbNowUs() + RecloudTriggerCore.kSliceUs) || ((RtCrossOn() || x.Hh) && RtCrosses(x, box))))) continue;
                    holders++;
                    string why;
                    if (CqHousehold(s, out why)) { household++; break; }
                    OsAnswer a = OsAsk(s, lot, carriers);
                    if (a.Act == OtherSimsCore.kPush && push != null) push.Add(s);
                    if (a.Act != OtherSimsCore.kLeave) hold++;   // kPass: the visitor clear's Sim, a hold here
                    else if (go != null) go.Add(new KeyValuePair<Sim, OsAnswer>(s, a));
                }
            }
            finally { sRkScan = null; }
            if (household > 0 && push != null) push.Clear();   // the lot stays anyway: nobody on it is touched
            return OtherSimsCore.LotMayClear(holders, hold, household);
        }

        // one line per decision that changes, one per exit
        static void OsLog(Sim s, Lot lot, int type, string act, string why, bool always)
        {
            try
            {
                SimDescription d = s == null ? null : s.SimDescription;
                ulong id = d == null ? 0 : d.SimDescriptionId, l = lot == null ? 0 : lot.LotId;
                string now = type + "|" + act + "|" + why + "|" + l, last;
                if (!always && sOsSaid.TryGetValue(id, out last) && last == now) return;
                if (sOsSaid.Count >= kCqMemoMax) sOsSaid.Clear();
                sOsSaid[id] = now;
                long min = CbNowUs() / 60000000;
                if (min != sOsMinute) { sOsMinute = min; sOsLines = 0; }
                if (!always && sOsLines++ >= kOsLinesPerMin) { sOsSaid.Remove(id); return; }   // said at the next ask instead
                OsWrite(type, d == null ? "?" : d.FullName, id, l, act, why);
            }
            catch (Exception) { }   // a log line never decides anything
        }
        static void OsWrite(int type, string name, ulong id, ulong lot, string act, string why)
        {
            DiagLine("other-sims: type=" + OtherSimsCore.TypeName(type) + " sim=" + OtherSimsCore.OneLine(name) + " id=" + id.ToString("X") + " lot=" + lot.ToString("X") + " act=" + act + " why=" + OtherSimsCore.OneLine(why));
        }

        static Sim OsFind(string hex)
        {
            ulong id;
            if (!ulong.TryParse((hex ?? "").Replace("0x", ""), System.Globalization.NumberStyles.HexNumber, null, out id)) return null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.SimDescription != null && s.SimDescription.SimDescriptionId == id) return s;
            return null;
        }

        // agent: reflect_call Ts3Fixes.Fixes.OtherSimsCheck "ask <sim hex>" | "lot <lot hex>" | "services". Read-only, starts no exit
        public static string OtherSimsCheck(string what)
        {
            string[] p = (what ?? "").Split(' ');
            Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>();
            Dictionary<Sim, bool> carriers = OsCarriers(all);
            ulong lot = 0;
            if (p[0] == "lot" && (p.Length < 2 || !ulong.TryParse(p[1].Replace("0x", ""), System.Globalization.NumberStyles.HexNumber, null, out lot))) return "other-sims: bad lot id";
            Sim one = p[0] == "ask" && p.Length > 1 ? OsFind(p[1]) : null;
            string r = "other-sims-check: " + what;
            foreach (Sim s in all)
            {
                if (s == null || s.HasBeenDestroyed || s.LotCurrent == null) continue;
                bool pick = p[0] == "ask" ? s == one : p[0] == "lot" ? s.LotCurrent.LotId == lot : p[0] == "services" && ServiceSituation.FindServiceSituationInvolving(s) != null;
                if (!pick) continue;
                OsAnswer a = OsAsk(s, s.LotCurrent, carriers);
                r += " | " + OtherSimsCore.OneLine(s.FullName) + " " + OtherSimsCore.TypeName(a.Type) + " " + OtherSimsCore.ActName(a.Act) + " " + a.Why;
            }
            DiagLine(r);
            return r;
        }
    }
}
// mutant: ["a throw in the ask may leave","catch (Exception x) { a = OsHold(OtherSimsCore.kNotMine, \"threw \" + x.GetType().Name); }","catch (Exception x) { a = OsHold(OtherSimsCore.kNotMine, \"threw \" + x.GetType().Name); a.Act = OtherSimsCore.kLeave; }"]
// mutant: ["off still asks","if (!Instantiator.kCloudedOtherSims) return OsHold(type, \"off\");",""]
// mutant: ["leaving Sim asked again","foreach (OsExit e in sOsExits) if (e.S == s) return OsHold(e.Type, \"leaving\");",""]
// mutant: ["hold list ignored before the rule","if (by != null) return OsHold(type, \"held back: \" + by + \", \" + a.Why);","if (by == \"\") return OsHold(type, \"held back: \" + by + \", \" + a.Why);"]
// mutant: ["hold list ignored after the rule","if (why != null) return OsHold(a.Type, \"held back: \" + why + \", \" + a.Why);","if (why == \"\") return OsHold(a.Type, \"held back: \" + why + \", \" + a.Why);"]
// mutant: ["seen Sim leaves","if (!TownieUnseen(s, null)) return OsHold(a.Type, \"seen\");",""]
// mutant: ["slot ignored in the ask","if (OsInSlot(s, carriers)) return OsHold(a.Type, \"slot\");",""]
// mutant: ["failed exit tried again","if (sOsFailed.ContainsKey(s.SimDescription.SimDescriptionId + \"/\" + lot.LotId)) return OsHold(a.Type, \"an exit failed here\");",""]
// mutant: ["staff kind not read","else if (type == OtherSimsCore.kStaff && s.SimDescription.AssignedRole != null) sub = s.SimDescription.AssignedRole.Type.ToString();",""]
// mutant: ["a hold answer leaves","if (a.Act != OtherSimsCore.kLeave || !Instantiator.kCloudedOtherSims) no","if (!Instantiator.kCloudedOtherSims) no"]
// mutant: ["household Sim does not hold the lot","{ household++; break; }","{ break; }"]
// mutant: ["a pass is not a hold","if (a.Act != OtherSimsCore.kLeave) hold++;","if (a.Act == OtherSimsCore.kHold) hold++;"]
// mutant: ["a throw in the exit counts as started","catch (Exception x) { ok = false; no = ","catch (Exception x) { ok = true; no = "]
// mutant: ["newcomers not asked again","if (!OsMayClear(lot, RtScan(all), OsCarriers(all), go, null)) return;","OsMayClear(lot, RtScan(all), OsCarriers(all), go, null);"]
// mutant: ["waiting exit frees the lot","{ sOsLeaving[e.L.LotId] = OsNow(); continue; }","{ continue; }"]
// mutant: ["timed-out exit not held","if (r == OtherSimsCore.kExitTimeout) sOsFailed[e.Id + \"/\" + e.L.LotId] = true;",""]
// mutant: ["rider or carrier not in a slot","return s.Parent != null || carriers.ContainsKey(s);","return s.Parent != null;"]

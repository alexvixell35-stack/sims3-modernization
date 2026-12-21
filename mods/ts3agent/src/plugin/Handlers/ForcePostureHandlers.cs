using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Objects.Seating;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros of ts3fixes cancelkeepseat / standdedupe / rockkeep and their hh variants (CancelKeepSeat.cs, docs/991
    // §3, §5, §6; repros cancelkeepseat-force, standdedupe-force, rockkeep-force). Test set-up only.
    // <sw>_force {op: "setup", who: "npc"|"hh"}: picks an idle teen-or-older human Sim (npc: another household, not
    //   selectable; hh: the active household), places a free seat 2 m in front of it (a dining chair; a rocking chair for
    //   rockkeep), pushes EA's Sit (Rock for rockkeep) on it and snapshots the counters.
    // {op: "trigger"}: needs the Sim settled on that seat (else McpException: the set-up failed), then runs the push of EA's
    //   own caller, with EA's own GetStandingTransition, through InteractionQueue.AddNext (the hooked method):
    //   cancelkeepseat: InteractionQueue.ProcessOneInteraction's CancelExternal branch (head locked and not running, the Sim
    //     has CancelExternal, the hidden Stand pushed, nothing queued behind); fields restored right after the call.
    //   standdedupe: TV.WatchTV's horror-channel loop for a Sim with two matching traits (the Stand pushed twice).
    //   rockkeep: the tail of RockingChair.Rock.Run with a second Rock queued next (the get-up pushed at High priority).
    // {op: "read"}: "line" = "<sw> force (switch off|on): hh on|off, <facts>, counters ...; verdict: BROKEN|FIXED|NOBUG"
    //   + counter deltas since setup. {op: "clean"}: cancels the Sim's queue, resets it if still seated, removes free seats.
    public static partial class Handlers
    {
        static void RegisterForcePosture()
        {
            Dispatcher.Register("cancelkeepseat_force", delegate(Args a) { return ForcePosture(a, "cancelkeepseat"); });
            Dispatcher.Register("standdedupe_force", delegate(Args a) { return ForcePosture(a, "standdedupe"); });
            Dispatcher.Register("rockkeep_force", delegate(Args a) { return ForcePosture(a, "rockkeep"); });
        }

        static Sim sFpSim;
        static GameObject sFpSeat;
        static readonly List<GameObject> sFpSeats = new List<GameObject>();
        static int[] sFpC0;
        static string sFpCase = "", sFpWho = "", sFpFacts = "", sFpVerdict = "";

        // counter slots per fix: would, fixed, seen (errors 6726 shared), CancelKeepSeat.cs
        static int[] FpSlots(string sw)
        {
            if (sw == "cancelkeepseat") return new int[] { 6722, 6721, 6720 };
            if (sw == "standdedupe") return new int[] { 6730, 6729, 6728 };
            return new int[] { 6733, 6732, 6731 };
        }

        static bool FpIdle(Sim x)
        {
            return x != null && !x.HasBeenDestroyed && x.InWorld && x.SimDescription != null && x.SimDescription.IsHuman
                && x.SimDescription.TeenOrAbove && x.Household != null && x.Posture == x.Standing && x.Parent == null
                && x.InteractionQueue != null && x.InteractionQueue.TransitionInteraction == null;
        }

        static GameObject FpMakeSeat(bool rocking, Vector3 pos, Vector3 fwd)
        {
            string key = rocking ? "rocking" : "chairdining";
            foreach (BuildBuyProduct p in Catalog())
            {
                string n = (p.ObjectInstanceName ?? "").ToLowerInvariant();
                if (n.IndexOf(key) < 0) continue;
                GameObject go = null;
                try { go = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (go == null) continue;
                if (rocking ? !(go is RockingChair) : !(go is ChairDining)) { go.Destroy(); continue; }
                go.SetPosition(pos);
                go.SetForward(fwd);
                go.AddToWorld();
                return go;
            }
            throw new McpException("posture force setup: no " + (rocking ? "RockingChair (Generations content missing?)" : "ChairDining") + " in the catalog");
        }

        static object ForcePosture(Args a, string sw)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 6734) throw new McpException(sw + "_force: ts3fixes counters 6720-6734 missing (ts3fixes without CancelKeepSeat.cs loaded?)");
            Dictionary<string, object> r = Util.Obj();
            bool rk = sw == "rockkeep";
            if (op == "setup")
            {
                bool hh = a.Str("who", "npc") == "hh";
                Sim pick = null;
                foreach (Sim x in new List<Sim>(LotManager.Actors))
                {
                    if (!FpIdle(x)) continue;
                    bool inHh = x.Household == Household.ActiveHousehold;
                    if (hh ? inHh : BoatGoneNpc(x)) { pick = x; break; }
                }
                if (pick == null) throw new McpException(sw + "_force setup: no idle teen+ human " + (hh ? "household" : "NPC") + " Sim in the world");
                pick.InteractionQueue.CancelAllInteractions();
                Vector3 fwd = pick.ForwardVector;
                Vector3 pos = pick.Position + fwd * 2f;
                pos.y = World.GetTerrainHeight(pos.x, pos.z);
                GameObject seat = FpMakeSeat(rk, pos, fwd * -1f);
                sFpSeats.Add(seat);
                InteractionDefinition def = rk ? RockingChair.Rock.Singleton : Sit.Singleton;
                InteractionInstance sit = def.CreateInstance(seat, pick, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                if (sit == null || !pick.InteractionQueue.Add(sit)) throw new McpException(sw + "_force setup: EA refused the " + (rk ? "Rock" : "Sit") + " push on the new seat");
                sFpSim = pick; sFpSeat = seat; sFpCase = sw; sFpWho = hh ? "household" : "npc";
                sFpC0 = (int[])c.Clone();
                sFpFacts = ""; sFpVerdict = "";
                r["sim"] = pick.FullName; r["who"] = sFpWho; r["seat"] = seat.GetType().Name;
                return r;
            }
            if (op == "trigger")
            {
                Sim s = sFpSim;
                GameObject seat = sFpSeat;
                if (s == null || seat == null || sFpCase != sw) throw new McpException(sw + "_force trigger: run setup first");
                InteractionQueue q = s.InteractionQueue;
                Posture p = s.Posture;
                string pn = p != null ? p.GetType().Name : "none";
                if (s.HasBeenDestroyed || seat.HasBeenDestroyed || p == null || p.Container != seat || q.TransitionInteraction != null)
                    throw new McpException(sw + "_force trigger: " + s.FullName + " did not settle on the seat (posture " + pn + ", transition " + (q.TransitionInteraction != null) + "): set-up failed");
                string who = s.FullName + " (" + sFpWho + ")";
                if (sw == "cancelkeepseat")
                {
                    if (p.GetType() != typeof(SittingPosture) || s.Parent == null) throw new McpException("cancelkeepseat_force trigger: posture " + pn + ", not a plain SittingPosture on the seat");
                    const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
                    FieldInfo fl = typeof(InteractionQueue).GetField("mIsHeadInteractionLocked", inst), fa = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", inst);
                    if (fl == null || fa == null) throw new McpException("cancelkeepseat_force trigger: InteractionQueue head fields not found");
                    object l0 = fl.GetValue(q), a0 = fa.GetValue(q);
                    bool had = s.HasExitReason(ExitReason.CancelExternal);
                    InteractionInstance st = p.GetStandingTransition();
                    if (st == null) throw new McpException("cancelkeepseat_force trigger: EA gave no standing transition");
                    st.Hidden = true;
                    try
                    {
                        fl.SetValue(q, true); fa.SetValue(q, false);
                        s.AddExitReason(ExitReason.CancelExternal);
                        q.AddNext(st);
                    }
                    finally
                    {
                        fl.SetValue(q, l0); fa.SetValue(q, a0);
                        if (!had) s.RemoveExitReason(ExitReason.CancelExternal);
                    }
                    bool queued = FpHas(q, st);
                    sFpFacts = who + " seated on " + seat.GetType().Name + ", cancel-branch Stand with nothing queued behind: " + (queued ? "Stand queued (stands up)" : "Stand dropped (stays seated)");
                    sFpVerdict = queued ? "BROKEN" : "FIXED";
                }
                else if (sw == "standdedupe")
                {
                    if (!(p is SittingPosture)) throw new McpException("standdedupe_force trigger: posture " + pn + ", not sitting");
                    InteractionInstance s1 = p.GetStandingTransition(), s2 = p.GetStandingTransition();
                    if (s1 == null || s2 == null) throw new McpException("standdedupe_force trigger: EA gave no standing transition");
                    q.AddNext(s1);
                    q.AddNext(s2);
                    int n = (FpHas(q, s1) ? 1 : 0) + (FpHas(q, s2) ? 1 : 0);
                    sFpFacts = who + " seated on " + seat.GetType().Name + ", horror-channel Stand pushed twice: " + n + " Stand(s) queued";
                    sFpVerdict = n >= 2 ? "BROKEN" : n == 1 ? "FIXED" : "NOBUG";
                }
                else
                {
                    InteractionInstance head = q.GetHeadInteraction();
                    if (!(p is RockingChair.RockingPosture) || !(head is RockingChair.Rock)) throw new McpException("rockkeep_force trigger: posture " + pn + ", head " + (head != null ? head.GetType().Name : "none") + ": not rocking");
                    InteractionInstance again = RockingChair.Rock.Singleton.CreateInstance(seat, s, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                    if (again == null || !q.Add(again)) throw new McpException("rockkeep_force trigger: EA refused the second Rock");
                    InteractionInstance st = p.GetStandingTransition();
                    if (st == null) throw new McpException("rockkeep_force trigger: EA gave no standing transition");
                    st.SetPriority(InteractionPriorityLevel.High);
                    q.AddNext(st);
                    bool queued = FpHas(q, st);
                    sFpFacts = who + " rocking with a second Rock queued, Rock's get-up pushed: " + (queued ? "GetOutOfChair queued (gets out and back in)" : "get-up dropped (rocks on)");
                    sFpVerdict = queued ? "BROKEN" : "FIXED";
                }
                r["facts"] = sFpFacts;
                return r;
            }
            if (op == "clean")
            {
                List<object> done = new List<object>();
                Sim s = sFpSim;
                if (s != null && !s.HasBeenDestroyed)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (s.Posture != null && s.Posture.Container != null && sFpSeats.Contains(s.Posture.Container as GameObject)) { s.SetObjectToReset(); done.Add("reset " + s.FullName); }
                }
                foreach (GameObject g in new List<GameObject>(sFpSeats))
                {
                    if (g == null || g.HasBeenDestroyed) { sFpSeats.Remove(g); continue; }
                    if (s != null && !s.HasBeenDestroyed && s.Posture != null && s.Posture.Container == g) continue;
                    g.Destroy(); sFpSeats.Remove(g); done.Add("removed " + g.GetType().Name);
                }
                r["done"] = done; r["seats_left"] = sFpSeats.Count;
                return r;
            }
            if (sFpC0 == null || sFpCase != sw) throw new McpException(sw + "_force read: run setup and trigger first");
            int[] k = FpSlots(sw);
            int dWould = c[k[0]] - sFpC0[k[0]], dFixed = c[k[1]] - sFpC0[k[1]], dSeen = c[k[2]] - sFpC0[k[2]], dErr = c[6726] - sFpC0[6726];
            bool on = ModOn(sw) == true;
            string verdict = sFpVerdict.Length == 0 || dSeen == 0 ? "NOBUG" : sFpVerdict;
            string line = sw + " force (switch " + (on ? "on" : "off") + "): hh " + (ModOn(sw + "hh") == true ? "on" : "off") + ", " + (sFpFacts.Length > 0 ? sFpFacts : "not triggered")
                + ", counters would +" + dWould + " fixed +" + dFixed + " errors +" + dErr + " seen +" + dSeen + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line;
            r["would"] = dWould; r["fixed"] = dFixed; r["errors"] = dErr; r["seen"] = dSeen;
            return r;
        }

        static bool FpHas(InteractionQueue q, InteractionInstance x)
        {
            foreach (InteractionInstance i in q.InteractionList) if (i == x) return true;
            return false;
        }
    }
}

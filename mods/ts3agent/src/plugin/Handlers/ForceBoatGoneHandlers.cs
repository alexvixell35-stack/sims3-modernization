using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro of ts3fixes boatgone / boatgonehh (repro boatgone-force, docs/974 §2): a Sim seated (SittingInBoat) in a
    // destroyed boat. Test set-up only.
    // boatgone_force {op: "setup", who: "npc"|"hh"}: picks an idle teen-or-older human Sim (npc: a non-active household, not
    //   selectable; hh: the active household) and snapshots the counters.
    // {op: "trigger"}: creates one of EA's NPC boats out of world (Boat.kMedatorInstancesForNPCBoatGeneration, EP10), puts the
    //   Sim in its SittingInBoat posture, destroys the boat (as the natural hits: HasBeenDestroyed, no RoutingComponent) and at
    //   once runs EA's first reader, Boat.RouteBoatToLandOnWayToPosition (private, what GetOutOfBoat.Run calls), through
    //   reflection. A Sim left in the dead seat is then stood up and reset (EA's own last resort in Boat.GetOut) so the job goes on.
    // {op: "read"}: "line" = "boatgone force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + counter deltas since setup.
    public static partial class Handlers
    {
        delegate bool BgRouteLandFn(Sim a, Vector3 pos);

        static void RegisterForceBoatGone() { Dispatcher.Register("boatgone_force", ForceBoatGone); }

        static Sim sFbgSim;
        static int[] sFbgC0;
        static string sFbgWho = "", sFbgFacts = "", sFbgVerdict = "";

        static int[] FbgCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 6504) throw new McpException("boatgone_force: ts3fixes counters 6500-6504 missing (ts3fixes without boatgone loaded?)");
            return c;
        }

        static bool FbgIdle(Sim x)
        {
            return x != null && !x.HasBeenDestroyed && x.InWorld && x.SimDescription != null && x.SimDescription.IsHuman
                && x.SimDescription.TeenOrAbove && x.Household != null && x.Posture == x.Standing
                && x.InteractionQueue != null && x.InteractionQueue.GetHeadInteraction() == null;
        }

        static object ForceBoatGone(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = FbgCounters();
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                bool hh = a.Str("who", "npc") == "hh";
                Sim pick = null;
                foreach (Sim x in new List<Sim>(LotManager.Actors))
                {
                    if (!FbgIdle(x)) continue;
                    bool inHh = x.Household == Household.ActiveHousehold;
                    if (hh ? inHh : BoatGoneNpc(x)) { pick = x; break; }
                }
                if (pick == null) throw new McpException("boatgone_force setup: no idle teen+ human " + (hh ? "household" : "NPC") + " Sim in the world");
                sFbgSim = pick; sFbgWho = hh ? "household" : "npc";
                sFbgC0 = (int[])c.Clone();
                sFbgFacts = ""; sFbgVerdict = "";
                r["sim"] = pick.FullName; r["who"] = sFbgWho;
                return r;
            }
            if (op == "trigger")
            {
                Sim s = sFbgSim;
                if (s == null || !FbgIdle(s)) throw new McpException("boatgone_force trigger: run setup first (the picked Sim is gone or busy)");
                Boat b = null;
                foreach (string n in Boat.kMedatorInstancesForNPCBoatGeneration)
                {
                    try { b = GlobalFunctions.CreateObjectOutOfWorld(n, ProductVersion.EP10) as Boat; } catch (Exception) { }
                    if (b != null) break;
                }
                if (b == null) throw new McpException("boatgone_force trigger: no EA NPC boat could be created (Island Paradise content missing?)");
                MethodInfo m = typeof(Boat).GetMethod("RouteBoatToLandOnWayToPosition", BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(Sim), typeof(Vector3) }, null);
                if (m == null) { b.Destroy(); throw new McpException("boatgone_force trigger: Boat.RouteBoatToLandOnWayToPosition not found"); }
                s.Posture = new SittingInBoat(b, s, default(Slot), "");
                b.Destroy();
                if (!(s.Posture is SittingInBoat) || !b.HasBeenDestroyed || b.RoutingComponent != null)
                {
                    s.Posture = s.Standing;
                    throw new McpException("boatgone_force trigger: the dead seat could not be made (seated " + (s.Posture is SittingInBoat) + ", destroyed " + b.HasBeenDestroyed + ", routing " + (b.RoutingComponent != null) + ")");
                }
                string outcome;
                try { outcome = "returned " + ((BgRouteLandFn)Delegate.CreateDelegate(typeof(BgRouteLandFn), b, m))(s, s.Position); }  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                catch (Exception e) { outcome = "EA threw " + e.GetType().Name; }
                SittingInBoat seat = s.Posture as SittingInBoat;
                bool stillSeated = seat != null && seat.Container == b;
                sFbgFacts = s.FullName + " (" + sFbgWho + ") seated in destroyed " + b.GetType().Name + ": " + outcome + ", " + (stillSeated ? "still in the dead seat" : "out of the dead seat (posture " + (s.Posture != null ? s.Posture.GetType().Name : "none") + ")");
                sFbgVerdict = stillSeated ? "BROKEN" : "FIXED";
                if (stillSeated)
                {
                    // test restore only: stand the Sim up and reset it, EA's own last resort in Boat.GetOut
                    try { s.Posture = s.Standing; } catch (Exception) { }
                    try { s.SetObjectToReset(); } catch (Exception) { }
                }
                r["facts"] = sFbgFacts;
                return r;
            }
            if (sFbgC0 == null) throw new McpException("boatgone_force read: run setup and trigger first");
            int dWould = c[6501] - sFbgC0[6501], dFixed = c[6500] - sFbgC0[6500], dErr = c[6503] - sFbgC0[6503], dExempt = c[6502] - sFbgC0[6502], dSeen = c[6504] - sFbgC0[6504];
            bool on = ModOn("boatgone") == true;
            string verdict = sFbgVerdict.Length == 0 ? "NOBUG" : dSeen == 0 ? "NOBUG" : sFbgVerdict;
            string line = "boatgone force (switch " + (on ? "on" : "off") + "): hh " + (ModOn("boatgonehh") == true ? "on" : "off") + ", " + (sFbgFacts.Length > 0 ? sFbgFacts : "not triggered")
                + ", counters would +" + dWould + " fixed +" + dFixed + " exempt +" + dExempt + " errors +" + dErr + " seen +" + dSeen + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line;
            r["would"] = dWould; r["fixed"] = dFixed; r["exempt"] = dExempt; r["errors"] = dErr; r["seen"] = dSeen;
            return r;
        }
    }
}

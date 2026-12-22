using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // stormjigsweep_saveload {op}: stormjigsweep (docs/8403) with a real save and two loads of it, the switch off and then on.
    //   cansave: true when EA would write a save without asking first (a death or a move in the household: the autopilot would cancel it).
    //   make:    three leftovers as the lightning makes them, and the controls: the same object at a real place (free), at a real place with a Sim
    //            entered in it, and outside the world. An NPC is brought home and told to pass out: EA's own SleepingJig, of the same class, is in use at the save.
    //   ready:   he sleeps on his jig, which is a control from then on. Asked until true.
    //   settled {load}: four sim-minutes have passed since this load (the first question with a new `load` starts the clock; the look comes after one).
    //   census {load?: off|on}: all objects by class, compared with op make, and every jig of the test. Verdict: MADE = all there before the save;
    //            BROKEN = leftovers are still there after a load; NOBUG = they are gone though the switch is off (EA does not save them);
    //            LOST = a control that was there after the load with the switch off is gone; FIXED = no leftover, no control lost.
    // Object ids are the same after a load. What was made is remembered for this session only.
    public static partial class Handlers
    {
        static void RegisterStormSaveLoad() { Dispatcher.Register("stormjigsweep_saveload", SslRun); }

        static readonly Dictionary<ulong, string> sSslLeft = new Dictionary<ulong, string>(), sSslControls = new Dictionary<ulong, string>();
        static Dictionary<string, int> sSslTypes;    // objects by class at op make
        static List<ulong> sSslAfterOff;             // the controls that were there after the load with the switch off
        static List<ulong> sSslJigsOff;              // every other jig then (Sims use them, so they come and go)
        static Sim sSslSleeper;
        static string sSslMark;
        static float sSslFrom;
        static readonly FieldInfo sSslSimA = typeof(SocialJig).GetField("SimA", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static GameObject SslJig(Vector3 at, string why, Dictionary<ulong, string> into)
        {
            GameObject g = (at == Vector3.OutOfWorld ? GlobalFunctions.CreateObjectOutOfWorld("SocialJigOnePerson") : GlobalFunctions.CreateObject("SocialJigOnePerson", at, 0, Vector3.UnitZ)) as GameObject;
            if (g == null) throw new McpException("stormjigsweep_saveload: EA made no SocialJigOnePerson");
            into[g.ObjectId.Value] = why;
            return g;
        }

        // on the ground, with a way from there (repro_ready's search)
        static Vector3 SslPlace(Lot lot)
        {
            Vector3 at;
            if (!RrSpot(lot, null, false, out at)) throw new McpException("stormjigsweep_saveload: no free spot on the home lot");
            return at;
        }

        static void SslMake()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) throw new McpException("stormjigsweep_saveload: no active Sim with a home");
            if (sSslSimA == null) throw new McpException("stormjigsweep_saveload: SocialJig.SimA not found");
            Sim npc = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsEP11Bot
                    && s.Service == null && s.SimDescription.AssignedRole == null && !s.IsSleeping && !s.SimInRabbitHolePosture && s.Parent == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot) { npc = s; break; }
            if (npc == null) throw new McpException("stormjigsweep_saveload: no idle adult NPC on a lot");
            sSslLeft.Clear(); sSslControls.Clear();
            sSslAfterOff = null; sSslJigsOff = null; sSslMark = null;
            sSslTypes = SslCount(null);
            for (int i = 0; i < 3; i++) SslJig(Vector3.Empty, "leftover " + (i + 1), sSslLeft);  // MeteorShowerLightningCallback's call
            SslJig(SslPlace(me.LotHome), "same object, free, at a real place", sSslControls);
            ((SocialJig)SslJig(SslPlace(me.LotHome), "same object, a Sim entered", sSslControls)).RegisterParticipants(npc, null);
            SslJig(Vector3.OutOfWorld, "same object, outside the world", sSslControls);
            sSslSleeper = npc;
            // he passes out where there is room for him: EA gives up when its jig finds no place near him or he has no way to it
            SetupSimsAt(new List<Sim>(new Sim[] { npc }), me.LotHome, SslPlace(me.LotHome), true, false, false, false);
        }

        static bool SslReady()
        {
            Sim s = sSslSleeper;
            if (s == null || s.HasBeenDestroyed) throw new McpException("stormjigsweep_saveload: run op make first");
            if (sSslControls.ContainsValue("jig of a sleeping Sim")) return true;
            if (s.IsSleeping)
                foreach (SocialJigOnePerson j in Sims3.Gameplay.Queries.GetObjects<SocialJigOnePerson>())
                    if (j.InWorld && !sSslControls.ContainsKey(j.ObjectId.Value) && !sSslLeft.ContainsKey(j.ObjectId.Value) && sSslSimA.GetValue(j) == (object)s) { sSslControls[j.ObjectId.Value] = "jig of a sleeping Sim"; return true; }
            if (s.InteractionQueue.Count == 0)
            {
                BuffExhausted.PassOut p = BuffExhausted.PassOut.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, false) as BuffExhausted.PassOut;
                p.IgnoreExhaustedBuff = true;
                p.PassOutMinutesOverride = 240f;
                if (!s.InteractionQueue.AddNext(p)) throw new McpException("stormjigsweep_saveload: EA refuses to let " + s.FullName + " pass out");
            }
            return false;
        }

        // objects by class; jigs: gets every SocialJig by id
        static Dictionary<string, int> SslCount(Dictionary<ulong, SocialJig> jigs)
        {
            Dictionary<string, int> n = new Dictionary<string, int>();
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                if (o == null || o.HasBeenDestroyed) continue;
                string t = o.GetType().FullName;
                int c;
                n.TryGetValue(t, out c);
                n[t] = c + 1;
                SocialJig j = o as SocialJig;
                if (j != null && jigs != null) jigs[o.ObjectId.Value] = j;
            }
            return n;
        }

        static string SslState(SocialJig j)
        {
            return "at " + j.Position + (j.InWorld ? "" : ", outside the world") + (j.InUse ? ", in use" : "") + (sSslSimA.GetValue(j) != null ? ", a Sim entered" : "");
        }

        static object SslCensus(string load)
        {
            if (sSslTypes == null) throw new McpException("stormjigsweep_saveload: run op make first");
            Dictionary<ulong, SocialJig> jigs = new Dictionary<ulong, SocialJig>();
            Dictionary<string, int> now = SslCount(jigs);
            List<object> detail = new List<object>(), types = new List<object>();
            int left = 0, origin = 0;
            foreach (KeyValuePair<ulong, string> p in sSslLeft)
            {
                bool there = jigs.ContainsKey(p.Key);
                if (there) left++;
                detail.Add(p.Value + ": " + (there ? SslState(jigs[p.Key]) : "gone"));
            }
            List<ulong> kept = new List<ulong>(), others = new List<ulong>();
            string lost = "";
            foreach (KeyValuePair<ulong, string> p in sSslControls)
            {
                bool there = jigs.ContainsKey(p.Key);
                if (there) kept.Add(p.Key);
                detail.Add("control, " + p.Value + ": " + (there ? SslState(jigs[p.Key]) : "gone"));
                if (!there && (load == null || load == "on" && sSslAfterOff != null && sSslAfterOff.Contains(p.Key))) lost += (lost.Length > 0 ? ", " : "") + p.Value;
            }
            foreach (KeyValuePair<ulong, SocialJig> p in jigs)
            {
                if (sSslLeft.ContainsKey(p.Key) || sSslControls.ContainsKey(p.Key)) continue;
                if (p.Value.Position == Vector3.Empty && p.Value.InWorld) origin++; else others.Add(p.Key);
            }
            int gone = 0;
            if (load == "on" && sSslJigsOff != null) foreach (ulong id in sSslJigsOff) if (!jigs.ContainsKey(id)) gone++;
            if (load == "off") { sSslAfterOff = kept; sSslJigsOff = others; }
            List<string> names = new List<string>(now.Keys);
            foreach (string t in sSslTypes.Keys) if (!now.ContainsKey(t)) names.Add(t);
            names.Sort();
            foreach (string t in names)
            {
                int a, b;
                sSslTypes.TryGetValue(t, out a); now.TryGetValue(t, out b);
                if ((a != b || t.IndexOf("Jig") >= 0) && types.Count < 120) types.Add(t + " " + a + " -> " + b);
            }
            string verdict = load == null ? left == 3 && lost.Length == 0 ? "MADE" : "UNEXPECTED"
                : load == "on" && sSslAfterOff == null ? "UNEXPECTED"
                : lost.Length > 0 ? "LOST" : left > 0 ? "BROKEN" : load == "off" ? "NOBUG" : "FIXED";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "stormjigsweep_saveload census " + (load == null ? "before the save" : "after the load") + " (switch " + (ModOn("stormjigsweep") == true ? "on" : "off") + "): leftovers " + left + " of " + sSslLeft.Count
                + ", controls " + kept.Count + " of " + sSslControls.Count + (load == "on" && sSslAfterOff != null ? " (" + sSslAfterOff.Count + " after the other load)" : "") + (lost.Length > 0 ? ", lost: " + lost : "")
                + ", other jigs at the origin " + origin + ", elsewhere " + others.Count + (load == "on" ? " (" + gone + " of the other load's gone)" : "") + "; verdict: " + verdict;
            r["jigs"] = detail;
            r["classes that changed"] = types;
            return r;
        }

        static object SslRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "census"), load = a.Str("load", null);
            Dictionary<string, object> r = Util.Obj();
            if (op == "cansave")
            {
                string why = null;
                Sims3.UI.IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
                bool asks = Sims3.Gameplay.UI.Responder.Instance.HudModel.CheckForEmergency(ref why);
                r["cansave"] = !asks && om.CanSaveGame() && !om.SaveGameInProgress && Sims3.UI.UIManager.GetModalWindow() == null;
                r["emergency"] = why;
                return r;
            }
            if (op == "make") { SslMake(); r["sleeper"] = sSslSleeper.FullName; return r; }
            if (op == "ready") { r["ready"] = SslReady(); r["doing"] = "" + sSslSleeper.CurrentInteraction; r["asleep"] = sSslSleeper.IsSleeping; r["height over the ground"] = Util.Round(sSslSleeper.Position.y - World.GetTerrainHeight(sSslSleeper.Position.x, sSslSleeper.Position.z)); return r; }
            if (op == "settled")
            {
                float t = SimClock.ElapsedTime(TimeUnit.Minutes);
                if (sSslMark != load || t < sSslFrom) { sSslMark = load; sSslFrom = t; }
                r["settled"] = t - sSslFrom >= 4f; r["minutes"] = t - sSslFrom;
                return r;
            }
            if (op != "census" || load != null && load != "off" && load != "on") throw new McpException("stormjigsweep_saveload: op cansave|make|ready|settled {load}|census {load: off|on}");
            return SslCensus(load);
        }
    }
}

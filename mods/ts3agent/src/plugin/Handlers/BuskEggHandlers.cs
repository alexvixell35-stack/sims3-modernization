using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // TEST-ONLY coverage ops of the sweep set (docs/375 section 6); both refuse household, selected and unknown-scope Sims.
    //  busk_probe {op: start|jar|stop, lot?}: start picks a loaded non-household NPC and a tip-capable instrument (a type whose
    //    name says guitar / piano / violin / drum / bass / turntable / instrument ...) on the lot (or the first lot that has both),
    //    queues the instrument's tip-jar / perform interaction on the NPC. jar reads the tip container of the NPC's current
    //    interaction (CloudedBorn.kCbTipFields: mTipJar, mTipsCase, mBoomBox, on the interaction or its target) and prints
    //    "busk: jar lot=<id> sim=<id> jar=<id|0> playing=<0|1>". stop cancels the NPC's interactions (the jar is then lot content
    //    or gone). Answers "N/A: ..." when nothing fits.
    //  egg_state {lot, phase: snap|cmp|total}: reads each Dragon Valley dragon egg (type name DragonEgg) on the lot: fields that name a
    //    hatch / timer / age / alarm / stage as text (+ sim ticks for DateAndTime). snap keeps them (and the sim clock); cmp judges
    //    against the snap with EggStateCore.Judge: equal, or time fields advanced by the elapsed sim time only. total counts snaps, cmps, problems.
    public static partial class Handlers
    {
        static void RegisterBuskEgg()
        {
            Dispatcher.Register("busk_probe", BuskProbe);
            Dispatcher.Register("egg_state", EggState);
        }

        static readonly string[] kBuskJarFields = { "mTipJar", "mTipsCase", "mBoomBox" };
        static readonly Regex kBuskType = new Regex("guitar|piano|violin|drum|bass|turntable|instrument|keyboard|bongo|xylo", RegexOptions.IgnoreCase);
        static readonly Regex kBuskLabel = new Regex("tip|busk|perform", RegexOptions.IgnoreCase);
        static Sim sBuskSim;

        // household, selected and unknown scope are exempt (unknown = exempt)
        static bool BuskExempt(Sim s)
        {
            try { return s == null || s == Sim.ActiveActor || s.Household == null || s.IsInActiveHousehold || s.Household == Household.ActiveHousehold; }
            catch (Exception) { return true; }
        }

        static ulong BuskJarOf(Sim s)
        {
            InteractionInstance ii = s != null ? s.CurrentInteraction : null;
            if (ii == null) return 0;
            object[] hosts = { ii.Target, ii };
            foreach (object h in hosts)
            {
                if (h == null) continue;
                for (Type t = h.GetType(); t != null && t != typeof(object); t = t.BaseType)
                    foreach (string n in kBuskJarFields)
                    {
                        FieldInfo f = t.GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                        GameObject jar = f != null ? f.GetValue(h) as GameObject : null;
                        if (jar != null) return jar.ObjectId.Value;
                    }
            }
            return 0;
        }

        static object BuskProbe(Args a)
        {
            RequireLive();
            string op = a.Str("op", "jar");
            if (op == "jar" || op == "stop")
            {
                Sim s = sBuskSim;
                if (s == null || BuskExempt(s)) return "N/A: no busker started by busk_probe";
                if (op == "stop") { s.InteractionQueue.CancelAllInteractions(); return "busk: stopped sim=" + Util.Id(s.ObjectId); }
                ulong jar = BuskJarOf(s);
                return "busk: jar lot=" + (s.LotCurrent != null ? s.LotCurrent.LotId.ToString() : "0") + " sim=" + Util.Id(s.ObjectId) + " jar=" + jar + " playing=" + (jar != 0 ? 1 : 0);
            }
            List<Lot> lots = new List<Lot>();
            if (a.Has("lot")) lots.Add(FindLot(a.Str("lot")));
            else foreach (Lot l in LotManager.Lots) if (l != null && !l.IsWorldLot) lots.Add(l);
            foreach (Lot lot in lots)
            {
                Sim npc = null;
                foreach (Sim s in lot.GetSims()) if (!BuskExempt(s) && s.InteractionQueue != null) { npc = s; break; }
                if (npc == null) continue;
                foreach (GameObject o in lot.GetObjects<GameObject>())
                {
                    if (o == null || o.HasBeenDestroyed || !kBuskType.IsMatch(o.GetType().Name)) continue;
                    foreach (MenuEntry e in BuildMenu(npc, o, HitFor(o, a)))
                    {
                        if (!e.Enabled || !kBuskLabel.IsMatch(e.Label)) continue;
                        Dictionary<string, object> d = new Dictionary<string, object>();
                        d["sim"] = Util.Id(npc.ObjectId); d["target"] = Util.Id(o.ObjectId); d["interaction"] = e.Label;
                        DoInteraction(new Args(d));
                        sBuskSim = npc;
                        return "busk: started lot=" + lot.LotId + " sim=" + Util.Id(npc.ObjectId) + " object=" + o.GetType().Name + " interaction=" + e.Label;
                    }
                }
            }
            return "N/A: no loaded non-household NPC next to a tip-capable instrument" + (a.Has("lot") ? " on lot " + a.Str("lot") : "");
        }

        static readonly Regex kEggField = new Regex("hatch|incub|timer|age|time|grow|alarm|stage|born|remain|left", RegexOptions.IgnoreCase);
        static readonly Dictionary<string, Dictionary<string, List<EggField>>> sEggSnap = new Dictionary<string, Dictionary<string, List<EggField>>>();
        static readonly Dictionary<string, long> sEggClock = new Dictionary<string, long>();

        static Dictionary<string, List<EggField>> EggRead(Lot lot)
        {
            Dictionary<string, List<EggField>> r = new Dictionary<string, List<EggField>>();
            foreach (GameObject o in lot.GetObjects<GameObject>())
            {
                if (o == null || o.HasBeenDestroyed || o.GetType().FullName.IndexOf("DragonEgg", StringComparison.OrdinalIgnoreCase) < 0) continue;
                List<EggField> fs = new List<EggField>();
                for (Type t = o.GetType(); t != null && t != typeof(GameObject) && t != typeof(object); t = t.BaseType)
                    foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                    {
                        if (!kEggField.IsMatch(f.Name)) continue;
                        object v = f.GetValue(o);
                        EggField e = new EggField { Name = f.Name, Kind = EggStateCore.KindOf(f.Name) };
                        if (v is AlarmHandle) { e.Text = "alarm:" + (AlarmHandle.kInvalidHandle.Equals(v) ? 0 : 1); e.Kind = 0; }
                        else if (v is DateAndTime) { e.Text = ((DateAndTime)v).Ticks.ToString(); e.Ticks = ((DateAndTime)v).Ticks; e.IsTicks = true; }
                        else if (v is float || v is double || v is int || v is long) { e.Text = Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture); e.Ticks = (long)Convert.ToDouble(v); }
                        else if (v is bool || v is string || (v != null && v.GetType().IsEnum)) { e.Text = Convert.ToString(v); e.Kind = 0; }
                        else continue;
                        fs.Add(e);
                    }
                r[Util.Id(o.ObjectId)] = fs;
            }
            return r;
        }

        static int sEggSnaps, sEggCmps, sEggProblems;

        static object EggState(Args a)
        {
            RequireLive();
            if (a.Str("phase", "snap") == "total") return "egg_state: total snaps=" + sEggSnaps + " cmps=" + sEggCmps + " problems=" + sEggProblems;   // hollow check: the sweep compared at least one egg lot
            Lot lot = FindLot(a.Str("lot"));
            string key = lot.LotId.ToString();
            Dictionary<string, List<EggField>> now = EggRead(lot);
            if (now.Count == 0) return "N/A: no dragon egg on lot " + key;
            long clock = SimClock.CurrentTime().Ticks;
            if (a.Str("phase", "snap") == "snap")
            {
                sEggSnap[key] = now; sEggClock[key] = clock; sEggSnaps++;
                int fields = 0; foreach (List<EggField> l in now.Values) fields += l.Count;
                return "egg_state: snap lot=" + key + " eggs=" + now.Count + " fields=" + fields;
            }
            Dictionary<string, List<EggField>> before;
            if (!sEggSnap.TryGetValue(key, out before)) return "N/A: no egg_state snap for lot " + key;
            long elapsed = clock - sEggClock[key], tol = SimClock.ConvertToTicks(1f, TimeUnit.Minutes);
            List<string> bad = EggStateCore.Judge(before, now, elapsed, tol);
            sEggCmps++; sEggProblems += bad.Count;
            return "egg_state: cmp lot=" + key + " eggs=" + before.Count + "/" + now.Count + " elapsed=" + elapsed + " problems=" + bad.Count + (bad.Count > 0 ? " " + string.Join("; ", bad.ToArray()) : "");
        }
    }
}

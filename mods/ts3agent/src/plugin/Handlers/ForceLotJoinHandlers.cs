using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Gameplay;

namespace Ts3Agent
{
    // Forced repros for docs/12393 (ops run | undo; run takes everything back itself). Nobody is sent anywhere.
    public static partial class Handlers
    {
        static bool sFljBug, sFljGood, sFljCtl;
        static string sFljWhat, sFljNone;
        const float kFljDirty = -60f;  // our number: Hygiene of the Sim who is asked about the shower
        delegate void FljBody();

        static void RegisterForceLotJoin()
        {
            Dispatcher.Register("watchjoin_force", delegate (Args a) { return FljRun(a, "watchjoin", 119391, FljJoin); });
            Dispatcher.Register("venueorphan_force", delegate (Args a) { return FljRun(a, "venueorphan", 119394, FljVenue); });
        }

        static object FljRun(Args a, string sw, int w, FljBody body)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "run") == "undo") { r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int would = c[w], fix = c[w + 1], err = c[w + 2];
            sFljBug = sFljGood = sFljCtl = false; sFljWhat = null;
            body();
            would = c[w] - would; fix = c[w + 1] - fix; err = c[w + 2] - err;
            string v = err > 0 || !sFljCtl ? "NOBUG" : would > 0 && fix == 0 && sFljBug ? "BROKEN" : fix > 0 && would == 0 && sFljGood ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFljWhat + "; control " + (sFljCtl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        static bool FljNear(float a, float b) { return Math.Abs(a - b) <= 0.02f * Math.Max(0.1f, Math.Abs(b)); }

        static Type FljType(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType(name, false); if (t != null) return t; }
            return null;
        }

        // One whose order has EA's scoring data: without it every score is 0.
        static GameObject FljMake(Type want, InteractionDefinition d, Vector3 pos)
        {
            foreach (Sims3.SimIFace.BuildBuy.BuildBuyProduct p in Catalog())
            {
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                if (want.IsInstanceOfType(g) && new InteractionObjectPair(d, g).Tradeoff != null) { g.SetPosition(pos); g.AddToWorld(); return g; }
                g.Destroy();
            }
            return null;
        }

        // How many times its free score an order keeps while `user` is on the object; -1 = this Sim has no wish for it.
        static float FljShare(Sim s, GameObject o, InteractionDefinition d, Sim user)
        {
            InteractionObjectPair p = new InteractionObjectPair(d, o);
            float free = s.Autonomy.CalculateScoreForObjectInteraction(p);
            if (!(free > 0f)) { sFljNone = "score " + free + ", hygiene " + (s.Motives.HasMotive(CommodityKind.Hygiene) ? s.Motives.GetValue(CommodityKind.Hygiene).ToString("0") : "none"); return -1f; }
            o.AddToUseList(user);
            try { return s.Autonomy.CalculateScoreForObjectInteraction(p) / free; }
            finally { o.RemoveFromUseList(user); }
        }

        static void FljJoin()
        {
            string[] what = { "karaoke", "pool table", "hot tub", "shower" };
            string[] cls = { "Entertainment.KaraokeMachine", "HobbiesSkills.PoolTable", "Plumbing.HotTubBase", "Plumbing.Shower" };
            string[] ord = { "WatchKaraokeMachine", "WatchPool", "GetIn", "TakeShower" };
            Sim me = Sim.ActiveActor;
            if (me == null) throw new McpException("setup: no active Sim");
            List<Sim> all = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable && s.Household != Household.ActiveHousehold && s.Service == null && s.Autonomy != null && s.Autonomy.InteractionScorer != null) all.Add(s);
            int seen = 0, low = 0, high = 0; bool shower = false, disliked = false;
            sFljWhat = "share of the free score while in use:";
            for (int i = 0; i < 4; i++)
            {
                Type t = FljType("Sims3.Gameplay.Objects." + cls[i]), dt = FljType("Sims3.Gameplay.Objects." + cls[i] + "+" + ord[i] + "+Definition");
                InteractionDefinition d = dt == null ? null : (InteractionDefinition)Activator.CreateInstance(dt, true);
                GameObject o = t == null || d == null ? null : FljMake(t, d, me.Position);
                if (o == null) { sFljWhat += " " + what[i] + " not made;"; continue; }
                try
                {
                    float share = -1f, bad = -1f;
                    for (int k = 0; k < all.Count && share < 0f; k++)
                        for (int m = 0; m < all.Count && share < 0f; m++)
                        {
                            if (m == k || Relationship.Get(all[k], all[m], false) != null) continue;
                            // a clean Sim gives a shower no score at all
                            bool wash = i == 3 && all[k].Motives.HasMotive(CommodityKind.Hygiene);
                            float clean = wash ? all[k].Motives.GetValue(CommodityKind.Hygiene) : 0f;
                            if (wash) all[k].Motives.SetValue(CommodityKind.Hygiene, kFljDirty);
                            try { share = FljShare(all[k], o, d, all[m]); }
                            finally { if (wash) all[k].Motives.SetValue(CommodityKind.Hygiene, clean); }
                            if (share < 0f) break;
                            if (i != 0) continue;
                            // the same two after a quarrel; the made relationship goes again
                            Relationship r = Relationship.Get(all[k], all[m], true);
                            try { r.LTR.SetLiking(-50f); bad = FljShare(all[k], o, d, all[m]); }
                            finally { Relationship.RemoveRelationship(r); }
                        }
                    sFljWhat += " " + what[i] + " " + (share < 0f ? "nobody wants it (" + sFljNone + ")" : share.ToString("0.00")) + (bad >= 0f ? " (disliked user " + bad.ToString("0.00") + ")" : "") + ";";
                    if (i == 3) shower = FljNear(share, GameObject.kAutonomyMultiplierForObjectSelectionWhenInUse);
                    else if (share >= 0f)
                    {
                        seen++;
                        if (FljNear(share, GameObject.kAutonomyMultiplierForObjectSelectionWhenInUse)) low++;
                        if (FljNear(share, GameObject.kAutonomyMultiplierForJoiningInWithOthers)) high++;
                    }
                    if (bad >= 0f) disliked = bad <= GameObject.kAutonomyMultiplierForObjectSelectionWhenInUse * 1.02f;
                }
                finally { o.Destroy(); }
            }
            if (seen == 0) throw new McpException("setup: " + sFljWhat);
            sFljBug = low == seen; sFljGood = high == seen; sFljCtl = shower && disliked;
        }

        // A venue kind without a lot in this world closes twice, as EA does it every half hour of a bachelor party.
        static void FljVenue()
        {
            const BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            Type t = typeof(VenueFlowUtility);
            FieldInfo rem = t.GetField("mRemindVenueGuestsToLeave", all), data = t.GetField("mData", all);
            MethodInfo close = t.GetMethod("OnClose", all), open = t.GetMethod("OnOpen", all);
            object v = null;
            foreach (object h in (IEnumerable)t.GetField("sVenueHelpers", all).GetValue(null))
            {
                bool used = false;
                foreach (Lot l in LotManager.AllLots) if (l.GetMetaAutonomyVenueType() == ((MetaAutonomyTuning)data.GetValue(h)).Type) used = true;
                if (!used && h.GetType() == t && !FljHas((AlarmHandle)rem.GetValue(h))) { v = h; break; }
            }
            if (v == null) throw new McpException("setup: every kind of venue with hours has a lot in this world");
            FljBody shut = (FljBody)Delegate.CreateDelegate(typeof(FljBody), v, close); // bind-ok: hooked method, no Invoke
            AlarmHandle a = AlarmHandle.kInvalidHandle, b = a;
            try
            {
                shut(); a = (AlarmHandle)rem.GetValue(v);
                bool first = FljHas(a);
                shut(); b = (AlarmHandle)rem.GetValue(v);
                bool second = FljHas(b);
                open.Invoke(v, null);
                bool left = FljHas(a);
                sFljWhat = "reminder of the first closing after the venue opened again: " + (left ? "still running" : "stopped") + "; of the last closing: " + (FljHas(b) ? "still running" : "stopped");
                sFljBug = left; sFljGood = !left; sFljCtl = first && second && !FljHas(b);
            }
            finally { AlarmManager.Global.RemoveAlarm(a); AlarmManager.Global.RemoveAlarm(b); }
        }

        static bool FljHas(AlarmHandle h) { IDictionary d = LcGet(AlarmManager.Global, "mTimers") as IDictionary; return d != null && d.Contains(h); }
    }
}

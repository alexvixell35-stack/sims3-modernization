using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // outfitdrop_force (repro outfitdrop-force, docs/2281): the Sim of the town with the most outfits lets go of them, through EA's own two methods, on a
    // copy of the wardrobe with one outfit of another Sim in it and one of its own twice. The copies have no handle, so nothing is released. Checked against EA's rule: an outfit goes when nobody has it any more, and stays when another Sim or a kept list has it.
    public static partial class Handlers
    {
        static List<ResourceKey> sOdGone;

        static void RegisterForceOutfitDrop() { Dispatcher.Register("outfitdrop_force", ForceOutfitDrop); }

        // The same outfit without a handle: EA's Uncache does nothing for it, so the test releases nothing.
        static SimOutfit OdBlank(SimOutfit o)
        {
            SimOutfit b = (SimOutfit)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(o, null);
            FieldInfo h = typeof(SimOutfit).GetField("mHandle", BindingFlags.Instance | BindingFlags.NonPublic);
            h.SetValue(b, Convert.ChangeType(0, h.FieldType));
            return b;
        }

        static FieldInfo OdSeen()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                FieldInfo f = t == null ? null : t.GetField("sOdlSeen", BindingFlags.Static | BindingFlags.Public);
                if (f != null) return f;
            }
            throw new McpException("this ts3fixes has no outfitdrop");
        }

        static OutfitCategoryMap OdCopy(SimDescription of, SimOutfit foreign)
        {
            OutfitCategoryMap copy = new OutfitCategoryMap();
            SimOutfit twice = null;
            foreach (DictionaryEntry e in of.Outfits)
            {
                OutfitCategories c = (OutfitCategories)e.Key;
                if (c == OutfitCategories.Special || e.Value == null) continue;  // EA drops the list of the special ones' names with them
                ArrayList list = new ArrayList();
                foreach (SimOutfit o in (ArrayList)e.Value) if (o != null) list.Add(OdBlank(o));
                if (c != OutfitCategories.Everyday && list.Count > 0)
                {
                    if (twice == null) { twice = (SimOutfit)list[0]; list.Add(foreign); }
                    else if (!list.Contains(twice)) list.Add(twice);
                }
                copy[c] = list;
            }
            return copy;
        }

        static int OdUses(SimDescription but, ResourceKey key)
        {
            int n = 0;
            foreach (SimDescription d in SimDescription.GetAll(SimDescription.Repository.Household | SimDescription.Repository.NonPlayableGhost))
                if (d != but)
                    foreach (object l in d.Outfits.Values)
                        if (l != null) foreach (SimOutfit o in (ArrayList)l) if (o.Key == key) n++;
            return n;
        }

        static string OdRun(SimDescription who, SimOutfit foreign, bool keepEveryday, float oneWalk, FieldInfo seen, ref bool slow, ref bool right)
        {
            OutfitCategoryMap copy = OdCopy(who, foreign);
            Dictionary<ResourceKey, bool> expect = new Dictionary<ResourceKey, bool>();
            int asked = 0;
            foreach (DictionaryEntry e in copy)
                if (e.Value != null && (!keepEveryday || (OutfitCategories)e.Key != OutfitCategories.Everyday))
                    foreach (SimOutfit o in (ArrayList)e.Value) { asked++; expect[o.Key] = OdUses(who, o.Key) == 0; }
            if (keepEveryday) foreach (SimOutfit o in (ArrayList)copy[OutfitCategories.Everyday]) expect[o.Key] = false;
            seen.SetValue(null, sOdGone = new List<ResourceKey>());
            who.Outfits = copy;
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            if (keepEveryday) who.ClearOutfitsExcept(OutfitCategories.Everyday, true); else who.ClearOutfits(true);
            float us = w.GetElapsedTimeFloat();
            w.Dispose();
            int wrong = 0, go = 0;
            foreach (KeyValuePair<ResourceKey, bool> x in expect) { if (x.Value) go++; if (sOdGone.Contains(x.Key) != x.Value) wrong++; }
            slow |= us > 4f * oneWalk;
            right &= wrong == 0 && go > 0 && !sOdGone.Contains(foreign.Key);
            return asked + " outfits in " + (us / 1000f).ToString("0.0") + " ms, let go " + go + ", wrong " + wrong;
        }

        static object ForceOutfitDrop(Args a)
        {
            RequireLive();
            SimDescription who = null;
            SimOutfit foreign = null;
            int most = 0, sims = 0;
            foreach (SimDescription d in SimDescription.GetAll(SimDescription.Repository.Household | SimDescription.Repository.NonPlayableGhost))
            {
                sims++;
                int n = 0, lists = 0;
                foreach (DictionaryEntry e in d.Outfits)
                    if (e.Value != null && (OutfitCategories)e.Key != OutfitCategories.Special) { n += ((ArrayList)e.Value).Count; lists++; }
                if (lists >= 4 && n > most) { most = n; who = d; }
            }
            foreach (SimDescription d in SimDescription.GetAll(SimDescription.Repository.Household))
                if (d != who && d.GetOutfitCount(OutfitCategories.Everyday) > 0) foreign = d.GetOutfit(OutfitCategories.Everyday, 0);  // the last one: the walk is long
            if (foreign != null) foreign = OdBlank(foreign);
            if (who == null || foreign == null) throw new McpException("no Sim with four kinds of outfits");
            bool on = ModOn("outfitdrop") == true, slow = false, right = true;
            OutfitCategoryMap real = who.Outfits;
            FieldInfo seen = OdSeen();
            Dictionary<string, object> r = new Dictionary<string, object>();
            try
            {
                seen.SetValue(null, sOdGone = new List<ResourceKey>());
                float walk = float.MaxValue;
                SimOutfit mine = OdBlank(who.GetOutfit(OutfitCategories.Everyday, 0));
                who.Outfits = new OutfitCategoryMap();  // so that nobody has it and the walk goes to the end
                for (int i = 0; i < 3; i++)
                {
                    StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                    w.Start();
                    SimDescription.SafeUncacheOutfit(mine);
                    walk = Math.Min(walk, w.GetElapsedTimeFloat());
                    w.Dispose();
                }
                if (sOdGone.Count == 0) throw new McpException("the first everyday outfit is worn by somebody else too: no full walk to time");
                r["town"] = sims + " Sims, one walk through their outfits " + (walk / 1000f).ToString("0.0") + " ms";
                who.Outfits = real;
                r["all"] = OdRun(who, foreign, false, walk, seen, ref slow, ref right);
                who.Outfits = real;
                r["all_but_everyday"] = OdRun(who, foreign, true, walk, seen, ref slow, ref right);
            }
            finally { seen.SetValue(null, null); who.Outfits = real; }
            r["line"] = "outfitdrop force (switch " + (on ? "on" : "off") + "); verdict: " + (!right ? "WRONG ANSWER" : slow ? "BROKEN" : "FIXED");
            return r;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Plumbing.Mimics;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Three autonomy rows (ITUN) that keep free will away from an object (docs/12180), each with its own switch. The rows are
    // changed in memory after they are loaded and put back when the switch goes off. All causes [verified, shipped XML and decompiled].
    //   futuretub (ON): the three bath rows of BathtubFuture have no outputs, so nobody bathes in it by himself and a bath gives no
    //     Hygiene while it runs. An empty row takes over EA's row of BathtubModern (same action, same parent class).
    //   holoforum (ON): the inappropriate forum post of HoloComputer lacks the two adverts that the row of Computer has.
    //   teddyauto (ON by the user's decision, 2026-12-23; why EA closed it is not known): "Play With" of the teddy bear, open to toddlers and children.
    // A row that a mod has filled or opened is left alone. The InteractionTuning object stays the same one: pairs that hold it see the
    // change at once, and only the commodity maps of objects that exist already have to be filled again.
    // Counters: would / fixed / errors each, one per pass: [112100-112102] futuretub, [112103-112105] holoforum,
    // [112106-112108] teddyauto. 112109-112119 spare.
    public static partial class Fixes
    {
        const int kErwTub = 112100, kErwHolo = 112103, kErwTeddy = 112106;
        const string kErwBath = "Sims3.Gameplay.Objects.Plumbing.Bathtub+", kErwForum = "Sims3.Gameplay.Objects.Electronics.Computer+MakeForumPostingInappropriate+Definition";
        const string kErwPlay = "Sims3.Gameplay.Objects.Miscellaneous.StuffedAnimal+PlayWith+Definition";
        static readonly string[] kErwBaths = { kErwBath + "TakeBath+Definition", kErwBath + "TakeBubbleBath+Definition", kErwBath + "ScubaAdventure+Definition" };
        const byte kErwNoAuto = 4;  // InteractionTuning.FlagField.DisallowAutonomous (internal in EA's assembly)

        // What a row was before this file changed it.
        class ErwOld
        {
            public Tradeoff Trade, OurTrade;
            public Availability Avail;
            public List<CheckWhat> Checks;
            public string Topic;
            public CASAGSAvailabilityFlags Ages;
        }

        static readonly Dictionary<InteractionTuning, ErwOld> sErwOld = new Dictionary<InteractionTuning, ErwOld>();

        static void ApplyEmptyRows()
        {
            World.OnWorldLoadFinishedEventHandler += ErwWorldLoaded;
            ErwPass();  // this may be the first world load itself; at app startup the rows may not be there yet
        }

        static void ErwWorldLoaded(object sender, EventArgs e) { ErwPass(); }

        // Brings the rows in line with the switches. Safe to repeat: after every load, and for the repros.
        public static void ErwPass()
        {
            ErwPart("futuretub", kErwTub);
            ErwPart("holoforum", kErwHolo);
            ErwPart("teddyauto", kErwTeddy);
        }

        static void ErwPart(string sw, int would)
        {
            try
            {
                bool on = ShortcutOn(sw), missing = false, ours = false;
                if (would == kErwTub) foreach (string row in kErwBaths) ErwCopy<BathtubFuture>(row, "Sims3.Gameplay.Objects.Plumbing.Mimics.BathtubModern", true, on, ref missing, ref ours);
                else if (would == kErwHolo) ErwCopy<HoloComputer>(kErwForum, "Sims3.Gameplay.Objects.Electronics.Computer", false, on, ref missing, ref ours);
                else ErwOpen(on, ref missing, ref ours);
                if (missing) PatchCounters()[would]++;
                if (ours) PatchCounters()[would + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[would + 2]++; }
        }

        // Pure: does this row need the donor's? A whole row only when it has no output at all; adverts only when none is above 0.
        internal static bool ErwNeeds(bool whole, int outputs, bool advertises, bool donorAdvertises)
        {
            return donorAdvertises && (whole ? outputs == 0 : !advertises);
        }

        static bool ErwAdvertises(InteractionTuning t)
        {
            foreach (CommodityChange c in t.mTradeoff.mOutputs) if (c.ConstantChange > 0f) return true;
            return false;
        }

        static void ErwCopy<T>(string row, string donorObject, bool whole, bool on, ref bool missing, ref bool ours) where T : GameObject
        {
            InteractionTuning t = AutonomyTuning.GetTuning(row, typeof(T).FullName), d = AutonomyTuning.GetTuning(row, donorObject);
            if (t == null || d == null || t.mTradeoff == null || d.mTradeoff == null) return;  // not loaded yet, or a mod took the row out
            ErwOld old;
            bool have = sErwOld.TryGetValue(t, out old) && ReferenceEquals(t.mTradeoff, old.OurTrade);
            if (have && on) { ours = true; return; }
            if (!have && !ErwNeeds(whole, t.mTradeoff.mOutputs.Count, ErwAdvertises(t), ErwAdvertises(d))) return;
            if (!have && !on) { missing = true; return; }

            List<GameObject> mapped = new List<GameObject>();
            foreach (T o in Sims3.Gameplay.Queries.GetObjects<T>()) if (o != null && o.CurrentCommodityInteractionMap != null) mapped.Add(o);
            foreach (GameObject o in mapped) ErwMap(o, t, false);  // with the old outputs, before they change
            if (have)
            {
                ErwRestore(t, old);
                missing = true;
            }
            else
            {
                ErwGive(t, d, whole);
                ours = true;
            }
            foreach (GameObject o in mapped) ErwMap(o, t, true);
        }

        static void ErwMap(GameObject o, InteractionTuning t, bool add)
        {
            foreach (InteractionObjectPair p in o.Interactions)
            {
                if (!ReferenceEquals(p.Tuning, t)) continue;
                if (add) o.CurrentCommodityInteractionMap.AddInteractionsForObject(p);
                else o.CurrentCommodityInteractionMap.RemoveInteractionForObject(p);
            }
        }

        static void ErwGive(InteractionTuning t, InteractionTuning d, bool whole)
        {
            ErwOld old = new ErwOld();
            old.Trade = t.mTradeoff;
            old.Avail = t.Availability;
            old.Checks = t.mChecks;
            old.Topic = t.ActionTopic;
            Tradeoff from = whole ? d.mTradeoff : t.mTradeoff;
            List<CommodityChange> outputs = new List<CommodityChange>();
            foreach (CommodityChange c in from.mOutputs) outputs.Add(c.Clone());
            if (!whole)
                foreach (CommodityChange c in d.mTradeoff.mOutputs) if (!ErwHas(outputs, c.Commodity)) outputs.Add(c.Clone());
            Tradeoff n = new Tradeoff(from.mName, from.mNumParameters, new List<CommodityChange>(from.mInputs), outputs, from.mVariableRestrictions);
            ErwFields(from, n);
            n.mOutputs = outputs;
            if (whole)
            {
                Availability a = new Availability();
                ErwFields(d.Availability, a);
                t.Availability = a;
                t.mChecks = new List<CheckWhat>(d.mChecks);
                t.ActionTopic = d.ActionTopic;
            }
            old.OurTrade = n;
            t.mTradeoff = n;
            sErwOld[t] = old;
        }

        static void ErwRestore(InteractionTuning t, ErwOld old)
        {
            t.mTradeoff = old.Trade;
            t.Availability = old.Avail;
            t.mChecks = old.Checks;
            t.ActionTopic = old.Topic;
            sErwOld.Remove(t);
        }

        static bool ErwHas(List<CommodityChange> list, CommodityKind k)
        {
            foreach (CommodityChange c in list) if (c.Commodity == k) return true;
            return false;
        }

        // A copy of its own, so that a mod which retunes the donor does not retune this row too.
        static void ErwFields(object from, object to)
        {
            foreach (FieldInfo f in from.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) f.SetValue(to, f.GetValue(from));
        }

        // The adverts are in the row already, so the maps hold the pair already: only the flag is in the way. Babies are taken out,
        // as in EA's open row of the same action on the imaginary friend doll.
        static void ErwOpen(bool on, ref bool missing, ref bool ours)
        {
            InteractionTuning t = AutonomyTuning.GetTuning(kErwPlay, "Sims3.Gameplay.Objects.Miscellaneous.StuffedAnimal");
            if (t == null || t.Availability == null) return;
            FieldInfo f = typeof(InteractionTuning).GetField("mFlags", BindingFlags.Instance | BindingFlags.NonPublic);
            byte flags = Convert.ToByte(f.GetValue(t));
            ErwOld old;
            bool closed = (flags & kErwNoAuto) != 0, have = sErwOld.TryGetValue(t, out old) && !closed;
            if (!closed && !have) return;  // a mod opened it
            if (on)
            {
                ours = true;
                if (have) return;
                old = new ErwOld();
                old.Ages = t.Availability.AgeSpeciesAvailabilityFlags;
                sErwOld[t] = old;
                t.Availability.AgeSpeciesAvailabilityFlags = old.Ages & ~CASAGSAvailabilityFlags.HumanBaby;
                f.SetValue(t, Enum.ToObject(f.FieldType, (byte)(flags & ~kErwNoAuto)));
                return;
            }
            missing = true;
            if (!have) return;
            t.Availability.AgeSpeciesAvailabilityFlags = old.Ages;
            f.SetValue(t, Enum.ToObject(f.FieldType, (byte)(flags | kErwNoAuto)));
            sErwOld.Remove(t);
        }
    }
}

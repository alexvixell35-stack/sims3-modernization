using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;
using FM = Ts3Fixes.FarSimModel;
using T4 = Ts3Fixes.FarSimT4Core;
using FB = Ts3Fixes.FarBuffCore;

namespace Ts3Fixes
{
    // Harness side of the occult round trip (docs/2020, far-Sim must-fix M5 of docs/handoff/far-search-1212.md). No switch, no
    // counter, no game effect unless a repro calls it (repro farsim-occult-roundtrip: reflect_call Ts3Fixes.Fixes.FarOccultCheck).
    //   census            NPCs that pass every far rule but the occult one, per occult type (the rule as with the switch off, mask 0)
    //   arm [Type|Alien]  forced go-far (FarSimCorrect.cs FscForce, the real path) of the lowest-id such NPC, of that type when
    //                     one is named; records its digest while it still has a Sim
    //   held              throws unless the armed Sim is a T4 placeholder with no Sim object
    //   wake              camera to its home lot (the approach wake, as FarSimT4Check restore-arm)
    //   compare           the digest of the rebuilt Sim; every difference is listed
    // Digest, two classes (docs/2020 §4). Hard (a difference is WRONG): what EA keeps on the SimDescription and what its
    // instantiate must build again: occult types, alien DNA, zombie flag, favorite food, supernatural data, visible traits,
    // outfit counts per category, the plain fields of each occult class (numbers, flags, names, list sizes; read by reflection,
    // so a type added later is covered), which occult motives the Sim has. Soft (listed, not WRONG): what any rebuilt Sim
    // gets new, occult or not: motive values, moodlets, inventory size, the outfit worn.
    // Hollow ("as expected: N/A"): no far-eligible occult NPC, or the Sim was held again before the compare.
    public static partial class Fixes
    {
        static ulong sFocId;
        static SimDescription sFocDesc;
        static bool sFocHeld;
        // set by Ft4Demote when the armed Sim is held: a held Sim with a due alarm (its description or occupation) is
        // rebuilt within minutes (cal-1213p: golive kind 1), so a polled snapshot can miss the whole hold
        static int sFocHolds;
        // cal-1213r: the armed fairy got a household tie (FsExcl XTie) before any hold and stayed excluded; held re-arms
        // another candidate (at most kFocRearmMax times a run) instead of failing on a Sim that may never go far
        const int kFocRearmMax = 3;
        static int sFocRearms;
        // a timed moodlet (exclusion 14) comes and goes: the forced arm clears it on the NPC and waits, at most this often a run
        // (cal-1213r: the fairy got one before the hold; fall-1213b: the re-arm then found no other candidate far enough away)
        const int kFocClearMax = 5;
        static int sFocClears;

        // The NPC's moodlets that FarBuff.cs FbClass counts (the same per-buff test), removed; returns how many.
        static int FocClearTimedBuffs(Sim s)
        {
            if (s.BuffManager == null) return 0;
            List<BuffNames> g = new List<BuffNames>();
            foreach (BuffInstance b in s.BuffManager.Buffs)
            {
                if (b == null) continue;
                int o = b.mBuff == null ? 4 : FbOver(b.mBuff.GetType(), true) | FbOver(b.GetType(), false);
                if (b.mBuff != null && b.mBuff.AttemptAutoSolve && b.mBuff.SolveCommodity != CommodityKind.None) o |= 2;
                if (FB.One(b.TimeoutCount, (o & 4) == 0, (o & 1) != 0, (o & 2) != 0) != FB.kNone) g.Add(b.Guid);
            }
            foreach (BuffNames n in g) s.BuffManager.RemoveElement(n);
            return g.Count;
        }
        static long sFocHeldAt = -1;
        static void FocNoteHeld(ulong id, long now) { if (id != 0 && id == sFocId) { sFocHolds++; sFocHeldAt = now; } }
        static SortedDictionary<string, string> sFocHard, sFocSoft;
        // the motives an occult adds or takes away (OccultVampire, OccultFairy, OccultWitch.CreateMotives, Motives.CreateMotives [verified, decompiled])
        static readonly CommodityKind[] kFocMotives = { CommodityKind.Hunger, CommodityKind.VampireThirst, CommodityKind.AuraPower, CommodityKind.MagicFatigue, CommodityKind.AlienBrainPower, CommodityKind.TraitLycanthropyHuman };

        public static string FarOccultCheck(string op)
        {
            string r;
            try { r = FocCheck(op ?? ""); }
            catch (Exception e) { string st = e.StackTrace ?? ""; r = "error " + e.GetType().Name + ": " + e.Message + " at " + (st.Length > 400 ? st.Substring(0, 400) : st).Replace("\r", "").Replace("\n", " | "); }   // the frames name the step that threw
            r = r + " (" + op + ")";
            DiagLine("faroccult check: " + r);
            if (!r.StartsWith("as expected") && !r.StartsWith("armed")) throw new InvalidOperationException("faroccult check: " + r);
            return r;
        }

        static uint FocTypes(SimDescription d) { return d.OccultManager != null ? (uint)d.OccultManager.CurrentOccultTypes : 0u; }
        static string FocNames(SimDescription d) { return (d.OccultManager != null ? d.OccultManager.CurrentOccultTypes.ToString() : "?") + (d.IsAlien ? "+Alien" : ""); }

        // An NPC that only the occult rule keeps near: every rule of a take but FwOccultOk (FarSimT4.cs Ft4AgeOk, FarSimShadow.cs FsExcl).
        static bool FocOnlyOccult(Sim s)
        {
            SimDescription d = s != null && !s.HasBeenDestroyed ? s.SimDescription : null;
            return d != null && s.InWorld && !IsPlayerSim(s) && (FocTypes(d) != 0 || d.IsAlien) && Ft4HumanAgeOk(d) && Ft4CareerOk(d) && FsExcl(s) == FM.XNone;
        }

        static bool FocIsType(SimDescription d, string type)
        {
            if (type == null) return true;
            if (string.Equals(type, "Alien", StringComparison.OrdinalIgnoreCase)) return d.IsAlien;
            return (FocTypes(d) & (uint)(OccultTypes)Enum.Parse(typeof(OccultTypes), type, true)) != 0;
        }

        static void FocDigest(SimDescription d, SortedDictionary<string, string> hard, SortedDictionary<string, string> soft)
        {
            OccultManager om = d.OccultManager;
            hard["occult types"] = om != null ? om.CurrentOccultTypes.ToString() : "no manager";
            hard["alien dna"] = d.AlienDNAPercentage.ToString("0.###");
            hard["zombie flag"] = d.IsZombie.ToString();
            hard["favorite food"] = d.FavoriteFood.ToString();
            hard["supernatural data"] = d.SupernaturalData != null ? d.SupernaturalData.GetType().Name : "none";
            hard["visible traits"] = d.TraitManager != null ? d.TraitManager.CountVisibleTraits().ToString() : "none";
            foreach (OutfitCategories c in Enum.GetValues(typeof(OutfitCategories)))
            {
                int n = d.GetOutfitCount(c);
                if (n != 0) hard["outfits " + c] = n.ToString();
            }
            if (om != null)
                foreach (OccultTypes t in Enum.GetValues(typeof(OccultTypes)))
                {
                    OccultBaseClass o = t != OccultTypes.None ? om.GetOccultType(t) : null;
                    if (o == null) continue;
                    for (Type ty = o.GetType(); ty != null && ty != typeof(object); ty = ty.BaseType)
                        foreach (FieldInfo f in ty.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        {
                            Type ft = f.FieldType;
                            string key = t + "." + f.Name;
                            object v = f.GetValue(o);
                            // the night benefits follow the clock: SunsetCallback sets the flag, the sunrise one clears it [verified, decompiled OccultVampire]
                            if (f.Name == "mAppliedNightBenefits") soft[key] = "" + v;
                            else if (ft.IsPrimitive || ft.IsEnum || ft == typeof(string)) hard[key] = v == null ? "null" : v.ToString();
                            else if (typeof(ICollection).IsAssignableFrom(ft)) hard[key] = "count " + (v == null ? 0 : ((ICollection)v).Count);   // no list and an empty list are the same state
                        }
                }
            Sim s = d.CreatedSim;
            if (s == null || s.HasBeenDestroyed) return;
            string kinds = "";
            if (s.Autonomy != null && s.Autonomy.Motives != null)
            {
                foreach (Motive m in s.Autonomy.Motives.AllMotives) if (m != null) soft["sim motive " + m.Commodity] = m.Value.ToString("0");
                foreach (CommodityKind k in kFocMotives) if (soft.ContainsKey("sim motive " + k)) kinds += (kinds.Length > 0 ? "," : "") + k;
            }
            hard["sim occult motives"] = kinds;
            List<string> buffs = new List<string>();
            if (s.BuffManager != null) foreach (BuffInstance b in s.BuffManager.Buffs) if (b != null) buffs.Add(b.Guid.ToString());
            buffs.Sort(StringComparer.Ordinal);
            soft["sim moodlets"] = string.Join(",", buffs.ToArray());
            soft["sim inventory items"] = s.Inventory != null ? s.Inventory.NumItemsStored.ToString() : "none";
            soft["sim outfit worn"] = s.CurrentOutfitCategory + "/" + s.CurrentOutfitIndex;
        }

        // every key of either side whose values differ; sim: false leaves the Sim-side keys out
        static string FocDiff(SortedDictionary<string, string> a, SortedDictionary<string, string> b, bool sim, out int same)
        {
            string r = "";
            same = 0;
            // not the copy constructor: the game's Mono throws ArgumentOutOfRangeException copying an empty SortedDictionary
            SortedDictionary<string, string> keys = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> e in a) keys[e.Key] = null;
            foreach (KeyValuePair<string, string> e in b) keys[e.Key] = null;
            foreach (string k in keys.Keys)
            {
                if (!sim && k.StartsWith("sim ")) continue;
                string x, y;
                if (!a.TryGetValue(k, out x)) x = "(none)";
                if (!b.TryGetValue(k, out y)) y = "(none)";
                if (x == y) same++;
                else r += (r.Length > 0 ? "; " : "") + k + " " + x + " -> " + y;
            }
            return r;
        }

        static string FocCheck(string op)
        {
            string[] w = op.Split(' ');
            if (w[0] == "census")
            {
                SortedDictionary<string, int> n = new SortedDictionary<string, int>(StringComparer.Ordinal);
                int only = 0, all = 0, open = 0;
                foreach (Sim s in LotManager.Actors)
                {
                    SimDescription d = s != null && !s.HasBeenDestroyed ? s.SimDescription : null;
                    if (d == null || IsPlayerSim(s) || (FocTypes(d) == 0 && !d.IsAlien)) continue;
                    all++;
                    if (!FocOnlyOccult(s)) continue;
                    only++;
                    if (FwOccultOk(d)) open++;
                    string key = FocNames(d);
                    int c; n.TryGetValue(key, out c); n[key] = c + 1;
                }
                string per = "";
                foreach (KeyValuePair<string, int> e in n) per += (per.Length > 0 ? ", " : "") + e.Key + " " + e.Value;
                return "as expected: census: " + only + " of " + all + " occult or alien NPCs pass every far rule but the occult one (" + per + "); " + open + " of them may go far now (farsimoccult "
                    + ShortcutOn("farsimoccult") + ", mask 0x" + Instantiator.kFarSimOccultTypes.ToString("x") + ")";
            }
            if (w[0] == "arm")
            {
                sFocId = 0; sFocDesc = null; sFocHeld = false; sFocHolds = 0; sFocHeldAt = -1;
                string type = w.Length > 1 ? w[1] : null;
                if (sFs == null || !Ft4On()) return "WRONG: needs the live driver and farsimt4 (farsim + farsimt3 + farhold + farsimt4 on, farsimshadow off, FarSimShadow start)";
                if (sFsViewers.Count == 0) return "armed: no boundary pass yet (no viewer points)";
                List<Sim> l = new List<Sim>();
                foreach (Sim s in LotManager.Actors)
                    if (FocOnlyOccult(s) && FocIsType(s.SimDescription, type) && !s.SimInRabbitHolePosture) l.Add(s);  // parked too: with farsimoccult on, an occult NPC may go far by itself first
                l.Sort(FsCmpSim);
                string refused = "";
                long now = SimClock.CurrentTicks;
                // fit: the homes sit at a different distance from the viewers each run (cal-1213n 470 m, cal-1213q 130-280 m),
                // so R_far is lowered (never raised) until the farthest candidate home clears the T4 band by 30 m
                string fit = "";
                int far = -1;
                foreach (Sim s in l)
                    if (FwOccultOk(s.SimDescription) && s.SimDescription.LotHome != null) far = Math.Max(far, FsDistCm(s.SimDescription.LotHome.GetCenterPosition()));
                int wantM = (far - kFt4GapCm - 3000) / 100;
                if (far > 0 && far <= sFs.C.FarRadiusCm + kFt4GapCm && wantM >= 100) fit = "; R_far fitted: " + FarSimShadow("set FarRadiusM " + wantM);
                foreach (Sim s in l)
                {
                    SimDescription d = s.SimDescription;
                    if (!FwOccultOk(d)) { refused += (refused.Length > 0 ? ", " : "") + d.FullName + ": occult rule (switch off, type not in the mask)"; continue; }
                    int ex = FsExcl(s);
                    if (ex != 0) { refused += (refused.Length > 0 ? ", " : "") + d.FullName + ": excluded " + ex; continue; }
                    // T4 holds only a Sim at home past R_far + gap: a home inside that band parks but is never held (cal-1213n: 473 m of 500 m)
                    int homeCm = d.LotHome != null ? FsDistCm(d.LotHome.GetCenterPosition()) : -1;
                    if (homeCm <= sFs.C.FarRadiusCm + kFt4GapCm) { refused += (refused.Length > 0 ? ", " : "") + d.FullName + ": home " + homeCm / 100 + " m, T4 needs over " + (sFs.C.FarRadiusCm + kFt4GapCm) / 100 + " m"; continue; }
                    bool parked = Fp.Parked(d.SimDescriptionId);
                    if (!parked)
                    {
                        string no = FscForce(s, now);
                        if (no != null) { refused += (refused.Length > 0 ? ", " : "") + d.FullName + ": " + no; continue; }
                        if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();  // as force-arm: the park needs an idle pass (GF2)
                    }
                    sFocId = d.SimDescriptionId; sFocDesc = d;
                    sFocHard = new SortedDictionary<string, string>(StringComparer.Ordinal); sFocSoft = new SortedDictionary<string, string>(StringComparer.Ordinal);
                    FocDigest(d, sFocHard, sFocSoft);
                    int same;
                    return "armed: forced go-far of " + d.FullName + " (" + FocNames(d) + (parked ? ", already parked" : "") + "); digest " + sFocHard.Count + " hard + " + sFocSoft.Count + " soft fields: "
                        + FocDiff(new SortedDictionary<string, string>(StringComparer.Ordinal), sFocHard, true, out same).Replace("(none) -> ", "") + fit;
                }
                return "armed: no far-eligible occult NPC" + (type != null ? " of type " + type : "") + " (candidates " + l.Count + (refused.Length > 0 ? ", refused: " + refused : "") + ")" + fit;
            }
            if (sFocId == 0) return w[0] == "wake" ? "armed: nothing to wake (hollow)" : w[0] == "held" || w[0] == "compare" ? (sFocRearms > 0 ? "WRONG: the armed Sim got an exclusion and no other candidate could be armed (re-arms " + sFocRearms + ")" : "as expected: N/A, nothing was armed (hollow)") : "WRONG: unknown op " + w[0];
            SimDescription t = sFocDesc;
            Sim sim = t.CreatedSim;
            bool held = sFt4.Has(sFocId);
            if (w[0] == "held")
            {
                sFocHeld = (held && sim == null) || sFocHolds > 0;
                int exNow = !sFocHeld && sim != null && !sim.HasBeenDestroyed ? FsExcl(sim) : 0;
                if (exNow == FM.XTimedBuff && sFocClears < kFocClearMax && !IsPlayerSim(sim))
                {
                    sFocClears++;
                    return "waiting: " + t.FullName + " has a timed moodlet (exclusion 14): cleared " + FocClearTimedBuffs(sim) + " (clear " + sFocClears + " of " + kFocClearMax + ")";
                }
                // a situation (6) or a pending event (11) ends on its own: wait on the same Sim (cfo-1214a: the only fairy got 6, no other candidate)
                if (exNow == FM.XSituation || exNow == FM.XPendingEvent) return "waiting: " + t.FullName + " has exclusion " + exNow + " (a situation or pending event, it ends on its own)";
                if (exNow != 0 && sFocRearms < kFocRearmMax)
                {
                    sFocRearms++;
                    return "WRONG: " + t.FullName + " got exclusion " + exNow + " before any hold; re-arm " + sFocRearms + " of " + kFocRearmMax + ": " + FarOccultCheck("arm");
                }
                string why = "";
                if (sim != null && !sim.HasBeenDestroyed && sFs != null)
                {
                    // the T4 demote test as Ft4Frame runs it, so a WRONG names the rule that keeps the Sim from being held
                    FM.Rec rec = sFs.Find(sFocId);
                    T4.Facts f = Ft4Facts(sim, rec, SimClock.CurrentTicks);
                    why = "; t4 " + T4.kRName[T4.Eligible(f, held)] + " (far record " + (rec != null ? rec.State.ToString() : "none") + ", at home " + f.AtHome + ", on home lot " + f.OnHomeLot
                        + ", age ok " + f.AgeOk + ", career ok " + f.CareerOk + ", excl " + f.Excl + ", on screen " + f.OnScreen + ", dist " + f.DistCm / 100 + " m of " + (f.FarCm + f.GapCm) / 100 + " m)";
                }
                return (sFocHeld ? "as expected: " : "WRONG: ") + t.FullName + " (" + FocNames(t) + ") held " + held + ", holds since arm " + sFocHolds + (sFocHeldAt >= 0 ? " (last " + SimClock.ConvertFromTicks(SimClock.CurrentTicks - sFocHeldAt, TimeUnit.Minutes).ToString("0") + " sim-min ago)" : "") + ", has a Sim " + (sim != null) + ", parked " + Fp.Parked(sFocId) + why;
            }
            if (w[0] == "wake")
            {
                if (t.LotHome == null) return "WRONG: " + t.FullName + " has no home lot";
                CameraController.FocusOnLot(t.LotHome.LotId, 20f, 45f, 0f);
                return "armed: camera to the home lot of " + t.FullName + " (held " + held + ")";
            }
            if (w[0] == "compare")
            {
                if (!sFocHeld) return "WRONG: " + t.FullName + " was never seen held (run held first)";
                bool live = sim != null && !sim.HasBeenDestroyed;
                if (!live && !held) return "WRONG: " + t.FullName + " has no Sim and no placeholder";
                SortedDictionary<string, string> hard = new SortedDictionary<string, string>(StringComparer.Ordinal), soft = new SortedDictionary<string, string>(StringComparer.Ordinal);
                FocDigest(t, hard, soft);
                int same, sameSoft;
                string diff = FocDiff(sFocHard, hard, live, out same), diffSoft = FocDiff(sFocSoft, soft, live, out sameSoft);
                if (diff.Length > 0) return "WRONG: " + t.FullName + " (" + FocNames(t) + ") differs after the round trip: " + diff + (diffSoft.Length > 0 ? " | soft: " + diffSoft : "");
                return "as expected: " + (live ? "" : "N/A, held again before the compare (Sim side not compared); ") + t.FullName + " (" + FocNames(t) + ") round trip whole: " + same + " hard fields equal, soft "
                    + sameSoft + " equal" + (diffSoft.Length > 0 ? ", new on the rebuilt Sim: " + diffSoft : "");
            }
            return "WRONG: unknown op " + w[0];
        }
    }
}

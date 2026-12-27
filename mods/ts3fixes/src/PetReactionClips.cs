using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // petreactionclips (docs/891 §9, default off). EA's reaction tuning names four pet clips no pack has [verified 2026-12-08: idle
    // tuning XML against the installed packages' CLIP keys, with the adult fallback and the start/loop/stop stems; the same four the
    // reporter's notes list]: CheckOut ac_checkOutNewObject_x (no pet has it), PantTonguePet ad_react_stand_ear_perkuplookintensley_x
    // (a typo of ad_react_stand_earPerkupLookIntensely_x), and for horses ad_react_stand_scaredShiver_x and ad_react_stand_twistHead_x.
    // Fix: at world load, a reaction row naming one of them points at a clip that exists for the pets it serves (stand-ins as the
    // reporter chose them; every one checked for each pet type it serves). IdleInfo.AgeSpeciesRestrictions lists who
    // is EXCLUDED [verified live: BlankStarePet, XML "Horses,Cats", reads AllDogsMask, AllLittleDogsMask plus humans and wild animals],
    // so a row serves a pet type whose bits are not in it. A row whose served pets all lack the clip is renamed; a row shared with
    // pets that have it is split: those keep it (the others are excluded), a copy serving only the others gets the stand-in. Switch
    // off puts the rows back. No hook, nothing in saves;
    // household pets included (EA tuning bug fix). Whether a missing reaction clip shows a Sim pose is not shown; a missing clip is
    // the same failure as the perkUpHappy idle (§8).
    public static partial class Fixes
    {
        sealed class PrRule { public string Old, New; public CASAGSAvailabilityFlags Missing; }
        sealed class PrUndo { public IdleInfo Row; public Dictionary<ScriptPosture, string> Names; public CASAGSAvailabilityFlags Species; public List<IdleInfo> In; public IdleInfo Added; }

        const CASAGSAvailabilityFlags kPrAll = unchecked((CASAGSAvailabilityFlags)(-1));  // every pet the row serves lacks the clip
        const CASAGSAvailabilityFlags kPrPets = CASAGSAvailabilityFlags.AllCatsMask | CASAGSAvailabilityFlags.AllDogsMask | CASAGSAvailabilityFlags.AllLittleDogsMask | CASAGSAvailabilityFlags.AllHorsesMask;
        static readonly PrRule[] sPrRules = {
            new PrRule { Old = "ac_checkOutNewObject_x", New = "ac_idle_stand_sniffAround_x", Missing = kPrAll },
            new PrRule { Old = "ad_react_stand_ear_perkuplookintensley_x", New = "ad_react_stand_earPerkupLookIntensely_x", Missing = kPrAll },
            new PrRule { Old = "ad_react_stand_scaredShiver_x", New = "ah_react_earsBackFlickTail_x", Missing = CASAGSAvailabilityFlags.AllHorsesMask },
            new PrRule { Old = "ad_react_stand_twistHead_x", New = "ah_idle_stand_lookAround_x", Missing = CASAGSAvailabilityFlags.AllHorsesMask },
        };
        static readonly List<PrUndo> sPrUndo = new List<PrUndo>();
        static readonly FieldInfo sPrNames = typeof(IdleInfo).GetField("PostureAnimationNames", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly MethodInfo sPrClone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
        static string sPrLast = "not run";

        static Dictionary<ScriptPosture, string> PrNames(IdleInfo i) { return sPrNames == null ? null : sPrNames.GetValue(i) as Dictionary<ScriptPosture, string>; }

        static bool PrRename(Dictionary<ScriptPosture, string> names, string from, string to)
        {
            bool any = false;
            foreach (ScriptPosture p in new List<ScriptPosture>(names.Keys))
                if (string.Equals(names[p], from, StringComparison.OrdinalIgnoreCase)) { names[p] = to; any = true; }
            return any;
        }

        static string PrApply(bool on)
        {
            try
            {
                if (!on)
                {
                    int n = sPrUndo.Count;
                    for (int k = sPrUndo.Count - 1; k >= 0; k--)
                    {
                        PrUndo u = sPrUndo[k];
                        if (u.Added != null) u.In.Remove(u.Added);
                        else { sPrNames.SetValue(u.Row, u.Names); u.Row.AgeSpeciesRestrictions = u.Species; }
                    }
                    sPrUndo.Clear();
                    sPrLast = "off: " + n + " changes undone";
                    return sPrLast;
                }
                if (sPrNames == null || sPrClone == null) return sPrLast = "not applied: IdleInfo.PostureAnimationNames or MemberwiseClone not found";
                if (sPrUndo.Count > 0) return sPrLast;  // applied already in this load
                if (IdleManager.sReactionAnimations == null) return sPrLast = "not applied: no reaction table";
                string done = "";
                foreach (IdleAnimationInfo info in IdleManager.sReactionAnimations.Values)
                {
                    if (info == null || info.Animations == null) continue;
                    foreach (IdleInfo row in new List<IdleInfo>(info.Animations))
                    {
                        Dictionary<ScriptPosture, string> names = PrNames(row);
                        if (names == null) continue;
                        foreach (PrRule r in sPrRules)
                        {
                            bool named = false;
                            foreach (string v in names.Values) if (string.Equals(v, r.Old, StringComparison.OrdinalIgnoreCase)) named = true;
                            if (!named) continue;
                            // restrictions = excluded; served pets = pet bits not excluded; hit = served pets that lack the clip
                            CASAGSAvailabilityFlags species = row.AgeSpeciesRestrictions, served = kPrPets & ~species, hit = served & r.Missing;
                            if (hit == 0) continue;  // the row serves only pets that have the clip
                            if ((served & ~r.Missing) == 0)
                            {   // every pet the row serves lacks the clip: rename in place
                                sPrUndo.Add(new PrUndo { Row = row, Names = new Dictionary<ScriptPosture, string>(names), Species = species });
                                Dictionary<ScriptPosture, string> copy = new Dictionary<ScriptPosture, string>(names);
                                PrRename(copy, r.Old, r.New);
                                sPrNames.SetValue(row, copy);
                                done += " " + r.Old + " -> " + r.New + " (serves " + served + ");";
                            }
                            else
                            {   // split: the pets with the clip keep the row, a copy serves the others with the stand-in
                                IdleInfo add = (IdleInfo)sPrClone.Invoke(row, null);
                                Dictionary<ScriptPosture, string> copy = new Dictionary<ScriptPosture, string>(names);
                                PrRename(copy, r.Old, r.New);
                                sPrNames.SetValue(add, copy);
                                add.AgeSpeciesRestrictions = kPrAll & ~hit;  // the copy serves only the pets that lack the clip
                                sPrUndo.Add(new PrUndo { Row = row, Names = names, Species = species });
                                row.AgeSpeciesRestrictions = species | hit;  // the original no longer serves them
                                info.Animations.Insert(info.Animations.IndexOf(row) + 1, add);
                                sPrUndo.Add(new PrUndo { In = info.Animations, Added = add });
                                done += " " + r.Old + " split: " + (served & ~r.Missing) + " keep it, " + hit + " -> " + r.New + ";";
                            }
                            break;
                        }
                    }
                }
                sPrLast = "on: " + sPrUndo.Count + " changes:" + done;
                return sPrLast;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PiError(e); return "error: " + e.Message; }
        }

        // PetIdleWorldLoad: EA's reaction rows, parsed once at start
        static void PetReactionClipsWorldLoad()
        {
            if (ShortcutOn("petreactionclips")) DiagLine("petidle reactions: " + PrApply(true));
            else if (sPrUndo.Count > 0) DiagLine("petidle reactions: " + PrApply(false));
        }

        // PetIdleCheck("reactions"): applies the switch now and lists every reaction row that names one of the four clips
        static string PrCheck()
        {
            string applied = PrApply(ShortcutOn("petreactionclips")), rows = "";
            if (IdleManager.sReactionAnimations != null)
                foreach (KeyValuePair<ReactionTypes, IdleAnimationInfo> kv in IdleManager.sReactionAnimations)
                    if (kv.Value != null && kv.Value.Animations != null)
                        foreach (IdleInfo row in kv.Value.Animations)
                        {
                            Dictionary<ScriptPosture, string> names = PrNames(row);
                            if (names == null) continue;
                            foreach (string n in names.Values)
                                foreach (PrRule r in sPrRules)
                                    if (string.Equals(n, r.Old, StringComparison.OrdinalIgnoreCase) || string.Equals(n, r.New, StringComparison.OrdinalIgnoreCase))
                                    { rows += " " + kv.Key + ": " + n + " (serves " + (kPrPets & ~row.AgeSpeciesRestrictions) + ");"; goto next; }
                            next: ;
                        }
            return "switch " + ShortcutOn("petreactionclips") + "; " + applied + "; rows now:" + rows;
        }
    }
}

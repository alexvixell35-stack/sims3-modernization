using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros of the seven occult fixes (ts3fixes OccultFix.cs, docs/2036), one step per fix:
    //   vampcuretrait_force, curebite_force, zombieflagswap_force, werewolfvoice_force, zombiegohomehh_force,
    //   brainfreezechance_force, mermaidtimer_force.
    // Each takes {op: "setup"|"trigger"|"read"|"undo"}. setup builds the case with EA's own methods on a fresh Sim (never one an
    // earlier arm used), trigger runs EA's buggy path once (counter deltas are taken around it), read returns
    // "line" = "<sw> force (switch off|on): <facts>; would n, fixed n, errors n; verdict: BROKEN|FIXED|NOBUG" (BROKEN = EA's
    // bug showed and the would counter rose; FIXED = the fixed outcome and the fixed counter rose) and undo puts back what
    // setup changed. A setup that cannot be made throws, so the job fails instead of passing.
    //   vampcuretrait: a not-instantiated NPC gets EA's AddOccultType(Vampire) (adds VampireHiddenTrait); RemoveOccultType
    //     runs OccultVampire.OnRemoval, which returns at once for a Sim with no CreatedSim: the trait stays (BROKEN).
    //   curebite: an NPC with EA's VampireBite buff; BuffFeelingCured.CureTheSim removes occults and zombie buffs, not the
    //     bite (BROKEN: the bite stays and turns the Sim when it ends); the fix removes it without the turn.
    //   zombieflagswap: an NPC with PermaZombie gets Zombie: BuffZombie.OnAddition sets IsZombie, then BuffTransformation's
    //     OnAddition removes PermaZombie, whose OnRemoval clears it (BROKEN: Zombie buff, IsZombie false).
    //   werewolfvoice: an NPC werewolf with EA's wolf-form pitch (saved pitch, VoicePitchModifier 0, as the transformation
    //     sets) loses the Werewolf buff by RemoveElement (not the transformation to human): the pitch stays 0 (BROKEN).
    //   zombiegohomehh: the selected household Sim gets BuffTransformationCallback.OnRemovalOfZombification (what the
    //     zombie buff's end calls): EA queues GoHome (BROKEN); the fix spares household Sims.
    //   brainfreezechance: up to 20 calls of BuffZombieFreeze.OnTimeout on an NPC: with the shipped 0.5 read as percent the
    //     Sim is (almost) never zombified (BROKEN: <= 1 of 20); read as 0.5 about half the time (FIXED: >= 4, stops there).
    //   mermaidtimer: an OccultMermaid made with EA's constructor for an NPC's description; SetupSimHandlers starts the
    //     24-hour Diving Deficiency alarm, a second call (what every load / instantiation does) restarts it: a new handle
    //     (BROKEN); the fix keeps the pending one.
    public static partial class Handlers
    {
        static void RegisterForceOccult()
        {
            Dispatcher.Register("vampcuretrait_force", ForceVampCureTrait);
            Dispatcher.Register("curebite_force", ForceCureBite);
            Dispatcher.Register("zombieflagswap_force", ForceZombieFlagSwap);
            Dispatcher.Register("werewolfvoice_force", ForceWerewolfVoice);
            Dispatcher.Register("zombiegohomehh_force", ForceZombieGoHome);
            Dispatcher.Register("brainfreezechance_force", ForceBrainFreeze);
            Dispatcher.Register("mermaidtimer_force", ForceMermaidTimer);
        }

        const int kOcfLast = 22828;
        static int[] sOcfBase, sOcfAfter;
        static readonly List<SimDescription> sOcfUsed = new List<SimDescription>();
        static Sim sOcfSim;
        static SimDescription sOcfDesc;
        static string sOcfFacts;
        static bool sOcfBroken, sOcfFixed;

        static int[] OcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOcfLast) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void OcfBegin() { sOcfBase = (int[])OcfCounters().Clone(); sOcfAfter = null; }
        static void OcfEnd(string facts, bool broken, bool fixedOutcome)
        {
            sOcfAfter = (int[])OcfCounters().Clone();
            sOcfFacts = facts; sOcfBroken = broken; sOcfFixed = fixedOutcome;
        }

        // k = the fix's first slot (would), k+1 fixed, k+2 fixed household Sim (split) and k+3 errors
        static object OcfRead(string sw, int k, bool split)
        {
            if (sOcfBase == null || sOcfAfter == null) throw new McpException(sw + "_force: run op setup and trigger before read");
            int[] b = sOcfBase, c = sOcfAfter;
            int would = c[k] - b[k], fx = c[k + 1] - b[k + 1] + (split ? c[k + 2] - b[k + 2] : 0), err = c[k + 3] - b[k + 3];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : sOcfBroken && would > 0 && fx == 0 ? "BROKEN" : sOcfFixed && fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sOcfFacts + "; would " + would + ", fixed " + fx + ", errors " + err + "; verdict: " + verdict;
            r["would_" + k] = would; r["fixed_" + (k + 1)] = fx; r["errors_" + (k + 3)] = err;
            sOcfAfter = null;
            return r;
        }

        static bool OcfNpcHousehold(Household h)
        {
            return h != null && h != Household.ActiveHousehold && !h.IsSpecialHousehold;
        }

        // an instantiated human NPC (teen or older, not selectable, a normal non-active household), no occult, no transformation
        static Sim OcfPickNpc(string sw)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s == PlumbBob.SelectedActor) continue;
                SimDescription d = s.SimDescription;
                if (d == null || !d.IsHuman || !d.TeenOrAbove || d.IsPregnant || d.IsZombie || sOcfUsed.Contains(d)) continue;
                if (!OcfNpcHousehold(s.Household) || s.Service != null || s.BuffManager == null || s.TraitManager == null) continue;
                if (s.OccultManager == null || s.OccultManager.CurrentOccultTypes != OccultTypes.None || s.BuffManager.HasTransformBuff()) continue;
                sOcfUsed.Add(d);
                return s;
            }
            throw new McpException(sw + "_force: no fresh instantiated NPC Sim (human, teen or older, no occult, not in the active or a service household)");
        }

        static BuffInstance OcfBuff(BuffNames n) { BuffInstance bi; return BuffManager.BuffDictionary.TryGetValue((ulong)n, out bi) ? bi : null; }

        static void OcfRemoveBuff(Sim s, BuffNames n) { if (s != null && !s.HasBeenDestroyed && s.BuffManager != null && s.BuffManager.HasElement(n)) s.BuffManager.RemoveElement(n); }

        static object OcfDone(bool had) { Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }

        static object OcfSetupAnswer(string who)
        {
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = who;
            return r;
        }

        // ---- vampcuretrait --------------------------------------------------------------------------------------------
        static FavoriteFoodType sOcfFood, sOcfPrevFood;
        static object ForceVampCureTrait(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sOcfDesc != null; OcfVampUndo(); return OcfDone(had); }
            if (op == "setup")
            {
                OcfVampUndo();
                SimDescription pick = null;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (!OcfNpcHousehold(h)) continue;
                    foreach (SimDescription d in h.AllSimDescriptions)
                    {
                        if (d == null || d.CreatedSim != null || !d.IsHuman || !d.TeenOrAbove || sOcfUsed.Contains(d) || d.TraitManager == null) continue;
                        if (d.OccultManager == null || d.OccultManager.CurrentOccultTypes != OccultTypes.None || d.TraitManager.HasElement(TraitNames.VampireHiddenTrait)) continue;
                        pick = d; break;
                    }
                    if (pick != null) break;
                }
                if (pick == null) throw new McpException("vampcuretrait_force: no not-instantiated NPC (human, teen or older, no occult) in a normal household");
                sOcfUsed.Add(pick);
                sOcfDesc = pick;
                sOcfFood = pick.FavoriteFood; sOcfPrevFood = pick.OccultManager.PreviousFavoriteFood;
                pick.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false);
                if (!pick.OccultManager.HasOccultType(OccultTypes.Vampire) || !pick.TraitManager.HasElement(TraitNames.VampireHiddenTrait))
                    throw new McpException("vampcuretrait_force: EA's AddOccultType(Vampire) did not make " + pick.FullName + " a vampire with VampireHiddenTrait (Late Night not loaded?)");
                return OcfSetupAnswer(pick.FullName);
            }
            if (sOcfDesc == null) throw new McpException("vampcuretrait_force: run op setup first");
            if (op == "trigger")
            {
                OcfBegin();
                sOcfDesc.OccultManager.RemoveOccultType(OccultTypes.Vampire);
                bool vamp = sOcfDesc.OccultManager.HasOccultType(OccultTypes.Vampire), trait = sOcfDesc.TraitManager.HasElement(TraitNames.VampireHiddenTrait);
                OcfEnd(sOcfDesc.FullName + " (not instantiated) cured of vampirism by RemoveOccultType: vampire " + vamp + ", VampireHiddenTrait " + (trait ? "kept" : "gone"), !vamp && trait, !vamp && !trait);
                return OcfDone(true);
            }
            if (op != "read") throw new McpException("vampcuretrait_force: op setup|trigger|read|undo");
            return OcfRead("vampcuretrait", 22800, true);
        }

        static void OcfVampUndo()
        {
            SimDescription d = sOcfDesc;
            sOcfDesc = null;
            if (d == null || d.OccultManager == null) return;
            if (d.OccultManager.HasOccultType(OccultTypes.Vampire)) d.OccultManager.RemoveOccultType(OccultTypes.Vampire);
            if (d.TraitManager != null && d.TraitManager.HasElement(TraitNames.VampireHiddenTrait)) d.TraitManager.RemoveElement(TraitNames.VampireHiddenTrait);
            d.FavoriteFood = sOcfFood; d.OccultManager.PreviousFavoriteFood = sOcfPrevFood;
        }

        // ---- curebite --------------------------------------------------------------------------------------------------
        static object ForceCureBite(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sOcfSim != null; OcfCureUndo(); return OcfDone(had); }
            if (op == "setup")
            {
                OcfCureUndo();
                Sim s = OcfPickNpc("curebite");
                sOcfSim = s;
                s.BuffManager.AddElement(BuffNames.VampireBite, Origin.None);
                if (!s.BuffManager.HasElement(BuffNames.VampireBite)) throw new McpException("curebite_force: EA refused the VampireBite buff on " + s.FullName + " (Late Night not loaded?)");
                return OcfSetupAnswer(s.FullName);
            }
            if (sOcfSim == null) throw new McpException("curebite_force: run op setup first");
            if (op == "trigger")
            {
                BuffInstance cur = OcfBuff(BuffNames.FeelingCured);
                BuffFeelingCured cured = cur != null ? cur.mBuff as BuffFeelingCured : null;
                if (cured == null) throw new McpException("curebite_force: BuffFeelingCured not in BuffManager.BuffDictionary");
                OcfBegin();
                cured.CureTheSim(sOcfSim.BuffManager);
                bool bite = sOcfSim.BuffManager.HasElement(BuffNames.VampireBite), vamp = sOcfSim.OccultManager.HasOccultType(OccultTypes.Vampire);
                OcfEnd(sOcfSim.FullName + " with a vampire bite cured by EA's BuffFeelingCured.CureTheSim: bite " + (bite ? "kept (turns the Sim when it ends)" : "gone") + ", vampire " + vamp, bite, !bite && !vamp);
                return OcfDone(true);
            }
            if (op != "read") throw new McpException("curebite_force: op setup|trigger|read|undo");
            return OcfRead("curebite", 22804, true);
        }

        // a bite left by the off arm goes through the fix's own no-turn path (Fixes.sOccCuring), never EA's turn
        static void OcfCureUndo()
        {
            Sim s = sOcfSim;
            sOcfSim = null;
            if (s == null || s.HasBeenDestroyed || s.BuffManager == null || !s.BuffManager.HasElement(BuffNames.VampireBite)) return;
            Type fx = FindType("Ts3Fixes.Fixes");
            FieldInfo f = fx != null ? fx.GetField("sOccCuring", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public) : null;
            if (f == null) throw new McpException("curebite_force: Ts3Fixes.Fixes.sOccCuring not found, the bite on " + s.FullName + " was left");
            f.SetValue(null, s);
            try { s.BuffManager.RemoveElement(BuffNames.VampireBite); }
            finally { f.SetValue(null, null); }
        }

        // ---- zombieflagswap ----------------------------------------------------------------------------------------------
        static object ForceZombieFlagSwap(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sOcfSim != null; OcfZombieUndo(); return OcfDone(had); }
            if (op == "setup")
            {
                OcfZombieUndo();
                Sim s = OcfPickNpc("zombieflagswap");
                sOcfSim = s;
                s.BuffManager.AddElement(BuffNames.PermaZombie, Origin.None);
                if (!s.BuffManager.HasElement(BuffNames.PermaZombie) || !s.SimDescription.IsZombie) throw new McpException("zombieflagswap_force: EA's PermaZombie buff not added to " + s.FullName + " (Supernatural not loaded?)");
                return OcfSetupAnswer(s.FullName);
            }
            if (sOcfSim == null) throw new McpException("zombieflagswap_force: run op setup first");
            if (op == "trigger")
            {
                // BuffTransformation.ShouldAdd refuses any transform buff while the Sim's outfit swap is pending, and PermaZombie's
                // OnAddition queues one (GenerateAndApplyTransformOutfit): EA then never runs BuffZombie.OnAddition (p1221b NOBUG,
                // Zombie False). The repro waits for the swap (setup waitS); still pending here is a harness problem, not NOBUG.
                if (sOcfSim.IsOutfitPending()) throw new McpException("zombieflagswap_force: " + sOcfSim.FullName + "'s PermaZombie outfit swap is still pending, EA's ShouldAdd would refuse the Zombie buff; wait longer after setup");
                OcfBegin();
                sOcfSim.BuffManager.AddElement(BuffNames.Zombie, Origin.None);
                bool z = sOcfSim.BuffManager.HasElement(BuffNames.Zombie), p = sOcfSim.BuffManager.HasElement(BuffNames.PermaZombie), flag = sOcfSim.SimDescription.IsZombie;
                OcfEnd(sOcfSim.FullName + " PermaZombie then Zombie buff: Zombie " + z + ", PermaZombie " + p + ", IsZombie " + flag, z && !flag, z && flag);
                return OcfDone(true);
            }
            if (op != "read") throw new McpException("zombieflagswap_force: op setup|trigger|read|undo");
            return OcfRead("zombieflagswap", 22808, true);
        }

        static void OcfZombieUndo()
        {
            Sim s = sOcfSim;
            sOcfSim = null;
            if (s == null || s.HasBeenDestroyed) return;
            OcfRemoveBuff(s, BuffNames.Zombie);
            OcfRemoveBuff(s, BuffNames.PermaZombie);
            if (s.SimDescription != null) s.SimDescription.IsZombie = false;
        }

        // ---- werewolfvoice -----------------------------------------------------------------------------------------------
        static float sOcfPitch, sOcfSaved;
        static object ForceWerewolfVoice(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sOcfSim != null; OcfWolfUndo(); return OcfDone(had); }
            if (op == "setup")
            {
                OcfWolfUndo();
                Sim s = OcfPickNpc("werewolfvoice");
                sOcfSim = s;
                SimDescription d = s.SimDescription;
                sOcfPitch = d.VoicePitchModifier;
                s.OccultManager.AddOccultType(OccultTypes.Werewolf, false, false, false);
                OccultWerewolf w = s.OccultManager.GetOccultType(OccultTypes.Werewolf) as OccultWerewolf;
                if (w == null) throw new McpException("werewolfvoice_force: EA's AddOccultType(Werewolf) made no OccultWerewolf for " + s.FullName + " (Supernatural not loaded?)");
                // EA's wolf form (TransformationBase): save the pitch, then set 0
                sOcfSaved = sOcfPitch != 0f ? sOcfPitch : 0.25f;
                w.mOriginalVoicePitchModifier = sOcfSaved;
                d.VoicePitchModifier = 0f;
                s.BuffManager.AddElement(BuffNames.Werewolf, Origin.FromWerewolfTransformation);
                if (!s.BuffManager.HasElement(BuffNames.Werewolf)) throw new McpException("werewolfvoice_force: EA refused the Werewolf buff on " + s.FullName);
                return OcfSetupAnswer(s.FullName);
            }
            if (sOcfSim == null) throw new McpException("werewolfvoice_force: run op setup first");
            if (op == "trigger")
            {
                BuffInstance bi = sOcfSim.BuffManager.GetElement(BuffNames.Werewolf);
                if (bi == null) throw new McpException("werewolfvoice_force: the Werewolf buff is gone before the trigger");
                PropertyInfo applied = bi.GetType().GetProperty("EffectsApplied", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (applied != null && !(bool)applied.GetValue(bi, null))
                {
                    // the outfit task did not apply EA's effects yet: apply them with EA's own ApplyEffects, so RemoveElement runs RemoveEffects
                    MethodInfo apply = null;
                    for (Type t = bi.GetType(); t != null && apply == null; t = t.BaseType)
                        apply = t.GetMethod("ApplyEffects", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Sim), typeof(BuffInstance) }, null);
                    if (apply == null) throw new McpException("werewolfvoice_force: BuffTransformationInstance.ApplyEffects not found");
                    apply.Invoke(bi, new object[] { sOcfSim, bi });
                }
                OcfBegin();
                sOcfSim.BuffManager.RemoveElement(BuffNames.Werewolf);
                float p = sOcfSim.SimDescription.VoicePitchModifier;
                OcfEnd(sOcfSim.FullName + " Werewolf buff removed without the transformation to human: pitch " + p + " (saved " + sOcfSaved + ")", p == 0f, p == sOcfSaved);
                return OcfDone(true);
            }
            if (op != "read") throw new McpException("werewolfvoice_force: op setup|trigger|read|undo");
            return OcfRead("werewolfvoice", 22812, true);
        }

        static void OcfWolfUndo()
        {
            Sim s = sOcfSim;
            sOcfSim = null;
            if (s == null || s.HasBeenDestroyed) return;
            OcfRemoveBuff(s, BuffNames.Werewolf);
            if (s.OccultManager != null && s.OccultManager.HasOccultType(OccultTypes.Werewolf)) s.OccultManager.RemoveOccultType(OccultTypes.Werewolf);
            if (s.SimDescription != null) s.SimDescription.VoicePitchModifier = sOcfPitch;
        }

        // ---- zombiegohomehh ------------------------------------------------------------------------------------------------
        static int OcfGoHomes(Sim s)
        {
            int n = 0;
            foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                if (ii != null && (ii.InteractionDefinition == GoHome.Singleton || ii is Sim.GoToVirtualHome)) n++;
            return n;
        }

        static bool sOcfGhMoved;
        static Vector3 sOcfGhFrom;

        static object ForceZombieGoHome(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                bool had = sOcfSim != null;
                if (had && !sOcfSim.HasBeenDestroyed)
                {
                    sOcfSim.InteractionQueue.CancelAllInteractions();
                    if (sOcfGhMoved) sOcfSim.SetPosition(sOcfGhFrom);  // back where setup found it
                }
                sOcfSim = null; sOcfGhMoved = false;
                return OcfDone(had);
            }
            if (op == "setup")
            {
                Sim s = PlumbBob.SelectedActor;
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || s.Household != Household.ActiveHousehold)
                    throw new McpException("zombiegohomehh_force: no selected Sim of the active household");
                s.InteractionQueue.CancelAllInteractions();
                // EA's GoHome.Test refuses a Sim already on its home lot (LotHome == LotCurrent), so on the home lot EA queues
                // nothing and the off arm cannot show the bug (p1221b NOBUG). The zombie buff ends wherever the Sim walks, so
                // setup stands the Sim on a community lot's centre first; undo puts it back.
                if (sOcfSim != s) sOcfGhMoved = false;  // the on arm's setup keeps the off arm's move, so undo still puts the Sim back
                if (s.LotHome != null && s.LotCurrent == s.LotHome)
                {
                    Lot away = null;
                    foreach (Lot l in LotManager.AllLots)
                        if (l != null && !l.IsWorldLot && l.IsCommunityLot && l != s.LotHome) { away = l; break; }
                    if (away == null) throw new McpException("zombiegohomehh_force: no community lot to stand " + s.FullName + " on (EA's GoHome refuses a Sim at home)");
                    sOcfGhFrom = s.Position;
                    Vector3 c = away.GetCenterPosition();
                    c.y = World.GetTerrainHeight(c.x, c.z);
                    s.SetPosition(c);
                    sOcfGhMoved = true;
                    if (s.LotCurrent == s.LotHome) throw new McpException("zombiegohomehh_force: " + s.FullName + " is still on the home lot after the move");
                }
                sOcfSim = s;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["lot"] = s.LotCurrent != null ? s.LotCurrent.Name : null; r["moved"] = sOcfGhMoved;
                return r;
            }
            if (sOcfSim == null) throw new McpException("zombiegohomehh_force: run op setup first");
            if (op == "trigger")
            {
                int before = OcfGoHomes(sOcfSim);
                if (before > 0) throw new McpException("zombiegohomehh_force: " + sOcfSim.FullName + " already has a go-home queued, EA's push would be refused as a duplicate");
                OcfBegin();
                BuffTransformationCallback.OnRemovalOfZombification(sOcfSim, null);
                int after = OcfGoHomes(sOcfSim);
                OcfEnd(sOcfSim.FullName + " (selected, household) zombie buff end callback: go-home interactions queued " + (after - before), after > before, after == before);
                if (after > before) sOcfSim.InteractionQueue.CancelAllInteractions();
                return OcfDone(true);
            }
            if (op != "read") throw new McpException("zombiegohomehh_force: op setup|trigger|read|undo");
            return OcfRead("zombiegohomehh", 22816, false);
        }

        // ---- brainfreezechance --------------------------------------------------------------------------------------------
        static object ForceBrainFreeze(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sOcfSim != null; OcfZombieUndo(); return OcfDone(had); }
            if (op == "setup")
            {
                OcfZombieUndo();
                float z = BuffZombieFreeze.kPercentChanceZombified;
                if (!(z > 0f && z <= 1f)) throw new McpException("brainfreezechance_force: kPercentChanceZombified is " + z + ", not a 0-1 value: EA's percent reading is right, no case to force");
                Sim s = OcfPickNpc("brainfreezechance");
                sOcfSim = s;
                return OcfSetupAnswer(s.FullName);
            }
            if (sOcfSim == null) throw new McpException("brainfreezechance_force: run op setup first");
            if (op == "trigger")
            {
                BuffZombieFreeze freeze = null;
                foreach (BuffInstance bi in BuffManager.BuffDictionary.Values)
                    if (bi != null && bi.mBuff is BuffZombieFreeze) { freeze = (BuffZombieFreeze)bi.mBuff; break; }
                if (freeze == null) throw new McpException("brainfreezechance_force: BuffZombieFreeze not in BuffManager.BuffDictionary");
                BuffManager bm = sOcfSim.BuffManager;
                int calls = 0, hits = 0;
                OcfBegin();
                while (calls < 20 && hits < 4)
                {
                    calls++;
                    freeze.OnTimeout(bm, null, Buff.OnTimeoutReasons.kBuffTimedOut);
                    if (bm.HasElement(BuffNames.Zombie)) { hits++; bm.RemoveElement(BuffNames.Zombie); }
                }
                OcfEnd(sOcfSim.FullName + " Brain Freeze timeouts (EA's OnTimeout, kPercentChanceZombified " + BuffZombieFreeze.kPercentChanceZombified + "): zombified " + hits + " of " + calls, calls == 20 && hits <= 1, hits >= 4);
                return OcfDone(true);
            }
            if (op != "read") throw new McpException("brainfreezechance_force: op setup|trigger|read|undo");
            return OcfRead("brainfreezechance", 22820, false);
        }

        // ---- mermaidtimer ---------------------------------------------------------------------------------------------------
        static OccultMermaid sOcfMerm;
        static string sOcfMermName;
        static AlarmHandle sOcfAlarm = AlarmHandle.kInvalidHandle;
        static FieldInfo OcfMermField(string n)
        {
            FieldInfo f = typeof(OccultMermaid).GetField(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new McpException("mermaidtimer_force: OccultMermaid." + n + " not found");
            return f;
        }

        static object ForceMermaidTimer(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sOcfMerm != null; OcfMermUndo(); return OcfDone(had); }
            FieldInfo alarm = OcfMermField("mDivingDeficiencyAlarm");
            if (op == "setup")
            {
                OcfMermUndo();
                if (AlarmManager.Global == null) throw new McpException("mermaidtimer_force: no global AlarmManager");
                Sim s = OcfPickNpc("mermaidtimer");
                OccultMermaid m = new OccultMermaid();
                OcfMermField("mSimDescription").SetValue(m, s.SimDescription);
                sOcfMerm = m;
                sOcfMermName = s.FullName;
                m.SetupSimHandlers();  // EA's first start of the 24-hour alarm (none pending: the fix does not act)
                sOcfAlarm = (AlarmHandle)alarm.GetValue(m);
                if (sOcfAlarm == AlarmHandle.kInvalidHandle || AlarmManager.Global.GetTimeLeft(sOcfAlarm, TimeUnit.Minutes) <= 0f)
                    throw new McpException("mermaidtimer_force: EA's SetupSimHandlers started no pending Diving Deficiency alarm");
                return OcfSetupAnswer(s.FullName);
            }
            if (sOcfMerm == null) throw new McpException("mermaidtimer_force: run op setup first");
            if (op == "trigger")
            {
                float left0 = AlarmManager.Global.GetTimeLeft(sOcfAlarm, TimeUnit.Minutes);
                OcfBegin();
                sOcfMerm.SetupSimHandlers();
                AlarmHandle h = (AlarmHandle)alarm.GetValue(sOcfMerm);
                bool same = h == sOcfAlarm;
                float left = h != AlarmHandle.kInvalidHandle ? AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) : 0f;
                OcfEnd("mermaid object of " + sOcfMermName + ", SetupSimHandlers again with the alarm pending (" + left0 + " min left): alarm " + (same ? "kept" : "restarted") + ", " + left + " min left", !same, same);
                return OcfDone(true);
            }
            if (op != "read") throw new McpException("mermaidtimer_force: op setup|trigger|read|undo");
            return OcfRead("mermaidtimer", 22824, true);
        }

        static void OcfMermUndo()
        {
            OccultMermaid m = sOcfMerm;
            sOcfMerm = null;
            if (m == null || AlarmManager.Global == null) return;
            AlarmHandle h = (AlarmHandle)typeof(OccultMermaid).GetField("mDivingDeficiencyAlarm", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(m);
            if (h != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(h);
        }
    }
}

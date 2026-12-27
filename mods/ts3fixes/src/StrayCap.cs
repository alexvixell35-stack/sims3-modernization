using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // straycap (docs/2051, default on): the caps EA's pet pool config holds for strays and wild animals are authoritative.
    // cap(type) = PetPoolManager.GetPetPoolConfig(type).Range[1] (NRaas Register writes its "Maximum ..." setting there, so
    // Register is respected with no reference to it); StrayPets.kMaxStraysInWorld <= 0 and
    // UnicornPool.kChanceOfSpawningUnicorn <= 0 also mean 0. With stock caps EA's pools never hold more than the cap, so
    // every gate and trim returns at its first test. No alarm of our own: the work runs inside EA's own calls, plus one
    // pass a sim-minute after each world load. Rules: StrayCapCore.cs, tools/selftest/straycap. Nothing saved.
    // Counters 23520-23541 (PatchCounters, block 23520-23559): 23520 would (a gate let EA spawn past the cap, switch off: the
    // same read-only test as the on path; the trims stay on-only), 23521 fixed (spawns blocked + sent home + orphans),
    // 23522 errors, 23523 skipped (a player Sim busy with the animal), 23524-23529 blocked, 23530-23535 sent home,
    // 23536-23541 orphans, per type in kScType order. StrayCapCheck("result") logs them.
    //   - Spawn gates (ScGateHook): StrayPets.GetStrayForLot (the hourly stray visit's pick), WildHorses.SpawnWildHorse (the
    //     herd tick; NRaas Traveler's herd alarm calls EA's HerdBehaviorCallback, so it is covered), UnicornPool.SpawnNPCUnicorn
    //     (EA's and Traveler's daily alarm; the DEBUG Spawn Unicorn cheat passes forceHouseholdLot and keeps EA's call),
    //     NPCAnimal.GetNPCAnimalDescription (a deer or raccoon for a role). Never one more than the cap.
    //   - Trims, only over the cap, by EA's own exits: strays in StrayPetHelper (strayleave's hook), wild horses in
    //     HerdBehaviorCallback (wildlotskip's hook), the unicorn in SpawnNPCUnicorn, deer and raccoons in
    //     NPCAnimal.SimulateRole (wildlotskip's hook) by RemoveSimFromRole. The descriptions stay in the pool.
    //   - The load pass: the same trims, then the orphan sweep (an animal Sim in the pet household and in no pool goes home).
    // Household rule: strays and wild animals are pet-household NPCs. IsPlayerSim animals (the household's own pets, selected,
    // unknown scope) and animals in an interaction with a player Sim are never touched.
    public static partial class Fixes
    {
        static readonly PetPoolType[] kScType = { PetPoolType.StrayCat, PetPoolType.StrayDog, PetPoolType.WildHorse, PetPoolType.Unicorn, PetPoolType.NPCDeer, PetPoolType.NPCRaccoon };
        static readonly string[] kScName = { "straycat", "straydog", "wildhorse", "unicorn", "deer", "raccoon" };
        static readonly FieldInfo sScMaxStrays = typeof(StrayPets).GetField("kMaxStraysInWorld", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        const int kScWould = 23520, kScFixed = 23521, kScErr = 23522, kScSkip = 23523, kScBlocked = 23524, kScTrimmed = 23530, kScOrphans = 23536;
        static int sScLoadDone, sScLogFrom = -1, sScLogTo = -1;

        static void ScCount(int slot) { PatchCounters()[slot]++; }
        // the fix acted: the per-type slot and the fixed total
        static void ScFixed(int slot) { int[] c = PatchCounters(); c[slot]++; c[kScFixed]++; }

        static void ApplyStrayCap()
        {
            // the trims ride strayleave's StrayPetHelper and wildlotskip's HerdBehaviorCallback / SimulateRole swaps (no second swap)
            sScLogFrom = AppliedLog().Count;
            Patch(typeof(StrayPets), "GetStrayForLot", new Type[] { typeof(Lot), typeof(float).MakeByRefType() }, typeof(ScGateHook), "StrayHook", "StrayOrig");
            Patch(typeof(WildHorses), "SpawnWildHorse", new Type[] { typeof(SimDescription) }, typeof(ScGateHook), "HorseHook", "HorseOrig");
            Patch(typeof(UnicornPool), "SpawnNPCUnicorn", new Type[] { typeof(bool) }, typeof(ScGateHook), "UnicornHook", "UnicornOrig");
            Patch(typeof(NPCAnimal), "GetNPCAnimalDescription", new Type[] { typeof(PetPoolType) }, typeof(ScGateHook), "AnimalHook", "AnimalOrig");
            sScLogTo = AppliedLog().Count;
            if (sScMaxStrays == null) AppliedLog().Add("straycap: not found: StrayPets.kMaxStraysInWorld (its 0 is not read as off)");
        }

        // ---- caps and pools ----------------------------------------------------------------------------------------
        static int ScCap(PetPoolType t)
        {
            PetPoolConfig c = PetPoolManager.GetPetPoolConfig(t);
            int[] r = c != null ? c.Range : null;
            bool off = false;
            if (t == PetPoolType.StrayCat || t == PetPoolType.StrayDog) off = sScMaxStrays != null && (int)sScMaxStrays.GetValue(null) <= 0;
            else if (t == PetPoolType.Unicorn) off = UnicornPool.kChanceOfSpawningUnicorn <= 0f;
            return StrayCapCore.Cap(r != null && r.Length > 1, r != null && r.Length > 1 ? r[1] : 0, off);
        }

        static List<ulong> ScIds(PetPoolType t)
        {
            PetPool p;
            return PetPoolManager.TryGetPetPool(t, out p) && p != null ? p.SimDescriptionIds : null;
        }

        static SimDescription ScMember(ulong id)
        {
            Household ph = Household.PetHousehold;
            return ph != null ? ph.CurrentMembers.GetSimDescriptionFromId(id) : null;
        }

        // pool members other than skip that are instantiated (leaving ones too) or hold a role
        static int ScActive(List<ulong> ids, SimDescription skip)
        {
            int n = 0;
            foreach (ulong id in ids)
            {
                SimDescription m = ScMember(id);
                if (m != null && m != skip && (m.CreatedSim != null || m.AssignedRole != null)) n++;
            }
            return n;
        }

        static int ScSpecies(SimDescription d)
        {
            if (d.IsUnicorn) return 3;
            if (d.IsCat) return 0;
            if (d.IsADogSpecies) return 1;
            if (d.IsHorse) return 2;
            if (d.IsDeer) return 4;
            if (d.IsRaccoon) return 5;
            return -1;
        }

        // ---- spawn gates --------------------------------------------------------------------------------------------
        // one more member of t (d = the one EA picked, null when unknown); false = refused, counted. Switch off (on = false):
        // the same read-only test, an over-cap spawn counted as would, and EA's spawn kept
        static bool ScMaySpawn(PetPoolType t, SimDescription d, bool on)
        {
            int i = Array.IndexOf(kScType, t);
            if (i < 0) return true;
            try
            {
                int cap = ScCap(t);
                List<ulong> ids = ScIds(t);
                int n = ids != null ? ids.Count : 0;
                if (StrayCapCore.Within(cap, n) || StrayCapCore.MaySpawn(cap, n, ScActive(ids, d))) return true;
                if (!on) { ScCount(kScWould); return true; }
                ScFixed(kScBlocked + i);
                return false;
            }
            catch (Exception) { ScCount(kScErr); return true; }
        }

        static bool ScStrayMay(SimDescription d, bool on)
        {
            List<ulong> cats;
            try { cats = ScIds(PetPoolType.StrayCat); } catch (Exception) { ScCount(kScErr); return true; }
            return ScMaySpawn(cats != null && cats.Contains(d.SimDescriptionId) ? PetPoolType.StrayCat : PetPoolType.StrayDog, d, on);
        }

        static bool ScHorseMay(SimDescription horse, bool on)
        {
            try
            {
                PetPool p;
                if (!PetPoolManager.TryGetPetPool(PetPoolType.WildHorse, out p) || p == null) return true;
                int cap = ScCap(PetPoolType.WildHorse);
                List<ulong> ids = p.SimDescriptionIds;
                int n = ids != null ? ids.Count : 0;
                if (StrayCapCore.Within(cap, n)) return true;
                WildHorsePool wp = p as WildHorsePool;
                SimDescription lead = wp != null ? wp.GetLeadHorse() : null;
                if (StrayCapCore.HerdMay(cap, n, ScActive(ids, horse), lead != null && lead.CreatedSim == null, lead == horse)) return true;
                if (!on) { ScCount(kScWould); return true; }
                ScFixed(kScBlocked + 2);
                return false;
            }
            catch (Exception) { ScCount(kScErr); return true; }
        }

        // The v0.3.6 signatures, called only by the kept *_v036 hook bodies (ScGateHook), which ask only with straycap on.
        static bool ScMaySpawn(PetPoolType t, SimDescription d) { return ScMaySpawn(t, d, true); }
        static bool ScStrayMay(SimDescription d) { return ScStrayMay(d, true); }
        static bool ScHorseMay(SimDescription horse) { return ScHorseMay(horse, true); }

        // ---- trims --------------------------------------------------------------------------------------------------
        static bool ScExitIa(InteractionInstance ia)
        {
            return ia is GoHome || ia is Sim.GoToVirtualHome || ia is Sim.GoToVirtualHome.GoToVirtualHomeInternal || ia is OccultUnicorn.UnicornDespawn;
        }

        static bool ScLeaving(Sim s)
        {
            if (ScExitIa(s.CurrentInteraction)) return true;
            if (s.InteractionQueue != null)
                foreach (InteractionInstance ia in s.InteractionQueue.InteractionList)
                    if (ScExitIa(ia)) return true;
            return false;
        }

        // a player Sim (household, selected or unknown scope) is in an interaction with this animal, or holds it
        static bool ScPlayerBusy(Sim a)
        {
            if (a.Parent != null || UfHeld(a)) return true;
            InteractionInstance ia = a.CurrentInteraction;
            if (ia != null)
            {
                Sim t = ia.Target as Sim;
                if (t != null && t != a && IsPlayerSim(t)) return true;
                InteractionInstance link = ia.LinkedInteractionInstance;
                if (link != null && link.InstanceActor != null && link.InstanceActor != a && IsPlayerSim(link.InstanceActor)) return true;
            }
            Household h = Household.ActiveHousehold;
            if (h == null) return true;  // no household known: leave it
            foreach (Sim m in h.AllActors)
            {
                if (m == null || m.InteractionQueue == null) continue;
                foreach (InteractionInstance i in m.InteractionQueue.InteractionList)
                    if (i != null && i.Target == a) return true;
            }
            return false;
        }

        // EA's exits: UnicornPool.DespawnNPCUnicorn's UnicornDespawn for the unicorn, Sim.MakeSimGoHome for strays and horses
        static bool ScExit(PetPoolType t, Sim c)
        {
            if (t != PetPoolType.Unicorn) return Sim.MakeSimGoHome(c, false);
            InteractionInstance ia = OccultUnicorn.UnicornDespawn.Singleton.CreateInstance(c, c, new InteractionPriority(InteractionPriorityLevel.High), false, false);
            return ia != null && c.InteractionQueue.AddNext(ia);
        }

        // instantiated pool members over the cap go home, the newest first (strays, wild horses, the unicorn)
        static void ScTrim(PetPoolType t)
        {
            try
            {
                int cap = ScCap(t);
                List<ulong> ids = ScIds(t);
                int n = ids != null ? ids.Count : 0;
                if (StrayCapCore.Within(cap, n)) return;
                List<Sim> live = new List<Sim>();
                int leaving = 0;
                foreach (ulong id in ids)
                {
                    SimDescription m = ScMember(id);
                    Sim c = m != null ? m.CreatedSim : null;
                    if (c == null || c.HasBeenDestroyed) continue;
                    if (ScLeaving(c)) leaving++; else live.Add(c);
                }
                SimDescription lead = null;  // the lead horse moves the herd: it stays, or keeps a slot, while the cap allows any horse
                PetPool p;
                if (t == PetPoolType.WildHorse && cap > 0 && PetPoolManager.TryGetPetPool(t, out p) && p is WildHorsePool) lead = ((WildHorsePool)p).GetLeadHorse();
                int need = StrayCapCore.Excess(cap, n, live.Count + leaving, leaving, lead != null && lead.CreatedSim == null ? 1 : 0);
                if (need == 0) return;
                int i = Array.IndexOf(kScType, t);
                for (int k = live.Count - 1; k >= 0 && need > 0; k--)
                {
                    Sim c = live[k];
                    if (lead != null && c.SimDescription == lead) continue;
                    if (IsPlayerSim(c) || ScPlayerBusy(c)) { ScCount(kScSkip); continue; }
                    if (ScExit(t, c)) { ScFixed(kScTrimmed + i); need--; }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { ScCount(kScErr); }
        }

        // StrayPets.StrayPetHelper (strayleave's hook, EA's hourly alarm), before EA's body
        static void ScStrayTick()
        {
            if (!ShortcutOn("straycap")) return;
            ScTrim(PetPoolType.StrayCat);
            ScTrim(PetPoolType.StrayDog);
        }

        // WildHorsePool.HerdBehaviorCallback (wildlotskip's hook; Traveler's herd alarm calls it too), before EA's body
        static void ScHerdTick()
        {
            if (!ShortcutOn("straycap") || GameUtils.IsOnVacation()) return;
            ScTrim(PetPoolType.WildHorse);
        }

        // A deer or raccoon at role time (NPCAnimal.SimulateRole, wildlotskip's hook; and the load pass). One over the cap
        // ends its role as EA's RoleManager does: RemoveSimFromRole -> NPCAnimal.EndRole sends it home, then fades the Sim
        // object out. Its description stays in the pool.
        static void ScRoleTick(NPCAnimal role)
        {
            if (role == null || !ShortcutOn("straycap")) return;
            try
            {
                PetPoolType t = role.Type == Role.RoleType.Deer ? PetPoolType.NPCDeer : role.Type == Role.RoleType.Raccoon ? PetPoolType.NPCRaccoon : PetPoolType.None;
                if (t == PetPoolType.None || !role.IsActive) return;
                Sim s = role.SimInRole;
                SimDescription d = s != null ? s.SimDescription : null;
                if (d == null) return;
                int cap = ScCap(t);
                List<ulong> ids = ScIds(t);
                int n = ids != null ? ids.Count : 0;
                bool inPool = ids != null && ids.Contains(d.SimDescriptionId);
                if (inPool && StrayCapCore.Within(cap, n)) return;
                int rank = 0, held = 0;
                if (ids != null)
                    foreach (ulong id in ids)
                    {
                        SimDescription m = ScMember(id);
                        if (m == null || m.AssignedRole == null) continue;
                        if (m == d) rank = held;
                        held++;
                    }
                if (StrayCapCore.RoleKeep(cap, n, inPool, rank, held)) return;
                if (IsPlayerSim(s) || ScPlayerBusy(s)) { ScCount(kScSkip); return; }
                role.RemoveSimFromRole();
                ScFixed(kScTrimmed + (t == PetPoolType.NPCDeer ? 4 : 5));
            }
            catch (ResetException) { throw; }
            catch (Exception) { ScCount(kScErr); }
        }

        // ---- the load pass ------------------------------------------------------------------------------------------
        // every world load (from UfTpCleanupWorldLoad, sim thread): one pass a sim-minute later (after NRaas Register's
        // AlterPetPool, which runs in its OnWorldLoadFinished), then nothing until the next load
        static void StrayCapWorldLoad()
        {
            sScLoadDone = 0;
            if (AlarmManager.Global == null) return;
            AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, delegate { try { ScLoadPass(); } catch (ResetException) { throw; } catch (Exception) { ScCount(kScErr); } },
                "Ts3Fixes.StrayCap", AlarmType.NeverPersisted, null);
        }

        static void ScLoadPass()
        {
            if (!ShortcutOn("straycap") || WorldGone() || !GameStates.IsLiveState) return;
            ScTrim(PetPoolType.StrayCat);
            ScTrim(PetPoolType.StrayDog);
            ScTrim(PetPoolType.WildHorse);
            ScTrim(PetPoolType.Unicorn);
            Dictionary<ulong, bool> pooled = new Dictionary<ulong, bool>();
            foreach (PetPoolType t in Enum.GetValues(typeof(PetPoolType)))
            {
                List<ulong> ids = t != PetPoolType.None ? ScIds(t) : null;
                if (ids != null) foreach (ulong id in ids) pooled[id] = true;
            }
            Household ph = Household.PetHousehold;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                SimDescription d = s != null && !s.HasBeenDestroyed ? s.SimDescription : null;
                if (d == null || d.IsHuman) continue;
                NPCAnimal role = d.AssignedRole as NPCAnimal;
                if (role != null && role.IsActive) { ScRoleTick(role); continue; }
                // orphans: Register's re-add of a stray it could not delete, Sims saved in the world after leaving a pool
                if (ph == null || d.Household != ph || pooled.ContainsKey(d.SimDescriptionId)) continue;
                if (!StrayCapCore.Orphan(true, true, false, IsPlayerSim(s), role != null, ScPlayerBusy(s), ScLeaving(s))) continue;
                if (!Sim.MakeSimGoHome(s, false)) continue;
                int i = ScSpecies(d);
                if (i >= 0) ScFixed(kScOrphans + i);
            }
            sScLoadDone = 1;
        }

        // ---- hooks --------------------------------------------------------------------------------------------------
        public class ScGateHook
        {
            public static SimDescription StrayHook(Lot lot, out float visitLength)
            {
                SimDescription d = SepPick(lot, out visitLength);  // strayemptypick (StrayEmptyPick.cs, docs/5600): EA's empty pick is no visit
                if (d == null) return d;
                return ScStrayMay(d, ShortcutOn("straycap")) ? d : null;  // null: no visit this hour, as when EA finds no free stray
            }

            // StrayHook as released in v0.3.7, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static SimDescription StrayHook_v037(Lot lot, out float visitLength)
            {
                SimDescription d = SepPick(lot, out visitLength);  // strayemptypick (StrayEmptyPick.cs, docs/5600): EA's empty pick is no visit
                if (d == null || !ShortcutOn("straycap")) return d;
                return ScStrayMay(d) ? d : null;  // null: no visit this hour, as when EA finds no free stray
            }

            // StrayHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public static SimDescription StrayHook_v036(Lot lot, out float visitLength)
            {
                SimDescription d = StrayOrig(lot, out visitLength);
                if (d == null || !ShortcutOn("straycap")) return d;
                return ScStrayMay(d) ? d : null;  // null: no visit this hour, as when EA finds no free stray
            }

            public static SimDescription StrayOrig(Lot lot, out float visitLength) { visitLength = 0f; return null; } // receives StrayPets.GetStrayForLot's original body

            public static void HorseHook(SimDescription wildHorse)
            {
                if (wildHorse != null && !ScHorseMay(wildHorse, ShortcutOn("straycap"))) return;
                HorseOrig(wildHorse);
            }

            // HorseHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public static void HorseHook_v036(SimDescription wildHorse)
            {
                if (wildHorse != null && ShortcutOn("straycap") && !ScHorseMay(wildHorse)) return;
                HorseOrig(wildHorse);
            }

            public static void HorseOrig(SimDescription wildHorse) { } // receives WildHorses.SpawnWildHorse's original body

            public static void UnicornHook(bool forceHouseholdLot)
            {
                if (!forceHouseholdLot)
                {
                    bool on = ShortcutOn("straycap");
                    if (on) ScTrim(PetPoolType.Unicorn);
                    if (!ScMaySpawn(PetPoolType.Unicorn, null, on)) return;
                }
                UnicornOrig(forceHouseholdLot);
            }

            // UnicornHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public static void UnicornHook_v036(bool forceHouseholdLot)
            {
                if (!forceHouseholdLot && ShortcutOn("straycap"))
                {
                    ScTrim(PetPoolType.Unicorn);
                    if (!ScMaySpawn(PetPoolType.Unicorn, null)) return;
                }
                UnicornOrig(forceHouseholdLot);
            }

            public static void UnicornOrig(bool forceHouseholdLot) { } // receives UnicornPool.SpawnNPCUnicorn's original body

            public static SimDescription AnimalHook(PetPoolType petPoolType)
            {
                SimDescription d = AnimalOrig(petPoolType);
                if (d == null) return d;
                return ScMaySpawn(petPoolType, d, ShortcutOn("straycap")) ? d : null;  // null: no role filled now, as when EA finds no free animal
            }

            // AnimalHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public static SimDescription AnimalHook_v036(PetPoolType petPoolType)
            {
                SimDescription d = AnimalOrig(petPoolType);
                if (d == null || !ShortcutOn("straycap")) return d;
                return ScMaySpawn(petPoolType, d) ? d : null;  // null: no role filled now, as when EA finds no free animal
            }

            public static SimDescription AnimalOrig(PetPoolType petPoolType) { return null; } // receives NPCAnimal.GetNPCAnimalDescription's original body
        }

        // ---- check --------------------------------------------------------------------------------------------------
        // the swaps Patch refused, with its reason ("Target.Method: reason"; "; " between them)
        static string ScMissed()
        {
            if (sScLogFrom < 0 || sScLogTo < sScLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sScLogFrom; i < sScLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 1 when hook is among the swaps on target.method (the trims ride these)
        static int ScRide(Type target, string method, Type hook)
        {
            try
            {
                MethodInfo mi = target.GetMethod(method, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                List<Type> on;
                return mi != null && sHooksOn.TryGetValue(mi.MethodHandle.Value, out on) && on.Contains(hook) ? 1 : 0;
            }
            catch (Exception) { return 0; }
        }

        // NRaas Register's live "Maximum ..." values, read from its saved settings field (never written; the property
        // would create a settings object); "none" without Register, "unset" before it made its settings
        static string ScRegister()
        {
            try
            {
                Type reg = RcFindType("NRaas.Register");
                if (reg == null) return "none";
                FieldInfo f = reg.GetField("sSettings", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                object st = f != null ? f.GetValue(null) : null;
                if (st == null) return f != null ? "unset" : "unreadable";
                MethodInfo m = st.GetType().GetMethod("GetMaximumPoolSize", new Type[] { typeof(PetPoolType) });
                if (m == null) return "unreadable";
                string s = "";
                for (int i = 0; i < kScType.Length; i++) s += (i > 0 ? "," : "") + kScName[i] + ":" + m.Invoke(st, new object[] { kScType[i] });
                return s;
            }
            catch (Exception) { return "unreadable"; }
        }

        // 'status': hooks = own swaps / 4 (the 4 Patch calls of ApplyStrayCap), missed = the refused ones with Patch's reason,
        // rides = the 3 EA ticks the trims ride (strayleave's StrayPetHelper, wildlotskip's HerdBehaviorCallback and
        // SimulateRole swaps), load-pass done = 1 once this world load's pass ran; per type: cap, pool members,
        // instantiated, spawns blocked, sent home over the cap (deer, raccoons: roles ended), orphans sent home at load;
        // NRaas Register's live maximums (read only), animals left because a player Sim was busy with them, errors, switch.
        // 'result': "straycap result (switch on|off): would 23520=n, fixed 23521=n, errors 23522=n, skipped 23523=n", also
        // written to ts3native.log.
        public static string StrayCapCheck(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "straycap result (switch " + (ShortcutOn("straycap") ? "on" : "off") + "): would " + kScWould + "=" + c[kScWould]
                    + ", fixed " + kScFixed + "=" + c[kScFixed] + ", errors " + kScErr + "=" + c[kScErr] + ", skipped " + kScSkip + "=" + c[kScSkip];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "straycap <status|result>";
            string types = "";
            for (int i = 0; i < kScType.Length; i++)
            {
                int cap = -1, n = 0, inst = 0;
                try
                {
                    cap = ScCap(kScType[i]);
                    List<ulong> ids = ScIds(kScType[i]);
                    if (ids != null)
                        foreach (ulong id in ids) { n++; SimDescription m = ScMember(id); if (m != null && m.CreatedSim != null) inst++; }
                }
                catch (Exception) { c[kScErr]++; }
                types += " " + kScName[i] + "=cap:" + cap + ",pool:" + n + ",inst:" + inst + ",blocked:" + c[kScBlocked + i] + ",trimmed:" + c[kScTrimmed + i] + ",orphans:" + c[kScOrphans + i];
            }
            int rides = ScRide(typeof(StrayPets), "StrayPetHelper", typeof(StrayLeaveHook)) + ScRide(typeof(WildHorsePool), "HerdBehaviorCallback", typeof(WlsHerdHook))
                + ScRide(typeof(NPCAnimal), "SimulateRole", typeof(WlsAnimalHook));
            return "straycap: status hooks=" + EpSwapCount(typeof(ScGateHook)) + "/4 missed=" + ScMissed() + " rides=" + rides + "/3 load-pass done=" + sScLoadDone
                + types + " register=" + ScRegister() + " skipped=" + c[kScSkip] + " errors=" + c[kScErr] + " switch=" + (ShortcutOn("straycap") ? "1" : "0");
        }
    }
}

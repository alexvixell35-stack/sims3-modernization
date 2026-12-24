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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Agent
{
    // zapself_force and zapwalkfirst_force (docs/12322; shared parts and op list: ForceMeteorZapHandlers.cs).
    // A test Sim has EA's Moodlet Manager in her inventory and gets the order EA makes for "Zap", with its target set as EA's own code does.
    // EA's random choice is fixed in both arms alike: never a failure, always the zap into the nude (cases ordinary and fail: the other way).
    // zapself: self; ordinary (control): the zap never undresses.
    // zapwalkfirst: far (the target stands some 30 m away: our own number, so that the walk is longer than EA's wait of 15 Sim minutes);
    //   near (control): 3 m, works in both arms; fail (control): the zap goes wrong; cancel (control, only meant for the switch on): the zapper is called off on the way.
    public static partial class Handlers
    {
        static object MzfSelfRun(Args a) { RequireLive(); return MzfOp("zapself", 116951, a, "self|ordinary", MzfZapSetup); }
        static object MzfZapRun(Args a) { RequireLive(); return MzfOp("zapwalkfirst", 116942, a, "far|near|fail|cancel|save", MzfZapSetup); }

        // A new object of EA's in the Sim's inventory
        static T MzfGive<T>(Sim s, string name, ProductVersion version) where T : GameObject
        {
            IGameObject made = GlobalFunctions.CreateObject(name, version, Vector3.OutOfWorld, 0, Vector3.UnitZ, null, null);
            T g = made as T;
            if (g == null) { if (made != null) made.Destroy(); throw new McpException("setup: the game made no " + name); }
            sMzfUndo.Add(delegate { if (!g.HasBeenDestroyed) g.Destroy(); });
            if (!s.Inventory.TryToAddTemporary(g) || !s.Inventory.Contains(g)) throw new McpException("setup: " + name + " didn't get into the test Sim's inventory");
            return g;
        }

        // A place outside, `metres` from s, that she can walk to
        static Vector3 MzfFar(Sim s, float metres)
        {
            for (int i = 0; i < 16; i++)
            {
                double w = i * Math.PI / 8;
                Vector3 at = s.Position + new Vector3((float)(metres * Math.Cos(w)), 0f, (float)(metres * Math.Sin(w)));
                at.y = World.GetTerrainHeight(at.x, at.z);
                if (!World.IsPositionOutside(at)) continue;
                if (s.CreateRoute().PlanToPointRadius(at, 2f).Succeeded()) return at;
            }
            throw new McpException("setup: no place " + metres + " m away that the test Sim can walk to");
        }

        static ulong sMzfZapperId, sMzfTargetId;  // case save: the two Sims' ids, which a save keeps

        static void MzfZapSetup()
        {
            bool self = sMzfSwitch == "zapself";
            MzfTune(typeof(MoodModifier), "kZapChanceOfFailure", sMzfCase == "fail" ? 1f : 0f);
            MzfTune(typeof(MoodModifier), "kZapNakedChance", sMzfCase == "ordinary" ? 0f : 1f);
            bool save = sMzfCase == "save";  // as far, but both in the played family: the bodies of Sims without a house were not in the loaded save
            Sim target = MzfSim("Target", MzfHome(), save), zapper = target;
            if (!self)
            {
                bool wide = sMzfCase == "far" || sMzfCase == "cancel" || save;
                zapper = MzfSim("Zapper", wide ? MzfFar(target, 30f) : target.Position + new Vector3(3f, 0f, 0f), save);
            }
            MoodModifier item = MzfGive<MoodModifier>(zapper, "MoodletManager", ProductVersion.BaseGame);
            sMzfControl = sMzfCase != "self" && sMzfCase != "far" && !save;
            sMzfFixedInControl = sMzfCase == "near" ? 1 : 0;
            if (save) { sMzfZapperId = zapper.SimDescription.SimDescriptionId; sMzfTargetId = target.SimDescription.SimDescriptionId; }
            sMzfTrigger = delegate { MzfZapGo(zapper, target, item); };
        }

        static void MzfZapGo(Sim zapper, Sim target, MoodModifier item)
        {
            MoodModifier.CureZap order = (MoodModifier.CureZap)MoodModifier.CureZap.ZapSingleton.CreateInstance(item, zapper, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            order.mTargetSim = target;
            OutfitCategories clothes = target.CurrentOutfitCategory;
            Vector3 from = zapper.Position;
            bool naked = false, stopped = false, cancelled = false, passedOut = false;
            float gap = -1f, waited = 0f;  // how far away the zapper was when the target was stopped, and how long the target was held
            DateAndTime stop = DateAndTime.Invalid;
            if (!zapper.InteractionQueue.Add(order)) throw new McpException("the order to zap was refused");
            bool ended = MzfUntil(delegate
            {
                InteractionInstance held = null;
                foreach (InteractionInstance i in target.InteractionQueue.InteractionList) if (i.GetType().Name == "ZapToNakedB") held = i;
                if (held != null && !stopped) { stopped = true; stop = SimClock.CurrentTime(); gap = (zapper.Position - target.Position).Length(); }
                if (held != null) waited = SimClock.ElapsedTime(TimeUnit.Minutes, stop);
                if (target.CurrentOutfitCategory == OutfitCategories.Naked) naked = true;
                foreach (InteractionInstance i in zapper.InteractionQueue.InteractionList) if (i is BuffExhausted.PassOut) passedOut = true;
                if ((zapper.Position - from).Length() > 5f) sMzfWalking = true;
                if (sMzfCase == "cancel" && !cancelled && (zapper.Position - from).Length() > 5f) { cancelled = true; zapper.InteractionQueue.CancelAllInteractions(); }
                return !MzfBusy(zapper, order) && held == null;
            }, 300f);
            // EA's Cleanup puts the Moodlet Manager back with TryToAdd, and that destroys it in the bag of a Sim nobody plays: there it only may not stay in use
            bool shy = MzfHas(target, BuffNames.Embarrassed), back = !zapper.Inventory.GetInUse(item) && (zapper.IsNPC || zapper.Inventory.Contains(item)), dressed = target.CurrentOutfitCategory == clothes;
            sMzfFacts = "target undressed " + MzfYes(naked) + ", embarrassed " + MzfYes(shy) + ", dressed again " + MzfYes(dressed)
                + (stopped ? ", stopped with the zapper " + gap.ToString("0.0") + " m away for " + waited.ToString("0") + " Sim minutes" : ", never stopped") + ", Moodlet Manager free again " + MzfYes(back);
            if (!ended) { sMzfVoid = "the order never ended"; return; }
            bool done = naked && shy && dressed && back;
            if (sMzfCase == "self") { sMzfBad = !naked; sMzfGood = done; }
            else if (sMzfCase == "far")
            {
                sMzfBad = !naked && gap > 10f;
                sMzfGood = done && gap >= 0f && gap < 4f;
            }
            else if (sMzfCase == "near") sMzfGood = done;
            else if (sMzfCase == "ordinary") sMzfGood = !naked && !stopped && back;
            else if (sMzfCase == "fail") { sMzfGood = !naked && !stopped && passedOut; sMzfFacts += ", zapper passed out " + MzfYes(passedOut); }
            else sMzfGood = cancelled && !stopped && !naked && back;
        }

        // The save test: case save, op leave during the walk, save, load, then this op, trigger and read. After the load nothing of the old world may
        // be touched, so the steps of undo are dropped (the tuning values go back) and the two test Sims are looked up again by their ids (a look-up by name missed them although both were in the played family).
        // Right: both are there, no order of the zap is left in their queues after at most 60 Sim minutes (our own number), both are dressed and
        // the Moodlet Manager isn't held in use (EA clears the bags of Sims nobody plays, so it may be gone). Whether the zap is carried on or dropped after a load is the game's choice.
        static void MzfZapAfterLoad()
        {
            sMzfRun++;
            sMzfUndo.Clear();
            List<string> failed = new List<string>();
            MzfClear(failed);
            if (failed.Count > 0) throw new McpException("afterload: " + string.Join(" / ", failed.ToArray()));
            Sim zapper = null, target = null;
            int known = 0;
            string family0 = "";
            if (Household.ActiveHousehold != null) foreach (SimDescription m in Household.ActiveHousehold.AllSimDescriptions) if (m != null) family0 += " [" + m.FirstName + "|" + m.LastName + " " + m.SimDescriptionId + "]";
            foreach (SimDescription d0 in Household.EverySimDescription())
            {
                SimDescription d = d0;
                if (d == null || (d.SimDescriptionId != sMzfZapperId && d.SimDescriptionId != sMzfTargetId)) continue;
                known++;
                if (d.SimDescriptionId == sMzfZapperId) zapper = d.CreatedSim; else target = d.CreatedSim;
                Household family = d.Household;
                sMzfUndo.Add(delegate
                {
                    SpawnedSims().Remove(d.SimDescriptionId);
                    if (d.CreatedSim != null) { d.CreatedSim.InteractionQueue.CancelAllInteractions(); d.CreatedSim.Destroy(); }
                    if (family != null) family.RemoveSimKeepHousehold(d);
                    d.Dispose(true, false, true);
                    if (family != null && family.AllSimDescriptions.Count == 0 && Household.sHouseholdList.Contains(family)) family.Dispose();
                });
            }
            sMzfSwitch = "zapwalkfirst"; sMzfCase = "afterload"; sMzfWould = 116942; sMzfControl = true;
            sMzfTrigger = delegate
            {
                if (zapper == null || target == null) { sMzfVoid = "the test Sims aren't in the loaded save (known " + known + " of 2, with a body " + ((zapper != null ? 1 : 0) + (target != null ? 1 : 0)) + "; ids " + sMzfZapperId + ", " + sMzfTargetId + "; played family:" + family0 + ")"; return; }
                bool before = MzfZapOrder(zapper) || MzfZapOrder(target);
                bool over = MzfUntil(delegate { return !MzfZapOrder(zapper) && !MzfZapOrder(target); }, 60f);
                MoodModifier item = zapper.Inventory.Find<MoodModifier>();
                bool back = item == null || !zapper.Inventory.GetInUse(item), dressed = target.CurrentOutfitCategory != OutfitCategories.Naked && zapper.CurrentOutfitCategory != OutfitCategories.Naked;
                sMzfFacts = "an order of the zap was there after the load " + MzfYes(before) + ", gone in the end " + MzfYes(over) + ", both dressed " + MzfYes(dressed) + ", Moodlet Manager " + (item == null ? "no longer there" : back ? "free" : "in use");
                sMzfGood = over && dressed && back;
            };
        }

        static bool MzfZapOrder(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is MoodModifier.CureZap || i.GetType().Name.StartsWith("ZapToNaked")) return true;
            return false;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for ts3fixes cakecarrier (docs/2091, repro cakecarrier-forced). The switch is flipped by the repro's
    // patches steps, never here.
    // repro_cakecarrier {op: "setup"}: an instantiated baby or toddler that is not in the active household and stands on a
    //   residential or community lot with at least one other NPC human teen or older (the clicking Sim), and a spawn_sims
    //   adult dog or cat not used by an earlier setup. The pet is stood next to the child, its liking toward the child is set
    //   to 100 (EA's LTR.SetLiking) and every human teen-or-above on that lot with liking 100 is set to 99, so EA's pick (highest
    //   liking among TeenOrAbove Sims on the cake's lot) is the pet. A birthday cake ("FoodBirthdayCake", EA's
    //   CreateObjectOutOfWorld) is put 1 m from the child. Answer: child, pet, actor, lot.
    // {op: "trigger"} (a second later): the pet is put at the cake, EA's Cake+HaveBirthdayFor interaction is made for the
    //   NPC actor on the cake with SelectedObjects = [child], and its Run (the ts3fixes hook wraps it) is called. Then the Sim
    //   whose queue got EA's PickBabyOrToddlerForBirthday is read, that queue is cancelled (NPCs only) and the cake destroyed.
    //   Answer line "cakecarrier force (switch off|on): SIMULATED, carrier (pet|human|none); verdict: BROKEN (pet) | FIXED (human)".
    public static partial class Handlers
    {
        static void RegisterReproCakeCarrier() { Dispatcher.Register("repro_cakecarrier", ReproCakeCarrier); }

        delegate bool RccRunFn();
        static readonly List<ulong> sRccUsed = new List<ulong>();
        static Sim sRccChild, sRccPet, sRccActor;
        static Cake sRccCake;

        static object ReproCakeCarrier(Args a)
        {
            RequireLive();
            string op = a.Str("op", "setup");
            Dictionary<string, object> r = Util.Obj();
            Household active = Household.ActiveHousehold;
            if (op == "setup")
            {
                Sim pet = null;
                foreach (Sim s in SpawnedInWorld())
                {
                    if (s.SimDescription == null || s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove || s.IsSelectable) continue;
                    if (sRccUsed.Contains(s.SimDescription.SimDescriptionId)) continue;
                    pet = s;
                    break;
                }
                if (pet == null) throw new McpException("repro_cakecarrier setup: no unused spawn_sims adult dog or cat (spawn_sims species Dog first)");
                Sim child = null, actor = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.ToddlerOrBelow || !s.SimDescription.IsHuman) continue;
                    if (s.IsSelectable || (active != null && s.Household == active)) continue;
                    Lot lot = s.LotCurrent;
                    if (lot == null || lot.IsWorldLot) continue;
                    Sim npc = null;
                    foreach (Sim o in lot.GetSims())
                        if (o != s && o.SimDescription != null && o.SimDescription.IsHuman && o.SimDescription.TeenOrAbove && !o.IsSelectable && (active == null || o.Household != active)) { npc = o; break; }
                    if (npc == null) continue;
                    child = s;
                    actor = npc;
                    break;
                }
                if (child == null) throw new McpException("repro_cakecarrier setup: no NPC baby or toddler on a lot with an NPC human teen or older");
                sRccUsed.Add(pet.SimDescription.SimDescriptionId);
                Vector3 f = child.ForwardVector;
                f.y = 0f;
                pet.InteractionQueue.CancelAllInteractions();
                pet.SetPosition(child.Position - f * 1.5f);
                Relationship.Get(pet, child, true).LTR.SetLiking(100f);
                foreach (Sim o in child.LotCurrent.GetSims())
                {
                    if (o == child || o == pet || o.SimDescription == null || !o.SimDescription.TeenOrAbove) continue;
                    Relationship rel = Relationship.Get(o, child, false);
                    if (rel != null && rel.LTR.Liking >= 100f) rel.LTR.SetLiking(99f);
                }
                Cake cake = GlobalFunctions.CreateObjectOutOfWorld("FoodBirthdayCake", null, null) as Cake;
                if (cake == null) throw new McpException("repro_cakecarrier setup: FoodBirthdayCake made no Cake");
                cake.SetPosition(child.Position + f);
                cake.SetForward(Vector3.UnitZ);
                cake.AddToWorld();
                CreatedObjects().Add(cake.ObjectId.Value);
                if (cake.LotCurrent != child.LotCurrent) { cake.Destroy(); throw new McpException("repro_cakecarrier setup: the cake landed off the child's lot"); }
                sRccChild = child;
                sRccPet = pet;
                sRccActor = actor;
                sRccCake = cake;
                r["child"] = child.FullName;
                r["pet"] = pet.FullName;
                r["actor"] = actor.FullName;
                r["lot"] = child.LotCurrent.Name;
                r["line"] = "cakecarrier force setup: a child, a pet (liking 100) and a grown Sim who gives the order, on " + child.LotCurrent.Name;
                return r;
            }
            if (op != "trigger") throw new McpException("repro_cakecarrier: op must be setup or trigger");
            if (sRccCake == null) throw new McpException("repro_cakecarrier trigger: run op setup first");
            Cake c = sRccCake;
            Sim kid = sRccChild, p = sRccPet, act = sRccActor;
            sRccCake = null;
            try
            {
                p.InteractionQueue.CancelAllInteractions();
                p.SetPosition(c.Position);  // SIMULATED: in the same command as the order, so that it cannot walk off the lot; EA asks only who is on the lot
                bool petOnLot = false;
                foreach (Sim o in c.LotCurrent.GetSims()) if (o == p) { petOnLot = true; break; }
                if (!petOnLot) throw new McpException("repro_cakecarrier trigger: the pet is not on the cake's lot (in the world " + p.InWorld + ", held by an object " + (p.Parent != null) + ")");
                Type t = typeof(Cake).GetNestedType("HaveBirthdayFor", BindingFlags.NonPublic | BindingFlags.Public);
                FieldInfo sf = t != null ? t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
                MethodInfo run = t != null ? t.GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null) : null;
                if (sf == null || run == null) throw new McpException("repro_cakecarrier trigger: Cake+HaveBirthdayFor Singleton or Run not found");
                InteractionDefinition def = (InteractionDefinition)sf.GetValue(null);
                InteractionInstance ii = def.CreateInstance(c, act, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                ii.SelectedObjects = new List<object> { kid };
                ((RccRunFn)Delegate.CreateDelegate(typeof(RccRunFn), ii, run))();  // bind-ok: Invoke on a hooked method throws (docs/312)
                Sim carrier = null;
                foreach (Sim o in c.LotCurrent.GetSims())
                {
                    if (o.InteractionQueue == null) continue;
                    foreach (InteractionInstance q in o.InteractionQueue.InteractionList)
                        if (q is Cake.PickBabyOrToddlerForBirthday) { carrier = o; break; }
                    if (carrier != null) break;
                }
                if (carrier != null && !carrier.IsSelectable && (active == null || carrier.Household != active)) carrier.InteractionQueue.CancelAllInteractions();
                string kind = carrier == null ? "none" : carrier.SimDescription.IsHuman ? "human" : "pet";
                bool? on = ModOn("cakecarrier");
                r["carrier"] = carrier != null ? carrier.FullName : "";
                r["kind"] = kind;
                r["line"] = "cakecarrier force (switch " + (on == true ? "on" : "off") + "): SIMULATED, carrier (" + kind + ")"
                    + "; verdict: " + (kind == "pet" ? "BROKEN" : kind == "human" ? "FIXED" : "NONE");
                return r;
            }
            finally
            {
                try { if (!c.HasBeenDestroyed) c.Destroy(); } catch (Exception) { }
            }
        }
    }
}

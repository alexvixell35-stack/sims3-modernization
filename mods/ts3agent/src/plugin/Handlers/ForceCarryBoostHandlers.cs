using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // carryboost_force (repro carryboost-force, docs/4100): the carry "socialize with the Sim you carry" bonus is left behind
    // when a carry ends without EA's put-down (crib put-down, pet put-down, reset), and StartCarry adds it twice.
    //   {op: "setup"}   picks a carrier (an NPC teen-or-older human, not selectable), a "carried" Sim (a baby or toddler in the
    //                   world if there is one, else another Sim: the bonus is a per-Sim dictionary entry, the age is not read)
    //                   and a pet (a pet in the world, else another Sim). Clears their entries. Remembers the counters.
    //   {op: "trigger"} EA's own calls in EA's order, synchronously: new CarryingChildPosture(carrier, child), AddSocialBoost
    //                   twice (ChildUtils.StartCarry's pair), OnExitPosture (what Sim.Posture's setter runs when the crib
    //                   put-down sets Standing); new CarryingPetPosture(carrier, pet), AddSocialBoost (Sim+PickUpPet),
    //                   OnExitPosture (Sim+PutDownPet sets Standing). Reads the carrier's short-term desire after each step,
    //                   then removes the entries again (EA's RemoveShortTermDesireToSocializeWith), so nothing stays.
    //   {op: "read"}    line "carryboost force (exit on|off, once on|off): carry 200 -> after exit 200, pet after exit 100; ...;
    //                   verdict: BROKEN|FIXED|NOBUG" + the trigger's counter deltas. BROKEN = the boost doubled and stayed after
    //                   both exits (would counters up); FIXED = 100 while carried, 0 after both exits (fixed counters up).
    public static partial class Handlers
    {
        static void RegisterForceCarryBoost() { Dispatcher.Register("carryboost_force", ForceCarryBoost); }

        static Sim sCbfCarrier, sCbfChild, sCbfPet;
        static int[] sCbfBase, sCbfAfter;
        static float sCbfCarry = float.NaN, sCbfExit = float.NaN, sCbfPetCarry = float.NaN, sCbfPetExit = float.NaN;
        const int kCbfChild = 38200, kCbfPet = 38201, kCbfOnce = 38202, kCbfWouldExit = 38203, kCbfWouldOnce = 38204, kCbfErr = 38205;

        static int[] CbfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCbfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool CbfUsable(Sim s) { return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SocialComponent != null; }

        static object ForceCarryBoost(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim carrier = null, kid = null, pet = null, spare = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!CbfUsable(s)) continue;
                    SimDescription sd = s.SimDescription;
                    if (carrier == null && sd.IsHuman && sd.TeenOrAbove && !s.IsSelectable && (s.Household == null || s.Household != Household.ActiveHousehold)) { carrier = s; continue; }
                    if (kid == null && sd.IsHuman && sd.ToddlerOrBelow) { kid = s; continue; }
                    if (pet == null && sd.IsPet) { pet = s; continue; }
                    if (spare == null && sd.IsHuman) spare = s;
                }
                if (carrier == null) throw new McpException("carryboost_force: no NPC teen-or-older human in the world");
                if (kid == null) { kid = spare; spare = null; }
                if (pet == null) pet = spare;
                if (kid == null || pet == null) throw new McpException("carryboost_force: need two more Sims in the world besides the carrier");
                sCbfCarrier = carrier; sCbfChild = kid; sCbfPet = pet;
                carrier.SocialComponent.RemoveShortTermDesireToSocializeWith(kid);
                carrier.SocialComponent.RemoveShortTermDesireToSocializeWith(pet);
                sCbfBase = (int[])CbfCounters().Clone(); sCbfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["carrier"] = carrier.FullName; r["child"] = kid.FullName; r["child_toddler_or_below"] = kid.SimDescription.ToddlerOrBelow;
                r["pet"] = pet.FullName; r["pet_is_pet"] = pet.SimDescription.IsPet;
                return r;
            }
            if (sCbfCarrier == null || sCbfBase == null) throw new McpException("carryboost_force: run op setup first");
            if (op == "trigger")
            {
                Sim p = sCbfCarrier;
                sCbfBase = (int[])CbfCounters().Clone(); // deltas of these synchronous calls only
                try
                {
                    CarryingChildPosture carry = new CarryingChildPosture(p, sCbfChild, null);
                    carry.AddSocialBoost();
                    carry.AddSocialBoost();
                    sCbfCarry = p.SocialComponent.ShortTermDesireToSocializeWith(sCbfChild);
                    carry.OnExitPosture();
                    sCbfExit = p.SocialComponent.ShortTermDesireToSocializeWith(sCbfChild);
                    CarryingPetPosture petCarry = new CarryingPetPosture(p, sCbfPet, null);
                    petCarry.AddSocialBoost();
                    sCbfPetCarry = p.SocialComponent.ShortTermDesireToSocializeWith(sCbfPet);
                    petCarry.OnExitPosture();
                    sCbfPetExit = p.SocialComponent.ShortTermDesireToSocializeWith(sCbfPet);
                }
                finally
                {
                    sCbfAfter = (int[])CbfCounters().Clone();
                    p.SocialComponent.RemoveShortTermDesireToSocializeWith(sCbfChild);
                    p.SocialComponent.RemoveShortTermDesireToSocializeWith(sCbfPet);
                }
                Dictionary<string, object> t = Util.Obj();
                t["carry"] = sCbfCarry; t["after_exit"] = sCbfExit; t["pet_carry"] = sCbfPetCarry; t["pet_after_exit"] = sCbfPetExit;
                return t;
            }
            if (op != "read") throw new McpException("carryboost_force: op setup|trigger|read");
            if (sCbfAfter == null) throw new McpException("carryboost_force: run op trigger before read");
            int[] c = sCbfAfter, b = sCbfBase;
            int wExit = c[kCbfWouldExit] - b[kCbfWouldExit], wOnce = c[kCbfWouldOnce] - b[kCbfWouldOnce];
            int fChild = c[kCbfChild] - b[kCbfChild], fPet = c[kCbfPet] - b[kCbfPet], fOnce = c[kCbfOnce] - b[kCbfOnce], err = c[kCbfErr] - b[kCbfErr];
            bool? onExit = ModOn("carryboostexit"), onOnce = ModOn("carryboostonce");
            bool broken = sCbfCarry > sCbfPetCarry && sCbfExit > 0f && sCbfPetExit > 0f && wExit >= 2 && wOnce >= 1 && fChild + fPet + fOnce == 0;
            bool fixd = sCbfCarry == sCbfPetCarry && sCbfExit == 0f && sCbfPetExit == 0f && fChild >= 1 && fPet >= 1 && fOnce >= 1 && wExit + wOnce == 0;
            string verdict = err > 0 ? "NOBUG" : broken ? "BROKEN" : fixd ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "carryboost force (exit " + (onExit == true ? "on" : "off") + ", once " + (onOnce == true ? "on" : "off") + "): "
                + sCbfCarrier.FullName + " carrying " + sCbfChild.FullName + " " + sCbfCarry + " -> after exit " + sCbfExit + "; pet " + sCbfPet.FullName
                + " " + sCbfPetCarry + " -> after exit " + sCbfPetExit + "; would exit " + wExit + ", would once " + wOnce + ", fixed child " + fChild
                + ", fixed pet " + fPet + ", fixed once " + fOnce + ", errors " + err + "; verdict: " + verdict;
            res["would_exit_38203"] = wExit; res["would_once_38204"] = wOnce; res["fixed_child_38200"] = fChild; res["fixed_pet_38201"] = fPet;
            res["fixed_once_38202"] = fOnce; res["errors_38205"] = err;
            return res;
        }
    }
}

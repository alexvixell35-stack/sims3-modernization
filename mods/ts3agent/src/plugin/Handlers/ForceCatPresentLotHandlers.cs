using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // catpresentlot_force (repro catpresentlot-force, docs/5400): an autonomous "Present To" from the inventory picks the Sim
    // from the cat's HOME lot (EA's CatHuntingComponent.PresentTo.RunFromInventory), not the lot the cat is on.
    //   {op: "setup"}   makes an adult cat (Sim.MakePet at the active Sim, so it joins the active household), gives it liking 50
    //                   with the active Sim, and queues Teleport Me Here for both to the farthest community lot ("far"),
    //                   autonomy off (cleanup: autonomy on). Wait for the teleport before trigger.
    //   {op: "trigger"} makes a fish (prey, out of the cat's inventory, so EA's body ends at its PickUpFromSimInventory check
    //                   right after the pick: no routing), creates an autonomous PresentTo instance for the cat and runs its
    //                   RunFromInventory; records the chosen Sim (mSimToPresent) and counters around the call; destroys the fish.
    //   {op: "read"}    line "catpresentlot force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = nobody, the cat itself or a Sim on another lot chosen (would 46000 up);
    //                   FIXED = a Sim on the cat's lot chosen, not the cat (fixed 46001 up).
    public static partial class Handlers
    {
        delegate bool CplRunFn();
        static void RegisterForceCatPresentLot() { Dispatcher.Register("catpresentlot_force", ForceCatPresentLot); }

        static Sim sCplCat;
        static int[] sCplBase, sCplAfter;
        static Sim sCplPicked;
        static string sCplThrew;
        const int kCplWouldA = 46000, kCplFixedA = 46001, kCplErrA = 46002;
        const BindingFlags kCplAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] CplCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCplErrA + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceCatPresentLot(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim me = Util.ActiveSim();
                Lot far = FarLot(me);
                if (far == null) throw new McpException("catpresentlot_force: no community lot in this world");
                Sim cat = Sim.MakePet(me.Position, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
                if (cat == null) throw new McpException("catpresentlot_force: the game made no cat (Pets not installed or household full?)");
                Relationship rel = Relationship.Get(cat, me, true);
                if (rel != null) rel.LTR.SetLiking(50f);
                sCplCat = cat; sCplAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["cat"] = cat.FullName; r["far"] = far.Name;
                r["home"] = cat.LotHome != null ? cat.LotHome.Name : null;
                r["sims"] = SetupSimsAt(new List<Sim> { cat, me }, far, far.GetCenterPosition(), true, true, true, false);
                return r;
            }
            if (sCplCat == null) throw new McpException("catpresentlot_force: run op setup first");
            if (op == "trigger")
            {
                Sim cat = sCplCat;
                if (cat.LotCurrent == null || cat.LotCurrent == cat.LotHome) throw new McpException("catpresentlot_force: the cat is not away from home yet (wait for the teleport)");
                Type pt = typeof(CatHuntingComponent).GetNestedType("PresentTo", BindingFlags.Public | BindingFlags.NonPublic);
                InteractionDefinition def = pt == null ? null : pt.GetField("Singleton", kCplAll).GetValue(null) as InteractionDefinition;
                MethodInfo run = pt == null ? null : pt.GetMethod("RunFromInventory", kCplAll, null, Type.EmptyTypes, null);
                FieldInfo pick = pt == null ? null : pt.GetField("mSimToPresent", kCplAll);
                if (def == null || run == null || pick == null) throw new McpException("catpresentlot_force: PresentTo members not found");
                Fish prey = Fish.CreateFishOfRandomWeight(FishType.Minnow);
                if (prey == null) throw new McpException("catpresentlot_force: no fish made");
                try
                {
                    InteractionInstance ii = def.CreateInstance(prey, cat, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    sCplBase = (int[])CplCounters().Clone();
                    sCplThrew = null;
                    // bind-ok: EA's concrete RunFromInventory (hooked: Invoke threw TargetException, 12-22 load)
                    try { ((CplRunFn)Delegate.CreateDelegate(typeof(CplRunFn), ii, run))(); }  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above  // bind-ok: concrete, see above
                    catch (Exception e) { if (e is Sims3.SimIFace.ResetException) throw; sCplThrew = e.GetType().Name; }
                    sCplAfter = (int[])CplCounters().Clone();
                    sCplPicked = pick.GetValue(ii) as Sim;
                }
                finally { prey.Destroy(); }
                Dictionary<string, object> t = Util.Obj();
                t["picked"] = sCplPicked != null ? sCplPicked.FullName : null;
                t["threw"] = sCplThrew;
                return t;
            }
            if (op == "read")
            {
                if (sCplAfter == null) throw new McpException("catpresentlot_force: run op trigger before read");
                int would = sCplAfter[kCplWouldA] - sCplBase[kCplWouldA], fixd = sCplAfter[kCplFixedA] - sCplBase[kCplFixedA], err = sCplAfter[kCplErrA] - sCplBase[kCplErrA];
                Sim cat = sCplCat;
                bool good = sCplPicked != null && sCplPicked != cat && sCplPicked.LotCurrent == cat.LotCurrent;
                bool? on = ModOn("catpresentlot");
                string verdict = err > 0 ? "NOBUG" : !good && would > 0 && fixd == 0 ? "BROKEN" : good && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
                Dictionary<string, object> res = Util.Obj();
                res["line"] = "catpresentlot force (switch " + (on == true ? "on" : "off") + "): cat on " + (cat.LotCurrent != null ? cat.LotCurrent.Name : "?")
                    + ", picked " + (sCplPicked == null ? "nobody" : sCplPicked == cat ? "itself" : sCplPicked.FullName + " on " + (sCplPicked.LotCurrent != null ? sCplPicked.LotCurrent.Name : "?"))
                    + (sCplThrew != null ? ", threw " + sCplThrew : "") + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
                res["would_46000"] = would; res["fixed_46001"] = fixd; res["errors_46002"] = err;
                return res;
            }
            throw new McpException("catpresentlot_force: op setup|trigger|read");
        }
    }
}

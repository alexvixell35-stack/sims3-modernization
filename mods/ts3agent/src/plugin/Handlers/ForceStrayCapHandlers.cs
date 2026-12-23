using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.PetSystems;

namespace Ts3Agent
{
    // Forced repro of StrayCap.cs (docs/2051), repro straycap-force: a synchronous call into EA's own stray pick with the
    // counters taken around it. EA's StrayPets.GetStrayForLot never reads kMaxStraysInWorld (only the hourly StrayPetHelper
    // compares it with the strays out), so with the cap at 0 it still picks a free pool stray for a lot.
    //   {op: "trigger"} sets StrayPets.kMaxStraysInWorld to 0 for this one call (put back after), then calls EA's private
    //                   GetStrayForLot (hooked by straycap's ScGateHook.StrayHook) through a delegate (Invoke on a swapped
    //                   method throws TargetException) for a lot with no household, where EA returns a random free stray.
    //                   Nothing is spawned: the picked description is not sent to the lot. When the pools hold no free
    //                   stray (a fresh world: EA's pool alarm adds one pet per firing, later), one stray cat is made with
    //                   EA's StrayCatCreator and added to its pool for the call, then taken out of the pool and disposed.
    //   {op: "read"}    "straycap force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = EA picked a stray with the cap at 0 and would went up; FIXED = no stray (null) and fixed up.
    public static partial class Handlers
    {
        static void RegisterForceStrayCap()
        {
            Dispatcher.Register("straycap_force", ForceStrayCap);
        }

        delegate SimDescription ScfStrayFn(Lot lot, out float visitLength);
        const int kScfLast = 23541;
        static int[] sScfBase, sScfAfter;
        static string sScfFacts;
        static bool sScfPicked, sScfDone;

        static int[] ScfCounters1128()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kScfLast) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // the stray cat made for one call: out of its pool and disposed (EA's PetPool.RemovePet takes it out of the pet household)
        static void ScfDropMade(SimDescription made)
        {
            if (made == null) return;
            PetPoolManager.RemovePet(PetPoolType.StrayCat, made);
            if (made.Household != null) made.Household.Remove(made);
            made.Dispose(true, false, true);
        }

        static object ForceStrayCap(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "trigger")
            {
                FieldInfo max = typeof(StrayPets).GetField("kMaxStraysInWorld", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (max == null) throw new McpException("straycap_force: StrayPets.kMaxStraysInWorld not found");
                if (PetPoolManager.GetPetPoolConfig(PetPoolType.StrayCat) == null || PetPoolManager.GetPetPoolConfig(PetPoolType.StrayDog) == null)
                    throw new McpException("straycap_force: no stray pet pool config (Pets not installed?)");
                Lot lot = null;
                foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
                    if (l != null && !l.IsWorldLot && !l.IsResidentialLot && l.Household == null) { lot = l; break; }
                if (lot == null) throw new McpException("straycap_force: no community lot to send a stray to");
                MethodInfo m = typeof(StrayPets).GetMethod("GetStrayForLot", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null,
                    new Type[] { typeof(Lot), typeof(float).MakeByRefType() }, null);
                if (m == null) throw new McpException("straycap_force: StrayPets.GetStrayForLot not found");
                ScfStrayFn pick = (ScfStrayFn)Delegate.CreateDelegate(typeof(ScfStrayFn), m);  // bind-ok: static method, no target
                List<SimDescription> free = StrayPets.GetStrayPets(true);
                SimDescription made = null;
                if (free == null || free.Count == 0)
                {
                    made = new StrayCatCreator().CreatePet();
                    if (made == null) throw new McpException("straycap_force: the stray pools are empty and EA's StrayCatCreator made no cat (Pets not installed?)");
                    if (!PetPoolManager.AddPet(PetPoolType.StrayCat, made))
                    {
                        made.Dispose(true, false, true);
                        throw new McpException("straycap_force: the stray pools are empty and EA's pool refused a new stray cat (no pet household, or the StrayCat pool is full)");
                    }
                    free = StrayPets.GetStrayPets(true);
                    if (free == null || free.Count == 0) { ScfDropMade(made); throw new McpException("straycap_force: a stray cat was added to its pool but GetStrayPets does not list it"); }
                }
                int old = (int)max.GetValue(null);
                SimDescription got;
                string gotName = null;
                float visit;
                try
                {
                    max.SetValue(null, 0);
                    sScfBase = (int[])ScfCounters1128().Clone();
                    got = pick(lot, out visit);
                    if (got != null) gotName = got.FullName + (got == made ? " (the made cat)" : "");
                    sScfAfter = (int[])ScfCounters1128().Clone();
                }
                finally { max.SetValue(null, old); ScfDropMade(made); }
                sScfPicked = got != null;
                sScfDone = true;
                sScfFacts = "GetStrayForLot on " + lot.Name + " with kMaxStraysInWorld 0 (was " + old + "), " + free.Count + " free strays"
                    + (made != null ? " (one stray cat made for the call, pools were empty)" : "") + ": "
                    + (got != null ? "picked " + gotName : "no stray");
                Dictionary<string, object> r = Util.Obj();
                r["picked"] = sScfPicked; r["lot"] = lot.Name; r["free"] = free.Count; r["max_was"] = old;
                return r;
            }
            if (op != "read") throw new McpException("straycap_force: op trigger|read");
            if (!sScfDone || sScfAfter == null) throw new McpException("straycap_force: run op trigger first");
            int would = sScfAfter[23520] - sScfBase[23520], fix = sScfAfter[23521] - sScfBase[23521], err = sScfAfter[23522] - sScfBase[23522];
            bool? on = ModOn("straycap");
            string verdict = err > 0 ? "NOBUG" : sScfPicked && would > 0 && fix == 0 ? "BROKEN" : !sScfPicked && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "straycap force (switch " + (on == true ? "on" : "off") + "): " + sScfFacts
                + "; over-cap pick kept " + would + ", blocked " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_23520"] = would; res["fixed_23521"] = fix; res["errors_23522"] = err;
            return res;
        }
    }
}

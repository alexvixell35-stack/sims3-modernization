using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Pets;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // petbowlowner_force (repro petbowlowner-force, docs/2119): PetBowl.EatFood.Run calls PetBowl.SetOwner(Actor), and EA's
    // SetOwner makes any pet that is not a wild animal and not the owner already the bowl's owner, also a stray or a visiting pet
    // whose household does not live on the bowl's lot.
    //   {op: "setup"}   a pet bowl on a residential lot that is not the active household's home (one is created there, free,
    //                   when none exists; undo destroys it) and the nearest instantiated cat or dog of another household that
    //                   does not live on that lot (the repro spawns one NPC cat first).
    //   {op: "trigger"} takes the counters, calls EA's PetBowl.SetOwner(pet) once (the call EatFood.Run makes), takes them again.
    //   {op: "read"}    line "petbowlowner force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's deltas.
    //                   BROKEN = the non-resident pet became the owner and would (10352) went up; FIXED = the owner stayed and
    //                   refused (10350) went up. Not the active household's lot and an NPC pet: the base switch decides.
    //   {op: "undo"}    the old owner put back (EA's RelinquishOwnership + SetOwner), a bowl setup created destroyed.
    public static partial class Handlers
    {
        const int kPboRefused = 10350, kPboReleased = 10351, kPboWould = 10352, kPboErr = 10353;
        static PetBowl sPboBowl;
        static Sim sPboPet, sPboOld;
        static bool sPboCreated;
        static string sPboFacts;
        static int[] sPboBase, sPboAfter;

        static void RegisterForcePetBowlOwner() { Dispatcher.Register("petbowlowner_force", ForcePetBowlOwner); }

        static int[] PboCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPboErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without PetBowlOwner.cs counters)");
            return c;
        }

        static bool PboBowlLot(Lot l, Household act)
        {
            return l != null && !l.IsWorldLot && l.IsResidentialLot && (act == null || act.LotHome != l);
        }

        static PetBowl PboCreate(Lot lot)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                string n = p.ObjectInstanceName;
                if (n == null || n.ToLowerInvariant().IndexOf("petbowl") < 0) continue;
                GameObject go = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                if (go == null) continue;
                PetBowl b = go as PetBowl;
                if (b == null) { go.Destroy(); continue; }
                Vector3 pos = World.LotGetPtInside(lot.LotId);
                b.SetPosition(pos);
                b.AddToWorld();
                return b;
            }
            return null;
        }

        static void PboUndo()
        {
            if (sPboBowl != null && !sPboBowl.HasBeenDestroyed)
            {
                if (sPboCreated) sPboBowl.Destroy();
                else if (sPboBowl.Owner != sPboOld)
                {
                    if (sPboBowl.Owner != null) sPboBowl.RelinquishOwnership(sPboBowl.Owner);
                    if (sPboOld != null && !sPboOld.HasBeenDestroyed) sPboBowl.SetOwner(sPboOld);
                }
            }
            sPboBowl = null; sPboCreated = false; sPboAfter = null;
        }

        static object ForcePetBowlOwner(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { PboUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (op == "setup")
            {
                PboUndo();
                Household act = Household.ActiveHousehold;
                sPboBowl = null; sPboPet = null; sPboOld = null; sPboBase = null; sPboFacts = null;
                foreach (PetBowl b in Sims3.Gameplay.Queries.GetObjects<PetBowl>())
                    if (b != null && b.InWorld && PboBowlLot(b.LotCurrent, act)) { sPboBowl = b; break; }
                if (sPboBowl == null)
                {
                    Lot pick = null;
                    foreach (Lot l in LotManager.AllLots)
                        if (PboBowlLot(l, act) && l.Household != null) { pick = l; break; }
                    if (pick == null) foreach (Lot l in LotManager.AllLots) if (PboBowlLot(l, act)) { pick = l; break; }
                    if (pick == null) throw new McpException("petbowlowner_force: no residential lot other than the active home");
                    sPboBowl = PboCreate(pick);
                    if (sPboBowl == null) throw new McpException("petbowlowner_force: no pet bowl product in the catalog");
                    sPboCreated = true;
                }
                float best = float.MaxValue;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsPet || s.IsWildAnimal || s.IsHorse || s.Household == null || s.Household == act) continue;
                    if (s.Household.LotHome == sPboBowl.LotCurrent || s == sPboBowl.Owner) continue;
                    float d = (s.Position - sPboBowl.Position).LengthSqr();
                    if (d < best) { best = d; sPboPet = s; }
                }
                if (sPboPet == null) throw new McpException("petbowlowner_force: no instantiated cat or dog of another household (spawn_sims species Cat first)");
                sPboOld = sPboBowl.Owner;
                Dictionary<string, object> r0 = Util.Obj();
                r0["bowl_lot"] = sPboBowl.LotCurrent.Name; r0["bowl_created"] = sPboCreated;
                r0["pet"] = sPboPet.FullName + " (" + sPboPet.SimDescription.Species + (sPboPet.Household == Household.PetHousehold ? ", stray" : ", other household") + ")";
                r0["old_owner"] = sPboOld == null ? "none" : sPboOld.FullName;
                return r0;
            }
            if (sPboBowl == null || sPboBowl.HasBeenDestroyed || sPboPet == null || sPboPet.HasBeenDestroyed) throw new McpException("petbowlowner_force: run op setup first");
            if (op == "trigger")
            {
                sPboBase = (int[])PboCounters().Clone();
                sPboBowl.SetOwner(sPboPet);
                sPboAfter = (int[])PboCounters().Clone();
                Sim now = sPboBowl.Owner;
                sPboFacts = "bowl on " + sPboBowl.LotCurrent.Name + ", old owner " + (sPboOld == null ? "none" : "a resident") + ", owner after the call "
                    + (now == sPboPet ? "the non-resident pet" : now == sPboOld ? "unchanged" : now == null ? "none" : "other");
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = sPboFacts;
                return t;
            }
            if (op != "read") throw new McpException("petbowlowner_force: op setup|trigger|read|undo");
            if (sPboAfter == null) throw new McpException("petbowlowner_force: run op trigger before read");
            int would = sPboAfter[kPboWould] - sPboBase[kPboWould], err = sPboAfter[kPboErr] - sPboBase[kPboErr];
            int fixd = sPboAfter[kPboRefused] - sPboBase[kPboRefused];
            bool took = sPboBowl.Owner == sPboPet;
            bool? on = ModOn("petbowlowner");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && took ? "BROKEN" : fixd > 0 && would == 0 && !took ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "petbowlowner force (switch " + (on == true ? "on" : "off") + "): " + sPboPet.FullName + ", " + sPboFacts
                + "; case seen and EA's owner change ran " + would + ", fix refused " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kPboWould] = would; res["fixed_" + kPboRefused] = fixd; res["errors_" + kPboErr] = err;
            res["released_" + kPboReleased] = sPboAfter[kPboReleased] - sPboBase[kPboReleased];
            return res;
        }
    }
}

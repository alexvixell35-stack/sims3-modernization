using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // loadfixupkeep (docs/2987, on). SimDescription.PostLoadFixUp runs Fixup for every Sim of a save inside catch (Exception) { Dispose(); }:
    // a Sim whose Fixup throws is deleted while the save loads, without a message. Two causes are known: a relationship to a car
    // that did not load (Fixup reads GameObject.ObjectId of null), and a Sim object without an inventory. The hook removes the
    // first, hides the second from Fixup, and keeps a resident whose Fixup still throws. Each case writes one log line.
    public static partial class Fixes
    {
        static readonly FieldInfo sLfkSim = typeof(SimDescription).GetField("mSim", kInstAll);
        static readonly FieldInfo sLfkObject = typeof(GameObjectDescription).GetField("mGameObject", kInstAll);
        static int sLfkCars, sLfkBodies, sLfkKept;

        static void ApplyLoadFixupKeep()
        {
            Patch(typeof(SimDescription), "Fixup", typeof(LoadFixupKeepHook), "FixupHook", "FixupOrig");
        }

        public class LoadFixupKeepHook
        {
            public void FixupHook()
            {
                SimDescription d = (SimDescription)(object)this;
                if (!ShortcutOn("loadfixupkeep")) { FixupOrig(); return; }
                List<GameObjectRelationship> cars = d.GameObjectRelationships;
                for (int i = cars == null ? -1 : cars.Count - 1; i >= 0; i--)
                {
                    if (cars[i] != null && cars[i].GameObjectDescription != null && cars[i].GameObjectDescription.GameObject != null) continue;
                    cars.RemoveAt(i);
                    sLfkCars++;
                    DiagLine("loadfixupkeep: " + d.FullName + ": relationship to a car that did not load removed");
                }
                Sim body = d.CreatedSim;
                bool hide = body != null && body.Inventory == null && sLfkSim != null;
                if (hide)
                {
                    sLfkSim.SetValue(d, null);
                    sLfkBodies++;
                    DiagLine("loadfixupkeep: " + d.FullName + ": Sim object without an inventory, left out of the fix-up");
                }
                try { FixupOrig(); }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    bool resident = d.Household != null && !d.Household.IsSpecialHousehold;
                    DiagLine("loadfixupkeep: " + d.FullName + ": fix-up failed, " + (resident ? "Sim kept" : "left to the game") + ": " + e);
                    if (!resident) throw;
                    sLfkKept++;
                }
                finally { if (hide && d.CreatedSim == null) sLfkSim.SetValue(d, body); }
            }
            public void FixupOrig() { } // receives SimDescription.Fixup's original header
        }

        // Repro check (tools/harness/repros.json loadfixupkeep-force). "car": one resident gets a relationship to a car that is
        // gone, then the game's Fixup runs as the load runs it. "gone", then "body": the same with a destroyed Sim object. "plant": two
        // residents get such a relationship, a third a quit career that did not load. "load": the game's PostLoadFixUp for the whole town, as a load runs it. "after": are
        // the three still there. (NRaas Overwatch removes such a relationship before PostLoadFixUp, so a real load hides the bug.)
        static readonly List<ulong> sLfkPlanted = new List<ulong>();
        static Sim sLfkGone;
        static List<SimDescription> LfkResidents(int count)
        {
            List<SimDescription> l = new List<SimDescription>();
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsSpecialHousehold || h.LotHome == null || h == Household.ActiveHousehold || h.AllSimDescriptions.Count < 2) continue;
                foreach (SimDescription d in h.AllSimDescriptions)
                    if (d.IsHuman && d.YoungAdultOrAbove && !d.IsDead && d.GameObjectRelationships == null) { l.Add(d); break; }
                if (l.Count == count) break;
            }
            if (l.Count < count) throw new InvalidOperationException("loadfixupkeep: only " + l.Count + " residents found, need " + count);
            return l;
        }
        static void LfkBreak(SimDescription d)
        {
            Vehicle[] all = Sims3.Gameplay.Queries.GetObjects<Vehicle>();
            if (all.Length == 0 || sLfkObject == null) throw new InvalidOperationException("loadfixupkeep: no vehicle in the world");
            GameObjectRelationship r = all[0].GetNewRelationship(d);
            sLfkObject.SetValue(r.GameObjectDescription, null);
            d.GameObjectRelationships = new List<GameObjectRelationship>();
            d.GameObjectRelationships.Add(r);
        }
        static int LfkTown()
        {
            int n = 0;
            foreach (Household h in Household.sHouseholdList) if (h != null && !h.IsSpecialHousehold) n += h.AllSimDescriptions.Count;
            return n;
        }
        static string LfkRun(SimDescription d)
        {
            try { d.Fixup(); return null; }
            catch (NullReferenceException) { return "Fixup threw NullReferenceException, the load would delete the Sim"; }
        }
        static string LfkVerdict(string text, bool ok)
        {
            return text + " (switch " + (ShortcutOn("loadfixupkeep") ? "on" : "off") + ") verdict: " + (ok ? "FIXED" : "BROKEN");
        }
        public static string LoadFixupCheck(string what)
        {
            if (what == "plant")
            {
                sLfkPlanted.Clear();
                foreach (SimDescription d in LfkResidents(3))
                {
                    if (sLfkPlanted.Count < 2) LfkBreak(d);
                    else d.CareerManager.QuitCareers[(Sims3.Gameplay.Careers.OccupationNames)0x7ffffff0] = null;  // a career that did not load
                    sLfkPlanted.Add(d.SimDescriptionId);
                }
                return "planted " + sLfkPlanted.Count + ", residents in town " + LfkTown();
            }
            if (what == "load")
            {
                // A load fills this list and PostLoadFixUp ends with it null; with it null PostLoadFixUp would delete the whole town.
                typeof(SimDescription).GetField("sLoadedSimDescriptions", kInstAll | BindingFlags.Static).SetValue(null, new List<SimDescription>());
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { SimDescription.PostLoadFixUp(); }));
                return "PostLoadFixUp started";
            }
            if (what == "after")
            {
                int there = 0, clean = 0;
                foreach (ulong id in sLfkPlanted)
                {
                    SimDescription d = SimDescription.Find(id);
                    if (d == null || !d.IsValidDescription || d.Household == null) continue;
                    there++;
                    if (d.GameObjectRelationships == null || d.GameObjectRelationships.Count == 0) clean++;
                }
                if (sLfkPlanted.Count == 0) throw new InvalidOperationException("loadfixupkeep: run plant first");
                return LfkVerdict("after PostLoadFixUp " + there + " of " + sLfkPlanted.Count + " Sims are there, " + clean + " without the broken relationship, residents in town " + LfkTown(), there == sLfkPlanted.Count && clean == there);
            }
            if (what == "gone")
            {
                foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (x.IsHuman && x.SimDescription != null && x.Household != null && x.Household.IsServiceNpcHousehold) { sLfkGone = x; break; }
                if (sLfkGone == null) throw new InvalidOperationException("loadfixupkeep: no service Sim to take");
                sLfkGone.Destroy();  // takes effect after this step
                return "one service Sim's object destroyed";
            }
            SimDescription s = LfkResidents(1)[0];
            string threw;
            if (what == "car")
            {
                LfkBreak(s);
                try { threw = LfkRun(s); }
                finally { s.GameObjectRelationships = null; }
                return LfkVerdict("car gone: " + (threw ?? "Fixup returned"), threw == null);
            }
            if (what != "body") return "car, gone, body, plant, load, after";
            Sim old = sLfkGone;
            if (old == null) throw new InvalidOperationException("loadfixupkeep: run gone first");
            if (old.Inventory != null) throw new InvalidOperationException("loadfixupkeep: the destroyed Sim still has an inventory");
            object real = sLfkSim.GetValue(s);
            sLfkSim.SetValue(s, old);
            bool back;
            try { threw = LfkRun(s); back = s.CreatedSim == old; }
            finally { sLfkSim.SetValue(s, real); sLfkGone = null; }
            return LfkVerdict("no inventory: " + (threw ?? "Fixup returned") + ", Sim object left as it was " + back, threw == null && back);
        }
        public static string LoadFixupCounts() { return "cars " + sLfkCars + ", bodies " + sLfkBodies + ", kept " + sLfkKept; }
    }
}

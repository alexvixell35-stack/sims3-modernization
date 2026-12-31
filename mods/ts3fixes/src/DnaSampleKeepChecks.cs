using System;
using System.IO;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Harness check of DnaSampleKeep.cs and SampleCollector.cs (docs/12653). Real: EA's samples, export, stream, import, record of Sims in other worlds,
    // world-start check and the station's clone list. Forced: the donor is a fresh Sim of China who is in no household, and the import happens in the same world.
    public static partial class Fixes
    {
        delegate bool DnkListFn(IGameObject toTest);
        static ulong sDnkDonor;
        static ScientificSample sDnkProbe;  // stays in the selected Sim's pocket between "force" and "after"

        static ScientificSample DnkMake(ScientificSample.SampleSubject subject)
        {
            return GlobalFunctions.CreateObjectOutOfWorld("accessoryScienceSample", ProductVersion.EP9, null, new ScientificSample.ScientificSampleInitParameters(subject)) as ScientificSample;
        }

        // Out of `from`, into `to`: EA's answer (false = Inventory.ImportContent destroys the sample).
        static bool DnkTrip(ScientificSample from, ScientificSample to)
        {
            ResKeyTable keys = new ResKeyTable();
            ObjectIdTable ids = new ObjectIdTable();
            MemoryStream s = new MemoryStream();
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(new BinaryWriter(s));
            from.ExportContent(keys, ids, w);
            w.Close();
            s.Position = 0;
            PropertyStreamReader r = new PropertyStreamReader();
            if (!r.Open(new BinaryReader(s))) throw new InvalidOperationException("stream not readable");
            bool ok = to.ImportContent(keys, ids, r);
            r.Close();
            return ok;
        }

        static void DnkDrop(ScientificSample s) { if (s != null && !s.HasBeenDestroyed) s.Destroy(); }

        static string DnkForce()
        {
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.Inventory == null) return "no selected Sim; verdict: SETUP";
            DnkDrop(sDnkProbe);
            sDnkProbe = null;
            SimDescription donor = null;
            ScientificSample here = null, away = null, back = null;
            FieldInfo creator = typeof(ScientificSample).GetField("mCreator", kInstAll);
            try
            {
                donor = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, WorldName.China, uint.MaxValue);
                if (donor == null) return "no donor; verdict: SETUP";
                donor.FirstName = "Sample"; donor.LastName = "Donor";
                here = DnkMake(new ScientificSample.DnaSampleSubject(sim.SimDescription));
                away = DnkMake(new ScientificSample.DnaSampleSubject(donor));
                back = DnkMake(new ScientificSample.FishSampleSubject(FishType.Goldfish));
                if (here == null || away == null || back == null || creator == null) return "no sample; verdict: SETUP";
                creator.SetValue(here, sim.SimDescription);
                creator.SetValue(away, sim.SimDescription);
                bool living = DnkTrip(here, back);
                bool gone = DnkTrip(away, back);  // no record of the donor yet: really gone
                MiniSimDescription.AddMiniSim(donor);
                bool premise = SimDescription.Find(donor.SimDescriptionId) == null && MiniSimDescription.Find(donor.SimDescriptionId) != null;
                bool kept = DnkTrip(away, back);
                ScientificSample.DnaSampleSubject d = back.Subject as ScientificSample.DnaSampleSubject;
                bool same = d != null && (ulong)sDnkId.GetValue(d) == donor.SimDescriptionId;
                string name = away.Subject.GetSubjectString();
                DnkListFn list = (DnkListFn)Bind(typeof(DnkListFn), null, sDnkStation.GetMethod("IsObjectSampleTest", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic));  // bind-ok: EA's private static test (or the swap on it)
                bool cloneHere = list(here), cloneAway = list(away);
                bool pocket = sim.Inventory.TryToAdd(away);
                if (pocket) { sDnkProbe = away; sDnkDonor = donor.SimDescriptionId; away = null; }
                bool valid = pocket && sDnkProbe.IsDataValid();
                bool mixed = pocket && sim.Inventory.TryToAdd(here) && list(sDnkProbe);  // one stack with a sample that can be cloned: the station must still offer it
                string text = "donor away: " + premise + ", import living donor: " + living + ", gone donor: " + gone + ", away donor: " + kept + " (same donor " + same + "), name '" + name + "', in pocket: " + pocket + ", valid: " + valid
                    + ", station offers living: " + cloneHere + ", away: " + cloneAway + ", mixed stack: " + mixed + "; verdict: ";
                if (!premise || !living || gone || !cloneHere || !pocket) return text + "SETUP";
                return text + (!kept && !valid ? "BROKEN" : kept && same && valid && !cloneAway && mixed && name.Length > 0 ? "FIXED" : "WRONG");
            }
            finally
            {
                DnkDrop(here);
                DnkDrop(away);
                DnkDrop(back);
                if (donor != null && sDnkProbe == null) MiniSimDescription.RemoveMSD(donor.SimDescriptionId);
                if (donor != null) donor.Dispose();
            }
        }

        // EA's step at every world start. A step of its own: EA's search does not know an object made in the same step.
        static string DnkWorldStart()
        {
            if (sDnkProbe == null) return "run force first; verdict: SETUP";
            bool found = false;
            foreach (IDataDrivenObject o in Sims3.Gameplay.Queries.GetObjects<IDataDrivenObject>()) if (object.ReferenceEquals(o, sDnkProbe)) found = true;
            GameObject.ValidateDataDrivenObjects();
            return "sample known to the world: " + found + "; verdict: " + (found ? "READY" : "SETUP");
        }

        // One step after the world-start check: is the sample still in the pocket? Then everything of the check is cleared.
        static string DnkAfter()
        {
            if (sDnkProbe == null) return "run force first; verdict: SETUP";
            Sim sim = Sim.ActiveActor;
            ulong id = sDnkDonor;
            bool there = !sDnkProbe.HasBeenDestroyed && sim != null && sim.Inventory.Contains(sDnkProbe);
            DnkDrop(sDnkProbe);
            sDnkProbe = null;
            MiniSimDescription.RemoveMSD(id);
            return "sample still in the pocket: " + there + ", record cleared: " + (MiniSimDescription.Find(id) == null) + "; verdict: " + (there ? "FIXED" : "BROKEN");
        }

        static string SmpColForce()
        {
            Sim sim = Sim.ActiveActor;
            FieldInfo creator = typeof(ScientificSample).GetField("mCreator", kInstAll);
            if (sim == null || creator == null) return "no selected Sim or field; verdict: SETUP";
            ScientificSample from = null, to = null;
            try
            {
                from = DnkMake(new ScientificSample.FishSampleSubject(FishType.Goldfish));
                to = DnkMake(new ScientificSample.FishSampleSubject(FishType.Goldfish));
                if (from == null || to == null) return "no sample; verdict: SETUP";
                creator.SetValue(from, sim.SimDescription);
                bool with = DnkTrip(from, to) && to.Creator == sim.SimDescription;
                creator.SetValue(from, null);  // as EA's import leaves it when the collector is not in that world
                bool without = DnkTrip(from, to);
                return "import with collector: " + with + ", without: " + without + ", collector unknown: " + (to.Creator == null) + "; verdict: " + (!with ? "SETUP" : !without ? "BROKEN" : to.Creator == null ? "FIXED" : "WRONG");
            }
            finally { DnkDrop(from); DnkDrop(to); }
        }

        static string DnkCheckLine(string name, int slot, int count, string what, DnkRunFn run)
        {
            string line = name + " " + what + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + (c[slot] > 0 ? 1 : 0) + ", done " + (slot + 1) + "=" + (c[slot + 1] > 0 ? 1 : 0) + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else { if (what == "force") for (int i = 0; i < count; i++) c[slot + i] = 0; line += run(); }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
        delegate string DnkRunFn();

        public static object DnaSampleKeepCheck(string what) { return DnkCheckLine("dnasamplekeep", kDnkWould, 6, what, what == "world" ? new DnkRunFn(DnkWorldStart) : what == "after" ? new DnkRunFn(DnkAfter) : new DnkRunFn(DnkForce)); }
        public static object SampleCollectorCheck(string what) { return DnkCheckLine("samplecollector", kSmpColWould, 3, what, new DnkRunFn(SmpColForce)); }
    }
}

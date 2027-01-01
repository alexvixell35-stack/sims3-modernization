using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of FutureJob.cs (docs/12665). Real: EA packs and unpacks the career manager of a Sim and runs its merge. Sims without a body, gone at the end of the step.
    // Forced: the box they are packed into is one of ours instead of the travel file; the flags "travelling" and "coming from the future world"; a job at the office
    // counts as one of those that work there, because this town has no workplace for the real ones; "arrive" tells the fix that the merge is the arrival. FjbdnjLikeCore stands in for simler90's core
    // mod, which acts only in a travel world: it brings the jobs the Sim has quit and his pension along.
    public static partial class Fixes
    {
        static readonly FieldInfo sFjbdnjTravelling = typeof(GameStates).GetField("sIsChangingWorlds", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly List<SimDescription> sFjbdnjSims = new List<SimDescription>();

        static SimOutfit sFjbdnjWear;

        static SimDescription FjbdnjSim()
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            sFjbdnjSims.Add(d);
            return d;
        }

        // A Sim with this job; level 0 = no job.
        static SimDescription FjbdnjWorker(OccupationNames job, int level, float progress)
        {
            SimDescription d = FjbdnjSim();
            if (level == 0) return d;
            Occupation o = CareerManager.GetStaticOccupation(job).Clone();
            o.OwnerDescription = d;
            o.mDateHired = SimClock.CurrentTime();
            Career c = o as Career;
            if (c != null)
            {
                sFjbdnjBranch.SetValue(c, c.Level1.BranchName);
                sFjbdnjLevel.SetValue(c, level);
                sFjbdnjPlace.SetValue(c, c.Locations[0].Owner.ObjectId);
            }
            o.OnLoadFixup(false);
            d.CareerManager.AssignJob(o);
            FjbdnjWork(d, level, progress);
            return d;
        }

        // The job as it is after some days of work.
        static void FjbdnjWork(SimDescription d, int level, float progress)
        {
            Career c = d.CareerManager.Occupation as Career;
            if (c != null)
            {
                c.AvailableInFutureWorld = true;
                if (c.CareerLevel != level) c.CurLevel = c.CareerLevels[c.Level1.BranchName][level];
                sFjbdnjPerf.SetValue(c, progress);
                return;
            }
            sFjbdnjXpLevel.SetValue(d.CareerManager.Occupation, level);
            sFjbdnjXp.SetValue(d.CareerManager.Occupation, progress);
        }

        // The Sim packed and unpacked by EA, as on the way to another world.
        static SimDescription FjbdnjTravel(SimDescription d)
        {
            FjbdnjBox box = new FjbdnjBox();
            object was = sFjbdnjTravelling.GetValue(null);
            sFjbdnjTravelling.SetValue(null, true);
            try { d.CareerManager.ExportContent(null, null, box); }
            finally { sFjbdnjTravelling.SetValue(null, was); }
            SimDescription copy = FjbdnjSim();
            copy.CareerManager.ImportContent(null, null, box);
            copy.CareerManager.OnLoadFixup();
            Career c = copy.CareerManager.Occupation as Career;
            if (c != null) c.AvailableInFutureWorld = true;
            copy.RemoveOutfits(OutfitCategories.Career, false);
            sFjbdnjWear = Career.GetRandomCareerOutfit(copy);  // the work outfit he brings along
            copy.AddOutfit(sFjbdnjWear, OutfitCategories.Career);
            return copy;
        }

        static string FjbdnjSay(SimDescription d)
        {
            Occupation o = d.CareerManager.Occupation;
            if (o == null) return "none";
            XpBasedCareer x = o as XpBasedCareer;
            return o.Guid + " " + o.CareerLevel + "/" + (x != null ? x.Experience : o.Performance).ToString("0");
        }

        const OccupationNames kFjbdnjDesk = OccupationNames.Business, kFjbdnjArt = OccupationNames.Painter;

        // Home, with what came back from the trip.
        static string FjbdnjBack(SimDescription home, SimDescription there)
        {
            home.MergeTravelInformation(FjbdnjTravel(there));
            return FjbdnjSay(home);
        }

        static string FjbdnjForceHome()
        {
            SimDescription a = FjbdnjWorker(kFjbdnjArt, 3, 10f), ta = FjbdnjTravel(a);
            FjbdnjWork(ta, 5, 20f);
            SimDescription b = FjbdnjWorker(kFjbdnjDesk, 2, 10f), tb = FjbdnjTravel(b);
            string on = FjbdnjSay(tb);
            FjbdnjWork(tb, 3, 30f);
            string sa = FjbdnjBack(a, ta), sb = FjbdnjBack(b, tb);
            string sc = FjbdnjBack(FjbdnjWorker(kFjbdnjArt, 0, 0f), FjbdnjWorker(kFjbdnjArt, 4, 40f));  // taken on the trip
            string sd = FjbdnjBack(FjbdnjWorker(kFjbdnjDesk, 2, 10f), FjbdnjWorker(kFjbdnjArt, 4, 40f));  // another job on the trip: the one at home stays
            string se = FjbdnjBack(FjbdnjWorker(kFjbdnjDesk, 2, 10f), FjbdnjWorker(kFjbdnjArt, 0, 0f));  // a job that does not work there: no job on the trip
            string sf = FjbdnjBack(FjbdnjWorker(kFjbdnjArt, 6, 60f), FjbdnjWorker(kFjbdnjArt, 2, 20f));  // an old copy never takes a level away
            bool kept = sd == "Business 2/10" && se == "Business 2/10" && sf == "Painter 6/60";
            bool old = on == "Business 2/0" && sa == "Painter 3/10" && sb == "Business 2/10" && sc == "none", now = on == "Business 2/10" && sa == "Painter 5/20" && sb == "Business 3/30" && sc == "Painter 4/40";
            return "Painter 3/10 with 5/20 there: " + sa + "; Business 2/10, there " + on + " then 3/30: " + sb + "; none, Painter 4/40 there: " + sc + "; must stay: " + sd + ", " + se + ", " + sf
                + "; verdict: " + (!kept ? "WRONG" : old ? "BROKEN" : now ? "FIXED" : "WRONG");
        }

        // The copy left in Oasis Landing by the first trip, with the Sim who comes again.
        static string FjbdnjAgain(SimDescription left, SimDescription home)
        {
            SimDescription copy = FjbdnjTravel(home);
            bool idle = copy.CareerManager.Occupation == null && copy.CareerManager.School == null;
            left.MergeTravelInformation(copy);
            sFjbdnjSims.Remove(copy);
            copy.DisposeTravelImportedSimDesc();  // as EA does; with a job on the copy this takes the shared work outfit away, with the switch on or off
            if (idle) sFjbdnjDressed &= left.GetOutfitCount(OutfitCategories.Career) == 1 && left.GetOutfit(OutfitCategories.Career, 0) == sFjbdnjWear;
            return FjbdnjSay(left);
        }

        static void FjbdnjLikeEa(SimDescription into, SimDescription from) { }

        static void FjbdnjLikeCore(SimDescription into, SimDescription from)
        {
            CareerManager m = into.CareerManager, n = from.CareerManager;
            foreach (Occupation quit in n.QuitCareers.Values) m.QuitCareers[quit.Guid] = FjbdnjTwin(quit, into);
            if (n.RetiredCareer != null) m.RetiredCareer = FjbdnjTwin(n.RetiredCareer, into);
        }

        static Occupation FjbdnjTwin(Occupation job, SimDescription owner)
        {
            Occupation o = job.Clone();
            o.OwnerDescription = owner;
            return o;
        }

        static bool sFjbdnjDressed;

        // A level that asks for a skill: EA's own SetLevel gives that skill to a Sim without a body.
        static CareerLevel FjbdnjSkilled(Career c, out MetricSkillX skill)
        {
            foreach (Dictionary<int, CareerLevel> branch in c.CareerLevels.Values)
                foreach (CareerLevel l in branch.Values)
                    foreach (PerfMetric m in l.Metrics)
                    {
                        skill = m as MetricSkillX;
                        if (skill != null && l.Level > 1 && (int)skill.Map0 > 0) return l;
                    }
            skill = null;
            return null;
        }

        static int FjbdnjSkill(SimDescription d, SkillNames s)
        {
            Skill k = d.SkillManager.GetElement(s);
            return k == null ? 0 : Math.Max(k.SkillLevel, 0);
        }

        // Level 1 in Oasis Landing, promoted at home: the level comes along, no skill does.
        static string FjbdnjForceLevel(out bool ready, out bool same)
        {
            ready = same = false;
            foreach (Career c in CareerManager.CareerList)
            {
                if (c is School || c is PartTimeJob || c.Locations.Count == 0) continue;
                MetricSkillX skill;
                CareerLevel level = FjbdnjSkilled(c, out skill);
                if (level == null) continue;
                SimDescription left = FjbdnjWorker(c.Guid, 1, 10f), home = FjbdnjWorker(c.Guid, 1, 30f);
                ((FjbdnjToLevel)Bind(typeof(FjbdnjToLevel), home.CareerManager.Occupation, typeof(Career).GetMethod("SetLevelBasic", kInstAll)))(level);  // not CurLevel: that gives the skill
                int before = Math.Max(FjbdnjSkill(left, skill.SkillGuid), FjbdnjSkill(home, skill.SkillGuid));
                ready = before < (int)skill.Map0;
                FjbdnjAgain(left, home);
                same = ((Career)left.CareerManager.Occupation).CurLevel == level;
                bool free = FjbdnjSkill(left, skill.SkillGuid) > before;
                if (free) ready = false;
                DiagLine("futurejob arrive: " + c.Guid + " " + level.BranchName + " " + level.Level + ", " + skill.SkillGuid + " " + before + " then " + FjbdnjSkill(left, skill.SkillGuid) + ", asked " + (int)skill.Map0);
                return "promoted at home: level comes along " + same + ", free skill " + free;
            }
            return "no level that asks for a skill";
        }

        static string FjbdnjForceArrive()
        {
            sFjbdnjArriveTest = FjbdnjLikeEa;
            sFjbdnjDressed = true;
            try
            {
                string sa = FjbdnjAgain(FjbdnjWorker(kFjbdnjArt, 2, 20f), FjbdnjWorker(kFjbdnjArt, 5, 50f));
                string sb = FjbdnjAgain(FjbdnjWorker(kFjbdnjArt, 2, 20f), FjbdnjWorker(kFjbdnjDesk, 3, 30f));
                string sc = FjbdnjAgain(FjbdnjWorker(kFjbdnjArt, 0, 0f), FjbdnjWorker(kFjbdnjArt, 4, 40f));
                SimDescription quit = FjbdnjWorker(kFjbdnjArt, 2, 20f);
                quit.CareerManager.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit);
                string sd = FjbdnjAgain(FjbdnjWorker(kFjbdnjArt, 2, 20f), quit);
                string se = FjbdnjAgain(FjbdnjWorker(kFjbdnjArt, 2, 20f), FjbdnjWorker(kFjbdnjArt, 0, 0f));  // a job he has only there stays his
                // quit at home long ago, before the first trip, and taken again in Oasis Landing
                SimDescription quitter = FjbdnjWorker(kFjbdnjArt, 4, 40f);
                quitter.CareerManager.Occupation.mDateHired = new DateAndTime(1L);
                quitter.CareerManager.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit);
                SimDescription again = FjbdnjTravel(quitter);
                Occupation art = again.CareerManager.QuitCareers[kFjbdnjArt];
                art.mDateHired = SimClock.CurrentTime();
                again.CareerManager.AssignJob(art);
                FjbdnjWork(again, 2, 20f);
                string sf = FjbdnjAgain(again, quitter);
                // retired before the first trip, at work again at home since
                SimDescription pension = FjbdnjWorker(kFjbdnjDesk, 3, 30f);
                pension.CareerManager.Occupation.RetireNoConfirmation();
                bool drew = pension.CareerManager.RetiredCareer != null;
                string sg = FjbdnjAgain(pension, FjbdnjWorker(kFjbdnjArt, 4, 40f)) + ", pension " + (pension.CareerManager.RetiredCareer != null);
                bool ready, same;
                string sh = FjbdnjForceLevel(out ready, out same);
                // with the core mod: a job taken there which he also took and quit at home since; a job taken there by a Sim with a pension at home
                sFjbdnjArriveTest = FjbdnjLikeCore;
                string si = FjbdnjAgain(FjbdnjWorker(kFjbdnjArt, 2, 20f), quitter);
                SimDescription retiree = FjbdnjWorker(kFjbdnjDesk, 3, 30f), busy = FjbdnjWorker(kFjbdnjArt, 2, 20f);
                retiree.CareerManager.Occupation.RetireNoConfirmation();
                string sj = FjbdnjAgain(busy, retiree) + ", pension " + (busy.CareerManager.RetiredCareer != null);
                string rest = "; only there: " + se + "; quit long ago, taken again there: " + sf + "; pension there, now Painter 4/40: " + sg + "; " + sh + "; as with simler90's core, quit at home since: " + si + ", pension at home: " + sj
                    + "; work outfit kept when he has no job at home " + sFjbdnjDressed;
                bool kept = se == "Painter 2/20" && sf == se && drew && ready && sFjbdnjDressed;
                bool old = sa == "Painter 2/20" && sb == sa && sc == "none" && sd == sa && sg == "none, pension True" && !same && si == sa && sj == "Painter 2/20, pension True", now = sa == "Painter 5/50" && sb == "Business 3/30" && sc == "Painter 4/40" && sd == "none" && sg == "Painter 4/40, pension False" && same && si == "none" && sj == "Painter 2/20, pension False";
                return "left with Painter 2/20, at home now Painter 5/50: " + sa + "; Business 3/30: " + sb + "; left with none, now Painter 4/40: " + sc + "; Painter given up at home: " + sd + rest
                    + "; verdict: " + (!kept ? "WRONG" : old ? "BROKEN" : now ? "FIXED" : "WRONG");
            }
            finally { sFjbdnjArriveTest = null; }
        }

        public static object FutureJobCheck(string what)
        {
            string line = "futurejob " + what + " (switch " + (ShortcutOn("futurejob") ? "on" : "off") + "): ";
            WorldType from = GameStates.ReturningFromWorld;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kFjbdnj + "=" + c[kFjbdnj] + ", done " + (kFjbdnj + 1) + "=" + c[kFjbdnj + 1] + ", errors " + (kFjbdnj + 2) + "=" + c[kFjbdnj + 2];
                else
                {
                    Career desk = CareerManager.GetStaticCareer(kFjbdnjDesk);
                    int hooks = EpSwapCount(typeof(FjbdnjMergeHook)) + EpSwapCount(typeof(FjbdnjPackHook));
                    if (hooks != 3 || sFjbdnjTravelling == null || desk == null || desk.Locations.Count == 0 || GameUtils.IsFutureWorld())
                        line += "hooks " + hooks + " of 3, office " + (desk != null && desk.Locations.Count > 0) + ", in Oasis Landing " + GameUtils.IsFutureWorld() + "; verdict: SETUP";
                    else
                    {
                        for (int i = 0; i < 3; i++) c[kFjbdnj + i] = 0;
                        GameStates.ReturningFromWorld = WorldType.Future;
                        line += what == "arrive" ? FjbdnjForceArrive() : FjbdnjForceHome();
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            finally
            {
                GameStates.ReturningFromWorld = from;
                foreach (SimDescription d in sFjbdnjSims) d.DisposeTravelImportedSimDesc();  // as EA does with the copy that came back; ends their jobs too
                sFjbdnjSims.Clear();
            }
            DiagLine(line);
            return line;
        }

        // In place of the travel file: what is written under a key is read back from it.
        class FjbdnjBox : IPropertyStreamWriter, IPropertyStreamReader
        {
            readonly Dictionary<uint, object> mAll = new Dictionary<uint, object>();
            public int Count { get { return mAll.Count; } }
            public IPropertyStreamWriter CreateChild(uint key) { FjbdnjBox b = new FjbdnjBox(); mAll[key] = b; return b; }
            public IPropertyStreamWriter AdoptChild(uint key, IPropertyStreamWriter customWriter) { return customWriter; }
            public void CommitChild() { }
            public bool CancelChild(uint key) { return mAll.Remove(key); }
            public IPropertyStreamReader GetChild(uint key) { object o; return mAll.TryGetValue(key, out o) ? o as FjbdnjBox : null; }
            public IPropertyStreamReader AdoptChild(uint key, IPropertyStreamReader customReader) { return customReader; }
            public bool WriteBool(uint key, bool value) { mAll[key] = value; return true; }
            public bool WriteBool(uint key, bool[] values) { mAll[key] = values; return true; }
            public bool ReadBool(uint key, out bool value, bool defaultValue) { object o; bool r = mAll.TryGetValue(key, out o); value = r ? (bool)o : defaultValue; return r; }
            public bool ReadBool(uint key, out bool[] values) { object o; bool r = mAll.TryGetValue(key, out o); values = r ? (bool[])o : null; return r; }
            public bool WriteInt16(uint key, short value) { mAll[key] = value; return true; }
            public bool WriteInt16(uint key, short[] values) { mAll[key] = values; return true; }
            public bool ReadInt16(uint key, out short value, short defaultValue) { object o; bool r = mAll.TryGetValue(key, out o); value = r ? (short)o : defaultValue; return r; }
            public bool ReadInt16(uint key, out short[] values) { object o; bool r = mAll.TryGetValue(key, out o); values = r ? (short[])o : null; return r; }
            public bool WriteInt32(uint key, int value) { mAll[key] = value; return true; }
            public bool WriteInt32(uint key, int[] values) { mAll[key] = values; return true; }
            public bool ReadInt32(uint key, out int value, int defaultValue) { object o; bool r = mAll.TryGetValue(key, out o); value = r ? (int)o : defaultValue; return r; }
            public bool ReadInt32(uint key, out int[] values) { object o; bool r = mAll.TryGetValue(key, out o); values = r ? (int[])o : null; return r; }
            public bool WriteInt64(uint key, long value) { mAll[key] = value; return true; }
            public bool WriteInt64(uint key, long[] values) { mAll[key] = values; return true; }
            public bool ReadInt64(uint key, out long value, long defaultValue) { object o; bool r = mAll.TryGetValue(key, out o); value = r ? (long)o : defaultValue; return r; }
            public bool ReadInt64(uint key, out long[] values) { object o; bool r = mAll.TryGetValue(key, out o); values = r ? (long[])o : null; return r; }
            public bool WriteUint16(uint key, ushort value) { mAll[key] = value; return true; }
            public bool WriteUint16(uint key, ushort[] values) { mAll[key] = values; return true; }
            public bool ReadUint16(uint key, out ushort value, ushort defaultValue) { object o; bool r = mAll.TryGetValue(key, out o); value = r ? (ushort)o : defaultValue; return r; }
            public bool ReadUint16(uint key, out ushort[] values) { object o; bool r = mAll.TryGetValue(key, out o); values = r ? (ushort[])o : null; return r; }
            public bool WriteUint32(uint key, uint value) { mAll[key] = value; return true; }
            public bool WriteUint32(uint key, uint[] values) { mAll[key] = values; return true; }
            public bool ReadUint32(uint key, out uint value, uint defaultValue) { object o; bool r = mAll.TryGetValue(key, out o); value = r ? (uint)o : defaultValue; return r; }
            public bool ReadUint32(uint key, out uint[] values) { object o; bool r = mAll.TryGetValue(key, out o); values = r ? (uint[])o : null; return r; }
            public bool WriteUint64(uint key, ulong value) { mAll[key] = value; return true; }
            public bool WriteUint64(uint key, ulong[] values) { mAll[key] = values; return true; }
            public bool ReadUint64(uint key, out ulong value, ulong defaultValue) { object o; bool r = mAll.TryGetValue(key, out o); value = r ? (ulong)o : defaultValue; return r; }
            public bool ReadUint64(uint key, out ulong[] values) { object o; bool r = mAll.TryGetValue(key, out o); values = r ? (ulong[])o : null; return r; }
            public bool WriteFloat(uint key, float value) { mAll[key] = value; return true; }
            public bool WriteFloat(uint key, float[] values) { mAll[key] = values; return true; }
            public bool ReadFloat(uint key, out float value, float defaultValue) { object o; bool r = mAll.TryGetValue(key, out o); value = r ? (float)o : defaultValue; return r; }
            public bool ReadFloat(uint key, out float[] values) { object o; bool r = mAll.TryGetValue(key, out o); values = r ? (float[])o : null; return r; }
            public bool WriteByte(uint key, byte value) { mAll[key] = value; return true; }
            public bool WriteByte(uint key, byte[] values) { mAll[key] = values; return true; }
            public bool ReadByte(uint key, out byte value, byte defaultValue) { object o; bool r = mAll.TryGetValue(key, out o); value = r ? (byte)o : defaultValue; return r; }
            public bool ReadByte(uint key, out byte[] values) { object o; bool r = mAll.TryGetValue(key, out o); values = r ? (byte[])o : null; return r; }
            public bool WriteString(uint key, string value) { mAll[key] = value; return true; }
            public bool WriteString(uint key, string[] value) { mAll[key] = value; return true; }
            public bool ReadString(uint key, out string value, string defaultValue) { object o; bool r = mAll.TryGetValue(key, out o); value = r ? (string)o : defaultValue; return r; }
            public bool ReadString(uint key, out string[] value) { object o; bool r = mAll.TryGetValue(key, out o); value = r ? (string[])o : null; return r; }
        }
    }
}

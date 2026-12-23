using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // What wears out in a save of many generations (docs/12302). One switch each. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   teddylimit        [110060-110062] ON.  the Transfigurator fails for good after the last mummy teddy bear: the list of limits is read
    //                                     with the counter before the counter is tested
    //   unicornfoalkeep   [110063-110065] ON.  a mare that is packed with her data forgets that a parent of the foal is a unicorn
    //   elderoffworld     [110066-110068] OFF. an alien or a mermaid of EA's hidden households never dies of old age without a body
    //   elderservice      [110069-110071] OFF. the same for retired service Sims
    //   nomausoleumdead   [110072-110074] OFF. dead Sims without a grave (town without a mausoleum) stay in the save
    //   minisimhome       [110075-110077] OFF. records of gone Sims of the home world that nobody is tied to stay in the save
    public static partial class Fixes
    {
        const int kLngTeddy = 110060, kLngFoal = 110063, kLngHidden = 110066, kLngService = 110069, kLngDead = 110072, kLngMini = 110075;
        const float kLngHour = 3f;  // our number: after EA's midnight work and after savecleanup (2:00)
        // Our own keys in the packed pregnancy (hashes of Ts3FixesPregnancyMomOccultTypes / ...DadOccultTypes); a game without the mod skips them.
        const uint kLngMomKey = 2974563713u, kLngDadKey = 3243673455u;
        const BindingFlags kLngAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). LngDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool LngTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void LngDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool LngHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void LngKillFn(SimDescription target, SimDescription.DeathType deathStyle);
        static readonly FieldInfo sLngLimits = typeof(CollectionDisplayMultiItem).GetField("kMummyTeddyBearThresholds", kLngAll), sLngMade = typeof(CollectionDisplayMultiItem).GetField("sNumberOfMummyTeddyBearsProduced", kLngAll);
        static readonly FieldInfo sLngMom = typeof(Pregnancy).GetField("mMom", kLngAll), sLngMomOccult = typeof(Pregnancy).GetField("mMomOccultType", kLngAll), sLngDadOccult = typeof(Pregnancy).GetField("mDadOccultType", kLngAll);
        static readonly FieldInfo sLngAging = typeof(AgingState).GetField("SimDescription", kLngAll);
        static LngKillFn sLngKill;
        static AlarmHandle sLngAlarm = AlarmHandle.kInvalidHandle;

        static void ApplyLongSaves()
        {
            if (ShortcutOn("teddylimit") && LngHave("teddylimit", sLngLimits, "kMummyTeddyBearThresholds") && LngHave("teddylimit", sLngMade, "sNumberOfMummyTeddyBearsProduced"))
                Patch(typeof(CollectionDisplayMultiItem), "CreateTransfigurificatedMetal", Type.EmptyTypes, typeof(LngMetalHook), "MetalHook", "MetalOrig");
            if (ShortcutOn("unicornfoalkeep") && LngHave("unicornfoalkeep", sLngMom, "Pregnancy.mMom") && LngHave("unicornfoalkeep", sLngMomOccult, "Pregnancy.mMomOccultType") && LngHave("unicornfoalkeep", sLngDadOccult, "Pregnancy.mDadOccultType"))
            {
                Patch(typeof(Pregnancy), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(LngPregnancyHook), "ExportHook", "ExportOrig");
                Patch(typeof(Pregnancy), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(LngPregnancyHook), "ImportHook", "ImportOrig");
                Patch(typeof(Pregnancy), "OccultToInherit", Type.EmptyTypes, typeof(LngPregnancyHook), "InheritHook", "InheritOrig");
            }
            if (ShortcutOn("elderoffworld") || ShortcutOn("elderservice"))
            {
                Type t = typeof(AgingManager).Assembly.GetType("Sims3.Gameplay.StoryProgression.KillSim", false);
                MethodInfo kill = t == null ? null : t.GetMethod("KillSimExecute", kLngAll, null, new Type[] { typeof(SimDescription), typeof(SimDescription.DeathType) }, null);
                if (LngHave("elderoffworld", kill, "KillSim.KillSimExecute") && LngHave("elderoffworld", sLngAging, "AgingState.SimDescription"))
                {
                    sLngKill = (LngKillFn)Bind(typeof(LngKillFn), null, kill);
                    Patch(typeof(AgingManager), "AgeTransitionWithoutCake", new Type[] { typeof(AgingState), typeof(bool) }, typeof(LngElderHook), "ElderHook", "ElderOrig");
                }
            }
            if (ShortcutOn("nomausoleumdead") || ShortcutOn("minisimhome")) World.OnWorldLoadFinishedEventHandler += delegate { LngLoaded(); };
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The list of limits is too short for this counter: nothing may be compared any more.
        internal static bool LngPastEnd(int made, int limits) { return made >= limits; }

        internal static int[] LngPadded(int[] limits, int made)
        {
            int[] p = new int[made + 1];
            for (int i = 0; i < p.Length; i++) p[i] = i < limits.Length ? limits[i] : int.MinValue;  // no metal is worth so little: no bear
            return p;
        }

        // Which switch covers this elder: 0 none, else the would slot.
        internal static int LngElderSlot(bool elder, bool ghostOrDead, bool hasBody, bool hiddenHousehold, bool retiredService)
        {
            if (!elder || ghostOrDead || hasBody) return 0;
            return hiddenHousehold ? kLngHidden : retiredService ? kLngService : 0;
        }

        // ---- teddylimit --------------------------------------------------------------------------------------------------

        public class LngMetalHook
        {
            private IGameObject MetalHook()
            {
                int[] was = LngLimitsBefore();
                try { return MetalOrig(); }
                finally { if (was != null) sLngLimits.SetValue(null, was); }
            }
            private IGameObject MetalOrig() { return null; }
        }

        // Gives EA's body a list that is long enough for this one call; returns the real one, null = nothing to put back.
        static int[] LngLimitsBefore()
        {
            try
            {
                int[] limits = (int[])sLngLimits.GetValue(null);
                int made = (int)sLngMade.GetValue(null);
                if (limits == null || made < 0 || !LngPastEnd(made, limits.Length) || !LngTry("teddylimit", kLngTeddy)) return null;
                sLngLimits.SetValue(null, LngPadded(limits, made));
                LngDone(((int[])sLngLimits.GetValue(null)).Length > made, kLngTeddy);
                return limits;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLngTeddy + 2]++; }
            return null;
        }

        // ---- unicornfoalkeep ---------------------------------------------------------------------------------------------

        public class LngPregnancyHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                LngExport((object)this as PetPregnancy, writer);
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                LngImport((object)this as PetPregnancy, reader);
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }

            protected OccultTypes InheritHook()
            {
                LngParents((object)this as PetPregnancy);
                return InheritOrig();
            }
            protected OccultTypes InheritOrig() { return OccultTypes.None; }
        }

        // Pets only: for a human baby nothing reads the two values.
        static void LngExport(PetPregnancy p, IPropertyStreamWriter writer)
        {
            try
            {
                if (p == null || writer == null || !ShortcutOn("unicornfoalkeep")) return;  // the loss is counted at the birth
                uint mom = (uint)(OccultTypes)sLngMomOccult.GetValue(p), dad = (uint)(OccultTypes)sLngDadOccult.GetValue(p);
                if (mom != 0) writer.WriteUint32(kLngMomKey, mom);
                if (dad != 0) writer.WriteUint32(kLngDadKey, dad);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLngFoal + 2]++; }
        }

        static void LngImport(PetPregnancy p, IPropertyStreamReader reader)
        {
            try
            {
                if (p == null || reader == null || !ShortcutOn("unicornfoalkeep")) return;
                uint mom, dad;
                reader.ReadUint32(kLngMomKey, out mom, 0u);
                reader.ReadUint32(kLngDadKey, out dad, 0u);
                if (mom == 0 && dad == 0) return;
                sLngMomOccult.SetValue(p, (OccultTypes)mom);
                sLngDadOccult.SetValue(p, (OccultTypes)dad);
                LngDone((uint)(OccultTypes)sLngMomOccult.GetValue(p) == mom && (uint)(OccultTypes)sLngDadOccult.GetValue(p) == dad, kLngFoal);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLngFoal + 2]++; }
        }

        // A mare that was packed without the two values (by a game without this fix): ask the parents once more at the birth.
        static void LngParents(PetPregnancy p)
        {
            try
            {
                if (p == null || (OccultTypes)sLngMomOccult.GetValue(p) != OccultTypes.None || (OccultTypes)sLngDadOccult.GetValue(p) != OccultTypes.None) return;
                Sim mare = sLngMom.GetValue(p) as Sim;
                OccultTypes mom = mare == null || mare.SimDescription == null ? OccultTypes.None : LngUnicorn(mare.SimDescription.IsUnicorn), dad = OccultTypes.None;
                if (p.DadDescriptionId != 0)
                {
                    SimDescription d = SimDescription.Find(p.DadDescriptionId);
                    MiniSimDescription m = d != null ? null : MiniSimDescription.Find(p.DadDescriptionId);
                    dad = LngUnicorn(d != null ? d.IsUnicorn : m != null && m.IsUnicorn);
                }
                if ((mom == OccultTypes.None && dad == OccultTypes.None) || !LngTry("unicornfoalkeep", kLngFoal)) return;
                sLngMomOccult.SetValue(p, mom);
                sLngDadOccult.SetValue(p, dad);
                LngDone((OccultTypes)sLngMomOccult.GetValue(p) == mom && (OccultTypes)sLngDadOccult.GetValue(p) == dad, kLngFoal);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLngFoal + 2]++; }
        }

        static OccultTypes LngUnicorn(bool yes) { return yes ? OccultTypes.Unicorn : OccultTypes.None; }

        // ---- elderoffworld, elderservice ---------------------------------------------------------------------------------

        public class LngElderHook
        {
            internal void ElderHook(AgingState agingState, bool allowNpcToAgeViaInteraction)
            {
                SimDescription d;
                int slot = LngElder(agingState, out d);
                ElderOrig(agingState, allowNpcToAgeViaInteraction);  // without a body: only takes his alarms away
                if (slot != 0) LngDie(d, slot);
            }
            internal void ElderOrig(AgingState agingState, bool allowNpcToAgeViaInteraction) { }
        }

        // The would slot when this elder is to die now, else 0.
        static int LngElder(AgingState a, out SimDescription d)
        {
            d = null;
            int slot = 0;
            try
            {
                d = a == null ? null : sLngAging.GetValue(a) as SimDescription;
                if (d == null || d.Household == null || d.Household == Household.ActiveHousehold) return 0;
                Household h = d.Household;
                slot = LngElderSlot(d.Elder, d.IsGhost || d.IsDead, d.CreatedSim != null, h.IsAlienHousehold || h.IsMermaidHousehold,
                    h.IsServiceNpcHousehold && d.AssignedRole == null && (d.Service == null || d.Service.ServiceType == ServiceType.FakeMetaAutonomy));
                if (slot == 0 || d.IsPregnant || GameStates.IsTravelling || GameStates.IsIdTravelling(d.SimDescriptionId)) return 0;
                if (LngKnown(d) && Sims3.Gameplay.Queries.GetObjects<IMausoleum>().Length == 0) return 0;  // EA would leave him without a grave (see nomausoleumdead)
                return LngTry(slot == kLngHidden ? "elderoffworld" : "elderservice", slot) ? slot : 0;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[(slot == 0 ? kLngHidden : slot) + 2]++; }
            return 0;
        }

        // The way EA lets a Sim die off-screen: a known one gets a grave in a mausoleum, the others leave the save with a record.
        static void LngDie(SimDescription d, int slot)
        {
            try
            {
                Household h = d.Household;
                ulong id = d.SimDescriptionId;
                sLngKill(d, SimDescription.DeathType.OldAge);
                foreach (Service s in new List<Service>(Services.AllServices)) if (LngInPool(s, d)) s.EndService(d);  // a dead Sim with a grave is not disposed, so he would stay in the pool
                ShortcutLog((slot == kLngHidden ? "elderoffworld: " : "elderservice: ") + id + " died of old age off-screen");
                LngDone(!h.Contains(d), slot);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[slot + 2]++; }
        }

        static bool LngInPool(Service s, SimDescription d)
        {
            foreach (SimDescription o in s.Pool) if (o == d) return true;
            return false;
        }

        // Any relationship with the active household, or a mark that the player keeps this Sim.
        static bool LngKnown(SimDescription d)
        {
            Household act = Household.ActiveHousehold;
            if (act == null) return true;
            foreach (SimDescription m in act.AllSimDescriptions) if (Relationship.Get(d, m, false) != null) return true;
            MiniSimDescription mini = MiniSimDescription.Find(d.SimDescriptionId);
            return mini != null && mini.ProtectionFlags != MiniSimDescription.ProtectionFlag.None;
        }

        // ---- nomausoleumdead, minisimhome --------------------------------------------------------------------------------

        static void LngLoaded()
        {
            try
            {
                if (sLngAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sLngAlarm);
                sLngAlarm = AlarmManager.Global.AddAlarmDay(kLngHour, DaysOfTheWeek.All, LngNightly, "Ts3Fixes.LongSaves", AlarmType.NeverPersisted, null);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLngDead + 2]++; }
        }

        static void LngNightly() { LongSavesRun(); }

        // Also for the test agent. Never while travelling, on vacation or saving (CleanupUnsafe).
        public static string LongSavesRun()
        {
            string why = CleanupUnsafe();
            if (why != null) return "skipped: " + why;
            if (GameUtils.IsUniversityWorld() || GameUtils.IsFutureWorld()) return "skipped: not at home";
            int dead = LngDeadPass(), minis = LngMiniPass();
            string line = "long saves: dead Sims without a grave " + dead + ", records of gone Sims " + minis;
            if (dead + minis > 0) ShortcutLog(line);
            return line;
        }

        static Dictionary<ulong, bool> LngGraves()
        {
            Dictionary<ulong, bool> r = new Dictionary<ulong, bool>();
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>()) if (u.DeadSimsDescription != null) r[u.DeadSimsDescription.SimDescriptionId] = true;
            return r;
        }

        static int LngDeadPass()
        {
            int n = 0;
            try
            {
                if (LngSimler()) return 0;  // simler90's core disposes them at the death
                Dictionary<ulong, bool> graves = LngGraves();
                foreach (SimDescription d in new List<SimDescription>(Relationship.sAllRelationships.Keys))
                {
                    if (!LngLost(d, graves) || !LngTry("nomausoleumdead", kLngDead)) continue;
                    d.Dispose(true, false, true);  // as EA's other branch does it
                    bool gone = !d.IsValidDescription && !Relationship.sAllRelationships.ContainsKey(d);
                    LngDone(gone, kLngDead);
                    if (gone) n++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLngDead + 2]++; }
            return n;
        }

        // Dead, in no household, no body, no grave, and nobody who counts is tied to him.
        static bool LngLost(SimDescription d, Dictionary<ulong, bool> graves)
        {
            if (d == null || !d.IsValidDescription || !d.IsDead || d.Household != null || d.CreatedSim != null || d.IsPlayableGhost) return false;
            if (graves.ContainsKey(d.SimDescriptionId) || GameStates.IsIdTravelling(d.SimDescriptionId) || PlayedGen(d) >= 0) return false;
            if (d.Partner != null || d.Genealogy == null || HasFamilyLinks(d.Genealogy) || LngKnown(d)) return false;
            Dictionary<SimDescription, Relationship> all;
            if (Relationship.sAllRelationships.TryGetValue(d, out all) && all != null)
                foreach (SimDescription o in all.Keys) if (o != null && o.Household != null && (IsPlayerDesc(o) || PlayedGen(o) >= 0)) return false;
            return true;
        }

        static bool LngSimler()
        {
            foreach (AssemblyName an in typeof(AgingManager).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") return true;
            return false;
        }

        static int LngMiniPass()
        {
            int n = 0;
            try
            {
                Dictionary<ulong, bool> keep = MiniSimKeep();
                if (keep == null) return 0;
                foreach (ulong id in LngGraves().Keys) keep[id] = true;
                foreach (ulong id in new List<ulong>(MiniSims().Keys))
                {
                    MiniSimDescription m;
                    if (!MiniSims().TryGetValue(id, out m) || !LngMiniLost(id, m, keep) || !LngTry("minisimhome", kLngMini)) continue;
                    MiniSimDescription.RemoveMSD(id);
                    bool gone = !MiniSims().ContainsKey(id);
                    LngDone(gone, kLngMini);
                    if (gone) n++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLngMini + 2]++; }
            return n;
        }

        // The rules of savecleanup's PruneMiniSim, for the home world: no description, no grave, no family link, no tie.
        static bool LngMiniLost(ulong id, MiniSimDescription m, Dictionary<ulong, bool> keep)
        {
            if (m == null || keep.ContainsKey(id) || m.HomeWorld != GameUtils.GetCurrentWorld() || m.Instantiated) return false;
            if (m.ProtectionFlags != MiniSimDescription.ProtectionFlag.None || m.PartnerId != 0 || m.IsPlayableGhost) return false;
            int g;
            if (sPlayedNear != null && sPlayedNear.TryGetValue(id, out g)) return false;  // of a family that was played
            return !HasFamilyLinks(m.Genealogy) && !TiedToKept(m, keep) && SimDescription.Find(id) == null;
        }
    }
}

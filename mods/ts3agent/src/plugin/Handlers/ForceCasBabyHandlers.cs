using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros casbaby-* (docs/12480). casbaby_force {op: tree | sex | test | hair | eyes | face}: EA's own method is called on a case made for the
    // call. One command, everything is put back by it. No walk, no order, no Sim is named. Children made here join no household and are disposed again.
    public static partial class Handlers
    {
        const BindingFlags kCbgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const int kCbgPairs = 6, kCbgEyeRolls = 12, kCbgSeeds = 3, kCbgSame = 3;  // our numbers: couples tried, eye rolls, seeds, children of one seed
        delegate bool CbgTestFn(Sim a, Hospital target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate void CbgRunFn();

        static void RegisterForceCasBaby() { Dispatcher.Register("casbaby_force", CbgRun); }

        static object CbgRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "nothing left to undo: each test puts everything back itself"; return res; }
            string line = op == "tree" ? CbgTree() : op == "sex" ? CbgSex() : op == "test" ? CbgOffer() : op == "hair" ? CbgHair() : op == "eyes" ? CbgEyes() : op == "face" ? CbgFace() : null;
            if (line == null) throw new McpException("setup: op tree | sex | test | hair | eyes | face | undo");
            res["line"] = line;
            return res;
        }

        static string CbgLine(string sw, string seen, bool control, bool broken, bool mended)
        {
            bool on = ModOn(sw) == true;
            return sw + " (switch " + (on ? "on" : "off") + "): " + seen + "; control " + (control ? "ok" : "failed") + "; verdict: "
                + (!control ? "BAD" : !on && broken ? "BROKEN" : on && mended ? "FIXED" : "NOBUG");
        }

        static FieldInfo CbgField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kCbgAll);
            if (f == null) throw new McpException("setup: no field " + t.Name + "." + name);
            return f;
        }

        static Delegate CbgBind(Type d, object target, Type t, string name)
        {
            MethodInfo m = t.GetMethod(name, kCbgAll);
            if (m == null) throw new McpException("setup: no method " + t.Name + "." + name);
            return Delegate.CreateDelegate(d, target, m);  // bind-ok: with the object given
        }

        static List<SimDescription> CbgAdults(CASAgeGenderFlags gender)
        {
            List<SimDescription> l = new List<SimDescription>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                SimDescription d = s == null || s.HasBeenDestroyed ? null : s.SimDescription;
                if (d != null && d.IsHuman && d.YoungAdultOrAdult && d.Gender == gender && !s.IsSelectable && !d.IsRobot && !d.OccultManager.HasAnyOccultType() && d.Genealogy != null
                    && d.Pregnancy == null && d.GetOutfit(OutfitCategories.Naked, 0) != null && d.GetOutfit(OutfitCategories.Everyday, 0) != null) l.Add(d);
            }
            return l;
        }

        static SimDescription CbgOne(CASAgeGenderFlags gender)
        {
            List<SimDescription> l = CbgAdults(gender);
            if (l.Count == 0) throw new McpException("setup: no grown-up townie without occult in the world");
            return l[0];
        }

        static void CbgDrop(List<SimDescription> made)
        {
            foreach (SimDescription d in made)
            {
                if (d == null) continue;
                foreach (Genealogy p in new List<Genealogy>(d.Genealogy.Parents)) p.RemoveDirectRelation(d.Genealogy);
                d.Dispose(false, false, false);
            }
        }

        static ICASModel CbgModel()
        {
            ICASModel m = Sims3.UI.Responder.Instance.CASModel;
            if (m == null) throw new McpException("setup: no Create-a-Sim model");
            return m;
        }

        // ---- tree: two pets made for the test, a child as the genetics screen asks for it, then one as a birth in play asks for it -----------------
        static string CbgTree()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) throw new McpException("setup: Pets is not installed");
            List<SimDescription> made = new List<SimDescription>();
            try
            {
                SimDescription dad = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Cat); made.Add(dad);
                SimDescription mom = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat); made.Add(mom);
                int before = dad.Genealogy.Children.Count + mom.Genealogy.Children.Count;
                SimDescription cas = (SimDescription)CbgModel().MakeDescendant(dad, mom, CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, 0.5f, new Random(1), false, false, false);
                if (cas == null) throw new McpException("setup: the game made no kitten");
                made.Insert(0, cas);
                int rolled = dad.Genealogy.Children.Count + mom.Genealogy.Children.Count, casParents = cas.Genealogy.Parents.Count;
                bool look = cas.IsCat && cas.Child && cas.IsFemale && cas.GetOutfit(OutfitCategories.Everyday, 0) != null;
                SimDescription born = GeneticsPet.MakePetDescendant(dad, mom, CASAgeGenderFlags.Child, CASAgeGenderFlags.Male, CASAgeGenderFlags.Cat, new Random(2), true,
                    GeneticsPet.SetName.SetNameNonInteractive, 0, Sims3.UI.Hud.OccultTypes.None);  // the call of PetPregnancy at a birth
                made.Insert(0, born);
                bool birth = dad.Genealogy.Children.Contains(born.Genealogy) && mom.Genealogy.Children.Contains(born.Genealogy) && born.Genealogy.Parents.Count == 2;
                return CbgLine("petgeneticstree", "children in both parents' lists before " + before + ", after one roll in the genetics screen " + rolled + ", parents of the rolled kitten " + casParents
                    + ", kitten complete " + look + ", kitten of a birth in play is in the tree " + birth, look && birth && before == 0, rolled == 2 && casParents == 2, rolled == 0 && casParents == 0);
            }
            finally { CbgDrop(made); }
        }

        // ---- sex, hair: EA's window, set up but never shown, then the line that its accept button runs ----------------------------------------------
        static CASPartPreset CbgEyePreset(SimDescription d)
        {
            SimOutfit o = d.GetOutfit(OutfitCategories.Everyday, 0);
            foreach (CASPart p in o.Parts) if (p.BodyType == BodyTypes.EyeColor) return new CASPartPreset(p, o.GetPartPreset(p.Key));
            throw new McpException("setup: the test Sim has no eye colour part");
        }

        static Color[] CbgColors(int k) { return new Color[] { new Color(250, 10 + k, 200), new Color(240, 20 + k, 190), new Color(230, 30 + k, 180), new Color(220, 40 + k, 170) }; }

        static bool CbgSameColors(Color[] a, Color[] b)
        {
            if (a == null || b == null || a.Length < 4 || b.Length < 4) return false;
            for (int i = 0; i < 4; i++) if (a[i] != b[i]) return false;
            return true;
        }

        static Pregnancy CbgPregnant(SimDescription mom, bool designed, CASAgeGenderFlags gender, Color[] hair)
        {
            Pregnancy p = new Pregnancy();
            if (designed)
            {
                Pregnancy.BabyCustomizeData c = new Pregnancy.BabyCustomizeData();
                c.IsBabyCustomized = true; c.Gender = gender; c.HairColor = hair; c.EyeColorPreset = CbgEyePreset(mom);
                c.CurrentTraits = Sims3.UI.Responder.Instance.CustomizeBabyDNAModel.GetRandomTraits();
                p.SetCustomizedBabydata(c);
            }
            mom.Pregnancy = p;
            return p;
        }

        // Opens the window for that Sim and accepts at once. boyLit = the boy button is the selected one.
        static void CbgOpenAccept(SimDescription mom, out bool boyLit)
        {
            Type t = typeof(CustomizeBabyDNAUI);
            CustomizeBabyDNAUI w = new CustomizeBabyDNAUI(mom.SimDescriptionId);
            try
            {
                if (w.ModalDialogWindow == null) throw new McpException("setup: the window did not load");
                w.NeedToBePregnant = true;
                ((CbgRunFn)CbgBind(typeof(CbgRunFn), w, t, "Init"))();
                Sims3.UI.Button boy = w.ModalDialogWindow.GetChildByID(266943763u, true) as Sims3.UI.Button;
                boyLit = boy != null && boy.Selected;
                Sims3.UI.Responder.Instance.CustomizeBabyDNAModel.SetCustomizedBabyData((CASAgeGenderFlags)CbgField(t, "mGender").GetValue(w), (Color[])CbgField(t, "mHairColor").GetValue(w),
                    (CASPartPreset)CbgField(t, "mEyePartPreset").GetValue(w), (List<Sims3.UI.ITraitEntryInfo>)CbgField(t, "mCurrentTraits").GetValue(w));
            }
            finally { w.Dispose(); }
        }

        static string CbgSex()
        {
            SimDescription mom = CbgOne(CASAgeGenderFlags.Female);
            Pregnancy was = mom.Pregnancy;
            try
            {
                bool lit, litGirl;
                Pregnancy p = CbgPregnant(mom, true, CASAgeGenderFlags.Male, CbgColors(0));
                CbgOpenAccept(mom, out lit);
                CASAgeGenderFlags boy = p.GetCustomizedBabyGender();
                p = CbgPregnant(mom, true, CASAgeGenderFlags.Female, CbgColors(0));
                CbgOpenAccept(mom, out litGirl);
                CASAgeGenderFlags girl = p.GetCustomizedBabyGender();
                return CbgLine("babydnasex", "a boy opened again and accepted: boy button lit " + lit + ", stored " + boy + "; a girl: boy button lit " + litGirl + ", stored " + girl,
                    lit && !litGirl && girl == CASAgeGenderFlags.Female, boy == CASAgeGenderFlags.Female, boy == CASAgeGenderFlags.Male);
            }
            finally { mom.Pregnancy = was; Sims3.UI.Responder.Instance.CustomizeBabyDNAModel.RefreshSelection(); }
        }

        static string CbgHair()
        {
            SimDescription mom = CbgOne(CASAgeGenderFlags.Female);
            Pregnancy was = mom.Pregnancy;
            ICustomizeBabyDNAModel model = Sims3.UI.Responder.Instance.CustomizeBabyDNAModel;
            try
            {
                bool lit;
                Color[] last = CbgColors(0), own = CbgColors(5), got = new Color[4], kept = new Color[4];
                // The baby before this one got a colour of its own from the big colour picker.
                model.SetUpAdvancedHairColor(new List<Color>(last));
                Pregnancy p = CbgPregnant(mom, false, CASAgeGenderFlags.Female, null);
                CbgOpenAccept(mom, out lit);
                bool stored = p.IsBabyCustomized();
                p.GetCustomizedBabyHairColor(ref got);
                // Control: a baby with a colour of its own keeps it when its window is opened again.
                model.SetUpAdvancedHairColor(new List<Color>(own));
                p = CbgPregnant(mom, true, CASAgeGenderFlags.Female, own);
                CbgOpenAccept(mom, out lit);
                p.GetCustomizedBabyHairColor(ref kept);
                bool old = CbgSameColors(got, last);
                return CbgLine("babydnahair", "next baby accepted without a colour choice: stored " + stored + ", has the last baby's colour " + old + "; own colour kept on opening again " + CbgSameColors(kept, own),
                    stored && CbgSameColors(kept, own), old, !old);
            }
            finally { mom.Pregnancy = was; model.RefreshSelection(); }
        }

        // ---- test: EA's own test of the hospital order, with the world counted as the future for the call --------------------------------------------
        static string CbgOffer()
        {
            SimDescription mom = CbgOne(CASAgeGenderFlags.Female);
            Pregnancy was = mom.Pregnancy;
            WorldName world = GameUtils.CheatOverrideCurrentWorld;
            CbgTestFn test = (CbgTestFn)CbgBind(typeof(CbgTestFn), new Hospital.CustomizeBabyDNA.Definition(), typeof(Hospital.CustomizeBabyDNA.Definition), "Test");
            GreyedOutTooltipCallback tip = null;
            try
            {
                bool home = test(mom.CreatedSim, null, false, ref tip);
                GameUtils.CheatOverrideCurrentWorld = WorldName.FutureWorld;
                bool without = test(mom.CreatedSim, null, false, ref tip);
                mom.Pregnancy = new Pregnancy();
                bool with = test(mom.CreatedSim, null, false, ref tip);
                return CbgLine("babydnatest", "offered in the future world without a pregnancy " + without + ", with one " + with + ", in this world " + home, with && !home, without, !without);
            }
            finally { GameUtils.CheatOverrideCurrentWorld = world; mom.Pregnancy = was; }
        }

        // ---- eyes: EA's eye colour for a baby of two townies, first without grandparents, then with two who are not loaded ----------------------------
        static string CbgEyesOf(SimDescription[] parents, int seed)
        {
            SimBuilder b = new SimBuilder();
            try
            {
                b.Age = CASAgeGenderFlags.Child; b.Gender = CASAgeGenderFlags.Female; b.Species = CASAgeGenderFlags.Human;
                Genetics.InheritEyeColor(b, parents, new Random(seed));
                List<CASPart> worn = b.GetWornParts(BodyTypes.EyeColor);
                return worn.Count == 0 ? "" : worn[0].Key + "|" + b.GetDesignPresetString(worn[0]);
            }
            finally { b.Dispose(); }
        }

        static string CbgEyes()
        {
            SimDescription[] parents = { CbgOne(CASAgeGenderFlags.Female), CbgOne(CASAgeGenderFlags.Male) };
            FieldInfo up = CbgField(typeof(Genealogy), "mNaturalParents"), grand = CbgField(typeof(Genetics), "kEyeColorChooseGrandparentChance"), mutate = CbgField(typeof(Genetics), "kMutateEyeColorChance");
            object up0 = up.GetValue(parents[0].Genealogy), up1 = up.GetValue(parents[1].Genealogy), g0 = grand.GetValue(null), m0 = mutate.GetValue(null);
            ConstructorInfo make = typeof(Genealogy).GetConstructor(kCbgAll, null, new Type[] { typeof(string) }, null);
            if (make == null) throw new McpException("setup: no constructor of Genealogy with a name");
            try
            {
                grand.SetValue(null, 100f); mutate.SetValue(null, 0f);  // always a grandparent if there is one, never a new colour: for this call only
                up.SetValue(parents[0].Genealogy, new List<Genealogy>()); up.SetValue(parents[1].Genealogy, new List<Genealogy>());
                List<string> family = new List<string>();
                bool ok = true;
                for (int i = 0; i < kCbgEyeRolls; i++) { string e = CbgEyesOf(parents, i); if (e == "") ok = false; else if (!family.Contains(e)) family.Add(e); }
                foreach (SimDescription p in parents)
                {
                    List<Genealogy> l = new List<Genealogy>();
                    l.Add((Genealogy)make.Invoke(new object[] { "test" }));
                    if (l[0].SimDescription != null) throw new McpException("setup: the test grandparent is loaded");
                    up.SetValue(p.Genealogy, l);
                }
                int strange = 0;
                for (int i = 0; i < kCbgEyeRolls; i++) if (!family.Contains(CbgEyesOf(parents, i))) strange++;
                return CbgLine("eyesnotloaded", kCbgEyeRolls + " babies with grandparents who are not loaded: eyes of nobody in the family " + strange + "; parents' eye colours " + family.Count,
                    ok && (family.Count == 1 || family.Count == 2), strange > 0, strange == 0);
            }
            finally
            {
                up.SetValue(parents[0].Genealogy, up0); up.SetValue(parents[1].Genealogy, up1);
                grand.SetValue(null, g0); mutate.SetValue(null, m0);
            }
        }

        // ---- face: the genetics screen's child with the same dice several times; a birth's face with the same dice is the control ---------------------
        static string CbgBlendText(Hashtable t)
        {
            List<string> l = new List<string>();
            foreach (DictionaryEntry e in t) l.Add(e.Key + "=" + e.Value);
            l.Sort(StringComparer.Ordinal);
            return string.Join(";", l.ToArray());
        }

        static int CbgBirthFaces(SimDescription[] parents)
        {
            List<string> seen = new List<string>();
            for (int seed = 1; seed <= kCbgSeeds; seed++)
            {
                List<string> faces = new List<string>();
                for (int i = 0; i < 2 * kCbgSame; i++)
                {
                    SimBuilder b = new SimBuilder();
                    try
                    {
                        b.Age = CASAgeGenderFlags.Child; b.Gender = CASAgeGenderFlags.Female; b.Species = CASAgeGenderFlags.Human;
                        Genetics.InheritFacialBlends(b, parents, new Random(seed));
                        string f = CbgBlendText(b.GetFacialBlends());
                        if (!faces.Contains(f)) faces.Add(f);
                    }
                    finally { b.Dispose(); }
                }
                if (faces.Count > seen.Count) seen = faces;
            }
            return seen.Count;
        }

        static string CbgFace()
        {
            // A couple whose faces differ in several regions: a birth with the same dice then gives several faces.
            List<SimDescription> women = CbgAdults(CASAgeGenderFlags.Female), men = CbgAdults(CASAgeGenderFlags.Male);
            SimDescription[] pair = null;
            int births = 0;
            for (int i = 0; i < kCbgPairs && i < women.Count && i < men.Count && births < 3; i++)
            {
                SimDescription[] p = { women[i], men[i] };
                int n = CbgBirthFaces(p);
                if (n > births) { births = n; pair = p; }
            }
            if (pair == null || births < 2) throw new McpException("setup: no couple of townies with different faces");
            int most = 0;
            List<string> all = new List<string>();
            for (int seed = 1; seed <= kCbgSeeds; seed++)
            {
                List<string> faces = new List<string>();
                for (int i = 0; i < kCbgSame; i++)
                {
                    List<SimDescription> made = new List<SimDescription>();
                    try
                    {
                        SimDescription c = (SimDescription)CbgModel().MakeDescendant(pair[1], pair[0], CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, 0.5f, new Random(seed), false, false, false);
                        if (c == null) throw new McpException("setup: the game made no child");
                        made.Add(c);
                        Hashtable t = new Hashtable();
                        foreach (SimOutfit.BlendInfo b in c.GetOutfit(OutfitCategories.Everyday, 0).Blends) t[b.key] = b.amount;
                        string f = CbgBlendText(t);
                        if (!faces.Contains(f)) faces.Add(f);
                        if (!all.Contains(f)) all.Add(f);
                    }
                    finally { CbgDrop(made); }
                }
                if (faces.Count > most) most = faces.Count;
            }
            int again = CbgBirthFaces(pair);
            return CbgLine("genesseed", "genetics screen, " + kCbgSame + " children from the same dice: different faces up to " + most + "; faces over " + kCbgSeeds + " dice " + all.Count
                + "; a birth in play, same dice " + 2 * kCbgSame + " times: faces before " + births + ", after " + again, all.Count > 1 && again > 1, most > 1, most == 1);
        }
    }
}

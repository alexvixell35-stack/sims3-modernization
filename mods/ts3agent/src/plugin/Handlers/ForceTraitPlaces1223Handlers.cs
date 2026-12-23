using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.Store.Objects;
using Sims3.UI;
using Quality = Sims3.Gameplay.Objects.Quality;

namespace Ts3Agent
{
    // Forced repros for docs/12351, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceTraitPlaces1223()
        {
            Dispatcher.Register("suavesellershops_force", TplfSuave);
            Dispatcher.Register("botsellertraits_force", TplfBot);
            Dispatcher.Register("storeoventraits_force", TplfBurn);
            Dispatcher.Register("storeovenquality_force", TplfMealBetter);
        }

        const BindingFlags kTplfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool TplfCond();
        delegate bool TplfWant(Sim s);
        delegate void TplfBack();

        static IEnumerator<string> sTplfRun;
        static string sTplfSwitch, sTplfState, sTplfError, sTplfWhat;
        static bool sTplfDone, sTplfBug, sTplfGood;
        static int[] sTplfBase;
        static int sTplfWould, sTplfFixed;
        static readonly List<TplfBack> sTplfBack = new List<TplfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sTplfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object TplfSuave(Args a)
        {
            RequireLive();
            return TplfOp(a, "suavesellershops");
        }

        static object TplfBot(Args a)
        {
            RequireLive();
            return TplfOp(a, "botsellertraits");
        }

        static object TplfBurn(Args a)
        {
            RequireLive();
            return TplfOp(a, "storeoventraits");
        }

        static object TplfMealBetter(Args a)
        {
            RequireLive();
            return TplfOp(a, "storeovenquality");
        }

        static object TplfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = TplfUndo(); return r; }
            if (op == "start")
            {
                TplfUndo();
                sTplfSwitch = sw;
                sTplfRun = TplfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sTplfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sTplfRun != null)
                {
                    try
                    {
                        if (sTplfRun.MoveNext()) sTplfState = sTplfRun.Current;
                        else { sTplfRun = null; sTplfDone = true; sTplfState = "done"; }
                    }
                    catch (Exception e) { sTplfRun = null; sTplfError = sTplfState + ": " + e.Message; }
                }
                r["done"] = sTplfDone; r["state"] = sTplfState;
                if (sTplfError != null) r["error"] = sTplfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sTplfDone) throw new McpException(sw + "_force: the run is not finished: " + (sTplfError ?? sTplfState));
            string verdict = sTplfBug && !sTplfGood && sTplfWould > 0 && sTplfFixed == 0 ? "BROKEN" : sTplfGood && !sTplfBug && sTplfFixed > 0 && sTplfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sTplfWhat + "; controls ok; would " + sTplfWould + ", fixed " + sTplfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> TplfRunOf(string sw)
        {
            switch (sw)
            {
                case "suavesellershops": return TplfSuaveRun();
                case "botsellertraits": return TplfBotRun();
                case "storeoventraits": return TplfBurnRun();
                default: return TplfQualityRun();
            }
        }

        static int TplfUndo()
        {
            int n = sTplfBack.Count;
            sTplfRun = null; sTplfSwitch = null; sTplfState = null; sTplfError = null; sTplfWhat = null; sTplfBase = null;
            sTplfDone = sTplfBug = sTplfGood = false; sTplfWould = sTplfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sTplfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("trait places undo: " + e.Message); }
            sTplfBack.Clear();
            FrspBack();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] TplfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 118032) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void TplfMark() { sTplfBase = (int[])TplfCounters().Clone(); }

        static int TplfMoved(int which)
        {
            string sw = sTplfSwitch;
            int slot = (sw == "suavesellershops" ? 118021 : sw == "botsellertraits" ? 118024 : sw == "storeoventraits" ? 118027 : 118030) + which;
            return TplfCounters()[slot] - sTplfBase[slot];
        }

        // The end of a part of the case under test: its counters are added up, and no errors.
        static void TplfTake()
        {
            sTplfWould += TplfMoved(0); sTplfFixed += TplfMoved(1);
            if (TplfMoved(2) != 0) throw new McpException("errors counted: " + TplfMoved(2));
        }

        static void TplfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (TplfMoved(0) != 0 || TplfMoved(1) != 0 || TplfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static object TplfGet(object o, Type t, string f) { return t.GetField(f, kTplfAll).GetValue(o); }

        static IEnumerable<string> TplfUntil(string what, float minutes, TplfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance TplfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim TplfPick(TplfWant want)
        {
            if (sTplfPicked.Count == 0) sTplfBack.Add(delegate { sTplfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sTplfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sTplfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sTplfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    me.SetPosition(was);
                });
                return me;
            }
            throw new McpException("no idle grown-up resident left");
        }

        static void TplfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static void TplfFunds(Sim s, int money)
        {
            Household h = s.Household;
            int was = h.FamilyFunds;
            h.SetFamilyFunds(money);
            sTplfBack.Add(delegate { h.SetFamilyFunds(was); });
        }

        static void TplfSet(object o, Type t, string f, object v) { t.GetField(f, kTplfAll).SetValue(o, v); }

        // ---- a piece of EA's code run by the Sim himself: it may wait (walk, carry)

        class TplfDo : Interaction<Sim, GameObject>
        {
            [DoesntRequireTuning]
            public class Definition : InteractionDefinition<Sim, GameObject, TplfDo>
            {
                protected override bool Test(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, GameObject target, InteractionObjectPair iop) { return "trait places test"; }
            }

            public TplfBack What;
            public string Error;
            public bool Done;

            protected override bool Run()
            {
                try { What(); }
                catch (ResetException) { Error = "the Sim was reset"; throw; }
                catch (Exception e) { Error = e.GetType().Name + ": " + e.Message; }
                finally { Done = true; }
                return Error == null;
            }
        }

        static IEnumerable<string> TplfAs(string what, Sim s, GameObject at, TplfBack act)
        {
            TplfDo i = (TplfDo)TplfOrder(new TplfDo.Definition(), at, s);
            i.What = act;
            foreach (string w in TplfUntil(what, 120f, delegate { return i.Done; })) yield return w;
            if (i.Error != null) throw new McpException(i.Error);
        }

        static Recipe TplfMeal()
        {
            foreach (string n in new string[] { "Waffles", "MacAndCheese", "GrilledCheese", "Pancakes", "Spaghetti" })
            {
                Recipe r;
                if (Recipe.NameToRecipeHash.TryGetValue(n, out r) && r != null) return r;
            }
            throw new McpException("setup: none of the base game meals is there");
        }

        static void TplfNeed(bool ok, string what) { if (!ok) throw new McpException("setup: " + what); }

        // The Store and pack objects of these tests are EA's classes on the body of the base game's xylophone (its key in the pack). Undo takes them away.
        static T TplfBody<T>(Lot lot) where T : GameObject
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), typeof(T).FullName, null) as GameObject;
            if (o != null) sTplfBack.Add(delegate { TplfDestroy(o); });
            T made = o as T;
            TplfNeed(made != null, "the game makes no object with the class " + typeof(T).Name);
            if (lot == null) return made;  // asked for its prices only: it never enters the world
            FrspPlace(made, lot.EntryPoint(), true);
            made.AddToWorld();
            return made;
        }

        static bool TplfHas(Sim s, params TraitNames[] any)
        {
            foreach (TraitNames t in any) if (s.TraitManager.HasElement(t)) return true;
            return false;
        }

        // Hidden or not, as EA's own group of the trait asks (AddElement refuses the other way). When it does not fit beside his own, one of his
        // own makes room until undo.
        static void TplfGive(Sim s, TraitNames t)
        {
            TraitManager m = s.TraitManager;
            if (m.AddHiddenElement(t) || m.AddElement(t)) return;
            Trait other;
            if (!m.IsConflictingTrait(t, out other) || other == null)
            {
                other = null;
                foreach (Trait x in m.List) if (!x.IsReward && x.CasGroup != Sims3.UI.CAS.TraitGroup.None) other = x;
            }
            if (other == null) return;
            TraitNames own = other.Guid;
            m.RemoveElement(own);
            sTplfBack.Add(delegate { if (!s.HasBeenDestroyed && !s.TraitManager.HasElement(own) && !s.TraitManager.AddElement(own)) s.TraitManager.AddHiddenElement(own); });
            if (!m.AddHiddenElement(t)) m.AddElement(t);
        }

        static void TplfTrait(Sim s, TraitNames t)
        {
            TplfGive(s, t);
            sTplfBack.Add(delegate { if (!s.HasBeenDestroyed && s.TraitManager.HasElement(t)) s.TraitManager.RemoveElement(t); });
            TplfNeed(s.TraitManager.HasElement(t), "the trait " + t + " was refused");
        }

        static T TplfCall<T>(object of, Type t, string method) where T : class { return Delegate.CreateDelegate(typeof(T), of, t.GetMethod(method, kTplfAll)) as T; }  // bind-ok

        // ---- suavesellershops: the merchants' own selling lists, before and after the Sim gets the trait; then one thing is sold

        class TplfWare
        {
            public GameObject Thing;
            public string Name;
            public int Shop;  // 0 books, 1 comics, 2 relics, 3 nectar
            public int Ask;  // what the relic merchant asks for the kind; 0: he does not sell it
            public int Ea, Now;
            public SellableUIItem Entry;
        }

        static TplfWare TplfGive(Sim s, List<TplfWare> to, int shop, string name, IGameObject made)
        {
            GameObject o = made as GameObject;
            TplfNeed(o != null && !(o is FailureObject), "the game does not make: " + name);
            sTplfBack.Add(delegate
            {
                if (o.HasBeenDestroyed) return;
                if (!s.HasBeenDestroyed && s.Inventory.Contains(o)) s.Inventory.TryToRemove(o);
                o.Destroy();
            });
            TplfNeed(s.Inventory.TryToAddTemporary(o) && !o.HasBeenDestroyed && s.Inventory.Contains(o), "the inventory refused: " + name);
            TplfWare w = new TplfWare();
            w.Thing = o; w.Name = name; w.Shop = shop;
            to.Add(w);
            return w;
        }

        // Every ware's price in the list of its merchant, as the selling window gets it.
        static void TplfPrices(Sim s, List<TplfWare> wares, ShoppingRegister[] at, bool first)
        {
            for (int shop = 0; shop < 4; shop++)
            {
                if (!wares.Exists(delegate (TplfWare w) { return w.Shop == shop; })) continue;
                List<ISellableUIItem> list = shop == 0 ? Bookstore.CreateSellableUIItemList(s) : at[shop].CreateSellableObjectsList(s);
                foreach (TplfWare w in wares)
                {
                    if (w.Shop != shop) continue;
                    w.Entry = list.Find(delegate (ISellableUIItem i) { return i.ItemRef == w.Thing.ObjectId; }) as SellableUIItem;
                    TplfNeed(w.Entry != null, "not in the merchant's list: " + w.Name);
                    w.Now = w.Entry.ActualPrice;
                    if (first) w.Ea = w.Now;
                }
            }
        }

        static bool TplfAsBefore(List<TplfWare> wares) { return !wares.Exists(delegate (TplfWare w) { return w.Now != w.Ea; }); }

        static BookGeneral TplfBook()
        {
            BookGeneralData best = null;
            foreach (BookGeneralData d in BookData.BookGeneralDataList.Values) if (d != null && (best == null || d.Value > best.Value)) best = d;
            TplfNeed(best != null && best.Value >= 50, "no book worth 50 is there");
            return BookGeneral.CreateOutOfWorld(best);
        }

        static IEnumerable<string> TplfSuaveRun()
        {
            TplfWant plain = delegate (Sim s) { return !TplfHas(s, TraitNames.SuaveSeller, TraitNames.Haggler); };
            Sim a = TplfPick(plain), b = TplfPick(plain);
            yield return "two residents are picked";
            ShoppingRegister[] at = { null, TplfBody<HobbyShopRegister>(null), TplfBody<RelicStoreRegister>(null), TplfBody<NectarRegister>(null) };
            List<TplfWare> mine = new List<TplfWare>(), his = new List<TplfWare>();
            TplfWare own = TplfGive(a, mine, 0, "own book", TplfBook()), bought = TplfGive(a, mine, 0, "bought book", TplfBook());
            bought.Thing.InitialStoreDepreciation(bought.Thing.Cost);
            TplfGive(b, his, 0, "own book", TplfBook());
            foreach (BookComicData d in BookData.BookComicDataList.Values)
                if (d != null && d.Value >= 10) { TplfGive(a, mine, 1, "own comic", BookComic.CreateOutOfWorld(d)); break; }
            NectarBottleObjectInitParams bottle = new NectarBottleObjectInitParams(1u, "test", new List<NectarMaker.IngredientNameCount>(), "", 0, 50f, 80f, null, false);
            TplfGive(a, mine, 3, "own nectar", GlobalFunctions.CreateObjectOutOfWorld("NectarBottle", null, bottle));
            Gem cut = RockGemMetalBase.Make(RockGemMetal.Ruby, false) as Gem;
            TplfNeed(cut != null && RockGemMetalBase.sCutData.Count > 0, "no gem or no cut");
            cut.CutGem(RockGemMetalBase.sCutData[0].CutName);
            TplfGive(a, mine, 2, "cut gem", cut);
            TplfWare raw = TplfGive(a, mine, 2, "uncut gem", RockGemMetalBase.Make(RockGemMetal.Ruby, false));
            TplfGive(b, his, 2, "uncut gem", RockGemMetalBase.Make(RockGemMetal.Ruby, false));

            // The relic merchant's goods get a ruby that is a little cheaper than this one, so that our limit has something to do.
            List<RelicRegisterData> goods = (List<RelicRegisterData>)TplfGet(null, typeof(RelicStoreRegister), "sRelicRegisterData");
            RelicRegisterData ruby = new RelicRegisterData();
            ruby.RelicType = RelicRegisterDataTypes.GemMetal; ruby.GemMetalType = RockGemMetal.Ruby; ruby.Value = Math.Max(1, raw.Thing.Value * 95 / 100);
            goods.Add(ruby);
            sTplfBack.Add(delegate { goods.Remove(ruby); });
            int least = ruby.Value;
            foreach (RelicRegisterData d in goods) if (d.RelicType == RelicRegisterDataTypes.GemMetal && d.GemMetalType == RockGemMetal.Ruby && d.Value > 0) least = Math.Min(least, d.Value);
            raw.Ask = (int)(least * (1f + at[2].PercentModifier / 100f));

            TplfMark();
            TplfPrices(a, mine, at, true);
            TplfPrices(b, his, at, true);
            TplfControl("without the trait every price is EA's", !mine.Exists(delegate (TplfWare w) { return w.Ea <= 0; }));
            TplfNeed(bought.Ea < bought.Thing.PurchasedPrice, "a bought book does not lose value here");
            TplfTrait(a, TraitNames.SuaveSeller);
            TplfPrices(b, his, at, false);
            TplfControl("the other Sim's prices stay EA's", TplfAsBefore(his));

            TplfMark();
            TplfPrices(a, mine, at, false);
            Household h = Household.ActiveHousehold;
            TplfNeed(h != null && Sim.ActiveActor != null, "nobody is played");  // EA pays the played household
            int funds = h.FamilyFunds;
            h.SetFamilyFunds(1000);
            sTplfBack.Add(delegate { h.SetFamilyFunds(funds); });
            own.Entry.SellItem(a);
            int paid = h.FamilyFunds - 1000;
            TplfTake();

            float f = TraitTuning.SuaveSellerSellMultiplierStore;
            int full = 0, held = 0, wrong = 0;
            string list = "";
            foreach (TplfWare w in mine)
            {
                int more = w.Ea + Math.Max(1, (int)(w.Ea * (f - 1f))), most = w.Ask > 0 ? w.Ask : w.Shop != 2 && w.Ea < w.Thing.PurchasedPrice ? w.Thing.PurchasedPrice : more;
                int want = Math.Min(more, Math.Max(w.Ea, most));
                if (Math.Abs(w.Now - want) > (w.Ask > 0 ? 1 : 0)) wrong++;  // the merchant's own rounding of his price
                else if (want == more) full++;
                else held++;
                list += (list.Length == 0 ? "" : ", ") + w.Name + " " + w.Ea + " -> " + w.Now + (want < more ? " (limit " + most + ", full bonus " + more + ")" : "");
            }
            bool same = TplfAsBefore(mine);
            a.TraitManager.RemoveElement(TraitNames.SuaveSeller);
            mine.Remove(own);
            TplfMark();
            TplfPrices(a, mine, at, false);
            TplfControl("without the trait EA's prices are back", TplfAsBefore(mine));
            sTplfWhat = list + "; right with the full bonus " + full + ", held by our limit " + held + ", others " + wrong + "; own book sold for " + paid + ", listed " + own.Now;
            sTplfBug = same && paid == own.Ea;
            sTplfGood = wrong == 0 && held == 2 && full >= 3 && paid == own.Now && own.Now > own.Ea;
        }

        // ---- botsellertraits: EA's value of a bot on the pedestal. Another member of the family stands for the bot: only his chips are read.

        delegate int TplfBotValue(Sim bot);

        static Sim TplfOther(Sim s) { return s.Household.Sims.Find(delegate (Sim x) { return x != null && x != s && !x.HasBeenDestroyed && x.SimDescription.TraitChipManager == null; }); }

        static int TplfAsk(ServoBotPedestal at, TplfBotValue value, Sim seller, Sim bot)
        {
            at.AddToUseList(seller);
            try { return value(bot); }
            finally { at.RemoveFromUseList(seller); }
        }

        static IEnumerable<string> TplfBotRun()
        {
            TplfWant plain = delegate (Sim s) { return !TplfHas(s, TraitNames.SuaveSeller, TraitNames.BornSalesman) && !s.BuffManager.HasElement(BuffNames.HonoredRoboticist) && s.SimDescription.OccupationAsSkillBasedCareer == null; };
            Sim stranger = TplfPick(plain), a = TplfPick(delegate (Sim s) { return plain(s) && TplfOther(s) != null; }), bot = TplfOther(a);
            yield return "the family is picked";
            ServoBotPedestal at = TplfBody<ServoBotPedestal>(null);
            TplfBotValue value = (TplfBotValue)Delegate.CreateDelegate(typeof(TplfBotValue), at, typeof(ServoBotPedestal).GetMethod("GetServoBotValue", kTplfAll, null, new Type[] { typeof(Sim) }, null));  // bind-ok
            SimDescription d = bot.SimDescription;
            sTplfBack.Add(delegate { d.TraitChipManager = null; });
            d.TraitChipManager = new TraitChipManager(d);
            TplfTrait(stranger, TraitNames.SuaveSeller);
            TplfMark();
            int ea = TplfAsk(at, value, a, bot);
            TplfNeed(ea > 0, "EA's value of the bot is 0");
            TplfControl("a seller without the traits", true);
            TplfControl("a Suave Seller of another family", TplfAsk(at, value, stranger, bot) == ea);

            TplfTrait(a, TraitNames.SuaveSeller);
            TplfMark();
            int suave = TplfAsk(at, value, a, bot);
            TplfTrait(a, TraitNames.BornSalesman);
            int both = TplfAsk(at, value, a, bot);
            // Second case, our limit. EA pays a Bot Builder 35 % more; here the seller gets the moodlet with the same kind of extra, set to 35 %.
            int ask = Convert.ToInt32(ea * (float)TplfGet(null, typeof(ServoBotPedestal), "kBotShopMarkup")), capped;
            float extra = ParentOfRoboticsRecordData.kSellPriceMultiplier;
            a.BuffManager.AddElement(BuffNames.HonoredRoboticist, Origin.None);
            sTplfBack.Add(delegate { if (!a.HasBeenDestroyed) a.BuffManager.RemoveElement(BuffNames.HonoredRoboticist); });
            TplfNeed(a.BuffManager.HasElement(BuffNames.HonoredRoboticist), "the moodlet was refused");
            try
            {
                ParentOfRoboticsRecordData.kSellPriceMultiplier = 1.35f;  // the Bot Builder's shipped share, for this call only
                capped = TplfAsk(at, value, a, bot);
            }
            finally { ParentOfRoboticsRecordData.kSellPriceMultiplier = extra; }
            a.BuffManager.RemoveElement(BuffNames.HonoredRoboticist);
            int get = (int)(capped * 1.35f), free = (int)(both * 1.35f);
            TplfTake();
            d.TraitChipManager = null;  // nobody else has seen it: no wait since it was set
            float f = TraitTuning.SuaveSellerSellMultiplierConsignment, g = TraitTuning.BornSalesmanSellMultiplierConsignment;
            sTplfWhat = "EA's value " + ea + ", for a Suave Seller " + suave + " (factor " + f + "), for a Born Salesman too " + both + " (factor " + g + "); limit: with 35 % extra he gets " + get + " (without limit " + free + "), the pedestal asks " + ask;
            sTplfBug = suave == ea && both == ea && capped == ea;
            sTplfGood = suave == (int)(ea * f) && Math.Abs(both - ea * f * g) <= 1f && suave > ea && both > suave && free > ask && get <= ask && get >= ask - 2 && capped > ea;
        }

        // ---- storeoventraits, storeovenquality: EA's methods for the burn and for the finished dish, without the Store's animations

        delegate void TplfRoll(StateMachineClient smc);
        delegate void TplfVoid();
        delegate Quality TplfSkill(Sim cook);
        delegate bool TplfOvenFood(Sim cook, WoodFireOven.WOFoodInfo food);
        delegate bool TplfGrillFood(Sim cook, TeppanyakiGrill.TGFoodInfo food);

        class TplfDish { public bool Burnt; public Quality Before, After; }

        static readonly List<ServingContainer> sTplfDishes = new List<ServingContainer>();

        static GameObject[] TplfKitchen(Sim a)
        {
            sTplfBack.Add(delegate { foreach (ServingContainer d in sTplfDishes) TplfDestroy(d); sTplfDishes.Clear(); });
            WoodFireOven oven = TplfBody<WoodFireOven>(a.LotHome);
            TeppanyakiGrill grill = TplfBody<TeppanyakiGrill>(a.LotHome);
            if (grill.Cleanable == null) grill.AddComponent<CleanableComponent>(new object[] { new CleanableComponent.Tuning() });  // the toy's body has none; EA reads the dirt
            TplfNeed(grill.Cleanable != null, "the grill cannot get dirty");
            FrspStand(a, oven.Position);
            return new GameObject[] { oven, grill };
        }

        // The Sim himself runs it. chance: EA's roll with this percentage first (below 0: no roll, burnt as told).
        static TplfDish TplfMake(Sim a, GameObject at, float chance, bool burnt)
        {
            Type t = at.GetType();
            TplfDish r = new TplfDish();
            TplfSet(at, t, "mFoodWillBurn", false);
            TplfSet(at, t, "mFoodBurned", burnt);
            if (chance >= 0f)
            {
                StateMachineClient smc = StateMachineClient.Acquire(a, "solo_generic");
                TplfNeed(smc != null, "no state machine");
                object was = TplfGet(null, t, "kBurnFoodChance");
                try
                {
                    smc.SetActor("x", a);
                    TplfRoll roll = TplfCall<TplfRoll>(at, t, "CheckBurn");
                    TplfSet(null, t, "kBurnFoodChance", chance);
                    roll(smc);
                }
                finally { TplfSet(null, t, "kBurnFoodChance", was); smc.Dispose(); }
                TplfCall<TplfVoid>(at, t, "SetBurned")();
            }
            r.Before = TplfCall<TplfSkill>(at, t, "GetFoodQuality")(a);
            string meal = TplfMeal().Key;
            bool made = at is WoodFireOven
                ? TplfCall<TplfOvenFood>(at, t, "GetRecipeFood")(a, new WoodFireOven.WOFoodInfo(WoodFireOven.WOBaseFoodType.WOPizza, WoodFireOven.WOFoodType.WOBreadCountry, meal, "Default", 0))
                : TplfCall<TplfGrillFood>(at, t, "GetRecipeFood")(a, new TeppanyakiGrill.TGFoodInfo(TeppanyakiGrill.TGFoodType.TGSalmon, meal, "Default"));
            ServingContainer dish = TplfGet(at, t, "mFoodContainer") as ServingContainer;
            if (dish != null) sTplfDishes.Add(dish);
            TplfNeed(made && dish != null && dish.CookingProcess != null, "no food came out");
            r.Burnt = dish.CookingProcess.FoodState == FoodCookState.Burnt;
            r.After = dish.CookingProcess.Quality;
            TplfSet(at, t, "mFoodContainer", null);
            TplfSet(at, t, "mFoodWillBurn", false);
            TplfSet(at, t, "mFoodBurned", false);
            if (a.CarryStateMachine != null) CarrySystem.ExitCarry(a);
            if (!dish.HasBeenDestroyed) { dish.UnParent(); dish.Destroy(); }
            return r;
        }

        static IEnumerable<string> TplfBurnRun()
        {
            Sim a = TplfPick(delegate (Sim s) { return !TplfHas(s, TraitNames.NaturalCook); });
            GameObject[] places = TplfKitchen(a);
            TplfDish d = null;
            TplfMark();
            foreach (GameObject p in places)
            {
                GameObject at = p;
                foreach (string w in TplfAs("control: a cook without the trait burns it at the " + at.GetType().Name, a, at, delegate { d = TplfMake(a, at, 100f, false); })) yield return w;
                TplfControl("without the trait the meal burns", d.Burnt);
            }
            TplfTrait(a, TraitNames.NaturalCook);
            foreach (GameObject p in places)
            {
                GameObject at = p;
                foreach (string w in TplfAs("control: nothing would burn at the " + at.GetType().Name, a, at, delegate { d = TplfMake(a, at, 0f, false); })) yield return w;
                TplfControl("no burn, nothing to take back", !d.Burnt);
            }
            TplfMark();
            int black = 0;
            string line = "";
            foreach (GameObject p in places)
            {
                GameObject at = p;
                foreach (string w in TplfAs("a Natural Cook at the " + at.GetType().Name, a, at, delegate { d = TplfMake(a, at, 100f, false); })) yield return w;
                if (d.Burnt) black++;
                line += (line.Length == 0 ? "" : ", ") + at.GetType().Name + (d.Burnt ? " burnt" : " fine");
            }
            TplfTake();
            sTplfWhat = "a Natural Cook, burn chance set to 100 for the call: " + line;
            sTplfBug = black == 2;
            sTplfGood = black == 0;
        }

        static IEnumerable<string> TplfQualityRun()
        {
            // A low skill, so that three steps up still have room.
            Sim a = TplfPick(delegate (Sim s) { return !TplfHas(s, TraitNames.NaturalCook, TraitNames.BornToCook, TraitNames.Perfectionist) && s.SkillManager.GetSkillLevel(SkillNames.Cooking) <= 1; });
            GameObject[] places = TplfKitchen(a);
            TplfDish d = null;
            TplfMark();
            foreach (GameObject p in places)
            {
                GameObject at = p;
                foreach (string w in TplfAs("control: a cook without the traits at the " + at.GetType().Name, a, at, delegate { d = TplfMake(a, at, -1f, false); })) yield return w;
                TplfControl("without the traits EA's quality", d.After == d.Before && !d.Burnt);
            }
            TplfTrait(a, TraitNames.BornToCook);
            foreach (string w in TplfAs("control: a burnt meal", a, places[0], delegate { d = TplfMake(a, places[0], -1f, true); })) yield return w;
            TplfControl("a burnt meal gets nothing", d.Burnt);

            // Natural Cook asks for Cooking 4 and an own roll; both are set aside until undo.
            string[] names = { "kNaturalCookTraitLevelToEnhanceFood", "kNaturalCookTraitChanceToPlayEnhanceAnimation" };
            foreach (string n in names)
            {
                string f = n;
                object was = TplfGet(null, typeof(TraitTuning), f);
                sTplfBack.Add(delegate { TplfSet(null, typeof(TraitTuning), f, was); });
            }
            TplfSet(null, typeof(TraitTuning), names[0], -1);
            TplfSet(null, typeof(TraitTuning), names[1], 1f);
            TplfMark();
            string line = "";
            int same = 0, right = 0;
            for (int k = 1; k <= 3; k++)
            {
                if (k == 2) TplfTrait(a, TraitNames.Perfectionist);
                if (k == 3) TplfTrait(a, TraitNames.NaturalCook);
                GameObject at = places[k == 2 ? 1 : 0];
                foreach (string w in TplfAs("a cook with " + k + " of the traits", a, at, delegate { d = TplfMake(a, at, -1f, false); })) yield return w;
                if (d.After == d.Before) same++;
                if ((int)d.After == (int)d.Before + k) right++;
                line += (k == 1 ? "Born To Cook at the oven " : k == 2 ? ", Perfectionist too at the grill " : ", Natural Cook too at the oven ") + d.Before + " -> " + d.After;
            }
            TplfTake();
            sTplfWhat = line;
            sTplfBug = same == 3;
            sTplfGood = right == 3;
        }
    }
}

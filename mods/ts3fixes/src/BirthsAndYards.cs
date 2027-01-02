using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // docs/2332:
    //   birthagain: NRaas Woohooer hands an empty list of babies to EA when a birth at home is broken off. EA then ends the pregnancy without a baby. The birth starts again a minute later, as in EA's own code.
    //   foreigndadtree: Woohooer unpacks a father from another world without his family tree. He gets the tree of his stored entry before the baby is made, as EA's own birth does it.
    //   sprinklergone: a Sim whose walk to the sprinkler is called off stays on its list of players, and everyone who plays later makes friends with them.
    //   horsetraining: the training of an Untrained horse is missing from what a town move or the library takes along.
    //   preycaught: a cat's Locate Prey also marked animals that are in a cage or a jar.
    //   rarejarfun: EA casts the rarity of an insect, a 64-bit hash, to int and always lands on "common".
    public static partial class Fixes
    {
        const BindingFlags kByAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const uint kByTraining = 0x7B2332A1;   // our key in the exported horse
        static readonly Type sByPlay = typeof(Sprinkler).GetNestedType("PlayWithSprinkler", kByAll);
        static readonly Type sByWatch = typeof(Terrarium).GetNestedType("Watch", kByAll);
        static readonly Type sByPrey = typeof(CatHuntingComponent.LocatePrey).GetNestedType("Definition", kByAll);
        static readonly FieldInfo sBySlots = typeof(Sprinkler).GetField("SimsUsingSlots", kByAll);
        static readonly FieldInfo sBySlot = sByPlay == null ? null : sByPlay.GetField("mPlaySlot", kByAll);
        static readonly FieldInfo sByFun = sByWatch == null ? null : sByWatch.GetField("kFunMultiplier", kByAll);
        static readonly FieldInfo sByChosen = sByPrey == null ? null : sByPrey.GetField("ChosenPreyType", kByAll);

        static void ApplyBirthsAndYards()
        {
            Patch(typeof(Pregnancy), "PregnancyComplete", new Type[] { typeof(List<Sim>), typeof(List<Sim>) }, typeof(ByBirthHook), "BornHook", "BornOrig");
            Patch(typeof(Pregnancy), "CreateNewborns", new Type[] { typeof(float), typeof(bool), typeof(bool) }, typeof(ByDadHook), "MakeHook", "MakeOrig");
            if (sByPlay == null || sBySlots == null || sBySlot == null) AppliedLog().Add("sprinklergone: not found: Sprinkler.SimsUsingSlots or PlayWithSprinkler.mPlaySlot");
            else
            {
                Patch(sByPlay, "Cleanup", Type.EmptyTypes, typeof(ByPlayEndHook), "EndHook", "EndOrig");
                Patch(typeof(Sprinkler), "UpdateLTR", Type.EmptyTypes, typeof(ByFriendsHook), "FriendsHook", "FriendsOrig");
            }
            Patch(typeof(HorseManager), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(ByHorseOutHook), "OutHook", "OutOrig");
            Patch(typeof(HorseManager), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(ByHorseInHook), "InHook", "InOrig");
            if (sByChosen == null) AppliedLog().Add("preycaught: not found: LocatePrey.Definition.ChosenPreyType");
            else Patch(typeof(CatHuntingComponent.LocatePrey), "Run", Type.EmptyTypes, typeof(ByPreyHook), "LocateHook", "LocateOrig");
            if (sByWatch == null || sByFun == null) AppliedLog().Add("rarejarfun: not found: Terrarium.Watch.kFunMultiplier");
            else Patch(sByWatch, "SimLikesInsect", Type.EmptyTypes, typeof(ByJarHook), "LikesHook", "LikesOrig");
        }

        public class ByBirthHook : Pregnancy
        {
            public void BornHook(List<Sim> newborns, List<Sim> followers)
            {
                // EA always makes at least one baby. A man's birth is ended by the mod itself.
                if (ShortcutOn("birthagain") && (newborns == null || newborns.Count == 0) && mMom != null && !mMom.HasBeenDestroyed && mMom.IsHuman && mMom.IsFemale && ReferenceEquals(mMom.SimDescription.Pregnancy, this))
                {
                    mMom.AddAlarm(1f, TimeUnit.Minutes, HaveTheBaby, "Re-have the baby.", AlarmType.AlwaysPersisted);
                    return;
                }
                BornOrig(newborns, followers);
            }
            public void BornOrig(List<Sim> newborns, List<Sim> followers) { }
        }

        public class ByDadHook : Pregnancy
        {
            public List<Sim> MakeHook(float bonusMoodPoints, bool interactive, bool homeBirth)
            {
                if (ShortcutOn("foreigndadtree"))
                {
                    try { ByDadTree(DadDescriptionId); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { DiagLine("foreigndadtree: " + e.GetType().Name + " " + e.Message); }
                }
                return MakeOrig(bonusMoodPoints, interactive, homeBirth);
            }
            public List<Sim> MakeOrig(float bonusMoodPoints, bool interactive, bool homeBirth) { return null; }
        }

        static void ByDadTree(ulong id)
        {
            if (GameStates.IsTravelling) return;
            SimDescription dad = SimDescription.Find(id);
            if (dad == null || dad.CreatedSim != null || dad.Household == null || dad.Household != Household.TouristHousehold) return;
            MiniSimDescription stored = MiniSimDescription.Find(id);
            if (stored == null || stored.Genealogy == null || ReferenceEquals(stored.Genealogy, dad.Genealogy)) return;
            if (dad.Genealogy != null && dad.Genealogy.HasAnyGenealogyRelations()) return;
            dad.CASGenealogy = stored.CASGenealogy;
            dad.Genealogy.SetSimDescription(dad);
        }

        public class ByPlayEndHook
        {
            public void EndHook()
            {
                try { EndOrig(); }
                finally { if (ShortcutOn("sprinklergone")) ByLeave((InteractionInstance)(object)this); }
            }
            public void EndOrig() { }
        }

        // only the place of this order: the same Sim may have a second one in the queue
        static void ByLeave(InteractionInstance i)
        {
            Sprinkler s = i.Target as Sprinkler;
            Sim[] players = s == null ? null : sBySlots.GetValue(s) as Sim[];
            if (players == null) return;
            int n = s.GetIndex((Slot)sBySlot.GetValue(i));
            if (n < 0 || n >= players.Length || players[n] == null || players[n] != i.InstanceActor) return;
            players[n] = null;
            s.TryStopLTRAlarm();
        }

        public class ByFriendsHook
        {
            public void FriendsHook()
            {
                Sprinkler s = (Sprinkler)(object)this;
                if (ShortcutOn("sprinklergone") && ByDropGone(s) && s.TryStopLTRAlarm()) return;
                FriendsOrig();
            }
            public void FriendsOrig() { }
        }

        // names left over in older saves
        static bool ByDropGone(Sprinkler s)
        {
            Sim[] players = sBySlots.GetValue(s) as Sim[];
            bool any = false;
            for (int n = 0; players != null && n < players.Length; n++)
            {
                Sim p = players[n];
                if (p == null) continue;
                InteractionInstance i = p.HasBeenDestroyed ? null : p.CurrentInteraction;
                if (i != null && i.Target == s && sByPlay.IsInstanceOfType(i)) continue;
                players[n] = null;
                any = true;
            }
            return any;
        }

        public class ByHorseOutHook
        {
            public bool OutHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer)
            {
                bool done = OutOrig(keys, ids, writer);
                HorseManager h = (HorseManager)(object)this;
                if (ShortcutOn("horsetraining") && h.UntrainedHorseTrainingPoints > 0f) writer.WriteFloat(kByTraining, h.UntrainedHorseTrainingPoints);
                return done;
            }
            public bool OutOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer) { return false; }
        }

        public class ByHorseInHook
        {
            public bool InHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader)
            {
                bool done = InOrig(keys, ids, reader);
                float points;
                if (ShortcutOn("horsetraining") && reader.ReadFloat(kByTraining, out points, 0f) && points > 0f) ((HorseManager)(object)this).UntrainedHorseTrainingPoints = points;
                return done;
            }
            public bool InOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { return false; }
        }

        public class ByPreyHook
        {
            public bool LocateHook()
            {
                bool done = LocateOrig();
                if (done && ShortcutOn("preycaught")) ByUnmark((CatHuntingComponent.LocatePrey)(object)this);
                return done;
            }
            public bool LocateOrig() { return false; }
        }

        static void ByUnmark(CatHuntingComponent.LocatePrey i)
        {
            Sim cat = i.Actor;
            if (cat == null || cat.MapTagManager == null || (CatHuntingSkill.PreyType)sByChosen.GetValue(i.InteractionDefinition) == CatHuntingSkill.PreyType.Fish) return;
            int left = 0, gone = 0;
            foreach (IMapTag t in new List<IMapTag>(cat.MapTagManager.GetCurrentMapTags()))
            {
                CatHuntingMapTag tag = t as CatHuntingMapTag;
                if (tag == null) continue;
                ICatPrey prey = tag.Target as ICatPrey;
                if (prey == null || prey.CatHuntingComponent == null || !prey.CatHuntingComponent.HasBeenCaught) { left++; continue; }
                cat.MapTagManager.RemoveTag(tag);
                gone++;
            }
            if (gone > 0 && left == 0) cat.ShowTNSIfSelectable(Localization.LocalizeString(cat.IsFemale, "Gameplay/Core/Terrain:NoPreyFound", cat), StyledNotification.NotificationStyle.kSystemMessage, ObjectGuid.InvalidObjectGuid);
        }

        public class ByJarHook
        {
            // EA asks this once, right after it began the fun
            public bool LikesHook()
            {
                if (ShortcutOn("rarejarfun")) ByRareFun((InteractionInstance)(object)this);
                return LikesOrig();
            }
            public bool LikesOrig() { return false; }
        }

        static void ByRareFun(InteractionInstance i)
        {
            Terrarium jar = i.Target as Terrarium;
            float[] fun = sByFun.GetValue(null) as float[];
            if (jar == null || jar.Data == null || fun == null) return;
            int rank = Array.IndexOf(new InsectRarity[] { InsectRarity.Common, InsectRarity.Uncommon, InsectRarity.Rare, InsectRarity.ExtraordinarilyUnusual }, jar.Data.Rarity);
            if (rank > 0 && rank < fun.Length) i.ModifyCommodityUpdate(CommodityKind.Fun, fun[rank]);
        }
    }
}

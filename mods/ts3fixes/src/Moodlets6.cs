using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Two moodlets that a trip breaks, a picture that is never shown, and a partner who is dressed without being asked
    // (docs/12255). No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   betrayaltrip     [115340-115342] ON  a betrayal that runs out on a first visit to a world ends as it does at home
    //   heartbrokentrip  [115343-115345] ON  the reaction to the ex works again after a trip
    //   royalthumb       [115346-115348] ON  "Slept Like A King / Queen" shows its own picture
    //   caravanpartner   [115349-115351] ON  after WooHoo in the gypsy caravan each Sim is asked whether his clothes may change
    public static partial class Fixes
    {
        const int kM6dBetray = 115340, kM6dHeart = 115343, kM6dRoyal = 115346, kM6dCaravan = 115349;
        const float kM6dAfterLoad = 2f;  // minutes after a load, our own number: the travellers stand in the world by then
        const BindingFlags kM6dAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static bool M6dTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void M6dDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static readonly Type sM6dStarter = typeof(GypsyCaravan).GetNestedType("WooHooCaravanB", kM6dAll), sM6dPartner = typeof(GypsyCaravan).GetNestedType("WooHooCaravanA", kM6dAll);
        static readonly FieldInfo sM6dStarterIn = sM6dStarter == null ? null : sM6dStarter.GetField("mIsInCaravan", kM6dAll), sM6dPartnerIn = sM6dPartner == null ? null : sM6dPartner.GetField("mIsInCaravan", kM6dAll);

        static void ApplyMoodlets6()
        {
            if (ShortcutOn("betrayaltrip") || ShortcutOn("heartbrokentrip"))
            {
                World.OnWorldLoadFinishedEventHandler -= M6dLoaded;
                World.OnWorldLoadFinishedEventHandler += M6dLoaded;
            }
            if (ShortcutOn("royalthumb"))
                Patch(typeof(TentSultansTabernacle), "UpdateWellRestedBuff", new Type[] { typeof(Sim), typeof(BuffInstance) }, typeof(M6dTentHook), "RestedHook", "RestedOrig");
            if (ShortcutOn("caravanpartner"))
            {
                if (sM6dStarterIn == null || sM6dPartnerIn == null) AppliedLog().Add("caravanpartner: not found: GypsyCaravan.WooHooCaravanA/B.mIsInCaravan");
                else Patch(typeof(Sim), "SwitchToOutfitWithoutSpin", new Type[] { typeof(OutfitCategories) }, typeof(M6dDressHook), "SwitchHook", "SwitchOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA's three questions to the starter, and the Singed that comes from electricity.
        internal static bool M6dKeepsClothes(bool occult, bool transformed, bool singed, bool singedElectric) { return occult || transformed || singed || singedElectric; }

        // ---- betrayaltrip, heartbrokentrip -------------------------------------------------------------------------------

        static void M6dLoaded(object sender, EventArgs e)
        {
            try { AlarmManager.Global.AddAlarm(kM6dAfterLoad, TimeUnit.Minutes, M6dAfterTrip, "Ts3Fixes.Moodlets6", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kM6dBetray + 2]++; }
        }

        // Once per load, so also after each arrival, on every Sim in the world.
        static void M6dAfterTrip()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) M6dRepair(s);
        }

        // Also called by the forced repros.
        public static void M6dRepair(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.BuffManager == null || s.SimDescription == null) return;
            M6dBetrayed(s);
            M6dHeartBroken(s);
        }

        // The import looks for the betrayed Sim before he is in his household, and keeps the short travel record it finds instead.
        // EA's end of the betrayal asks for the full description: without it there is no break-up.
        static void M6dBetrayed(Sim s)
        {
            try
            {
                BuffBetrayed.BuffInstanceBetrayed b = s.BuffManager.GetElement(BuffNames.Betrayed) as BuffBetrayed.BuffInstanceBetrayed;
                if (b == null || !(b.VictimDescription is MiniSimDescription) || b.VictimDescription.SimDescriptionId != s.SimDescription.SimDescriptionId || !M6dTry("betrayaltrip", kM6dBetray)) return;
                b.VictimDescription = s.SimDescription;
                M6dDone(b.VictimDescription is SimDescription, kM6dBetray);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kM6dBetray + 2]++; }
        }

        // EA takes the moodlets off before it writes them, and that ends the broadcaster: "had one" is always written as no.
        // Only the break-up hangs it on the ex (SocialCallback.AddHeartBroken); a death has none there.
        static void M6dHeartBroken(Sim s)
        {
            try
            {
                BuffHeartBroken.BuffInstanceHeartBroken h = s.BuffManager.GetElement(BuffNames.HeartBroken) as BuffHeartBroken.BuffInstanceHeartBroken;
                if (h == null || h.BuffOrigin != Origin.FromBreakingUp || h.HeartBrokenBroadcaster != null || h.MissedSim == null) return;
                SimDescription d = SimDescription.Find(h.MissedSim.SimDescriptionId);
                Sim ex = d == null ? null : d.CreatedSim;
                if (ex == null || ex.HasBeenDestroyed || ex == s || !M6dTry("heartbrokentrip", kM6dHeart)) return;
                h.MissedSim = d;
                h.AddBroadcaster = false;
                h.HeartBrokenBroadcaster = new ReactionBroadcaster(ex, BuffHeartBroken.HeartBrokenParams, BuffHeartBroken.HeartBrokenReaction);
                M6dDone(h.HeartBrokenBroadcaster.BroadcastingObject == ex, kM6dHeart);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kM6dHeart + 2]++; }
        }

        // ---- royalthumb --------------------------------------------------------------------------------------------------

        public class M6dTentHook
        {
            // EA's SetThumbnail(name, Sim) drops the name. The picture belongs to World Adventures, not to the moodlet's own version.
            // Only the picture's key is set, as EA does for "Slept Like The Dead": thought balloons go by the name and stay as they are.
            public void RestedHook(Sim sim, BuffInstance wellRestedBuff)
            {
                RestedOrig(sim, wellRestedBuff);
                try
                {
                    if (sim == null || wellRestedBuff == null || !M6dTry("royalthumb", kM6dRoyal)) return;
                    ResourceKey key = ResourceKey.CreatePNGKey(sim.IsFemale ? "moodlet_sleptlikeaqueen" : "moodlet_sleptlikeaking", ResourceUtils.ProductVersionToGroupId(ProductVersion.EP1));
                    wellRestedBuff.mThumbKey = key;
                    if (sim.BuffManager != null) sim.BuffManager.OnBuffsChanged();
                    M6dDone(wellRestedBuff.ThumbKey == key, kM6dRoyal);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kM6dRoyal + 2]++; }
            }
            public void RestedOrig(Sim sim, BuffInstance wellRestedBuff) { }
        }

        // ---- caravanpartner ----------------------------------------------------------------------------------------------

        // Both Sims are inside the caravan when EA changes their clothes; nothing else in the two orders does.
        static bool M6dDressed(Sim s)
        {
            InteractionInstance i = s.CurrentInteraction;
            if (i == null) return false;
            Type t = i.GetType();
            FieldInfo inside = t == sM6dPartner ? sM6dPartnerIn : t == sM6dStarter ? sM6dStarterIn : null;
            return inside != null && (bool)inside.GetValue(i);
        }

        public class M6dDressHook
        {
            public void SwitchHook(OutfitCategories category)
            {
                bool keep = false;
                if (category == OutfitCategories.Sleepwear || category == OutfitCategories.Singed)
                    try
                    {
                        Sim s = (Sim)(object)this;
                        keep = M6dDressed(s) && M6dKeepsClothes(s.OccultManager.DisallowClothesChange(), s.DoesSimHaveTransformationBuff(), s.BuffManager.HasElement(BuffNames.Singed), s.BuffManager.HasElement(BuffNames.SingedElectricity))
                            && M6dTry("caravanpartner", kM6dCaravan);
                        if (keep) M6dDone(true, kM6dCaravan);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kM6dCaravan + 2]++; }
                if (!keep) SwitchOrig(category);
            }
            public void SwitchOrig(OutfitCategories category) { }
        }
    }
}

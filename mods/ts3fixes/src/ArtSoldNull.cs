using System;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // artsoldnull (kArtSoldNull, docs/6001, ON by default, EA bug fix) [verified, decompiled]: EaselCanvas.SoldFor reads
    // Artist.CreatedSim and Artist.SkillManager with no null test. Artist is SimDescription.Find(PainterSimId), null for a
    // painting imported from the library or the Exchange, or whose painter is gone from this world. EaselCanvas
    // .SellImageObject, Photograph.SoldFor and GameObject.SoldFor all test it. SoldFor runs from GameObject.NotifySellBase:
    // buy-mode sales, and the daily sale of ConsignmentRegister, PotionShopConsignmentRegister, BotShopRegister and
    // FVShoppingRegister. A consigned painting that sells throws out of the daily alarm before EA pays the day's total: items
    // already taken off the list are never paid, and the painting stays listed and can throw again. The "Sell" interaction's half
    // is artsellnoartist (docs/574 6, on). Fix: with no artist the call does nothing, as in EA's siblings; the caller goes on
    // and pays EA's price once. Counters [49620] would (EA throws), [49621] fixed, [49622] errors.
    // No price or tuning value changes. Applies to all Sims (EA bug fix, docs/1024). Checks: ArtSoldNullChecks.cs.
    public static partial class Fixes
    {
        const int kAsnWould = 49620, kAsnFixed = 49621, kAsnErrors = 49622;

        static void ApplyArtSoldNull()
        {
            if (ShortcutOn("artsoldnull"))
                Patch(typeof(EaselCanvas), "SoldFor", new Type[] { typeof(int) }, typeof(AsnHook), "SoldHook", "SoldOrig");
        }

        // Pure: skip EA's body?
        internal static bool AsnSkips(bool artistKnown) { return !artistKnown; }

        public class AsnHook
        {
            public void SoldHook(int value)
            {
                int[] c = PatchCounters();
                try
                {
                    SimDescription artist = ((EaselCanvas)(object)this).Artist;
                    if (AsnSkips(artist != null))
                    {
                        if (ShortcutOn("artsoldnull")) { c[kAsnFixed]++; return; }
                        c[kAsnWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kAsnErrors]++; }
                SoldOrig(value);
            }
            public void SoldOrig(int value) { }
        }
    }
}

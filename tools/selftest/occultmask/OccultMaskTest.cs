using System;
using Ts3Fixes;

// Offline checks of OccultMaskCore (mods/ts3fixes/src/OccultMaskCore.cs, docs/2366). Values mirror Sims3.UI.Hud.OccultTypes.
static class OccultMaskTest
{
    const uint Mummy = 0x1, Franken = 0x2, Vampire = 0x4, IF = 0x8, Unicorn = 0x10, Genie = 0x20, Werewolf = 0x40, Ghost = 0x80, Fairy = 0x100, Witch = 0x200, Mermaid = 0x800;
    const uint NoPack = Mummy | Franken | Vampire | Unicorn | Genie | Ghost | Fairy;
    const uint Temp = Vampire | Werewolf | Fairy | Witch | Mermaid;
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(OccultMaskCore.PackBlocked(true, Vampire | IF, NoPack), "vampire + imaginary friend: no backpack");
        Check(OccultMaskCore.PackBlocked(true, Witch | Fairy, NoPack), "witch + fairy: no backpack");
        Check(!OccultMaskCore.PackBlocked(true, Witch | Werewolf, NoPack), "witch + werewolf: EA (buff check)");
        Check(!OccultMaskCore.PackBlocked(true, Vampire, NoPack), "single vampire: EA's switch");
        Check(!OccultMaskCore.PackBlocked(true, Witch, NoPack), "single witch: EA");
        Check(!OccultMaskCore.PackBlocked(true, 0, NoPack), "no occult: EA");
        Check(!OccultMaskCore.PackBlocked(false, Vampire | IF, NoPack), "off: EA");
        Check(OccultMaskCore.VampireFloor(true, Vampire | Witch, Vampire, Temp, false, false, false), "vampire + witch: floor");
        Check(OccultMaskCore.VampireFloor(true, Vampire | IF, Vampire, Temp, true, false, false), "vampire + real imaginary friend: floor");
        Check(!OccultMaskCore.VampireFloor(true, Vampire | IF, Vampire, Temp, false, false, false), "vampire + doll friend: EA's two caps apply");
        Check(!OccultMaskCore.VampireFloor(true, Vampire | Genie, Vampire, Temp, false, false, false), "vampire + genie: EA's two caps apply");
        Check(!OccultMaskCore.VampireFloor(true, Vampire, Vampire, Temp, false, false, false), "single vampire: EA's floor");
        Check(!OccultMaskCore.VampireFloor(true, Witch | Fairy, Vampire, Temp, false, false, false), "no vampire: EA");
        Check(!OccultMaskCore.VampireFloor(true, Vampire | Witch, Vampire, Temp, false, true, false), "cold-immune trait sets the floor: EA");
        Check(!OccultMaskCore.VampireFloor(true, Vampire | Witch, Vampire, Temp, false, false, true), "Polar Bear Club sets the floor: EA");
        Check(!OccultMaskCore.VampireFloor(false, Vampire | Witch, Vampire, Temp, false, false, false), "off: EA");
        Console.WriteLine("occultmask: " + (sRun - sFail) + "/" + sRun + " checks pass");
        return sFail == 0 ? 0 : 1;
    }
}

namespace Ts3Fixes
{
    // Pure decisions of CloudedSpawnerSweep.cs (docs/380 S5 / S6 / S9 / S21 / S24; test audit docs/393 part B, gap 9). Each row is
    // inert without its sub-switch (on = sub-switch and cloudedborn). Born lots hold no household home (mark rules 3-5), so a party
    // page-in only ever brings back an NPC home. No game types: compiled offline by tools/selftest/farsimshells.
    public static class CloudedSpawnerSweepCore
    {
        // S5: a ce-spawner lot judged by its pass row without the spawner bit (it stays born, caught up at page-in); ~0 = no row
        public static uint CeKeepBorn(bool on, uint row, uint spawnerBit) { return on && row != ~0u ? row & ~spawnerBit : row; }
        // S5 catch-up at page-in: once per lot that was born at a dirty arrival pass
        public static bool CeCatchUp(bool on, int pass, bool bornAtPass, bool done) { return on && pass >= 1 && bornAtPass && !done; }

        // S6: the meteor draw over loaded lots only, while any lot is born; a born lot is never drawn
        public static bool MeteorLoadedOnly(bool on, int bornRows) { return on && bornRows > 0; }
        public static bool MeteorLot(bool born) { return !born; }

        // S9: the head of EA's spring list is a born lot: skipped (popped as EA pops it), placed at page-in
        public static bool WfSkip(bool on, int listCount, bool headBorn, bool canSpawn) { return on && listCount > 0 && headBorn && canSpawn; }
        // S9 at page-in: the same spring is still on (EA's list unchanged) and EA would still spawn
        public static bool WfPlace(bool spring, bool sameList, bool canSpawn) { return spring && sameList && canSpawn; }
        // the spring that drew the lot: EA's list unchanged, or the drain ended (ClearSpringSpawnAlarm nulls the list after the last
        // pop, also when that pop was our skip) inside a season that started when the skip ran. A later spring builds a new list
        // and starts at a later time, so neither branch holds for it.
        public static bool WfSameSpring(bool sameList, bool listGone, bool sameStart) { return sameList || (listGone && sameStart); }

        // S21: pedestal stock is random content to the census
        public static bool Stock(bool onPedestal, bool on) { return onPedestal && on; }
        // S24: a party host's home pages in first when it is a born row
        public static bool PartyPage(bool hasHome, bool on, bool homeBorn) { return hasHome && on && homeBorn; }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Ts3Agent
{
    // Patch host experiment: replace a C# method at runtime by copying the replacement's MonoMethod header over the
    // original's (the idea MonoPatcher's ReplaceMethod uses: 40 bytes, keeping the name pointer at +0x18; +0x14 is the
    // interpreter info this build caches per method). patch_test checks which call paths see a swap made mid-game.
    public static partial class Handlers
    {
        const int kMethodHeader = 40, kNameOffset = 0x18;

        static byte[] SwapMethod(MethodBase original, MethodBase replacement)
        {
            IntPtr o = original.MethodHandle.Value, r = replacement.MethodHandle.Value;
            byte[] saved = new byte[kMethodHeader], repl = new byte[kMethodHeader];
            Marshal.Copy(o, saved, 0, kMethodHeader);
            Marshal.Copy(r, repl, 0, kMethodHeader);
            Marshal.Copy(repl, 0, o, kNameOffset);
            Marshal.Copy(repl, kNameOffset + 4, new IntPtr(o.ToInt32() + kNameOffset + 4), kMethodHeader - kNameOffset - 4);
            AppDomain.CurrentDomain.SetData("ts3fixes.autshadow.resweep", true);  // docs/128 G-M4: ts3fixes re-runs its L3 sweep
            return saved;
        }

        static void RestoreMethod(MethodBase original, byte[] saved)
        {
            Marshal.Copy(saved, 0, original.MethodHandle.Value, kMethodHeader);
            AppDomain.CurrentDomain.SetData("ts3fixes.autshadow.resweep", true);
        }

        public class PtVirt
        {
            public virtual int F() { return 1; }
            public int G() { return 2; }
        }

        static int PtA() { return 1; }
        static int PtB() { return 2; }
        static int PtCallWarm() { return PtA(); }
        static int PtCallCold() { return PtA(); }
        static int PtVirtCall(PtVirt v) { return v.F(); }

        // method_handle {type (or "self"), method, warm?}: MonoMethod pointer and the interpreter info at +0x14 (0 until first run), for the probe's read
        static object MethodHandle(Args a)
        {
            const BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            string tn = a.Str("type");
            Type t = tn == "self" ? typeof(Handlers) : null; // this plugin's own test methods
            if (t == null) foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type x = asm.GetType(tn, false);
                if (x != null) t = x; // last match: a hot-reloaded plugin loads after its predecessors
            }
            if (t == null) throw new McpException("no type " + tn);
            MethodInfo m = t.GetMethod(a.Str("method"), all);
            if (m == null) throw new McpException("no method " + a.Str("method"));
            if (a.Bool("warm", false)) { PtCallWarm(); PtB(); PtVirtCall(new PtVirt()); new PtVirt().G(); }
            IntPtr h = m.MethodHandle.Value;
            Dictionary<string, object> r = Util.Obj();
            r["method"] = "0x" + h.ToInt32().ToString("x");
            r["info"] = "0x" + Marshal.ReadInt32(new IntPtr(h.ToInt32() + 0x14)).ToString("x");
            return r;
        }

        // Cold variants: never run before patch_test_cold swaps them, as game methods are at startup.
        public class PcBase
        {
            public int Field = 40;
            public virtual int Run() { return Field + 1; }
            public int Orig() { return -1; } // stub: receives the original's header, so the replacement can call it
        }
        public class PcFix : PcBase
        {
            public int Run2() { return Orig() + 100; } // replacement: wraps the original
        }
        static int PcCallDirect(PcBase b) { return b.Run(); }

        static object PatchTestCold(Args a)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo run = typeof(PcBase).GetMethod("Run", all), orig = typeof(PcBase).GetMethod("Orig", all);
            MethodInfo fix = typeof(PcFix).GetMethod("Run2", all);
            Dictionary<string, object> r = Util.Obj();
            if (a.Bool("swap", true))
            {
                SwapMethod(orig, run); // stub now runs the original body
                SwapMethod(run, fix);  // Run now runs the replacement
            }
            PcBase b = new PcBase();
            r["virtual_call"] = PcCallDirect(b);     // expect 141 (original 41 + 100)
            r["stub_call"] = b.Orig();               // expect 41
            r["derived_call"] = PcCallDirect(new PcFix());
            return r;
        }

        static object PatchTest(Args a)
        {
            const BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type h = typeof(Handlers);
            Dictionary<string, object> r = Util.Obj();
            PtVirt v = new PtVirt();
            // compile the warm callers before the swap; the cold one only after
            r["before_warm"] = PtCallWarm();
            r["before_virt"] = PtVirtCall(v);
            MethodInfo a1 = h.GetMethod("PtA", all), b1 = h.GetMethod("PtB", all);
            MethodInfo f = typeof(PtVirt).GetMethod("F", all), g = typeof(PtVirt).GetMethod("G", all);
            byte[] sa = SwapMethod(a1, b1), sf = SwapMethod(f, g);
            try
            {
                r["after_warm"] = PtCallWarm();
                r["after_cold"] = PtCallCold();
                r["after_virt"] = PtVirtCall(v);
                r["after_reflect"] = a1.Invoke(null, null);
            }
            finally
            {
                RestoreMethod(a1, sa);
                RestoreMethod(f, sf);
            }
            r["restored_warm"] = PtCallWarm();
            r["restored_virt"] = PtVirtCall(v);
            return r;
        }

        // ---- The fixes themselves live in the player mod (mods/ts3fixes); this test agent only reads and switches them
        // through the AppDomain data that mod shares (ts3fixes.applied, .counters, .switches, .recent, .moved).
        // patches {name: bool, ...}: switch fixes for this session (overrides the mod's tuning), returns state and counters.
        static bool? ModOn(string n)
        {
            // The mod's own answer (Fixes.ShortcutOn: switch, else tuning incl. release defaults); null if the mod is not loaded.
            try
            {
                if (sShortcutOn == null)
                    foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        Type ty = asm.GetType("Ts3Fixes.Fixes", false);
                        if (ty != null) { sShortcutOn = ty.GetMethod("ShortcutOn", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public); break; }
                    }
                return sShortcutOn == null ? (bool?)null : (bool)sShortcutOn.Invoke(null, new object[] { n });
            }
            catch { return null; }
        }
        static MethodInfo sShortcutOn;
        static object Patches(Args a)        {
            AppDomain d = AppDomain.CurrentDomain;
            Dictionary<string, object> r = Util.Obj();
            r["applied"] = d.GetData("ts3fixes.applied");
            int[] c = d.GetData("ts3fixes.counters") as int[] ?? new int[2058];
            Dictionary<string, bool> sw = d.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (sw == null) { sw = new Dictionary<string, bool>(); d.SetData("ts3fixes.switches", sw); }
            string[] names = { "mailgonesender", "mailleftover", "thankyoulist", "savestackmap", "savestackdump", "stucktaskflag", "watchdogbusydefer", "minirelset", "nearestlotlazy", "safespotnospot", "actdelay", "spotwaitattr", "sinkfree", "sinkfreehh", "sinkfreelog", "readwalk", "readwalklog", "doorseat", "doorseathh", "seatreach", "seatreachhh", "gohomespot2", "seatsnaphh", "seatsnap", "nextplan", "nextplanhh", "nextplanlog", "standwaitsocial", "standwaitsocialhh", "partnerpull", "partnerpullhh", "partnerpulllog", "queuewake", "queuewakelog", "privacyroom", "bathroomwait", "facilityplan", "facilityplanhh", "facilityplanlog", "facilityquick", "facilityquickhh", "facilitychain", "facilitychainhh", "showerpeeplan", "showerpeeplanhh", "showerdirty", "fridgeff", "fridgeffunseen", "fridgefflog", "fridgeshare", "fridgesharehh", "fridgesharelog", "familybath", "familybathhh", "familybathlog", "cloudedborn", "cloudedcatchup", "unloaddesim", "cloudedcreatedetect", "cloudedcensus", "fridgeline", "fridgelinehh", "fridgelinefill", "lineswitch", "lineswitchhh", "lineswitchlog", "pairsnaplog", "woohoosnap", "woohoosnaphh", "pairsnap", "pairsnaphh", "woohoosnaplog", "clipwait", "clipwaithh", "clipwaitlog", "petrelax", "petrelaxhh", "petrelaxlog", "fglinbound", "fglinboundhh", "doorshare", "jobyieldroad", "jobyieldroadow", "jobyieldspawn", "jobyieldfp", "jobyieldready", "boattaximemo", "unseenoutfitdefer", "detailprioexact", "buyiconleak", "casrowleak", "compositorleak", "genealogycycle", "spouseunlink", "relremovesafe", "familyinvghost", "sellcursorleak", "attractionalarm", "uncleguard", "mooddrift", "dnpdisposelistener", "seasondup", "dreamrootorphan", "blogorphan", "dnpupdateguard", "buycellrecycle", "buyclearrecycle", "buygridsweep", "moodpending", "joyridecostume", "alarmkilllog", "synctime", "socialfinish", "socialreceivefail", "petfireplan", "splashroof", "shuffleboardbcast", "cookclicklistener", "viproomrefresh", "courselistener", "observatorymsg", "bubblepipeguard", "etderefdiag", "awardkeep", "ceremonyspot", "eventcrowdring", "eventrouteretry", "simfestkeep", "weddingarchkeep", "hsgradkeep", "unigradkeep", "bsrefund", "comboprotest", "combovenue", "combosituation", "combojob", "comboprotestlot", "comboopp", "hiddenroomnpc", "hiddenroomspawn", "aptleave", "partyoutcome", "partymotive", "filtergridleak", "compositorghost", "caspuckevents", "famcursorleak", "casexitsweep", "seasonlistener", "casfiltergrid", "vehparkreserve", "vehgetinleak", "vehseatdestroy", "vehfrankentaxi", "vehprotestcar", "watchdogasync", "watchdogasyncshadow", "watchdoglockskip", "dancefloorlistguard", "boatparkgone", "boatgetoutdiag", "boatgetoutguard", "swapinvokediag", "alarmtime", "boatreplanlog", "owresettime", "compactionfail", "ageupswap", "gohome", "rabbithole", "visit", "visitlot", "gotolot", "gotocommunity", "broadcast", "virtualhome", "failreplan", "watchdog", "watchdogidle", "backoff", "stations", "spotspread", "savecleanup", "overwatchstuck", "asyncreplanforeign", "portaladaptorleak", "casgrid", "casmemo", "spatialcache", "routablecache", "stuckcheckbusy", "stuckcheckasync", "safespotcap", "farthestsorted", "indoorcap", "fastreftable", "cachedreflection", "motivebar", "buffgrid", "namecache", "detailprio", "detailprioverify", "hoursmemo", "hoursmemoverify", "venuememo", "venuememoverify", "caneearly", "tooltipthrottle", "safespotreuse", "safespotreuseverify", "wildflowerprobe", "wildflowertask", "doormirror", "autshadow", "autshadowverify", "autledger", "replandefer", "replanspread", "unseenenv", "unseenmotives", "unseenbroadcast", "unseenprobe", "unseencost", "unseencars", "overwatchspread", "overwatchchain", "overwatchspreadverify", "overwatchspreadfakeupstream", "errortrapspread", "errortrapspreaddiag", "errortrapspreadverify", "errortrapspreadfakeupstream", "easpreadlots", "easpreadlotsverify", "easpreadpets", "easpreaddecay", "easpreaddecayverify", "routesrc", "legreplanskip", "bouncerskip", "idlememo", "stuckchecknear", "failrepeat", "jobyield", "drivertaskasync", "stuckcheckown", "overwatchstuckslice", "seasonmarkercache", "safespotyield", "disposespread", "overwatchstucknotice", "preplancb", "owprobeplans", "stuckcheckcap", "unseenfbstuck", "unseenfbplan", "unseenfbteleport", "unseenfbsites", "unseenfbpre", "unseenfbarrive", "unseenfbleave", "unseenfbtrip", "unseenfbgohere", "modquitguard", "unseenfbtriphold", "unseenfbloopdet", "unseenfbloopbreak", "unseenfbfinish", "unseenroute", "posturepopcycle", "seasonimposter", "seasonimpostercold", "preferredservice", "socialworkeronlot", "eanullguards", "showstagethrowables", "firepitchair", "ageupkeepoutfits", "outfitwaitpoll", "bakesaleseller", "deadrefguards", "deadrefsweep", "savecleanupaggressive", "autoffenv", "autoffbcast", "autoffdry", "vacexport", "vacstoreguard", "vacreturnskip", "vacteendelete", "vacexitreturn", "vaclistenernull", "vacimportfix", "wakeprobe", "wakepark", "wakepoll", "autoffenvapply", "autoffbcastapply", "autoffnoref", "autofftick", "autofft2", "autofft2ic", "autofflot", "autt2inuse", "autt2fire", "autt2dragwarm", "autt2drag", "autt2cache", "autt2tuning", "autt2lod", "autlive", "autliveguard", "autunseenpace", "autlivelate", "autunseen", "autunseencmp", "autunseenrh", "autseengame", "autunseenpacecredit", "uniformbackup", "menumaven", "nullservice", "rabbitholedoor", "photosession", "eggspot", "graduationtable", "jazzparam", "buffupdate", "carnoroute", "convturn", "npcdriverpool", "bookcarry", "bookhand", "bookhanddiag", "routefaillog", "ageupabort", "unseenposcache", "unseentablecopy", "rewardgiver", "datingprofile", "leavejobdispose", "invnotyet", "metricskillmissing", "fireworksfizzle", "petpoolorphan", "reltablesapart", "asyncjigsync", "unseenpark", "unseenboat", "unseenboatstart", "goalhhexempt", "errortrapsims", "celebritydeadsim", "seasonsdeadsim", "ghostreactdeadsim", "casuihandlers", "errortraplookup", "errortrapctl", "dreamnodedeadsim", "overwatchdeadsim", "simrefsdeadsim", "outfitwaitsaved", "deadsimcount", "deadsimhollow", "dnpsubjectcache", "hudunsub", "mapviewkeep", "tinyuieventreg", "customctlsweep", "exitcbsweep", "dnppetkeys", "dnpobjkeys", "dancefloorlistdiag", "autt2l0", "autt2lcov", "autt2cewarm", "autt2frontdoor", "autt2suite", "autt2callpet", "minihomelot", "buffstate", "storeworldevents", "deadrefcooking", "deadrefconvo", "takeariskguard", "permamemo", "permamemoverify", "buffremovenoop", "catnamecache", "catnamecacheverify", "autroommemo", "autroommemoverify", "autslicetime", "invcache", "invcacheverify", "autlivelod", "autlivetune", "autliveseen", "autliveseendry", "spawncapcount", "spawncapprobe", "routelen", "vaclistenerpad", "birthroute", "putdownplace", "bowlinglane", "geniebanish", "spacesimpartner", "bandjam", "statueline", "cleanflag", "birdtvnull", "gohomewalk", "photoboothfunds", "shelllighting", "bonfirespice", "djcleanup", "vampirehuntglow", "hottubwoohoofx", "bribeguard", "oppdeadlisteners", "daycarequit", "privateeyecase", "weddingcancel", "ghostspawnargs", "moveinpartner", "reaperflow", "serviceleave", "visitgreetalarm", "fieldtripadult", "autonomyfailblock", "visittoolate", "spoonreset", "homeworkhelp", "grouptalkstale", "convmerge", "portraitpose", "picniccamera", "upgradefailalarm", "repairtimecache", "burglaridle", "gigwaitleave", "sculptpose", "trainboost", "eatoutsidecount", "autoffunseen", "zdemptyout", "zdemptyoutverify", "decaymemo", "decaymemoverify", "burnttilefloor", "hhsearchprobe", "envlistmemo", "bcposdry", "envlistmemoapply", "envlistmemoverify", "envlistmemoexact", "envscancost", "agingalarmcancel", "alarmzeroperiod", "asyncreplan", "asyncroute", "autonomyinuseblock", "autt2local", "awkwardscience", "backpacklotleak", "barputdownwait", "bathcleanup", "bathsituationfx", "birthdayagerecord", "boardingschoolmoney", "boatstaleswimmer", "bouncerrole", "bubblingspringsreset", "buffremovedelayed", "businessplannerrun", "butlerpayalarm", "cancelposturedef", "carpoolschoolskip", "catchpreyodds", "cattoypickerrel", "celebalarmnull", "chemistryvfx", "chessdefeated", "chestuselist", "chocfountaingeyser", "cleanupvfx", "compositionnull", "computergametype", "coopeggquality", "copyhomeworkfx", "dartboardvfx", "datadiscputback", "daycareliking", "digsiteemptypick", "disposebase", "disposevirtualslot", "distressgate", "dogswimaroundlist", "dogswimslots", "donationbuffchance", "doorgen", "doorlockowner", "doorprivacynull", "dragoncurserun", "dreamcleanup", "eatpostonce", "eatpreycancel", "elevatorkitten", "elevatorresetriders", "elevatorridertimeout", "elevatorsavedlog", "equestriantrophyname", "eventcost", "facialidleweight", "fallenrockcollected", "fearfaintundo", "fightbroadcastend", "firefightercount", "fireplaceherb", "floorswitchuselist", "flowersinuse", "foodtraygrill", "fragmentreconstruct", "freshclothingresume", "fridgetestnull", "frolicexit", "futuredescendantsize0", "fvstandskillcurve", "gigmaster", "gm6trace", "gohereboatlist", "goodbyepure", "guitargnomeboost", "handsetreset", "harvesterunripe", "harvestextras", "harvestregion", "hauntedgnomeinv", "hayscattertime", "haystackvfx", "heartbrokenbcast", "hhcleanupdup", "holidaylights", "homeworkskillbonus", "horseranchchallenge", "hottubseatposture", "houdinignomeleak", "hovertraintest", "hypnotrickrelease", "igloolookats", "initstacktrace", "innerbeautyonce", "intmultiple", "jogterrain", "junglegymexitqueue", "kegbreakage", "labobjectpush", "leafburnfail", "leaveconvnull", "lifeguardquit", "lifeguardsurvey", "lightcustom", "lightningweights", "lookatcopy", "lotmgrcallbacks", "lotprune", "lottotooltip", "loyaldoglay", "ltrhistorybits", "maildogchaser", "maptagtaskalive", "megaphonerun", "meltalarm", "moodidleflavor", "moodtankreset", "moondiallistener", "moonriselistener", "mopunreachable", "motivemultonce", "mountfishcost", "newcartest", "newspaperdef", "nocommercialcar", "npcbusypartner", "nullsituation", "oppcategoryprotect", "oppchainworld", "oppfailcharge", "outerwearautoloop", "outerwearrestore", "outfitwaitend", "ovenmenunull", "partylotlistener", "petdreamtimer", "petdroolvfx", "petharvestvfx", "petpoolghost", "petpuddletile", "petwakebed", "photofunds", "photosubjectstars", "picnicants", "plantdormantflip", "plantdormanttime", "rinkexit", "surfline", "plantroofshelter", "playpentalkcast", "pokerdeadplayer", "pondclearscan", "prankditchempty", "privacyothers", "protestexit", "putdowninuse", "putdownplaced", "putdownsurfaceuse", "queueproximity", "rainsheltercheap", "reactioncopy", "reactiongrumpy", "repairmanskill", "resetinusefree", "residentspawnslot", "rhexitunseen", "rolenullguard", "roleunprotect", "romancecooldown", "roulettehackreset", "roundupreturn", "rubbleuselist", "rummagebcast", "safespotpool", "sandwichalarm", "saunatubclear", "savedstacks", "scavengernolot", "sciencefxstop", "serviceassignexit", "serviceshowalarm", "shelldoorsummon", "shoodef", "showstagefxend", "shroomslots", "simdisposelink", "slavewakereason", "slotmachinedefs", "snublistener", "soakedpetselfreact", "soakedstat", "socialnoeffect", "spawnerskip", "spbucketindex", "spclonedict", "spcollectnull", "spcreatemovein", "speedlockowner", "speedrecalclock", "speedskiplevel", "speedskipnoactor", "spellbooksummonload", "spelltargetend", "spjobatwork", "splotdensity", "splotlookup", "spoccultpick", "spoilbroadcast", "spoonslavechecks", "spotcheck", "sppensionprompt", "sprecheck", "sprelcount", "sproommatejob", "stairwaitend", "stairwaitendhh", "starlightreset", "stereoupgrade", "streetartmasterboost", "suatgradebonus", "subroutefail", "swiperestore", "tagbagsurfaceleak", "tagunseen", "talkoccupationchance", "teenpartybreakup", "teleportcommunitylot", "tempforecast", "timeportalvfx", "tipsnpcend", "tpaptgoal", "tpdoorrights", "trainsimgone", "traiticondislike", "treewishingwell", "tricksocials", "tutorballoonalarm", "tvdisclistener", "tvsyncalarm", "tvwatchskill", "twinbellyshape", "unicornspawnfail", "uselistprune", "vacationalarms", "vampirefruitsnack", "vehiclefxhelper", "vhomewalk", "virtualhomeshare", "virtualmoveindup", "visitlisteners", "voodoofairyfadein", "wardrobewandvfx", "weathermanagerthrow", "weatherstonelistener", "weatherstonerelisten", "weddingcleanup", "weddinglistener", "wellstealcooldown", "werewolffind", "wildhorselot", "fireactivejob", "firegreet", "firetrapcount", "birthdayagers", "sneakoutlistener", "promcarpool", "curfewalarm", "trickortreatalarm", "snowfightjoinwait", "hauntedumbrella", "permazombiemoon", "steadygigmiss", "npcshowstuck", "gigpullaudience", "lunacysocials", "fairyauratimer", "npcseasonalparty", "professorterm", "protestlastday", "seasickpaused", "resortweddingalarm", "plumbotfacelistener", "efficientchip", "sentiencename", "jetpackflyingbuff", "horsetraitscore", "wildhorsegender", "littercap", "phoneloadreset", "phonecallschedule", "phonecallrearm", "woohootywait", "invitecallreply", "gradvisitors", "resumetns", "unitravelflag", "returnhomealarms", "phonefixup", "phonegive", "wildherdmother", "splitpartner", "movingflag", "sandscoins", "tombmusic", "artsellnoartist", "royaltyorphan", "promoteshift", "gotoworkstale", "swapdelegates", "plantalarmrepair", "socialreplanlog", "barorderlog", "petputdownwait", "puddlereach", "routecauselog", "scarepriority", "groupchatpriority", "trashpileimport", "catgymwatch", "badsecretkey", "traitlistenerremove", "portasknohome", "lecturebroadcaster", "residentspawnwalk", "midlifewishsave", "betrayednullsim", "topictestnull", "opptrackerrelisten", "traitremovenull", "homeworkcopyold", "laundrymoodeach", "partycleanupnull", "safelocunhide", "midlifeuiending", "nemesisnoromance", "displaycasereset", "mermaidsharknull", "jetpackflyherecleanup", "naniteroutefail", "springdanceclear", "nectarcopylevel10", "harvesteatvfx", "buffetemptypick", "krakenfriendsailor", "mummycursetrait", "bullridercleanup", "broomtipperformer", "balancingballcareer", "elvisgnomeguard", "elvisgnomecap", "gourmetpetrecipe", "chipfamilycrystal", "chipcomponentorphan", "chipanycount", "nanitemerge", "consignmentlastday", "bartendinghourlypay", "influencefollowerbonus", "broomarenachoice", "fortunetellerscamodds", "consignmentskillcurve", "consignmentstockleak", "herbqualityfloor", "snackbowlslobvfx", "worldpondskatetest", "pingpongopponent", "mermaiddehydratelook", "meteormagnetorphan", "daycarelatealarm", "boxofmysterywoohoo", "bodysculptorweight", "nectarconsignvalue", "straygnometns", "fireworkswatchlate", "rolenullpurge", "fightstaycap", "errortraploop", "loopidlebridge", "enumcmpnobox", "alarmcmpnobox", "autlastsearch", "callcensus", "spotasync", "spotbusydefer", "spotcut", "swslots", "autmetarows", "buffremovemerge", "lifeeventidfirst", "buffsrcempty", "buffpausedtimeout", "mooddriftnoalloc", "stuckwatchscan", "unseenloopskip", "unseenloopskip_offscreen", "pushwaitskip", "playerfirst", "zoomtier", "routefailprobe", "rhentryrelax", "rhentryrelaxnear", "routableasync", "bouncerplace", "stcsocials", "stcsocialscheck", "spotedgememo", "tspawninvdup", "sarcmummynpc", "ufplansplit", "unseenservice_offscreen", "unseenservicewait", "unseenservice", "visitcar", "visitwalkfinish", "timeralarmleak", "wishfeedbackkeep", "wishsubjectgone", "wishupdatelost", "socialworkerpromise", "dormantprobe", "motivebuf", "motivebufcheck", "buffbufcheck", "unseenpianist", "unseenmusicwatch", "unseenjam", "unseenshow", "boatroutenull", "outfitmissing", "ageupdupinst", "overwatchresetgone", "motivesnohousehold", "overwatchrelretry", "fightorphanwait", "poolnolane", "autonomyfailcooldown", "venuepicktime", "venuepickfast", "boatroamcap", "houseboatgangwayrescue", "houseboatlegmemo", "safespotdedupe", "rabbitholedirect", "rhoutside", "unseenlanesnap", "unseenlegsnap", "stagedarrival", "icecreamdirect", "nearvenue", "unseenoutfitnospin", "visitarrive", "visitonlot", "gohomeshell", "unseentraffic", "npccarexit", "spawnfix", "spawnoffworld", "festivalhidden", "bouncermemo", "frontstageowner", "careerskillnull", "stuckhbskip", "turnjigskip", "unseenrelax", "iafailmemo", "safespotplanyield", "unseenfbghost", "unseenfbnosync", "unseenhouseboatview", "boattrip", "boatplace", "retryscope", "boatlandstuck", "commodmapfast", "commodmapshadow", "ladderfootshoo", "ladderfootshoohh", "fireleftover", "aptgasleak", "aptpossess", "firedoorkeep", "horseshoesolo", "burglarapt", "firenre", "firecount", "blanktns", "sharelanes", "sharelaneshh", "laddershare", "laddersharehh", "spiralshare", "spiralsharehh", "simpass", "simpasshh", "angleentry", "angleentryhh", "lanewaitlog", "standwaitfix", "standwaitfixhh", "standwaitlog", "blockeduse", "blockedusehh", "makebedboth", "makebedbothhh", "makebedbothlog", "simbotworld", "deadrefcadence", "viewerpushdelta", "reachuse", "reachusehh", "reachuselog", "linewaitlog", "rhshare", "rhsharehh", "servingshare", "servingsharehh", "showertogether", "showertogetherhh", "showerpee", "showerpeehh", "showersharelog", "viewlenient", "viewlenienthh", "viewlenientlog", "socialreachlog", "unstucklog", "socialreach", "socialreachhh", "unstuck", "unstuckhh", "crowdport", "crowdporthh", "crowdportlog", "petstartleskip", "petlonghome", "wildlotskip", "petarrivepoint", "strayleave", "petlongvisit", "unseenboatland", "unseenboatgenboat", "unseenboatwide", "failreplanboat", "deadrefexact", "deadrefexactverify", "laneaenvlist", "lanealoop", "laneatp", "laneadoorgen", "deadrefdelta", "deadrefslimuse", "deadrefdeltaverify", "deadrefperlot", "deadrefdescrev", "reactoverlay", "reactoverlayhh", "reactoverlaylog", "instprobe", "viewerridehooks", "viewerridehookshadow", "simdescindex", "simdescindexverify", "simresetalarms", "simresetalarmprobe", "farsim", "farsimshadow", "farsimwork", "farsimvenue", "farsimvisit", "farsimdrift", "farhold", "farholdshadow", "farobj", "farobjlight", "farobjshadow", "farobjpulseprobe", "termlenguard", "camsafe", "camsafelog", "alibiwalk", "alibiwalklog", "elevskip", "elevskiphh", "elevskiphhunseen", "elevtriplog", "elevparked", "elevparkedhh", "poolshare", "poolsharehh", "rhskipunseen", "rhskiphhunseen", "lineswitchpc", "bookskipunseen", "bookskiphhunseen", "gymtwin", "servingsharehhunseen", "slidehang", "slidehanghh", "skateoccult", "seatclash", "seatclashhh", "seatclashlog", "seatclasharrive", "mopclaim", "mopclaimhh", "mopclaimlog", "standwaitlocked", "standwaitlockedhh", "caspropagateoutfits", "caspropagateextra", "casdefaultskin", "casoccultlog", "castintreset", "elevatorlightrig", "optionsnoopapply", "barcloseorphan", "venueintensity", "picnicexit", "poolfailmemo", "trashoutsidefallback", "shuffleboardnpccap", "paparazzicooldown", "npcstallend", "objfailmemo", "streetparkinglisten", "socialunlinkend", "dishpilecap", "perfjobmissedlistener", "owelevidle", "fglnonescan", "fglnnearspot", "followerlasttry", "slotretry", "slotretrylog", "stairflow", "stairflowhh", "stairtimelog", "reachcache", "reachcachehh", "reachcachelog", "skateloop", "cleandefer", "cleandeferhh", "cleandeferlog", "followveh", "followvehhh", "roundupgone", "bridgeguard", "owresethidden", "rhexitshare", "rhexitsharehh", "dnpsubjzero", "lwishlog", "rhimportcache", "rhimportcacheverify", "privacyshoo", "privacyshoohh", "privacyshoolog", "castfill", "lanewaitspot", "lanewaitspothh", "cartrip", "cartriplog", "cloudedrecloud", "sandboxtns", "travelcarnew", "playpenflags", "voodoobindwait", "saunawoohoopreg", "lotentrypet", "horselotentry", "watchdogocean", "watchdogfailcap", "boatexitbusy", "sitonsimseat", "snowcatchnosm", "careerbeeper", "chessstage", "castquick", "castcolornow", "wildstuck", "wildstucklog", "petfloor", "petfloorhh", "petfloorlog", "petlock", "petlockhh", "petlocklog", "owidlehome", "balloondepth", "frontdoornull", "frontdoornullhh", "fakemetaseen", "fakemetabackoff", "placeholderunseen", "modsubclass", "standwaitnodest", "standwaitnodesthh", "autqueuehh", "autqueuelog", "alarmquitremove", "outfitwaitsavedcache", "outfitwaitsavedcacheverify", "hourlyspread", "partnerpullidle", "sprinklerbasement", "randposbasement", "sprinklersnowshelter", "stairstop", "stairstophh", "reachuse2", "reachuse2hh", "reachuse2log", "fireclip", "firecliphh", "imageshaasync", "celebwaitreact", "celebwaitreacthh", "autographfan", "autographfanhh", "celebimpress", "celebimpresshh", "hotcallcensus", "safespotnonestop", "safespotradius", "watchdogactors", "horseshoeactors", "carpetfailmemo", "paparazziradius", "carpetfailmemohh", "taxiwarm", "servicewarm", "servicechurnlog", "shorememo", "shorememoverify", "wwagonexit", "burglarreact", "copbreakleave", "timetravelleave", "autonomyfailcooldownhh", "autonomyfailcooldownimm", "routefailflagfix", "elevhold", "elevholdhh", "bathtwin", "bathtwinhh", "lineswitchaio", "tvdisclisten", "tvdisclistenhh", "fryertarget", "fryertargethh", "weatherstonestuck", "weatherstonestuckhh", "fertilitybuff", "fertilitybuffhh", "siteatchair", "siteatchairhh", "napseat", "napseathh", "tileguard", "tileguardhh", "resetcleanuplog", "inusesweep", "inusesweephh", "inusesweeplog", "fglcensus", "fglnmemo", "fglnmemohh", "fglnadjroom", "fglnadjroomhh", "fglnsaneany", "fglnsaneanyhh", "fglsocialmid", "fglsocialmidhh", "fglropfloor", "fglropfloorhh", "beeperend", "beeperendhh", "skipworkstale", "medalarmnull", "showstagerelease", "showstagereleasehh", "npcshowautonomy", "npcshowautonomyhh", "portalask", "portalaskhh", "portalasklog", "boxstallwait", "boxstallwaithh", "flagwait", "flagwaithh", "penwait", "penwaithh", "objfailmemohh", "doorbumpdedup", "sendhomenull", "sendhomenullhh", "npcpopcensus", "instnullguard", "servicesloopguard", "servicerobotnull", "ladderkeep", "ladderkeephh", "spiralkeep", "spiralkeephh", "portalbeamgone", "waterjumpgone", "watchfirefail", "sibstalehh", "linestale", "linestalehh", "linestalelog", "vhomefadewalk", "servicefadewalk", "gnomegrabwalk", "snoopleak", "oldsibhh", "disposebase2", "emptypick2", "emptypick2hh", "gypsyfishpick", "relicregalarm", "crowdendalarm", "bowlcosmicalarm", "alarmteardown2", "alarmteardown2hh", "disposebase3", "beehivealarm", "whackwatchnull", "horsejumploop", "horsejumploophh", "errfirstlog", "stairchain", "stairchainhh", "stairadj", "stairadjhh", "stairobjpass", "stairobjpasshh", "stairreset", "stairresethh", "petidlerearm", "petidletrace", "petidleversion", "petreactionclips", "basementgreet", "basementgreethh", "turnrealwalk", "npcloopexit", "npcstallendlog", "posturecastguard", "posturecastguardhh", "windowreachmemo", "windowreachmemohh", "reachmemofire", "reachmemofirehh", "reachmemodish", "reachmemodishhh", "levelpin", "levelpinhh", "hudselectkeep", "stalelevel", "stalelevelhh", "stalelevellog", "houseboatwait", "houseboatwaitlog", "houseboathelmend", "tendskip", "tendskiphh", "tendclip", "tendcliphh", "fridgeskip", "fridgeskiphh", "bunkmakebed", "bunkmakebedhh", "inventorybuffsweep", "inventorybuffsweephh", "wishlikingempty", "wishfortunebranch", "wishfightwinner", "wishcaninelittle", "wishfashionadvice", "wishgolfrange", "wishlifetimeload", "wishmealsubject", "wishtraitroothh", "wishnurturinghh", "wishpromisedecayhh", "wishgeyserrifthh", "wishlearnskillhh", "wishnolisthh", "wishschoolgatehh", "wishdateroothh", "wishpetgatehh", "wishfullmoonhh", "wishphotosalehh", "reachmore", "reachmorehh", "reachdoor", "reachdoorhh", "reachprop", "reachprophh", "reachplay", "reachplayhh", "socialjigcliphh", "socialjigclip", "frontroomoncehh", "frontroomonce", "doorseatopen", "doorstophh", "doorstop", "preplancbgreet", "readyowndone", "buffgridtick", "buffgridreuse", "policeprank", "policeprankhh", "burglarcriminal", "burglarcriminalhh", "maidactiveonly", "maidactiveonlyhh", "repoarrivesettle", "repoarrivesettlehh", "carpoolreset", "maidbonehildaquit", "fulfilledaxis", "fulfilledaxishh", "zeromoodbuffs", "zeromoodbuffshh", "meditatementalcat", "meditatementalcathh", "singedreact", "singedreacthh", "travelbuffsideeffects", "travelbuffsideeffectshh", "notraittips", "socialruleties", "socialruletieshh", "socialdesiretarget", "socialdesiretargethh", "consignskillcurve", "consignskillcurvehh", "studybuffbonus", "studybuffbonushh", "geniusiqboost", "geniusiqboosthh", "lunacychance", "lunacychancehh", "forcedtraitroom", "forcedtraitroomhh", "simbotwatergate", "simbotwatergatehh", "hydrophobicwaterplay", "hydrophobicwaterplayhh", "mermaidhydrophobic", "mermaidhydrophobichh", "ltrgainloss", "ltrgainlosshh", "kissmakeupliking", "kissmakeuplikinghh", "petbffactor", "petbffactorhh", "stcdecayoffender", "stcdecayoffenderhh", "contextswitchfun", "contextswitchfunhh", "petbonushuman", "petbonushumanhh", "dislikeschildrenvisit", "dislikeschildrenvisithh", "consignfeedbackscale", "consignfeedbackscalehh", "hecklefailscale", "hecklefailscalehh", "ufogemweights", "ufogemweightshh", "horsethoughtballoon", "horsethoughtballoonhh", "vampiredangeronenter", "vampiredangeronenterhh", "shycountfilter", "shycountfilterhh", "evilfirelaugh", "evilfirelaughhh", "dancetargetexit", "dancetargetexithh", "interviewanims", "interviewanimshh", "mournguard", "mournguardhh", "heartbrokentravel", "heartbrokentravelhh", "saaallgroups", "saaallgroupshh", "akttfix", "akttfixhh", "juicedromance", "juicedromancehh", "frankentopicbot", "frankentopicbothh", "ltwcashcount", "bsltwguard", "bsltwguardhh", "ltwretest", "ltwretesthh", "ltwrecurse", "ltwcountnull", "ltwcareerhighest", "ltwcareerhighesthh", "traitlearnempty", "traitlearnemptyhh", "vampcuretrait", "vampcuretraithh", "curebite", "curebitehh", "zombieflagswap", "zombieflagswaphh", "werewolfvoice", "werewolfvoicehh", "mermaidtimer", "mermaidtimerhh", "zombiegohomehh", "brainfreezechance", "resurrectmarryable", "resurrectmarryablehh", "npcageoccult", "npcageocculthh", "twingenderdraw", "twingenderdrawhh", "lifefruitextend", "lifefruitextendhh", "tripregnancymerge", "tripregnancymergehh", "supervampelder", "supervampelderhh", "petaginground", "petagingroundhh", "lifespantext", "careerclonefresh", "careerclonefreshhh", "reportsalarmkeep", "reportsalarmkeephh", "skillstipendload", "skillstipendloadhh", "xplossbuffs", "xplossbuffshh", "overmaxgoal", "overmaxgoalhh", "embezzleclamp", "embezzleclamphh", "horsethrowrider", "horsethrowriderhh", "horsemountltr", "horsemountltrhh", "horsesleepspot", "horsesleepspothh", "shoostrayroute", "shoostrayroutehh", "littledoggreet", "littledoggreethh", "littledoggrowl", "littledoggrowlhh", "litterboxnausea", "litterboxnauseahh", "feedtreatskittish", "feedtreatskittishhh", "lazyracing", "lazyracinghh", "marrymovefunds", "marrymovefundshh", "movesharegiver", "movesharegiverhh", "inlawmarriedonly", "inlawmarriedonlyhh", "newbornparentltr", "newbornparentltrhh", "paparazzizeroweight", "paparazzizeroweighthh", "marrymovehomevalue", "marrymovehomevaluehh", "marrymoveinventory", "marrymoveinventoryhh", "boardingmovein", "boardingmoveinhh", "automovelotpick", "privatelotcarpool", "privatelotcarpoolhh", "automoveinventory", "automoveinventoryhh", "kickoutofflot", "kickoutofflothh", "movebiokeep", "movebiokeephh", "automovelotpickhh", "movefinish", "movefinishhh", "movereachguard", "movereachguardhh", "moveflagkeep", "moveapplyguard", "npcanimalbigpark", "occultpopdenom", "mausoleumghostguard", "straycap", "kissboothpay", "kissboothpayhh", "lovetesteroccult", "lovetesterocculthh", "giftodds", "giftoddshh", "giftpileempty", "giftpileemptyhh", "snowdayoff", "snowdayoffhh", "snowballhitchance", "snowballhitchancehh", "insideoutsidespam", "insideoutsidespamhh", "vaccinationfill", "funexittest", "funexittesthh", "bedtimeenergydesire", "bedtimeenergydesirehh", "resortpoolhygiene", "resortpoolhygienehh", "decayfreezerestore", "decayfreezerestorehh", "designerfunds", "datenpcask", "datenpcaskhh", "jiltbreakup", "jiltbreakuphh", "dateresult", "dateresulthh", "groupmotiveraise", "groupmotiveraisehh", "ceremonylisten", "ceremonylistenhh", "attractioncallgate", "nemesispartner", "phonedatecooldown", "earlydepcap", "vachomerezone", "tripbillsmerge", "midlifetripmerge", "lasttriptime", "tripcostreset", "dyingtripend", "portalboarding", "traitinheritweight", "traitinheritweighthh", "traitrandomweight", "lovestoswimscuba", "lovestoswimscubahh", "traitrollconflicts", "traitrollconflictshh", "couchpotatojog", "couchpotatojoghh", "hydrophobicpetpuddle", "hydrophobicpetpuddlehh", "foodenhancekeep", "foodenhancekeephh", "menumavenbuff", "menumavenbuffhh", "naturalcooklearn", "naturalcooklearnhh", "vegretchtest", "vegretchtesthh", "foodstandveg", "foodstandveghh", "culinarydiscount", "culinarydiscounthh", "nectarmealstack", "nectarmealstackhh", "restaurantcompanionmeal", "restaurantcompanionmealhh", "butlerfridge", "butlerfridgehh", "favfoodrange", "icecreamveg", "barcrepes", "tofuprep", "venuecostfix", "banananectar", "neverspoil", "barfoodflags", "adultonlytypo", "ingrpickfirst", "ingrpickfirsthh", "registeradultonly", "registeradultonlyhh", "putawaydestroy", "putawaydestroyhh", "fieldtripend", "failwarnparent", "simbroadcastreset", "simbroadcastold", "moneytreeseed", "moneytreestuck", "roommatetend", "dormantchain", "neighborwater", "harvestquality", "waterkeepmost", "waterfloor", "seedpickeven", "seedhelperall", "plantseedkeep", "compostquality", "roommatemeal", "alarmsurvive", "agingsteps", "vampgoinside", "vampumbrella", "eclipsefog", "altarexitwait", "overtimetone", "ptopayevent", "workleadclamp", "workpushretry", "worktripmeasure", "antitvorder", "lostfriendorigin", "hauntedbothsides", "svcleavealarm", "errandtowork", "meetingunlockall", "fakesickfired", "jobpayevent", "casesolvedtext", "investwhy", "doorlinecancel", "drugstextsim", "donatetext", "careeruiskip", "firesvcnull", "reporeschedfire", "poolstraypet", "evictwait", "cookwait", "cookotherstove", "gradstuckbatch", "futuretub", "holoforum", "teddyauto", "skelkeycount", "gigvenues", "masterplanternotice", "horsefriendcount", "huntedsource", "gemcutempty", "consoleonline", "fireinsurecar", "fireownedlot", "firebravepanic", "firesafe", "orphanroommate", "petsaveorphan", "mournghosthome", "ghosthomeback", "rolecutarrive", "rolecutagain", "serenadenoise", "barcounters", "tripgravehome", "tripwidow", "tripdeadjob", "peturnplace", "peturnhome", "curfewwarnall", "dogpaperreader", "curfewmovebreak", "petpotionowner", "gardencredit", "callpetshome", "nocityhallreward", "noschoolgraduate", "telescopequeued", "photoboothstay", "dominoqueued", "portaluselist", "pethouseline", "queuedwork", "groupkidsalong", "lonerfamily", "rockwithone", "homeworkall", "ghosthomeagain", "protectedcoward", "gnomehauntload", "wishswitchkeep", "wishswitchpromises", "simfestwishtown", "wishplaceexists", "petgnomedowntown", "digslope", "tubbrokenfx", "consignlistnull", "treeorphan", "oppskillmax", "towniepoolid", "ambrosiabowl", "broadcastcatchup", "sitterhalfhour", "sitternochild", "fridgekeepplayed", "electricianshock", "bonerepair", "troughleak", "botrepaironce", "handyself", "lasturnkeep", "swurnkeep", "lastsimhomelot", "swabsentkids", "swkin", "partybreak", "malepregsafe", "stuffback", "stolenputback", "puddlestep", "finalsdaysunday", "fieldtripempty", "phonewitness", "sprayerfast", "muralmaster", "freerangewait", "homingrarest", "genderprefkeep", "selfregnohall", "dischold", "avantgardevalue", "sailorboatfish", "equestriantrain", "supernaturalfanalchemy", "careeroutfitindex", "chipsbodygone", "auditioncrowd", "treeabroad", "stayoveralone", "mailwaitletter", "partybuffstay", "dateownleave", "datehalfresult", "dateageup", "partyswitchlot", "menutestends", "holodiscuser", "nearstation", "phonerefusenote", "freegamenote", "swipetell", "binsplitpockets", "mergeproperties", "mergeguard", "progreeter", "fireflyall", "felinefisher", "fireflycatch", "neverrefuse", "storebuffload", "resortweddingload", "spawnerwaitload", "promdateage", "boothflirty", "bachelorleft", "bachelorretry", "celebinvitelost", "costumeguest", "simfestnostars", "heirroyalties", "kinmourn", "secondgrief", "savedsimkeep", "occultbabypool", "prefbikegroup", "swimwearplaces", "plantbareripe", "birthbabyshow", "piefacefresh", "mushroomrevive", "adoptpetarrive", "newsimvoice", "upgradewait", "standwaitmutual", "teddylimit", "unicornfoalkeep", "elderoffworld", "elderservice", "nomausoleumdead", "minisimhome", "snowtogether", "snowhelper", "partychairs", "mosquitocount", "kelpplague", "plaguehoneychili", "plagueonecure", "massagebackache", "vibrateamused", "shuffleorder", "slotretryend", "visitfamily", "trashorder", "toiletorder", "facilityhhwait", "stayfamily", "rudeasleep", "prankamused", "igloohelper", "partyfriendodds", "giftturnkeep", "roachunreachable", "snackpaid", "famekeep", "traitcancel", "fundraiserhost", "tripgrowwish", "tripgrowpreg", "tripgrowbed", "woohoobathboth", "photoboothboth", "fireworkcancel", "routinegnome", "boothrefund", "fleawash", "singedtwin", "magnetroof", "spacesimpay", "tutorwait", "broomtipgone", "partytripend", "foreignvisittrip", "svctravelreorder", "socialwarnwho", "teenschoolstarve", "socialsecondlook", "betrayaltrip", "heartbrokentrip", "royalthumb", "caravanpartner", "catstealshare", "gourmetused", "babybowlagain", "tipgone", "platecancelspoil", "putawaynohome", "stovepotclear", "bistrochefloop", "eatoutsidenotable", "reviewgroupmeal", "dinerfreefunds", "bistrolastorder", "magichomework", "magichomeworkreset", "schoolmovekeep", "homeworkbed", "homeworkwithcount", "schoolstaylate", "schoolclubdone", "schoolresetday", "detentionhome", "catchguests", "timeoutneeds", "bakesalestay", "toyfootprint", "bakesalereturn", "firepitfish", "petbathhere", "splashreact", "splashreactauto", "tubteenlot", "tubaskfull", "mindcontrolfx", "theoryballoon", "upgradecancel", "rilecrowd", "urinalprefer", "jukestay", "playlistcancel", "playlistfirst", "jukecouples", "jukesilent", "djsilent", "mealeighth", "buyorder", "promlimoaddress", "recitalalone", "recitalfamily", "baristapays", "standemptytype", "baristacancel", "coffeenorecipe", "selfemployedwash", "bathwaiting", "sneakcaughtlate", "sneakwalkstuck", "curfewparentwork", "policeparentwait", "billgone", "billputaway", "paperback", "mailempty", "speakerghost", "speakersparks", "speakersilent", "kegvenuehome", "speakernostereo", "werewolfhours", "bribekickedout", "jamstereohours", "admirertext", "woohootysent", "woohootyout", "drawerfootprint", "hopscotchfootprint", "putdownherefirst", "petputdownfirst", "coldfireplace", "hackcancel", "forumreplyfirst", "overclockcancel", "reportonce", "reportcount", "talkcastghost", "penplayown", "laptopmouse", "labcoatkeep", "starlist", "ghostlook", "potionagain", "yardhost", "birthleftfollower", "pregdadback", "trasheatcancel", "petbathaway", "npcmoveinbusy", "couponorphan", "harplasers", "serenadeinuse", "serenadeputback", "tipjarqueued", "consoletogether", "dartsaccuse", "dartswalk", "dartstie", "horseshoewalk", "ringsretry", "weddinggather", "marryrefused", "weddingguestpartner", "weddingcakepick", "carryonfire", "carryonghost", "carryonpi", "carrychild", "carrygnome", "carrybanish", "carryspirit", "carrysnoop", "carrydust", "carryreport", "carryonlog", "stylistoffer", "stylistnoparent", "stylistsolicit", "makeoveragain", "clienthold", "renotraits", "renodark", "renoreview", "selfemployedwish", "datenoword", "datetripcancel", "datemovingon", "hostoutsidestuck", "jamcancelstay", "groupcarseats", "groupcarsecond", "vehrespecttrip", "groupfollowback", "skillreturn", "baitremember", "babymachineleft", "mealguestleft", "recyclerummagereset", "futurerummagecancel", "playlistkeep", "nanitejarleak", "buffpauseleak", "lasttip", "harpcolorkeep", "jamstereofree", "violinsoundstop", "readsleepgain", "sheetrelearn", "dancegainstop", "drillgnome", "innerbeautyabort", "skivviestest", "pollenpunch", "stallsleeper", "stallcleanfirst", "foalstallhungry", "petbedghost", "lookatsback", "arkbuilder", "minorpetwait", "stallgateportal", "stallleader", "raceplaceshown", "junglegymfull", "jumpfootprint", "exhibitionlate", "motivefillswap", "unbreakablemore", "graffitiqueue", "potionreset", "elixirwhy", "spikecredit", "alchsharexp", "cloneopposite", "masteralchbook", "alchspawnerfail", "alchcandlekeep", "rowboatseat", "boatgetinflag", "boatstowfree", "waterskiqueued", "waterskistandin", "hbentryplace", "hbautopilotload", "fvstandpick", "missingkeyremove", "emptylistguard", "emptypickend", "emptypickendhh", "npcstallfinished", "dooradjport", "dooradjporthh", "dooradjslot", "dooradjslothh", "dooradjsnap", "dooradjsnaphh", "dooradjjig", "dooradjjighh", "reachcensus", "reachskip", "reachskiphh", "elevgone", "elevgonehh", "elevcancelkeep", "elevcancelkeephh", "dognospot", "dognospothh", "holidayseasonlen", "firstclassnotice", "groupstudyseats", "studytonekeep", "workouttonekeep", "reportcardonce", "traitkeepneeds", "gradefreezekeep", "bookgnome", "gradestudy", "pregclasskeep", "murphyhalffree", "gradguestgone", "gradsoundonce", "movekeeproommates", "harpcolouralarm", "selfregcancel", "loadleftovers", "petadoptcaller", "roommatemarkgone", "woohooresetend", "skipwishsplit", "repairsmoke", "nectarshock", "chewcancel", "digsitelast", "raccoonwish", "cleanwishdone", "rabbitwoohoofx", "scratchwear", "oppturninown", "oppworkmoved", "oppgiverback", "oppphotocount", "oppstaylateagain", "oppdoubleall", "oppcheapest", "skeletonkeep", "samplekept", "caravancancel", "cavecancel", "cavebusy", "trailersting", "caravanfxreset", "autospeedswitch", "alarmpartner", "bedtakenover", "woohoosleepowner", "partnerbed", "bonehildastayin", "bonehildadismiss", "bonehildaorphan", "bonehildasituation", "lunacywitness", "moondiallight", "harvestmoonwish", "skittishdoganim", "skittishmoononly", "cprqueued", "competitionqueued", "hottubqueued", "turnqueued", "freshforall", "binwait", "secondtrip", "laundryskip", "toyskip", "billaway", "petwayout", "petpeeoutside", "sniffclock", "tricktraits", "ledhorsestays", "puppybowlsound", "grazefull", "dogfindpickup", "feedpetaway", "socialorders", "petjoinstalk", "hugkeepsgroup", "gohomeboat", "boathomereturn", "boathomepark", "boatreboard", "diveboatwait", "boatkidshome", "shorehouseboat", "npcboatowner", "babyneedfirst", "babyoneclaim", "babywalkone", "backtobed", "ownbedside", "otherownerbed", "borrowbed", "lastnightbed", "booksputaway", "bookreturn", "readstarted", "readwritten", "floortocrib", "infantexitfair", "letthemsleep", "servefoodhungry", "cribchoice", "toddlerbookgone", "nokidsfast", "sculptopppay", "sculptfinishedkeep", "icemeltkeep", "sculptstuckdone", "sculptclockreset", "npcsculptsell", "evremoveskip", "evthrowkeep", "photocollections", "phototripcount", "photoworldname", "photosubjectgone", "photoscorestuck", "photorawscore", "phototellnow", "photoand", "photofastscore", "lockeyremap", "stagechatcooldown", "proprietorjuice", "grouptickets", "simfestcrowd", "performerjobs", "stageabort", "djshowmusic", "stagelightrandom", "stagelayoutedit", "stageindoorroute", "stagepropsback", "houselights", "crowdsong", "crowdmime", "levitatemeter", "heckleonce", "singerguitar", "singagramkids", "tipsjig", "showidle", "gigendclean", "giglatestart", "singagramdays", "engagingmeter", "crowdwishown", "singercarryon", "savedstagego", "steadygigowner", "steadygigvenue", "steadygigday", "steadygigskip", "steadygigtime", "gigoldalarm", "stagelayoutown", "lampkeep", "itemstatekeep", "showlampgift", "lampquestagain", "raisedeadlist", "ltrorder", "geniefreehome", "gradestuck", "techgown", "latestgown", "gradfinale", "gradcleanup", "degreeage", "examskipped", "classtoolate", "consignreturnhh", "earlyconsign", "earlyrelic", "guestfoodleak", "loungenapsleep", "rocknapdone", "petputupitems", "petputupfree", "showerwoohoowait", "showerwoohoofail", "eggcancelkeep", "egghuntlate", "petadoptteen", "minifridgeline", "deskline", "facepainttrip", "tubboombox", "woohoopartnernext", "proclaimwait", "proclaimaway", "lecturelisten", "plumbobkeep", "gemcutown", "arcadefx", "gumballexact", "mummybearname", "nanitescreen", "arcadeseat", "borrowhorse", "guardasleep", "guardhouseroute", "lureempty", "contestplaces", "bakesalecancel", "bakesalepoor", "callpetpass", "tipexact", "moundtrout", "moundtwo", "pedestalwalk", "meteorindoors", "meteorwalkaway", "zapwalkfirst", "cloudraystay", "surgeryexact", "zapself", "karaokeskill", "duetskill", "departguard", "examcheatfreeze", "termdonefee", "dropoutfail", "synthwaiter", "tattoofunds" };
            foreach (string n in names)
            {
                if (a.Has(n)) { sw[n] = a.Bool(n, true); Util.SwitchesChanged(); }
                bool on;
                r[n] = sw.TryGetValue(n, out on) ? on : ModOn(n) ?? (n != "siteatchair" && n != "siteatchairhh" && n != "napseat" && n != "napseathh" && n != "tileguard" && n != "tileguardhh" && n != "resetcleanuplog" && n != "inusesweep" && n != "inusesweephh" && n != "inusesweeplog" && n != "boatroamcap" && n != "ladderfootshoo" && n != "ladderfootshoohh" && n != "commodmapfast" && n != "commodmapshadow" && n != "houseboatgangwayrescue" && n != "houseboatlegmemo" && n != "watchdogasyncshadow" && n != "watchdoglockskip" && n != "dancefloorlistdiag" && n != "boatgetoutdiag" && n != "boatgetoutguard" && n != "alarmtime" && n != "boatreplanlog" && n != "owresettime" && n != "autseengame" && n != "autunseenpacecredit" && n != "ageupswap" && n != "savecleanup" && n != "casgrid" && n != "casmemo" && n != "spatialcache" && n != "routablecache" && n != "stuckcheckbusy" && n != "stuckcheckasync" && n != "safespotcap" && n != "farthestsorted" && n != "indoorcap" && n != "unseenoutfitdefer" && n != "petidlerearm" && n != "petidletrace" && n != "petidleversion" && n != "petreactionclips" &&n != "fastreftable" && n != "cachedreflection" && n != "motivebar" && n != "buffgrid" && n != "namecache" && n != "detailprio" && n != "detailprioverify" && n != "hoursmemo" && n != "hoursmemoverify" && n != "venuememo" && n != "venuememoverify" && n != "permamemo" && n != "permamemoverify" && n != "buffremovenoop" && n != "catnamecache" && n != "catnamecacheverify" && n != "autroommemo" && n != "autroommemoverify" && n != "autslicetime" && n != "invcache" && n != "invcacheverify" && n != "caneearly" && n != "tooltipthrottle" && n != "safespotreuse" && n != "safespotreuseverify" && n != "wildflowerprobe" && n != "doormirror" && n != "autshadow" && n != "autshadowverify" && n != "autledger" && n != "replandefer" && n != "replanspread" && n != "unseenenv" && n != "unseenmotives" && n != "unseenbroadcast" && n != "unseenprobe" && n != "unseencost" && n != "unseentablecopy" && n != "unseencars" && n != "unseenpark" && n != "hhsearchprobe" && !n.StartsWith("overwatchspread") && n != "overwatchchain" && !n.StartsWith("errortrapspread") && !n.StartsWith("easpread") && n != "routesrc" && n != "legreplanskip" && n != "bouncerskip" && n != "idlememo" && n != "stuckchecknear" && n != "failrepeat" && n != "jobyield" && n != "drivertaskasync" && n != "stuckcheckown" && n != "overwatchstuckslice" && n != "seasonmarkercache" && n != "safespotyield" && n != "disposespread" && n != "overwatchstucknotice" && n != "owresethidden" && n != "preplancb" && n != "stuckcheckcap" && n != "unseenfbstuck" && n != "unseenfbplan" && n != "unseenfbteleport" && n != "unseenfbsites" && n != "unseenfbpre" && n != "unseenfbarrive" && n != "unseenfbleave" && n != "unseenfbtrip" && n != "unseenfbtriphold" && n != "unseenfbloopdet" && n != "unseenfbloopbreak" && n != "unseenfbfinish" && n != "unseenroute" && n != "posturepopcycle" && n != "seasonimposter" && n != "seasonimpostercold" && n != "preferredservice" && n != "socialworkeronlot" && n != "eanullguards" && n != "showstagethrowables" && n != "firepitchair" && n != "ageupkeepoutfits" && n != "outfitwaitpoll" && n != "bakesaleseller" && n != "deadrefguards" && n != "deadrefsweep" && n != "savecleanupaggressive" && n != "photosession" && n != "eggspot" && n != "graduationtable" && n != "jazzparam" && n != "buffupdate" && n != "carnoroute" && n != "ageupabort" && !n.StartsWith("autoff") && n != "autlive" && n != "autlivelate" && n != "autunseen" && n != "autunseencmp" && n != "unseenboat" && n != "unseenboatstart" && n != "autlivelod" && n != "autlivetune" && n != "autliveseen" && n != "autliveseendry" && !n.StartsWith("vac") && !n.StartsWith("wake") && n != "uniformbackup" && n != "menumaven" && n != "convturn" && n != "npcdriverpool" && n != "bookcarry" && n != "bookhand" && n != "bookhanddiag" && n != "goalhhexempt" && n != "errortrapsims" && n != "celebritydeadsim" && n != "seasonsdeadsim" && n != "ghostreactdeadsim" && n != "casuihandlers" && n != "errortraplookup" && n != "errortrapctl" && n != "dreamnodedeadsim" && n != "overwatchdeadsim" && n != "simrefsdeadsim" && n != "outfitwaitsaved" && n != "deadsimcount" && n != "deadsimhollow" && n != "dnpsubjectcache" && n != "hudunsub" && n != "mapviewkeep" && n != "tinyuieventreg" && n != "customctlsweep" && n != "exitcbsweep" && n != "dnppetkeys" && n != "dnpobjkeys" && n != "spawncapcount" && n != "spawncapprobe" && n != "routelen" && n != "vaclistenerpad" && n != "zdemptyout" && n != "zdemptyoutverify" && n != "decaymemo" && n != "decaymemoverify" && n != "socialsecondlook" && n != "lockeyremap" && n != "guestfoodleak"); // unset = the mod's tuning (all on by default except savecleanup, the CAS grid and the spatial cache)
            }
            // a switch name not in the list above is still passed to ts3fixes (ShortcutOn reads any name from this table), and
            // reported under "unlisted", so a new fix's switch never silently stays off because this list lagged behind
            Dictionary<string, object> unlisted = Util.Obj();
            foreach (string k in a.Keys)
            {
                if (Array.IndexOf(names, k) >= 0 || !(a.Raw(k) is bool)) continue;
                sw[k] = a.Bool(k, true);
                unlisted[k] = sw[k];
            }
            if (unlisted.Count > 0) r["unlisted"] = unlisted;
            // only a write is a change: the harness reads `patches` every 30 s, and a bump per read reset every per-generation state in
            // ts3fixes twice a minute (2026-12-04 worldlotsplit never finished a minute in 30 min). Listed names bump where they are set.
            if (unlisted.Count > 0) Util.SwitchesChanged();
            r["gohome_runs"] = c[0]; r["gohome_shortcuts"] = c[1]; r["gohome_no_spot"] = c[2]; r["gohome_loop_guard"] = c[3];
            r["rabbithole_calls"] = c[4]; r["rabbithole_shortcuts"] = c[5]; r["rabbithole_no_spot"] = c[6];
            string[] lotTrips = { "visit", "visitlot", "gotolot", "gotocommunity" };
            for (int i = 0; i < lotTrips.Length; i++)
            {
                r[lotTrips[i] + "_runs"] = c[7 + 3 * i];
                r[lotTrips[i] + "_shortcuts"] = c[8 + 3 * i];
                r[lotTrips[i] + "_no_spot"] = c[9 + 3 * i];
            }
            r["houseboat_shortcuts"] = c[21];
            r["broadcast_pulses"] = c[22];
            r["broadcast_skipped"] = c[23];
            r["backoff_plans"] = c[24]; r["backoff_failures"] = c[25]; r["backoff_shortcuts"] = c[26]; // skipped plans
            r["virtualhome_runs"] = c[27]; r["virtualhome_shortcuts"] = c[28];
            r["failreplan_off"] = c[29]; r["failreplan_shortcuts"] = c[30]; // route-fail walks skipped
            r["watchdog_shortcuts"] = c[31]; // stuck Sims reset or faded
            if (c.Length > 115615) { r["mindcontrolfx_would"] = c[115613]; r["mindcontrolfx_fixed"] = c[115614]; r["mindcontrolfx_errors"] = c[115615]; } // LostSocials.cs
            if (c.Length > 115618) { r["theoryballoon_would"] = c[115616]; r["theoryballoon_fixed"] = c[115617]; r["theoryballoon_errors"] = c[115618]; } // LostSocials.cs
            if (c.Length > 116325) { r["cleanwishdone_would"] = c[116323]; r["cleanwishdone_fixed"] = c[116324]; r["cleanwishdone_errors"] = c[116325]; } // DoneOnly.cs
            if (c.Length > 116328) { r["rabbitwoohoofx_would"] = c[116326]; r["rabbitwoohoofx_fixed"] = c[116327]; r["rabbitwoohoofx_errors"] = c[116328]; } // DoneOnly.cs
            if (c.Length > 116331) { r["scratchwear_would"] = c[116329]; r["scratchwear_fixed"] = c[116330]; r["scratchwear_errors"] = c[116331]; } // DoneOnly.cs
            if (c.Length > 116465) { r["caravancancel_would"] = c[116463]; r["caravancancel_fixed"] = c[116464]; r["caravancancel_errors"] = c[116465]; } // WoohooEnd.cs
            if (c.Length > 116468) { r["cavecancel_would"] = c[116466]; r["cavecancel_fixed"] = c[116467]; r["cavecancel_errors"] = c[116468]; } // WoohooEnd.cs
            if (c.Length > 116471) { r["cavebusy_would"] = c[116469]; r["cavebusy_fixed"] = c[116470]; r["cavebusy_errors"] = c[116471]; } // WoohooEnd.cs
            if (c.Length > 116474) { r["trailersting_would"] = c[116472]; r["trailersting_fixed"] = c[116473]; r["trailersting_errors"] = c[116474]; } // WoohooEnd.cs
            if (c.Length > 116477) { r["caravanfxreset_would"] = c[116475]; r["caravanfxreset_fixed"] = c[116476]; r["caravanfxreset_errors"] = c[116477]; } // WoohooEnd.cs
            if (c.Length > 116555) { r["autospeedswitch_would"] = c[116553]; r["autospeedswitch_fixed"] = c[116554]; r["autospeedswitch_errors"] = c[116555]; } // NightSpeed.cs
            if (c.Length > 116558) { r["alarmpartner_would"] = c[116556]; r["alarmpartner_fixed"] = c[116557]; r["alarmpartner_errors"] = c[116558]; } // NightSpeed.cs
            if (c.Length > 116605) { r["examcheatfreeze_would"] = c[116603]; r["examcheatfreeze_fixed"] = c[116604]; r["examcheatfreeze_errors"] = c[116605]; } // UniEnd.cs
            if (c.Length > 116608) { r["termdonefee_would"] = c[116606]; r["termdonefee_fixed"] = c[116607]; r["termdonefee_errors"] = c[116608]; } // UniEnd.cs
            if (c.Length > 116611) { r["dropoutfail_would"] = c[116609]; r["dropoutfail_fixed"] = c[116610]; r["dropoutfail_errors"] = c[116611]; } // UniEnd.cs
            if (c.Length > 5834) { r["modsubclass_stray_trips"] = c[5820]; r["modsubclass_woohoosnap"] = c[5821]; r["modsubclass_woohoosnap_would"] = c[5822]; r["modsubclass_facilityplan"] = c[5823]; r["modsubclass_facilityplan_would"] = c[5824]; r["modsubclass_deny_sub"] = c[5825]; r["modsubclass_conservative"] = c[5826]; r["modsubclass_sharelanes"] = c[5827]; r["modsubclass_sharelanes_would"] = c[5828]; r["modsubclass_stairflow"] = c[5829]; r["modsubclass_stairflow_would"] = c[5830]; r["modsubclass_service88"] = c[5831]; r["modsubclass_service88_would"] = c[5832]; r["modsubclass_fridgeshare"] = c[5833]; r["modsubclass_fridgeshare_would"] = c[5834]; } // docs/948
            if (c.Length > 32) r["stations_shortcuts"] = c[32]; // station detours skipped
            if (c.Length > 1381) { r["houseboatlegmemo_recorded"] = c[1378]; r["houseboatlegmemo_answered"] = c[1379]; r["houseboatlegmemo_answered_ms"] = c[1380]; r["houseboatlegmemo_exempt"] = c[1381]; } // docs/853 §2
            if (c.Length > 1391) { r["houseboatgangwayrescue_marked"] = c[1382]; r["houseboatgangwayrescue_rescued"] = c[1383]; r["houseboatgangwayrescue_refused"] = c[1384]; r["houseboatgangwayrescue_errors"] = c[1385]; r["houseboatgangwayrescue_refused_exempt"] = c[1386]; r["houseboatgangwayrescue_refused_houseboat"] = c[1387]; r["houseboatgangwayrescue_refused_hour"] = c[1388]; r["houseboatgangwayrescue_refused_busy"] = c[1389]; r["houseboatgangwayrescue_refused_lot_far_stale"] = c[1390]; r["houseboatgangwayrescue_refused_nospot"] = c[1391]; } // docs/853 §3
            if (c.Length > 1399) { r["boatroamcap_capped"] = c[1392]; r["boatroamcap_returns_pushed"] = c[1393]; r["boatroamcap_returns_failed"] = c[1394]; r["boatroamcap_exempt"] = c[1395]; r["boatroamcap_errors"] = c[1396]; r["boatroamcap_shore_reached"] = c[1397]; r["boatroamcap_service_logged"] = c[1398]; r["boatroamcap_night_or_motive"] = c[1399]; } // docs/853 §4
            if (c.Length > 14551) { r["holidayseasonlen_would_skipdone"] = c[14550]; r["holidayseasonlen_would_keeprunning"] = c[14551]; r["holidayseasonlen_fixed_skipdone"] = c[13660]; r["holidayseasonlen_fixed_keeprunning"] = c[13661]; r["holidayseasonlen_movedpast"] = c[13662]; r["holidayseasonlen_errors"] = c[13663]; } // HolidaySeasonLen.cs
            if (c.Length > 14180) { r["guestfoodleak_would"] = c[14180]; r["guestfoodleak_fixed"] = c[13425]; r["guestfoodleak_kept"] = c[13426]; r["guestfoodleak_errors"] = c[13427]; } // GuestFoodLeak.cs
            if (c.Length > 36) { r["watchdog_home_none"] = c[33]; r["watchdog_home_shell"] = c[34]; r["watchdog_home_house"] = c[35]; r["watchdog_second"] = c[36]; } // watchdog home kinds (none = faded), second resets in a day
            if (c.Length > 39) { r["safespot_hits"] = c[37]; r["safespot_misses"] = c[38]; r["safespot_checks"] = c[39]; } // SafeSpot verdict cache; checks = full route plans run
            if (c.Length > 43) { r["savecleanup_pairs"] = c[40]; r["savecleanup_minisims"] = c[41]; r["savecleanup_runs"] = c[42]; r["savecleanup_skipped"] = c[43]; }
            if (c.Length > 45) { r["overwatch_checks"] = c[44]; r["overwatch_yields"] = c[45]; } // NRaas Stuck Check plans seen / spread to their own tick
            if (c.Length > 51) { r["watchdog_idle_unroutable"] = c[46]; r["watchdog_idle_hidden_room"] = c[47]; r["watchdog_idle_stationary"] = c[48]; r["watchdog_route_fails"] = c[49]; r["watchdog_idle_verdicts"] = c[50]; r["watchdog_route_fail_sims"] = c[51]; } // watchdog idle cases (switch watchdogidle): resets per case, routability verdicts asked, Sims with failing plans tracked
            if (c.Length > 4039) { r["watchdog_ocean_skipped"] = c[4036]; r["watchdog_ocean_seen_off"] = c[4037]; r["watchdog_failcap_refused"] = c[4038]; r["watchdog_failcap_seen_off"] = c[4039]; } // watchdogocean / watchdogfailcap (RouteFixes.cs)
            if (c.Length > 4429) { r["blockeduse_would"] = c[4415]; r["blockeduse_fixed_near"] = c[4417]; r["blockeduse_fixed_clip"] = c[4418]; r["blockeduse_fixed_snapin"] = c[4419];
                r["blockeduse_fixed_snapout"] = c[4420]; r["blockeduse_snapout_found"] = c[4428]; r["blockeduse_no_slot"] = c[4424]; r["blockeduse_errors"] = c[4426]; } // BlockedUse.cs
            if (c.Length > 52) r["savecleanup_lifeevent_lists"] = c[52]; // empty life-event lists trimmed (docs/14 7a)
            if (c.Length > 53) r["savecleanup_snapshots"] = c[53]; // old memory pictures removed by the snapshot cap (docs/14 7b)
            if (c.Length > 55) { r["portaladaptor_unsubscribes"] = c[54]; r["savecleanup_route_callbacks"] = c[55]; } // route adaptor leak on ocean/houseboat portals (docs/09 section 5)
            if (c.Length > 58) { r["asyncroute_started"] = c[56]; r["asyncroute_yields"] = c[57]; r["asyncroute_pollcap"] = c[58]; } // async route plans (docs/18, ts3native [RouteAsync])
            if (c.Length > 5899)  // TaxiWarm.cs / ShoreMemo.cs (docs/910)
            {
                string[] tw = { "taxiwarm_loads", "taxiwarm_built", "taxiwarm_load_us", "taxiwarm_errors", "npcdriver_calls", "npcdriver_new", "npcdriver_new_us", "npcdriver_new_max_us", "npcdriver_reuse_us" };
                for (int i = 0; i < tw.Length; i++) r[tw[i]] = c[5880 + i];
                string[] sm = { "shore_calls", "shore_ea_calls", "shore_hits", "shore_ea_us", "shore_ea_max_us", "shore_ea_over100ms", "shore_verify_mismatch", "shore_expired", "shore_errors" };
                for (int i = 0; i < sm.Length; i++) r[sm[i]] = c[5890 + i];
                string[] sv = { "servicewarm_loads", "servicewarm_added", "servicewarm_load_us", "servicewarm_errors", "servicewarm_pools", "servicewarm_max_us", "service_add_play", "service_add_play_us", "service_add_play_max_us", "servicewarm_pools_short" };
                if (c.Length > 5909) for (int i = 0; i < sv.Length; i++) r[sv[i]] = c[5900 + i];
                string[] sc = { "servicechurn_gone", "servicechurn_disposed", "servicechurn_household", "servicechurn_dead", "servicechurn_age", "servicechurn_other", "servicechurn_errors" };
                if (c.Length > 5916) for (int i = 0; i < sc.Length; i++) r[sc[i]] = c[5910 + i];
            }
            if (c.Length > 5709) { r["reachskip_would"] = c[5704]; r["reachskip_fixed"] = c[5700]; r["reachskiphh_fixed"] = c[5701]; r["reachskip_errors"] = c[5451]; r["reachcensus_predicted"] = c[5442]; r["reachcensus_right_locked"] = c[5446]; r["reachcensus_wrong"] = c[5447]; } // ReachCensus.cs (docs/904)
            if (c.Length > 5123) { r["castfill_fills"] = c[5120]; r["castfill_tiles"] = c[5121]; r["castfill_yields"] = c[5122]; r["castfill_names_skipped"] = c[5123]; }
            if (c.Length > 16152) { r["svcleavealarm_maidskipped"] = c[10650]; r["svcleavealarm_sitterskipped"] = c[10651]; r["svcleavealarm_sitterremoved"] = c[10652]; r["svcleavealarm_errors"] = c[10653]; r["svcleavealarm_would"] = c[16151]; r["svcleavealarm_sitterwould"] = c[16152]; } // SvcLeaveAlarm.cs (docs/12100)
            if (c.Length > 7979) { r["fireclip_cases"] = c[7960]; r["fireclip_would"] = c[7961]; r["fireclip_exempt"] = c[7962]; r["fireclip_near_walks"] = c[7963]; r["fireclip_normal_place"] = c[7964]; r["fireclip_clip_room"] = c[7965]; r["fireclip_clip_any"] = c[7966]; r["fireclip_clip_seen"] = c[7967]; r["fireclip_snaps"] = c[7968]; r["fireclip_snaps_faded"] = c[7969]; r["fireclip_gave_up"] = c[7970]; r["fireclip_put_out"] = c[7971]; r["fireclip_errors"] = c[7972]; r["fireclip_stalled"] = c[7973]; r["fireclip_doorway"] = c[7974]; r["fireclip_advances"] = c[7975]; r["fireclip_rooms_cleared"] = c[7976]; r["fireclip_react_repaired"] = c[7977]; r["fireclip_react_would"] = c[7978]; r["fireclip_react_kept"] = c[7979]; if (c.Length > 7982) { r["fireclip_react_flee"] = c[7980]; r["fireclip_react_ring"] = c[7981]; r["fireclip_react_stay"] = c[7982]; } } // fireclip (docs/629)
            if (c.Length > 8981) { r["fireclip_react_only"] = c[8980]; r["fireclip_react_released"] = c[8981]; }
            if (c.Length > 8019) { r["reachuse2_cases"] = c[8000]; r["reachuse2_would"] = c[8001]; r["reachuse2_exempt"] = c[8002]; r["reachuse2_grace"] = c[8003]; r["reachuse2_repair"] = c[8004]; r["reachuse2_clip"] = c[8005]; r["reachuse2_near"] = c[8006]; r["reachuse2_snap"] = c[8007]; r["reachuse2_snap_unseen"] = c[8008]; r["reachuse2_kept"] = c[8009]; r["reachuse2_cooling"] = c[8010]; r["reachuse2_stopped"] = c[8011]; r["reachuse2_handover"] = c[8012]; r["reachuse2_hand_kept"] = c[8013]; r["reachuse2_errors"] = c[8014]; r["reachuse2_fire"] = c[8015]; r["reachuse2_food"] = c[8016]; r["reachuse2_kitchen"] = c[8017]; r["reachuse2_carry"] = c[8018]; r["reachuse2_slot"] = c[8019]; } // ReachAssist.cs
            if (c.Length > 8506) { r["vhomefadewalk_walked"] = c[8500]; r["vhomefadewalk_would"] = c[8501]; r["vhomefadewalk_ea_fade"] = c[8502]; r["vhomefadewalk_no_spot"] = c[8503]; r["vhomefadewalk_errors"] = c[8504]; r["vhomenodest_plans"] = c[8505]; r["vhomefadewalk_lines"] = c[8506]; } // VhomeFadeWalk.cs, Fixes.cs [8500-8509]
            if (c.Length > 7894) { r["stairstop_events"] = c[7880]; r["stairstop_go"] = c[7881]; r["stairstop_would"] = c[7882]; r["stairstop_exempt"] = c[7883]; r["stairstop_kept_object"] = c[7884]; r["stairstop_kept_far"] = c[7885]; r["stairstop_stops"] = c[7886]; for (int k = 0; k < 5; k++) r["stairstop_kill" + k] = c[7887 + k]; r["stairstop_errors"] = c[7892]; r["stairstop_stops_hh"] = c[7893]; r["stairstop_stops_after_go"] = c[7894]; } // StairStop.cs
            if (c.Length > 7807) { r["stairchain_exit"] = c[7800]; r["stairchain_exit_would"] = c[7801]; r["stairchain_stop"] = c[7802]; r["stairchain_stop_would"] = c[7803]; r["stairchain_exempt"] = c[7804]; r["stairchain_carried"] = c[7805]; r["stairchain_carry_would"] = c[7806]; r["stairchain_errors"] = c[7807]; } // StairChain.cs
            if (c.Length > 4699) { r["stairflow_uses"] = c[4692]; r["stairflow_no_stop"] = c[4693]; r["stairflow_would"] = c[4694]; r["stairflow_kept"] = c[4695]; r["stairflow_no_start"] = c[4696]; r["stairflow_exit_would"] = c[4697]; r["stairflow_exempt"] = c[4698]; r["stairflow_errors"] = c[4699]; } // StairFlow.cs
            if (c.Length > 7779) { r["stairadj_cases"] = c[7760]; r["stairadj_would"] = c[7761]; r["stairadj_tried"] = c[7762]; r["stairadj_ok"] = c[7763]; r["stairadj_still"] = c[7764]; r["stairadj_lock_kept"] = c[7765]; r["stairadj_sim_kept"] = c[7766]; r["stairadj_exempt"] = c[7767]; r["stairobjpass_asks"] = c[7768]; r["stairobjpass_passed"] = c[7769]; r["stairobjpass_would"] = c[7770]; r["stairobjpass_exempt"] = c[7771]; r["stairreset_ended"] = c[7772]; r["stairreset_would"] = c[7773]; r["stairreset_exempt"] = c[7774]; r["stairreset_cam_off"] = c[7775]; r["stairreset_cam_would"] = c[7776]; r["stairnear_errors"] = c[7777]; r["stairnear_lines"] = c[7778]; r["stairnear_checks"] = c[7779]; } // StairNear.cs
            if (c.Length > 5364) { r["castquick_fills"] = c[5360]; r["castquick_color_yields_skipped"] = c[5361]; r["castquick_last_work_ms"] = c[5362]; r["castquick_last_yields"] = c[5363]; r["castquick_tail_yields_skipped"] = c[5364]; }
            if (c.Length > 5367) { r["castcolornow_applied"] = c[5366]; r["castcolornow_busy"] = c[5367]; }
            if (c.Length > 61) { r["casgrid_fills"] = c[59]; r["casmemo_hits"] = c[60]; r["casmemo_lookups"] = c[61]; } // CAS hair/makeup incremental fills, hair preset cache (docs/21)
            if (c.Length > 64) { r["spatialcache_hits"] = c[62]; r["spatialcache_misses"] = c[63]; r["spatialcache_clears"] = c[64]; } // lot object query cache: hits, native lot walks, clears on object destroy (docs/20)
            if (c.Length > 67) { r["routablecache_hits"] = c[65]; r["routablecache_plans"] = c[66]; r["stuckcheck_busy_skipped"] = c[67]; } // fewer route plans (FewerPlans.cs, docs/04a section 7)
            if (c.Length > 70) { r["reftable_converted"] = c[68]; r["reftable_max_entries"] = c[69]; r["reftable_grows"] = c[70]; } // fast ReferenceHashtable (RefTable.cs)
            if (c.Length > 73) { r["typecache_started"] = c[71]; r["typecache_hits"] = c[72]; r["typecache_stored"] = c[73]; } // serializer per-type answer cache (CachedReflection.cs)
            if (c.Length > 79) { r["motivebar_cached"] = c[74]; r["motivebar_loads"] = c[75]; r["buffgrid_inplace"] = c[76]; r["buffgrid_rebuilds"] = c[77]; r["namecache_hits"] = c[78]; r["namecache_misses"] = c[79]; } // HUD caches (UiCaches.cs, docs/49), Sim name cache (NameCache.cs, docs/54)
            if (c.Length > 82) { r["detailprio_hits"] = c[80]; r["detailprio_sets"] = c[81]; r["detailprio_mismatches"] = c[82]; } // lot detail priority from one lot set per tick (ScriptHotSpots.cs, docs/74)
            if (c.Length > 84) { r["caneearly_skipped"] = c[83]; r["caneearly_passed"] = c[84]; } // cane-walk checks answered without the inventory search / run by the game (ScriptHotSpots.cs, docs/74)
            if (c.Length > 87) { r["hoursmemo_hits"] = c[85]; r["hoursmemo_misses"] = c[86]; r["hoursmemo_mismatches"] = c[87]; } // lot hours of operation memo per tick (ScriptHotSpots.cs, docs/74)
            if (c.Length > 92) { r["safespotreuse_hits"] = c[90]; r["safespotreuse_searches"] = c[91]; r["safespotreuse_mismatches"] = c[92]; } // SafeSpot placements from a stored FindGoodLocation result / native searches run / verify: a fresh search found another spot
            if (c.Length > 89) { r["tooltipthrottle_skipped"] = c[88]; r["tooltipthrottle_walks"] = c[89]; } // tooltip window walks skipped while the cursor rests / run (ScriptHotSpots.cs, docs/74)
            if (c.Length > 98) { r["wildflower_fires"] = c[93]; r["wildflower_tries"] = c[94]; r["wildflower_placed"] = c[95]; r["wildflower_failed"] = c[96]; r["wildflower_maxms"] = c[97]; r["wildflower_saveaborts"] = c[98]; } // spring wildflower drain (docs/110): fires that took a lot, tries, placed, failed, longest fire/slice ms, save aborts
            if (c.Length > 105) { r["doormirror_imports"] = c[102]; r["doormirror_invalidations"] = c[103]; r["doormirror_builds"] = c[104]; r["doormirror_refused"] = c[105]; } // P3 door mirror (DoorMirror.cs, docs/105 §10.5): CommonDoor.ImportContent postfixes, lot invalidations, lot tables built, builds refused (a door not readable)
            if (c.Length > 121) { r["autshadow_a0"] = c[106]; r["autshadow_a1"] = c[107]; r["autshadow_a2"] = c[108]; r["autshadow_a3"] = c[109]; r["autshadow_a4"] = c[110]; r["autshadow_a5"] = c[111]; r["autshadow_l_pairs"] = c[112]; r["autshadow_l_equal"] = c[113]; r["autshadow_l_testagree"] = c[114]; r["autshadow_l_top1agree"] = c[115]; r["autshadow_skips"] = c[116]; r["autshadow_warmin"] = c[117]; r["autshadow_requests"] = c[118]; r["autshadow_busy"] = c[119]; r["autshadow_guardskips"] = c[120]; r["autshadow_exceptions"] = c[121]; } // [AutShadow] pilot (AutShadow.cs, docs/122 §5): Mode R classes, Mode W L report, request and skip counts
            if (c.Length > 126) { r["autshadow_sf_skips"] = c[122]; r["autshadow_gm4_methods"] = c[123]; r["autshadow_gm4_us"] = c[124]; r["autshadow_gm4_foreign"] = c[125]; r["autshadow_gm5_types"] = c[126]; }
            if (c.Length > 2002) r["uniformbackup_cleared"] = c[2002]; // UniformBackup.cs, issue #101, docs/502
            if (c.Length > 2014) r["nullservice_dropped"] = c[2014]; // NullService.cs, docs/504
            if (c.Length > 2015) r["rabbitholedoor_skipped"] = c[2015]; // RabbitHoleDoor.cs, docs/505
            if (c.Length > 2030) { r["photosession_dropped"] = c[2026]; r["photosession_ended"] = c[2027]; r["photosession_load_ended"] = c[2028]; r["eggspot_refused"] = c[2029]; r["graduationtable_no_table"] = c[2030]; } // docs/508
            if (c.Length > 2036) { r["jazzparam_seen"] = c[2035]; r["jazzparam_caught"] = c[2036]; } // JazzParam.cs, docs/511
            if (c.Length > 784) { r["unseen_refresh_run"] = c[778]; r["unseen_refresh_us"] = c[779]; r["unseen_refresh_gap_lt1"] = c[780]; r["unseen_refresh_gap_lt5"] = c[781]; r["unseen_refresh_gap_lt15"] = c[782]; r["unseen_refresh_gap_lt30"] = c[783]; r["unseen_refresh_gap_ge30"] = c[784]; } // UnseenThrottle.cs, docs/245
            if (c.Length > 849) { r["unseenboat_gate"] = c[836]; r["unseenboat_seen"] = c[837]; r["unseenboat_unseen"] = c[838]; r["unseenboat_shortcuts"] = c[839]; r["unseenboat_no_spot"] = c[840]; r["unseenboat_rj_route"] = c[841]; r["unseenboat_rj_sim"] = c[842]; r["unseenboat_houseboat"] = c[843]; r["unseenboat_rj_owned"] = c[844]; r["unseenboat_candidates"] = c[845]; r["unseenboat_released_seen"] = c[846]; r["unseenboat_rj_goal"] = c[847]; r["unseenboat_max_hold_min"] = c[848]; r["unseenboat_rj_unknown"] = c[849]; }
            if (c.Length > 853) { r["unseenboatstart_candidates"] = c[850]; r["unseenboatstart_shortcuts"] = c[851]; r["unseenboatstart_no_spot"] = c[852]; r["unseenboatstart_left_dirty"] = c[853]; } // docs/248 §10 // docs/248
            if (c.Length > 1269) { r["boattaximemo_recorded"] = c[1264]; r["boattaximemo_boatoff"] = c[1265]; r["boattaximemo_boatoff_ok"] = c[1266]; r["boattaximemo_answered"] = c[1267]; r["boattaximemo_answered_ms"] = c[1268]; r["boattaximemo_refused"] = c[1269]; } // BoatTaxiMemo.cs, docs/851
            if (c.Length > 1481) { r["safespotdedupe_same"] = c[1476]; r["safespotdedupe_other"] = c[1477]; r["safespotdedupe_none"] = c[1478]; r["safespotdedupe_after_none"] = c[1479]; r["safespotdedupe_stopped"] = c[1480]; r["safespotdedupe_second_skipped"] = c[1481]; }
            if (c.Length > 1455) { r["rabbitholedirect_asked"] = c[1441]; r["rabbitholedirect_entered"] = c[1442]; r["rabbitholedirect_noproxy"] = c[1443]; r["rabbitholedirect_followers"] = c[1444]; r["rabbitholedirect_posture"] = c[1445]; r["rabbitholedirect_seen_scope"] = c[1446]; r["rabbitholedirect_door_view"] = c[1447]; r["rabbitholedirect_before_no"] = c[1448]; r["rabbitholedirect_moved"] = c[1449]; r["rabbitholedirect_exit_reason"] = c[1450]; r["rabbitholedirect_anim_failed"] = c[1451]; r["rabbitholedirect_faded"] = c[1452]; r["rhoutside_calls"] = c[1453]; r["rhoutside_placed"] = c[1454]; r["rhoutside_no_spot"] = c[1455]; }
            if (c.Length > 1470) { r["unseenlanesnap_asked"] = c[1456]; r["unseenlanesnap_snapped"] = c[1457]; r["unseenlanesnap_near"] = c[1458]; r["unseenlanesnap_refused_shape"] = c[1459]; r["unseenlanesnap_refused_nextpath"] = c[1460]; r["unseenlanesnap_refused_scope"] = c[1461]; r["unseenlanesnap_refused_badpoint"] = c[1462]; r["unseenlanesnap_refused_spot"] = c[1463]; r["unseenlanesnap_refused_seen"] = c[1464]; r["unseenlanesnap_errors"] = c[1465]; r["unseenlanesnap_longest_cm"] = c[1466]; r["unseenlanesnap_elevator"] = c[1467]; r["unseenlanesnap_door"] = c[1468]; r["unseenlanesnap_other"] = c[1469]; r["unseenlanesnap_elevator_cab"] = c[1470]; }
            if (c.Length > 1475) { r["unseenlegsnap_asked"] = c[1471]; r["unseenlegsnap_not_unseen"] = c[1472]; r["unseenlegsnap_path1_not_walk"] = c[1473]; r["unseenlegsnap_spot_refused"] = c[1474]; r["unseenlegsnap_snapped"] = c[1475]; }
            if (c.Length > 1420) { r["stagedarrival_asked"] = c[1400]; r["stagedarrival_placed"] = c[1401]; r["stagedarrival_scope"] = c[1402]; r["stagedarrival_colour_unknown"] = c[1403]; r["stagedarrival_no_candidate"] = c[1404]; r["stagedarrival_too_short"] = c[1405]; r["stagedarrival_tested"] = c[1406]; r["stagedarrival_loop_guard"] = c[1407]; r["stagedarrival_placed_lottrip"] = c[1408]; r["stagedarrival_placed_gohome"] = c[1409]; r["stagedarrival_placed_rabbithole"] = c[1410]; r["stagedarrival_hold_gave_up"] = c[1411]; r["stagedarrival_ref_inside_lot"] = c[1412]; r["stagedarrival_ref_water"] = c[1413]; r["stagedarrival_ref_seen"] = c[1414]; r["stagedarrival_ref_colour"] = c[1415]; r["stagedarrival_ref_unroutable"] = c[1416]; r["stagedarrival_ring_rescue"] = c[1417]; r["stagedarrival_entry_placed"] = c[1418]; r["stagedarrival_entry_tested"] = c[1419]; r["stagedarrival_sim_colour"] = c[1420]; }
            if (c.Length > 1430) { r["icecreamdirect_calls"] = c[1421]; r["icecreamdirect_skipped"] = c[1422]; r["icecreamdirect_would_skip"] = c[1423]; r["icecreamdirect_truck_seen"] = c[1424]; r["icecreamdirect_spot_seen"] = c[1425]; r["icecreamdirect_household_lot"] = c[1426]; r["icecreamdirect_fallback"] = c[1427]; r["icecreamdirect_ending_service"] = c[1428]; r["icecreamdirect_routing"] = c[1429]; r["icecreamdirect_community_spot"] = c[1430]; }
            if (c.Length > 1440) { r["nearvenue_asked"] = c[1431]; r["nearvenue_lowered"] = c[1432]; r["nearvenue_raised"] = c[1433]; r["nearvenue_kept"] = c[1434]; r["nearvenue_out_of_scope"] = c[1435]; r["nearvenue_no_venue_type"] = c[1436]; r["nearvenue_water"] = c[1437]; r["nearvenue_colour_unknown"] = c[1438]; r["nearvenue_worker_aborts"] = c[1439]; r["nearvenue_groups"] = c[1440]; }
            if (c.Length > 1584) // docs/330 our loop cost: deadrefsweep per phase, cadence gates, snapshot; viewer push wakes and sends
            {
                for (int p = 0; p < 15; p++) { r["deadrefsweep_p" + (p + 1) + "_ms"] = c[1543 + p]; r["deadrefsweep_p" + (p + 1) + "_items"] = c[1558 + p]; }
                r["deadrefcadence_desc_skipped"] = c[1573]; r["deadrefcadence_sim_skipped"] = c[1574]; r["deadrefcadence_snapshots"] = c[1575]; r["deadrefcadence_snapshot_objects"] = c[1576];
                if (c.Length > 1833) { r["simresetalarms_world"] = c[1828]; r["simresetalarms_other"] = c[1829]; r["simresetalarms_kept"] = c[1830]; r["simresetalarms_listdrops"] = c[1831]; r["simresetalarms_sl_live_skips"] = c[1832]; r["simresetalarms_errors"] = c[1833]; }  // SimResetAlarms.cs (docs/357)
                r["viewerpush_wakes"] = c[1577]; r["viewerpush_ms"] = c[1578]; r["viewerpush_max_wake_us"] = c[1579]; r["viewerpush_table_sends"] = c[1580];
                r["viewerpush_actor_walks"] = c[1581]; r["viewerpush_held_sends"] = c[1582]; r["viewerpush_actors_walked"] = c[1583]; r["viewerpush_walks_skipped"] = c[1584];
                if (c.Length > 1661) { r["deadrefexact_partitions"] = c[1658]; r["deadrefexact_partition_objects"] = c[1659]; r["deadrefexact_shared_lists"] = c[1660]; r["deadrefexact_rereads"] = c[1661]; } // docs/334
                if (c.Length > 1670) { r["deadrefexact_verify_lists"] = c[1669]; r["deadrefexact_verify_diff"] = c[1670]; } // docs/334
                if (c.Length > 1679) { r["deadrefdelta_passes"] = c[1671]; r["deadrefdelta_stepped"] = c[1672]; r["deadrefdelta_index"] = c[1673]; r["deadrefdelta_adds"] = c[1674]; r["deadrefdelta_prunes"] = c[1675]; r["deadrefdelta_seeds"] = c[1676]; r["deadrefdelta_verify_checked"] = c[1677]; r["deadrefdelta_verify_miss"] = c[1678]; r["deadrefdelta_unseeded_off"] = c[1679]; } // docs/336
                if (c.Length > 1698) { r["deadrefdelta_by_sim"] = c[1680]; r["deadrefdelta_by_desc"] = c[1681]; r["deadrefdelta_unkeyed"] = c[1682]; r["deadrefdelta_use_set"] = c[1683]; r["deadrefdelta_high_entries"] = c[1684]; r["deadrefdelta_high_use"] = c[1685]; r["deadrefdelta_sims_marked"] = c[1686]; r["deadrefdelta_descs_marked"] = c[1687]; r["deadrefdelta_from_keys"] = c[1688]; r["deadrefdelta_from_unkeyed"] = c[1689]; r["deadrefdelta_slim_walked"] = c[1690]; r["deadrefdelta_pruned"] = c[1691]; r["deadrefdelta_verify_use_miss"] = c[1692]; r["deadrefdelta_verify_stale"] = c[1693]; r["deadrefdelta_verify_outside_snapshot"] = c[1694]; r["deadrefdelta_resets"] = c[1695]; r["deadrefdelta_overflows"] = c[1696]; r["deadrefdelta_verify_over_live"] = c[1697]; r["deadrefdelta_slim_passes"] = c[1698]; } // docs/336 hybrid index + slim use
                if (c.Length > 1757) { r["deadrefdescrev_runs"] = c[1744]; r["deadrefdescrev_stepped"] = c[1745]; r["deadrefdescrev_index"] = c[1746]; r["deadrefdescrev_holders"] = c[1747]; r["deadrefdescrev_notes"] = c[1748]; r["deadrefdescrev_seeds"] = c[1749]; r["deadrefdescrev_verify_checked"] = c[1750]; r["deadrefdescrev_verify_miss"] = c[1751]; r["deadrefdescrev_verify_extra"] = c[1752]; r["deadrefdescrev_unseeded_off"] = c[1753]; r["deadrefdescrev_pruned"] = c[1754]; r["deadrefdescrev_resets"] = c[1755]; r["deadrefdescrev_overflows"] = c[1756]; r["deadrefdescrev_high"] = c[1757]; } // docs/333 LC-7
                if (c.Length > 1769) { r["deadrefdescrev_writers_coworkers"] = c[1758]; r["deadrefdescrev_writers_formerboss"] = c[1759]; r["deadrefdescrev_writers_chess"] = c[1760]; r["deadrefdescrev_writers_pregnancy"] = c[1761]; r["deadrefdescrev_untrusted"] = c[1762]; r["deadrefdescrev_scan_assemblies"] = c[1763]; r["deadrefdescrev_scan_methods"] = c[1764]; r["deadrefdescrev_scan_unreadable"] = c[1765]; r["deadrefdescrev_scan_us"] = c[1766]; r["deadrefdescrev_preg_notes"] = c[1767]; r["deadrefdescrev_import_holds"] = c[1768]; r["deadrefdescrev_kind_steps"] = c[1769]; } // docs/336 §11 LC-7b
                if (c.Length > 1775) { r["deadrefdescrev_scan_unresolved"] = c[1770]; r["deadrefdescrev_scan_reflection"] = c[1771]; r["deadrefdescrev_pins_hooked"] = c[1772]; r["deadrefdescrev_pins_mismatch"] = c[1773]; r["deadrefdescrev_pins_refused"] = c[1774]; r["deadrefdescrev_pins_nohook"] = c[1775]; } // docs/336 §12 LC-7c
                if (c.Length > 1777) { r["deadrefdescrev_dirty_seeds"] = c[1776]; r["deadrefdescrev_dirty_marks"] = c[1777]; } // docs/336 §13 LC-7d
                if (c.Length > 1779) { r["deadrefdescrev_sim_hours"] = c[1778]; r["deadrefdescrev_dirty_max_per_simh"] = c[1779]; r["deadrefdescrev_dirty_per_simh_x100"] = c[1778] > 0 ? c[1776] * 100 / c[1778] : 0; } // docs/336 §14 LC-7e
                if (c.Length > 1726) { r["deadrefpin_opens"] = c[1707]; r["deadrefpin_ids_stepped"] = c[1708]; r["deadrefpin_attached"] = c[1709]; r["deadrefpin_open"] = c[1710]; r["deadrefpin_high_open"] = c[1711]; r["deadrefpin_dead_dropped"] = c[1712]; r["deadrefpin_all_passes"] = c[1713]; r["deadrefpin_overflows"] = c[1714]; r["deadrefperlot_gathers"] = c[1715]; r["deadrefperlot_gathered"] = c[1716]; r["deadrefperlot_index"] = c[1717]; r["deadrefperlot_high_entries"] = c[1718]; r["deadrefperlot_lots"] = c[1719]; r["deadrefperlot_seeds"] = c[1720]; r["deadrefperlot_notes"] = c[1721]; r["deadrefperlot_drops"] = c[1722]; r["deadrefperlot_verify_miss"] = c[1723]; r["deadrefperlot_verify_extra"] = c[1724]; r["deadrefperlot_verify_over_live"] = c[1725]; r["deadrefperlot_gather_us"] = c[1726]; } // docs/336 §9
            }
            if (c.Length > 1529) { r["capaut_capped"] = c[1518]; r["capaut_capped_objs"] = c[1519]; r["capaut_capped_pairs"] = c[1520]; r["capaut_objs_hw"] = c[1521]; r["capaut_pairs_hw"] = c[1522]; r["capnearvenue_over"] = c[1523]; r["capnearvenue_hw"] = c[1524]; r["capspawnerskip_hw"] = c[1525]; r["capspawnerskip_clears"] = c[1526]; r["capbackoff_hw"] = c[1527]; r["capbackoff_clears"] = c[1528]; r["capcookclick_hw"] = c[1529]; } // docs/321 lane 0 (Caps.cs)
            if (c.Length > 1922) // SimDescIndex.cs (docs/359)
            {
                string[] sdi = { "calls", "hits", "misses", "game", "urn_candidates", "rebuilds", "entries", "high_entries", "urns", "writer_notes", "moved", "walk_saved_k", "urn_queries_saved",
                    "shadow", "find_mismatch", "shadow_hit_us", "shadow_hit_walked", "shadow_miss_us", "shadow_misses", "untrusted", "errors", "ready", "urn_seeds" };
                for (int i = 0; i < sdi.Length; i++) r["simdescindex_" + sdi[i]] = c[1899 + i];
            }
            if (c.Length > 1535) { r["instprobe_events"] = c[1530]; r["instprobe_destroys"] = c[1531]; r["instprobe_startuponly"] = c[1532]; r["instprobe_lines_dropped"] = c[1533]; r["instprobe_errors"] = c[1534]; r["instprobe_native_on"] = c[1535]; }  // docs/325
            {
            }
            {
            }
            {
            }
            if (c.Length > 116287) { r["loadleftovers_would"] = c[116283]; r["loadleftovers_fixed"] = c[116284]; r["loadleftovers_errors"] = c[116285]; r["loadleftovers_quits"] = c[116286]; r["loadleftovers_notes"] = c[116287]; } // LoadLeftovers.cs
            if (c.Length > 5499) // docs/909 [5490-5499]: outfitwaitsavedcache (hpOwcVerifyMissed is information, docs/909 §8), hourlyspread, partnerpullidle, alarmquitremove
            {
                string[] hpn = { "hpOwcCached", "hpOwcWalks", "hpOwcVerifySeen", "hpOwcVerifyMissed", "hpSpreadRuns", "hpSpreadBusy", "hpPpIdled", "hpPpIdleScans", "hpAqrRemoved", "hpAqrQuits" };
                for (int hpi = 0; hpi < hpn.Length; hpi++) r[hpn[hpi]] = c[5490 + hpi];
            }
            if (c.Length > 5501) { r["hpOwcVerifyEndMissed"] = c[5500]; r["hpOwcVerifyStale"] = c[5501]; }  // docs/909 §8: outfitwaitsavedcacheverify, both must stay 0
            {
            }
            {
            }
            {
            }
            {
            }
            {
            }
            if (c.Length > 1897) // docs/358 far features, names as docs/351 §6: farHold* [1834-1847] (+ the shared ownerConflict), farHub* [1848-1855], farobj* [1856-1897]
            {
                r["farHoldLots"] = c[1834]; r["farHoldLotsHigh"] = c[1835]; r["farHoldSims"] = c[1836]; r["farHoldParks"] = c[1837]; r["farHoldReleases"] = c[1838]; r["farHoldReleaseAlls"] = c[1839]; r["ownerConflict"] = c[1840]; r["farHoldSkipped"] = c[1841]; r["farHoldWould"] = c[1842]; r["farHoldEvicted"] = c[1843]; r["farHoldRefused"] = c[1844]; r["farHoldPassBlocked"] = c[1845]; r["farHoldErrors"] = c[1846]; r["farHoldGone"] = c[1847]; r["farHubLoads"] = c[1848]; r["farHubQuits"] = c[1849]; r["farHubSteps"] = c[1850]; r["farHubPausedFrames"] = c[1851]; r["farHubOverFrames"] = c[1852]; r["farHubErrors"] = c[1853]; r["farHubBudgetOut"] = c[1854]; r["farHubDrops"] = c[1855]; r["farobjRecords"] = c[1856]; r["farobjRecordsHigh"] = c[1857]; r["farobjByState0"] = c[1858]; r["farobjByState1"] = c[1859]; r["farobjByState2"] = c[1860]; r["farobjByState3"] = c[1861]; r["farobjByState4"] = c[1862]; r["farobjByState5"] = c[1863]; r["farobjPasses"] = c[1864]; r["farobjLight"] = c[1865]; r["farobjGoNear"] = c[1866]; r["farobjGone"] = c[1867]; r["farobjSkipReact"] = c[1868]; r["farobjSkipZombie"] = c[1869]; r["farobjSkipDoor"] = c[1870]; r["farobjWouldReact"] = c[1871]; r["farobjWouldZombie"] = c[1872]; r["farobjWouldDoor"] = c[1873]; r["farobjHhPulseSkip"] = c[1874]; r["farobjHhCaughtLight"] = c[1875]; r["farobjSimArrive"] = c[1876]; r["farobjNearCall"] = c[1877]; r["farobjBlockSim"] = c[1878]; r["farobjOwedLots"] = c[1879]; r["farobjExclHousehold"] = c[1880]; r["farobjExclOther"] = c[1881]; r["farobjErrors"] = c[1882]; r["farobjPassUsMax"] = c[1883]; r["farobjDrops"] = c[1884]; r["farobjProbeUsB0"] = c[1885]; r["farobjProbeUsB1"] = c[1886]; r["farobjProbeUsB2"] = c[1887]; r["farobjProbeUsB3"] = c[1888]; r["farobjProbeUsB4"] = c[1889]; r["farobjProbeNB0"] = c[1890]; r["farobjProbeNB1"] = c[1891]; r["farobjProbeNB2"] = c[1892]; r["farobjProbeNB3"] = c[1893]; r["farobjProbeNB4"] = c[1894]; r["farobjProbeYielded"] = c[1895]; r["farobjCatchUp"] = c[1896]; r["farobjTimerResets"] = c[1897];
            }
            if (c.Length > 1668) // docs/335 viewerridehooks: ride set from hooks, seed / floor walks, shadow compare
            {
                r["viewerridehooks_noted"] = c[1662]; r["viewerridehooks_set_wakes"] = c[1663]; r["viewerridehooks_set_tested"] = c[1664]; r["viewerridehooks_walks"] = c[1665];
                r["viewerridehooks_floor_miss"] = c[1666]; r["viewerridehooks_shadow_wakes"] = c[1667]; r["viewerridehooks_shadow_diff"] = c[1668];
            }
            if (c.Length > 1491) { r["unseenoutfitnospin_taken"] = c[1482]; r["unseenoutfitnospin_ref_helper"] = c[1483]; r["unseenoutfitnospin_ref_nochange"] = c[1484]; r["unseenoutfitnospin_ref_posture"] = c[1485]; r["unseenoutfitnospin_ref_form"] = c[1486]; r["unseenoutfitnospin_ref_category"] = c[1487]; r["unseenoutfitnospin_ref_pending"] = c[1488]; r["unseenoutfitnospin_ref_seen"] = c[1489]; r["unseenoutfitnospin_ran_at_once"] = c[1490]; r["unseenoutfitnospin_threw"] = c[1491]; }
            if (c.Length > 949) { r["unseenboat_norefusal_n"] = c[948]; r["unseenboat_norefusal_ms"] = c[949]; } // docs/247 §12.11: boat replans booked with no sUbLastWhy entry, their ms
            if (c.Length > 865) { r["goalhh_lot"] = c[862]; r["goalhh_target"] = c[863]; r["goalhh_wanted"] = c[864]; r["goalhh_check_failed"] = c[865]; } // UnseenFallback.cs UfGoalWhy, docs/197 §7
            if (c.Length > 861) { r["scopegap_driverless_ownable"] = c[854]; r["scopegap_driverless_notownable"] = c[855]; r["scopegap_driverless_hh_occupant"] = c[856]; r["scopegap_driverless_nonvehicle"] = c[857]; r["scopegap_viewer_only_plans"] = c[858]; r["scopegap_viewer_only_ge250"] = c[859]; r["scopegap_viewer_only_ms"] = c[860]; r["scopegap_driverless_total"] = c[861]; } // UnseenFallback.cs UfDriverless / UfSlowPlanLog
            if (c.Length > 823) { r["unseen_park_held"] = c[818]; r["unseen_park_snap"] = c[819]; r["unseen_park_exempt"] = c[820]; r["unseen_park_unseen"] = c[821]; r["unseen_park_seen"] = c[822]; r["unseen_park_arrivals"] = c[823]; if (c.Length > 825) { r["unseen_park_burst_max"] = c[824]; r["unseen_park_stagger_defer"] = c[825]; } if (c.Length > 1049) r["unseenpark_household_held"] = c[1049]; } // UnseenThrottle.cs, docs/243 §9
            if (c.Length > 2034) { r["buffupdate_seen"] = c[2033]; r["buffupdate_caught"] = c[2034]; } // BuffUpdate.cs, docs/510
            if (c.Length > 897) { r["dancefloordiag_calls"] = c[892]; r["dancefloordiag_returns"] = c[893]; r["dancefloordiag_throws"] = c[894]; r["dancefloordiag_steps"] = c[895]; r["dancefloordiag_mismatch"] = c[896]; r["dancefloordiag_freed"] = c[897]; } // DanceFloorDiag.cs, docs/253
            if (c.Length > 929) { r["dancefloorguard_calls"] = c[928]; r["dancefloorguard_changes"] = c[929]; }
            if (c.Length > 2040) { r["carnoroute_seen"] = c[2039]; r["carnoroute_false"] = c[2040]; } // CarNoRoute.cs, docs/513
            if (c.Length > 2032) { r["convturn_seen"] = c[2031]; r["convturn_taken"] = c[2032]; } // ConvTurn.cs, docs/509
            if (c.Length > 2021) { r["roundupgone_left"] = c[2020]; r["roundupgone_seen_off"] = c[2021]; } // RoundUpGone.cs, #814
            if (c.Length > 2216) foreach (KeyValuePair<string, object> kv in VehLeakCounters(c)) r[kv.Key] = kv.Value; // VehicleLeaks.cs, docs/544
            if (c.Length > 2042) { r["npcdriverpool_seen"] = c[2041]; r["npcdriverpool_dropped"] = c[2042]; } // NpcDriverPool.cs, docs/514
            for (int i = 3982; i < 3998 && i < c.Length; i++) r["slot" + i] = c[i]; // boatroutenull 3982-3984, outfitmissing 3985-3987, ageupdupinst 3988-3990, overwatchrelretry 3991-3993, overwatchresetgone 3994-3995, motivesnohousehold 3996-3997
            if (c.Length > 4057) { r["frontstageowner_null"] = c[4052]; r["careerskillnull_skipped"] = c[4053]; r["careerskillnull_household"] = c[4054]; r["stuckhbskip_skipped"] = c[4055]; r["turnjigskip_scope"] = c[4056]; r["turnjigskip_skipped"] = c[4057]; } // EaNullGuards.cs, FewerPlans.cs, JobYieldRoad.cs
            if (c.Length > 4082) { r["unseenrelax_relaxed"] = c[4078]; r["unseenrelax_relaxed_failed"] = c[4079]; r["iafailmemo_remembered"] = c[4080]; r["iafailmemo_answered"] = c[4081]; r["iafailmemo_saved_ms"] = c[4082]; } // unseenrelax / iafailmemo (RouteBackoff.cs)
            if (c.Length > 4077) { r["boattrip_placed"] = c[4070]; r["boattrip_start_ok"] = c[4071]; r["boattrip_step_ok"] = c[4072]; r["boattrip_all_failed"] = c[4073]; r["boattrip_leftover"] = c[4074]; r["boatplace_moved"] = c[4075]; r["retryscope_resent"] = c[4076]; r["boatlandstuck_out"] = c[4077]; } // boattrip / boatplace / retryscope / boatlandstuck (BoatTrip.cs, BoatPlace.cs, RetryScope.cs, BoatLandStuck.cs)
            if (c.Length > 1935) { r["picnicexit_exited"] = c[1926]; r["picnicexit_skipped"] = c[1927]; r["poolfailmemo_recorded"] = c[1928]; r["poolfailmemo_refused"] = c[1929]; r["npcloops_exempt"] = c[1934]; r["npcloops_errors"] = c[1935]; } // docs/645 (combo 4070-4079)
            if (c.Length > 1940) { r["trashoutsidefallback_fallbacks"] = c[1936]; r["trashoutsidefallback_put_down"] = c[1937]; r["trashoutsidefallback_refused_picks"] = c[1938]; r["trashoutsidefallback_exempt"] = c[1939]; r["trashoutsidefallback_errors"] = c[1940]; } // docs/646 §2 (combo 4080-4084)
            if (c.Length > 1942) { r["etspread_diag_at"] = c[1941]; r["etspread_diag_passes"] = c[1942]; } // errortrapspreaddiag (ErrorTrapSpread.cs, docs/51 §645)
            if (c.Length > 114862) { r["shuffleorder_would"] = c[114860]; r["shuffleorder_fixed"] = c[114861]; r["shuffleorder_errors"] = c[114862]; } // PlayerOrders.cs
            if (c.Length > 114865) { r["slotretryend_would"] = c[114863]; r["slotretryend_fixed"] = c[114864]; r["slotretryend_errors"] = c[114865]; } // PlayerOrders.cs
            if (c.Length > 114868) { r["visitfamily_would"] = c[114866]; r["visitfamily_fixed"] = c[114867]; r["visitfamily_errors"] = c[114868]; } // PlayerOrders.cs
            if (c.Length > 114871) { r["trashorder_would"] = c[114869]; r["trashorder_fixed"] = c[114870]; r["trashorder_errors"] = c[114871]; } // PlayerOrders.cs
            if (c.Length > 114874) { r["toiletorder_would"] = c[114872]; r["toiletorder_fixed"] = c[114873]; r["toiletorder_errors"] = c[114874]; } // PlayerOrders.cs
            if (c.Length > 114877) { r["facilityhhwait_would"] = c[114875]; r["facilityhhwait_fixed"] = c[114876]; r["facilityhhwait_errors"] = c[114877]; } // PlayerOrders.cs
            if (c.Length > 4093) { r["shuffleboardnpccap_ended"] = c[4090]; r["shuffleboardnpccap_exempt"] = c[4091]; r["shuffleboardnpccap_errors"] = c[4092]; r["shuffleboardnpccap_rejoins_refused"] = c[4093]; } // docs/647
            if (c.Length > 4097) { r["paparazzicooldown_stretched"] = c[4094]; r["paparazzicooldown_refused"] = c[4095]; r["paparazzicooldown_exempt"] = c[4096]; r["paparazzicooldown_errors"] = c[4097]; } // docs/648
            if (c.Length > 4107) { r["npcstallend_ended"] = c[4100]; r["npcstallend_exempt"] = c[4101]; r["npcstallend_skipped"] = c[4102]; r["npcstallend_errors"] = c[4103]; r["npcstallend_not_taken"] = c[4104]; r["npcstallend_outfit_wait"] = c[4105]; r["npcstallend_cleared_waits_ended"] = c[4106]; r["npcstallend_passes"] = c[4107]; } // docs/649
            if (c.Length > 8618) { r["npcloopexit_let_through"] = c[8600]; r["npcloopexit_still_local"] = c[8601]; r["npcloopexit_exempt"] = c[8602]; r["npcloopexit_errors"] = c[8603]; r["npcstallend_why_no_tuning"] = c[8604]; r["npcstallend_why_priority"] = c[8605]; r["npcstallend_why_no_exit"] = c[8606]; r["npcstallend_why_young"] = c[8607]; r["npcstallend_why_on_screen"] = c[8608]; r["npcstallend_why_stale_flag"] = c[8609]; r["npcstallend_why_flag_off"] = c[8610]; r["npcstallend_why_errors"] = c[8611]; r["posturecastguard_eat"] = c[8612]; r["posturecastguard_newspaper"] = c[8613]; r["posturecastguard_brain"] = c[8614]; r["posturecastguard_seat"] = c[8615]; r["posturecastguard_funexit"] = c[8616]; r["posturecastguard_exempt"] = c[8617]; r["posturecastguard_errors"] = c[8618]; r["posturecastguard_wedding_standing"] = c[8619]; } // docs/719
            if (c.Length > 9623) { r["npcstallfinished_held"] = c[9620]; r["npcstallfinished_would_hold"] = c[9621]; r["npcstallfinished_cut_after_hold"] = c[9622]; r["npcstallfinished_left_head"] = c[9623]; r["npcstallfinished_errors"] = c[4103]; }  // NpcStallEnd.cs (docs/2004)
            if (c.Length > 4258) { r["dognospot_remembered"] = c[4255]; r["dognospot_refused"] = c[4256]; r["dognospot_left_scope_off"] = c[4257]; r["dognospot_errors"] = c[4258]; } // DogNoSpot.cs
            if (c.Length > 4111) { r["eaalarmguard_npcshow_caught"] = c[4110]; r["eaalarmguard_other_caught"] = c[4111]; } // docs/651 §1
            if (c.Length > 3611) { r["unseenservice_conv_unseen"] = c[3600]; r["unseenservice_drinks_unseen"] = c[3601]; r["unseenservice_food_unseen"] = c[3602]; r["unseenservice_conv_offscreen"] = c[3603]; r["unseenservice_drinks_offscreen"] = c[3604]; r["unseenservice_food_offscreen"] = c[3605]; r["unseenservice_runbehavior_false"] = c[3609]; r["unseenservice_errors"] = c[3610]; } // UnseenService88.cs (docs/628): served per tier, RunBehavior false, errors
            if (c.Length > 4114) { r["unseenservice_made_destroyed"] = c[4112]; r["unseenservice_updates_ended"] = c[4113]; r["unseenservice_failures_logged"] = c[4114]; } // docs/651 §2
            if (c.Length > 4116) { r["alarmcmpnobox_rehome_deferred"] = c[4115]; r["alarmcmpnobox_rehomed_world_load"] = c[4116]; } // docs/651 §3
            if (c.Length > 4119) { r["streetparkinglisten_dup_dropped"] = c[4117]; r["streetparkinglisten_other_cars_freed"] = c[4118]; r["streetparkinglisten_errors"] = c[4119]; } // docs/651 §4
            if (c.Length > 4125) { r["objfailmemo_counted"] = c[4120]; r["objfailmemo_blocked"] = c[4121]; r["objfailmemo_refused"] = c[4122]; r["objfailmemo_exempt"] = c[4123]; r["objfailmemo_errors"] = c[4124]; r["objfailmemo_left_to_others"] = c[4125]; } // docs/650
            if (c.Length > 4139) { r["dishpilecap_removed"] = c[4130]; r["dishpilecap_lots_capped"] = c[4131]; r["dishpilecap_lots_exempt"] = c[4132]; r["dishpilecap_skipped_used"] = c[4133]; r["dishpilecap_skipped_seen"] = c[4134]; r["dishpilecap_errors"] = c[4135]; r["dishpilecap_passes"] = c[4136]; r["dishpilecap_biggest_lot"] = c[4137]; r["dishpilecap_world_dirty"] = c[4138]; r["dishpilecap_lots_over_cap"] = c[4139]; } // docs/652
            if (c.Length > 4142) { r["socialunlinkend_ended"] = c[4140]; r["socialunlinkend_exempt"] = c[4141]; r["socialunlinkend_errors"] = c[4142]; } // docs/650 §3
            if (c.Length > 6389) { r["situwatch_wagons_exited"] = c[6380]; r["situwatch_burglar_alarm_left"] = c[6381]; r["situwatch_burglar_pet_stealing"] = c[6382]; r["situwatch_cop_teen_left"] = c[6383]; r["situwatch_cop_kegger_left"] = c[6384]; r["situwatch_armed"] = c[6385]; r["situwatch_armed_load"] = c[6386]; r["situwatch_idle_ticks"] = c[6387]; r["situwatch_errors"] = c[6388]; r["situwatch_timetraveler_left"] = c[6389]; if (c.Length > 6391) { r["situwatch_wagons_empty"] = c[6390]; r["situwatch_wagons_dead_door"] = c[6391]; } } // docs/964
            if (c.Length > 4155) { r["owelevidle_dropped"] = c[4150]; r["owelevidle_riding"] = c[4151]; r["owelevidle_exempt"] = c[4152]; r["owelevidle_seen_off"] = c[4153]; r["owelevidle_errors"] = c[4154]; r["owelevidle_passes"] = c[4155]; } // docs/655
            if (c.Length > 5404) { r["owidlehome_skipped"] = c[5400]; r["owidlehome_would_skip"] = c[5401]; r["owidlehome_exempt"] = c[5402]; r["owidlehome_left"] = c[5403]; r["owidlehome_errors"] = c[5404]; } // docs/903
            if (c.Length > 4163) { r["perfjobmissedlistener_removed"] = c[4160]; r["perfjobmissedlistener_seen_off"] = c[4161]; r["perfjobmissedlistener_errors"] = c[4162]; r["perfjobmissedlistener_sweeps"] = c[4163]; } // docs/654 §1
            if (c.Length > 4239) { r["vwf_due"] = c[4220]; r["vwf_not_routing"] = c[4221]; r["vwf_resort_dive"] = c[4222]; r["vwf_pets"] = c[4223]; r["vwf_group"] = c[4224]; r["vwf_lot_other"] = c[4225]; r["vwf_not_unseen"] = c[4226]; r["vwf_near_viewers"] = c[4227]; r["vwf_asked_still_walking"] = c[4228]; r["vwf_dropped"] = c[4229]; r["barcloseorphan_skipped"] = c[4230]; r["barcloseorphan_exempt"] = c[4231]; r["barcloseorphan_errors"] = c[4232]; r["venueintensity_types_logged"] = c[4236]; r["venueintensity_swapped"] = c[4237]; r["venueintensity_exempt"] = c[4238]; r["venueintensity_errors"] = c[4239]; } // docs/661
            if (c.Length > 4219) { r["caspropagateoutfits_dropped"] = c[4200]; r["caspropagateoutfits_index_realigned"] = c[4201]; r["caspropagateoutfits_career_realigned"] = c[4202]; r["caspropagateoutfits_errors"] = c[4203]; r["caspropagateextra_rebuilt"] = c[4204]; r["caspropagateextra_left"] = c[4205]; r["caspropagateextra_errors"] = c[4206]; r["casdefaultskin_loads"] = c[4207]; r["casdefaultskin_changed"] = c[4208]; r["casdefaultskin_errors"] = c[4209]; r["casoccultlog_occult"] = c[4210]; r["casoccultlog_werewolf"] = c[4211]; r["casoccultlog_errors"] = c[4212]; r["castintreset_cleared"] = c[4213]; r["castintreset_errors"] = c[4214]; r["elevatorlightrig_cleared"] = c[4215]; r["elevatorlightrig_seen_off"] = c[4216]; r["elevatorlightrig_errors"] = c[4217]; r["optionsnoopapply_noop_sets"] = c[4218]; r["optionsnoopapply_errors"] = c[4219]; } // docs/658
            if (c.Length > 4639) { r["petstartleskip_recorded"] = c[4620]; r["petstartleskip_skipped"] = c[4621]; r["petlonghome_placed"] = c[4622]; r["petlonghome_refused"] = c[4623]; r["pets_exempt"] = c[4624]; r["pets_errors"] = c[4625]; r["wildlotskip_noted"] = c[4626]; r["wildlotskip_redrawn"] = c[4627]; r["wildlotskip_all_skipped"] = c[4628]; r["wildlotskip_walks_cancelled"] = c[4629]; r["wildlotskip_exempt_errors"] = c[4630]; } // docs/656 §8 (slots moved from 4074-4089)
            if (c.Length > 4198) { r["petarrivepoint_skipped"] = c[4170]; r["petarrivepoint_unvalidated"] = c[4171]; r["petarrivepoint_exempt"] = c[4172]; r["petarrivepoint_errors"] = c[4173]; r["strayleave_sent"] = c[4174]; r["strayleave_seen"] = c[4175]; r["strayleave_exempt"] = c[4176]; r["strayleave_errors"] = c[4177]; r["petlonghome_nospot_saved"] = c[4178]; r["petlongvisit_placed"] = c[4179]; r["petlongvisit_refused"] = c[4180]; r["petlonghome_spot_shared"] = c[4196]; r["petlonghome_spot_waited"] = c[4197]; r["petlonghome_nospot_not_noted"] = c[4198]; } // docs/656
            if (c.Length > 4641) { r["unseenboatgenboat_ignored"] = c[4640]; r["unseenboatgenboat_errors"] = c[4641]; } // docs/851 §7
            if (c.Length > 4650) { r["unseenboatland_tried"] = c[4642]; r["unseenboatland_land"] = c[4643]; r["unseenboatland_ratio"] = c[4644]; r["unseenboatland_failed"] = c[4645]; r["unseenboatland_rj_water"] = c[4646]; r["unseenboatland_rj_sim"] = c[4647]; r["unseenboatland_ms"] = c[4648]; r["unseenboatland_wasted_ms"] = c[4649]; r["unseenboatland_errors"] = c[4650]; } // docs/639
            if (c.Length > 4195) { r["unseenboatwide_hhlot"] = c[4181]; r["unseenboatwide_indoor"] = c[4182]; r["unseenboatwide_verdict"] = c[4183]; r["unseenboatwide_group"] = c[4184]; r["unseenboatwide_followers"] = c[4185]; r["unseenboatwide_child"] = c[4186]; r["unseenboatwide_unknown_cross"] = c[4187]; r["unseenboatwide_unknown_same"] = c[4188]; r["unseenboatwide_owned"] = c[4189]; r["unseenboatwide_members_placed"] = c[4190]; r["unseenboatwide_party_refused"] = c[4191]; r["unseenboatwide_no_street"] = c[4192]; r["unseenboatwide_errors"] = c[4193]; r["unseenboatwide_shortcuts"] = c[4194]; r["unseenboatwide_member_left"] = c[4195]; } // docs/248 §12
            if (c.Length > 4327) { r["failreplanboat_flag_restored"] = c[4327]; r["failreplanboat_failed_boat_plans"] = c[4320]; r["failreplanboat_kept"] = c[4321]; r["failreplanboat_would"] = c[4322]; r["failreplanboat_off"] = c[4323]; r["failreplanboat_flag_off_already"] = c[4324]; r["failreplanboat_errors"] = c[4325]; r["failreplanboat_lines"] = c[4326]; }
            if (c.Length > 4619) // LineSwitch.cs (docs/686 §25), named for fixesRequire
            {
                string[] ls = { "lineswitch_switched", "lineswitch_would", "lineswitch_kept", "lineswitch_plans", "lineswitch_errors" };
                for (int i = 0; i < ls.Length; i++) r[ls[i]] = c[4615 + i];
            }
            if (c.Length > 4679) // ReactOverlay.cs (docs/686 §26), named for fixesRequire
            {
                string[] ro = { "reactoverlay_now", "reactoverlay_later", "reactoverlay_would", "reactoverlay_queued", "reactoverlay_dropped",
                    "reactoverlay_would_drop", "reactoverlay_ran", "reactoverlay_ran_ms", "reactoverlay_ran_max_ms", "reactoverlay_errors" };
                for (int i = 0; i < ro.Length; i++) r[ro[i]] = c[4670 + i];
            }
            if (c.Length > 8135) { r["imagesha_queued"] = c[8130]; r["imagesha_waited"] = c[8131]; r["imagesha_async_done"] = c[8132]; r["imagesha_gaveup"] = c[8133]; r["imagesha_ms"] = c[8134]; r["imagesha_no_native"] = c[8135]; } // docs/712 imageshaasync
            for (int i = 2700; i < 2800 && i < c.Length; i++) r["slot" + i] = c[i]; // raw slots for the 27xx switches with no named export (docs/registry.md)
            for (int i = 3052; i < 3055 && i < c.Length; i++) r["slot" + i] = c[i]; // socialnoeffect
            for (int i = 4017; i < 4036 && i < c.Length; i++) r["slot" + i] = c[i]; // docs/500: playpenflags 4017-4019, voodoobindwait 4020-4022, saunawoohoopreg 4023-4025, lotentrypet 4026-4029, horselotentry 4030-4035
            for (int i = 1345; i < 1370 && i < c.Length; i++) r["slot" + i] = c[i]; // fightorphanwait 1345-1347, poolnolane 1348-1350, venuepicktime 1353-1356, venuepickfast 1357-1359, autonomyfailcooldown 1360-1369
            if (c.Length > 5474) r["rffLearnedLeft"] = c[5474]; // routefailflagfix: burnttilefloor's learned tiles left out of a mop run's next-tile pick
            if (c.Length > 5473) { r["afchh_refused"] = c[5470]; r["afchh_would"] = c[5471]; r["afchh_cooldowns"] = c[5472]; r["afchh_all_targets"] = c[5473]; r["afchh_failures"] = c[1364]; r["afchh_errors"] = c[1365]; } // autonomyfailcooldownhh (AutonomyFailCooldown.cs): household rows; failures = household route failures seen (1364), errors shared with autonomyfailcooldown (1365)
            for (int i = 1374; i < 1376 && i < c.Length; i++) r["slot" + i] = c[i]; // autonomyfailcooldown follow-up: search type None not recorded 1374, NPC pianist breaks 1375
            for (int i = 1500; i < 1508 && i < c.Length; i++) r["slot" + i] = c[i]; // commodmapfast 1500-1507 (CommodMapFast.cs, docs/313)
            if (c.Length > 2019) { r["bridgeguard_dropped"] = c[2016]; r["bridgeguard_seen_off"] = c[2017]; r["bridgeguard_busy"] = c[2018]; r["bridgeguard_errors"] = c[2019]; } // BridgeGuard.cs
            if (c.Length > 835) { r["alarmtime_timed"] = c[826]; r["alarmtime_lines"] = c[827]; r["alarmtime_passes"] = c[828]; r["boatreplan_lines"] = c[829]; r["boatreplan_could"] = c[830]; r["boatreplan_unseen"] = c[831]; r["owreset_lines"] = c[832]; r["hitchcause_capped"] = c[833]; r["boatreplan_seen_ms"] = c[834]; r["boatreplan_unseen_ms"] = c[835]; } // HitchCause.cs, docs/247 §9
            if (c.Length > 866) r["routefaillog_household_plans"] = c[866]; // RouteFailLog.cs RflPlan
            if (c.Length > 689) { r["routefaillog_routefail"] = c[687]; r["routefaillog_showoff"] = c[688]; r["routefaillog_capped"] = c[689]; } // RouteFailLog.cs, docs/226
            if (c.Length > 2044) { r["bookcarry_dropped"] = c[2043]; r["bookcarry_ended"] = c[2044]; } // BookCarry.cs, docs/515
            if (c.Length > 877) { r["bookhand_seen"] = c[876]; r["bookhand_fixed"] = c[877]; } // BookHand.cs, docs/251
            if (c.Length > 2038) { r["ageupabort_seen"] = c[2037]; r["ageupabort_caught"] = c[2038]; } // AgeUpAbort.cs, docs/512
            if (c.Length > 2045) r["deadrefsweep_dartboards"] = c[2045]; // DeadRefs.cs phase 9, docs/516
            if (c.Length > 2046) r["deadrefsweep_uselists"] = c[2046]; // DeadRefs.cs phase 10, docs/517
            if (c.Length > 2047) r["deadrefsweep_objectowners"] = c[2047]; // DeadRefs.cs phase 11, docs/519
            if (c.Length > 2048) r["deadrefsweep_handlers"] = c[2048]; // DeadRefs.cs phase 12, docs/522
            if (c.Length > 2049) r["deadrefsweep_celebrity"] = c[2049]; // DeadRefs.cs phase 13, docs/523
            if (c.Length > 2050) r["rewardgiver_added"] = c[2050]; // RewardGiver.cs, docs/525
            if (c.Length > 2052) { r["datingprofile_no_profile"] = c[2051]; r["datingprofile_no_record"] = c[2052]; } // DatingProfile.cs, docs/528
            if (c.Length > 2054) r["leavejobdispose_leaves"] = c[2054]; // LeaveJobDispose.cs, docs/529
            if (c.Length > 2058) r["invnotyet_refused"] = c[2058]; // InvNotYet.cs, docs/531
            if (c.Length > 2060) { r["metricskillmissing_names"] = c[2059]; r["metricskillmissing_values"] = c[2060]; } // MetricSkillMissing.cs, docs/532
            if (c.Length > 2061) r["fireworksfizzle_finished"] = c[2061]; // FireworksFizzle.cs, docs/533
            if (c.Length > 2064) { r["petpoolorphan_disposed"] = c[2062]; r["petpoolorphan_inworld"] = c[2063]; r["petpoolorphan_threw"] = c[2064]; } // PetPoolOrphan.cs, docs/534
            if (c.Length > 2065) r["reltablesapart_rejoined"] = c[2065]; // RelTablesApart.cs, docs/535
            if (c.Length > 2068) { r["errortrapsims_dropped"] = c[2067]; r["errortrapsims_left"] = c[2068]; } // ErrorTrapSims.cs
            if (c.Length > 2072) { r["celebritydeadsim_unregistered"] = c[2072]; } // DeadSimHolders.cs
            if (c.Length > 2074) { r["seasonsdeadsim_dead"] = c[2073]; r["seasonsdeadsim_replaced"] = c[2074]; }
            if (c.Length > 2075) { r["ghostreactdeadsim_removed"] = c[2075]; }
            if (c.Length > 2077) { r["casuihandlers_closed"] = c[2076]; r["casuihandlers_dups"] = c[2077]; } // CasUiHandlers.cs
            if (c.Length > 2078) { r["errortraplookup_dropped"] = c[2078]; } // ErrorTrapSims.cs
            if (c.Length > 2079) { r["dreamnodedeadsim_removed"] = c[2079]; } // DeadSimHolders.cs
            if (c.Length > 2080) { r["overwatchdeadsim_removed"] = c[2080]; } // DeadSimHolders.cs
            if (c.Length > 2086) { r["simrefsdeadsim_talkingto"] = c[2084]; r["simrefsdeadsim_pusher"] = c[2085]; r["simrefsdeadsim_reactors"] = c[2086]; } // SimRefsDeadSim.cs
            if (c.Length > 2087) { r["simrefsdeadsim_occultowners"] = c[2087]; }
            if (c.Length > 2083) { r["outfitwaitsaved_destroyed"] = c[2083]; } // OutfitWaitSaved.cs
            if (c.Length > 937) { r["boatparkgone_skipped"] = c[937]; } // BoatParkGone.cs
            if (c.Length > 997) { r["deadrefcooking_handlers"] = c[994]; r["deadrefconvo_members"] = c[995]; r["deadrefconvo_household"] = c[996]; r["takeariskguard_skips"] = c[997]; } // DeadRefs.cs phases 14-15, TakeARiskGuard.cs
            if (c.Length > 1013) { r["autlivetune_drops"] = c[1012]; r["autlivetune_us"] = c[1013]; } // AutLive.cs autlivetune (docs/124 §3.1)
            if (c.Length > 1056) { r["autliveseen_posted"] = c[1050]; r["autliveseen_dry"] = c[1051]; r["autliveseen_hh_resume"] = c[1052]; r["autliveseen_hh_post"] = c[1053]; r["autliveseen_dry_top10_mis"] = c[1054]; r["autliveseen_dry_top1_mis"] = c[1055]; r["autliveseen_dry_sim_mis"] = c[1056]; } // AutLive.cs autliveseen (docs/124 §17.12)
            if (c.Length > 1072) { r["hoursmemo_checked"] = c[1069]; r["hoursmemo_barhits"] = c[1070]; r["hoursmemo_keymiss"] = c[1071]; r["hoursmemo_nostore"] = c[1072]; } // ScriptHotSpots.cs hoursmemo exactness (docs/276 §1.3)
            if (c.Length > 1084)
            {
                string[] hn = { "hhsearch_n", "hhsearch_local", "hhsearch_push", "hhsearch_nopick", "hhsearch_busyuser", "hhsearch_busyauto",
                    "hhsearch_samedef", "hhsearch_shortgap", "hhsearch_nopushrun", "hhsearch_sims_n", "hhsearch_maxpersim", "hhsearch_exc" };
                for (int i = 0; i < hn.Length; i++) r[hn[i]] = c[1073 + i]; // HhSearchProbe.cs hhsearchprobe (docs/276 §2.3 A)
                r["hhsearch_sims"] = d.GetData("ts3fixes.hhsearch");
            }
            if (c.Length > 1140) { r["burnttile_dropped"] = c[1135]; r["burnttile_lists"] = c[1136]; r["burnttile_empty"] = c[1137]; r["burnttile_err"] = c[1138]; r["burnttile_learned"] = c[1139]; r["burnttile_repeat"] = c[1140]; } // BurntTileFloor.cs (docs/277 §4.1)
            if (c.Length > 1134)
            {
                string[] hx = { "hhsearch_scope_hh", "hhsearch_scope_unknown", "hhsearch_scope_gone", "hhsearch_scope_notlive",
                    "hhsearch_why_immok", "hhsearch_why_immfail", "hhsearch_why_lt5", "hhsearch_why_5to10", "hhsearch_why_10to60", "hhsearch_why_over60", "hhsearch_why_none",
                    "hhsearch_gap_lt500ms", "hhsearch_gap_lt2s", "hhsearch_gap_lt10s", "hhsearch_gap_ge10s", "hhsearch_nopick_over60",
                    "hhsearch_pairn", "hhsearch_pairs", "hhsearch_activelot", "hhsearch_pets" };
                for (int i = 0; i < hx.Length; i++) r[hx[i]] = c[1115 + i]; // HhSearchProbe.cs docs/277 §5 items (fixes-1115)
            }
            if (c.Length > 1057) r["householdtoo_lift"] = c[1057]; // PlayerSims.cs HouseholdExempt (docs/271): asks [Experimental] HouseholdToo=1 let through; 0 with the flag off
            if (c.Length > 1068) { r["decaymemo_hits"] = c[1060]; r["decaymemo_misses"] = c[1061]; r["decaymemo_mismatches"] = c[1062]; r["decaymemo_buffadds"] = c[1063]; r["zdemptyout_stereo_calls"] = c[1064]; r["zdemptyout_stereo_empty"] = c[1065]; r["zdemptyout_timeout_calls"] = c[1066]; r["zdemptyout_timeout_empty"] = c[1067]; r["zdemptyout_mismatches"] = c[1068]; } // WriterMemos.cs (docs/275 Z1, M1)
            if (c.Length > 998) r["autlivelod_drops"] = c[998]; // AutLive.cs autlivelod (docs/124 §3.1)
            if (c.Length > 993) { r["minihomelot_setlot"] = c[991]; r["minihomelot_load"] = c[992]; r["minihomelot_apart"] = c[993]; } // MiniHomeLot.cs, docs/266
            if (c.Length > 101) { r["invcache_hits"] = c[99]; r["invcache_rebuilds"] = c[100]; r["invcache_mismatches"] = c[101]; } // ScriptHotSpots.cs, docs/115
            if (c.Length > 1037) { r["permamemo_hits"] = c[1014]; r["permamemo_misses"] = c[1015]; r["permamemo_mismatches"] = c[1016]; r["permamemo_clears"] = c[1017]; r["buffremovenoop_early"] = c[1018]; r["buffremovenoop_passed"] = c[1019]; r["catnamecache_hits"] = c[1020]; r["catnamecache_misses"] = c[1021]; r["catnamecache_mismatches"] = c[1022]; r["catnamecache_clears"] = c[1023]; } // ExactMemos.cs
            if (c.Length > 1037) { r["autmemo_pairs"] = c[1024]; r["autmemo_segments"] = c[1025]; r["autroommemo_hits"] = c[1026]; r["autroommemo_misses"] = c[1027]; r["autroommemo_mismatches"] = c[1028]; r["autroommemo_outside"] = c[1029]; r["autroommemo_floods"] = c[1030]; r["autroommemo_drops"] = c[1031]; r["autslice_lt1"] = c[1032]; r["autslice_1to2"] = c[1033]; r["autslice_2to5"] = c[1034]; r["autslice_5to10"] = c[1035]; r["autslice_ge10"] = c[1036]; r["autslice_max_us"] = c[1037]; } // AutRoomMemo.cs, docs/97 §7
            if (c.Length > 1003) { r["spawncap_pet_checks"] = c[999]; r["spawncap_pet_under"] = c[1000]; r["spawncap_flower_checks"] = c[1001]; r["spawncap_flower_under"] = c[1002]; r["spawncap_mismatch"] = c[1003]; } // SpawnCap.cs, docs/147 §5 D1
            if (c.Length > 1011) { r["routelen_seen_n"] = c[1004]; r["routelen_seen_m"] = c[1005]; r["routelen_seen_40m"] = c[1006]; r["routelen_unseen_n"] = c[1007]; r["routelen_unseen_m"] = c[1008]; r["routelen_unseen_40m"] = c[1009]; r["routelen_unseen_endseen"] = c[1010]; r["routelen_errors"] = c[1011]; } // RouteLen.cs, docs/246 §6 counters 1/4
            if (c.Length > 1039) { r["vaclistenerpad_padded"] = c[1038]; r["vaclistenerpad_left"] = c[1039]; } // EaVacation.cs, docs/210 §6
            if (c.Length > 1045) { r["unseentp_refused_hidden"] = c[1040]; r["unseentp_refused_lot"] = c[1041]; r["unseentp_refused_closed"] = c[1042]; r["unseentp_refused_raised"] = c[1043]; r["unseentp_clean_moved"] = c[1044]; r["unseentp_clean_left"] = c[1045]; } // UnseenTeleportGoal.cs, docs/267 F1
            bool rlOn;
            if (sw.TryGetValue("routelen", out rlOn) && rlOn) // docs/246 §6 counter 3: cumulative pushes per definition, per --ab slice snapshot
            {
                Dictionary<string, int> picks = d.GetData("ts3fixes.picks") as Dictionary<string, int>;
                if (picks != null) foreach (KeyValuePair<string, int> p in new List<KeyValuePair<string, int>>(picks)) r["pick:" + p.Key] = p.Value;
            }
            if (c.Length > 947) { r["boatgetoutdiag_watched"] = c[945]; r["boatgetoutdiag_replaced"] = c[946]; r["boatgetoutdiag_stale"] = c[947]; } // BoatGetOutDiag.cs, docs/257 §7
            if (c.Length > 2588) { r["unseenoutfitdefer_deferred"] = c[2570]; r["unseenoutfitdefer_replaced"] = c[2571]; r["unseenoutfitdefer_applied_seen"] = c[2572]; r["unseenoutfitdefer_applied_selected"] = c[2573]; r["unseenoutfitdefer_applied_delayed"] = c[2574]; r["unseenoutfitdefer_applied_flush"] = c[2575]; r["unseenoutfitdefer_dropped_gone"] = c[2576]; r["unseenoutfitdefer_dropped_ea_set"] = c[2577]; r["unseenoutfitdefer_dropped_model"] = c[2578]; r["unseenoutfitdefer_waiting"] = c[2579]; r["unseenoutfitdefer_most_waiting"] = c[2580]; r["unseenoutfitdefer_not_fresh"] = c[2581]; r["unseenoutfitdefer_not_open"] = c[2582]; r["unseenoutfitdefer_not_category"] = c[2583]; r["unseenoutfitdefer_threw"] = c[2584]; r["unseenoutfitdefer_not_margin"] = c[2585]; r["unseenoutfitdefer_applied_margin"] = c[2586]; r["unseenoutfitdefer_worst_ms"] = c[2587]; r["unseenoutfitdefer_late"] = c[2588]; } // UnseenOutfitDefer.cs, issue #451
            if (c.Length > 12790) { r["firesvcnull_throw_avoided"] = c[12790]; } // FirePool.cs (docs/2367)
            if (c.Length > 12792) { r["reporeschedfire_left"] = c[12791]; r["reporeschedfire_would_leave_off"] = c[12792]; } // FirePool.cs (docs/2367)
            if (c.Length > 12794) { r["poolstraypet_rescued"] = c[12793]; r["firepool_errors"] = c[12794]; } // FirePool.cs (docs/2367)
            if (c.Length > 954) { r["boatgetoutguard_hit"] = c[953]; r["boatgetoutguard_skipped_household"] = c[954]; } // BoatGetOutDiag.cs, docs/257 §9
            if (c.Length > 115585) { r["upgradecancel_would"] = c[115583]; r["upgradecancel_fixed"] = c[115584]; r["upgradecancel_errors"] = c[115585]; } // UpgradeCancel.cs
            if (c.Length > 115588) { r["rilecrowd_would"] = c[115586]; r["rilecrowd_fixed"] = c[115587]; r["rilecrowd_errors"] = c[115588]; } // UpgradeCancel.cs
            if (c.Length > 115591) { r["urinalprefer_would"] = c[115589]; r["urinalprefer_fixed"] = c[115590]; r["urinalprefer_errors"] = c[115591]; } // UpgradeCancel.cs
            if (c.Length > 2091) { r["deadsimcount_alive"] = c[2088]; r["deadsimcount_old"] = c[2089]; r["deadsimcount_collected"] = c[2090]; r["deadsimcount_tracked"] = c[2091]; } // DeadSimCount.cs
            if (c.Length > 2109) { r["hudunsub_panels"] = c[2108]; r["hudunsub_missing"] = c[2109]; } // HudUnsub.cs
            if (c.Length > 2093) { r["deadsimhollow_sims"] = c[2092]; r["deadsimhollow_fields"] = c[2093]; } // DeadSimCount.cs
            if (c.Length > 2107) { r["dnpsubjectcache_cleared"] = c[2106]; r["dnpsubjectcache_entries"] = c[2107]; } // DnpSubjectCache.cs
            if (c.Length > 2105) { r["mapviewkeep_shown"] = c[2103]; r["mapviewkeep_built"] = c[2104]; r["mapviewkeep_dropped"] = c[2105]; } // MapViewKeep.cs
            if (c.Length > 2096) { r["tinyuieventreg_entries"] = c[2094]; r["tinyuieventreg_handlers"] = c[2095]; r["tinyuieventreg_left"] = c[2096]; } // TinyUiEventReg.cs
            if (c.Length > 2099) { r["customctlsweep_removed"] = c[2097]; r["customctlsweep_kept"] = c[2098]; r["customctlsweep_left"] = c[2099]; } // CustomCtlSweep.cs
            if (c.Length > 2123) { r["exitcbsweep_removed"] = c[2120]; r["exitcbsweep_longest"] = c[2121]; r["dnppetkeys_dropped"] = c[2122]; r["dnpobjkeys_dropped"] = c[2123]; } // ExitCbSweep.cs, DnpRemovalKeys.cs
            if (c.Length > 2081) { r["errortrapctl_dropped"] = c[2081]; } // ErrorTrapSims.cs
            if (c.Length > 2007) { r["ageupswap_everyday"] = c[2006]; r["ageupswap_released"] = c[2007]; } // AgeUpSwap.cs, docs/503
            if (c.Length > 2057) { r["deadrefsweep_objwalks"] = c[2055]; r["deadrefsweep_objms"] = c[2056]; r["deadrefsweep_objasked"] = c[2057]; } // DeadRefs.cs phases 10-12, docs/205 §2.3a
            if (c.Length > 759) { r["asyncjigsync_kept_sync"] = c[758]; r["asyncjigsync_linked"] = c[759]; } // AsyncJigSync.cs, docs/240
            if (c.Length > 604) { r["autshadow_gm6_methods"] = c[602]; r["autshadow_gm6_mismatch"] = c[603]; r["autshadow_gm6_us"] = c[604]; }
            if (c.Length > 605) r["autshadow_gm6_faults"] = c[605];
            if (c.Length > 606) r["autshadow_gm6_owners_skipped"] = c[606];
            if (c.Length > 2025) { r["autshadow_content_modules"] = c[2022]; r["autshadow_content_unknown"] = c[2023]; r["autshadow_gm6_cha_methods"] = c[2024]; r["autshadow_gm6_cha_mismatch"] = c[2025]; } // docs/218 §5 content guard (-1 = MVID gate)
            if (c.Length > 682) { r["outfitwaitpoll_stale"] = c[680]; r["outfitwaitpoll_polls"] = c[681]; r["outfitwaitpoll_ended"] = c[682]; } // OutfitWait.cs, issue #115
            if (c.Length > 933) r["outfitwaitpoll_dead_ended"] = c[933]; // OutfitWait.cs, issue #40
            if (c.Length > 2009) { r["outfitwaitpoll_clear_instant"] = c[2008]; r["outfitwaitpoll_clear_delayed"] = c[2009]; } // OutfitWait.cs
            if (c.Length > 2011) { r["outfitwaitpoll_cb_dropped"] = c[2010]; r["outfitwaitpoll_cause_dropped"] = c[2011]; } // OutfitWait.cs
            if (c.Length > 2013) { r["outfitwaitpoll_stale_onscreen"] = c[2012]; r["outfitwaitpoll_ended_onscreen"] = c[2013]; } // OutfitWait.cs, docs/224 §5
            if (c.Length > 2005) { r["outfitwaitpoll_cause_own"] = c[2003]; r["outfitwaitpoll_cause_replaced"] = c[2004]; r["outfitwaitpoll_cause_cleared"] = c[2005]; } // OutfitWait.cs, docs/224 §5
            if (c.Length > 684) { r["bakesaleseller_reads"] = c[683]; r["bakesaleseller_rearmed"] = c[684]; } // BakeSale.cs, issue #102
            if (c.Length > 817)
            {
                string[] qn = { "g8_q_seen_n", "g8_q_seen_ticks", "g8_q_seen_b0", "g8_q_seen_b1", "g8_q_seen_b2", "g8_q_seen_b3", "g8_q_seen_b4",
                    "g8_q_unseen_n", "g8_q_unseen_ticks", "g8_q_unseen_b0", "g8_q_unseen_b1", "g8_q_unseen_b2", "g8_q_unseen_b3", "g8_q_unseen_b4",
                    "g8_q_high_sum", "g8_q_low_sum", "g8_q_samples", "g8_q_empty", "g8_seen_exact", "g8_seen_exact_nopick", "g8_seen_game", "g8_seen_game_nopick",
                    "g8_hh_searches", "g8_hh_pushes", "g8_hh_simhours_x100", "g8_w_seen_n", "g8_w_seen_ticks", "g8_w_unseen_n", "g8_w_unseen_ticks",
                    "g8_len_seen_ticks", "g8_len_unseen_ticks", "autunseen_seengame_runs", "autunseen_pace_credit_us" };
                for (int i = 0; i < qn.Length; i++) r[qn[i]] = c[785 + i]; // AutLive.cs QueueNote (docs/222 §11.8)
            }
            if (c.Length > 870) { r["g8_hh_q_n"] = c[867]; r["g8_hh_q_ticks"] = c[868]; r["g8_hh_w_n"] = c[869]; r["g8_hh_w_ticks"] = c[870]; }
            if (c.Length > 875) { r["watchdogasync_sent"] = c[872]; r["watchdogasync_started"] = c[873]; r["watchdogasync_refused"] = c[874]; r["watchdogasync_ticks"] = c[875]; }  // RouteFixes.cs CheckIdle watchdogasync A1 (docs/250 §7.1)
            if (c.Length > 932) { r["watchdogasync_stale"] = c[930]; r["watchdogasync_shadow_runs"] = c[931]; r["watchdogasync_shadow_mismatch"] = c[932]; }  // A1 stale drops, watchdogasyncshadow
            if (c.Length > 871) r["wdLockSkip"] = c[871];  // RouteFixes.cs CheckIdle watchdoglockskip (docs/250 §7.4) // AutLive.cs household part of seen (docs/222 §11.8)
            if (c.Length > 686) { r["autunseen_rh_game"] = c[685]; r["autunseen_cmp_wpgf_w0"] = c[686]; } // AutLive.cs autunseenrh + compare split (docs/222 §10)
            if (c.Length > 131) { r["stuckcheckasync_queued"] = c[127]; r["stuckcheckasync_run"] = c[128]; r["stuckcheckasync_dropped"] = c[129]; r["stuckcheckasync_maxdepth"] = c[130]; r["stuckcheckasync_maxwait_simsec"] = c[131]; } // 3 AM stuck check in our task (FewerPlans.cs, docs/134 §8)
            if (c.Length > 136) { r["replandefer_deferred"] = c[132]; r["replandefer_kept_sync"] = c[133]; r["replanspread_held"] = c[134]; r["replanspread_replayed"] = c[135]; r["replanspread_exceptions"] = c[136]; } // ReplanDefer.cs (docs/141 §6)
            if (c.Length > 145) { r["safespotcap_calls"] = c[137]; r["safespotcap_limited"] = c[138]; r["farthest_calls"] = c[139]; r["farthest_plans"] = c[140]; r["farthest_cache"] = c[141]; r["farthest_capped"] = c[142]; r["indoorcap_calls"] = c[143]; r["indoorcap_plans"] = c[144]; r["indoorcap_rooms_given_up"] = c[145]; } // candidate-loop caps (CandidateLoops.cs, docs/141 section 7)
            if (c.Length > 155) { r["unseen_env_calls"] = c[146]; r["unseen_env_unseen"] = c[147]; r["unseen_env_skipped"] = c[148]; r["unseen_motive_calls"] = c[149]; r["unseen_motive_unseen"] = c[150]; r["unseen_motive_skipped"] = c[151]; r["unseen_broadcast_run"] = c[152]; r["unseen_broadcast_skipped"] = c[153]; r["unseen_motive_critical"] = c[154]; r["unseen_gate_restarts"] = c[155]; } // unseen script throttle (UnseenThrottle.cs, docs/144)
            if (c.Length > 166) { r["owspread_alarms"] = c[156]; r["owspread_types_scheduled"] = c[157]; r["owspread_types_run"] = c[158]; r["owspread_inv_passes"] = c[159]; r["owspread_inventories"] = c[160]; r["owspread_repairs"] = c[161]; r["owspread_ticks"] = c[162]; r["owspread_max_tick_us"] = c[163]; r["owspread_pending_after"] = c[164]; r["owspread_upstream"] = c[165]; r["owspread_theirs"] = c[166]; } // NRaas Overwatch nightly cleanups spread (OverwatchSpread.cs, docs/145)
            if (c.Length > 176) { r["etspread_passes"] = c[167]; r["etspread_inventories"] = c[168]; r["etspread_ticks"] = c[169]; r["etspread_max_tick_us"] = c[170]; r["etspread_names_skipped"] = c[171]; r["etspread_gone"] = c[172]; r["etspread_upstream"] = c[173]; r["etspread_theirs"] = c[174]; r["etspread_corrections"] = c[175]; r["etspread_failed"] = c[176]; } // NRaas ErrorTrap load-up inventory check spread (ErrorTrapSpread.cs, docs/146)
            r["errortrapspread_log"] = d.GetData("ts3fixes.errortrapspread"); // per pass: inventories, skipped names, ticks; verify and upstream lines
            if (c.Length > 200) { r["unseen_car_asks"] = c[197]; r["unseen_car_unseen"] = c[198]; r["unseen_car_parked"] = c[199]; r["unseen_car_seen"] = c[200]; } // unseen traffic cars stay parked (UnseenThrottle.cs, docs/143 §8.3)
            r["overwatchspread_log"] = d.GetData("ts3fixes.overwatchspread"); // per pass: repairs per kind, ticks, verify counts; upstream/yield lines
            if (c.Length > 196)
            {
                r["easpread_lots_passes"] = c[177]; r["easpread_lots"] = c[178]; r["easpread_lots_sims"] = c[179]; r["easpread_lots_ticks"] = c[180]; r["easpread_lots_max_tick_us"] = c[181]; r["easpread_lots_left_to_clean"] = c[182]; r["easpread_lots_stopped"] = c[183];
                r["easpread_pets_moved"] = c[184]; r["easpread_pets_added"] = c[185]; r["easpread_pets_ticks"] = c[186]; r["easpread_pets_max_ticks"] = c[187]; r["easpread_pets_busy"] = c[188];
                r["easpread_decay_passes"] = c[189]; r["easpread_decay_sims"] = c[190]; r["easpread_decay_pairs"] = c[191]; r["easpread_decay_dropped"] = c[192]; r["easpread_decay_ticks"] = c[193]; r["easpread_decay_max_tick_us"] = c[194]; r["easpread_decay_finished_early"] = c[195]; r["easpread_decay_threw"] = c[196];
            } // EA maintenance alarms spread (EaSpread.cs, docs/147): venue cleanup, pet pool alarm, relationship decay
            if (c.Length > 212) { r["etspread_largest_inventory_items"] = c[211]; r["etspread_max_items_tick"] = c[212]; } // ErrorTrap inventory check: biggest inventory run whole (their code), items in the busiest tick
            if (c.Length > 210) r["owspread_max_items_tick"] = c[210]; // NRaas Overwatch inventory items checked in the busiest tick of our pass (the budget unit)
            if (c.Length > 209) r["easpread_lots_max_units_tick"] = c[209]; // venue-cleanup units in the busiest tick (objects tested, cleaned or repaired, per-lot steps)
            if (c.Length > 208) r["easpread_decay_max_pairs_tick"] = c[208]; // relationships stepped in the busiest decay tick (the budget's unit)
            if (c.Length > 207) r["easpread_pets_extra_dropped"] = c[207]; // pet pool alarm fires from a second alarm chain, dropped (docs/147 §3.1)
            if (c.Length > 227) { r["owspread_max_type_us"] = c[223]; r["owspread_slow_types"] = c[224]; r["unseen_catchup_max_tick"] = c[225]; r["unseen_catchup_held"] = c[226]; r["unseen_catchup_max_us"] = c[227]; } // Overwatch types run whole at their slot (OverwatchSpread.cs); unseen motive catch-ups per sim tick (UnseenThrottle.cs, docs/144 §8)
            if (c.Length > 237) // route sources and redundant-plan cuts (RouteSources.cs, docs/151 §6); per bucket in routesrc_buckets
            {
                r["routesrc_plans"] = c[228]; r["routesrc_classify_us"] = c[229]; r["routesrc_legend_near"] = c[230]; r["routesrc_houseboat_legs"] = c[231];
                r["routesrc_bouncer_at_slot"] = c[232]; r["routesrc_idle_memo_hits"] = c[233]; r["legreplanskip_skipped"] = c[234];
                r["bouncerskip_skipped"] = c[235]; r["idlememo_skipped"] = c[236]; r["idlememo_capped"] = c[237];
                int[] rs = d.GetData("ts3fixes.routesrc") as int[];
                if (rs != null) r["routesrc_buckets"] = rs; // [0-15] plans, [16-31] us, [32-47] fails per bucket; [48-53] repeats <0.5/<2/<10 s x prev ok/fail; [54-59] leg-end action Boat/Vehicle/PortalTraversal/Portal/GetInBoat/other; [60-62] remainder start <0.5/<2/more m; [63] houseboat legs inside a replan
            }
            if (c.Length > 243) // docs/163 sync-plan callers: stuckchecknear (FewerPlans.cs), failrepeat (RouteBackoff.cs)
            {
                r["stuckchecknear_checks"] = c[238]; r["stuckchecknear_plans"] = c[239]; r["stuckchecknear_allfailed"] = c[240];
                r["failrepeat_recorded"] = c[241]; r["failrepeat_answered"] = c[242]; r["failrepeat_skipped_ms"] = c[243];
            }
            if (c.Length > 245) { r["owchain_alarms"] = c[244]; r["owchain_yields"] = c[245]; } // overwatchchain (OverwatchSpread.cs, docs/145 §10)
            if (c.Length > 247) { r["a10foreign_sent"] = c[246]; r["a10foreign_started"] = c[247]; } // asyncreplanforeign (RouteBackoff.cs, docs/176)
            if (c.Length > 250) { r["jobyield_steps"] = c[248]; r["jobyield_ticks"] = c[249]; r["jobyield_capped"] = c[250]; } // jobyield (RouteBackoff.cs StepAside, docs/183)
            if (c.Length > 254) { r["drivertask_car_sent"] = c[251]; r["drivertask_rider_sent"] = c[252]; r["stuckcheckown_sent"] = c[253]; r["ownertask_started"] = c[254]; } // drivertaskasync, stuckcheckown (RouteBackoff.cs OwnerTaskStart, docs/163 §7)
            if (c.Length > 259) { r["owstuck_slices"] = c[255]; r["owstuck_sims"] = c[256]; r["owstuck_max_stretch_us"] = c[257]; r["owstuck_runs"] = c[258]; r["owstuck_ms"] = c[259]; } // overwatchstuckslice (OverwatchStuck.cs, docs/145 §12)
            if (c.Length > 275) { r["seasonmarkercache_hits"] = c[270]; r["seasonmarkercache_passed"] = c[271]; r["seasonmarkercache_verifies"] = c[272]; r["seasonmarkercache_mismatches"] = c[273]; r["seasonmarkercache_seeds"] = c[274]; r["seasonmarkercache_markers"] = c[275]; } // seasonmarkercache (SeasonMarkerCache.cs, docs/74 §11 (a))
            if (c.Length > 278) { r["safespotyield_yields"] = c[276]; r["safespotyield_given_up"] = c[277]; r["safespotyield_not_yielded"] = c[278]; } // safespotyield (Fixes.cs SafeSpotYield, docs/74 §11 (b))
            if (c.Length > 289) // disposespread (DisposeSpread.cs, docs/74 §12)
            {
                r["disposespread_queued"] = c[280]; r["disposespread_destroyed"] = c[281]; r["disposespread_flushed"] = c[282];
                r["disposespread_skipped"] = c[283]; r["disposespread_max_depth"] = c[284]; r["disposespread_max_tick_us"] = c[285];
                r["disposespread_gone"] = c[286]; r["disposespread_full"] = c[287]; r["disposespread_dropped"] = c[288]; r["disposespread_max_wait_ticks"] = c[289];
            }
            if (c.Length > 292) { r["owstucknotice_held"] = c[290]; r["owstucknotice_summaries"] = c[291]; r["owstucknotice_named"] = c[292]; } // overwatchstucknotice (OverwatchNotice.cs, docs/145 §13)
            if (c.Length > 294) { r["owprobeplans_hidden"] = c[293]; r["owprobeplans_runs"] = c[294]; } // owprobeplans (OverwatchProbe.cs, docs/163 §9)
            if (c.Length > 296) { r["preplancb_precalls"] = c[295]; r["preplancb_doors_restored"] = c[296]; } // preplancb (RouteBackoff.cs PreCb, docs/185 §5)
            if (c.Length > 301) { r["stuckcheckcap_marked"] = c[297]; r["stuckcheck_noplan"] = c[298]; r["stuckcheck_notstuck"] = c[299]; r["stuckcheck_rearmed"] = c[300]; r["stuckcheck_reset"] = c[301]; } // stuck-check outcomes per check (FewerPlans.cs StuckCheckRun, docs/163 §10)
            if (c.Length > 312) { r["unseenfb_stuck_deferred"] = c[303]; r["unseenfb_stuck_seen"] = c[304]; r["unseenfb_marked"] = c[305]; r["unseenfb_cut"] = c[306]; r["unseenfbteleport_shortcuts"] = c[307]; r["unseenfbteleport_no_spot"] = c[308]; r["unseenfb_noretry"] = c[309]; r["unseenfb_seen"] = c[310]; r["unseenfb_refused"] = c[311]; r["unseenfb_max_ms"] = c[312]; } // unseen-Sim fallback (UnseenFallback.cs, docs/202); teleport names as verify-shortcut.ts reads them
            if (c.Length > 353) { r["ufloop_flagged"] = c[348]; r["ufloopbreak_sims"] = c[349]; r["ufloopbreak_lots"] = c[350]; r["ufloopbreak_lots_stopped"] = c[351]; r["ufloopbreak_steps"] = c[352]; r["ufloopbreak_refused"] = c[353]; } // docs/202 §5.7 E loop detector + breaker (UnseenFallbackLoop.cs)
            if (c.Length > 370) { r["unseenfbfinish_claims"] = c[363]; r["unseenfbfinish_shortcuts"] = c[364]; r["unseenfbfinish_no_spot"] = c[365]; r["unseenfbfinish_cancelled"] = c[366]; r["unseenfbfinish_flagged"] = c[367]; r["unseenfbfinish_rj_end"] = c[368]; r["unseenfbfinish_rj_route"] = c[369]; r["unseenfbfinish_max_hold_min"] = c[370]; } // docs/202 §3.4.2 finish the walk (UnseenFallbackFinish.cs; verify-shortcut names)
            if (c.Length > 372) { r["posture_chain_loops"] = c[371]; r["posturepopcycle_unwinds"] = c[372]; } // issue #89 (UnseenFallback.cs UfHeld, PosturePop.cs)
            if (c.Length > 325) { r["unseenfbsites_lists"] = c[323]; r["unseenfbsites_ids"] = c[324]; r["unseenfbsites_refused"] = c[325]; } // unseen-Sim list for ts3native's C1-C4 sites (UnseenFallback.cs, docs/202 §3.4)
            if (c.Length > 318) { r["unseenfbpre_shortcuts"] = c[313]; r["unseenfbpre_no_spot"] = c[314]; r["unseenfbpre_failfast"] = c[315]; r["unseenfbpre_cancelled"] = c[316]; r["unseenfbpre_holds"] = c[317]; r["unseenfbpre_max_hold_min"] = c[318]; }
            if (c.Length > 322) { r["unseenfbarrive_shortcuts"] = c[319]; r["unseenfbarrive_no_spot"] = c[320]; r["unseenfbleave_shortcuts"] = c[321]; r["unseenfbleave_no_spot"] = c[322]; } // docs/202 §3.6 (verify-shortcut names)
            if (c.Length > 327) { r["unseenfbpre_no_verdict"] = c[326]; r["unseenfbpre_filled"] = c[327]; } // docs/202 §3.5.1 risk (a) fix // docs/202 §3.5 D; names as verify-shortcut.ts reads them // unseen-Sim fallback (UnseenFallback.cs, docs/202); teleport names as verify-shortcut.ts reads them
            if (c.Length > 340) { r["unseenfbpre_rj_task"] = c[328]; r["unseenfbpre_rj_short"] = c[329]; r["unseenfbpre_rj_sim"] = c[330]; r["unseenfbpre_rj_townie"] = c[331]; r["unseenfbpre_rj_vehicle"] = c[332]; r["unseenfbpre_rj_samelot"] = c[333]; r["unseenfbpre_rj_lot"] = c[334]; r["unseenfbpre_rj_indoor"] = c[335]; r["unseenfbpre_rj_caller"] = c[336]; r["unseenfbpre_rj_noyield"] = c[337]; r["unseenfbpre_rj_colour"] = c[338]; r["unseenfbpre_rj_unroutable"] = c[339]; r["unseenfbleave_rj_goalseen"] = c[340]; } // docs/202 §3.5.1 D-family reject gates
            if (c.Length > 347) { r["unseenfbtrip_runs"] = c[341]; r["unseenfbtrip_shortcuts"] = c[342]; r["unseenfbtrip_no_spot"] = c[343]; r["unseenfbtrip_held"] = c[344]; r["unseenfbtrip_cancelled"] = c[345]; r["unseenfbtrip_rj_colour"] = c[346]; r["unseenfbtrip_rj_noyield"] = c[347]; } // docs/202 §3.6.4 lot trips with D's hold
            if (c.Length > 379) { r["seasonimposter_queued"] = c[373]; r["seasonimposter_warm"] = c[374]; r["seasonimposter_cold"] = c[375]; r["seasonimposter_flushed"] = c[376]; r["seasonimposter_dropped"] = c[377]; r["seasonimposter_max_ms"] = c[378]; r["seasonimposter_max_depth"] = c[379]; } // SeasonImposter.cs, issue #82
            if (c.Length > 390) { r["preferredservice_extra"] = c[380]; r["preferredservice_repicked"] = c[381]; r["preferredservice_swept"] = c[382]; r["socialworkeronlot_deferred"] = c[383]; r["socialworkeronlot_dropped"] = c[384]; r["eanullguards_bribe"] = c[385]; r["eanullguards_topic"] = c[386]; r["eanullguards_motives"] = c[387]; r["eanullguards_carry"] = c[388]; r["showstagethrowables_destroyed"] = c[389]; r["firepitchair_destroyed"] = c[390]; } // EaFixes.cs, issues #86-#90
            if (c.Length > 410) { r["ageupkeepoutfits_kept"] = c[391]; r["ageupkeepoutfits_nooutfit"] = c[392]; r["deadrefguards_relget"] = c[393]; r["deadrefguards_aging"] = c[394]; r["deadrefsweep_relkeys"] = c[395]; r["deadrefsweep_relentries"] = c[396]; r["deadrefsweep_aging"] = c[397]; r["deadrefsweep_alarmowners"] = c[398]; r["deadrefsweep_react"] = c[399]; r["deadrefsweep_coworkers"] = c[400]; r["deadrefsweep_topics"] = c[401]; r["deadrefsweep_fishers"] = c[402]; r["deadrefsweep_simfields"] = c[403]; r["deadrefsweep_passengers"] = c[404]; r["deadrefsweep_passes"] = c[405]; r["deadrefsweep_slices"] = c[406]; r["deadrefsweep_max_slice_us"] = c[407]; r["deadrefsweep_total_ms"] = c[408]; r["deadrefsweep_max_save_us"] = c[409]; r["deadrefsweep_refused"] = c[410]; } // EaFixes.cs #100, DeadRefs.cs #91
            if (c.Length > 422) { r["savecleanup_spread_passes"] = c[411]; r["savecleanup_spread_slices"] = c[412]; r["savecleanup_spread_max_slice_us"] = c[413]; r["savecleanup_spread_total_ms"] = c[414]; r["savecleanup_spread_refused"] = c[415]; r["savecleanupaggressive_snapshots"] = c[416]; r["savecleanupaggressive_pairs"] = c[417]; r["savecleanupaggressive_history"] = c[418]; r["savecleanupaggressive_dead_outfits"] = c[419]; r["savecleanupaggressive_dead_disposed"] = c[420]; r["savecleanupaggressive_cleanse_overwatch"] = c[421]; r["savecleanupaggressive_dead_passport"] = c[422]; }
            if (c.Length > 426) { r["played_households"] = c[423]; r["played_households_added"] = c[424]; r["savecleanup_light_pictures"] = c[425]; r["savecleanupaggressive_played_skipped"] = c[426]; } // PlayedHouseholds.cs (docs/14 section 8.6) // SaveCleanupSpread.cs (docs/14 section 8)
            if (c.Length > 438) { r["compaction_saves"] = c[427]; r["compaction_started"] = c[428]; r["compaction_offered"] = c[429]; r["compaction_accepted"] = c[430]; r["compaction_declined"] = c[431]; r["compaction_refused_state"] = c[432]; r["compaction_failed"] = c[433]; r["compaction_recorded"] = c[434]; r["compaction_requeued"] = c[435]; r["compaction_requeue_skipped"] = c[436]; r["compaction_not_restorable"] = c[437]; r["compaction_requeue_fail"] = c[438]; }
            if (c.Length > 439) r["compaction_restored"] = c[439]; // Compaction.cs (docs/204)
            if (c.Length > 465) // AutOffload.cs (docs/208): Mode R per candidate, dry checks at the game's own call
            {
                string[] on = { "autoff_env_items", "autoff_env_a0", "autoff_env_a2", "autoff_env_a4", "autoff_env_a5", "autoff_env_exc", "autoff_env_dry", "autoff_env_dry_eq", "autoff_env_game_eq",
                    "autoff_bcast_items", "autoff_bcast_a0", "autoff_bcast_a1", "autoff_bcast_a2", "autoff_bcast_a4", "autoff_bcast_a5", "autoff_bcast_exc", "autoff_bcast_dry", "autoff_bcast_dry_eq" };
                for (int i = 0; i < on.Length; i++) r[on[i]] = c[448 + i];
                r["autoff_reasons"] = d.GetData("ts3fixes.autoffload.reasons");
            }
            if (c.Length > 480) // EaVacation.cs (issue #97, docs/210)
            {
                string[] vn = { "vacexport_exported", "vacexport_dreams", "vacstoreguard_readded", "vacstoreguard_threw", "vacstoreguard_load_bringback", "vacstoreguard_load_ended",
                    "vacreturnskip_skipped", "vacreturnskip_ended", "vacteendelete_deferred", "vacteendelete_rejoined", "vacteendelete_returns", "vacexitreturn_back",
                    "vaclistenernull_skipped", "vacimportfix_ids", "vacimportfix_expiry" };
                for (int i = 0; i < vn.Length; i++) r[vn[i]] = c[466 + i];
            }
            if (c.Length > 541) { r["autliveguard_windows"] = c[538]; r["autliveguard_skipwindows"] = c[539]; r["autliveguard_skipped"] = c[540]; r["autliveguard_ratio_pm"] = c[541]; } // AutLive.cs cost guard (docs/124 §17.10)
            if (c.Length > 4061) { r["unseenfbghost_holds"] = c[4058]; r["unseenfbghost_shortcuts"] = c[4059]; r["unseenfbghost_lastfail"] = c[4060]; r["unseenfbghost_g3_refused"] = c[4061]; } // unseenfbghost (UnseenFallback.cs, docs/202 §3.10)
            if (c.Length > 4089) { r["unseenhouseboatview_asked"] = c[4084]; r["unseenhouseboatview_changed"] = c[4085]; r["unseenfbnosync_asked"] = c[4086]; r["unseenfbnosync_recovered"] = c[4087]; r["safespotplanyield_yields"] = c[4088]; r["safespotplanyield_given_up"] = c[4089]; } // unseenhouseboatview, unseenfbnosync (RouteBackoff.cs), safespotplanyield (Fixes.cs SafeSpot), docs/202 §3.10
            if (c.Length > 4665) { r["spotwaitattr_slow"] = c[4662]; r["spotwaitattr_frame"] = c[4663]; r["spotwaitattr_job"] = c[4664]; r["spotwaitattr_frame_ms"] = c[4665]; } // docs/641 (SpotWaitAttr.cs)
            if (c.Length > 1951) { r["minirelset_ours"] = c[1943]; r["minirelset_ea"] = c[1944]; r["minirelset_errors"] = c[1945]; r["stucktaskflag_other_tasks"] = c[1946]; r["watchdogbusydefer_refused"] = c[1947]; r["watchdogbusydefer_deferred"] = c[1948]; r["watchdogbusydefer_capped"] = c[1949]; } // docs/665 minirelset (AlgoSweep665.cs), docs/662 stutter sweep (StutterSweep.cs)
            if (c.Length > 1951) { r["safespotnospot_skipped"] = c[1950]; r["safespotnospot_recorded"] = c[1951]; } // safespotnospot (Fixes.cs SafeSpotBody, the s152-s189 runs)
            if (c.Length > 574) // AutLive.cs autlivelate (docs/217 L1) and G8 counters (docs/124 §8)
            {
                string[] ln = { "autlivelate_slices", "autlivelate_ref_age", "autlivelate_ref_epoch", "autlivelate_ref_state", "autlivelate_ref_lot",
                    "autlivelate_ref_head", "autlivelate_ref_actor", "autlivelate_ref_other", "autlivelate_consumed", "autlivelate_stale",
                    "autlivelate_age1", "autlivelate_age2", "autlivelate_age3", "autlivelate_us_consumed", "autlivelate_us_late_game",
                    "autlivelate_us_invalid_game", "g8_pushes", "g8_null_picks", "g8_gohome", "g8_simhours_x100", "g8_lat0", "g8_lat1",
                    "g8_lat2", "g8_lat3", "g8_lat4" };
                for (int i = 0; i < ln.Length; i++) r[ln[i]] = c[550 + i];
            }
            if (c.Length > 610) { r["autshadow_rain_refused_span"] = c[607]; r["autshadow_rain_refused_tid"] = c[608]; r["autshadow_rain_hook"] = c[609]; r["autshadow_rain_done"] = c[610]; } // AutShadow.cs `rain` aborts by path
            if (c.Length > 658) // UnseenFallback.cs unseenroute2 (docs/202 §3.9.5-§3.9.7)
            {
                string[] u2 = { "unseenroute_other_task", "unseenroute_rj_nested", "unseenroute_group", "unseenroute_rj_group", "unseenroute_child",
                    "unseenroute_b_pass", "unseenroute_c_learn", "unseenroute_c_hit", "unseenroute_d_check", "unseenroute_d_repair",
                    "unseenroute_ghost_start", "unseenroute_ghost_exit" };
                for (int i = 0; i < u2.Length; i++) r[u2[i]] = c[647 + i];
                int n = c[653] + c[654];
                r["unseenroute_c_hit_pm"] = n > 0 ? (int)((long)c[654] * 1000 / n) : -1;  // C warm-up: hits per mille of C asks
            }
            if (c.Length > 646) // UnseenFallback.cs unseenroute (docs/202 §3.9)
            {
                string[] ur = { "unseenroute_acts", "unseenroute_no_verdict", "unseenroute_colour_unknown", "unseenroute_fast", "unseenroute_snap_mid", "unseenroute_snap_stand" };
                for (int i = 0; i < ur.Length; i++) r[ur[i]] = c[641 + i];
            }
            if (c.Length > 2001) { r["menumaven_reads"] = c[2000]; r["menumaven_done"] = c[2001]; } // MenuMaven.cs, docs/501
            if (c.Length > 4005) { r["skateloop_ended"] = c[4003]; r["skateloop_seen_off"] = c[4004]; r["skateloop_errors"] = c[4005]; } // SkateLoop.cs: skating path spins ended / seen with the switch off / errors
            if (c.Length > 4008) { r["rinkexit_fixed"] = c[4006]; r["rinkexit_ghosts"] = c[4007]; r["rinkexit_errors"] = c[4008]; } // RinkExit.cs
            if (c.Length > 4011) { r["surfline_fixed"] = c[4009]; r["surfline_ghosts"] = c[4010]; r["surfline_errors"] = c[4011]; } // SurfLine.cs
            if (c.Length > 4014) { r["skateoccult_ended"] = c[4012]; r["skateoccult_seen_off"] = c[4013]; r["skateoccult_errors"] = c[4014]; } // SkateOccult.cs
            if (c.Length > 2253) { r["mooddrift_corrected"] = c[2251]; r["mooddrift_points"] = c[2252]; r["mooddrift_errors"] = c[2253]; } // MoodDrift.cs (corrected also counts with the switch off)
            if (c.Length > 2280) { r["moodpending_seen"] = c[2278]; r["moodpending_skipped"] = c[2279]; r["moodpending_errors"] = c[2280]; } // MoodPending.cs (seen also counts off)
            if (c.Length > 1059) { r["weddingcleanup_guarded"] = c[1058]; r["weddingcleanup_errors"] = c[1059]; } // WeddingCleanup.cs, registry fixes-1058
            if (c.Length > 669) // AutLive.cs unseen-direct pacing + G8 by actor class (docs/222 §8)
            {
                string[] pg = { "autunseen_pace_us", "autunseen_pace_forced", "g8_unseen_searches", "g8_unseen_pushes", "g8_unseen_null_picks",
                    "g8_unseen_gohome", "g8_seen_searches", "g8_seen_pushes", "g8_seen_null_picks", "g8_seen_gohome", "g8_unseen_simhours_x100" };
                for (int i = 0; i < pg.Length; i++) r[pg[i]] = c[659 + i];
            }
            if (c.Length > 679) // AutLive.cs autunseencmp Dry per-definition compare (docs/222 §9)
            {
                string[] dc = { "autunseen_cmp_searches", "autunseen_cmp_pairs", "autunseen_cmp_wfail_gpass", "autunseen_cmp_wpass_gfail", "autunseen_cmp_both_pass",
                    "autunseen_cmp_both_fail", "autunseen_cmp_late_pairs", "autunseen_cmp_late_mis", "autunseen_cmp_obj_skipped", "autunseen_cmp_snapped" };
                for (int i = 0; i < dc.Length; i++) r[dc[i]] = c[670 + i];
            }
            if (c.Length > 640) // AutLive.cs unseen-direct go-live (docs/222, switch autunseen)
            {
                string[] un = { "autunseen_posted", "autunseen_seen_post", "autunseen_snap_resume", "autunseen_snap_slice", "autunseen_dropped",
                    "autunseen_direct", "autunseen_pairs", "autunseen_offlist", "autunseen_obj_game", "autunseen_test_pass", "autunseen_test_fail",
                    "autunseen_vanilla", "autunseen_nopick", "autunseen_tagged", "autunseen_flip_kept", "autunseen_flip_cancel",
                    "autunseen_guard_windows", "autunseen_guard_skipwindows", "autunseen_guard_skipped", "autunseen_guard_ratio_pm",
                    "autunseen_cost_us", "autunseen_saved_us", "autlive_b14_ads", "autlive_b14_us", "autunseen_dry_runs",
                    "autunseen_dry_top10", "autunseen_dry_top1", "autunseen_exc", "autunseen_dry_seen_runs", "autunseen_test_us" };
                for (int i = 0; i < un.Length; i++) r[un[i]] = c[611 + i];
            }
            if (c.Length > 601) // AutLive.cs per-search feature mask (AutLiveCore.Feat): searches / mismatches / give-ups per bit
            {
                string[] fb = { "late", "prelearn", "tierreqlots", "rain", "desirefn", "satb", "guard", "cold", "partial" };
                for (int i = 0; i < fb.Length; i++) { r["feat_" + fb[i] + "_searches"] = c[575 + i]; r["feat_" + fb[i] + "_mis"] = c[584 + i]; r["feat_" + fb[i] + "_drop"] = c[593 + i]; }
            }
            if (c.Length > 776) // AutOffload.cs autofft2, autofflot (docs/208 §9)
            {
                string[] rk = { "autoff_t2_items", "autoff_t2_a0", "autoff_t2_a2", "autoff_t2_a4", "autoff_t2_a5", "autoff_t2_exc",
                    "autoff_lot_items", "autoff_lot_a0", "autoff_lot_a2", "autoff_lot_a4", "autoff_lot_a5", "autoff_lot_exc", "autoff_lot_dry", "autoff_lot_dry_eq" };
                for (int i = 0; i < rk.Length; i++) r[rk[i]] = c[763 + i];
            }
            if (c.Length > 883) // AutOffload.cs autofft2ic (docs/126 §8)
            {
                string[] ic = { "autoff_t2ic_items", "autoff_t2ic_eq", "autoff_t2ic_mis", "autoff_t2ic_abort", "autoff_t2ic_skip", "autoff_t2ic_exc" };
                for (int i = 0; i < ic.Length; i++) r[ic[i]] = c[878 + i];
            }
            if (c.Length > 891) // AutShadow.cs tier-2 P1 (docs/219 §3.1): worker aborts by class, drag pre-warm fills
            {
                string[] p1 = { "aut_t2_inuse_soil", "aut_t2_inuse_hoop", "aut_t2_inuse_arcade", "aut_t2_inuse_skewer", "aut_t2_inuse_cone",
                    "aut_t2_inuse_prop", "aut_t2_fire", "aut_t2_dragwarm" };
                for (int i = 0; i < p1.Length; i++) r[p1[i]] = c[884 + i];
            }
            if (c.Length > 902) // AutShadow.cs tier-2 H7-H10 (docs/126 §3): cache/tuning aborts, drag and LOD answers
            {
                string[] h = { "aut_t2_cache", "aut_t2_tuning", "aut_t2_drag", "aut_t2_lod", "aut_t2_lod_stale" };
                for (int i = 0; i < h.Length; i++) r[h[i]] = c[898 + i];
            }
            if (c.Length > 943) // AutShadow.cs tier-2 P2 (docs/data/tier2-rows35-handoff.md): CauseEffect pre-warm, front-door memo, BuyModeSuite guard
            {
                string[] p2 = { "aut_t2_cewarm", "aut_t2_ce_abort", "aut_t2_door", "aut_t2_door_abort", "aut_t2_suite", "aut_t2_suite_abort" };
                for (int i = 0; i < p2.Length; i++) r[p2[i]] = c[938 + i];
            }
            if (c.Length > 944) r["aut_t2_callpet"] = c[944]; // AutShadow.cs tier-2 P3: CallPet self Tests on the worker, shared list put back
            if (c.Length > 952) { r["gangway_lines"] = c[950]; r["gangway_unseen_ms"] = c[951]; r["gangway_other_ms"] = c[952]; } // HitchCause.cs boatreplanlog gangway fixups, docs/247 §13.3 R1
            if (c.Length > 927) // AutLocalProbe.cs tier-2 L0 (docs/data/tier2-local-phase-handoff.md §7): local phase by actor class
            {
                string[] l0 = { "aut_l0_n_hh", "aut_l0_n_seen", "aut_l0_n_unseen", "aut_l0_us_hh", "aut_l0_us_seen", "aut_l0_us_unseen",
                    "aut_l0_pairn_hh", "aut_l0_pairn_seen", "aut_l0_pairn_unseen", "aut_l0_pairs_hh", "aut_l0_pairs_seen", "aut_l0_pairs_unseen",
                    "aut_l0_side_n", "aut_l0_side_us", "aut_l0_nolocal_n", "aut_l0_nolocal_us", "aut_l0_r_activelot", "aut_l0_r_samelot",
                    "aut_l0_r_daycare", "aut_l0_r_resort", "aut_l0_r_household", "aut_l0_r_other", "aut_l0_span_ms", "aut_l0_nested", "aut_l0_exc" };
                for (int i = 0; i < l0.Length; i++) r[l0[i]] = c[903 + i];
            }
            if (c.Length > 1157) // AutLocalProbe.cs autt2lcov (docs/276 rank 5 piece 1): local-phase C2 by local allow-list, per class
            {
                string[] cov = { "aut_lcov_on_n_hh", "aut_lcov_on_n_seen", "aut_lcov_on_n_unseen", "aut_lcov_on_us_hh", "aut_lcov_on_us_seen", "aut_lcov_on_us_unseen",
                    "aut_lcov_off_n_hh", "aut_lcov_off_n_seen", "aut_lcov_off_n_unseen", "aut_lcov_off_us_hh", "aut_lcov_off_us_seen", "aut_lcov_off_us_unseen", "aut_lcov_live" };
                for (int i = 0; i < cov.Length; i++) r[cov[i]] = c[1145 + i];
            }
            if (c.Length > 1181) // AutShadowLocal.cs autt2local (docs/276 rank 5 piece 3): local request driver, Mode R/W shadow
            {
                string[] lp = { "aut_lp_post", "aut_lp_off", "aut_lp_notmanager", "aut_lp_forced", "aut_lp_scopehh", "aut_lp_scopeunknown", "aut_lp_nolocal", "aut_lp_busy",
                    "aut_lp_notready", "aut_lp_refdone", "aut_lp_workdone", "aut_lp_dropped", "aut_lp_pairs", "aut_lp_dup", "aut_lp_cap", "aut_lp_skip", "aut_lp_pass",
                    "aut_lp_fail", "aut_lp_abort", "aut_lp_pairexc", "aut_lp_noop", "aut_lp_cacheab", "aut_lp_exc", "aut_lp_refpairs" };
                for (int i = 0; i < lp.Length; i++) r[lp[i]] = c[1158 + i];
            }
            if (c.Length > 1184) { r["aut_lp_rows"] = c[1182]; r["aut_lp_rowcap"] = c[1183]; r["aut_lp_rowmax"] = c[1184]; } // AutShadowLocal.cs piece 4 local object rows
            if (c.Length > 1199) { string[] lm = { "aut_lp_a0", "aut_lp_a1", "aut_lp_a2", "aut_lp_a3", "aut_lp_a4", "aut_lp_a5", "aut_lp_walkmiss", "aut_lp_g_pairs", "aut_lp_g_equal", "aut_lp_g_testagree", "aut_lp_g_top1", "aut_lp_g_top1agree", "aut_lp_g_ordermiss", "aut_lp_g_only", "aut_lp_g_cap" }; for (int k = 0; k < lm.Length; k++) r[lm[k]] = c[1185 + k]; } // AutShadowLocal.cs piece 5 Mode R compare + game report
            if (c.Length > 537) { r["autoff_tick_items"] = c[534]; r["autoff_tick_a0"] = c[535]; r["autoff_tick_a2"] = c[536]; r["autoff_tick_unfinished"] = c[537]; } // AutOffload.cs autofftick (docs/206 §15)
            if (c.Length > 490) // AutOffload.cs (docs/208 §8): ready store and the apply at the game's own call
            {
                string[] ap = { "autoff_env_ready", "autoff_env_applied", "autoff_env_apply_none", "autoff_env_apply_stale", "autoff_env_apply_dry_eq",
                    "autoff_bcast_ready", "autoff_bcast_applied", "autoff_bcast_apply_none", "autoff_bcast_apply_stale", "autoff_bcast_dry_order" };
                for (int i = 0; i < ap.Length; i++) r[ap[i]] = c[481 + i];
            }
            if (c.Length > 962) // AutOffload.cs autoffunseen (docs/208 §10): fresh answers sent to the game's own path by scope
            {
                string[] sc = { "autoff_env_scope_household", "autoff_env_scope_seen", "autoff_env_scope_unknown",
                    "autoff_bcast_scope_household", "autoff_bcast_scope_seen", "autoff_bcast_scope_unknown" };
                for (int i = 0; i < sc.Length; i++) r[sc[i]] = c[957 + i];
            }
            if (c.Length > 987) { r["autoff_env_pick_overdue"] = c[985]; r["autoff_env_asked_expired"] = c[986]; r["autoff_env_never_asked"] = c[987]; } // AutOffload.cs env pickup loss (docs/208 §11)
            if (c.Length > 1048) { r["autoff_env_pick_scoped"] = c[1047]; r["autoff_bcast_pick_scoped"] = c[1048]; } // AutOffload.cs autoffunseen pick scope (docs/208 §12)
            if (c.Length > 7602) { r["fvstandpick_fixed"] = c[7600]; r["fvstandpick_would"] = c[7601]; r["fvstandpick_errors"] = c[7602]; } // FvStandPick.cs (docs/929)
            if (c.Length > 7609) { r["missingkeyremove_fixed_relationship"] = c[7605]; r["missingkeyremove_fixed_daycare"] = c[7606]; r["missingkeyremove_fixed_service"] = c[7607]; r["missingkeyremove_would"] = c[7608]; r["missingkeyremove_errors"] = c[7609]; } // MissingKeyRemove.cs (docs/929)
            if (c.Length > 7618) { r["emptylistguard_fixed_shoo"] = c[7612]; r["emptylistguard_fixed_bowling"] = c[7613]; r["emptylistguard_fixed_telescope"] = c[7614]; r["emptylistguard_fixed_professor"] = c[7615]; r["emptylistguard_fixed_grouping"] = c[7616]; r["emptylistguard_would"] = c[7617]; r["emptylistguard_errors"] = c[7618]; } // EmptyListGuard.cs (docs/929)
            if (c.Length > 7630) { r["emptypickend_fixed"] = c[7620]; r["emptypickend_would"] = c[7621]; r["emptypickend_errors"] = c[7622]; string[] peNames = { "nectar", "sandbox", "buffet", "adoption", "mailbox", "ghost", "moving", "future" }; for (int pi = 0; pi < peNames.Length; pi++) r["emptypickend_fixed_" + peNames[pi]] = c[7623 + pi]; } // EmptyPickEnd.cs (docs/929), household split by emptypickendhh
            if (c.Length > 10045) { r["consignreturnhh_enabled"] = c[10042]; r["consignreturnhh_would"] = c[10043]; r["consignreturnhh_errors"] = c[10044]; r["consignreturnhh_runs"] = c[10045]; } // ConsignReturn.cs (docs/2099)
            if (c.Length > 116642) { r["earlyrelic_kept"] = c[116641]; r["earlyrelic_would"] = c[116642]; r["earlyconsign_found"] = c[116633]; r["earlyconsign_would"] = c[116634]; r["earlyconsign_own"] = c[116635]; r["earlyconsign_family"] = c[116636]; r["earlyconsign_noplace"] = c[116637]; r["earlyconsign_errors"] = c[116638]; r["earlyconsign_eafailed"] = c[116639]; r["earlyconsign_trips"] = c[116640]; } // EarlyConsign.cs (docs/12308)
            if (c.Length > 1114) // EnvBcProbes.cs (docs/274 R1 envlistmemo, R2 bcposdry): dry probes, counts only
            {
                string[] el = { "envlistmemo_calls", "envlistmemo_first", "envlistmemo_hit", "envlistmemo_hit_wrong", "envlistmemo_miss_same", "envlistmemo_miss_diff",
                    "envlistmemo_exc", "envlistmemo_scans", "envlistmemo_events", "envlistmemo_clears", "envlistmemo_list_ms", "envlistmemo_hit_ms",
                    "bcposdry_pulses", "bcposdry_compared", "bcposdry_set_eq", "bcposdry_order_eq", "bcposdry_missing", "bcposdry_extra",
                    "bcposdry_exc", "bcposdry_tables", "bcposdry_table_ms", "bcposdry_scan_ms", "bcposdry_game_ms", "bcposdry_aborts" };
                for (int i = 0; i < el.Length; i++) r[el[i]] = c[1091 + i];
            }
            if (c.Length > 1240) // EnvBcProbes.cs (docs/274 §9 R1 envlistmemoapply / envlistmemoverify): unseen-only env list reuse
            {
                string[] ea = { "envlistapply_scans", "envlistapply_reuse", "envlistapply_live", "envlistapply_fb_actor", "envlistapply_fb_other",
                    "envlistapply_fb_notindoor", "envlistapply_fb_seqover", "envlistapply_exc", "envlistapply_verify", "envlistapply_verify_diff", "envlistapply_verify_reorder" };
                for (int i = 0; i < ea.Length; i++) r[ea[i]] = c[1230 + i];
            }
            if (c.Length > 1260) // EnvListExact.cs (docs/274 §11 R1 envlistmemoexact, every Sim; envscancost by scope)
            {
                string[] ex = { "envlistexact_scans", "envlistexact_reuse", "envlistexact_capture", "envlistexact_fb_notindoor", "envlistexact_fb_puddle",
                    "envlistexact_fb_lot", "envlistexact_fb_noprint", "envlistexact_exc", "envlistexact_verify", "envlistexact_verify_diff", "envlistexact_fb_player",
                    "envlistexact_lot_off", "envlistexact_foreign", "envlistexact_refresh_seen",
                    "envscancost_calls_household", "envscancost_calls_seen", "envscancost_calls_unseen",
                    "envscancost_us_household", "envscancost_us_seen", "envscancost_us_unseen" };
                for (int i = 0; i < ex.Length; i++) r[ex[i]] = c[1241 + i];
                if (c.Length > 1261) r["envlistexact_fb_worker"] = c[1261];
                if (c.Length > 1262) r["envlistexact_standdown"] = c[1262];
            }
            if (c.Length > 447) { r["venuememo_tuning_hits"] = c[440]; r["venuememo_tuning_misses"] = c[441]; r["venuememo_tuning_mismatches"] = c[442]; r["venuememo_clears"] = c[443]; r["venuememo_scores"] = c[444]; r["venuememo_passed"] = c[445]; r["venuememo_score_mismatches"] = c[446]; r["venuememo_score_checks"] = c[447]; } // VenueMemo.cs (docs/122 section 14.24)
            if (c.Length > 16250) { r["lockeyremap_swapped"] = c[11800]; r["lockeyremap_kept"] = c[11801]; r["lockeyremap_errors"] = c[11802]; r["lockeyremap_would"] = c[16250]; } // LocKeyRemap.cs (docs/2202)
            if (c.Length > 533) // WakePark.cs (docs/211): unseen wake-ups by class (seen/unseen x high/low LOD), park and poll
            {
                string[] k4 = { "_seen_hi", "_seen_lo", "_unseen_hi", "_unseen_lo" }, kr = { "_full_seen", "_full_unseen", "_bcast_seen", "_bcast_unseen" };
                for (int i = 0; i < 4; i++)
                {
                    r["wake_su_pass" + k4[i]] = c[491 + i]; r["wake_su_us" + k4[i]] = c[495 + i]; r["wake_su_samples" + k4[i]] = c[530 + i];
                    r["wake_poll" + k4[i]] = c[499 + i]; r["wake_idle" + k4[i]] = c[505 + i]; r["wake_react" + kr[i]] = c[509 + i]; r["wake_react_us" + kr[i]] = c[513 + i];
                }
                r["wake_wait_seen"] = c[503]; r["wake_wait_unseen"] = c[504]; r["wake_yielded"] = c[517]; r["wake_classify"] = c[518]; r["wake_classify_us"] = c[519];
                r["wake_parks"] = c[520]; r["wake_park_ticks"] = c[521]; r["wake_park_early"] = c[522]; r["wake_wakeall"] = c[523]; r["wake_park_refused"] = c[524];
                r["wake_poll_long"] = c[525]; r["wake_poll_woken"] = c[526]; r["wake_poll_deadline"] = c[527]; r["wake_poll_shared"] = c[528]; r["wake_poll_over"] = c[529];
            }
            if (c.Length > 743) // UnseenCost.cs (docs/227): unseen-check cost probe (unseencost); unseen-cost-report.ts reads these
            {
                string[] us = { "far", "refresh", "simunseen", "townie", "gohome", "pos", "lot", "goal", "dispose", "gate", "ufwhy" };
                for (int i = 0; i < us.Length; i++)
                {
                    r["unseencost_" + us[i] + "_calls"] = c[690 + 4 * i]; r["unseencost_" + us[i] + "_top"] = c[691 + 4 * i];
                    r["unseencost_" + us[i] + "_timed"] = c[692 + 4 * i]; r["unseencost_" + us[i] + "_us"] = c[693 + 4 * i];
                }
                string[] ux = { "onscreen", "camask", "viewread", "sim_asks", "sim_distinct", "ticks", "self_n", "self_us", "floor_n", "floor_us" };
                for (int i = 0; i < ux.Length; i++) r["unseencost_" + ux[i]] = c[734 + i];
            }
            if (c.Length > 757) // UnseenCost.cs sites 11-12 (docs/227 §9): the unseen table's script reads
            {
                string[] us2 = { "utfetch", "utlookup" };
                for (int i = 0; i < us2.Length; i++)
                {
                    r["unseencost_" + us2[i] + "_calls"] = c[750 + 4 * i]; r["unseencost_" + us2[i] + "_top"] = c[751 + 4 * i];
                    r["unseencost_" + us2[i] + "_timed"] = c[752 + 4 * i]; r["unseencost_" + us2[i] + "_us"] = c[753 + 4 * i];
                }
            }
            if (c.Length > 26077) { r["dooradjport_would"] = c[5921] - c[26075]; r["dooradjport_fixed"] = c[5924] - c[26071]; r["dooradjport_errors"] = c[5934]; r["dooradjporthh_would"] = c[26075]; r["dooradjporthh_fixed"] = c[26071]; r["dooradjslot_would"] = c[5921] - c[26075]; r["dooradjslot_fixed"] = c[5926] - c[26072]; r["dooradjslot_errors"] = c[5934]; r["dooradjslothh_would"] = c[26075]; r["dooradjslothh_fixed"] = c[26072]; r["dooradjsnap_would"] = c[26070] - c[26076]; r["dooradjsnap_fixed"] = c[5929] - c[26073]; r["dooradjsnap_errors"] = c[5934]; r["dooradjsnaphh_would"] = c[26076]; r["dooradjsnaphh_fixed"] = c[26073]; r["dooradjjig_would"] = c[5944] - c[26077]; r["dooradjjig_fixed"] = c[5942] - c[26074]; r["dooradjjig_errors"] = c[5946]; r["dooradjjighh_would"] = c[26077]; r["dooradjjighh_fixed"] = c[26074]; } // DoorAdj.cs / DoorAdjJig.cs (docs/914, #907)
            if (c.Length > 116668) { for (int i = 0; i < 2; i++) { int b = 116663 + 3 * i; string n = i == 0 ? "eggcancelkeep" : "egghuntlate"; r[n + "_would"] = c[b]; r[n + "_fixed"] = c[b + 1]; r[n + "_errors"] = c[b + 2]; } } // EggHunt1223.cs
            if (c.Length > 116848) { r["plumbobkeep_would"] = c[116846]; r["plumbobkeep_fixed"] = c[116847]; r["plumbobkeep_errors"] = c[116848]; } // Hideouts1223.cs
            if (c.Length > 116851) { r["gemcutown_would"] = c[116849]; r["gemcutown_fixed"] = c[116850]; r["gemcutown_errors"] = c[116851]; } // Hideouts1223.cs
            if (c.Length > 749) // UnseenTable.cs (docs/227 §6): the central unseen table, script side (native [UnseenTable], --ab unseentable)
            {
                string[] ut = { "ticks", "answers", "norow", "mis_unsafe", "mis_safe", "compared" };
                for (int i = 0; i < ut.Length; i++) r["unseentable_" + ut[i]] = c[744 + i];
            }
            Dictionary<string, int> ufCallers = d.GetData("ts3fixes.unseenfb.callers") as Dictionary<string, int>; // caller frames D refused (gate 336)
            if (ufCallers != null) { List<object> l = new List<object>(); foreach (KeyValuePair<string, int> kv in ufCallers) l.Add(kv.Value + " " + kv.Key); r["unseenfbpre_callers"] = l; }
            if (c.Length > 7372) { r["elevgone_would"] = c[7364]; r["elevgone_fixed"] = c[7362]; r["elevgone_errors"] = c[7366]; r["elevgone_exempt"] = c[7365]; r["elevgone_looks"] = c[7360]; r["elevgone_line"] = c[7361]; r["elevgone_use"] = c[7363]; r["elevgone_destroyed"] = c[7367]; r["elevgone_firstlooks"] = c[7368]; r["elevcancelkeep_fixed"] = c[7369]; r["elevcancelkeep_would"] = c[7370]; r["elevcancelkeep_exempt"] = c[7371]; r["elevcancelkeep_dropped"] = c[7372]; r["elevcancelkeep_errors"] = c[7366]; } // ElevGone.cs
            Dictionary<string, int> urRj = d.GetData("ts3fixes.unseenroute.rj") as Dictionary<string, int>; // relaxed D refusals "gate:reason" (docs/202 §3.9.7b)
            if (urRj != null) { List<object> l = new List<object>(); foreach (KeyValuePair<string, int> kv in urRj) l.Add(kv.Value + " " + kv.Key); r["unseenroute_rj_detail"] = l; }
            if (c.Length > 109032) { r["mailgonesender_would"] = c[109030]; r["mailgonesender_fixed"] = c[109031]; r["mailgonesender_errors"] = c[109032]; } // MailStuck.cs
            if (c.Length > 109035) { r["mailleftover_would"] = c[109033]; r["mailleftover_fixed"] = c[109034]; r["mailleftover_errors"] = c[109035]; } // MailStuck.cs
            if (c.Length > 109038) { r["thankyoulist_would"] = c[109036]; r["thankyoulist_fixed"] = c[109037]; r["thankyoulist_errors"] = c[109038]; } // MailStuck.cs
            if (c.Length > 109062) { r["fieldtripend_would"] = c[109060]; r["fieldtripend_fixed"] = c[109061]; r["fieldtripend_errors"] = c[109062]; } // SchoolTrips.cs
            if (c.Length > 109065) { r["failwarnparent_would"] = c[109063]; r["failwarnparent_fixed"] = c[109064]; r["failwarnparent_errors"] = c[109065]; } // SchoolTrips.cs
            if (c.Length > 111002) { r["simbroadcastreset_would"] = c[111000]; r["simbroadcastreset_fixed"] = c[111001]; r["simbroadcastreset_errors"] = c[111002]; } // BroadcastReset.cs
            if (c.Length > 111005) { r["simbroadcastold_would"] = c[111003]; r["simbroadcastold_fixed"] = c[111004]; r["simbroadcastold_errors"] = c[111005]; } // BroadcastReset.cs
            if (c.Length > 109002) { r["moneytreeseed_would"] = c[109000]; r["moneytreeseed_fixed"] = c[109001]; r["moneytreeseed_errors"] = c[109002]; } // MoneyTree.cs
            if (c.Length > 109005) { r["moneytreestuck_would"] = c[109003]; r["moneytreestuck_fixed"] = c[109004]; r["moneytreestuck_errors"] = c[109005]; } // MoneyTree.cs
            if (c.Length > 68022) { r["roommatetend_would"] = c[68020]; r["roommatetend_fixed"] = c[68021]; r["roommatetend_errors"] = c[68022]; } // GardenFixes.cs
            if (c.Length > 68025) { r["dormantchain_would"] = c[68023]; r["dormantchain_fixed"] = c[68024]; r["dormantchain_errors"] = c[68025]; } // GardenFixes.cs
            if (c.Length > 68028) { r["neighborwater_would"] = c[68026]; r["neighborwater_fixed"] = c[68027]; r["neighborwater_errors"] = c[68028]; } // GardenFixes.cs
            if (c.Length > 68031) { r["harvestquality_would"] = c[68029]; r["harvestquality_fixed"] = c[68030]; r["harvestquality_errors"] = c[68031]; } // GardenFixes.cs
            if (c.Length > 68034) { r["waterkeepmost_would"] = c[68032]; r["waterkeepmost_fixed"] = c[68033]; r["waterkeepmost_errors"] = c[68034]; } // GardenFixes.cs
            if (c.Length > 68037) { r["waterfloor_would"] = c[68035]; r["waterfloor_fixed"] = c[68036]; r["waterfloor_errors"] = c[68037]; } // GardenFixes.cs
            if (c.Length > 68040) { r["seedpickeven_would"] = c[68038]; r["seedpickeven_fixed"] = c[68039]; r["seedpickeven_errors"] = c[68040]; } // GardenFixes.cs
            if (c.Length > 68043) { r["seedhelperall_would"] = c[68041]; r["seedhelperall_fixed"] = c[68042]; r["seedhelperall_errors"] = c[68043]; } // GardenFixes.cs
            if (c.Length > 68046) { r["plantseedkeep_would"] = c[68044]; r["plantseedkeep_fixed"] = c[68045]; r["plantseedkeep_errors"] = c[68046]; } // GardenFixes.cs
            if (c.Length > 68049) { r["compostquality_would"] = c[68047]; r["compostquality_fixed"] = c[68048]; r["compostquality_errors"] = c[68049]; } // GardenFixes.cs
            if (c.Length > 68052) { r["roommatemeal_would"] = c[68050]; r["roommatemeal_fixed"] = c[68051]; r["roommatemeal_errors"] = c[68052]; } // GardenFixes.cs
            if (c.Length > 110002) { r["alarmsurvive_would"] = c[110000]; r["alarmsurvive_fixed"] = c[110001]; r["alarmsurvive_errors"] = c[110002]; } // AlarmSurvive.cs
            if (c.Length > 110005) { r["agingsteps_would"] = c[110003]; r["agingsteps_fixed"] = c[110004]; r["agingsteps_errors"] = c[110005]; } // AlarmSurvive.cs
            if (c.Length > 55062) { r["vampgoinside_would"] = c[55060]; r["vampgoinside_fixed"] = c[55061]; r["vampgoinside_errors"] = c[55062]; } // VampSun.cs
            if (c.Length > 55065) { r["vampumbrella_would"] = c[55063]; r["vampumbrella_fixed"] = c[55064]; r["vampumbrella_errors"] = c[55065]; } // VampSun.cs
            if (c.Length > 55068) { r["eclipsefog_would"] = c[55066]; r["eclipsefog_fixed"] = c[55067]; r["eclipsefog_errors"] = c[55068]; } // VampSun.cs
            if (c.Length > 55071) { r["altarexitwait_would"] = c[55069]; r["altarexitwait_fixed"] = c[55070]; r["altarexitwait_errors"] = c[55071]; } // VampSun.cs
            if (c.Length > 30252) { r["workleadclamp_would"] = c[30250]; r["workleadclamp_fixed"] = c[30251]; r["workleadclamp_errors"] = c[30252]; } // WorkLeadClamp.cs
            if (c.Length > 30269) { r["workpushretry_would"] = c[30260]; r["workpushretry_fixed"] = c[30261]; r["workpushretry_fixed_hh"] = c[30262]; r["workpushretry_errors"] = c[30263]; r["workpushretry_armed"] = c[30264]; r["workpushretry_asked"] = c[30265]; r["workpushretry_refused"] = c[30266]; } // WorkPushRetry.cs (docs/2816)
            if (c.Length > 30276) { r["worktripmeasure_would"] = c[30270]; r["worktripmeasure_fixed"] = c[30271]; r["worktripmeasure_capped"] = c[30272]; r["worktripmeasure_errors"] = c[30273]; r["worktripmeasure_measured"] = c[30274]; r["worktripmeasure_discarded"] = c[30275]; r["worktripmeasure_pruned"] = c[30276]; } // WorkTripMeasure.cs (docs/2817)
            if (c.Length > 84082) { r["errandtowork_would"] = c[84080]; r["errandtowork_fixed"] = c[84081]; r["errandtowork_errors"] = c[84082]; } // JobBits.cs
            if (c.Length > 84085) { r["meetingunlockall_would"] = c[84083]; r["meetingunlockall_fixed"] = c[84084]; r["meetingunlockall_errors"] = c[84085]; } // JobBits.cs
            if (c.Length > 84088) { r["fakesickfired_would"] = c[84086]; r["fakesickfired_fixed"] = c[84087]; r["fakesickfired_errors"] = c[84088]; } // JobBits.cs
            if (c.Length > 84091) { r["jobpayevent_would"] = c[84089]; r["jobpayevent_fixed"] = c[84090]; r["jobpayevent_errors"] = c[84091]; } // JobBits.cs
            if (c.Length > 84094) { r["casesolvedtext_would"] = c[84092]; r["casesolvedtext_fixed"] = c[84093]; r["casesolvedtext_errors"] = c[84094]; } // JobBits.cs
            if (c.Length > 84097) { r["investwhy_would"] = c[84095]; r["investwhy_fixed"] = c[84096]; r["investwhy_errors"] = c[84097]; } // JobBits.cs
            if (c.Length > 84100) { r["doorlinecancel_would"] = c[84098]; r["doorlinecancel_fixed"] = c[84099]; r["doorlinecancel_errors"] = c[84100]; } // JobBits.cs
            if (c.Length > 84103) { r["drugstextsim_would"] = c[84101]; r["drugstextsim_fixed"] = c[84102]; r["drugstextsim_errors"] = c[84103]; } // JobBits.cs
            if (c.Length > 84106) { r["donatetext_would"] = c[84104]; r["donatetext_fixed"] = c[84105]; r["donatetext_errors"] = c[84106]; } // JobBits.cs
            if (c.Length > 84109) { r["careeruiskip_would"] = c[84107]; r["careeruiskip_fixed"] = c[84108]; r["careeruiskip_errors"] = c[84109]; } // JobBits.cs
            if (c.Length > 16352) { r["firesvcnull_would"] = c[16351]; r["poolstraypet_would"] = c[16352]; r["reporeschedfire_would"] = c[12792]; } // FirePool.cs (repro-1221): would-fix with the switch off
            if (c.Length > 112002) { r["evictwait_would"] = c[112000]; r["evictwait_fixed"] = c[112001]; r["evictwait_errors"] = c[112002]; } // WaitTurn.cs
            if (c.Length > 112005) { r["cookwait_would"] = c[112003]; r["cookwait_fixed"] = c[112004]; r["cookwait_errors"] = c[112005]; } // WaitTurn.cs
            if (c.Length > 112008) { r["cookotherstove_would"] = c[112006]; r["cookotherstove_fixed"] = c[112007]; r["cookotherstove_errors"] = c[112008]; } // WaitTurn.cs
            if (c.Length > 110032) { r["gradstuckbatch_would"] = c[110030]; r["gradstuckbatch_fixed"] = c[110031]; r["gradstuckbatch_errors"] = c[110032]; } // GradStuck.cs
            if (c.Length > 112102) { r["futuretub_would"] = c[112100]; r["futuretub_fixed"] = c[112101]; r["futuretub_errors"] = c[112102]; } // EmptyRows.cs
            if (c.Length > 112105) { r["holoforum_would"] = c[112103]; r["holoforum_fixed"] = c[112104]; r["holoforum_errors"] = c[112105]; } // EmptyRows.cs
            if (c.Length > 112108) { r["teddyauto_would"] = c[112106]; r["teddyauto_fixed"] = c[112107]; r["teddyauto_errors"] = c[112108]; } // EmptyRows.cs
            if (c.Length > 112502) { r["skelkeycount_would"] = c[112500]; r["skelkeycount_fixed"] = c[112501]; r["skelkeycount_errors"] = c[112502]; } // SkillCounters.cs
            if (c.Length > 112505) { r["gigvenues_would"] = c[112503]; r["gigvenues_fixed"] = c[112504]; r["gigvenues_errors"] = c[112505]; } // SkillCounters.cs
            if (c.Length > 112508) { r["masterplanternotice_would"] = c[112506]; r["masterplanternotice_fixed"] = c[112507]; r["masterplanternotice_errors"] = c[112508]; } // SkillCounters.cs
            if (c.Length > 112511) { r["horsefriendcount_would"] = c[112509]; r["horsefriendcount_fixed"] = c[112510]; r["horsefriendcount_errors"] = c[112511]; } // SkillCounters.cs
            if (c.Length > 109202) { r["huntedsource_would"] = c[109200]; r["huntedsource_fixed"] = c[109201]; r["huntedsource_errors"] = c[109202]; } // Reported.cs
            if (c.Length > 109205) { r["gemcutempty_would"] = c[109203]; r["gemcutempty_fixed"] = c[109204]; r["gemcutempty_errors"] = c[109205]; } // Reported.cs
            if (c.Length > 109208) { r["consoleonline_would"] = c[109206]; r["consoleonline_fixed"] = c[109207]; r["consoleonline_errors"] = c[109208]; } // Reported.cs
            if (c.Length > 109802) { r["fireinsurecar_would"] = c[109800]; r["fireinsurecar_fixed"] = c[109801]; r["fireinsurecar_errors"] = c[109802]; } // FamilyFire.cs
            if (c.Length > 109805) { r["fireownedlot_would"] = c[109803]; r["fireownedlot_fixed"] = c[109804]; r["fireownedlot_errors"] = c[109805]; } // FamilyFire.cs
            if (c.Length > 109808) { r["firebravepanic_would"] = c[109806]; r["firebravepanic_fixed"] = c[109807]; r["firebravepanic_errors"] = c[109808]; } // FamilyFire.cs
            if (c.Length > 109811) { r["firesafe_would"] = c[109809]; r["firesafe_fixed"] = c[109810]; r["firesafe_errors"] = c[109811]; } // FamilyFire.cs
            if (c.Length > 109814) { r["orphanroommate_would"] = c[109812]; r["orphanroommate_fixed"] = c[109813]; r["orphanroommate_errors"] = c[109814]; } // FamilyFire.cs
            if (c.Length > 112402) { r["mournghosthome_would"] = c[112400]; r["mournghosthome_fixed"] = c[112401]; r["mournghosthome_errors"] = c[112402]; } // MournGhost.cs
            if (c.Length > 112405) { r["ghosthomeback_would"] = c[112403]; r["ghosthomeback_fixed"] = c[112404]; r["ghosthomeback_errors"] = c[112405]; } // MournGhost.cs
            if (c.Length > 112408) { r["petsaveorphan_would"] = c[112406]; r["petsaveorphan_fixed"] = c[112407]; r["petsaveorphan_errors"] = c[112408]; } // PetSaveOrphan.cs
            if (c.Length > 109612) { r["rolecut_asked"] = c[109600]; r["rolecut_none"] = c[109605]; r["rolecut_placed"] = c[109606]; r["rolecut_longer"] = c[109609]; r["rolecut_longer_ok"] = c[109610]; r["rolecut_errors"] = c[109612]; } // RoleCut.cs
            if (c.Length > 109232) { r["serenadenoise_would"] = c[109230]; r["serenadenoise_fixed"] = c[109231]; r["serenadenoise_errors"] = c[109232]; } // SerenadeBar.cs
            if (c.Length > 109235) { r["barcounters_would"] = c[109233]; r["barcounters_fixed"] = c[109234]; r["barcounters_errors"] = c[109235]; } // SerenadeBar.cs
            if (c.Length > 113002) { r["tripgravehome_would"] = c[113000]; r["tripgravehome_fixed"] = c[113001]; r["tripgravehome_errors"] = c[113002]; } // TripDeath.cs
            if (c.Length > 113005) { r["tripwidow_would"] = c[113003]; r["tripwidow_fixed"] = c[113004]; r["tripwidow_errors"] = c[113005]; } // TripDeath.cs
            if (c.Length > 113008) { r["tripdeadjob_would"] = c[113006]; r["tripdeadjob_fixed"] = c[113007]; r["tripdeadjob_errors"] = c[113008]; } // TripDeath.cs
            if (c.Length > 113011) { r["peturnplace_would"] = c[113009]; r["peturnplace_fixed"] = c[113010]; r["peturnplace_errors"] = c[113011]; } // TripDeath.cs
            if (c.Length > 113014) { r["peturnhome_would"] = c[113012]; r["peturnhome_fixed"] = c[113013]; r["peturnhome_errors"] = c[113014]; } // TripDeath.cs
            if (c.Length > 112052) { r["curfewwarnall_would"] = c[112050]; r["curfewwarnall_fixed"] = c[112051]; r["curfewwarnall_errors"] = c[112052]; } // FullHouse.cs
            if (c.Length > 112055) { r["dogpaperreader_would"] = c[112053]; r["dogpaperreader_fixed"] = c[112054]; r["dogpaperreader_errors"] = c[112055]; } // FullHouse.cs
            if (c.Length > 112058) { r["curfewmovebreak_would"] = c[112056]; r["curfewmovebreak_fixed"] = c[112057]; r["curfewmovebreak_errors"] = c[112058]; } // FullHouse.cs
            if (c.Length > 112061) { r["petpotionowner_would"] = c[112059]; r["petpotionowner_fixed"] = c[112060]; r["petpotionowner_errors"] = c[112061]; } // FullHouse.cs
            if (c.Length > 112064) { r["gardencredit_would"] = c[112062]; r["gardencredit_fixed"] = c[112063]; r["gardencredit_errors"] = c[112064]; } // FullHouse.cs
            if (c.Length > 112067) { r["callpetshome_would"] = c[112065]; r["callpetshome_fixed"] = c[112066]; r["callpetshome_errors"] = c[112067]; } // FullHouse.cs
            if (c.Length > 109702) { r["nocityhallreward_would"] = c[109700]; r["nocityhallreward_fixed"] = c[109701]; r["nocityhallreward_errors"] = c[109702]; } // SmallTowns.cs
            if (c.Length > 109705) { r["noschoolgraduate_would"] = c[109703]; r["noschoolgraduate_fixed"] = c[109704]; r["noschoolgraduate_errors"] = c[109705]; } // SmallTowns.cs
            if (c.Length > 111012) { r["telescopequeued_would"] = c[111010]; r["telescopequeued_fixed"] = c[111011]; r["telescopequeued_errors"] = c[111012]; } // OthersOrder.cs
            if (c.Length > 111015) { r["photoboothstay_would"] = c[111013]; r["photoboothstay_fixed"] = c[111014]; r["photoboothstay_errors"] = c[111015]; } // OthersOrder.cs
            if (c.Length > 111018) { r["dominoqueued_would"] = c[111016]; r["dominoqueued_fixed"] = c[111017]; r["dominoqueued_errors"] = c[111018]; } // OthersOrder.cs
            if (c.Length > 111021) { r["portaluselist_would"] = c[111019]; r["portaluselist_fixed"] = c[111020]; r["portaluselist_errors"] = c[111021]; } // OthersOrder.cs
            if (c.Length > 111024) { r["pethouseline_would"] = c[111022]; r["pethouseline_fixed"] = c[111023]; r["pethouseline_errors"] = c[111024]; } // OthersOrder.cs
            if (c.Length > 111027) { r["queuedwork_would"] = c[111025]; r["queuedwork_fixed"] = c[111026]; r["queuedwork_errors"] = c[111027]; } // OthersOrder.cs
            if (c.Length > 113102) { r["groupkidsalong_would"] = c[113100]; r["groupkidsalong_fixed"] = c[113101]; r["groupkidsalong_errors"] = c[113102]; } // FamilyGroup.cs
            if (c.Length > 113105) { r["lonerfamily_would"] = c[113103]; r["lonerfamily_fixed"] = c[113104]; r["lonerfamily_errors"] = c[113105]; } // FamilyGroup.cs
            if (c.Length > 113108) { r["rockwithone_would"] = c[113106]; r["rockwithone_fixed"] = c[113107]; r["rockwithone_errors"] = c[113108]; } // FamilyGroup.cs
            if (c.Length > 113111) { r["homeworkall_would"] = c[113109]; r["homeworkall_fixed"] = c[113110]; r["homeworkall_errors"] = c[113111]; } // FamilyGroup.cs
            if (c.Length > 113502) { r["ghosthomeagain_would"] = c[113500]; r["ghosthomeagain_fixed"] = c[113501]; r["ghosthomeagain_errors"] = c[113502]; } // GhostNights.cs
            if (c.Length > 113505) { r["protectedcoward_would"] = c[113503]; r["protectedcoward_fixed"] = c[113504]; r["protectedcoward_errors"] = c[113505]; } // GhostNights.cs
            if (c.Length > 113508) { r["gnomehauntload_would"] = c[113506]; r["gnomehauntload_fixed"] = c[113507]; r["gnomehauntload_errors"] = c[113508]; } // GhostNights.cs
            if (c.Length > 113302) { r["wishswitchkeep_would"] = c[113300]; r["wishswitchkeep_fixed"] = c[113301]; r["wishswitchkeep_errors"] = c[113302]; } // WishSwitchKeep.cs
            if (c.Length > 113305) { r["wishswitchpromises_would"] = c[113303]; r["wishswitchpromises_fixed"] = c[113304]; r["wishswitchpromises_errors"] = c[113305]; } // WishSwitchKeep.cs
            if (c.Length > 112802) { r["simfestwishtown_would"] = c[112800]; r["simfestwishtown_fixed"] = c[112801]; r["simfestwishtown_errors"] = c[112802]; } // AnyTown.cs
            if (c.Length > 112805) { r["wishplaceexists_would"] = c[112803]; r["wishplaceexists_fixed"] = c[112804]; r["wishplaceexists_errors"] = c[112805]; } // AnyTown.cs
            if (c.Length > 112808) { r["petgnomedowntown_would"] = c[112806]; r["petgnomedowntown_fixed"] = c[112807]; r["petgnomedowntown_errors"] = c[112808]; } // AnyTown.cs
            if (c.Length > 112602) { r["digslope_would"] = c[112600]; r["digslope_fixed"] = c[112601]; r["digslope_errors"] = c[112602]; } // Reported3.cs
            if (c.Length > 112605) { r["tubbrokenfx_would"] = c[112603]; r["tubbrokenfx_fixed"] = c[112604]; r["tubbrokenfx_errors"] = c[112605]; } // Reported3.cs
            if (c.Length > 112608) { r["consignlistnull_would"] = c[112606]; r["consignlistnull_fixed"] = c[112607]; r["consignlistnull_errors"] = c[112608]; } // Reported3.cs
            if (c.Length > 112611) { r["treeorphan_would"] = c[112609]; r["treeorphan_fixed"] = c[112610]; r["treeorphan_errors"] = c[112611]; } // Reported3.cs
            if (c.Length > 112614) { r["oppskillmax_would"] = c[112612]; r["oppskillmax_fixed"] = c[112613]; r["oppskillmax_errors"] = c[112614]; } // Reported3.cs
            if (c.Length > 112302) { r["towniepoolid_would"] = c[112300]; r["towniepoolid_fixed"] = c[112301]; r["towniepoolid_errors"] = c[112302]; } // Reported2.cs
            if (c.Length > 112305) { r["ambrosiabowl_would"] = c[112303]; r["ambrosiabowl_fixed"] = c[112304]; r["ambrosiabowl_errors"] = c[112305]; } // Reported2.cs
            if (c.Length > 113702) { r["broadcastcatchup_would"] = c[113700]; r["broadcastcatchup_fixed"] = c[113701]; r["broadcastcatchup_errors"] = c[113702]; } // ComingHome.cs
            if (c.Length > 113705) { r["sitterhalfhour_would"] = c[113703]; r["sitterhalfhour_fixed"] = c[113704]; r["sitterhalfhour_errors"] = c[113705]; } // ComingHome.cs
            if (c.Length > 113708) { r["sitternochild_would"] = c[113706]; r["sitternochild_fixed"] = c[113707]; r["sitternochild_errors"] = c[113708]; } // ComingHome.cs
            if (c.Length > 113711) { r["fridgekeepplayed_would"] = c[113709]; r["fridgekeepplayed_fixed"] = c[113710]; r["fridgekeepplayed_errors"] = c[113711]; } // ComingHome.cs
            if (c.Length > 112902) { r["electricianshock_would"] = c[112900]; r["electricianshock_fixed"] = c[112901]; r["electricianshock_errors"] = c[112902]; } // HomeRepairs.cs
            if (c.Length > 112905) { r["bonerepair_would"] = c[112903]; r["bonerepair_fixed"] = c[112904]; r["bonerepair_errors"] = c[112905]; } // HomeRepairs.cs
            if (c.Length > 112908) { r["troughleak_would"] = c[112906]; r["troughleak_fixed"] = c[112907]; r["troughleak_errors"] = c[112908]; } // HomeRepairs.cs
            if (c.Length > 112911) { r["botrepaironce_would"] = c[112909]; r["botrepaironce_fixed"] = c[112910]; r["botrepaironce_errors"] = c[112911]; } // HomeRepairs.cs
            if (c.Length > 112914) { r["handyself_would"] = c[112912]; r["handyself_fixed"] = c[112913]; r["handyself_errors"] = c[112914]; } // HomeRepairs.cs
            if (c.Length > 112702) { r["lasturnkeep_would"] = c[112700]; r["lasturnkeep_fixed"] = c[112701]; r["lasturnkeep_errors"] = c[112702]; } // LastSimUrns.cs
            if (c.Length > 112705) { r["swurnkeep_would"] = c[112703]; r["swurnkeep_fixed"] = c[112704]; r["swurnkeep_errors"] = c[112705]; } // LastSimUrns.cs
            if (c.Length > 112708) { r["lastsimhomelot_would"] = c[112706]; r["lastsimhomelot_fixed"] = c[112707]; r["lastsimhomelot_errors"] = c[112708]; } // LastSimUrns.cs
            if (c.Length > 112711) { r["swabsentkids_would"] = c[112709]; r["swabsentkids_fixed"] = c[112710]; r["swabsentkids_errors"] = c[112711]; } // LastSimUrns.cs
            if (c.Length > 112714) { r["swkin_would"] = c[112712]; r["swkin_fixed"] = c[112713]; r["swkin_errors"] = c[112714]; } // LastSimUrns.cs
            if (c.Length > 112202) { r["partybreak_would"] = c[112200]; r["partybreak_fixed"] = c[112201]; r["partybreak_errors"] = c[112202]; } // HomeEmergency.cs
            if (c.Length > 112205) { r["malepregsafe_would"] = c[112203]; r["malepregsafe_fixed"] = c[112204]; r["malepregsafe_errors"] = c[112205]; } // HomeEmergency.cs
            if (c.Length > 112208) { r["stuffback_would"] = c[112206]; r["stuffback_fixed"] = c[112207]; r["stuffback_errors"] = c[112208]; } // HomeEmergency.cs
            if (c.Length > 112211) { r["stolenputback_would"] = c[112209]; r["stolenputback_fixed"] = c[112210]; r["stolenputback_errors"] = c[112211]; } // HomeEmergency.cs
            if (c.Length > 112214) { r["puddlestep_would"] = c[112212]; r["puddlestep_fixed"] = c[112213]; r["puddlestep_errors"] = c[112214]; } // HomeEmergency.cs
            if (c.Length > 112952) { r["finalsdaysunday_would"] = c[112950]; r["finalsdaysunday_fixed"] = c[112951]; r["finalsdaysunday_errors"] = c[112952]; } // SmallSchool.cs
            if (c.Length > 112955) { r["fieldtripempty_would"] = c[112953]; r["fieldtripempty_fixed"] = c[112954]; r["fieldtripempty_errors"] = c[112955]; } // SmallSchool.cs
            if (c.Length > 112958) { r["phonewitness_would"] = c[112956]; r["phonewitness_fixed"] = c[112957]; r["phonewitness_errors"] = c[112958]; } // SmallSchool.cs
            if (c.Length > 109902) { r["sprayerfast_would"] = c[109900]; r["sprayerfast_fixed"] = c[109901]; r["sprayerfast_errors"] = c[109902]; } // ChallengeRewards.cs
            if (c.Length > 109905) { r["muralmaster_would"] = c[109903]; r["muralmaster_fixed"] = c[109904]; r["muralmaster_errors"] = c[109905]; } // ChallengeRewards.cs
            if (c.Length > 109908) { r["freerangewait_would"] = c[109906]; r["freerangewait_fixed"] = c[109907]; r["freerangewait_errors"] = c[109908]; } // ChallengeRewards.cs
            if (c.Length > 109911) { r["homingrarest_would"] = c[109909]; r["homingrarest_fixed"] = c[109910]; r["homingrarest_errors"] = c[109911]; } // ChallengeRewards.cs
            if (c.Length > 113902) { r["genderprefkeep_would"] = c[113900]; r["genderprefkeep_fixed"] = c[113901]; r["genderprefkeep_errors"] = c[113902]; } // TripLoss.cs
            if (c.Length > 113905) { r["selfregnohall_would"] = c[113903]; r["selfregnohall_fixed"] = c[113904]; r["selfregnohall_errors"] = c[113905]; } // TripLoss.cs
            if (c.Length > 113908) { r["dischold_would"] = c[113906]; r["dischold_fixed"] = c[113907]; r["dischold_errors"] = c[113908]; } // TripLoss.cs
            if (c.Length > 114102) { r["avantgardevalue_would"] = c[114100]; r["avantgardevalue_fixed"] = c[114101]; r["avantgardevalue_errors"] = c[114102]; } // TraitPromises.cs
            if (c.Length > 114105) { r["sailorboatfish_would"] = c[114103]; r["sailorboatfish_fixed"] = c[114104]; r["sailorboatfish_errors"] = c[114105]; } // TraitPromises.cs
            if (c.Length > 114108) { r["equestriantrain_would"] = c[114106]; r["equestriantrain_fixed"] = c[114107]; r["equestriantrain_errors"] = c[114108]; } // TraitPromises.cs
            if (c.Length > 114111) { r["supernaturalfanalchemy_would"] = c[114109]; r["supernaturalfanalchemy_fixed"] = c[114110]; r["supernaturalfanalchemy_errors"] = c[114111]; } // TraitPromises.cs
            if (c.Length > 113308) { r["careeroutfitindex_would"] = c[113306]; r["careeroutfitindex_fixed"] = c[113307]; r["careeroutfitindex_errors"] = c[113308]; } // CareerOutfitIndex.cs
            if (c.Length > 113311) { r["chipsbodygone_would"] = c[113309]; r["chipsbodygone_fixed"] = c[113310]; r["chipsbodygone_errors"] = c[113311]; } // CareerOutfitIndex.cs
            if (c.Length > 113314) { r["auditioncrowd_would"] = c[113312]; r["auditioncrowd_fixed"] = c[113313]; r["auditioncrowd_errors"] = c[113314]; } // CareerOutfitIndex.cs
            if (c.Length > 114002) { r["treeabroad_would"] = c[114000]; r["treeabroad_fixed"] = c[114001]; r["treeabroad_errors"] = c[114002]; } // TreeAbroad.cs
            if (c.Length > 113132) { r["stayoveralone_would"] = c[113130]; r["stayoveralone_fixed"] = c[113131]; r["stayoveralone_errors"] = c[113132]; } // EmptyHouse.cs
            if (c.Length > 113135) { r["mailwaitletter_would"] = c[113133]; r["mailwaitletter_fixed"] = c[113134]; r["mailwaitletter_errors"] = c[113135]; } // EmptyHouse.cs
            if (c.Length > 114552) { r["partybuffstay_would"] = c[114550]; r["partybuffstay_fixed"] = c[114551]; r["partybuffstay_errors"] = c[114552]; } // DateParty.cs
            if (c.Length > 114555) { r["dateownleave_would"] = c[114553]; r["dateownleave_fixed"] = c[114554]; r["dateownleave_errors"] = c[114555]; } // DateParty.cs
            if (c.Length > 114558) { r["datehalfresult_would"] = c[114556]; r["datehalfresult_fixed"] = c[114557]; r["datehalfresult_errors"] = c[114558]; } // DateParty.cs
            if (c.Length > 114561) { r["dateageup_would"] = c[114559]; r["dateageup_fixed"] = c[114560]; r["dateageup_errors"] = c[114561]; } // DateParty.cs
            if (c.Length > 114564) { r["partyswitchlot_would"] = c[114562]; r["partyswitchlot_fixed"] = c[114563]; r["partyswitchlot_errors"] = c[114564]; } // DateParty.cs
            if (c.Length > 114252) { r["menutestends_would"] = c[114250]; r["menutestends_fixed"] = c[114251]; r["menutestends_errors"] = c[114252]; } // MenuTest.cs
            if (c.Length > 114255) { r["holodiscuser_would"] = c[114253]; r["holodiscuser_fixed"] = c[114254]; r["holodiscuser_errors"] = c[114255]; } // MenuTest.cs
            if (c.Length > 114402) { r["nearstation_would"] = c[114400]; r["nearstation_fixed"] = c[114401]; r["nearstation_errors"] = c[114402]; } // ClickCosts.cs
            if (c.Length > 114405) { r["phonerefusenote_would"] = c[114403]; r["phonerefusenote_fixed"] = c[114404]; r["phonerefusenote_errors"] = c[114405]; } // ClickCosts.cs
            if (c.Length > 114408) { r["freegamenote_would"] = c[114406]; r["freegamenote_fixed"] = c[114407]; r["freegamenote_errors"] = c[114408]; } // ClickCosts.cs
            if (c.Length > 114411) { r["swipetell_would"] = c[114409]; r["swipetell_fixed"] = c[114410]; r["swipetell_errors"] = c[114411]; } // ClickCosts.cs
            if (c.Length > 103002) { r["binsplitpockets_would"] = c[103000]; r["binsplitpockets_fixed"] = c[103001]; r["binsplitpockets_errors"] = c[103002]; } // EditTownMoves.cs
            if (c.Length > 103005) { r["mergeproperties_would"] = c[103003]; r["mergeproperties_fixed"] = c[103004]; r["mergeproperties_errors"] = c[103005]; } // EditTownMoves.cs
            if (c.Length > 103008) { r["mergeguard_would"] = c[103006]; r["mergeguard_fixed"] = c[103007]; r["mergeguard_errors"] = c[103008]; } // EditTownMoves.cs
            if (c.Length > 114302) { r["progreeter_would"] = c[114300]; r["progreeter_fixed"] = c[114301]; r["progreeter_errors"] = c[114302]; } // ChallengeRewards2.cs
            if (c.Length > 114305) { r["fireflyall_would"] = c[114303]; r["fireflyall_fixed"] = c[114304]; r["fireflyall_errors"] = c[114305]; } // ChallengeRewards2.cs
            if (c.Length > 114308) { r["felinefisher_would"] = c[114306]; r["felinefisher_fixed"] = c[114307]; r["felinefisher_errors"] = c[114308]; } // ChallengeRewards2.cs
            if (c.Length > 114311) { r["fireflycatch_would"] = c[114309]; r["fireflycatch_fixed"] = c[114310]; r["fireflycatch_errors"] = c[114311]; } // ChallengeRewards2.cs
            if (c.Length > 114314) { r["neverrefuse_would"] = c[114312]; r["neverrefuse_fixed"] = c[114313]; r["neverrefuse_errors"] = c[114314]; } // ChallengeRewards2.cs
            if (c.Length > 114502) { r["storebuffload_would"] = c[114500]; r["storebuffload_fixed"] = c[114501]; r["storebuffload_errors"] = c[114502]; } // LostOnLoad.cs
            if (c.Length > 114505) { r["resortweddingload_would"] = c[114503]; r["resortweddingload_fixed"] = c[114504]; r["resortweddingload_errors"] = c[114505]; } // LostOnLoad.cs
            if (c.Length > 114508) { r["spawnerwaitload_would"] = c[114506]; r["spawnerwaitload_fixed"] = c[114507]; r["spawnerwaitload_errors"] = c[114508]; } // LostOnLoad.cs
            if (c.Length > 114652) { r["promdateage_would"] = c[114650]; r["promdateage_fixed"] = c[114651]; r["promdateage_errors"] = c[114652]; } // EventRest.cs
            if (c.Length > 114655) { r["boothflirty_would"] = c[114653]; r["boothflirty_fixed"] = c[114654]; r["boothflirty_errors"] = c[114655]; } // EventRest.cs
            if (c.Length > 114658) { r["bachelorleft_would"] = c[114656]; r["bachelorleft_fixed"] = c[114657]; r["bachelorleft_errors"] = c[114658]; } // EventRest.cs
            if (c.Length > 114661) { r["bachelorretry_would"] = c[114659]; r["bachelorretry_fixed"] = c[114660]; r["bachelorretry_errors"] = c[114661]; } // EventRest.cs
            if (c.Length > 114664) { r["celebinvitelost_would"] = c[114662]; r["celebinvitelost_fixed"] = c[114663]; r["celebinvitelost_errors"] = c[114664]; } // EventRest.cs
            if (c.Length > 114032) { r["costumeguest_would"] = c[114030]; r["costumeguest_fixed"] = c[114031]; r["costumeguest_errors"] = c[114032]; } // PartyStage.cs
            if (c.Length > 114035) { r["simfestnostars_would"] = c[114033]; r["simfestnostars_fixed"] = c[114034]; r["simfestnostars_errors"] = c[114035]; } // PartyStage.cs
            if (c.Length > 114202) { r["savedsimkeep_would"] = c[114200]; r["savedsimkeep_fixed"] = c[114201]; r["savedsimkeep_errors"] = c[114202]; } // SavedSimKeep.cs
            if (c.Length > 114205) { r["secondgrief_would"] = c[114203]; r["secondgrief_fixed"] = c[114204]; r["secondgrief_errors"] = c[114205]; } // SecondGrief.cs
            if (c.Length > 114208) { r["kinmourn_would"] = c[114206]; r["kinmourn_fixed"] = c[114207]; r["kinmourn_errors"] = c[114208]; } // KinMourn.cs
            if (c.Length > 114211) { r["heirroyalties_would"] = c[114209]; r["heirroyalties_fixed"] = c[114210]; r["heirroyalties_errors"] = c[114211]; } // HeirRoyalties.cs
            if (c.Length > 114352) { r["occultbabypool_would"] = c[114350]; r["occultbabypool_fixed"] = c[114351]; r["occultbabypool_errors"] = c[114352]; } // CrossPack.cs
            if (c.Length > 114358) { r["prefbikegroup_would"] = c[114356]; r["prefbikegroup_fixed"] = c[114357]; r["prefbikegroup_errors"] = c[114358]; } // CrossPack.cs
            if (c.Length > 114361) { r["swimwearplaces_would"] = c[114359]; r["swimwearplaces_fixed"] = c[114360]; r["swimwearplaces_errors"] = c[114361]; } // CrossPack.cs
            if (c.Length > 114602) { r["plantbareripe_would"] = c[114600]; r["plantbareripe_fixed"] = c[114601]; r["plantbareripe_errors"] = c[114602]; } // PlantBirth.cs
            if (c.Length > 114605) { r["birthbabyshow_would"] = c[114603]; r["birthbabyshow_fixed"] = c[114604]; r["birthbabyshow_errors"] = c[114605]; } // PlantBirth.cs
            if (c.Length > 114608) { r["piefacefresh_would"] = c[114606]; r["piefacefresh_fixed"] = c[114607]; r["piefacefresh_errors"] = c[114608]; } // PlantBirth.cs
            if (c.Length > 114611) { r["mushroomrevive_would"] = c[114609]; r["mushroomrevive_fixed"] = c[114610]; r["mushroomrevive_errors"] = c[114611]; } // PlantBirth.cs
            if (c.Length > 114762) { r["adoptpetarrive_would"] = c[114760]; r["adoptpetarrive_fixed"] = c[114761]; r["adoptpetarrive_errors"] = c[114762]; } // Complaints3.cs
            if (c.Length > 114765) { r["newsimvoice_would"] = c[114763]; r["newsimvoice_fixed"] = c[114764]; r["newsimvoice_errors"] = c[114765]; } // Complaints3.cs
            if (c.Length > 114732) { r["upgradewait_would"] = c[114730]; r["upgradewait_fixed"] = c[114731]; r["upgradewait_errors"] = c[114732]; } // UpgradeWait.cs
            if (c.Length > 110062) { r["teddylimit_would"] = c[110060]; r["teddylimit_fixed"] = c[110061]; r["teddylimit_errors"] = c[110062]; } // LongSaves.cs
            if (c.Length > 110065) { r["unicornfoalkeep_would"] = c[110063]; r["unicornfoalkeep_fixed"] = c[110064]; r["unicornfoalkeep_errors"] = c[110065]; } // LongSaves.cs
            if (c.Length > 110068) { r["elderoffworld_would"] = c[110066]; r["elderoffworld_fixed"] = c[110067]; r["elderoffworld_errors"] = c[110068]; } // LongSaves.cs
            if (c.Length > 110071) { r["elderservice_would"] = c[110069]; r["elderservice_fixed"] = c[110070]; r["elderservice_errors"] = c[110071]; } // LongSaves.cs
            if (c.Length > 110074) { r["nomausoleumdead_would"] = c[110072]; r["nomausoleumdead_fixed"] = c[110073]; r["nomausoleumdead_errors"] = c[110074]; } // LongSaves.cs
            if (c.Length > 110077) { r["minisimhome_would"] = c[110075]; r["minisimhome_fixed"] = c[110076]; r["minisimhome_errors"] = c[110077]; } // LongSaves.cs
            if (c.Length > 114832) { r["snowtogether_would"] = c[114830]; r["snowtogether_fixed"] = c[114831]; r["snowtogether_errors"] = c[114832]; } // Snowman2.cs
            if (c.Length > 114835) { r["snowhelper_would"] = c[114833]; r["snowhelper_fixed"] = c[114834]; r["snowhelper_errors"] = c[114835]; } // Snowman2.cs
            if (c.Length > 114838) { r["partychairs_would"] = c[114836]; r["partychairs_fixed"] = c[114837]; r["partychairs_errors"] = c[114838]; } // Snowman2.cs
            if (c.Length > 115112) { r["mosquitocount_would"] = c[115110]; r["mosquitocount_fixed"] = c[115111]; r["mosquitocount_errors"] = c[115112]; } // Moodlets3.cs
            if (c.Length > 115115) { r["kelpplague_would"] = c[115113]; r["kelpplague_fixed"] = c[115114]; r["kelpplague_errors"] = c[115115]; } // Moodlets3.cs
            if (c.Length > 115118) { r["plaguehoneychili_would"] = c[115116]; r["plaguehoneychili_fixed"] = c[115117]; r["plaguehoneychili_errors"] = c[115118]; } // Moodlets3.cs
            if (c.Length > 115121) { r["plagueonecure_would"] = c[115119]; r["plagueonecure_fixed"] = c[115120]; r["plagueonecure_errors"] = c[115121]; } // Moodlets3.cs
            if (c.Length > 115052) { r["massagebackache_would"] = c[115050]; r["massagebackache_fixed"] = c[115051]; r["massagebackache_errors"] = c[115052]; } // Moodlets2.cs
            if (c.Length > 115055) { r["vibrateamused_would"] = c[115053]; r["vibrateamused_fixed"] = c[115054]; r["vibrateamused_errors"] = c[115055]; } // Moodlets2.cs
            if (c.Length > 114922) { r["stayfamily_would"] = c[114920]; r["stayfamily_fixed"] = c[114921]; r["stayfamily_errors"] = c[114922]; } // StayFamily.cs
            if (c.Length > 114925) { r["rudeasleep_would"] = c[114923]; r["rudeasleep_fixed"] = c[114924]; r["rudeasleep_errors"] = c[114925]; } // StayFamily.cs
            if (c.Length > 115058) { r["prankamused_would"] = c[115056]; r["prankamused_fixed"] = c[115057]; r["prankamused_errors"] = c[115058]; } // Moodlets2.cs
            if (c.Length > 114982) { r["igloohelper_would"] = c[114980]; r["igloohelper_fixed"] = c[114981]; r["igloohelper_errors"] = c[114982]; } // SmallParty.cs
            if (c.Length > 114985) { r["partyfriendodds_would"] = c[114983]; r["partyfriendodds_fixed"] = c[114984]; r["partyfriendodds_errors"] = c[114985]; } // SmallParty.cs
            if (c.Length > 114988) { r["giftturnkeep_would"] = c[114986]; r["giftturnkeep_fixed"] = c[114987]; r["giftturnkeep_errors"] = c[114988]; } // SmallParty.cs
            if (c.Length > 115022) { r["roachunreachable_would"] = c[115020]; r["roachunreachable_fixed"] = c[115021]; r["roachunreachable_errors"] = c[115022]; } // Complaints4.cs
            if (c.Length > 115025) { r["snackpaid_would"] = c[115023]; r["snackpaid_fixed"] = c[115024]; r["snackpaid_errors"] = c[115025]; } // Complaints4.cs
            if (c.Length > 115028) { r["famekeep_would"] = c[115026]; r["famekeep_fixed"] = c[115027]; r["famekeep_errors"] = c[115028]; } // Complaints4.cs
            if (c.Length > 115082) { r["traitcancel_would"] = c[115080]; r["traitcancel_fixed"] = c[115081]; r["traitcancel_errors"] = c[115082]; } // TraitCancel.cs
            if (c.Length > 115085) { r["fundraiserhost_would"] = c[115083]; r["fundraiserhost_fixed"] = c[115084]; r["fundraiserhost_errors"] = c[115085]; } // TraitCancel.cs
            if (c.Length > 115142) { r["tripgrowwish_would"] = c[115140]; r["tripgrowwish_fixed"] = c[115141]; r["tripgrowwish_errors"] = c[115142]; } // TripGrow.cs
            if (c.Length > 115145) { r["tripgrowpreg_would"] = c[115143]; r["tripgrowpreg_fixed"] = c[115144]; r["tripgrowpreg_errors"] = c[115145]; } // TripGrow.cs
            if (c.Length > 115148) { r["tripgrowbed_would"] = c[115146]; r["tripgrowbed_fixed"] = c[115147]; r["tripgrowbed_errors"] = c[115148]; } // TripGrow.cs
            if (c.Length > 115192) { r["woohoobathboth_would"] = c[115190]; r["woohoobathboth_fixed"] = c[115191]; r["woohoobathboth_errors"] = c[115192]; } // SharedCredit.cs
            if (c.Length > 115195) { r["photoboothboth_would"] = c[115193]; r["photoboothboth_fixed"] = c[115194]; r["photoboothboth_errors"] = c[115195]; } // SharedCredit.cs
            if (c.Length > 115198) { r["fireworkcancel_would"] = c[115196]; r["fireworkcancel_fixed"] = c[115197]; r["fireworkcancel_errors"] = c[115198]; } // SharedCredit.cs
            if (c.Length > 115201) { r["routinegnome_would"] = c[115199]; r["routinegnome_fixed"] = c[115200]; r["routinegnome_errors"] = c[115201]; } // SharedCredit.cs
            if (c.Length > 115204) { r["boothrefund_would"] = c[115202]; r["boothrefund_fixed"] = c[115203]; r["boothrefund_errors"] = c[115204]; } // SharedCredit.cs
            if (c.Length > 115222) { r["fleawash_would"] = c[115220]; r["fleawash_fixed"] = c[115221]; r["fleawash_errors"] = c[115222]; } // Moodlets4.cs
            if (c.Length > 115225) { r["singedtwin_would"] = c[115223]; r["singedtwin_fixed"] = c[115224]; r["singedtwin_errors"] = c[115225]; } // Moodlets4.cs
            if (c.Length > 115228) { r["magnetroof_would"] = c[115226]; r["magnetroof_fixed"] = c[115227]; r["magnetroof_errors"] = c[115228]; } // Moodlets4.cs
            if (c.Length > 115282) { r["spacesimpay_would"] = c[115280]; r["spacesimpay_fixed"] = c[115281]; r["spacesimpay_errors"] = c[115282]; } // SpaceRidePay.cs
            if (c.Length > 115312) { r["tutorwait_would"] = c[115310]; r["tutorwait_fixed"] = c[115311]; r["tutorwait_errors"] = c[115312]; } // TutorBroom.cs
            if (c.Length > 115315) { r["broomtipgone_would"] = c[115313]; r["broomtipgone_fixed"] = c[115314]; r["broomtipgone_errors"] = c[115315]; } // TutorBroom.cs
            if (c.Length > 115252) { r["partytripend_would"] = c[115250]; r["partytripend_fixed"] = c[115251]; r["partytripend_errors"] = c[115252]; } // TripEdges.cs
            if (c.Length > 115255) { r["foreignvisittrip_would"] = c[115253]; r["foreignvisittrip_fixed"] = c[115254]; r["foreignvisittrip_errors"] = c[115255]; } // TripEdges.cs
            if (c.Length > 115258) { r["svctravelreorder_would"] = c[115256]; r["svctravelreorder_fixed"] = c[115257]; r["svctravelreorder_errors"] = c[115258]; } // TripEdges.cs
            if (c.Length > 115372) { r["socialwarnwho_would"] = c[115370]; r["socialwarnwho_fixed"] = c[115371]; r["socialwarnwho_errors"] = c[115372]; } // FeedingCare.cs
            if (c.Length > 115375) { r["teenschoolstarve_would"] = c[115373]; r["teenschoolstarve_fixed"] = c[115374]; r["teenschoolstarve_errors"] = c[115375]; } // FeedingCare.cs
            if (c.Length > 115378) { r["socialsecondlook_would"] = c[115376]; r["socialsecondlook_fixed"] = c[115377]; r["socialsecondlook_errors"] = c[115378]; } // FeedingCare.cs
            if (c.Length > 115342) { r["betrayaltrip_would"] = c[115340]; r["betrayaltrip_fixed"] = c[115341]; r["betrayaltrip_errors"] = c[115342]; } // Moodlets6.cs
            if (c.Length > 115345) { r["heartbrokentrip_would"] = c[115343]; r["heartbrokentrip_fixed"] = c[115344]; r["heartbrokentrip_errors"] = c[115345]; } // Moodlets6.cs
            if (c.Length > 115348) { r["royalthumb_would"] = c[115346]; r["royalthumb_fixed"] = c[115347]; r["royalthumb_errors"] = c[115348]; } // Moodlets6.cs
            if (c.Length > 115351) { r["caravanpartner_would"] = c[115349]; r["caravanpartner_fixed"] = c[115350]; r["caravanpartner_errors"] = c[115351]; } // Moodlets6.cs
            if (c.Length > 115402) { r["catstealshare_would"] = c[115400]; r["catstealshare_fixed"] = c[115401]; r["catstealshare_errors"] = c[115402]; } // PetFoodBowls.cs
            if (c.Length > 115405) { r["gourmetused_would"] = c[115403]; r["gourmetused_fixed"] = c[115404]; r["gourmetused_errors"] = c[115405]; } // PetFoodBowls.cs
            if (c.Length > 115408) { r["babybowlagain_would"] = c[115406]; r["babybowlagain_fixed"] = c[115407]; r["babybowlagain_errors"] = c[115408]; } // PetFoodBowls.cs
            if (c.Length > 115411) { r["tipgone_would"] = c[115409]; r["tipgone_fixed"] = c[115410]; r["tipgone_errors"] = c[115411]; } // PetFoodBowls.cs
            if (c.Length > 115432) { r["platecancelspoil_would"] = c[115430]; r["platecancelspoil_fixed"] = c[115431]; r["platecancelspoil_errors"] = c[115432]; } // MealsLeft.cs
            if (c.Length > 115435) { r["putawaynohome_would"] = c[115433]; r["putawaynohome_fixed"] = c[115434]; r["putawaynohome_errors"] = c[115435]; } // MealsLeft.cs
            if (c.Length > 115438) { r["stovepotclear_would"] = c[115436]; r["stovepotclear_fixed"] = c[115437]; r["stovepotclear_errors"] = c[115438]; } // MealsLeft.cs
            if (c.Length > 115462) { r["bistrochefloop_would"] = c[115460]; r["bistrochefloop_fixed"] = c[115461]; r["bistrochefloop_errors"] = c[115462]; } // EatoutMeals.cs
            if (c.Length > 115465) { r["eatoutsidenotable_would"] = c[115463]; r["eatoutsidenotable_fixed"] = c[115464]; r["eatoutsidenotable_errors"] = c[115465]; } // EatoutMeals.cs
            if (c.Length > 115468) { r["reviewgroupmeal_would"] = c[115466]; r["reviewgroupmeal_fixed"] = c[115467]; r["reviewgroupmeal_errors"] = c[115468]; } // EatoutMeals.cs
            if (c.Length > 115471) { r["dinerfreefunds_would"] = c[115469]; r["dinerfreefunds_fixed"] = c[115470]; r["dinerfreefunds_errors"] = c[115471]; } // EatoutMeals.cs
            if (c.Length > 115474) { r["bistrolastorder_would"] = c[115472]; r["bistrolastorder_fixed"] = c[115473]; r["bistrolastorder_errors"] = c[115474]; } // EatoutMeals.cs
            if (c.Length > 84042) { r["schoolmovekeep_would"] = c[84040]; r["schoolmovekeep_fixed"] = c[84041]; r["schoolmovekeep_errors"] = c[84042]; } // SchoolDays.cs
            if (c.Length > 84045) { r["homeworkbed_would"] = c[84043]; r["homeworkbed_fixed"] = c[84044]; r["homeworkbed_errors"] = c[84045]; } // SchoolDays.cs
            if (c.Length > 84048) { r["homeworkwithcount_would"] = c[84046]; r["homeworkwithcount_fixed"] = c[84047]; r["homeworkwithcount_errors"] = c[84048]; } // SchoolDays.cs
            if (c.Length > 84051) { r["schoolstaylate_would"] = c[84049]; r["schoolstaylate_fixed"] = c[84050]; r["schoolstaylate_errors"] = c[84051]; } // SchoolDays.cs
            if (c.Length > 84054) { r["schoolclubdone_would"] = c[84052]; r["schoolclubdone_fixed"] = c[84053]; r["schoolclubdone_errors"] = c[84054]; } // SchoolDays.cs
            if (c.Length > 84057) { r["schoolresetday_would"] = c[84055]; r["schoolresetday_fixed"] = c[84056]; r["schoolresetday_errors"] = c[84057]; } // SchoolDays.cs
            if (c.Length > 84060) { r["detentionhome_would"] = c[84058]; r["detentionhome_fixed"] = c[84059]; r["detentionhome_errors"] = c[84060]; } // SchoolDays.cs
            if (c.Length > 91122) { r["magichomework_would"] = c[91120]; r["magichomework_fixed"] = c[91121]; r["magichomework_errors"] = c[91122]; } // MagicHomework.cs
            if (c.Length > 115492) { r["magichomeworkreset_would"] = c[115490]; r["magichomeworkreset_fixed"] = c[115491]; r["magichomeworkreset_errors"] = c[115492]; } // MagicHomework.cs
            if (c.Length > 115495) { r["catchguests_would"] = c[115493]; r["catchguests_fixed"] = c[115494]; r["catchguests_errors"] = c[115495]; } // YardPlay.cs
            if (c.Length > 115498) { r["timeoutneeds_would"] = c[115496]; r["timeoutneeds_fixed"] = c[115497]; r["timeoutneeds_errors"] = c[115498]; } // YardPlay.cs
            if (c.Length > 115501) { r["bakesalestay_would"] = c[115499]; r["bakesalestay_fixed"] = c[115500]; r["bakesalestay_errors"] = c[115501]; } // YardPlay.cs
            if (c.Length > 115504) { r["toyfootprint_would"] = c[115502]; r["toyfootprint_fixed"] = c[115503]; r["toyfootprint_errors"] = c[115504]; } // YardPlay.cs
            if (c.Length > 115507) { r["bakesalereturn_would"] = c[115505]; r["bakesalereturn_fixed"] = c[115506]; r["bakesalereturn_errors"] = c[115507]; } // YardPlay.cs
            if (c.Length > 115525) { r["firepitfish_would"] = c[115523]; r["firepitfish_fixed"] = c[115524]; r["firepitfish_errors"] = c[115525]; } // FirePitFish.cs
            if (c.Length > 115528) { r["petbathhere_would"] = c[115526]; r["petbathhere_fixed"] = c[115527]; r["petbathhere_errors"] = c[115528]; } // FirePitFish.cs
            if (c.Length > 115540) { r["splashreact_would"] = c[115538]; r["splashreact_fixed"] = c[115539]; r["splashreact_errors"] = c[115540]; } // TubSplash.cs
            if (c.Length > 115543) { r["splashreactauto_would"] = c[115541]; r["splashreactauto_fixed"] = c[115542]; r["splashreactauto_errors"] = c[115543]; } // TubSplash.cs
            if (c.Length > 115546) { r["tubteenlot_would"] = c[115544]; r["tubteenlot_fixed"] = c[115545]; r["tubteenlot_errors"] = c[115546]; } // TubSplash.cs
            if (c.Length > 115549) { r["tubaskfull_would"] = c[115547]; r["tubaskfull_fixed"] = c[115548]; r["tubaskfull_errors"] = c[115549]; } // TubSplash.cs
            if (c.Length > 115555) { r["jukestay_would"] = c[115553]; r["jukestay_fixed"] = c[115554]; r["jukestay_errors"] = c[115555]; } // JukeboxFix.cs
            if (c.Length > 115558) { r["playlistcancel_would"] = c[115556]; r["playlistcancel_fixed"] = c[115557]; r["playlistcancel_errors"] = c[115558]; } // JukeboxFix.cs
            if (c.Length > 115561) { r["playlistfirst_would"] = c[115559]; r["playlistfirst_fixed"] = c[115560]; r["playlistfirst_errors"] = c[115561]; } // JukeboxFix.cs
            if (c.Length > 115564) { r["jukecouples_would"] = c[115562]; r["jukecouples_fixed"] = c[115563]; r["jukecouples_errors"] = c[115564]; } // JukeboxFix.cs
            if (c.Length > 115567) { r["jukesilent_would"] = c[115565]; r["jukesilent_fixed"] = c[115566]; r["jukesilent_errors"] = c[115567]; } // JukeboxFix.cs
            if (c.Length > 115570) { r["djsilent_would"] = c[115568]; r["djsilent_fixed"] = c[115569]; r["djsilent_errors"] = c[115570]; } // JukeboxFix.cs
            if (c.Length > 115675) { r["mealeighth_would"] = c[115673]; r["mealeighth_fixed"] = c[115674]; r["mealeighth_errors"] = c[115675]; } // MealLine.cs
            if (c.Length > 115678) { r["buyorder_would"] = c[115676]; r["buyorder_fixed"] = c[115677]; r["buyorder_errors"] = c[115678]; } // MealLine.cs
            if (c.Length > 115705) { r["promlimoaddress_would"] = c[115703]; r["promlimoaddress_fixed"] = c[115704]; r["promlimoaddress_errors"] = c[115705]; } // PromRecital.cs
            if (c.Length > 115708) { r["recitalalone_would"] = c[115706]; r["recitalalone_fixed"] = c[115707]; r["recitalalone_errors"] = c[115708]; } // PromRecital.cs
            if (c.Length > 115711) { r["recitalfamily_would"] = c[115709]; r["recitalfamily_fixed"] = c[115710]; r["recitalfamily_errors"] = c[115711]; } // PromRecital.cs
            if (c.Length > 115645) { r["baristapays_would"] = c[115643]; r["baristapays_fixed"] = c[115644]; r["baristapays_errors"] = c[115645]; } // CoffeeStand.cs
            if (c.Length > 115648) { r["standemptytype_would"] = c[115646]; r["standemptytype_fixed"] = c[115647]; r["standemptytype_errors"] = c[115648]; } // CoffeeStand.cs
            if (c.Length > 115651) { r["baristacancel_would"] = c[115649]; r["baristacancel_fixed"] = c[115650]; r["baristacancel_errors"] = c[115651]; } // CoffeeStand.cs
            if (c.Length > 115654) { r["coffeenorecipe_would"] = c[115652]; r["coffeenorecipe_fixed"] = c[115653]; r["coffeenorecipe_errors"] = c[115654]; } // CoffeeStand.cs
            if (c.Length > 115795) { r["selfemployedwash_would"] = c[115793]; r["selfemployedwash_fixed"] = c[115794]; r["selfemployedwash_errors"] = c[115795]; } // Evenings.cs
            if (c.Length > 115798) { r["bathwaiting_would"] = c[115796]; r["bathwaiting_fixed"] = c[115797]; r["bathwaiting_errors"] = c[115798]; } // Evenings.cs
            if (c.Length > 115735) { r["sneakcaughtlate_would"] = c[115733]; r["sneakcaughtlate_fixed"] = c[115734]; r["sneakcaughtlate_errors"] = c[115735]; } // TeenNight.cs
            if (c.Length > 115738) { r["sneakwalkstuck_would"] = c[115736]; r["sneakwalkstuck_fixed"] = c[115737]; r["sneakwalkstuck_errors"] = c[115738]; } // TeenNight.cs
            if (c.Length > 115741) { r["curfewparentwork_would"] = c[115739]; r["curfewparentwork_fixed"] = c[115740]; r["curfewparentwork_errors"] = c[115741]; } // TeenNight.cs
            if (c.Length > 115744) { r["policeparentwait_would"] = c[115742]; r["policeparentwait_fixed"] = c[115743]; r["policeparentwait_errors"] = c[115744]; } // TeenNight.cs
            if (c.Length > 115825) { r["billgone_would"] = c[115823]; r["billgone_fixed"] = c[115824]; r["billgone_errors"] = c[115825]; } // BillsPaper.cs
            if (c.Length > 115828) { r["billputaway_would"] = c[115826]; r["billputaway_fixed"] = c[115827]; r["billputaway_errors"] = c[115828]; } // BillsPaper.cs
            if (c.Length > 115831) { r["paperback_would"] = c[115829]; r["paperback_fixed"] = c[115830]; r["paperback_errors"] = c[115831]; } // BillsPaper.cs
            if (c.Length > 115834) { r["mailempty_would"] = c[115832]; r["mailempty_fixed"] = c[115833]; r["mailempty_errors"] = c[115834]; } // BillsPaper.cs
            if (c.Length > 115765) { r["speakerghost_would"] = c[115763]; r["speakerghost_fixed"] = c[115764]; r["speakerghost_errors"] = c[115765]; } // SpeakerFix.cs
            if (c.Length > 115768) { r["speakersparks_would"] = c[115766]; r["speakersparks_fixed"] = c[115767]; r["speakersparks_errors"] = c[115768]; } // SpeakerFix.cs
            if (c.Length > 115771) { r["speakersilent_would"] = c[115769]; r["speakersilent_fixed"] = c[115770]; r["speakersilent_errors"] = c[115771]; } // SpeakerFix.cs
            if (c.Length > 115774) { r["kegvenuehome_would"] = c[115772]; r["kegvenuehome_fixed"] = c[115773]; r["kegvenuehome_errors"] = c[115774]; } // SpeakerFix.cs
            if (c.Length > 115777) { r["speakernostereo_would"] = c[115775]; r["speakernostereo_fixed"] = c[115776]; r["speakernostereo_errors"] = c[115777]; } // SpeakerFix.cs
            if (c.Length > 115855) { r["werewolfhours_would"] = c[115853]; r["werewolfhours_fixed"] = c[115854]; r["werewolfhours_errors"] = c[115855]; } // BarHours.cs
            if (c.Length > 115858) { r["bribekickedout_would"] = c[115856]; r["bribekickedout_fixed"] = c[115857]; r["bribekickedout_errors"] = c[115858]; } // BarHours.cs
            if (c.Length > 115861) { r["jamstereohours_would"] = c[115859]; r["jamstereohours_fixed"] = c[115860]; r["jamstereohours_errors"] = c[115861]; } // BarHours.cs
            if (c.Length > 115885) { r["admirertext_would"] = c[115883]; r["admirertext_fixed"] = c[115884]; r["admirertext_errors"] = c[115885]; } // TextSend.cs
            if (c.Length > 115888) { r["woohootysent_would"] = c[115886]; r["woohootysent_fixed"] = c[115887]; r["woohootysent_errors"] = c[115888]; } // TextSend.cs
            if (c.Length > 115891) { r["woohootyout_would"] = c[115889]; r["woohootyout_fixed"] = c[115890]; r["woohootyout_errors"] = c[115891]; } // TextSend.cs
            if (c.Length > 115894) { r["drawerfootprint_would"] = c[115892]; r["drawerfootprint_fixed"] = c[115893]; r["drawerfootprint_errors"] = c[115894]; } // TextSend.cs
            if (c.Length > 115897) { r["hopscotchfootprint_would"] = c[115895]; r["hopscotchfootprint_fixed"] = c[115896]; r["hopscotchfootprint_errors"] = c[115897]; } // TextSend.cs
            if (c.Length > 115945) { r["putdownherefirst_would"] = c[115943]; r["putdownherefirst_fixed"] = c[115944]; r["putdownherefirst_errors"] = c[115945]; } // HomeLifeFix.cs
            if (c.Length > 115948) { r["petputdownfirst_would"] = c[115946]; r["petputdownfirst_fixed"] = c[115947]; r["petputdownfirst_errors"] = c[115948]; } // HomeLifeFix.cs
            if (c.Length > 115951) { r["coldfireplace_would"] = c[115949]; r["coldfireplace_fixed"] = c[115950]; r["coldfireplace_errors"] = c[115951]; } // HomeLifeFix.cs
            if (c.Length > 115954) { r["hackcancel_would"] = c[115952]; r["hackcancel_fixed"] = c[115953]; r["hackcancel_errors"] = c[115954]; } // HomeLifeFix.cs
            if (c.Length > 115957) { r["forumreplyfirst_would"] = c[115955]; r["forumreplyfirst_fixed"] = c[115956]; r["forumreplyfirst_errors"] = c[115957]; } // HomeLifeFix.cs
            if (c.Length > 115975) { r["overclockcancel_would"] = c[115973]; r["overclockcancel_fixed"] = c[115974]; r["overclockcancel_errors"] = c[115975]; } // ReportsPlaypen.cs
            if (c.Length > 115978) { r["reportonce_would"] = c[115976]; r["reportonce_fixed"] = c[115977]; r["reportonce_errors"] = c[115978]; } // ReportsPlaypen.cs
            if (c.Length > 115981) { r["reportcount_would"] = c[115979]; r["reportcount_fixed"] = c[115980]; r["reportcount_errors"] = c[115981]; } // ReportsPlaypen.cs
            if (c.Length > 115984) { r["talkcastghost_would"] = c[115982]; r["talkcastghost_fixed"] = c[115983]; r["talkcastghost_errors"] = c[115984]; } // ReportsPlaypen.cs
            if (c.Length > 115987) { r["penplayown_would"] = c[115985]; r["penplayown_fixed"] = c[115986]; r["penplayown_errors"] = c[115987]; } // ReportsPlaypen.cs
            if (c.Length > 115990) { r["laptopmouse_would"] = c[115988]; r["laptopmouse_fixed"] = c[115989]; r["laptopmouse_errors"] = c[115990]; } // ReportsPlaypen.cs
            if (c.Length > 116035) { r["labcoatkeep_would"] = c[116033]; r["labcoatkeep_fixed"] = c[116034]; r["labcoatkeep_errors"] = c[116035]; } // LabStars.cs
            if (c.Length > 116038) { r["starlist_would"] = c[116036]; r["starlist_fixed"] = c[116037]; r["starlist_errors"] = c[116038]; } // LabStars.cs
            if (c.Length > 116041) { r["ghostlook_would"] = c[116039]; r["ghostlook_fixed"] = c[116040]; r["ghostlook_errors"] = c[116041]; } // LabStars.cs
            if (c.Length > 116044) { r["potionagain_would"] = c[116042]; r["potionagain_fixed"] = c[116043]; r["potionagain_errors"] = c[116044]; } // LabStars.cs
            if (c.Length > 116047) { r["yardhost_would"] = c[116045]; r["yardhost_fixed"] = c[116046]; r["yardhost_errors"] = c[116047]; } // LabStars.cs
            if (c.Length > 116095) { r["birthleftfollower_would"] = c[116093]; r["birthleftfollower_fixed"] = c[116094]; r["birthleftfollower_errors"] = c[116095]; } // Births.cs
            if (c.Length > 116098) { r["pregdadback_would"] = c[116096]; r["pregdadback_fixed"] = c[116097]; r["pregdadback_errors"] = c[116098]; } // Births.cs
            if (c.Length > 116101) { r["trasheatcancel_would"] = c[116099]; r["trasheatcancel_fixed"] = c[116100]; r["trasheatcancel_errors"] = c[116101]; } // Births.cs
            if (c.Length > 116125) { r["petbathaway_would"] = c[116123]; r["petbathaway_fixed"] = c[116124]; r["petbathaway_errors"] = c[116125]; } // SmallLeads.cs
            if (c.Length > 116128) { r["npcmoveinbusy_would"] = c[116126]; r["npcmoveinbusy_fixed"] = c[116127]; r["npcmoveinbusy_errors"] = c[116128]; } // SmallLeads.cs
            if (c.Length > 116131) { r["couponorphan_would"] = c[116129]; r["couponorphan_fixed"] = c[116130]; r["couponorphan_errors"] = c[116131]; } // SmallLeads.cs
            if (c.Length > 116134) { r["harplasers_would"] = c[116132]; r["harplasers_fixed"] = c[116133]; r["harplasers_errors"] = c[116134]; } // SmallLeads.cs
            if (c.Length > 116065) { r["serenadeinuse_would"] = c[116063]; r["serenadeinuse_fixed"] = c[116064]; r["serenadeinuse_errors"] = c[116065]; } // SerenadeEnd.cs
            if (c.Length > 116068) { r["serenadeputback_would"] = c[116066]; r["serenadeputback_fixed"] = c[116067]; r["serenadeputback_errors"] = c[116068]; } // SerenadeEnd.cs
            if (c.Length > 116071) { r["tipjarqueued_would"] = c[116069]; r["tipjarqueued_fixed"] = c[116070]; r["tipjarqueued_errors"] = c[116071]; } // SerenadeEnd.cs
            if (c.Length > 115915) { r["consoletogether_would"] = c[115913]; r["consoletogether_fixed"] = c[115914]; r["consoletogether_errors"] = c[115915]; } // HomeGames.cs
            if (c.Length > 115918) { r["dartsaccuse_would"] = c[115916]; r["dartsaccuse_fixed"] = c[115917]; r["dartsaccuse_errors"] = c[115918]; } // HomeGames.cs
            if (c.Length > 115921) { r["dartswalk_would"] = c[115919]; r["dartswalk_fixed"] = c[115920]; r["dartswalk_errors"] = c[115921]; } // HomeGames.cs
            if (c.Length > 115924) { r["dartstie_would"] = c[115922]; r["dartstie_fixed"] = c[115923]; r["dartstie_errors"] = c[115924]; } // HomeGames.cs
            if (c.Length > 115927) { r["horseshoewalk_would"] = c[115925]; r["horseshoewalk_fixed"] = c[115926]; r["horseshoewalk_errors"] = c[115927]; } // HomeGames.cs
            if (c.Length > 82002) { r["ringsretry_would"] = c[82000]; r["ringsretry_fixed"] = c[82001]; r["ringsretry_errors"] = c[82002]; } // WeddingRules.cs
            if (c.Length > 82005) { r["weddinggather_would"] = c[82003]; r["weddinggather_fixed"] = c[82004]; r["weddinggather_errors"] = c[82005]; } // WeddingRules.cs
            if (c.Length > 82008) { r["marryrefused_would"] = c[82006]; r["marryrefused_fixed"] = c[82007]; r["marryrefused_errors"] = c[82008]; } // WeddingRules.cs
            if (c.Length > 82014) { r["weddingguestpartner_would"] = c[82012]; r["weddingguestpartner_fixed"] = c[82013]; r["weddingguestpartner_errors"] = c[82014]; } // WeddingRules.cs
            if (c.Length > 82017) { r["weddingcakepick_would"] = c[82015]; r["weddingcakepick_fixed"] = c[82016]; r["weddingcakepick_errors"] = c[82017]; } // WeddingRules.cs
            if (c.Length > 78107) { r["carryonfire_would"] = c[78105]; r["carryonfire_fixed"] = c[78106]; r["carryonfire_errors"] = c[78107]; } // CareerCarryOn.cs
            if (c.Length > 78110) { r["carryonghost_would"] = c[78108]; r["carryonghost_fixed"] = c[78109]; r["carryonghost_errors"] = c[78110]; } // CareerCarryOn.cs
            if (c.Length > 78113) { r["carryonpi_would"] = c[78111]; r["carryonpi_fixed"] = c[78112]; r["carryonpi_errors"] = c[78113]; } // CareerCarryOn.cs
            if (c.Length > 78116) { r["carrychild_would"] = c[78114]; r["carrychild_fixed"] = c[78115]; r["carrychild_errors"] = c[78116]; } // CareerCarryOn.cs
            if (c.Length > 78119) { r["carrygnome_would"] = c[78117]; r["carrygnome_fixed"] = c[78118]; r["carrygnome_errors"] = c[78119]; } // CareerCarryOn.cs
            if (c.Length > 78122) { r["carrybanish_would"] = c[78120]; r["carrybanish_fixed"] = c[78121]; r["carrybanish_errors"] = c[78122]; } // CareerCarryOn.cs
            if (c.Length > 78125) { r["carryspirit_would"] = c[78123]; r["carryspirit_fixed"] = c[78124]; r["carryspirit_errors"] = c[78125]; } // CareerCarryOn.cs
            if (c.Length > 78128) { r["carrysnoop_would"] = c[78126]; r["carrysnoop_fixed"] = c[78127]; r["carrysnoop_errors"] = c[78128]; } // CareerCarryOn.cs
            if (c.Length > 78131) { r["carrydust_would"] = c[78129]; r["carrydust_fixed"] = c[78130]; r["carrydust_errors"] = c[78131]; } // CareerCarryOn.cs
            if (c.Length > 78134) { r["carryreport_would"] = c[78132]; r["carryreport_fixed"] = c[78133]; r["carryreport_errors"] = c[78134]; } // CareerCarryOn.cs
            if (c.Length > 78137) { r["carryonlog_would"] = c[78135]; r["carryonlog_fixed"] = c[78136]; r["carryonlog_errors"] = c[78137]; } // CareerCarryOn.cs
            if (c.Length > 79122) { r["stylistoffer_would"] = c[79120]; r["stylistoffer_fixed"] = c[79121]; r["stylistoffer_errors"] = c[79122]; } // JobClients.cs
            if (c.Length > 79125) { r["stylistnoparent_would"] = c[79123]; r["stylistnoparent_fixed"] = c[79124]; r["stylistnoparent_errors"] = c[79125]; } // JobClients.cs
            if (c.Length > 79128) { r["stylistsolicit_would"] = c[79126]; r["stylistsolicit_fixed"] = c[79127]; r["stylistsolicit_errors"] = c[79128]; } // JobClients.cs
            if (c.Length > 79131) { r["makeoveragain_would"] = c[79129]; r["makeoveragain_fixed"] = c[79130]; r["makeoveragain_errors"] = c[79131]; } // JobClients.cs
            if (c.Length > 79134) { r["clienthold_would"] = c[79132]; r["clienthold_fixed"] = c[79133]; r["clienthold_errors"] = c[79134]; } // JobClients.cs
            if (c.Length > 79137) { r["renotraits_would"] = c[79135]; r["renotraits_fixed"] = c[79136]; r["renotraits_errors"] = c[79137]; } // JobClients.cs
            if (c.Length > 79140) { r["renodark_would"] = c[79138]; r["renodark_fixed"] = c[79139]; r["renodark_errors"] = c[79140]; } // JobClients.cs
            if (c.Length > 79143) { r["renoreview_would"] = c[79141]; r["renoreview_fixed"] = c[79142]; r["renoreview_errors"] = c[79143]; } // JobClients.cs
            if (c.Length > 79146) { r["selfemployedwish_would"] = c[79144]; r["selfemployedwish_fixed"] = c[79145]; r["selfemployedwish_errors"] = c[79146]; } // JobClients.cs
            if (c.Length > 116005) { r["datenoword_would"] = c[116003]; r["datenoword_fixed"] = c[116004]; r["datenoword_errors"] = c[116005]; } // PhoneDates.cs
            if (c.Length > 116008) { r["datetripcancel_would"] = c[116006]; r["datetripcancel_fixed"] = c[116007]; r["datetripcancel_errors"] = c[116008]; } // PhoneDates.cs
            if (c.Length > 116011) { r["datemovingon_would"] = c[116009]; r["datemovingon_fixed"] = c[116010]; r["datemovingon_errors"] = c[116011]; } // PhoneDates.cs
            if (c.Length > 116014) { r["hostoutsidestuck_would"] = c[116012]; r["hostoutsidestuck_fixed"] = c[116013]; r["hostoutsidestuck_errors"] = c[116014]; } // PhoneDates.cs
            if (c.Length > 116017) { r["jamcancelstay_would"] = c[116015]; r["jamcancelstay_fixed"] = c[116016]; r["jamcancelstay_errors"] = c[116017]; } // PhoneDates.cs
            if (c.Length > 80002) { r["groupcarseats_would"] = c[80000]; r["groupcarseats_fixed"] = c[80001]; r["groupcarseats_errors"] = c[80002]; } // CarSeats.cs
            if (c.Length > 80005) { r["groupcarsecond_would"] = c[80003]; r["groupcarsecond_fixed"] = c[80004]; r["groupcarsecond_errors"] = c[80005]; } // CarSeats.cs
            if (c.Length > 80008) { r["vehrespecttrip_would"] = c[80006]; r["vehrespecttrip_fixed"] = c[80007]; r["vehrespecttrip_errors"] = c[80008]; } // CarSeats.cs
            if (c.Length > 80011) { r["groupfollowback_would"] = c[80009]; r["groupfollowback_fixed"] = c[80010]; r["groupfollowback_errors"] = c[80011]; } // CarSeats.cs
            if (c.Length > 88042) { r["skillreturn_would"] = c[88040]; r["skillreturn_fixed"] = c[88041]; r["skillreturn_errors"] = c[88042]; } // SkillReturn.cs
            if (c.Length > 88045) { r["baitremember_would"] = c[88043]; r["baitremember_fixed"] = c[88044]; r["baitremember_errors"] = c[88045]; } // SkillReturn.cs
            if (c.Length > 116165) { r["babymachineleft_would"] = c[116163]; r["babymachineleft_fixed"] = c[116164]; r["babymachineleft_errors"] = c[116165]; } // CalledOff.cs
            if (c.Length > 116168) { r["mealguestleft_would"] = c[116166]; r["mealguestleft_fixed"] = c[116167]; r["mealguestleft_errors"] = c[116168]; } // CalledOff.cs
            if (c.Length > 116195) { r["recyclerummagereset_would"] = c[116193]; r["recyclerummagereset_fixed"] = c[116194]; r["recyclerummagereset_errors"] = c[116195]; } // RummageAgain.cs
            if (c.Length > 116198) { r["futurerummagecancel_would"] = c[116196]; r["futurerummagecancel_fixed"] = c[116197]; r["futurerummagecancel_errors"] = c[116198]; } // RummageAgain.cs
            if (c.Length > 116201) { r["homeworkhelpwait_would"] = c[116199]; r["homeworkhelpwait_fixed"] = c[116200]; r["homeworkhelpwait_errors"] = c[116201]; } // RummageAgain.cs
            if (c.Length > 116204) { r["playlistkeep_would"] = c[116202]; r["playlistkeep_fixed"] = c[116203]; r["playlistkeep_errors"] = c[116204]; } // RummageAgain.cs
            if (c.Length > 116207) { r["nanitejarleak_would"] = c[116205]; r["nanitejarleak_fixed"] = c[116206]; r["nanitejarleak_errors"] = c[116207]; } // RummageAgain.cs
            if (c.Length > 28863) { r["buffpauseleak_would"] = c[28860]; r["buffpauseleak_fixed"] = c[28862]; r["buffpauseleak_errors"] = c[28863]; } // BuffPauseLeak.cs
            if (c.Length > 69102) { r["lasttip_would"] = c[69100]; r["lasttip_fixed"] = c[69101]; r["lasttip_errors"] = c[69102]; } // HobbyMusic.cs
            if (c.Length > 69105) { r["harpcolorkeep_would"] = c[69103]; r["harpcolorkeep_fixed"] = c[69104]; r["harpcolorkeep_errors"] = c[69105]; } // HobbyMusic.cs
            if (c.Length > 69108) { r["jamstereofree_would"] = c[69106]; r["jamstereofree_fixed"] = c[69107]; r["jamstereofree_errors"] = c[69108]; } // HobbyMusic.cs
            if (c.Length > 69111) { r["violinsoundstop_would"] = c[69109]; r["violinsoundstop_fixed"] = c[69110]; r["violinsoundstop_errors"] = c[69111]; } // HobbyMusic.cs
            if (c.Length > 69114) { r["readsleepgain_would"] = c[69112]; r["readsleepgain_fixed"] = c[69113]; r["readsleepgain_errors"] = c[69114]; } // HobbyMusic.cs
            if (c.Length > 69117) { r["sheetrelearn_would"] = c[69115]; r["sheetrelearn_fixed"] = c[69116]; r["sheetrelearn_errors"] = c[69117]; } // HobbyMusic.cs
            if (c.Length > 69162) { r["dancegainstop_would"] = c[69160]; r["dancegainstop_fixed"] = c[69161]; r["dancegainstop_errors"] = c[69162]; } // HobbyRest.cs
            if (c.Length > 69165) { r["drillgnome_would"] = c[69163]; r["drillgnome_fixed"] = c[69164]; r["drillgnome_errors"] = c[69165]; } // HobbyRest.cs
            if (c.Length > 54052) { r["innerbeautyabort_would"] = c[54050]; r["innerbeautyabort_fixed"] = c[54051]; r["innerbeautyabort_errors"] = c[54052]; } // FairyGifts.cs
            if (c.Length > 54055) { r["skivviestest_would"] = c[54053]; r["skivviestest_fixed"] = c[54054]; r["skivviestest_errors"] = c[54055]; } // FairyGifts.cs
            if (c.Length > 54058) { r["pollenpunch_would"] = c[54056]; r["pollenpunch_fixed"] = c[54057]; r["pollenpunch_errors"] = c[54058]; } // FairyGifts.cs
            if (c.Length > 76002) { r["petbedghost_would"] = c[76000]; r["petbedghost_fixed"] = c[76001]; r["petbedghost_errors"] = c[76002]; } // PetSmallFixes.cs
            if (c.Length > 76005) { r["lookatsback_would"] = c[76003]; r["lookatsback_fixed"] = c[76004]; r["lookatsback_errors"] = c[76005]; } // PetSmallFixes.cs
            if (c.Length > 76008) { r["arkbuilder_would"] = c[76006]; r["arkbuilder_fixed"] = c[76007]; r["arkbuilder_errors"] = c[76008]; } // PetSmallFixes.cs
            if (c.Length > 76011) { r["minorpetwait_would"] = c[76009]; r["minorpetwait_fixed"] = c[76010]; r["minorpetwait_errors"] = c[76011]; } // PetSmallFixes.cs
            if (c.Length > 76014) { r["stallgateportal_would"] = c[76012]; r["stallgateportal_fixed"] = c[76013]; r["stallgateportal_errors"] = c[76014]; } // PetSmallFixes.cs
            if (c.Length > 76017) { r["stallleader_would"] = c[76015]; r["stallleader_fixed"] = c[76016]; r["stallleader_errors"] = c[76017]; } // PetSmallFixes.cs
            if (c.Length > 76020) { r["raceplaceshown_would"] = c[76018]; r["raceplaceshown_fixed"] = c[76019]; r["raceplaceshown_errors"] = c[76020]; } // PetSmallFixes.cs
            if (c.Length > 76023) { r["junglegymfull_would"] = c[76021]; r["junglegymfull_fixed"] = c[76022]; r["junglegymfull_errors"] = c[76023]; } // PetSmallFixes.cs
            if (c.Length > 76026) { r["jumpfootprint_would"] = c[76024]; r["jumpfootprint_fixed"] = c[76025]; r["jumpfootprint_errors"] = c[76026]; } // PetSmallFixes.cs
            if (c.Length > 76029) { r["exhibitionlate_would"] = c[76027]; r["exhibitionlate_fixed"] = c[76028]; r["exhibitionlate_errors"] = c[76029]; } // PetSmallFixes.cs
            if (c.Length > 97032) { r["stallsleeper_would"] = c[97030]; r["stallsleeper_fixed"] = c[97031]; r["stallsleeper_errors"] = c[97032]; } // PetStall.cs
            if (c.Length > 97035) { r["stallcleanfirst_would"] = c[97033]; r["stallcleanfirst_fixed"] = c[97034]; r["stallcleanfirst_errors"] = c[97035]; } // PetStall.cs
            if (c.Length > 97038) { r["foalstallhungry_would"] = c[97036]; r["foalstallhungry_fixed"] = c[97037]; r["foalstallhungry_errors"] = c[97038]; } // PetStall.cs
            if (c.Length > 58082) { r["motivefillswap_would"] = c[58080]; r["motivefillswap_fixed"] = c[58081]; r["motivefillswap_errors"] = c[58082]; } // SnFollowups.cs
            if (c.Length > 58085) { r["unbreakablemore_would"] = c[58083]; r["unbreakablemore_fixed"] = c[58084]; r["unbreakablemore_errors"] = c[58085]; } // SnFollowups.cs
            if (c.Length > 58088) { r["graffitiqueue_would"] = c[58086]; r["graffitiqueue_fixed"] = c[58087]; r["graffitiqueue_errors"] = c[58088]; } // SnFollowups.cs
            if (c.Length > 58002) { r["potionreset_would"] = c[58000]; r["potionreset_fixed"] = c[58001]; r["potionreset_errors"] = c[58002]; } // SnAlchemy.cs
            if (c.Length > 58005) { r["elixirwhy_would"] = c[58003]; r["elixirwhy_fixed"] = c[58004]; r["elixirwhy_errors"] = c[58005]; } // SnAlchemy.cs
            if (c.Length > 58008) { r["spikecredit_would"] = c[58006]; r["spikecredit_fixed"] = c[58007]; r["spikecredit_errors"] = c[58008]; } // SnAlchemy.cs
            if (c.Length > 58011) { r["alchsharexp_would"] = c[58009]; r["alchsharexp_fixed"] = c[58010]; r["alchsharexp_errors"] = c[58011]; } // SnAlchemy.cs
            if (c.Length > 58014) { r["cloneopposite_would"] = c[58012]; r["cloneopposite_fixed"] = c[58013]; r["cloneopposite_errors"] = c[58014]; } // SnAlchemy.cs
            if (c.Length > 58017) { r["masteralchbook_would"] = c[58015]; r["masteralchbook_fixed"] = c[58016]; r["masteralchbook_errors"] = c[58017]; } // SnAlchemy.cs
            if (c.Length > 58020) { r["alchspawnerfail_would"] = c[58018]; r["alchspawnerfail_fixed"] = c[58019]; r["alchspawnerfail_errors"] = c[58020]; } // SnAlchemy.cs
            if (c.Length > 58023) { r["alchcandlekeep_would"] = c[58021]; r["alchcandlekeep_fixed"] = c[58022]; r["alchcandlekeep_errors"] = c[58023]; } // SnAlchemy.cs
            if (c.Length > 70002) { r["rowboatseat_would"] = c[70000]; r["rowboatseat_fixed"] = c[70001]; r["rowboatseat_errors"] = c[70002]; } // BoatFixes.cs
            if (c.Length > 70005) { r["boatgetinflag_would"] = c[70003]; r["boatgetinflag_fixed"] = c[70004]; r["boatgetinflag_errors"] = c[70005]; } // BoatFixes.cs
            if (c.Length > 70008) { r["boatstowfree_would"] = c[70006]; r["boatstowfree_fixed"] = c[70007]; r["boatstowfree_errors"] = c[70008]; } // BoatFixes.cs
            if (c.Length > 70011) { r["waterskiqueued_would"] = c[70009]; r["waterskiqueued_fixed"] = c[70010]; r["waterskiqueued_errors"] = c[70011]; } // BoatFixes.cs
            if (c.Length > 70014) { r["waterskistandin_would"] = c[70012]; r["waterskistandin_fixed"] = c[70013]; r["waterskistandin_errors"] = c[70014]; } // BoatFixes.cs
            if (c.Length > 70017) { r["hbentryplace_would"] = c[70015]; r["hbentryplace_fixed"] = c[70016]; r["hbentryplace_errors"] = c[70017]; } // BoatFixes.cs
            if (c.Length > 70020) { r["hbautopilotload_would"] = c[70018]; r["hbautopilotload_fixed"] = c[70019]; r["hbautopilotload_errors"] = c[70020]; } // BoatFixes.cs
            if (c.Length > 93032) { r["firstclassnotice_would"] = c[93030]; r["firstclassnotice_fixed"] = c[93031]; r["firstclassnotice_errors"] = c[93032]; } // UniWeek.cs
            if (c.Length > 93035) { r["groupstudyseats_would"] = c[93033]; r["groupstudyseats_fixed"] = c[93034]; r["groupstudyseats_errors"] = c[93035]; } // UniWeek.cs
            if (c.Length > 93038) { r["studytonekeep_would"] = c[93036]; r["studytonekeep_fixed"] = c[93037]; r["studytonekeep_errors"] = c[93038]; } // UniWeek.cs
            if (c.Length > 93041) { r["workouttonekeep_would"] = c[93039]; r["workouttonekeep_fixed"] = c[93040]; r["workouttonekeep_errors"] = c[93041]; } // UniWeek.cs
            if (c.Length > 93044) { r["reportcardonce_would"] = c[93042]; r["reportcardonce_fixed"] = c[93043]; r["reportcardonce_errors"] = c[93044]; } // UniWeek.cs
            if (c.Length > 93047) { r["traitkeepneeds_would"] = c[93045]; r["traitkeepneeds_fixed"] = c[93046]; r["traitkeepneeds_errors"] = c[93047]; } // UniWeek.cs
            if (c.Length > 93050) { r["gradefreezekeep_would"] = c[93048]; r["gradefreezekeep_fixed"] = c[93049]; r["gradefreezekeep_errors"] = c[93050]; } // UniWeek.cs
            if (c.Length > 93053) { r["bookgnome_would"] = c[93051]; r["bookgnome_fixed"] = c[93052]; r["bookgnome_errors"] = c[93053]; } // UniWeek.cs
            if (c.Length > 93056) { r["gradestudy_would"] = c[93054]; r["gradestudy_fixed"] = c[93055]; r["gradestudy_errors"] = c[93056]; } // UniWeek.cs
            if (c.Length > 93059) { r["pregclasskeep_would"] = c[93057]; r["pregclasskeep_fixed"] = c[93058]; r["pregclasskeep_errors"] = c[93059]; } // UniWeek.cs
            if (c.Length > 116225) { r["murphyhalffree_would"] = c[116223]; r["murphyhalffree_fixed"] = c[116224]; r["murphyhalffree_errors"] = c[116225]; } // GradBeds.cs
            if (c.Length > 116228) { r["gradguestgone_would"] = c[116226]; r["gradguestgone_fixed"] = c[116227]; r["gradguestgone_errors"] = c[116228]; } // GradBeds.cs
            if (c.Length > 116231) { r["gradsoundonce_would"] = c[116229]; r["gradsoundonce_fixed"] = c[116230]; r["gradsoundonce_errors"] = c[116231]; } // GradBeds.cs
            if (c.Length > 116234) { r["movekeeproommates_would"] = c[116232]; r["movekeeproommates_fixed"] = c[116233]; r["movekeeproommates_errors"] = c[116234]; } // GradBeds.cs
            if (c.Length > 116237) { r["harpcolouralarm_would"] = c[116235]; r["harpcolouralarm_fixed"] = c[116236]; r["harpcolouralarm_errors"] = c[116237]; } // GradBeds.cs
            if (c.Length > 116240) { r["selfregcancel_would"] = c[116238]; r["selfregcancel_fixed"] = c[116239]; r["selfregcancel_errors"] = c[116240]; } // GradBeds.cs
            if (c.Length > 116255) { r["petadoptcaller_would"] = c[116253]; r["petadoptcaller_fixed"] = c[116254]; r["petadoptcaller_errors"] = c[116255]; } // RoomiePets.cs
            if (c.Length > 116258) { r["roommatemarkgone_would"] = c[116256]; r["roommatemarkgone_fixed"] = c[116257]; r["roommatemarkgone_errors"] = c[116258]; } // RoomiePets.cs
            if (c.Length > 116261) { r["woohooresetend_would"] = c[116259]; r["woohooresetend_fixed"] = c[116260]; r["woohooresetend_errors"] = c[116261]; } // RoomiePets.cs
            if (c.Length > 116295) { r["skipwishsplit_would"] = c[116293]; r["skipwishsplit_fixed"] = c[116294]; r["skipwishsplit_errors"] = c[116295]; } // OldLeads.cs
            if (c.Length > 116298) { r["repairsmoke_would"] = c[116296]; r["repairsmoke_fixed"] = c[116297]; r["repairsmoke_errors"] = c[116298]; } // OldLeads.cs
            if (c.Length > 116301) { r["nectarshock_would"] = c[116299]; r["nectarshock_fixed"] = c[116300]; r["nectarshock_errors"] = c[116301]; } // OldLeads.cs
            if (c.Length > 116304) { r["chewcancel_would"] = c[116302]; r["chewcancel_fixed"] = c[116303]; r["chewcancel_errors"] = c[116304]; } // OldLeads.cs
            if (c.Length > 116307) { r["digsitelast_would"] = c[116305]; r["digsitelast_fixed"] = c[116306]; r["digsitelast_errors"] = c[116307]; } // OldLeads.cs
            if (c.Length > 116310) { r["raccoonwish_would"] = c[116308]; r["raccoonwish_fixed"] = c[116309]; r["raccoonwish_errors"] = c[116310]; } // OldLeads.cs
            if (c.Length > 116357) { r["oppturninown_would"] = c[116353]; r["oppturninown_fixed"] = c[116354]; r["oppturninown_errors"] = c[116355]; r["oppturninown_putback"] = c[116356]; r["oppturninown_second"] = c[116357]; } // OppOwn.cs
            if (c.Length > 116360) { r["oppworkmoved_would"] = c[116358]; r["oppworkmoved_fixed"] = c[116359]; r["oppworkmoved_errors"] = c[116360]; } // OppOwn.cs
            if (c.Length > 116364) { r["oppgiverback_would"] = c[116361]; r["oppgiverback_target"] = c[116362]; r["oppgiverback_giver"] = c[116363]; r["oppgiverback_errors"] = c[116364]; } // OppOwn.cs
            if (c.Length > 116434)
            {
                string[] opi = { "oppphotocount", "oppstaylateagain", "oppdoubleall", "oppcheapest" }; // OppItems.cs (docs/12297)
                for (int i = 0; i < opi.Length; i++) { r[opi[i] + "_would"] = c[116423 + 3 * i]; r[opi[i] + "_fixed"] = c[116424 + 3 * i]; r[opi[i] + "_errors"] = c[116425 + 3 * i]; }
            }
            if (c.Length > 116385) { r["skeletonkeep_would"] = c[116383]; r["skeletonkeep_fixed"] = c[116384]; r["skeletonkeep_errors"] = c[116385]; } // WaitClean.cs
            if (c.Length > 116388) { r["samplekept_would"] = c[116386]; r["samplekept_fixed"] = c[116387]; r["samplekept_errors"] = c[116388]; } // WaitClean.cs
            if (c.Length > 116502) { for (int i = 0; i < 3; i++) { int b = i == 0 ? 116493 : i == 1 ? 116497 : 116500; string n = i == 0 ? "bedtakenover" : i == 1 ? "woohoosleepowner" : "partnerbed"; r[n + "_would"] = c[b]; r[n + "_fixed"] = c[b + 1]; r[n + "_errors"] = c[b + 2]; } r["bedtakenover_at_load"] = c[116496]; } // BedTakeover.cs
            if (c.Length > 57022) { r["bonehildastayin_would"] = c[57020]; r["bonehildastayin_fixed"] = c[57021]; r["bonehildastayin_errors"] = c[57022]; } // Bonehilda.cs
            if (c.Length > 57025) { r["bonehildadismiss_would"] = c[57023]; r["bonehildadismiss_fixed"] = c[57024]; r["bonehildadismiss_errors"] = c[57025]; } // Bonehilda.cs
            if (c.Length > 57028) { r["bonehildaorphan_would"] = c[57026]; r["bonehildaorphan_fixed"] = c[57027]; r["bonehildaorphan_errors"] = c[57028]; } // Bonehilda.cs
            if (c.Length > 57031) { r["bonehildasituation_would"] = c[57029]; r["bonehildasituation_fixed"] = c[57030]; r["bonehildasituation_errors"] = c[57031]; } // Bonehilda.cs
            if (c.Length > 56102) { r["lunacywitness_would"] = c[56100]; r["lunacywitness_fixed"] = c[56101]; r["lunacywitness_errors"] = c[56102]; } // MoonSmall.cs
            if (c.Length > 56105) { r["moondiallight_would"] = c[56103]; r["moondiallight_fixed"] = c[56104]; r["moondiallight_errors"] = c[56105]; } // MoonSmall.cs
            if (c.Length > 56108) { r["harvestmoonwish_would"] = c[56106]; r["harvestmoonwish_fixed"] = c[56107]; r["harvestmoonwish_errors"] = c[56108]; } // MoonSmall.cs
            if (c.Length > 56062) { r["skittishdoganim_would"] = c[56060]; r["skittishdoganim_fixed"] = c[56061]; r["skittishdoganim_errors"] = c[56062]; } // MoonPets.cs
            if (c.Length > 56065) { r["skittishmoononly_would"] = c[56063]; r["skittishmoononly_fixed"] = c[56064]; r["skittishmoononly_errors"] = c[56065]; } // MoonPets.cs
            if (c.Length > 70092) { r["cprqueued_would"] = c[70090]; r["cprqueued_fixed"] = c[70091]; r["cprqueued_errors"] = c[70092]; } // QueuedCleanup.cs
            if (c.Length > 70095) { r["competitionqueued_would"] = c[70093]; r["competitionqueued_fixed"] = c[70094]; r["competitionqueued_errors"] = c[70095]; } // QueuedCleanup.cs
            if (c.Length > 70098) { r["hottubqueued_would"] = c[70096]; r["hottubqueued_fixed"] = c[70097]; r["hottubqueued_errors"] = c[70098]; } // QueuedCleanup.cs
            if (c.Length > 70101) { r["turnqueued_would"] = c[70099]; r["turnqueued_fixed"] = c[70100]; r["turnqueued_errors"] = c[70101]; } // QueuedCleanup.cs
            if (c.Length > 83152) { r["freshforall_would"] = c[83150]; r["freshforall_fixed"] = c[83151]; r["freshforall_errors"] = c[83152]; } // ChoreFixes.cs
            if (c.Length > 83155) { r["binwait_would"] = c[83153]; r["binwait_fixed"] = c[83154]; r["binwait_errors"] = c[83155]; } // ChoreFixes.cs
            if (c.Length > 83158) { r["secondtrip_would"] = c[83156]; r["secondtrip_fixed"] = c[83157]; r["secondtrip_errors"] = c[83158]; } // ChoreFixes.cs
            if (c.Length > 83161) { r["laundryskip_would"] = c[83159]; r["laundryskip_fixed"] = c[83160]; r["laundryskip_errors"] = c[83161]; } // ChoreFixes.cs
            if (c.Length > 83164) { r["toyskip_would"] = c[83162]; r["toyskip_fixed"] = c[83163]; r["toyskip_errors"] = c[83164]; } // ChoreFixes.cs
            if (c.Length > 83167) { r["billaway_would"] = c[83165]; r["billaway_fixed"] = c[83166]; r["billaway_errors"] = c[83167]; } // ChoreFixes.cs
            if (c.Length > 97002) { r["petwayout_would"] = c[97000]; r["petwayout_fixed"] = c[97001]; r["petwayout_errors"] = c[97002]; } // PetWeek.cs
            if (c.Length > 97005) { r["petpeeoutside_would"] = c[97003]; r["petpeeoutside_fixed"] = c[97004]; r["petpeeoutside_errors"] = c[97005]; } // PetWeek.cs
            if (c.Length > 97008) { r["sniffclock_would"] = c[97006]; r["sniffclock_fixed"] = c[97007]; r["sniffclock_errors"] = c[97008]; } // PetWeek.cs
            if (c.Length > 97011) { r["tricktraits_would"] = c[97009]; r["tricktraits_fixed"] = c[97010]; r["tricktraits_errors"] = c[97011]; } // PetWeek.cs
            if (c.Length > 97014) { r["ledhorsestays_would"] = c[97012]; r["ledhorsestays_fixed"] = c[97013]; r["ledhorsestays_errors"] = c[97014]; } // PetWeek.cs
            if (c.Length > 97017) { r["puppybowlsound_would"] = c[97015]; r["puppybowlsound_fixed"] = c[97016]; r["puppybowlsound_errors"] = c[97017]; } // PetWeek.cs
            if (c.Length > 97020) { r["grazefull_would"] = c[97018]; r["grazefull_fixed"] = c[97019]; r["grazefull_errors"] = c[97020]; } // PetWeek.cs
            if (c.Length > 97023) { r["dogfindpickup_would"] = c[97021]; r["dogfindpickup_fixed"] = c[97022]; r["dogfindpickup_errors"] = c[97023]; } // PetWeek.cs
            if (c.Length > 97026) { r["feedpetaway_would"] = c[97024]; r["feedpetaway_fixed"] = c[97025]; r["feedpetaway_errors"] = c[97026]; } // PetWeek.cs
            if (c.Length > 87002) { r["socialorders_would"] = c[87000]; r["socialorders_fixed"] = c[87001]; r["socialorders_errors"] = c[87002]; } // TalkOrders.cs
            if (c.Length > 87005) { r["petjoinstalk_would"] = c[87003]; r["petjoinstalk_fixed"] = c[87004]; r["petjoinstalk_errors"] = c[87005]; } // TalkOrders.cs
            if (c.Length > 87008) { r["hugkeepsgroup_would"] = c[87006]; r["hugkeepsgroup_fixed"] = c[87007]; r["hugkeepsgroup_errors"] = c[87008]; } // TalkOrders.cs
            if (c.Length > 98002) { r["gohomeboat_would"] = c[98000]; r["gohomeboat_fixed"] = c[98001]; r["gohomeboat_errors"] = c[98002]; } // FamilyBoats.cs
            if (c.Length > 98005) { r["boathomereturn_would"] = c[98003]; r["boathomereturn_fixed"] = c[98004]; r["boathomereturn_errors"] = c[98005]; } // FamilyBoats.cs
            if (c.Length > 98008) { r["boathomepark_would"] = c[98006]; r["boathomepark_fixed"] = c[98007]; r["boathomepark_errors"] = c[98008]; } // FamilyBoats.cs
            if (c.Length > 98024) r["boathomepark_nopost"] = c[98024]; // no mooring post after EA's Park: back in the pocket
            if (c.Length > 98011) { r["boatreboard_would"] = c[98009]; r["boatreboard_fixed"] = c[98010]; r["boatreboard_errors"] = c[98011]; } // FamilyBoats.cs
            if (c.Length > 98014) { r["diveboatwait_would"] = c[98012]; r["diveboatwait_fixed"] = c[98013]; r["diveboatwait_errors"] = c[98014]; } // FamilyBoats.cs
            if (c.Length > 98017) { r["boatkidshome_would"] = c[98015]; r["boatkidshome_fixed"] = c[98016]; r["boatkidshome_errors"] = c[98017]; } // FamilyBoats.cs
            if (c.Length > 98020) { r["shorehouseboat_would"] = c[98018]; r["shorehouseboat_fixed"] = c[98019]; r["shorehouseboat_errors"] = c[98020]; } // FamilyBoats.cs
            if (c.Length > 98023) { r["npcboatowner_would"] = c[98021]; r["npcboatowner_fixed"] = c[98022]; r["npcboatowner_errors"] = c[98023]; } // FamilyBoats.cs
            if (c.Length > 83002) { r["babyneedfirst_would"] = c[83000]; r["babyneedfirst_fixed"] = c[83001]; r["babyneedfirst_errors"] = c[83002]; } // BabyNights.cs
            if (c.Length > 83005) { r["babyoneclaim_would"] = c[83003]; r["babyoneclaim_fixed"] = c[83004]; r["babyoneclaim_errors"] = c[83005]; } // BabyNights.cs
            if (c.Length > 83008) { r["babywalkone_would"] = c[83006]; r["babywalkone_fixed"] = c[83007]; r["babywalkone_errors"] = c[83008]; } // BabyNights.cs
            if (c.Length > 83011) { r["backtobed_would"] = c[83009]; r["backtobed_fixed"] = c[83010]; r["backtobed_errors"] = c[83011]; } // BabyNights.cs
            if (c.Length > 86022) { r["ownbedside_would"] = c[86020]; r["ownbedside_fixed"] = c[86021]; r["ownbedside_errors"] = c[86022]; } // OwnBed.cs
            if (c.Length > 86025) { r["otherownerbed_would"] = c[86023]; r["otherownerbed_fixed"] = c[86024]; r["otherownerbed_errors"] = c[86025]; } // OwnBed.cs
            if (c.Length > 86028) { r["borrowbed_would"] = c[86026]; r["borrowbed_fixed"] = c[86027]; r["borrowbed_errors"] = c[86028]; } // OwnBed.cs
            if (c.Length > 86031) { r["lastnightbed_would"] = c[86029]; r["lastnightbed_fixed"] = c[86030]; r["lastnightbed_errors"] = c[86031]; } // OwnBed.cs
            if (c.Length > 88062) { r["booksputaway_would"] = c[88060]; r["booksputaway_fixed"] = c[88061]; r["booksputaway_errors"] = c[88062]; } // BookHabits.cs
            if (c.Length > 88065) { r["bookreturn_would"] = c[88063]; r["bookreturn_fixed"] = c[88064]; r["bookreturn_errors"] = c[88065]; } // BookHabits.cs
            if (c.Length > 88068) { r["readstarted_would"] = c[88066]; r["readstarted_fixed"] = c[88067]; r["readstarted_errors"] = c[88068]; } // BookHabits.cs
            if (c.Length > 88071) { r["readwritten_would"] = c[88069]; r["readwritten_fixed"] = c[88070]; r["readwritten_errors"] = c[88071]; } // BookHabits.cs
            if (c.Length > 91002) { r["infantexitfair_would"] = c[91000]; r["infantexitfair_fixed"] = c[91001]; r["infantexitfair_errors"] = c[91002]; } // ChildCare.cs
            if (c.Length > 91005) { r["letthemsleep_would"] = c[91003]; r["letthemsleep_fixed"] = c[91004]; r["letthemsleep_errors"] = c[91005]; } // ChildCare.cs
            if (c.Length > 91008) { r["servefoodhungry_would"] = c[91006]; r["servefoodhungry_fixed"] = c[91007]; r["servefoodhungry_errors"] = c[91008]; } // ChildCare.cs
            if (c.Length > 91011) { r["cribchoice_would"] = c[91009]; r["cribchoice_fixed"] = c[91010]; r["cribchoice_errors"] = c[91011]; } // ChildCare.cs
            if (c.Length > 91014) { r["toddlerbookgone_would"] = c[91012]; r["toddlerbookgone_fixed"] = c[91013]; r["toddlerbookgone_errors"] = c[91014]; } // ChildCare.cs
            if (c.Length > 91017) { r["nokidsfast_would"] = c[91015]; r["nokidsfast_fixed"] = c[91016]; r["nokidsfast_errors"] = c[91017]; } // ChildCare.cs
            if (c.Length > 91022) { r["floortocrib_would"] = c[91020]; r["floortocrib_fixed"] = c[91021]; r["floortocrib_errors"] = c[91022]; } // ToddlerBed.cs
            if (c.Length > 69002) { r["sculptopppay_would"] = c[69000]; r["sculptopppay_fixed"] = c[69001]; r["sculptopppay_errors"] = c[69002]; } // Sculpture.cs
            if (c.Length > 69005) { r["sculptfinishedkeep_would"] = c[69003]; r["sculptfinishedkeep_fixed"] = c[69004]; r["sculptfinishedkeep_errors"] = c[69005]; } // Sculpture.cs
            if (c.Length > 69008) { r["icemeltkeep_would"] = c[69006]; r["icemeltkeep_fixed"] = c[69007]; r["icemeltkeep_errors"] = c[69008]; } // Sculpture.cs
            if (c.Length > 69011) { r["sculptstuckdone_would"] = c[69009]; r["sculptstuckdone_fixed"] = c[69010]; r["sculptstuckdone_errors"] = c[69011]; } // Sculpture.cs
            if (c.Length > 69014) { r["sculptclockreset_would"] = c[69012]; r["sculptclockreset_fixed"] = c[69013]; r["sculptclockreset_errors"] = c[69014]; } // Sculpture.cs
            if (c.Length > 69017) { r["npcsculptsell_would"] = c[69015]; r["npcsculptsell_fixed"] = c[69016]; r["npcsculptsell_errors"] = c[69017]; } // Sculpture.cs
            if (c.Length > 32204) { r["evremoveskip_would"] = c[32200]; r["evremoveskip_tombed"] = c[32201]; r["evremoveskip_skipped"] = c[32202]; r["evremoveskip_errors"] = c[32203]; r["evremoveskip_loop"] = c[32204]; } // EvRemove.cs
            if (c.Length > 32211) { r["evthrowkeep_would"] = c[32208]; r["evthrowkeep_kept"] = c[32209]; r["evthrowkeep_dropped"] = c[32210]; r["evthrowkeep_errors"] = c[32211]; } // EvRemove.cs
            if (c.Length > 64042) { r["photocollections_would"] = c[64040]; r["photocollections_fixed"] = c[64041]; r["photocollections_errors"] = c[64042]; } // PhotoFixes.cs
            if (c.Length > 64045) { r["phototripcount_would"] = c[64043]; r["phototripcount_fixed"] = c[64044]; r["phototripcount_errors"] = c[64045]; } // PhotoFixes.cs
            if (c.Length > 64048) { r["photoworldname_would"] = c[64046]; r["photoworldname_fixed"] = c[64047]; r["photoworldname_errors"] = c[64048]; } // PhotoFixes.cs
            if (c.Length > 64051) { r["photosubjectgone_would"] = c[64049]; r["photosubjectgone_fixed"] = c[64050]; r["photosubjectgone_errors"] = c[64051]; } // PhotoFixes.cs
            if (c.Length > 64054) { r["photoscorestuck_would"] = c[64052]; r["photoscorestuck_fixed"] = c[64053]; r["photoscorestuck_errors"] = c[64054]; } // PhotoFixes.cs
            if (c.Length > 64057) { r["photorawscore_would"] = c[64055]; r["photorawscore_fixed"] = c[64056]; r["photorawscore_errors"] = c[64057]; } // PhotoFixes.cs
            if (c.Length > 64060) { r["phototellnow_would"] = c[64058]; r["phototellnow_fixed"] = c[64059]; r["phototellnow_errors"] = c[64060]; } // PhotoFixes.cs
            if (c.Length > 64063) { r["photoand_would"] = c[64061]; r["photoand_fixed"] = c[64062]; r["photoand_errors"] = c[64063]; } // PhotoFixes.cs
            if (c.Length > 64066) { r["photofastscore_would"] = c[64064]; r["photofastscore_fixed"] = c[64065]; r["photofastscore_errors"] = c[64066]; } // PhotoFixes.cs
            if (c.Length > 73152) { r["proprietorjuice_would"] = c[73150]; r["proprietorjuice_fixed"] = c[73151]; r["proprietorjuice_errors"] = c[73152]; } // ShowFest.cs
            if (c.Length > 73155) { r["grouptickets_would"] = c[73153]; r["grouptickets_fixed"] = c[73154]; r["grouptickets_errors"] = c[73155]; } // ShowFest.cs
            if (c.Length > 73158) { r["simfestcrowd_would"] = c[73156]; r["simfestcrowd_fixed"] = c[73157]; r["simfestcrowd_errors"] = c[73158]; } // ShowFest.cs
            if (c.Length > 73161) { r["performerjobs_would"] = c[73159]; r["performerjobs_fixed"] = c[73160]; r["performerjobs_errors"] = c[73161]; } // ShowFest.cs
            if (c.Length > 73122) { r["stageabort_would"] = c[73120]; r["stageabort_fixed"] = c[73121]; r["stageabort_errors"] = c[73122]; } // StageState.cs
            if (c.Length > 73125) { r["djshowmusic_would"] = c[73123]; r["djshowmusic_fixed"] = c[73124]; r["djshowmusic_errors"] = c[73125]; } // StageState.cs
            if (c.Length > 73128) { r["stagelightrandom_would"] = c[73126]; r["stagelightrandom_fixed"] = c[73127]; r["stagelightrandom_errors"] = c[73128]; } // StageState.cs
            if (c.Length > 73131) { r["stagelayoutedit_would"] = c[73129]; r["stagelayoutedit_fixed"] = c[73130]; r["stagelayoutedit_errors"] = c[73131]; } // StageState.cs
            if (c.Length > 73134) { r["stageindoorroute_would"] = c[73132]; r["stageindoorroute_fixed"] = c[73133]; r["stageindoorroute_errors"] = c[73134]; } // StageState.cs
            if (c.Length > 73137) { r["stagepropsback_would"] = c[73135]; r["stagepropsback_fixed"] = c[73136]; r["stagepropsback_errors"] = c[73137]; } // StageState.cs
            if (c.Length > 73140) { r["houselights_would"] = c[73138]; r["houselights_fixed"] = c[73139]; r["houselights_errors"] = c[73140]; } // StageState.cs
            if (c.Length > 73092) { r["crowdsong_would"] = c[73090]; r["crowdsong_fixed"] = c[73091]; r["crowdsong_errors"] = c[73092]; } // ShowCrowd.cs
            if (c.Length > 73095) { r["crowdmime_would"] = c[73093]; r["crowdmime_fixed"] = c[73094]; r["crowdmime_errors"] = c[73095]; } // ShowCrowd.cs
            if (c.Length > 73098) { r["levitatemeter_would"] = c[73096]; r["levitatemeter_fixed"] = c[73097]; r["levitatemeter_errors"] = c[73098]; } // ShowCrowd.cs
            if (c.Length > 73101) { r["heckleonce_would"] = c[73099]; r["heckleonce_fixed"] = c[73100]; r["heckleonce_errors"] = c[73101]; } // ShowCrowd.cs
            if (c.Length > 73104) { r["singerguitar_would"] = c[73102]; r["singerguitar_fixed"] = c[73103]; r["singerguitar_errors"] = c[73104]; } // ShowCrowd.cs
            if (c.Length > 73107) { r["singagramkids_would"] = c[73105]; r["singagramkids_fixed"] = c[73106]; r["singagramkids_errors"] = c[73107]; } // ShowCrowd.cs
            if (c.Length > 73110) { r["tipsjig_would"] = c[73108]; r["tipsjig_fixed"] = c[73109]; r["tipsjig_errors"] = c[73110]; } // ShowCrowd.cs
            if (c.Length > 73113) { r["showidle_would"] = c[73111]; r["showidle_fixed"] = c[73112]; r["showidle_errors"] = c[73113]; } // ShowCrowd.cs
            if (c.Length > 93002) { r["gigendclean_would"] = c[93000]; r["gigendclean_fixed"] = c[93001]; r["gigendclean_errors"] = c[93002]; } // PerformerDay.cs
            if (c.Length > 93005) { r["giglatestart_would"] = c[93003]; r["giglatestart_fixed"] = c[93004]; r["giglatestart_errors"] = c[93005]; } // PerformerDay.cs
            if (c.Length > 93008) { r["singagramdays_would"] = c[93006]; r["singagramdays_fixed"] = c[93007]; r["singagramdays_errors"] = c[93008]; } // PerformerDay.cs
            if (c.Length > 93011) { r["engagingmeter_would"] = c[93009]; r["engagingmeter_fixed"] = c[93010]; r["engagingmeter_errors"] = c[93011]; } // PerformerDay.cs
            if (c.Length > 93014) { r["crowdwishown_would"] = c[93012]; r["crowdwishown_fixed"] = c[93013]; r["crowdwishown_errors"] = c[93014]; } // PerformerDay.cs
            if (c.Length > 93017) { r["singercarryon_would"] = c[93015]; r["singercarryon_fixed"] = c[93016]; r["singercarryon_errors"] = c[93017]; } // PerformerDay.cs
            if (c.Length > 93020) { r["savedstagego_would"] = c[93018]; r["savedstagego_fixed"] = c[93019]; r["savedstagego_errors"] = c[93020]; } // PerformerDay.cs
            if (c.Length > 73032) { r["steadygigowner_would"] = c[73030]; r["steadygigowner_fixed"] = c[73031]; r["steadygigowner_errors"] = c[73032]; } // ShowGigs.cs
            if (c.Length > 73035) { r["steadygigvenue_would"] = c[73033]; r["steadygigvenue_fixed"] = c[73034]; r["steadygigvenue_errors"] = c[73035]; } // ShowGigs.cs
            if (c.Length > 73038) { r["steadygigday_would"] = c[73036]; r["steadygigday_fixed"] = c[73037]; r["steadygigday_errors"] = c[73038]; } // ShowGigs.cs
            if (c.Length > 73041) { r["steadygigskip_would"] = c[73039]; r["steadygigskip_fixed"] = c[73040]; r["steadygigskip_errors"] = c[73041]; } // ShowGigs.cs
            if (c.Length > 73044) { r["steadygigtime_would"] = c[73042]; r["steadygigtime_fixed"] = c[73043]; r["steadygigtime_errors"] = c[73044]; } // ShowGigs.cs
            if (c.Length > 73047) { r["gigoldalarm_would"] = c[73045]; r["gigoldalarm_fixed"] = c[73046]; r["gigoldalarm_errors"] = c[73047]; } // ShowGigs.cs
            if (c.Length > 73050) { r["stagelayoutown_would"] = c[73048]; r["stagelayoutown_fixed"] = c[73049]; r["stagelayoutown_errors"] = c[73050]; } // ShowGigs.cs
            if (c.Length > 61002) { r["lampkeep_would"] = c[61000]; r["lampkeep_fixed"] = c[61001]; r["lampkeep_errors"] = c[61002]; } // GenieLampFix.cs
            if (c.Length > 61005) { r["itemstatekeep_would"] = c[61003]; r["itemstatekeep_fixed"] = c[61004]; r["itemstatekeep_errors"] = c[61005]; } // GenieLampFix.cs
            if (c.Length > 61008) { r["showlampgift_would"] = c[61006]; r["showlampgift_fixed"] = c[61007]; r["showlampgift_errors"] = c[61008]; } // GenieLampFix.cs
            if (c.Length > 61011) { r["lampquestagain_would"] = c[61009]; r["lampquestagain_fixed"] = c[61010]; r["lampquestagain_errors"] = c[61011]; } // GenieLampFix.cs
            if (c.Length > 61014) { r["raisedeadlist_would"] = c[61012]; r["raisedeadlist_fixed"] = c[61013]; r["raisedeadlist_errors"] = c[61014]; } // GenieLampFix.cs
            if (c.Length > 61017) { r["ltrorder_would"] = c[61015]; r["ltrorder_fixed"] = c[61016]; r["ltrorder_errors"] = c[61017]; } // GenieLampFix.cs
            if (c.Length > 61020) { r["geniefreehome_would"] = c[61018]; r["geniefreehome_fixed"] = c[61019]; r["geniefreehome_errors"] = c[61020]; } // GenieLampFix.cs
            if (c.Length > 72002) { r["gradestuck_would"] = c[72000]; r["gradestuck_fixed"] = c[72001]; r["gradestuck_errors"] = c[72002]; } // TermFixes.cs
            if (c.Length > 72005) { r["techgown_would"] = c[72003]; r["techgown_fixed"] = c[72004]; r["techgown_errors"] = c[72005]; } // TermFixes.cs
            if (c.Length > 72008) { r["latestgown_would"] = c[72006]; r["latestgown_fixed"] = c[72007]; r["latestgown_errors"] = c[72008]; } // TermFixes.cs
            if (c.Length > 72011) { r["gradfinale_would"] = c[72009]; r["gradfinale_fixed"] = c[72010]; r["gradfinale_errors"] = c[72011]; } // TermFixes.cs
            if (c.Length > 72014) { r["gradcleanup_would"] = c[72012]; r["gradcleanup_fixed"] = c[72013]; r["gradcleanup_errors"] = c[72014]; } // TermFixes.cs
            if (c.Length > 72017) { r["degreeage_would"] = c[72015]; r["degreeage_fixed"] = c[72016]; r["degreeage_errors"] = c[72017]; } // TermFixes.cs
            if (c.Length > 116632) { r["classtoolate_would"] = c[116630]; r["classtoolate_fixed"] = c[116631]; r["classtoolate_errors"] = c[116632]; } // TermFixes.cs
            if (c.Length > 72020) { r["examskipped_would"] = c[72018]; r["examskipped_fixed"] = c[72019]; r["examskipped_errors"] = c[72020]; } // TermFixes.cs
            if (c.Length > 116716) { r["petadoptteen_would"] = c[116713]; r["petadoptteen_fixed"] = c[116714]; r["petadoptteen_errors"] = c[116715]; r["petadoptteen_nobody"] = c[116716]; } // PetAdoptTeen.cs
            if (c.Length > 116685) { r["minifridgeline_would"] = c[116683]; r["minifridgeline_fixed"] = c[116684]; r["minifridgeline_errors"] = c[116685]; } // FestLines.cs
            if (c.Length > 116688) { r["deskline_would"] = c[116686]; r["deskline_fixed"] = c[116687]; r["deskline_errors"] = c[116688]; } // FestLines.cs
            if (c.Length > 116694) { r["facepainttrip_would"] = c[116692]; r["facepainttrip_fixed"] = c[116693]; r["facepainttrip_errors"] = c[116694]; } // FestLines.cs
            if (c.Length > 116758) { r["proclaimwait_would"] = c[116756]; r["proclaimwait_fixed"] = c[116757]; r["proclaimwait_errors"] = c[116758]; } // ProclaimFix.cs
            if (c.Length > 116761) { r["proclaimaway_would"] = c[116759]; r["proclaimaway_fixed"] = c[116760]; r["proclaimaway_errors"] = c[116761]; } // ProclaimFix.cs
            if (c.Length > 116764) { r["lecturelisten_would"] = c[116762]; r["lecturelisten_fixed"] = c[116763]; r["lecturelisten_errors"] = c[116764]; } // ProclaimFix.cs
            if (c.Length > 116765) r["proclaimwait_noanswer"] = c[116765]; // ProclaimFix.cs
            if (c.Length > 116908) { r["arcadefx_would"] = c[116906]; r["arcadefx_fixed"] = c[116907]; r["arcadefx_errors"] = c[116908]; } // ArcadeEffectsFix.cs
            if (c.Length > 116911) { r["gumballexact_would"] = c[116909]; r["gumballexact_fixed"] = c[116910]; r["gumballexact_errors"] = c[116911]; } // ArcadeEffectsFix.cs
            if (c.Length > 116914) { r["mummybearname_would"] = c[116912]; r["mummybearname_fixed"] = c[116913]; r["mummybearname_errors"] = c[116914]; } // ArcadeEffectsFix.cs
            if (c.Length > 116917) { r["nanitescreen_would"] = c[116915]; r["nanitescreen_fixed"] = c[116916]; r["nanitescreen_errors"] = c[116917]; } // ArcadeEffectsFix.cs
            if (c.Length > 116920) { r["arcadeseat_would"] = c[116918]; r["arcadeseat_fixed"] = c[116919]; r["arcadeseat_errors"] = c[116920]; } // ArcadeEffectsFix.cs
            if (c.Length > 116815) { r["contestplaces_would"] = c[116813]; r["contestplaces_fixed"] = c[116814]; r["contestplaces_errors"] = c[116815]; } // VenueOrders.cs
            if (c.Length > 116818) { r["bakesalecancel_would"] = c[116816]; r["bakesalecancel_fixed"] = c[116817]; r["bakesalecancel_errors"] = c[116818]; } // VenueOrders.cs
            if (c.Length > 116821) { r["bakesalepoor_would"] = c[116819]; r["bakesalepoor_fixed"] = c[116820]; r["bakesalepoor_errors"] = c[116821]; } // VenueOrders.cs
            if (c.Length > 116938) { r["meteorindoors_would"] = c[116936]; r["meteorindoors_fixed"] = c[116937]; r["meteorindoors_errors"] = c[116938]; } // MeteorZap.cs
            if (c.Length > 116941) { r["meteorwalkaway_would"] = c[116939]; r["meteorwalkaway_fixed"] = c[116940]; r["meteorwalkaway_errors"] = c[116941]; } // MeteorZap.cs
            if (c.Length > 116944) { r["zapwalkfirst_would"] = c[116942]; r["zapwalkfirst_fixed"] = c[116943]; r["zapwalkfirst_errors"] = c[116944]; } // MeteorZap.cs
            if (c.Length > 116947) { r["cloudraystay_would"] = c[116945]; r["cloudraystay_fixed"] = c[116946]; r["cloudraystay_errors"] = c[116947]; } // MeteorZap.cs
            if (c.Length > 116950) { r["surgeryexact_would"] = c[116948]; r["surgeryexact_fixed"] = c[116949]; r["surgeryexact_errors"] = c[116950]; } // MeteorZap.cs
            if (c.Length > 116953) { r["zapself_would"] = c[116951]; r["zapself_fixed"] = c[116952]; r["zapself_errors"] = c[116953]; } // MeteorZap.cs
            if (c.Length > 117028) { r["karaokeskill_would"] = c[117026]; r["karaokeskill_fixed"] = c[117027]; r["karaokeskill_errors"] = c[117028]; } // SingingSkill.cs
            if (c.Length > 117031) { r["duetskill_would"] = c[117029]; r["duetskill_fixed"] = c[117030]; r["duetskill_errors"] = c[117031]; } // SingingSkill.cs
            if (c.Length > 302) r["owstuck_max_select_us"] = c[302]; // overwatchstuckslice: longest stretch at the IsSelectable hook (OverwatchStuck.cs, docs/145 §12)
            if (c.Length > 30242) { r["overtimetone_would"] = c[30240]; r["overtimetone_fixed"] = c[30241]; r["overtimetone_errors"] = c[30242]; } // OvertimeTone.cs
            if (c.Length > 30222) { r["ptopayevent_would"] = c[30220]; r["ptopayevent_fixed"] = c[30221]; r["ptopayevent_errors"] = c[30222]; } // PtoPayEvent.cs
            if (c.Length > 31686) { r["lostfriendorigin_would"] = c[31680]; r["lostfriendorigin_fixed"] = c[31681]; r["lostfriendorigin_errors"] = c[31682]; r["hauntedbothsides_would"] = c[31684]; r["hauntedbothsides_fixed"] = c[31685]; r["hauntedbothsides_errors"] = c[31686]; } // LtrUpdates.cs
            r["unseenboat_log"] = d.GetData("ts3fixes.unseenboat.log"); // docs/248: first refusals per reason
            if (c.Length > 28623) { r["stagechatcooldown_would"] = c[28622]; r["stagechatcooldown_fixed"] = c[28620]; r["stagechatcooldown_fixed_zero"] = c[28621]; r["stagechatcooldown_errors"] = c[28623]; } // StageChatCooldown.cs
            r["unseenboat_ms"] = d.GetData("ts3fixes.unseenboat.ms"); // docs/247 §11.3: boat replan ms per refusal reason (boatreplanlog on)
            r["easpread_log"] = d.GetData("ts3fixes.easpread"); // one line per pass and path (ours / game's), verify censuses
            r["autshadow_reasons"] = d.GetData("ts3fixes.autshadow.reasons"); // A4 aborts per native reason index (row, pos, memo, rng, ... other)
            r["wildflower_log"] = d.GetData("ts3fixes.wildflower"); // one line per fire with wildflowerprobe or wildflowertask on
            r["recent"] = d.GetData("ts3fixes.recent");
            r["moved"] = d.GetData("ts3fixes.moved");
            return r;
        }
    }
}

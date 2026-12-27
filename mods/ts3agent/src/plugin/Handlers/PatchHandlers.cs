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
            string[] names = { "containergiveback", "fireinsurecar", "fireownedlot", "firebravepanic", "firesafe", "orphanroommate", "famappreciate", "heirfamilyinv", "revivedmemories", "marrysurname", "purgeurnhome", "bonfirecold", "firepitjoin", "ghoststoryend", "calljarsfree", "raidback", "newsstoryagent", "newsstorykeep", "tubboombox", "woohoopartnernext", "oppphotocount", "oppstaylateagain", "oppdoubleall", "oppcheapest", "babymachineleft", "mealguestleft", "fleawash", "singedtwin", "magnetroof", "tripgrowwish", "tripgrowpreg", "tripgrowbed", "traitcancel", "fundraiserhost", "massagebackache", "vibrateamused", "prankamused", "snowtogether", "snowhelper", "partychairs", "partybuffstay", "dateownleave", "datehalfresult", "dateageup", "partyswitchlot", "electricianshock", "bonerepair", "troughleak", "botrepaironce", "handyself", "petsaveorphan", "mournghosthome", "ghosthomeback", "traitlearned", "orderedmoodends", "wornjokes", "friendicon", "daylecture", "badtalkreact", "childleavestalk", "ridehomeveh", "teenjobcarpool", "schoolbusskip", "motodeathpark", "motoresetstay", "motospacekeep", "motosnow", "dancegainstop", "drillgnome", "occultmotivelock", "graaiinsdummy", "graaiinssweep", "fullmoonresume", "moonendclean", "zombiepickfit", "zombiebiteagain", "zombiedeathsocials", "optionsweatherkeep", "moonlockapply", "moontooltip", "innerbeautyabort", "skivviestest", "pollenpunch", "wingshapeinherit", "hoveralarmonce", "wingswhilehidden", "traplaughlot", "innerbeautyonceapply", "innerbeautyrepair", "felicityloadalarm", "buffloadalarm", "moonbuffsunrise", "giftreceiver", "fairytaglink", "tagjigleak", "tutorjigleak", "tutorjigspot", "wandattemptkeep", "dueltopic", "fireplacewand", "favwandkeep", "beanluck", "joinboatlot", "resvehdead", "ghostspawnresurrect", "ghostspawncaptest", "ghostageupgrave", "resurrectevent", "computerteardown", "bubblebarstop", "digsitecleanup", "catpresentlot", "spoilnever", "fridgemultnohome", "groupieclear", "treehousetrait", "pregreveal", "rhtrybaby", "renopurchaseflush", "forecastjump", "hiddenroomambience", "ghostjobload", "inserttraitorder", "transformbakeonce", "autoskilldesire", "carryboostexit", "carryboostonce", "oppcalltime", "physedsports", "takeallrefused", "skillgainmult", "reactimmediate", "neatimmediate", "snorkelshellcount", "seedidrestack", "rolekillrelisten", "meteortimer", "lifeguardrelist", "buffloadlisten", "boatskireboard", "beeattackstale", "beeattackstalehh", "petsavechess", "boobytrapsnitch", "boobytrapsnitchhh", "traitweights", "savestaleflag", "performernoshow", "performernoshowhh", "ghosthunterscan", "ghosthunterscanhh", "giganorphan", "giganorphanhh", "problemchildclear", "problemchildclearhh", "springdancemail", "springdancemailhh", "oppshareditems", "oppshareditemshh", "fairygiftweights", "fairygiftweightshh", "fairypartymood", "fairypartymoodhh", "rhtypeindex", "simulonvload", "cuddledollload", "cuddledollloadhh", "foodtruckdrive", "foodtruckbusy", "foodtruckplate", "futuretub", "holoforum", "teddyauto", "spellwaitcap", "spelltips", "fireblastbake", "celebpickfilter", "scubalotskip", "tombfogskip", "contemplateroom", "contemplateroomhh", "foreigndead", "regrolenull", "ufoabductlot", "ufocrowdonce", "witchspellgate", "haswandfast", "magicideal", "artsoldnull", "chasevoxname", "strayemptypick", "spoilwarncache", "giftexistfast", "pregmoodunsub", "moodferalgate", "moodlerpgate", "plumbbobfade", "motivetrigflip", "aclothome", "rakedeadpos", "partyinviteeset", "phonelistfast", "randomcallrecheck", "piecachefacts", "shortnameguard", "socialtipreset", "homecountmemo", "caregivermonitorlazy", "bcastorder", "lonerroom", "desireslope", "scorethrowkeep", "oppupdatefast", "oppsuppresscards", "careertransfergate", "lotscanorder", "evindex", "harpcomp", "shellbottle", "toweloutdoors", "steadygignull", "seashellfade", "panicdrowntimer", "npcpartystatic", "leftoversoonest", "fishfeeder", "firewalkskill", "discskillthrow", "cooldownquit", "botcopyrules", "decorroomsize", "punisherbot", "dishbcastend", "musicboxreset", "boatsamenull", "daycaresitnull", "designercookmetric", "spellchance", "spellchancehh", "savestackmap", "statuearrowquit", "savestackdump", "stucktaskflag", "watchdogbusydefer", "minirelset", "nearestlotlazy", "safespotnospot", "actdelay", "spotwaitattr", "sinkfree", "sinkfreehh", "sinkfreelog", "snackbowlfunds", "readwalk", "petloverdraw", "culturedraw", "wishtravellist", "petfoodtest", "fairyauraoverlap", "hydrophobicroll", "wishtreeguard", "antitvorder", "readwalklog", "doorseat", "doorseathh", "seatreach", "seatreachhh", "svcadultpet", "gohomespot2", "townmatch", "townjobs", "lostfriendorigin", "hauntedbothsides", "overtimetone", "ptopayevent", "cleanupwasher", "canmakefacts", "dishnoiseactor", "spbedfit", "sproommatecap", "spjobya", "spprotectflags", "gossippets", "seatsnaphh", "seatsnap", "nextplan", "nextplanhh", "nextplanlog", "standwaitsocial", "standwaitsocialhh", "partnerpull", "partnerpullhh", "partnerpulllog", "queuewake", "queuewakelog", "privacyroom", "bathroomwait", "facilityplan", "facilityplanhh", "facilityplanlog", "facilityquick", "facilityquickhh", "facilitychain", "facilitychainhh", "showerpeeplan", "showerpeeplanhh", "showerdirty", "fridgeff", "fridgeffunseen", "fridgefflog", "fridgeshare", "fridgesharehh", "fridgesharelog", "familybath", "familybathhh", "familybathlog", "cloudedborn", "cloudedcatchup", "unloaddesim", "cloudedcreatedetect", "cloudedcensus", "fridgeline", "fridgelinehh", "fridgelinefill", "lineswitch", "lineswitchhh", "lineswitchlog", "pairsnaplog", "woohoosnap", "woohoosnaphh", "pairsnap", "pairsnaphh", "woohoosnaplog", "clipwait", "clipwaithh", "clipwaitlog", "petrelax", "petrelaxhh", "petrelaxlog", "fglinbound", "fglinboundhh", "doorshare", "jobyieldroad", "jobyieldroadow", "jobyieldspawn", "jobyieldfp", "jobyieldready", "boattaximemo", "unseenoutfitdefer", "detailprioexact", "buyiconleak", "casrowleak", "compositorleak", "genealogycycle", "spouseunlink", "relremovesafe", "familyinvghost", "sellcursorleak", "attractionalarm", "uncleguard", "mooddrift", "dnpdisposelistener", "seasondup", "dreamrootorphan", "blogorphan", "dnpupdateguard", "buycellrecycle", "buyclearrecycle", "buygridsweep", "moodpending", "joyridecostume", "alarmkilllog", "synctime", "socialfinish", "socialreceivefail", "petfireplan", "splashroof", "shuffleboardbcast", "cookclicklistener", "viproomrefresh", "courselistener", "observatorymsg", "bubblepipeguard", "etderefdiag", "awardkeep", "ceremonyspot", "eventcrowdring", "eventrouteretry", "simfestkeep", "weddingarchkeep", "hsgradkeep", "unigradkeep", "bsrefund", "comboprotest", "combovenue", "combosituation", "combojob", "comboprotestlot", "comboopp", "hiddenroomnpc", "hiddenroomspawn", "aptleave", "partyoutcome", "partymotive", "filtergridleak", "compositorghost", "caspuckevents", "famcursorleak", "casexitsweep", "seasonlistener", "casfiltergrid", "vehparkreserve", "vehgetinleak", "vehseatdestroy", "vehfrankentaxi", "vehprotestcar", "watchdogasync", "watchdogasyncshadow", "watchdoglockskip", "dancefloorlistguard", "boatparkgone", "boatgetoutdiag", "boatgetoutguard", "swapinvokediag", "alarmtime", "boatreplanlog", "owresettime", "compactionfail", "ageupswap", "gohome", "rabbithole", "visit", "visitlot", "gotolot", "gotocommunity", "broadcast", "virtualhome", "failreplan", "watchdog", "watchdogidle", "backoff", "stations", "spotspread", "savecleanup", "overwatchstuck", "asyncreplanforeign", "portaladaptorleak", "casgrid", "casmemo", "spatialcache", "routablecache", "stuckcheckbusy", "stuckcheckasync", "safespotcap", "farthestsorted", "indoorcap", "fastreftable", "cachedreflection", "motivebar", "buffgrid", "namecache", "detailprio", "detailprioverify", "hoursmemo", "hoursmemoverify", "venuememo", "venuememoverify", "caneearly", "tooltipthrottle", "safespotreuse", "safespotreuseverify", "wildflowerprobe", "wildflowertask", "doormirror", "autshadow", "autshadowverify", "autledger", "replandefer", "replanspread", "unseenenv", "unseenmotives", "unseenbroadcast", "unseenprobe", "unseencost", "unseencars", "overwatchspread", "overwatchchain", "overwatchspreadverify", "overwatchspreadfakeupstream", "errortrapspread", "errortrapspreaddiag", "errortrapspreadverify", "errortrapspreadfakeupstream", "easpreadlots", "easpreadlotsverify", "easpreadpets", "easpreaddecay", "easpreaddecayverify", "routesrc", "legreplanskip", "bouncerskip", "idlememo", "stuckchecknear", "failrepeat", "jobyield", "drivertaskasync", "stuckcheckown", "overwatchstuckslice", "seasonmarkercache", "safespotyield", "disposespread", "overwatchstucknotice", "preplancb", "owprobeplans", "stuckcheckcap", "unseenfbstuck", "unseenfbplan", "unseenfbteleport", "unseenfbsites", "unseenfbpre", "unseenfbarrive", "unseenfbleave", "unseenfbtrip", "unseenfbgohere", "modquitguard", "unseenfbtriphold", "unseenfbloopdet", "unseenfbloopbreak", "unseenfbfinish", "unseenroute", "posturepopcycle", "seasonimposter", "seasonimpostercold", "preferredservice", "socialworkeronlot", "eanullguards", "showstagethrowables", "firepitchair", "ageupkeepoutfits", "outfitwaitpoll", "bakesaleseller", "deadrefguards", "deadrefsweep", "savecleanupaggressive", "autoffenv", "autoffbcast", "autoffdry", "vacexport", "vacstoreguard", "vacreturnskip", "vacteendelete", "vacexitreturn", "vaclistenernull", "vacimportfix", "wakeprobe", "wakepark", "wakepoll", "autoffenvapply", "autoffbcastapply", "autoffnoref", "autofftick", "autofft2", "autofft2ic", "autofflot", "autt2inuse", "autt2fire", "autt2dragwarm", "autt2drag", "autt2cache", "autt2tuning", "autt2lod", "autlive", "autliveguard", "autunseenpace", "autlivelate", "autunseen", "autunseencmp", "autunseenrh", "autseengame", "autunseenpacecredit", "uniformbackup", "menumaven", "nullservice", "rabbitholedoor", "photosession", "eggspot", "graduationtable", "jazzparam", "buffupdate", "carnoroute", "convturn", "npcdriverpool", "bookcarry", "bookhand", "bookhanddiag", "routefaillog", "ageupabort", "unseenposcache", "unseentablecopy", "rewardgiver", "datingprofile", "leavejobdispose", "invnotyet", "metricskillmissing", "fireworksfizzle", "petpoolorphan", "reltablesapart", "asyncjigsync", "unseenpark", "unseenboat", "unseenboatstart", "goalhhexempt", "errortrapsims", "celebritydeadsim", "seasonsdeadsim", "ghostreactdeadsim", "casuihandlers", "errortraplookup", "errortrapctl", "dreamnodedeadsim", "overwatchdeadsim", "simrefsdeadsim", "outfitwaitsaved", "deadsimcount", "deadsimhollow", "dnpsubjectcache", "hudunsub", "mapviewkeep", "tinyuieventreg", "customctlsweep", "exitcbsweep", "dnppetkeys", "dnpobjkeys", "dancefloorlistdiag", "autt2l0", "autt2lcov", "autt2cewarm", "autt2frontdoor", "autt2suite", "autt2callpet", "minihomelot", "buffstate", "storeworldevents", "deadrefcooking", "deadrefconvo", "takeariskguard", "permamemo", "permamemoverify", "buffremovenoop", "catnamecache", "catnamecacheverify", "autroommemo", "autroommemoverify", "autslicetime", "invcache", "invcacheverify", "autlivelod", "autlivetune", "autliveseen", "autliveseendry", "spawncapcount", "spawncapprobe", "routelen", "vaclistenerpad", "birthroute", "putdownplace", "bowlinglane", "geniebanish", "spacesimpartner", "bandjam", "statueline", "cleanflag", "birdtvnull", "gohomewalk", "photoboothfunds", "shelllighting", "bonfirespice", "djcleanup", "vampirehuntglow", "hottubwoohoofx", "bribeguard", "oppdeadlisteners", "daycarequit", "privateeyecase", "weddingcancel", "ghostspawnargs", "moveinpartner", "reaperflow", "serviceleave", "visitgreetalarm", "fieldtripadult", "autonomyfailblock", "visittoolate", "spoonreset", "homeworkhelp", "grouptalkstale", "convmerge", "portraitpose", "picniccamera", "upgradefailalarm", "repairtimecache", "burglaridle", "gigwaitleave", "sculptpose", "trainboost", "eatoutsidecount", "autoffunseen", "zdemptyout", "zdemptyoutverify", "decaymemo", "decaymemoverify", "burnttilefloor", "hhsearchprobe", "envlistmemo", "bcposdry", "envlistmemoapply", "envlistmemoverify", "envlistmemoexact", "envscancost", "agingalarmcancel", "alarmzeroperiod", "asyncreplan", "asyncroute", "autonomyinuseblock", "autt2local", "awkwardscience", "backpacklotleak", "barputdownwait", "bathcleanup", "bathsituationfx", "birthdayagerecord", "boardingschoolmoney", "boatstaleswimmer", "bouncerrole", "bubblingspringsreset", "buffremovedelayed", "businessplannerrun", "butlerpayalarm", "cancelposturedef", "carpoolschoolskip", "catchpreyodds", "cattoypickerrel", "celebalarmnull", "chemistryvfx", "chessdefeated", "chestuselist", "chocfountaingeyser", "cleanupvfx", "compositionnull", "computergametype", "coopeggquality", "copyhomeworkfx", "dartboardvfx", "datadiscputback", "daycareliking", "digsiteemptypick", "disposebase", "disposevirtualslot", "distressgate", "dogswimaroundlist", "dogswimslots", "donationbuffchance", "doorgen", "doorlockowner", "doorprivacynull", "dragoncurserun", "dreamcleanup", "eatpostonce", "eatpreycancel", "elevatorkitten", "elevatorresetriders", "elevatorridertimeout", "elevatorsavedlog", "equestriantrophyname", "eventcost", "facialidleweight", "fallenrockcollected", "fearfaintundo", "fightbroadcastend", "firefightercount", "fireplaceherb", "floorswitchuselist", "flowersinuse", "foodtraygrill", "fragmentreconstruct", "freshclothingresume", "fridgetestnull", "frolicexit", "futuredescendantsize0", "fvstandskillcurve", "gigmaster", "gm6trace", "gohereboatlist", "goodbyepure", "guitargnomeboost", "handsetreset", "harvesterunripe", "harvestextras", "harvestregion", "hauntedgnomeinv", "hayscattertime", "haystackvfx", "heartbrokenbcast", "hhcleanupdup", "holidaylights", "homeworkskillbonus", "horseranchchallenge", "hottubseatposture", "houdinignomeleak", "hovertraintest", "hypnotrickrelease", "igloolookats", "initstacktrace", "innerbeautyonce", "intmultiple", "jogterrain", "junglegymexitqueue", "kegbreakage", "labobjectpush", "leafburnfail", "leaveconvnull", "lifeguardquit", "lifeguardsurvey", "lightcustom", "lightningweights", "lookatcopy", "lotmgrcallbacks", "lotprune", "lottotooltip", "loyaldoglay", "ltrhistorybits", "maildogchaser", "maptagtaskalive", "megaphonerun", "meltalarm", "moodidleflavor", "moodtankreset", "moondiallistener", "moonriselistener", "mopunreachable", "motivemultonce", "mountfishcost", "newcartest", "newspaperdef", "nocommercialcar", "npcbusypartner", "nullsituation", "oppcategoryprotect", "oppchainworld", "oppfailcharge", "outerwearautoloop", "outerwearrestore", "outfitwaitend", "ovenmenunull", "partylotlistener", "petdreamtimer", "petdroolvfx", "petharvestvfx", "petpoolghost", "petpuddletile", "petwakebed", "photofunds", "photosubjectstars", "picnicants", "plantdormantflip", "plantdormanttime", "rinkexit", "surfline", "plantroofshelter", "playpentalkcast", "pokerdeadplayer", "pondclearscan", "prankditchempty", "privacyothers", "protestexit", "putdowninuse", "putdownplaced", "putdownsurfaceuse", "queueproximity", "rainsheltercheap", "reactioncopy", "reactiongrumpy", "repairmanskill", "resetinusefree", "residentspawnslot", "rhexitunseen", "rolenullguard", "roleunprotect", "romancecooldown", "roulettehackreset", "roundupreturn", "rubbleuselist", "rummagebcast", "safespotpool", "sandwichalarm", "saunatubclear", "savedstacks", "scavengernolot", "sciencefxstop", "serviceassignexit", "serviceshowalarm", "shelldoorsummon", "shoodef", "showstagefxend", "shroomslots", "simdisposelink", "slavewakereason", "slotmachinedefs", "snublistener", "soakedpetselfreact", "soakedstat", "socialnoeffect", "spawnerskip", "spbucketindex", "spclonedict", "spcollectnull", "spcreatemovein", "speedlockowner", "speedrecalclock", "speedskiplevel", "speedskipnoactor", "spellbooksummonload", "spelltargetend", "spjobatwork", "splotdensity", "splotlookup", "spoccultpick", "spoilbroadcast", "spoonslavechecks", "spotcheck", "sppensionprompt", "sprecheck", "sprelcount", "sproommatejob", "stairwaitend", "stairwaitendhh", "starlightreset", "stereoupgrade", "streetartmasterboost", "suatgradebonus", "subroutefail", "swiperestore", "tagbagsurfaceleak", "tagunseen", "talkoccupationchance", "teenpartybreakup", "teleportcommunitylot", "tempforecast", "timeportalvfx", "tipsnpcend", "tpaptgoal", "tpdoorrights", "trainsimgone", "traiticondislike", "treewishingwell", "tricksocials", "tutorballoonalarm", "tvdisclistener", "tvsyncalarm", "tvwatchskill", "twinbellyshape", "unicornspawnfail", "uselistprune", "vacationalarms", "vampirefruitsnack", "vehiclefxhelper", "vhomewalk", "virtualhomeshare", "virtualmoveindup", "visitlisteners", "voodoofairyfadein", "wardrobewandvfx", "weathermanagerthrow", "weatherstonelistener", "weatherstonerelisten", "weddingcleanup", "weddinglistener", "wellstealcooldown", "werewolffind", "wildhorselot", "fireactivejob", "firegreet", "firetrapcount", "birthdayagers", "sneakoutlistener", "promcarpool", "curfewalarm", "trickortreatalarm", "snowfightjoinwait", "hauntedumbrella", "permazombiemoon", "steadygigmiss", "npcshowstuck", "gigpullaudience", "lunacysocials", "fairyauratimer", "npcseasonalparty", "professorterm", "protestlastday", "seasickpaused", "resortweddingalarm", "plumbotfacelistener", "efficientchip", "sentiencename", "jetpackflyingbuff", "horsetraitscore", "wildhorsegender", "littercap", "phoneloadreset", "phonecallschedule", "phonecallrearm", "woohootywait", "invitecallreply", "gradvisitors", "resumetns", "unitravelflag", "returnhomealarms", "phonefixup", "phonegive", "wildherdmother", "splitpartner", "movingflag", "sandscoins", "tombmusic", "artsellnoartist", "royaltyorphan", "promoteshift", "gotoworkstale", "swapdelegates", "plantalarmrepair", "socialreplanlog", "barorderlog", "petputdownwait", "puddlereach", "routecauselog", "scarepriority", "groupchatpriority", "trashpileimport", "catgymwatch", "badsecretkey", "traitlistenerremove", "portasknohome", "lecturebroadcaster", "residentspawnwalk", "midlifewishsave", "betrayednullsim", "topictestnull", "opptrackerrelisten", "traitremovenull", "homeworkcopyold", "laundrymoodeach", "partycleanupnull", "safelocunhide", "midlifeuiending", "nemesisnoromance", "displaycasereset", "mermaidsharknull", "jetpackflyherecleanup", "naniteroutefail", "springdanceclear", "nectarcopylevel10", "harvesteatvfx", "buffetemptypick", "krakenfriendsailor", "mummycursetrait", "bullridercleanup", "broomtipperformer", "balancingballcareer", "elvisgnomeguard", "elvisgnomecap", "gourmetpetrecipe", "chipfamilycrystal", "chipcomponentorphan", "chipanycount", "nanitemerge", "consignmentlastday", "bartendinghourlypay", "influencefollowerbonus", "broomarenachoice", "fortunetellerscamodds", "consignmentskillcurve", "consignmentstockleak", "herbqualityfloor", "snackbowlslobvfx", "worldpondskatetest", "pingpongopponent", "mermaiddehydratelook", "meteormagnetorphan", "daycarelatealarm", "boxofmysterywoohoo", "bodysculptorweight", "nectarconsignvalue", "straygnometns", "fireworkswatchlate", "rolenullpurge", "fightstaycap", "errortraploop", "loopidlebridge", "enumcmpnobox", "alarmcmpnobox", "autlastsearch", "callcensus", "spotasync", "spotbusydefer", "spotcut", "swslots", "autmetarows", "buffremovemerge", "lifeeventidfirst", "buffsrcempty", "buffpausedtimeout", "mooddriftnoalloc", "stuckwatchscan", "unseenloopskip", "unseenloopskip_offscreen", "pushwaitskip", "playerfirst", "zoomtier", "routefailprobe", "rhentryrelax", "rhentryrelaxnear", "routableasync", "bouncerplace", "stcsocials", "stcsocialscheck", "spotedgememo", "tspawninvdup", "sarcmummynpc", "ufplansplit", "unseenservice_offscreen", "unseenservicewait", "unseenservice", "visitcar", "visitwalkfinish", "timeralarmleak", "wishfeedbackkeep", "wishsubjectgone", "wishpromisedretest", "wishkillremove", "wishcompletefirst", "wishupdatelost", "socialworkerpromise", "dormantprobe", "motivebuf", "motivebufcheck", "buffbufcheck", "unseenpianist", "unseenmusicwatch", "unseenjam", "unseenshow", "boatroutenull", "outfitmissing", "ageupdupinst", "overwatchresetgone", "motivesnohousehold", "overwatchrelretry", "fightorphanwait", "poolnolane", "autonomyfailcooldown", "venuepicktime", "venuepickfast", "boatroamcap", "houseboatgangwayrescue", "houseboatlegmemo", "safespotdedupe", "rabbitholedirect", "rhoutside", "unseenlanesnap", "unseenlegsnap", "stagedarrival", "icecreamdirect", "nearvenue", "unseenoutfitnospin", "visitarrive", "visitonlot", "gohomeshell", "unseentraffic", "npccarexit", "spawnfix", "spawnoffworld", "festivalhidden", "bouncermemo", "frontstageowner", "careerskillnull", "stuckhbskip", "turnjigskip", "unseenrelax", "iafailmemo", "safespotplanyield", "unseenfbghost", "unseenfbnosync", "unseenhouseboatview", "boattrip", "boatplace", "retryscope", "boatlandstuck", "commodmapfast", "commodmapshadow", "ladderfootshoo", "ladderfootshoohh", "fireleftover", "aptgasleak", "aptpossess", "firedoorkeep", "horseshoesolo", "burglarapt", "firenre", "firecount", "blanktns", "sharelanes", "sharelaneshh", "laddershare", "laddersharehh", "spiralshare", "spiralsharehh", "simpass", "simpasshh", "angleentry", "angleentryhh", "lanewaitlog", "standwaitfix", "standwaitfixhh", "standwaitlog", "blockeduse", "blockedusehh", "makebedboth", "makebedbothhh", "makebedbothlog", "stagechatcooldown", "simbotworld", "deadrefcadence", "viewerpushdelta", "reachuse", "reachusehh", "reachuselog", "linewaitlog", "rhshare", "rhsharehh", "servingshare", "servingsharehh", "showertogether", "showertogetherhh", "showerpee", "showerpeehh", "showersharelog", "viewlenient", "viewlenienthh", "viewlenientlog", "socialreachlog", "unstucklog", "socialreach", "socialreachhh", "unstuck", "unstuckhh", "crowdport", "crowdporthh", "crowdportlog", "petstartleskip", "petlonghome", "wildlotskip", "petarrivepoint", "strayleave", "petlongvisit", "unseenboatland", "unseenboatgenboat", "unseenboatwide", "failreplanboat", "deadrefexact", "deadrefexactverify", "laneaenvlist", "lanealoop", "laneatp", "laneadoorgen", "deadrefdelta", "deadrefslimuse", "deadrefdeltaverify", "deadrefperlot", "deadrefdescrev", "reactoverlay", "reactoverlayhh", "reactoverlaylog", "instprobe", "viewerridehooks", "viewerridehookshadow", "simdescindex", "simdescindexverify", "simresetalarms", "simresetalarmprobe", "farsim", "farsimshadow", "farsimwork", "farsimvenue", "farsimvisit", "farsimdrift", "farhold", "farholdshadow", "farobj", "farobjlight", "farobjshadow", "farobjpulseprobe", "termlenguard", "camsafe", "camsafelog", "alibiwalk", "alibiwalklog", "elevskip", "elevskiphh", "elevskiphhunseen", "elevtriplog", "elevparked", "elevparkedhh", "poolshare", "poolsharehh", "rhskipunseen", "rhskiphhunseen", "lineswitchpc", "bookskipunseen", "bookskiphhunseen", "gymtwin", "servingsharehhunseen", "slidehang", "slidehanghh", "skateoccult", "seatclash", "seatclashhh", "seatclashlog", "seatclasharrive", "mopclaim", "mopclaimhh", "mopclaimlog", "standwaitlocked", "standwaitlockedhh", "caspropagateoutfits", "caspropagateextra", "casdefaultskin", "casoccultlog", "castintreset", "elevatorlightrig", "optionsnoopapply", "barcloseorphan", "venueintensity", "picnicexit", "poolfailmemo", "trashoutsidefallback", "shuffleboardnpccap", "paparazzicooldown", "npcstallend", "objfailmemo", "streetparkinglisten", "socialunlinkend", "dishpilecap", "perfjobmissedlistener", "owelevidle", "fglnonescan", "fglnnearspot", "followerlasttry", "slotretry", "slotretrylog", "stairflow", "stairflowhh", "stairtimelog", "reachcache", "reachcachehh", "reachcachelog", "skateloop", "cleandefer", "cleandeferhh", "cleandeferlog", "followveh", "followvehhh", "roundupgone", "bridgeguard", "owresethidden", "rhexitshare", "rhexitsharehh", "dnpsubjzero", "lwishlog", "rhimportcache", "rhimportcacheverify", "privacyshoo", "privacyshoohh", "privacyshoolog", "castfill", "lanewaitspot", "lanewaitspothh", "cartrip", "cartriplog", "cloudedrecloud", "sandboxtns", "travelcarnew", "playpenflags", "voodoobindwait", "saunawoohoopreg", "lotentrypet", "horselotentry", "watchdogocean", "watchdogfailcap", "boatexitbusy", "sitonsimseat", "snowcatchnosm", "careerbeeper", "chessstage", "castquick", "castcolornow", "wildstuck", "wildstucklog", "petfloor", "petfloorhh", "petfloorlog", "petlock", "petlockhh", "petlocklog", "owidlehome", "balloondepth", "frontdoornull", "frontdoornullhh", "fakemetaseen", "fakemetabackoff", "placeholderunseen", "modsubclass", "standwaitnodest", "standwaitnodesthh", "autqueuehh", "autqueuelog", "alarmquitremove", "outfitwaitsavedcache", "outfitwaitsavedcacheverify", "hourlyspread", "partnerpullidle", "sprinklerbasement", "randposbasement", "sprinklersnowshelter", "stairstop", "stairstophh", "reachuse2", "reachuse2hh", "reachuse2log", "fireclip", "firecliphh", "imageshaasync", "celebwaitreact", "celebwaitreacthh", "autographfan", "autographfanhh", "celebimpress", "celebimpresshh", "hotcallcensus", "safespotnonestop", "safespotradius", "watchdogactors", "horseshoeactors", "carpetfailmemo", "paparazziradius", "carpetfailmemohh", "taxiwarm", "servicewarm", "servicechurnlog", "shorememo", "shorememoverify", "wwagonexit", "burglarreact", "copbreakleave", "timetravelleave", "autonomyfailcooldownhh", "autonomyfailcooldownimm", "routefailflagfix", "elevhold", "elevholdhh", "bathtwin", "bathtwinhh", "lineswitchaio", "tvdisclisten", "tvdisclistenhh", "fryertarget", "fryertargethh", "weatherstonestuck", "weatherstonestuckhh", "fertilitybuff", "fertilitybuffhh", "siteatchair", "siteatchairhh", "napseat", "napseathh", "tileguard", "tileguardhh", "resetcleanuplog", "inusesweep", "inusesweephh", "inusesweeplog", "fglcensus", "fglnmemo", "fglnmemohh", "fglnadjroom", "fglnadjroomhh", "fglnsaneany", "fglnsaneanyhh", "fglsocialmid", "fglsocialmidhh", "fglropfloor", "fglropfloorhh", "beeperend", "beeperendhh", "skipworkstale", "medalarmnull", "showstagerelease", "showstagereleasehh", "npcshowautonomy", "npcshowautonomyhh", "portalask", "portalaskhh", "portalasklog", "boxstallwait", "boxstallwaithh", "flagwait", "flagwaithh", "penwait", "penwaithh", "objfailmemohh", "doorbumpdedup", "sendhomenull", "sendhomenullhh", "npcpopcensus", "instnullguard", "servicesloopguard", "servicerobotnull", "ladderkeep", "ladderkeephh", "spiralkeep", "spiralkeephh", "portalbeamgone", "waterjumpgone", "watchfirefail", "sibstalehh", "linestale", "linestalehh", "linestalelog", "vhomefadewalk", "servicefadewalk", "gnomegrabwalk", "snoopleak", "oldsibhh", "disposebase2", "emptypick2", "emptypick2hh", "gypsyfishpick", "relicregalarm", "crowdendalarm", "bowlcosmicalarm", "alarmteardown2", "alarmteardown2hh", "disposebase3", "beehivealarm", "whackwatchnull", "horsejumploop", "horsejumploophh", "errfirstlog", "stairchain", "stairchainhh", "stairadj", "stairadjhh", "stairobjpass", "stairobjpasshh", "stairreset", "stairresethh", "petidlerearm", "petidletrace", "petidleversion", "petreactionclips", "basementgreet", "basementgreethh", "turnrealwalk", "npcloopexit", "npcstallendlog", "posturecastguard", "posturecastguardhh", "windowreachmemo", "windowreachmemohh", "reachmemofire", "reachmemofirehh", "reachmemodish", "reachmemodishhh", "levelpin", "levelpinhh", "hudselectkeep", "stalelevel", "stalelevelhh", "stalelevellog", "houseboatwait", "houseboatwaitlog", "houseboathelmend", "tendskip", "tendskiphh", "tendclip", "tendcliphh", "fridgeskip", "fridgeskiphh", "bunkmakebed", "bunkmakebedhh", "inventorybuffsweep", "inventorybuffsweephh", "wishlikingempty", "wishfortunebranch", "wishfightwinner", "wishcaninelittle", "wishfashionadvice", "wishgolfrange", "wishlifetimeload", "wishmealsubject", "wishtraitroothh", "wishnurturinghh", "wishpromisedecayhh", "wishgeyserrifthh", "wishlearnskillhh", "wishnolisthh", "wishschoolgatehh", "wishdateroothh", "wishpetgatehh", "wishfullmoonhh", "wishphotosalehh", "reachmore", "reachmorehh", "reachdoor", "reachdoorhh", "reachprop", "reachprophh", "reachplay", "reachplayhh", "socialjigcliphh", "socialjigclip", "frontroomoncehh", "frontroomonce", "doorseatopen", "doorstophh", "doorstop", "preplancbgreet", "readyowndone", "buffgridtick", "buffgridreuse", "policeprank", "policeprankhh", "burglarcriminal", "burglarcriminalhh", "maidactiveonly", "maidactiveonlyhh", "repoarrivesettle", "repoarrivesettlehh", "carpoolreset", "maidbonehildaquit", "fulfilledaxis", "fulfilledaxishh", "zeromoodbuffs", "zeromoodbuffshh", "meditatementalcat", "meditatementalcathh", "singedreact", "singedreacthh", "travelbuffsideeffects", "travelbuffsideeffectshh", "outfitidxsync", "outfitidxsynchh", "jazzparamremap", "owprobespawn", "notraittips", "socialruleties", "socialruletieshh", "socialdesiretarget", "socialdesiretargethh", "consignskillcurve", "consignskillcurvehh", "studybuffbonus", "studybuffbonushh", "geniusiqboost", "geniusiqboosthh", "lunacychance", "lunacychancehh", "forcedtraitroom", "forcedtraitroomhh", "simbotwatergate", "simbotwatergatehh", "hydrophobicwaterplay", "hydrophobicwaterplayhh", "mermaidhydrophobic", "mermaidhydrophobichh", "ltrgainloss", "ltrgainlosshh", "kissmakeupliking", "kissmakeuplikinghh", "petbffactor", "petbffactorhh", "stcdecayoffender", "stcdecayoffenderhh", "contextswitchfun", "contextswitchfunhh", "petbonushuman", "petbonushumanhh", "dislikeschildrenvisit", "dislikeschildrenvisithh", "consignfeedbackscale", "consignfeedbackscalehh", "hecklefailscale", "hecklefailscalehh", "ufogemweights", "ufogemweightshh", "horsethoughtballoon", "horsethoughtballoonhh", "vampiredangeronenter", "vampiredangeronenterhh", "shycountfilter", "shycountfilterhh", "evilfirelaugh", "evilfirelaughhh", "dancetargetexit", "dancetargetexithh", "interviewanims", "interviewanimshh", "mournguard", "mournguardhh", "heartbrokentravel", "heartbrokentravelhh", "saaallgroups", "saaallgroupshh", "akttfix", "akttfixhh", "juicedromance", "juicedromancehh", "frankentopicbot", "frankentopicbothh", "ltwcashcount", "bsltwguard", "bsltwguardhh", "ltwretest", "ltwretesthh", "ltwrecurse", "ltwcountnull", "ltwcareerhighest", "ltwcareerhighesthh", "traitlearnempty", "traitlearnemptyhh", "vampcuretrait", "vampcuretraithh", "curebite", "curebitehh", "zombieflagswap", "zombieflagswaphh", "werewolfvoice", "werewolfvoicehh", "mermaidtimer", "mermaidtimerhh", "zombiegohomehh", "brainfreezechance", "resurrectmarryable", "resurrectmarryablehh", "npcageoccult", "npcageocculthh", "twingenderdraw", "twingenderdrawhh", "lifefruitextend", "lifefruitextendhh", "tripregnancymerge", "tripregnancymergehh", "supervampelder", "supervampelderhh", "petaginground", "petagingroundhh", "lifespantext", "careerclonefresh", "careerclonefreshhh", "reportsalarmkeep", "reportsalarmkeephh", "skillstipendload", "skillstipendloadhh", "xplossbuffs", "xplossbuffshh", "overmaxgoal", "overmaxgoalhh", "embezzleclamp", "embezzleclamphh", "horsethrowrider", "horsethrowriderhh", "horsemountltr", "horsemountltrhh", "horsesleepspot", "horsesleepspothh", "shoostrayroute", "shoostrayroutehh", "littledoggreet", "littledoggreethh", "littledoggrowl", "littledoggrowlhh", "litterboxnausea", "litterboxnauseahh", "feedtreatskittish", "feedtreatskittishhh", "lazyracing", "lazyracinghh", "marrymovefunds", "marrymovefundshh", "movesharegiver", "movesharegiverhh", "inlawmarriedonly", "inlawmarriedonlyhh", "newbornparentltr", "newbornparentltrhh", "paparazzizeroweight", "paparazzizeroweighthh", "marrymovehomevalue", "marrymovehomevaluehh", "marrymoveinventory", "marrymoveinventoryhh", "boardingmovein", "boardingmoveinhh", "automovelotpick", "privatelotcarpool", "privatelotcarpoolhh", "automoveinventory", "automoveinventoryhh", "kickoutofflot", "kickoutofflothh", "movebiokeep", "movebiokeephh", "automovelotpickhh", "movefinish", "movefinishhh", "movereachguard", "movereachguardhh", "moveflagkeep", "moveapplyguard", "npcanimalbigpark", "occultpopdenom", "mausoleumghostguard", "straycap", "kissboothpay", "kissboothpayhh", "lovetesteroccult", "lovetesterocculthh", "giftodds", "giftoddshh", "giftpileempty", "giftpileemptyhh", "snowdayoff", "snowdayoffhh", "snowballhitchance", "snowballhitchancehh", "insideoutsidespam", "insideoutsidespamhh", "vaccinationfill", "funexittest", "funexittesthh", "bedtimeenergydesire", "bedtimeenergydesirehh", "resortpoolhygiene", "resortpoolhygienehh", "decayfreezerestore", "decayfreezerestorehh", "designerfunds", "datenpcask", "datenpcaskhh", "jiltbreakup", "jiltbreakuphh", "dateresult", "dateresulthh", "groupmotiveraise", "groupmotiveraisehh", "ceremonylisten", "ceremonylistenhh", "attractioncallgate", "nemesispartner", "phonedatecooldown", "earlydepcap", "vachomerezone", "tripbillsmerge", "midlifetripmerge", "lasttriptime", "tripcostreset", "dyingtripend", "portalboarding", "traitinheritweight", "traitinheritweighthh", "traitrandomweight", "lovestoswimscuba", "lovestoswimscubahh", "traitrollconflicts", "traitrollconflictshh", "couchpotatojog", "couchpotatojoghh", "hydrophobicpetpuddle", "hydrophobicpetpuddlehh", "foodenhancekeep", "foodenhancekeephh", "menumavenbuff", "menumavenbuffhh", "naturalcooklearn", "naturalcooklearnhh", "vegretchtest", "vegretchtesthh", "foodstandveg", "foodstandveghh", "culinarydiscount", "culinarydiscounthh", "nectarmealstack", "nectarmealstackhh", "restaurantcompanionmeal", "restaurantcompanionmealhh", "butlerfridge", "butlerfridgehh", "favfoodrange", "icecreamveg", "barcrepes", "tofuprep", "venuecostfix", "banananectar", "neverspoil", "barfoodflags", "adultonlytypo", "ingrpickfirst", "ingrpickfirsthh", "registeradultonly", "registeradultonlyhh", "putawaydestroy", "putawaydestroyhh", "agingscan", "startdup", "activeactornull", "hhbabymotive", "fundsnochange", "resortworkermotive", "bartendercount", "pregleaverefill", "friendvisitdecline", "impressdecayonce", "impressdecayoncehh", "ceventstale", "schooloppkeep", "weddingstatecleanup", "celebgatepet", "lettermailnull", "discouragetrait", "hhbirthcap", "unicornalarm", "barbrawlexit", "technophobegame", "broompickusable", "rakepick", "rakepickhh", "houseboatnodest", "farsimoneinst", "farsimt3", "farsimrecord", "farobjlot", "farobjlotshadow", "farobjapply", "farsimring", "farsimplace", "farsimnraas", "farsimt4", "farsimprebuild", "farsimloadbatch", "farsimvisitlive", "farobjfire", "farsimtrace", "farsimreplay" };
            foreach (string n in names)
            {
                if (a.Has(n)) { sw[n] = a.Bool(n, true); Util.SwitchesChanged(); }
                bool on;
                r[n] = sw.TryGetValue(n, out on) ? on : ModOn(n) ?? (n != "siteatchair" && n != "statuearrowquit" && n != "siteatchairhh" && n != "napseat" && n != "napseathh" && n != "tileguard" && n != "tileguardhh" && n != "resetcleanuplog" && n != "inusesweep" && n != "inusesweephh" && n != "inusesweeplog" && n != "boatroamcap" && n != "ladderfootshoo" && n != "ladderfootshoohh" && n != "commodmapfast" && n != "commodmapshadow" && n != "houseboatgangwayrescue" && n != "houseboatlegmemo" && n != "watchdogasyncshadow" && n != "watchdoglockskip" && n != "dancefloorlistdiag" && n != "boatgetoutdiag" && n != "boatgetoutguard" && n != "alarmtime" && n != "boatreplanlog" && n != "owresettime" && n != "autseengame" && n != "autunseenpacecredit" && n != "ageupswap" && n != "savecleanup" && n != "casgrid" && n != "casmemo" && n != "spatialcache" && n != "routablecache" && n != "stuckcheckbusy" && n != "stuckcheckasync" && n != "safespotcap" && n != "farthestsorted" && n != "indoorcap" && n != "unseenoutfitdefer" && n != "petidlerearm" && n != "petidletrace" && n != "petidleversion" && n != "petreactionclips" &&n != "fastreftable" && n != "cachedreflection" && n != "motivebar" && n != "buffgrid" && n != "namecache" && n != "detailprio" && n != "detailprioverify" && n != "hoursmemo" && n != "hoursmemoverify" && n != "venuememo" && n != "venuememoverify" && n != "permamemo" && n != "permamemoverify" && n != "buffremovenoop" && n != "catnamecache" && n != "catnamecacheverify" && n != "autroommemo" && n != "autroommemoverify" && n != "autslicetime" && n != "invcache" && n != "invcacheverify" && n != "caneearly" && n != "tooltipthrottle" && n != "safespotreuse" && n != "safespotreuseverify" && n != "wildflowerprobe" && n != "doormirror" && n != "autshadow" && n != "autshadowverify" && n != "autledger" && n != "replandefer" && n != "replanspread" && n != "unseenenv" && n != "unseenmotives" && n != "unseenbroadcast" && n != "unseenprobe" && n != "unseencost" && n != "unseentablecopy" && n != "unseencars" && n != "unseenpark" && n != "hhsearchprobe" && !n.StartsWith("overwatchspread") && n != "overwatchchain" && !n.StartsWith("errortrapspread") && !n.StartsWith("easpread") && n != "routesrc" && n != "legreplanskip" && n != "bouncerskip" && n != "idlememo" && n != "stuckchecknear" && n != "failrepeat" && n != "jobyield" && n != "drivertaskasync" && n != "stuckcheckown" && n != "overwatchstuckslice" && n != "seasonmarkercache" && n != "safespotyield" && n != "disposespread" && n != "overwatchstucknotice" && n != "owresethidden" && n != "preplancb" && n != "stuckcheckcap" && n != "unseenfbstuck" && n != "unseenfbplan" && n != "unseenfbteleport" && n != "unseenfbsites" && n != "unseenfbpre" && n != "unseenfbarrive" && n != "unseenfbleave" && n != "unseenfbtrip" && n != "unseenfbtriphold" && n != "unseenfbloopdet" && n != "unseenfbloopbreak" && n != "unseenfbfinish" && n != "unseenroute" && n != "posturepopcycle" && n != "seasonimposter" && n != "seasonimpostercold" && n != "preferredservice" && n != "socialworkeronlot" && n != "eanullguards" && n != "showstagethrowables" && n != "firepitchair" && n != "ageupkeepoutfits" && n != "outfitwaitpoll" && n != "bakesaleseller" && n != "deadrefguards" && n != "deadrefsweep" && n != "savecleanupaggressive" && n != "photosession" && n != "eggspot" && n != "graduationtable" && n != "jazzparam" && n != "buffupdate" && n != "carnoroute" && n != "ageupabort" && !n.StartsWith("autoff") && n != "autlive" && n != "autlivelate" && n != "autunseen" && n != "autunseencmp" && n != "unseenboat" && n != "unseenboatstart" && n != "autlivelod" && n != "autlivetune" && n != "autliveseen" && n != "autliveseendry" && !n.StartsWith("vac") && !n.StartsWith("wake") && n != "uniformbackup" && n != "menumaven" && n != "convturn" && n != "npcdriverpool" && n != "bookcarry" && n != "bookhand" && n != "bookhanddiag" && n != "goalhhexempt" && n != "errortrapsims" && n != "celebritydeadsim" && n != "seasonsdeadsim" && n != "ghostreactdeadsim" && n != "casuihandlers" && n != "errortraplookup" && n != "errortrapctl" && n != "dreamnodedeadsim" && n != "overwatchdeadsim" && n != "simrefsdeadsim" && n != "outfitwaitsaved" && n != "deadsimcount" && n != "deadsimhollow" && n != "dnpsubjectcache" && n != "hudunsub" && n != "mapviewkeep" && n != "tinyuieventreg" && n != "customctlsweep" && n != "exitcbsweep" && n != "dnppetkeys" && n != "dnpobjkeys" && n != "spawncapcount" && n != "spawncapprobe" && n != "routelen" && n != "vaclistenerpad" && n != "zdemptyout" && n != "zdemptyoutverify" && n != "decaymemo" && n != "decaymemoverify" && n != "outfitidxsync" && n != "outfitidxsynchh" && n != "jazzparamremap"); // unset = the mod's tuning (all on by default except savecleanup, the CAS grid and the spatial cache)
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
            if (c.Length > 5834) { r["modsubclass_stray_trips"] = c[5820]; r["modsubclass_woohoosnap"] = c[5821]; r["modsubclass_woohoosnap_would"] = c[5822]; r["modsubclass_facilityplan"] = c[5823]; r["modsubclass_facilityplan_would"] = c[5824]; r["modsubclass_deny_sub"] = c[5825]; r["modsubclass_conservative"] = c[5826]; r["modsubclass_sharelanes"] = c[5827]; r["modsubclass_sharelanes_would"] = c[5828]; r["modsubclass_stairflow"] = c[5829]; r["modsubclass_stairflow_would"] = c[5830]; r["modsubclass_service88"] = c[5831]; r["modsubclass_service88_would"] = c[5832]; r["modsubclass_fridgeshare"] = c[5833]; r["modsubclass_fridgeshare_would"] = c[5834]; } // docs/948
            if (c.Length > 32) r["stations_shortcuts"] = c[32]; // station detours skipped
            if (c.Length > 1381) { r["houseboatlegmemo_recorded"] = c[1378]; r["houseboatlegmemo_answered"] = c[1379]; r["houseboatlegmemo_answered_ms"] = c[1380]; r["houseboatlegmemo_exempt"] = c[1381]; } // docs/853 §2
            if (c.Length > 9661) { r["houseboatnodest_nodest_plans"] = c[9654]; r["houseboatnodest_dumps"] = c[9655]; r["houseboatnodest_dumps_houseboat"] = c[9656]; r["houseboatnodest_lot_stale"] = c[9657]; r["houseboatnodest_start_not_routable"] = c[9658]; r["houseboatnodest_goal_not_routable"] = c[9659]; r["houseboatnodest_capped"] = c[9660]; r["houseboatnodest_errors"] = c[9661]; }
            if (c.Length > 1391) { r["houseboatgangwayrescue_marked"] = c[1382]; r["houseboatgangwayrescue_rescued"] = c[1383]; r["houseboatgangwayrescue_refused"] = c[1384]; r["houseboatgangwayrescue_errors"] = c[1385]; r["houseboatgangwayrescue_refused_exempt"] = c[1386]; r["houseboatgangwayrescue_refused_houseboat"] = c[1387]; r["houseboatgangwayrescue_refused_hour"] = c[1388]; r["houseboatgangwayrescue_refused_busy"] = c[1389]; r["houseboatgangwayrescue_refused_lot_far_stale"] = c[1390]; r["houseboatgangwayrescue_refused_nospot"] = c[1391]; } // docs/853 §3
            if (c.Length > 1399) { r["boatroamcap_capped"] = c[1392]; r["boatroamcap_returns_pushed"] = c[1393]; r["boatroamcap_returns_failed"] = c[1394]; r["boatroamcap_exempt"] = c[1395]; r["boatroamcap_errors"] = c[1396]; r["boatroamcap_shore_reached"] = c[1397]; r["boatroamcap_service_logged"] = c[1398]; r["boatroamcap_night_or_motive"] = c[1399]; } // docs/853 §4
            if (c.Length > 14530) { r["resortworkermotive_would"] = c[14530]; r["resortworkermotive_fixed"] = c[13640]; r["resortworkermotive_errors"] = c[13641]; } // ResortWorkerMotive.cs
            if (c.Length > 36) { r["watchdog_home_none"] = c[33]; r["watchdog_home_shell"] = c[34]; r["watchdog_home_house"] = c[35]; r["watchdog_second"] = c[36]; } // watchdog home kinds (none = faded), second resets in a day
            if (c.Length > 39) { r["safespot_hits"] = c[37]; r["safespot_misses"] = c[38]; r["safespot_checks"] = c[39]; } // SafeSpot verdict cache; checks = full route plans run
            if (c.Length > 43) { r["savecleanup_pairs"] = c[40]; r["savecleanup_minisims"] = c[41]; r["savecleanup_runs"] = c[42]; r["savecleanup_skipped"] = c[43]; }
            if (c.Length > 45) { r["overwatch_checks"] = c[44]; r["overwatch_yields"] = c[45]; } // NRaas Stuck Check plans seen / spread to their own tick
            if (c.Length > 51) { r["watchdog_idle_unroutable"] = c[46]; r["watchdog_idle_hidden_room"] = c[47]; r["watchdog_idle_stationary"] = c[48]; r["watchdog_route_fails"] = c[49]; r["watchdog_idle_verdicts"] = c[50]; r["watchdog_route_fail_sims"] = c[51]; } // watchdog idle cases (switch watchdogidle): resets per case, routability verdicts asked, Sims with failing plans tracked
            if (c.Length > 4039) { r["watchdog_ocean_skipped"] = c[4036]; r["watchdog_ocean_seen_off"] = c[4037]; r["watchdog_failcap_refused"] = c[4038]; r["watchdog_failcap_seen_off"] = c[4039]; } // watchdogocean / watchdogfailcap (RouteFixes.cs)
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
            if (c.Length > 5123) { r["castfill_fills"] = c[5120]; r["castfill_tiles"] = c[5121]; r["castfill_yields"] = c[5122]; r["castfill_names_skipped"] = c[5123]; }
            if (c.Length > 7979) { r["fireclip_cases"] = c[7960]; r["fireclip_would"] = c[7961]; r["fireclip_exempt"] = c[7962]; r["fireclip_near_walks"] = c[7963]; r["fireclip_normal_place"] = c[7964]; r["fireclip_clip_room"] = c[7965]; r["fireclip_clip_any"] = c[7966]; r["fireclip_clip_seen"] = c[7967]; r["fireclip_snaps"] = c[7968]; r["fireclip_snaps_faded"] = c[7969]; r["fireclip_gave_up"] = c[7970]; r["fireclip_put_out"] = c[7971]; r["fireclip_errors"] = c[7972]; r["fireclip_stalled"] = c[7973]; r["fireclip_doorway"] = c[7974]; r["fireclip_advances"] = c[7975]; r["fireclip_rooms_cleared"] = c[7976]; r["fireclip_react_repaired"] = c[7977]; r["fireclip_react_would"] = c[7978]; r["fireclip_react_kept"] = c[7979]; if (c.Length > 7982) { r["fireclip_react_flee"] = c[7980]; r["fireclip_react_ring"] = c[7981]; r["fireclip_react_stay"] = c[7982]; } } // fireclip (docs/629)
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
            if (c.Length > 5149) // docs/900 FX-1 far call surface (FarSurface.cs): farSurfParkRefused, farSurfCallbacks and farSurfCbDropped stay 0 in version 1; farSurfErrors must be 0
            {
                r["farSurfAnswered"] = c[5142]; r["farSurfNotAvail"] = c[5143]; r["farSurfParkRefused"] = c[5144]; r["farSurfCallbacks"] = c[5145]; r["farSurfCbDropped"] = c[5146]; r["farSurfWrongThread"] = c[5147]; r["farSurfMismatch"] = c[5148]; r["farSurfErrors"] = c[5149];
            }
            if (c.Length > 4859) // docs/358 §11 (FO-6), FarObj.cs [4840-4859]: parks refused by the named class of the due timer; farobjModelVectorBad must stay 0
            {
                string[] fo6n = { "None", "Plant", "HarvestPlant", "ObjectSpawner", "Wildflower", "PreparedFood", "ServingContainer", "TrashPile", "FishingSpot", "FishTank", "PuddleManager", "Fire", "TreeOfProsperity", "MinorPet" };
                for (int fo6i = 0; fo6i < fo6n.Length; fo6i++) r["farobjBlockBy" + fo6n[fo6i]] = c[4840 + fo6i];
                r["farobjBlockUnread"] = c[4854]; r["farobjModelClasses"] = c[4855]; r["farobjModelVectorBad"] = c[4856];
            }
            if (c.Length > 4865) // docs/343 §9 (FO-5 transport), FarSidecar.cs [4860-4865]: the far sidecar file in ts3native ([Far] Sidecar)
            {
                r["farSidecarOpens"] = c[4860]; r["farSidecarUsed"] = c[4861]; r["farSidecarWritten"] = c[4862]; r["farSidecarNotWritten"] = c[4863];
                r["farSidecarSent"] = c[4864]; r["farSidecarLong"] = c[4865];
            }
            if (c.Length > 5423) // docs/358 §14 (FO-9), FarObjChecks.cs [5420-5423]: exposure tables, read only; farobjExposureBad must stay 0
            {
                string[] fo9n = { "farobjExposureReads", "farobjExposureRows", "farobjExposureLots", "farobjExposureBad" };
                for (int fo9i = 0; fo9i < fo9n.Length; fo9i++) r[fo9n[fo9i]] = c[5420 + fo9i];
            }
            if (c.Length > 5445) // docs/358 §15 (FO-10), FarObjChecks.cs [5440-5445]: own-thread park block, door wake, forced checks; farobjParkedThread and farobjForcedBad must stay 0
            {
                string[] fo10n = { "farobjBlockThread", "farobjThreadObjects", "farobjDoorWake", "farobjParkedThread", "farobjForced", "farobjForcedBad" };
                for (int fo10i = 0; fo10i < fo10n.Length; fo10i++) r[fo10n[fo10i]] = c[5440 + fo10i];
            }
            if (c.Length > 5392) // docs/358 §16 (FO-12), FarTraffic.cs [5380-5392]: wake before the nightly clean-up, X5 vehicles, blocks by kind; farobjVehHhParked, farobjVehGone, farobjTrafficAlarmParked, farobjTrafficErrors must stay 0
            {
                string[] fo12n = { "farobjWakeCleanup", "farobjBlockHhVehicle", "farobjVehHhParked", "farobjVehGone", "farobjVehSeen", "farobjTrafficAlarmParked", "farobjTrafficErrors",
                    "farobjBlockKindOther", "farobjBlockKindPuddle", "farobjBlockKindSnowAngel", "farobjBlockKindSculpture", "farobjBlockKindSeasonKick", "farobjBlockKindVehicle" };
                for (int fo12i = 0; fo12i < fo12n.Length; fo12i++) r[fo12n[fo12i]] = c[5380 + fo12i];
            }
            if (c.Length > 26935) // docs/358 §17 (FO-15), FarWorldLot.cs [26920-26935]: census of AlarmManager.Global, world-lot invariants, lot-less vehicles; farobjWlLate, farobjWlWorldBad, farobjWlErrors must stay 0
            {
                string[] fo15n = { "farobjWlCensus", "farobjWlTimers", "farobjWlNone", "farobjWlSim", "farobjWlLotless", "farobjWlOnLot", "farobjWlOther", "farobjWlLotlessFar",
                    "farobjWlLotlessPerDay", "farobjWlLate", "farobjWlOnLotParked", "farobjWlBroadcasters", "farobjWlWorldBad", "farobjWlRoaming", "farobjWlRoamMoved", "farobjWlErrors" };
                for (int fo15i = 0; fo15i < fo15n.Length; fo15i++) r[fo15n[fo15i]] = c[26920 + fo15i];
            }
            if (c.Length > 4726) // docs/358 §13 (FO-8), FarApply.cs [4722-4726]: replays by class, forced seed; farobjSeedBad must stay 0
            {
                string[] fo8n = { "farobjApplyFood", "farobjApplyDish", "farobjApplyTrash", "farobjSeeded", "farobjSeedBad" };
                for (int fo8i = 0; fo8i < fo8n.Length; fo8i++) r[fo8n[fo8i]] = c[4722 + fo8i];
            }
            if (c.Length > 4879) // docs/358 §12 (FO-7), FarApply.cs [4870-4879]: apply at promote; farobjApplyDiff must stay 0
            {
                string[] fo7n = { "farobjSkipRows", "farobjApplyLots", "farobjReplayed", "farobjRearmed", "farobjBracketRemoved", "farobjGoNearFallback", "farobjApplyDiff", "farobjApplyLeft", "farobjApplyAtFlush", "farobjReaderRefused" };
                for (int fo7i = 0; fo7i < fo7n.Length; fo7i++) r[fo7n[fo7i]] = c[4870 + fo7i];
            }
            if (c.Length > 5349) // docs/358 §18 (FO-11), FarFire.cs [5340-5349]: fire model; fireNearHousehold and farFireSeedBad must stay 0
            {
                string[] fo11n = { "farobjFireSkip", "farobjFireBlock", "farobjFireHhBlock", "fireNearHousehold", "farobjFireLeft", "farobjFireChecks", "farFireSeeded", "farFireSeedBad", "farFireBurns", "farFireErrors" };
                for (int fo11i = 0; fo11i < fo11n.Length; fo11i++) r[fo11n[fo11i]] = c[5340 + fo11i];
            }
            if (c.Length > 5199) // docs/358 §10 (FO-5), FarSidecar.cs [5192-5199]; farobjSaveWhileParked and farSidecarHouseholdRefused must stay 0
            {
                r["farobjFlushLots"] = c[5192]; r["farobjSaveWhileParked"] = c[5193]; r["farSidecarLines"] = c[5194]; r["farSidecarHouseholdRefused"] = c[5195];
                r["farSidecarHistory"] = c[5196]; r["farobjShadowPark"] = c[5197]; r["farobjShadowDiff"] = c[5198]; r["farSidecarBlocks"] = c[5199];
            }
            if (c.Length > 5191) // docs/358 §9 FarParked (FO-4), FarObj.cs [5180-5191]; farobjParkedHousehold, farobjOrphans and farobjLate must stay 0
            {
                r["farobjParkedLots"] = c[5180]; r["farobjParkedHigh"] = c[5181]; r["farobjPark"] = c[5182]; r["farobjPromote"] = c[5183]; r["farobjPromoteDue"] = c[5184]; r["farobjPromoteWrite"] = c[5185];
                r["farobjHhCaughtParked"] = c[5186]; r["farobjParkedHousehold"] = c[5187]; r["farobjOrphans"] = c[5188]; r["farobjLate"] = c[5189]; r["farHoldForeignRelease"] = c[5190]; r["farobjBlock"] = c[5191];
            }
            {
            }
            {
            }
            {
            }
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
            if (c.Length > 5187) { r["farobjlot_applied"] = c[5182]; r["farobjlot_promotes"] = c[5183]; r["farobjlot_parkedhousehold"] = c[5187]; r["farobjlot_errors"] = c[1882]; } // FarObj.cs, #977 FarStackCheck
            if (c.Length > 5198) { r["farobjlotshadow_would"] = c[5197]; r["farobjlotshadow_diff"] = c[5198]; r["farobjlotshadow_errors"] = c[1882]; } // FarSidecar.cs, #977 FarStackCheck
            if (c.Length > 4879) { r["farobjapply_applied"] = c[4871]; r["farobjapply_replayed"] = c[4872]; r["farobjapply_rearmed"] = c[4873]; r["farobjapply_diff"] = c[4876]; r["farobjapply_refused"] = c[4879]; r["farobjapply_errors"] = c[1882]; } // FarApply.cs, #977 FarStackCheck
            if (c.Length > 5349) { r["farobjfire_applied"] = c[5340]; r["farobjfire_kept"] = c[5341]; r["farobjfire_nearhousehold"] = c[5343]; r["farobjfire_errors"] = c[5349]; } // FarFire.cs, #977 FarStackCheck
            if (c.Length > 5177) { r["farsimt3_applied"] = c[5171]; r["farsimt3_holdrefused"] = c[5172]; r["farsimt3_golives"] = c[5175]; r["farsimt3_must0"] = c[5177]; r["farsimt3_errors"] = c[1822]; } // FarSimPark.cs, #977 FarStackCheck
            if (c.Length > 26914) { r["farsimt4_applied"] = c[26901]; r["farsimt4_rebuilds"] = c[26902]; r["farsimt4_refused"] = c[26914]; r["farsimt4_conflicts"] = c[26910]; r["farsimt4_errors"] = c[26912]; } // FarSimT4.cs, #977 FarStackCheck
            if (c.Length > 5309) { r["farsimring_applied"] = c[5301]; r["farsimring_scans"] = c[5300]; r["farsimring_lateonscreen"] = c[5303]; r["farsimring_budgetover"] = c[5304]; r["farsimring_flap"] = c[5309]; } // FarSimRing.cs, #977 FarStackCheck
            if (c.Length > 26772) { r["farsimplace_applied"] = c[5307]; r["farsimplace_refused"] = c[5308]; r["farsimplace_errors"] = c[26772]; } // FarSimRing.cs, #977 FarStackCheck
            if (c.Length > 26770) { r["farsimprebuild_applied"] = c[5450]; r["farsimprebuild_outfits"] = c[5451]; r["farsimprebuild_hit"] = c[5452]; r["farsimprebuild_miss"] = c[5453]; r["farsimprebuild_errors"] = c[26770]; } // FarSimVisit.cs, #977 FarStackCheck
            if (c.Length > 26771) { r["farsimvisitlive_applied"] = c[5459]; r["farsimvisitlive_golives"] = c[5457]; r["farsimvisitlive_held"] = c[5458]; r["farsimvisitlive_refused"] = c[5460]; r["farsimvisitlive_player"] = c[5461]; r["farsimvisitlive_errors"] = c[26771]; } // FarSimVisit.cs, #977 FarStackCheck
            if (c.Length > 5456) { r["farsimloadbatch_applied"] = c[5455]; r["farsimloadbatch_windows"] = c[5454]; r["farsimloadbatch_parkedinwindow"] = c[5456]; } // FarSimVisit.cs, #977 FarStackCheck
            if (c.Length > 4919) { r["farsimnraas_would"] = c[4916]; r["farsimnraas_hhadd"] = c[4911]; r["farsimnraas_hhremove"] = c[4912]; r["farsimnraas_jobjoin"] = c[4913]; r["farsimnraas_jobleave"] = c[4914]; r["farsimnraas_age"] = c[4915]; r["farsimnraas_conflict"] = c[4917]; r["farsimnraas_standdown"] = c[4919]; r["farsimnraas_errors"] = c[4918]; } // FarSimNraas.cs, #977 FarStackCheck
            if (c.Length > 5156) { r["farsimoneinst_would"] = c[5151]; r["farsimoneinst_applied"] = c[5150]; r["farsimoneinst_queue"] = c[5152]; r["farsimoneinst_refused"] = c[5153]; r["farsimoneinst_nowait"] = c[5156]; r["farsimoneinst_errors"] = c[5155]; } // FarInst.cs, #977 FarStackCheck
            if (c.Length > 4806) { r["farsimrecord_applied"] = c[4804]; r["farsimrecord_files"] = c[4805]; r["farsimrecord_stops"] = c[4806]; } // FarSimShadow.cs, #977 FarStackCheck
            if (c.Length > 4815) { r["farsimreplay_applied"] = c[4807]; r["farsimreplay_calls"] = c[4810]; r["farsimreplay_answers"] = c[4811]; r["farsimreplay_none"] = c[4808]; r["farsimreplay_missing"] = c[4812]; r["farsimreplay_errors"] = c[4815]; } // FarSimShadow.cs, #977 FarStackCheck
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
            if (c.Length > 97945) { r["burnttilefloor_fixed_renewed"] = c[97945]; r["burnttilefloor_learned"] = c[1139]; r["burnttilefloor_repeat"] = c[1140]; r["burnttilefloor_errors"] = c[1138]; } // BurntTileFloor.cs (fixes-97945)
            if (c.Length > 4057) { r["frontstageowner_null"] = c[4052]; r["careerskillnull_skipped"] = c[4053]; r["careerskillnull_household"] = c[4054]; r["stuckhbskip_skipped"] = c[4055]; r["turnjigskip_scope"] = c[4056]; r["turnjigskip_skipped"] = c[4057]; } // EaNullGuards.cs, FewerPlans.cs, JobYieldRoad.cs
            if (c.Length > 4082) { r["unseenrelax_relaxed"] = c[4078]; r["unseenrelax_relaxed_failed"] = c[4079]; r["iafailmemo_remembered"] = c[4080]; r["iafailmemo_answered"] = c[4081]; r["iafailmemo_saved_ms"] = c[4082]; } // unseenrelax / iafailmemo (RouteBackoff.cs)
            if (c.Length > 4077) { r["boattrip_placed"] = c[4070]; r["boattrip_start_ok"] = c[4071]; r["boattrip_step_ok"] = c[4072]; r["boattrip_all_failed"] = c[4073]; r["boattrip_leftover"] = c[4074]; r["boatplace_moved"] = c[4075]; r["retryscope_resent"] = c[4076]; r["boatlandstuck_out"] = c[4077]; } // boattrip / boatplace / retryscope / boatlandstuck (BoatTrip.cs, BoatPlace.cs, RetryScope.cs, BoatLandStuck.cs)
            if (c.Length > 1935) { r["picnicexit_exited"] = c[1926]; r["picnicexit_skipped"] = c[1927]; r["poolfailmemo_recorded"] = c[1928]; r["poolfailmemo_refused"] = c[1929]; r["npcloops_exempt"] = c[1934]; r["npcloops_errors"] = c[1935]; } // docs/645 (combo 4070-4079)
            if (c.Length > 1940) { r["trashoutsidefallback_fallbacks"] = c[1936]; r["trashoutsidefallback_put_down"] = c[1937]; r["trashoutsidefallback_refused_picks"] = c[1938]; r["trashoutsidefallback_exempt"] = c[1939]; r["trashoutsidefallback_errors"] = c[1940]; } // docs/646 §2 (combo 4080-4084)
            if (c.Length > 1942) { r["etspread_diag_at"] = c[1941]; r["etspread_diag_passes"] = c[1942]; } // errortrapspreaddiag (ErrorTrapSpread.cs, docs/51 §645)
            if (c.Length > 4093) { r["shuffleboardnpccap_ended"] = c[4090]; r["shuffleboardnpccap_exempt"] = c[4091]; r["shuffleboardnpccap_errors"] = c[4092]; r["shuffleboardnpccap_rejoins_refused"] = c[4093]; } // docs/647
            if (c.Length > 8735) { r["agingscan_no_scan"] = c[8720]; r["agingscan_ea_scan"] = c[8721]; r["agingscan_verify"] = c[8722]; r["agingscan_stale"] = c[8723]; r["agingscan_errors"] = c[8724]; r["startdup_alarms_removed"] = c[8725]; r["startdup_broadcasters_disposed"] = c[8726]; r["startdup_field_repointed"] = c[8727]; r["startdup_errors"] = c[8728]; r["activeactornull_zombie"] = c[8730]; r["activeactornull_death"] = c[8731]; r["activeactornull_fish"] = c[8732]; r["activeactornull_call"] = c[8733]; r["activeactornull_errors"] = c[8734]; r["activeactornull_riders"] = c[8735]; } // docs/746
            if (c.Length > 27292) { r["agingscan_would"] = c[27290]; r["agingscan_fixed"] = c[8720]; r["agingscan_errors"] = c[8724]; r["startdup_would"] = c[27291]; r["startdup_fixed"] = c[8725] + c[8726]; r["startdup_errors"] = c[8728]; r["activeactornull_would"] = c[27292]; r["activeactornull_fixed"] = c[8730] + c[8731] + c[8732] + c[8733] + c[8735]; r["activeactornull_errors"] = c[8734]; } // EaCaches.cs
            if (c.Length > 4097) { r["paparazzicooldown_stretched"] = c[4094]; r["paparazzicooldown_refused"] = c[4095]; r["paparazzicooldown_exempt"] = c[4096]; r["paparazzicooldown_errors"] = c[4097]; } // docs/648
            if (c.Length > 4107) { r["npcstallend_ended"] = c[4100]; r["npcstallend_exempt"] = c[4101]; r["npcstallend_skipped"] = c[4102]; r["npcstallend_errors"] = c[4103]; r["npcstallend_not_taken"] = c[4104]; r["npcstallend_outfit_wait"] = c[4105]; r["npcstallend_cleared_waits_ended"] = c[4106]; r["npcstallend_passes"] = c[4107]; } // docs/649
            if (c.Length > 8618) { r["npcloopexit_let_through"] = c[8600]; r["npcloopexit_still_local"] = c[8601]; r["npcloopexit_exempt"] = c[8602]; r["npcloopexit_errors"] = c[8603]; r["npcstallend_why_no_tuning"] = c[8604]; r["npcstallend_why_priority"] = c[8605]; r["npcstallend_why_no_exit"] = c[8606]; r["npcstallend_why_young"] = c[8607]; r["npcstallend_why_on_screen"] = c[8608]; r["npcstallend_why_stale_flag"] = c[8609]; r["npcstallend_why_flag_off"] = c[8610]; r["npcstallend_why_errors"] = c[8611]; r["posturecastguard_eat"] = c[8612]; r["posturecastguard_newspaper"] = c[8613]; r["posturecastguard_brain"] = c[8614]; r["posturecastguard_seat"] = c[8615]; r["posturecastguard_funexit"] = c[8616]; r["posturecastguard_exempt"] = c[8617]; r["posturecastguard_errors"] = c[8618]; r["posturecastguard_wedding_standing"] = c[8619]; } // docs/719
            if (c.Length > 14100) { r["broompickusable_would"] = c[14100]; r["broompickusable_fixed"] = c[13330]; r["broompickusable_errors"] = c[13332]; r["broompickusable_none"] = c[13331]; } // BroomPickUsable.cs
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
            if (c.Length > 9876) { r["ageupabort_alarm_cancelled"] = c[9875]; r["ageupabort_alarm_cancel_failed"] = c[9876]; } // AgeUpAbortCore.cs, docs/512 6
            if (c.Length > 9850) { r["ageupabort_ran"] = c[9845]; r["ageupabort_cleared_hh"] = c[9846]; r["ageupabort_cleared_npc"] = c[9847]; r["ageupkeepoutfits_ran"] = c[9848]; r["ageupkeepoutfits_dropped_hh"] = c[9849]; r["ageupkeepoutfits_dropped_npc"] = c[9850]; } // AgeUpAbortCore.cs, docs/205 1.5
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
            if (c.Length > 28506) { r["discskillthrow_would"] = c[28504]; r["discskillthrow_fixed"] = c[28505]; r["discskillthrow_errors"] = c[28506]; } // DiscSkillThrow.cs (docs/2746): case seen with the switch off / fixed / errors
            if (c.Length > 28502) { r["firewalkskill_would"] = c[28500]; r["firewalkskill_fixed"] = c[28501]; r["firewalkskill_errors"] = c[28502]; } // FirewalkSkill.cs (docs/2118): case seen with the switch off / fixed / errors
            if (c.Length > 28518) { r["panicdrowntimer_would"] = c[28516]; r["panicdrowntimer_fixed"] = c[28517]; r["panicdrowntimer_errors"] = c[28518]; } // PanicDrownTimer.cs (docs/2747): case seen with the switch off / fixed / errors
            if (c.Length > 937) { r["boatparkgone_skipped"] = c[937]; } // BoatParkGone.cs
            if (c.Length > 12254) { r["spellchance_moon"] = c[12250]; r["spellchance_upgrade"] = c[12251]; r["spellchance_household"] = c[12252]; r["spellchance_would"] = c[12253]; r["spellchance_errors"] = c[12254]; } // SpellChance.cs (docs/2229)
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
            if (c.Length > 41863) { r["rakedeadpos_fixed"] = c[41860]; r["rakedeadpos_would"] = c[41861]; r["rakedeadpos_errors"] = c[41862]; r["rakedeadpos_mismatch"] = c[41863]; } // RakeDeadPos.cs (docs/4706)
            if (c.Length > 44252) { r["giftexistfast_fixed"] = c[44250]; r["giftexistfast_would"] = c[44251]; r["giftexistfast_errors"] = c[44252]; } // GiftExistFast.cs (docs/5105)
            if (c.Length > 44262) { r["spoilwarncache_fixed"] = c[44260]; r["spoilwarncache_would"] = c[44261]; r["spoilwarncache_errors"] = c[44262]; } // SpoilWarnCache.cs (docs/5106)
            if (c.Length > 41823) { r["forecastjump_fixed"] = c[41820]; r["forecastjump_would"] = c[41821]; r["forecastjump_errors"] = c[41822]; r["forecastjump_noted"] = c[41823]; } // ForecastJump.cs (docs/4702)
            if (c.Length > 44213) { r["fridgemultnohome_fixed"] = c[44210]; r["fridgemultnohome_would"] = c[44211]; r["fridgemultnohome_errors"] = c[44212]; r["fridgemultnohome_derived"] = c[44213]; } // FridgeNoHome.cs (docs/5101)
            if (c.Length > 44272) { r["spoilnever_fixed"] = c[44270]; r["spoilnever_would"] = c[44271]; r["spoilnever_errors"] = c[44272]; } // SpoilNever.cs (docs/5107)
            if (c.Length > 46004) { r["catpresentlot_would"] = c[46000]; r["catpresentlot_fixed"] = c[46001]; r["catpresentlot_errors"] = c[46002]; r["catpresentlot_nobody"] = c[46003]; r["catpresentlot_nohome"] = c[46004]; } // CatPresentLot.cs (docs/5400)
            if (c.Length > 44243) { r["famappreciate_fixed"] = c[44240]; r["famappreciate_would"] = c[44241]; r["famappreciate_errors"] = c[44242]; r["famappreciate_items"] = c[44243]; } // FamAppreciate.cs (docs/5104)
            if (c.Length > 954) { r["boatgetoutguard_hit"] = c[953]; r["boatgetoutguard_skipped_household"] = c[954]; } // BoatGetOutDiag.cs, docs/257 §9
            if (c.Length > 12355) { r["boatsamenull_cleaned"] = c[12350]; r["boatsamenull_errors"] = c[12351]; r["daycaresitnull_null"] = c[12352]; r["daycaresitnull_errors"] = c[12353]; r["boatsamenull_would"] = c[12354]; r["daycaresitnull_would"] = c[12355]; } // NullSimGuard.cs (docs/2235)
            if (c.Length > 38823) { r["transformbakeonce_fixed"] = c[38820]; r["transformbakeonce_fixed_hh"] = c[38821]; r["transformbakeonce_errors"] = c[38822]; r["transformbakeonce_would"] = c[38823]; } // TransformBakeOnce.cs, docs/4203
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
            if (c.Length > 14210) { r["weddingstatecleanup_would"] = c[14210]; r["weddingstatecleanup_fixed"] = c[13440]; r["weddingstatecleanup_errors"] = c[13441]; } // WeddingStateCleanup.cs (docs/2544)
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
            if (c.Length > 24640) { r["owprobespawn_would"] = c[9811]; r["owprobespawn_fixed"] = c[9810]; r["owprobespawn_errors"] = c[24640]; } // owprobespawn (OverwatchProbe.cs, docs/2075): would = spawn probes left counted, fixed = marked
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
            if (c.Length > 28699) { r["toweloutdoors_refused"] = c[28696]; r["toweloutdoors_would"] = c[28697]; r["toweloutdoors_errors"] = c[28698]; r["toweloutdoors_kept"] = c[28699]; } // TowelOutdoors.cs (docs/2160): autonomous towel offer refused at a spot EA's player test refuses (on) / would refuse (off) / errors / EA's true kept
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
            if (c.Length > 14131) { r["lettermailnull_would"] = c[14130]; r["lettermailnull_would_kraken"] = c[14131]; r["lettermailnull_fixed"] = c[13360]; r["lettermailnull_fixed_kraken"] = c[13361]; r["lettermailnull_errors"] = c[13362]; } // LetterMailNull.cs
            if (c.Length > 9979) { r["traitweights_reordered"] = c[9977]; r["traitweights_would"] = c[9978]; r["traitweights_errors"] = c[9979]; } // TraitWeights.cs (docs/2092)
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
            if (c.Length > 14320) { r["technophobegame_would"] = c[14320]; r["technophobegame_fixed_npc"] = c[13700]; r["technophobegame_fixed_hh"] = c[13701]; r["technophobegame_errors"] = c[13702]; } // TechnophobeGame.cs
            if (c.Length > 447) { r["venuememo_tuning_hits"] = c[440]; r["venuememo_tuning_misses"] = c[441]; r["venuememo_tuning_mismatches"] = c[442]; r["venuememo_clears"] = c[443]; r["venuememo_scores"] = c[444]; r["venuememo_passed"] = c[445]; r["venuememo_score_mismatches"] = c[446]; r["venuememo_score_checks"] = c[447]; } // VenueMemo.cs (docs/122 section 14.24)
            if (c.Length > 11952) { r["jazzparamremap_swapped"] = c[11950]; r["jazzparamremap_would"] = c[11951]; r["jazzparamremap_errors"] = c[11952]; } // JazzParamRemap.cs (docs/2211)
            if (c.Length > 12203) { r["designercookmetric_fixed"] = c[12200]; r["designercookmetric_would"] = c[12201]; r["designercookmetric_errors"] = c[12202]; r["designercookmetric_changed"] = c[12203]; } // DesignerCookMetric.cs (docs/2226)
            if (c.Length > 119105) { r["townmatch_would"] = c[119091]; r["townmatch_fixed"] = c[119092]; r["townmatch_errors"] = c[119095]; r["townjobs_would"] = c[119101]; r["townjobs_fixed"] = c[119102]; r["townjobs_errors"] = c[119104]; } // TownMatch.cs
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
            if (c.Length > 28666) { r["seashellfade_fixed"] = c[28664]; r["seashellfade_would"] = c[28665]; r["seashellfade_errors"] = c[28666]; } // SeashellFade.cs (docs/2154): refused pick-ups un-faded / would with the switch off / errors
            if (c.Length > 28659) { r["snorkelshellcount_fixed"] = c[28656]; r["snorkelshellcount_would"] = c[28657]; r["snorkelshellcount_errors"] = c[28658]; r["snorkelshellcount_shells"] = c[28659]; } // SnorkelShellCount.cs (docs/2151): non-shell finds not counted / would with the switch off / errors / shell finds counted
            if (c.Length > 757) // UnseenCost.cs sites 11-12 (docs/227 §9): the unseen table's script reads
            {
                string[] us2 = { "utfetch", "utlookup" };
                for (int i = 0; i < us2.Length; i++)
                {
                    r["unseencost_" + us2[i] + "_calls"] = c[750 + 4 * i]; r["unseencost_" + us2[i] + "_top"] = c[751 + 4 * i];
                    r["unseencost_" + us2[i] + "_timed"] = c[752 + 4 * i]; r["unseencost_" + us2[i] + "_us"] = c[753 + 4 * i];
                }
            }
            if (c.Length > 12522) { r["regrolenull_answered"] = c[12520]; r["regrolenull_seen_off"] = c[12521]; r["regrolenull_errors"] = c[12522]; } // RegRoleNull.cs (docs/2280)
            if (c.Length > 749) // UnseenTable.cs (docs/227 §6): the central unseen table, script side (native [UnseenTable], --ab unseentable)
            {
                string[] ut = { "ticks", "answers", "norow", "mis_unsafe", "mis_safe", "compared" };
                for (int i = 0; i < ut.Length; i++) r["unseentable_" + ut[i]] = c[744 + i];
            }
            Dictionary<string, int> ufCallers = d.GetData("ts3fixes.unseenfb.callers") as Dictionary<string, int>; // caller frames D refused (gate 336)
            if (ufCallers != null) { List<object> l = new List<object>(); foreach (KeyValuePair<string, int> kv in ufCallers) l.Add(kv.Value + " " + kv.Key); r["unseenfbpre_callers"] = l; }
            Dictionary<string, int> urRj = d.GetData("ts3fixes.unseenroute.rj") as Dictionary<string, int>; // relaxed D refusals "gate:reason" (docs/202 §3.9.7b)
            if (urRj != null) { List<object> l = new List<object>(); foreach (KeyValuePair<string, int> kv in urRj) l.Add(kv.Value + " " + kv.Key); r["unseenroute_rj_detail"] = l; }
            if (c.Length > 12908) { r["musicboxreset_fixed"] = c[12906]; r["musicboxreset_would"] = c[12907]; r["musicboxreset_errors"] = c[12908]; } // MusicBoxReset.cs (docs/2411): use-list entries taken off / resets with users seen with the switch off / errors
            if (c.Length > 13022) { r["dishbcastend_ended"] = c[13020]; r["dishbcastend_would"] = c[13021]; r["dishbcastend_errors"] = c[13022]; } // DishBcastEnd.cs (docs/2450): dirty-dish broadcasters ended at Dispose / left with the switch off / errors
            if (c.Length > 14041) { r["rakepick_would"] = c[14040]; r["rakepick_fixed"] = c[13210]; r["rakepick_errors"] = c[13212]; r["rakepickhh_would"] = c[14041]; r["rakepickhh_fixed"] = c[13211]; } // RakePick.cs
            if (c.Length > 14480) { r["unicornalarm_would"] = c[14480]; r["unicornalarm_fixed"] = c[13840]; r["unicornalarm_errors"] = c[13841]; } // UnicornAlarm.cs
            if (c.Length > 28419) { r["punisherbot_would"] = c[28412]; r["punisherbot_fixed"] = c[28410]; r["punisherbot_none_left"] = c[28411]; r["punisherbot_errors"] = c[28413]; } // PunisherBot.cs
            if (c.Length > 28429) { r["decorroomsize_would"] = c[28421]; r["decorroomsize_fixed"] = c[28420]; r["decorroomsize_errors"] = c[28422]; } // DecorRoomSize.cs
            if (c.Length > 29670) { r["botcopyrules_sauna_would"] = c[29664]; r["botcopyrules_sauna_refused"] = c[29665]; r["botcopyrules_sauna_ea_yes"] = c[29666]; r["botcopyrules_picker_would"] = c[29667]; r["botcopyrules_picker_rebuilt"] = c[29668]; r["botcopyrules_picker_added"] = c[29669]; r["botcopyrules_errors"] = c[29670]; } // BotCopyRules.cs
            if (c.Length > 28852) { r["cooldownquit_would"] = c[28850]; r["cooldownquit_fixed"] = c[28851]; r["cooldownquit_errors"] = c[28852]; } // CooldownQuit.cs
            if (c.Length > 28833) { r["fishfeeder_would"] = c[28830]; r["fishfeeder_fixed"] = c[28831]; r["fishfeeder_errors"] = c[28833]; } // FishFeeder.cs
            if (c.Length > 47014) { r["leftoversoonest_would"] = c[47010]; r["leftoversoonest_fixed"] = c[47011]; r["leftoversoonest_fixed_hh"] = c[47012]; r["leftoversoonest_errors"] = c[47013]; r["leftoversoonest_same"] = c[47014]; } // LeftoverSoonest.cs (docs/2186)
            if (c.Length > 28814) { r["npcpartystatic_would"] = c[28810]; r["npcpartystatic_fixed"] = c[28811]; r["npcpartystatic_errors"] = c[28814]; } // NpcPartyStatic.cs
            if (c.Length > 28879) { r["steadygignull_would"] = c[28872]; r["steadygignull_fixed"] = c[28873]; r["steadygignull_errors"] = c[28874]; } // SteadyGigNull.cs
            if (c.Length > 30467) { r["wishpromisedretest_kept"] = c[30460]; r["wishpromisedretest_would"] = c[30461]; r["wishpromisedretest_errors"] = c[30462]; r["wishkillremove_removed"] = c[30463]; r["wishkillremove_would"] = c[30464]; r["wishcompletefirst_completed"] = c[30465]; r["wishcompletefirst_would"] = c[30466]; r["wishnodelife_update_errors"] = c[30467]; } // WishNodeLife.cs (docs/2903)
            if (c.Length > 30522) { r["wishtreeguard_fixed"] = c[30520]; r["wishtreeguard_would"] = c[30521]; r["wishtreeguard_errors"] = c[30522]; } // WishTreeGuard.cs (docs/2905)
            if (c.Length > 31019) { r["shellbottle_would"] = c[31011]; r["shellbottle_fixed"] = c[31010]; r["shellbottle_errors"] = c[31012]; } // ShellBottle.cs
            if (c.Length > 34032) { r["harpcomp_would"] = c[34030]; r["harpcomp_fixed"] = c[34031]; r["harpcomp_errors"] = c[34032]; } // HarpComp.cs
            if (c.Length > 34044) { r["evindex_would"] = c[34040]; r["evindex_fixed"] = c[34041]; r["evindex_errors"] = c[34042]; r["evindex_skipped"] = c[34043]; r["evindex_rebuilds"] = c[34044]; } // EvIndex.cs
            if (c.Length > 34052) { r["lotscanorder_would"] = c[34050]; r["lotscanorder_fixed"] = c[34051]; r["lotscanorder_errors"] = c[34052]; } // LotScanOrder.cs
            if (c.Length > 34611) { r["careertransfergate_would"] = c[34608]; r["careertransfergate_skipped"] = c[34609]; r["careertransfergate_branch"] = c[34610]; r["careertransfergate_errors"] = c[34611]; } // CareerTransferGate.cs
            if (c.Length > 34626) { r["oppsuppresscards_would"] = c[34624]; r["oppsuppresscards_out"] = c[34625]; r["oppsuppresscards_errors"] = c[34626]; } // OppSuppressCards.cs
            if (c.Length > 34650) { r["oppupdatefast_would"] = c[34648]; r["oppupdatefast_fast"] = c[34649]; r["oppupdatefast_errors"] = c[34650]; } // OppUpdateFast.cs
            if (c.Length > 32852) { r["scorethrowkeep_throws"] = c[32848]; r["scorethrowkeep_kept"] = c[32849]; r["scorethrowkeep_removed"] = c[32850]; r["scorethrowkeep_would"] = c[32851]; r["scorethrowkeep_capped"] = c[32852]; } // ScoreThrowKeep.cs
            if (c.Length > 32868) { r["desireslope_memo"] = c[32864]; r["desireslope_computed"] = c[32865]; r["desireslope_chained"] = c[32866]; r["desireslope_would"] = c[32867]; r["desireslope_errors"] = c[32868]; } // DesireSlope.cs
            if (c.Length > 32875) { r["lonerroom_fixed"] = c[32872]; r["lonerroom_would"] = c[32873]; r["lonerroom_seen"] = c[32874]; r["lonerroom_errors"] = c[32875]; } // LonerRoom.cs
            if (c.Length > 32884) { r["bcastorder_ours"] = c[32880]; r["bcastorder_skipped"] = c[32881]; r["bcastorder_would"] = c[32882]; r["bcastorder_chained"] = c[32883]; r["bcastorder_errors"] = c[32884]; } // BcastOrder.cs
            if (c.Length > 38242) { r["caregivermonitor_would"] = c[38241]; r["caregivermonitor_skipped"] = c[38240]; r["caregivermonitor_errors"] = c[38242]; } // CaregiverMonitorLazy.cs
            if (c.Length > 39442) { r["homecountmemo_fixed"] = c[39440]; r["homecountmemo_would"] = c[39441]; r["homecountmemo_errors"] = c[39442]; } // HomeCountMemo.cs
            if (c.Length > 40003) { r["socialtipreset_would"] = c[40003]; r["socialtipreset_fixed"] = c[40000]; r["socialtipreset_fixed_hh"] = c[40001]; r["socialtipreset_errors"] = c[40002]; } // SocialTipReset.cs
            if (c.Length > 40013) { r["shortnameguard_would"] = c[40013]; r["shortnameguard_fixed"] = c[40010]; r["shortnameguard_fixed_hh"] = c[40011]; r["shortnameguard_errors"] = c[40012]; } // ShortNameGuard.cs
            if (c.Length > 40053) { r["piecachefacts_would"] = c[40053]; r["piecachefacts_fixed"] = c[40050]; r["piecachefacts_fixed_hh"] = c[40051]; r["piecachefacts_errors"] = c[40052]; } // PieCacheFacts.cs
            if (c.Length > 35242) { r["randomcallrecheck_would"] = c[35240]; r["randomcallrecheck_fixed"] = c[35241]; r["randomcallrecheck_errors"] = c[35242]; } // RandomCallRecheck.cs
            if (c.Length > 35293) { r["phonelistfast_would"] = c[35280]; r["phonelistfast_fixed"] = c[35281]; r["phonelistfast_skipped"] = c[35282]; r["phonelistfast_errors"] = c[35283]; r["partyinviteeset_would"] = c[35290]; r["partyinviteeset_fixed"] = c[35291]; r["partyinviteeset_saved"] = c[35292]; r["partyinviteeset_errors"] = c[35293]; } // PhoneListFast.cs
            if (c.Length > 42559) { r["aclothome_would"] = c[42550]; r["aclothome_fixed"] = c[42551]; r["aclothome_errors"] = c[42552]; } // AcLotHome.cs
            if (c.Length > 44803) { r["motivetrigflip_would"] = c[44800]; r["motivetrigflip_fixed"] = c[44801]; r["motivetrigflip_errors"] = c[44802]; r["motivetrigflip_seen"] = c[44803]; } // MotiveTrigFlip.cs (docs/5200)
            if (c.Length > 44820) { r["moodferalgate_would"] = c[44810]; r["moodferalgate_fixed"] = c[44811]; r["moodferalgate_transformed"] = c[44812]; r["moodlerp_errors"] = c[44813]; r["moodlerpgate_would"] = c[44814]; r["moodlerpgate_fixed"] = c[44815]; r["moodlerpgate_sent"] = c[44816]; r["moodlerpgate_state_skipped"] = c[44817]; r["plumbbobfade_would"] = c[44818]; r["plumbbobfade_fixed"] = c[44819]; r["plumbbobfade_started"] = c[44820]; } // MoodLerpGate.cs (docs/5201)
            if (c.Length > 43679) { r["pregmoodunsub_fixed"] = c[43670]; r["pregmoodunsub_would"] = c[43671]; r["pregmoodunsub_errors"] = c[43672]; } // PregMoodUnsub.cs (docs/5007)
            if (c.Length > 47202) { r["strayemptypick_would"] = c[47201]; r["strayemptypick_fixed"] = c[47200]; r["strayemptypick_errors"] = c[47202]; } // StrayEmptyPick.cs
            if (c.Length > 47232) { r["chasevoxname_would"] = c[47231]; r["chasevoxname_fixed"] = c[47230]; r["chasevoxname_errors"] = c[47232]; } // ChaseVoxName.cs
            if (c.Length > 47812) { r["dishnoiseactor_would"] = c[47810]; r["dishnoiseactor_made"] = c[47811]; r["dishnoiseactor_errors"] = c[47812]; } // DishNoiseActor.cs
            if (c.Length > 47834) { r["canmakefacts_would"] = c[47830]; r["canmakefacts_noscan"] = c[47831]; r["canmakefacts_memo"] = c[47832]; r["canmakefacts_fills"] = c[47833]; r["canmakefacts_errors"] = c[47834]; } // CookPerf.cs
            if (c.Length > 47843) { r["cleanupwasher_would"] = c[47840]; r["cleanupwasher_memo"] = c[47841]; r["cleanupwasher_fills"] = c[47842]; r["cleanupwasher_errors"] = c[47843]; } // CookPerf.cs
            if (c.Length > 49622) { r["artsoldnull_would"] = c[49620]; r["artsoldnull_fixed"] = c[49621]; r["artsoldnull_errors"] = c[49622]; } // ArtSoldNull.cs
            if (c.Length > 51022) { r["magicideal_would"] = c[51020]; r["magicideal_fixed"] = c[51021]; r["magicideal_errors"] = c[51022]; } // MagicIdeal.cs
            if (c.Length > 51062) { r["witchspellgate_would"] = c[51060]; r["witchspellgate_fixed"] = c[51061]; r["witchspellgate_errors"] = c[51062]; } // WitchPerf.cs
            if (c.Length > 51065) { r["haswandfast_would"] = c[51063]; r["haswandfast_fixed"] = c[51064]; r["haswandfast_errors"] = c[51065]; } // WitchPerf.cs
            if (c.Length > 62002) { r["ufoabductlot_would"] = c[62000]; r["ufoabductlot_fixed"] = c[62001]; r["ufoabductlot_errors"] = c[62002]; } // UfoFixes.cs
            if (c.Length > 62005) { r["ufocrowdonce_would"] = c[62003]; r["ufocrowdonce_fixed"] = c[62004]; r["ufocrowdonce_errors"] = c[62005]; } // UfoFixes.cs
            if (c.Length > 23403) { r["designerfunds_would"] = c[23400]; r["designerfunds_fixed"] = c[23401]; r["designerfunds_fixed_lock"] = c[23402]; r["designerfunds_errors"] = c[23403]; } // MoneyFix1214.cs
            if (c.Length > 97940) { r["statuearrowquit_would"] = c[97940]; r["statuearrowquit_fixed"] = c[10104]; r["statuearrowquit_nothing"] = c[10105]; r["statuearrowquit_errors"] = c[10106]; } // StatueArrowQuit.cs (docs/2103)
            if (c.Length > 12963) { r["contemplateroom_npc"] = c[12960]; r["contemplateroom_hh"] = c[12961]; r["contemplateroom_would"] = c[12962]; r["contemplateroom_errors"] = c[12963]; } // ContemplateRoom.cs (docs/2430): autonomous Contemplate refused (NPC / household) / would refuse with the switch off / errors
            if (c.Length > 14000) { r["discouragetrait_would"] = c[14000]; r["discouragetrait_fixed"] = c[13110]; r["discouragetrait_fixed_hh"] = c[13111]; r["discouragetrait_errors"] = c[13112]; } // DiscourageTrait.cs
            if (c.Length > 32816) { r["worldgate_scans"] = c[32808]; r["worldgate_content"] = c[32809]; r["tombfogskip_skipped"] = c[32810]; r["tombfogskip_would"] = c[32811]; r["tombfogskip_errors"] = c[32812]; r["scubalotskip_skipped"] = c[32813]; r["scubalotskip_would"] = c[32814]; r["scubalotskip_errors"] = c[32815]; r["worldgate_errors"] = c[32816]; } // WorldGate.cs
            if (c.Length > 40083) { r["celebpickfilter_would"] = c[40083]; r["celebpickfilter_fixed"] = c[40080]; r["celebpickfilter_fixed_hh"] = c[40081]; r["celebpickfilter_errors"] = c[40082]; } // CelebPickFilter.cs
            if (c.Length > 52042) { r["spellwaitcap_would"] = c[52040]; r["spellwaitcap_fixed"] = c[52041]; r["spellwaitcap_errors"] = c[52042]; } // WitchLogic.cs
            if (c.Length > 52045) { r["spelltips_would"] = c[52043]; r["spelltips_fixed"] = c[52044]; r["spelltips_errors"] = c[52045]; } // WitchLogic.cs
            if (c.Length > 52048) { r["fireblastbake_would"] = c[52046]; r["fireblastbake_fixed"] = c[52047]; r["fireblastbake_errors"] = c[52048]; } // WitchLogic.cs
            if (c.Length > 23844) { r["cuddledollload_would"] = c[23840]; r["cuddledollload_would_hh"] = c[23841]; r["cuddledollload_fixed"] = c[23842]; r["cuddledollload_fixed_empty"] = c[23843]; r["cuddledollload_errors"] = c[23844]; } // ImaginaryFriendFix1215.cs
            if (c.Length > 66002) { r["foodtruckdrive_would"] = c[66000]; r["foodtruckdrive_fixed"] = c[66001]; r["foodtruckdrive_errors"] = c[66002]; } // TruckFixes.cs
            if (c.Length > 66005) { r["foodtruckbusy_would"] = c[66003]; r["foodtruckbusy_fixed"] = c[66004]; r["foodtruckbusy_errors"] = c[66005]; } // TruckFixes.cs
            if (c.Length > 66008) { r["foodtruckplate_would"] = c[66006]; r["foodtruckplate_fixed"] = c[66007]; r["foodtruckplate_errors"] = c[66008]; } // TruckFixes.cs
            if (c.Length > 112102) { r["futuretub_would"] = c[112100]; r["futuretub_fixed"] = c[112101]; r["futuretub_errors"] = c[112102]; } // EmptyRows.cs
            if (c.Length > 112105) { r["holoforum_would"] = c[112103]; r["holoforum_fixed"] = c[112104]; r["holoforum_errors"] = c[112105]; } // EmptyRows.cs
            if (c.Length > 112108) { r["teddyauto_would"] = c[112106]; r["teddyauto_fixed"] = c[112107]; r["teddyauto_errors"] = c[112108]; } // EmptyRows.cs
            if (c.Length > 29392) { r["simulonvload_fixed"] = c[29390]; r["simulonvload_would"] = c[29391]; r["simulonvload_errors"] = c[29392]; } // SimulonVLoad.cs (docs/2181)
            if (c.Length > 37031) { r["rhtypeindex_would"] = c[37024]; r["rhtypeindex_fixed"] = c[37025]; r["rhtypeindex_errors"] = c[37026]; r["rhtypeindex_rebuilds"] = c[37027]; r["rhtypeindex_mismatches"] = c[37028]; r["rhtypeindex_clouded"] = c[37029]; } // RhTypeIndex.cs
            if (c.Length > 7043) { r["ceventstale_would"] = c[7041]; r["ceventstale_fixed"] = c[7040]; r["ceventstale_errors"] = c[7042]; r["ceventstale_cleared"] = c[7043]; } // CEventStale.cs
            if (c.Length > 7052) { r["schooloppkeep_would"] = c[7051]; r["schooloppkeep_fixed"] = c[7050]; r["schooloppkeep_errors"] = c[7052]; } // SchoolOppKeep.cs
            if (c.Length > 23684) { r["impressdecayonce_would"] = c[23680]; r["impressdecayonce_would_hh"] = c[23681]; r["impressdecayonce_fixed"] = c[23682]; r["impressdecayonce_charged"] = c[23683]; r["impressdecayonce_errors"] = c[23684]; } // CelFix1214.cs
            if (c.Length > 23887) { r["fairygiftweights_would"] = c[23880]; r["fairygiftweights_fixed"] = c[23881]; r["fairygiftweights_fixed_restored"] = c[23882]; r["fairygiftweights_errors"] = c[23883]; r["fairypartymood_would"] = c[23884]; r["fairypartymood_fixed"] = c[23885]; r["fairypartymood_fixed_undone"] = c[23886]; r["fairypartymood_errors"] = c[23887]; } // FairyFix1215.cs
            if (c.Length > 23923) { r["oppshareditems_would"] = c[23920]; r["oppshareditems_fixed"] = c[23921]; r["oppshareditems_fixed_hh"] = c[23922]; r["oppshareditems_errors"] = c[23923]; } // OppFix1215.cs
            if (c.Length > 24003) { r["springdancemail_would"] = c[24000]; r["springdancemail_fixed"] = c[24001]; r["springdancemail_fixed_hh"] = c[24002]; r["springdancemail_errors"] = c[24003]; } // SeasonsFix1215.cs
            if (c.Length > 24204) { r["problemchildclear_would"] = c[24200]; r["problemchildclear_fixed"] = c[24201]; r["problemchildclear_fixed_hh"] = c[24202]; r["problemchildclear_errors"] = c[24203]; r["problemchildclear_cleanups"] = c[24204]; } // DaycareFix1215.cs
            if (c.Length > 24483) { r["giganorphan_would"] = c[24480]; r["giganorphan_fixed"] = c[24481]; r["giganorphan_fixed_hh"] = c[24482]; r["giganorphan_errors"] = c[24483]; } // ShowFix1215.cs
            if (c.Length > 24524) { r["ghosthunterscan_would"] = c[24520]; r["ghosthunterscan_fixed"] = c[24521]; r["ghosthunterscan_fixed_hh"] = c[24522]; r["ghosthunterscan_errors"] = c[24523]; r["ghosthunterscan_removed"] = c[24524]; } // GhostHunterFix1215.cs
            if (c.Length > 24563) { r["performernoshow_would"] = c[24560]; r["performernoshow_fixed"] = c[24561]; r["performernoshow_fixed_hh"] = c[24562]; r["performernoshow_errors"] = c[24563]; } // PerformerFix1216.cs
            if (c.Length > 24602) { r["savestaleflag_would"] = c[24600]; r["savestaleflag_fixed"] = c[24601]; r["savestaleflag_errors"] = c[24602]; } // SaveStaleFlag1216.cs
            if (c.Length > 10853) { r["boobytrapsnitch_would"] = c[10852]; r["boobytrapsnitch_fixed"] = c[10850]; r["boobytrapsnitch_skipped"] = c[10851]; r["boobytrapsnitch_errors"] = c[10853]; } // BoobyTrapSnitch.cs (docs/2149)
            if (c.Length > 14450) { r["pregleaverefill_would"] = c[14450]; r["pregleaverefill_fixed"] = c[13810]; r["pregleaverefill_letthrough"] = c[13811]; r["pregleaverefill_errors"] = c[13812]; } // PregLeaveRefill.cs
            if (c.Length > 14500) { r["bartendercount_would"] = c[14500]; r["bartendercount_fixed"] = c[13610]; r["bartendercount_zeroed"] = c[13611]; r["bartendercount_errors"] = c[13612]; } // BartenderCount.cs
            if (c.Length > 29143) { r["boatskireboard_would"] = c[29142]; r["boatskireboard_fixed"] = c[29140]; r["boatskireboard_fixed_self"] = c[29141]; r["boatskireboard_errors"] = c[29143]; } // BoatSkiReboard.cs
            if (c.Length > 29362) { r["buffloadlisten_fixed"] = c[29360]; r["buffloadlisten_would"] = c[29361]; r["buffloadlisten_errors"] = c[29362]; } // BuffLoadListen.cs (docs/2171)
            if (c.Length > 29164) { r["lifeguardrelist_would_drop"] = c[29162]; r["lifeguardrelist_would_prune"] = c[29163]; r["lifeguardrelist_dropped"] = c[29160]; r["lifeguardrelist_pruned"] = c[29161]; r["lifeguardrelist_errors"] = c[29164]; } // LifeguardRelist.cs
            if (c.Length > 28804) { r["meteortimer_would"] = c[28800]; r["meteortimer_fixed"] = c[28801]; r["meteortimer_errors"] = c[28804]; } // MeteorTimer.cs
            if (c.Length > 28751) { r["rolekillrelisten_would"] = c[28744]; r["rolekillrelisten_fixed"] = c[28745]; r["rolekillrelisten_errors"] = c[28746]; } // RoleKillRelisten.cs
            if (c.Length > 28788) { r["seedidrestack_would"] = c[28784]; r["seedidrestack_fixed"] = c[28785]; r["seedidrestack_items"] = c[28786]; r["seedidrestack_errors"] = c[28787]; r["seedidrestack_in_use"] = c[28788]; } // SeedIdRestack.cs
            if (c.Length > 32805) { r["reactimmediate_would"] = c[32800]; r["reactimmediate_fixed"] = c[32801]; r["reactimmediate_errors"] = c[32802]; r["neatimmediate_would"] = c[32803]; r["neatimmediate_passed"] = c[32804]; r["neatimmediate_errors"] = c[32805]; } // ReactImmediate.cs
            if (c.Length > 31009) { r["skillgainmult_would"] = c[31001]; r["skillgainmult_fixed"] = c[31000]; r["skillgainmult_guard"] = c[31003]; r["skillgainmult_errors"] = c[31002]; } // SkillGainMult.cs
            if (c.Length > 35812) { r["takeallrefused_would"] = c[35808]; r["takeallrefused_fixed"] = c[35809]; r["takeallrefused_back"] = c[35810]; r["takeallrefused_errors"] = c[35811]; r["takeallrefused_clicks"] = c[35812]; } // TakeAllRefused.cs
            if (c.Length > 34012) { r["physedsports_would"] = c[34010]; r["physedsports_fixed"] = c[34011]; r["physedsports_errors"] = c[34012]; } // PhysEdSports.cs
            if (c.Length > 34642) { r["oppcalltime_would"] = c[34640]; r["oppcalltime_fixed"] = c[34641]; r["oppcalltime_errors"] = c[34642]; } // OppCallTime.cs
            if (c.Length > 38205) { r["carryboost_would_exit"] = c[38203]; r["carryboost_would_once"] = c[38204]; r["carryboost_fixed_child"] = c[38200]; r["carryboost_fixed_pet"] = c[38201]; r["carryboost_fixed_once"] = c[38202]; r["carryboost_errors"] = c[38205]; } // CarryBoost.cs
            if (c.Length > 40639) { r["autoskilldesire_fixed"] = c[40630]; r["autoskilldesire_would"] = c[40631]; r["autoskilldesire_missing"] = c[40632]; r["autoskilldesire_errors"] = c[40633]; } // AutoSkillDesire.cs
            if (c.Length > 40033) { r["inserttraitorder_would"] = c[40033]; r["inserttraitorder_fixed"] = c[40030]; r["inserttraitorder_fixed_hh"] = c[40031]; r["inserttraitorder_errors"] = c[40032]; } // InsertTraitOrder.cs
            if (c.Length > 42419) { r["ghostjobload_would"] = c[42410]; r["ghostjobload_fixed"] = c[42411]; r["ghostjobload_errors"] = c[42412]; } // GhostJobLoad.cs
            if (c.Length > 41263) { r["hiddenroomambience_fixed"] = c[41260]; r["hiddenroomambience_would"] = c[41261]; r["hiddenroomambience_errors"] = c[41262]; r["hiddenroomambience_ok"] = c[41263]; } // HiddenRoomAmbience.cs (docs/4603)
            if (c.Length > 43029) { r["renopurchaseflush_would"] = c[43020]; r["renopurchaseflush_fixed"] = c[43021]; r["renopurchaseflush_errors"] = c[43022]; r["renopurchaseflush_objects"] = c[43023]; } // RenoPurchaseFlush.cs
            if (c.Length > 43619) { r["rhtrybaby_fixed"] = c[43610]; r["rhtrybaby_would"] = c[43611]; r["rhtrybaby_errors"] = c[43612]; r["rhtrybaby_conceived"] = c[43613]; r["rhtrybaby_refused"] = c[43614]; } // RhTryBaby.cs (docs/5001)
            if (c.Length > 43639) { r["pregreveal_fixed"] = c[43630]; r["pregreveal_would"] = c[43631]; r["pregreveal_errors"] = c[43632]; r["pregreveal_guard"] = c[43633]; } // PregReveal.cs (docs/5003)
            if (c.Length > 43649) { r["treehousetrait_fixed"] = c[43640]; r["treehousetrait_would"] = c[43641]; r["treehousetrait_errors"] = c[43642]; } // TreehouseTrait.cs (docs/5004)
            if (c.Length > 43669) { r["groupieclear_fixed"] = c[43660]; r["groupieclear_would"] = c[43661]; r["groupieclear_errors"] = c[43662]; } // GroupieClear.cs (docs/5006)
            if (c.Length > 46613) { r["computerteardown_would"] = c[46610]; r["computerteardown_fixed"] = c[46611]; r["computerteardown_sound"] = c[46612]; r["computerteardown_errors"] = c[46613]; } // ComputerTeardown.cs
            if (c.Length > 46616) { r["bubblebarstop_would"] = c[46614]; r["bubblebarstop_fixed"] = c[46615]; r["bubblebarstop_errors"] = c[46616]; } // ComputerTeardown.cs
            if (c.Length > 46619) { r["digsitecleanup_would"] = c[46617]; r["digsitecleanup_fixed"] = c[46618]; r["digsitecleanup_errors"] = c[46619]; } // ComputerTeardown.cs
            if (c.Length > 48429) { r["ghostspawnresurrect_fixed"] = c[48420] + c[48422]; r["ghostspawnresurrect_would"] = c[48421]; r["ghostspawnresurrect_errors"] = c[48423]; r["ghostageupgrave_fixed"] = c[48424]; r["ghostageupgrave_would"] = c[48425]; r["ghostageupgrave_errors"] = c[48426]; r["resurrectevent_fixed"] = c[48427]; r["resurrectevent_would"] = c[48428]; r["resurrectevent_errors"] = c[48429]; } // GhostLife.cs (docs/5801)
            if (c.Length > 49602) { r["joinboatlot_would"] = c[49600]; r["joinboatlot_fixed"] = c[49601]; r["joinboatlot_errors"] = c[49602]; } // VehOwnership.cs
            if (c.Length > 49605) { r["resvehdead_would"] = c[49603]; r["resvehdead_fixed"] = c[49604]; r["resvehdead_errors"] = c[49605]; } // VehOwnership.cs
            if (c.Length > 51042) { r["wandattemptkeep_would"] = c[51040]; r["wandattemptkeep_fixed"] = c[51041]; r["wandattemptkeep_errors"] = c[51042]; } // WitchWands.cs
            if (c.Length > 51045) { r["dueltopic_would"] = c[51043]; r["dueltopic_fixed"] = c[51044]; r["dueltopic_errors"] = c[51045]; } // WitchWands.cs
            if (c.Length > 51048) { r["fireplacewand_would"] = c[51046]; r["fireplacewand_fixed"] = c[51047]; r["fireplacewand_errors"] = c[51048]; } // WitchWands.cs
            if (c.Length > 51051) { r["favwandkeep_would"] = c[51049]; r["favwandkeep_fixed"] = c[51050]; r["favwandkeep_errors"] = c[51051]; } // WitchWands.cs
            if (c.Length > 51054) { r["beanluck_would"] = c[51052]; r["beanluck_fixed"] = c[51053]; r["beanluck_errors"] = c[51054]; } // WitchWands.cs
            if (c.Length > 53002) { r["fairytaglink_would"] = c[53000]; r["fairytaglink_fixed"] = c[53001]; r["fairytaglink_errors"] = c[53002]; } // FairyTag.cs
            if (c.Length > 53005) { r["tagjigleak_would"] = c[53003]; r["tagjigleak_fixed"] = c[53004]; r["tagjigleak_errors"] = c[53005]; } // FairyTag.cs
            if (c.Length > 53008) { r["tutorjigleak_would"] = c[53006]; r["tutorjigleak_fixed"] = c[53007]; r["tutorjigleak_errors"] = c[53008]; } // FairyTag.cs
            if (c.Length > 53011) { r["tutorjigspot_would"] = c[53009]; r["tutorjigspot_fixed"] = c[53010]; r["tutorjigspot_errors"] = c[53011]; } // FairyTag.cs
            if (c.Length > 53022) { r["innerbeautyonceapply_would"] = c[53020]; r["innerbeautyonceapply_fixed"] = c[53021]; r["innerbeautyonceapply_errors"] = c[53022]; } // FairyBuffs.cs
            if (c.Length > 53025) { r["innerbeautyrepair_would"] = c[53023]; r["innerbeautyrepair_fixed"] = c[53024]; r["innerbeautyrepair_errors"] = c[53025]; } // FairyBuffs.cs
            if (c.Length > 53028) { r["felicityloadalarm_would"] = c[53026]; r["felicityloadalarm_fixed"] = c[53027]; r["felicityloadalarm_errors"] = c[53028]; } // FairyBuffs.cs
            if (c.Length > 53031) { r["buffloadalarm_would"] = c[53029]; r["buffloadalarm_fixed"] = c[53030]; r["buffloadalarm_errors"] = c[53031]; } // FairyBuffs.cs
            if (c.Length > 53034) { r["moonbuffsunrise_would"] = c[53032]; r["moonbuffsunrise_fixed"] = c[53033]; r["moonbuffsunrise_errors"] = c[53034]; } // FairyBuffs.cs
            if (c.Length > 53037) { r["giftreceiver_would"] = c[53035]; r["giftreceiver_fixed"] = c[53036]; r["giftreceiver_errors"] = c[53037]; } // FairyBuffs.cs
            if (c.Length > 53052) { r["wingshapeinherit_would"] = c[53050]; r["wingshapeinherit_fixed"] = c[53051]; r["wingshapeinherit_errors"] = c[53052]; } // FairyWings.cs
            if (c.Length > 53055) { r["hoveralarmonce_would"] = c[53053]; r["hoveralarmonce_fixed"] = c[53054]; r["hoveralarmonce_errors"] = c[53055]; } // FairyWings.cs
            if (c.Length > 53058) { r["wingswhilehidden_would"] = c[53056]; r["wingswhilehidden_fixed"] = c[53057]; r["wingswhilehidden_errors"] = c[53058]; } // FairyWings.cs
            if (c.Length > 53061) { r["traplaughlot_would"] = c[53059]; r["traplaughlot_fixed"] = c[53060]; r["traplaughlot_errors"] = c[53061]; } // FairyWings.cs
            if (c.Length > 54052) { r["innerbeautyabort_would"] = c[54050]; r["innerbeautyabort_fixed"] = c[54051]; r["innerbeautyabort_errors"] = c[54052]; } // FairyGifts.cs
            if (c.Length > 54055) { r["skivviestest_would"] = c[54053]; r["skivviestest_fixed"] = c[54054]; r["skivviestest_errors"] = c[54055]; } // FairyGifts.cs
            if (c.Length > 54058) { r["pollenpunch_would"] = c[54056]; r["pollenpunch_fixed"] = c[54057]; r["pollenpunch_errors"] = c[54058]; } // FairyGifts.cs
            if (c.Length > 56022) { r["optionsweatherkeep_would"] = c[56020]; r["optionsweatherkeep_fixed"] = c[56021]; r["optionsweatherkeep_errors"] = c[56022]; } // MoonOptions.cs
            if (c.Length > 56025) { r["moonlockapply_would"] = c[56023]; r["moonlockapply_fixed"] = c[56024]; r["moonlockapply_errors"] = c[56025]; } // MoonOptions.cs
            if (c.Length > 56028) { r["moontooltip_would"] = c[56026]; r["moontooltip_fixed"] = c[56027]; r["moontooltip_errors"] = c[56028]; } // MoonOptions.cs
            if (c.Length > 56042) { r["fullmoonresume_would"] = c[56040]; r["fullmoonresume_fixed"] = c[56041]; r["fullmoonresume_errors"] = c[56042]; } // FullMoonNight.cs
            if (c.Length > 56045) { r["moonendclean_would"] = c[56043]; r["moonendclean_fixed"] = c[56044]; r["moonendclean_errors"] = c[56045]; } // FullMoonNight.cs
            if (c.Length > 56048) { r["zombiepickfit_would"] = c[56046]; r["zombiepickfit_fixed"] = c[56047]; r["zombiepickfit_errors"] = c[56048]; } // FullMoonNight.cs
            if (c.Length > 56051) { r["zombiebiteagain_would"] = c[56049]; r["zombiebiteagain_fixed"] = c[56050]; r["zombiebiteagain_errors"] = c[56051]; } // FullMoonNight.cs
            if (c.Length > 56054) { r["zombiedeathsocials_would"] = c[56052]; r["zombiedeathsocials_fixed"] = c[56053]; r["zombiedeathsocials_errors"] = c[56054]; } // FullMoonNight.cs
            if (c.Length > 56002) { r["graaiinsdummy_would"] = c[56000]; r["graaiinsdummy_fixed"] = c[56001]; r["graaiinsdummy_errors"] = c[56002]; } // ZombieGarden.cs
            if (c.Length > 56005) { r["graaiinssweep_would"] = c[56003]; r["graaiinssweep_fixed"] = c[56004]; r["graaiinssweep_errors"] = c[56005]; } // ZombieGarden.cs
            if (c.Length > 60002) { r["occultmotivelock_would"] = c[60000]; r["occultmotivelock_fixed"] = c[60001]; r["occultmotivelock_errors"] = c[60002]; } // OccultMotiveLock.cs
            if (c.Length > 69162) { r["dancegainstop_would"] = c[69160]; r["dancegainstop_fixed"] = c[69161]; r["dancegainstop_errors"] = c[69162]; } // HobbyRest.cs
            if (c.Length > 69165) { r["drillgnome_would"] = c[69163]; r["drillgnome_fixed"] = c[69164]; r["drillgnome_errors"] = c[69165]; } // HobbyRest.cs
            if (c.Length > 74002) { r["motodeathpark_would"] = c[74000]; r["motodeathpark_fixed"] = c[74001]; r["motodeathpark_errors"] = c[74002]; } // MotorcyclePark.cs
            if (c.Length > 74005) { r["motoresetstay_would"] = c[74003]; r["motoresetstay_fixed"] = c[74004]; r["motoresetstay_errors"] = c[74005]; } // MotorcyclePark.cs
            if (c.Length > 74008) { r["motospacekeep_would"] = c[74006]; r["motospacekeep_fixed"] = c[74007]; r["motospacekeep_errors"] = c[74008]; } // MotorcyclePark.cs
            if (c.Length > 74011) { r["motosnow_would"] = c[74009]; r["motosnow_fixed"] = c[74010]; r["motosnow_errors"] = c[74011]; } // MotorcyclePark.cs
            if (c.Length > 80032) { r["ridehomeveh_would"] = c[80030]; r["ridehomeveh_fixed"] = c[80031]; r["ridehomeveh_errors"] = c[80032]; } // CarpoolRides.cs
            if (c.Length > 80035) { r["teenjobcarpool_would"] = c[80033]; r["teenjobcarpool_fixed"] = c[80034]; r["teenjobcarpool_errors"] = c[80035]; } // CarpoolRides.cs
            if (c.Length > 80038) { r["schoolbusskip_would"] = c[80036]; r["schoolbusskip_fixed"] = c[80037]; r["schoolbusskip_errors"] = c[80038]; } // CarpoolRides.cs
            if (c.Length > 87122) { r["traitlearned_would"] = c[87120]; r["traitlearned_fixed"] = c[87121]; r["traitlearned_errors"] = c[87122]; } // TalkMemory.cs
            if (c.Length > 87125) { r["orderedmoodends_would"] = c[87123]; r["orderedmoodends_fixed"] = c[87124]; r["orderedmoodends_errors"] = c[87125]; } // TalkMemory.cs
            if (c.Length > 87128) { r["wornjokes_would"] = c[87126]; r["wornjokes_fixed"] = c[87127]; r["wornjokes_errors"] = c[87128]; } // TalkMemory.cs
            if (c.Length > 87131) { r["friendicon_would"] = c[87129]; r["friendicon_fixed"] = c[87130]; r["friendicon_errors"] = c[87131]; } // TalkMemory.cs
            if (c.Length > 87134) { r["daylecture_would"] = c[87132]; r["daylecture_fixed"] = c[87133]; r["daylecture_errors"] = c[87134]; } // TalkMemory.cs
            if (c.Length > 87137) { r["badtalkreact_would"] = c[87135]; r["badtalkreact_fixed"] = c[87136]; r["badtalkreact_errors"] = c[87137]; } // TalkMemory.cs
            if (c.Length > 87140) { r["childleavestalk_would"] = c[87138]; r["childleavestalk_fixed"] = c[87139]; r["childleavestalk_errors"] = c[87140]; } // TalkMemory.cs
            if (c.Length > 112402) { r["mournghosthome_would"] = c[112400]; r["mournghosthome_fixed"] = c[112401]; r["mournghosthome_errors"] = c[112402]; } // MournGhost.cs
            if (c.Length > 112405) { r["ghosthomeback_would"] = c[112403]; r["ghosthomeback_fixed"] = c[112404]; r["ghosthomeback_errors"] = c[112405]; } // MournGhost.cs
            if (c.Length > 112408) { r["petsaveorphan_would"] = c[112406]; r["petsaveorphan_fixed"] = c[112407]; r["petsaveorphan_errors"] = c[112408]; } // PetSaveOrphan.cs
            if (c.Length > 112902) { r["electricianshock_would"] = c[112900]; r["electricianshock_fixed"] = c[112901]; r["electricianshock_errors"] = c[112902]; } // HomeRepairs.cs
            if (c.Length > 112905) { r["bonerepair_would"] = c[112903]; r["bonerepair_fixed"] = c[112904]; r["bonerepair_errors"] = c[112905]; } // HomeRepairs.cs
            if (c.Length > 112908) { r["troughleak_would"] = c[112906]; r["troughleak_fixed"] = c[112907]; r["troughleak_errors"] = c[112908]; } // HomeRepairs.cs
            if (c.Length > 112911) { r["botrepaironce_would"] = c[112909]; r["botrepaironce_fixed"] = c[112910]; r["botrepaironce_errors"] = c[112911]; } // HomeRepairs.cs
            if (c.Length > 112914) { r["handyself_would"] = c[112912]; r["handyself_fixed"] = c[112913]; r["handyself_errors"] = c[112914]; } // HomeRepairs.cs
            if (c.Length > 114552) { r["partybuffstay_would"] = c[114550]; r["partybuffstay_fixed"] = c[114551]; r["partybuffstay_errors"] = c[114552]; } // DateParty.cs
            if (c.Length > 114555) { r["dateownleave_would"] = c[114553]; r["dateownleave_fixed"] = c[114554]; r["dateownleave_errors"] = c[114555]; } // DateParty.cs
            if (c.Length > 114558) { r["datehalfresult_would"] = c[114556]; r["datehalfresult_fixed"] = c[114557]; r["datehalfresult_errors"] = c[114558]; } // DateParty.cs
            if (c.Length > 114561) { r["dateageup_would"] = c[114559]; r["dateageup_fixed"] = c[114560]; r["dateageup_errors"] = c[114561]; } // DateParty.cs
            if (c.Length > 114564) { r["partyswitchlot_would"] = c[114562]; r["partyswitchlot_fixed"] = c[114563]; r["partyswitchlot_errors"] = c[114564]; } // DateParty.cs
            if (c.Length > 114832) { r["snowtogether_would"] = c[114830]; r["snowtogether_fixed"] = c[114831]; r["snowtogether_errors"] = c[114832]; } // Snowman2.cs
            if (c.Length > 114835) { r["snowhelper_would"] = c[114833]; r["snowhelper_fixed"] = c[114834]; r["snowhelper_errors"] = c[114835]; } // Snowman2.cs
            if (c.Length > 114838) { r["partychairs_would"] = c[114836]; r["partychairs_fixed"] = c[114837]; r["partychairs_errors"] = c[114838]; } // Snowman2.cs
            if (c.Length > 115052) { r["massagebackache_would"] = c[115050]; r["massagebackache_fixed"] = c[115051]; r["massagebackache_errors"] = c[115052]; } // Moodlets2.cs
            if (c.Length > 115055) { r["vibrateamused_would"] = c[115053]; r["vibrateamused_fixed"] = c[115054]; r["vibrateamused_errors"] = c[115055]; } // Moodlets2.cs
            if (c.Length > 115058) { r["prankamused_would"] = c[115056]; r["prankamused_fixed"] = c[115057]; r["prankamused_errors"] = c[115058]; } // Moodlets2.cs
            if (c.Length > 115082) { r["traitcancel_would"] = c[115080]; r["traitcancel_fixed"] = c[115081]; r["traitcancel_errors"] = c[115082]; } // TraitCancel.cs
            if (c.Length > 115085) { r["fundraiserhost_would"] = c[115083]; r["fundraiserhost_fixed"] = c[115084]; r["fundraiserhost_errors"] = c[115085]; } // TraitCancel.cs
            if (c.Length > 115142) { r["tripgrowwish_would"] = c[115140]; r["tripgrowwish_fixed"] = c[115141]; r["tripgrowwish_errors"] = c[115142]; } // TripGrow.cs
            if (c.Length > 115145) { r["tripgrowpreg_would"] = c[115143]; r["tripgrowpreg_fixed"] = c[115144]; r["tripgrowpreg_errors"] = c[115145]; } // TripGrow.cs
            if (c.Length > 115148) { r["tripgrowbed_would"] = c[115146]; r["tripgrowbed_fixed"] = c[115147]; r["tripgrowbed_errors"] = c[115148]; } // TripGrow.cs
            if (c.Length > 115222) { r["fleawash_would"] = c[115220]; r["fleawash_fixed"] = c[115221]; r["fleawash_errors"] = c[115222]; } // Moodlets4.cs
            if (c.Length > 115225) { r["singedtwin_would"] = c[115223]; r["singedtwin_fixed"] = c[115224]; r["singedtwin_errors"] = c[115225]; } // Moodlets4.cs
            if (c.Length > 115228) { r["magnetroof_would"] = c[115226]; r["magnetroof_fixed"] = c[115227]; r["magnetroof_errors"] = c[115228]; } // Moodlets4.cs
            if (c.Length > 116165) { r["babymachineleft_would"] = c[116163]; r["babymachineleft_fixed"] = c[116164]; r["babymachineleft_errors"] = c[116165]; } // CalledOff.cs
            if (c.Length > 116168) { r["mealguestleft_would"] = c[116166]; r["mealguestleft_fixed"] = c[116167]; r["mealguestleft_errors"] = c[116168]; } // CalledOff.cs
            if (c.Length > 116434)
            {
                string[] opi = { "oppphotocount", "oppstaylateagain", "oppdoubleall", "oppcheapest" }; // OppItems.cs (docs/12297)
                for (int i = 0; i < opi.Length; i++) { r[opi[i] + "_would"] = c[116423 + 3 * i]; r[opi[i] + "_fixed"] = c[116424 + 3 * i]; r[opi[i] + "_errors"] = c[116425 + 3 * i]; }
            }
            if (c.Length > 117223) { r["raidback_would"] = c[117221]; r["raidback_fixed"] = c[117222]; r["raidback_errors"] = c[117223]; } // CareerBack.cs
            if (c.Length > 117226) { r["newsstoryagent_would"] = c[117224]; r["newsstoryagent_fixed"] = c[117225]; r["newsstoryagent_errors"] = c[117226]; } // CareerBack.cs
            if (c.Length > 117229) { r["newsstorykeep_would"] = c[117227]; r["newsstorykeep_fixed"] = c[117228]; r["newsstorykeep_errors"] = c[117229]; } // CareerBack.cs
            if (c.Length > 109802) { r["fireinsurecar_would"] = c[109800]; r["fireinsurecar_fixed"] = c[109801]; r["fireinsurecar_errors"] = c[109802]; } // FamilyFire.cs
            if (c.Length > 109805) { r["fireownedlot_would"] = c[109803]; r["fireownedlot_fixed"] = c[109804]; r["fireownedlot_errors"] = c[109805]; } // FamilyFire.cs
            if (c.Length > 109808) { r["firebravepanic_would"] = c[109806]; r["firebravepanic_fixed"] = c[109807]; r["firebravepanic_errors"] = c[109808]; } // FamilyFire.cs
            if (c.Length > 109811) { r["firesafe_would"] = c[109809]; r["firesafe_fixed"] = c[109810]; r["firesafe_errors"] = c[109811]; } // FamilyFire.cs
            if (c.Length > 109814) { r["orphanroommate_would"] = c[109812]; r["orphanroommate_fixed"] = c[109813]; r["orphanroommate_errors"] = c[109814]; } // FamilyFire.cs
            if (c.Length > 302) r["owstuck_max_select_us"] = c[302]; // overwatchstuckslice: longest stretch at the IsSelectable hook (OverwatchStuck.cs, docs/145 §12)
            if (c.Length > 14420) { r["barbrawlexit_would"] = c[14420]; r["barbrawlexit_fixed"] = c[13560]; r["barbrawlexit_fixed_cop"] = c[13561]; r["barbrawlexit_errors"] = c[13562]; } // BarBrawlExit.cs
            if (c.Length > 28618) { r["gossippets_would"] = c[28616]; r["gossippets_fixed"] = c[28617]; r["gossippets_errors"] = c[28618]; } // GossipPets.cs
            if (c.Length > 37602) { r["spprotectflags_would"] = c[37600]; r["spprotectflags_fixed"] = c[37601]; r["spprotectflags_errors"] = c[37602]; } // SpProtectFlags.cs
            if (c.Length > 37613) { r["spjobya_would"] = c[37610]; r["spjobya_fixed"] = c[37611]; r["spjobya_errors"] = c[37612]; r["spjobya_ya_picked"] = c[37613]; } // SpJobYa.cs
            if (c.Length > 37624) { r["sproommatecap_would"] = c[37620]; r["sproommatecap_fixed_played"] = c[37621]; r["sproommatecap_fixed_cap"] = c[37622]; r["sproommatecap_fixed_lot"] = c[37623]; r["sproommatecap_errors"] = c[37624]; } // SpRoommateCap.cs
            if (c.Length > 37633) { r["spbedfit_would"] = c[37630]; r["spbedfit_fixed_little"] = c[37631]; r["spbedfit_fixed_big"] = c[37632]; r["spbedfit_errors"] = c[37633]; } // SpBedFit.cs
            if (c.Length > 36432) { r["hhbirthcap_would"] = c[36430]; r["hhbirthcap_fixed"] = c[36431]; r["hhbirthcap_errors"] = c[36432]; } // HhBirthCap.cs (docs/3803)
            if (c.Length > 8719) { r["servicefadewalk_walked"] = c[8714]; r["servicefadewalk_would"] = c[8715]; r["servicefadewalk_unseen"] = c[8716]; r["servicefadewalk_nospot"] = c[8717]; r["servicefadewalk_deferred"] = c[8718]; r["fadewalk_errors"] = c[8719]; } // VhomeFadeWalk.cs (docs/783 S3)
            if (c.Length > 35229) { r["foreigndead_would"] = c[35220]; r["foreigndead_fixed"] = c[35221]; r["foreigndead_errors"] = c[35222]; } // ForeignDead.cs
            if (c.Length > 14380) { r["celebgatepet_would"] = c[14380]; r["celebgatepet_fixed"] = c[13520]; r["celebgatepet_errors"] = c[13521]; } // CelebGatePet.cs
            if (c.Length > 16116) { r["outfitidxsync_fixed"] = c[10200]; r["outfitidxsync_fixedhh"] = c[10201]; r["outfitidxsync_hhleft"] = c[10202]; r["outfitidxsync_same"] = c[10203]; r["outfitidxsync_errors"] = c[10204]; r["outfitidxsync_would"] = c[16116]; } // OutfitIdxSync.cs
            if (c.Length > 16230) { r["petsavechess_fixed"] = c[11300]; r["petsavechess_errors"] = c[11301]; r["petsavechess_would"] = c[16230]; } // petsavechess (PetSaveChess.cs): pet saves dropped with no grave / errors / would-fix with the switch off (docs/2172, repro-1221)
            if (c.Length > 12704) { r["beeattackstale_fixed"] = c[12700]; r["beeattackstale_fixedhh"] = c[12701]; r["beeattackstale_hhleft"] = c[12702]; r["beeattackstale_would"] = c[12703]; r["beeattackstale_errors"] = c[12704]; } // beeattackstale (BeeAttackStale.cs): stale bee-attack targets released (NPC / household), household left to EA, would-fix (both switches off), errors (docs/2345)
            if (c.Length > 14440) { r["friendvisitdecline_would"] = c[14440]; r["friendvisitdecline_fixed"] = c[13800]; r["friendvisitdecline_kept"] = c[13801]; r["friendvisitdecline_errors"] = c[13802]; } // FriendVisitDecline.cs
            if (c.Length > 30222) { r["ptopayevent_would"] = c[30220]; r["ptopayevent_fixed"] = c[30221]; r["ptopayevent_errors"] = c[30222]; } // PtoPayEvent.cs
            if (c.Length > 30242) { r["overtimetone_would"] = c[30240]; r["overtimetone_fixed"] = c[30241]; r["overtimetone_errors"] = c[30242]; } // OvertimeTone.cs
            if (c.Length > 31686) { r["lostfriendorigin_would"] = c[31680]; r["lostfriendorigin_fixed"] = c[31681]; r["lostfriendorigin_errors"] = c[31682]; r["hauntedbothsides_would"] = c[31684]; r["hauntedbothsides_fixed"] = c[31685]; r["hauntedbothsides_errors"] = c[31686]; } // LtrUpdates.cs
            if (c.Length > 36443) { r["fundsnochange_would"] = c[36440]; r["fundsnochange_fixed"] = c[36441]; r["fundsnochange_errors"] = c[36442]; r["fundsnochange_clamped"] = c[36443]; } // FundsNoChange.cs (docs/3804)
            if (c.Length > 36482) { r["hhbabymotive_would"] = c[36480]; r["hhbabymotive_fixed"] = c[36481]; r["hhbabymotive_errors"] = c[36482]; } // HhBabyMotive.cs (docs/3808)
            if (c.Length > 28819) { r["heirfamilyinv_would"] = c[28816]; r["heirfamilyinv_fixed"] = c[28817]; r["heirfamilyinv_items"] = c[28818]; r["heirfamilyinv_errors"] = c[28819]; } // HeirFamilyInv.cs
            if (c.Length > 28827) { r["containergiveback_would"] = c[28824]; r["containergiveback_fixed"] = c[28825]; r["containergiveback_items"] = c[28826]; r["containergiveback_errors"] = c[28827]; } // ContainerGiveBack.cs
            r["unseenboat_log"] = d.GetData("ts3fixes.unseenboat.log"); // docs/248: first refusals per reason
            if (c.Length > 28614) { r["snackbowlfunds_would"] = c[28612]; r["snackbowlfunds_fixed"] = c[28613]; r["snackbowlfunds_errors"] = c[28614]; } // SnackBowlFunds.cs
            if (c.Length > 28623) { r["stagechatcooldown_would"] = c[28622]; r["stagechatcooldown_fixed"] = c[28620]; r["stagechatcooldown_fixed_zero"] = c[28621]; r["stagechatcooldown_errors"] = c[28623]; } // StageChatCooldown.cs
            r["unseenboat_ms"] = d.GetData("ts3fixes.unseenboat.ms"); // docs/247 §11.3: boat replan ms per refusal reason (boatreplanlog on)
            if (c.Length > 28610) { r["svcadultpet_would"] = c[28608]; r["svcadultpet_fixed"] = c[28609]; r["svcadultpet_errors"] = c[28610]; } // SvcAdultPet.cs
            if (c.Length > 30403) { r["wishtravellist_restored"] = c[30400]; r["wishtravellist_entries"] = c[30401]; r["wishtravellist_would"] = c[30402]; r["wishtravellist_errors"] = c[30403]; } // WishTravelList.cs
            r["easpread_log"] = d.GetData("ts3fixes.easpread"); // one line per pass and path (ours / game's), verify censuses
            r["autshadow_reasons"] = d.GetData("ts3fixes.autshadow.reasons"); // A4 aborts per native reason index (row, pos, memo, rng, ... other)
            r["wildflower_log"] = d.GetData("ts3fixes.wildflower"); // one line per fire with wildflowerprobe or wildflowertask on
            r["recent"] = d.GetData("ts3fixes.recent");
            r["moved"] = d.GetData("ts3fixes.moved");
            return r;
        }
    }
}

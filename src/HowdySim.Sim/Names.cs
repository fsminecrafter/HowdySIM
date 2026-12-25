namespace HowdySim.Sim;

/// <summary>
/// Words for when there is no better writer about: names, signs, epitaphs, headlines and small talk, all drawn from
/// what is actually true in the world. A connected narrator may replace any of it later.
/// </summary>
public static class Namer
{
    static string[] W(string s) => s.Split(',', StringSplitOptions.TrimEntries);

    static readonly string[] Men = W("Amos,Silas,Ezra,Josiah,Caleb,Elijah,Wyatt,Jesse,Virgil,Homer,Otis,Rufus,Clement,Horace,Barnaby,Cyrus,Levi,Asa,Enoch,Gideon,Jasper,Luther,Moses,Nathaniel,Orville,Percy,Quincy,Roscoe,Seth,Thaddeus,Ulysses,Walter,Zeke,Abel,Augustus,Bartholomew,Chester,Dewey,Edmund,Franklin,George,Harlan,Isaac,Jedediah,Lemuel,Merritt,Newton,Oscar,Phineas,Reuben,Samuel,Theodore,Wendell,Emmett,Cornelius,Alfred,Hiram,Klaus,Heinrich,Otto,Lars,Nils,Patrick,Seamus,Declan,Finn,Mateo,Joaquin,Esteban,Rafael,Tomas,Ignacio,Wei,Ming,Jian,Booker,Elias,Tobias,Ambrose,Leander,Solomon,Anton,Giuseppe,Stanislaw");
    static readonly string[] Women = W("Abigail,Adelaide,Agnes,Alma,Beatrice,Bessie,Clara,Cora,Delia,Dorothea,Edith,Effie,Eleanor,Elsie,Esther,Eudora,Fannie,Flora,Georgia,Hattie,Henrietta,Ida,Iris,Josephine,Katherine,Lavinia,Leona,Lottie,Lucinda,Mabel,Maeve,Martha,Maude,Millicent,Minerva,Myrtle,Nell,Nora,Olive,Opal,Pearl,Prudence,Rosalie,Ruth,Sadie,Selma,Susannah,Temperance,Theodora,Viola,Winifred,Bridget,Siobhan,Greta,Ingrid,Liesl,Consuelo,Esperanza,Luz,Marisol,Pilar,Mei,Lian,Harriet,Dinah,Phoebe,Charity,Zora,Bianca,Wanda,Annika,Florence,Estelle,Rebecca,Naomi");
    static readonly string[] Lasts = W("Abbott,Ames,Barlow,Beckett,Blackwood,Boone,Brannigan,Briggs,Calloway,Carver,Cobb,Colter,Crane,Crowley,Dawes,Decker,Dobbs,Drummond,Eastman,Ellery,Farrow,Finch,Flint,Garrity,Gentry,Goodnight,Granger,Hale,Harker,Hask,Hatcher,Hawthorne,Hobbs,Holloway,Horne,Hutchins,Ives,Jessup,Keller,Kincaid,Langtry,Larkin,Lockhart,Maddox,Marlowe,McAllister,McCready,Mercer,Merriweather,Moody,Nash,Oakes,Pickett,Pike,Poole,Prewitt,Pruitt,Quill,Ransom,Redfern,Rourke,Rusk,Sawyer,Shaw,Slade,Stark,Stroud,Sutter,Talbot,Tanner,Thorne,Tibbs,Tucker,Underhill,Vance,Wainwright,Ward,Weaver,Webb,Whitlock,Wilder,Yates,Baumann,Vogel,Schaefer,Krause,Lindqvist,Halvorsen,Sorensen,O'Rourke,Gallagher,Brennan,Doyle,Delgado,Reyes,Vargas,Montoya,Salazar,Ortega,Chen,Wong,Lee,Freeman,Washington,Booker,Rossi,Moretti,Kowalski,Novak");
    public static string First(Rng r, bool female) => r.Pick(female ? Women : Men);
    public static string Last(Rng r) => r.Pick(Lasts);

    static readonly string[] Nicks = W("Red,Slim,Doc,Lucky,Stretch,Dusty,Shorty,Deacon,Smiley,Preacher,Ace,Whiskers,Tex,Dutch,Buck,Stub,Blue,Rusty,Cotton,Duke,Skeeter,Bones,Hickory,Sundown,Mule,Tin Cup,Half-Pint,Biscuit,Whistler,Gopher");
    static readonly string[] WNicks = W("Red,Birdie,Dot,Kit,Goldie,Sparrow,Belle,Dusty,Sunny,Dovie,Button,Calico,Lady,Magpie,Tex,Clover");
    static readonly string[] OutNicks = W("Two-Finger,Black Jack,Snake,Coffin,The Parson,Gallows,Mad Dog,One-Eye,Knuckles,Widowmaker,Cinder,The Crow,Ragged,Hangdog,Sawtooth,Nine Lives");
    public static string Nick(Rng r, Person p) => p.Calling == Trade.Outlaw ? r.Pick(OutNicks) : p.Calling == Trade.Doctor ? null : r.Pick(p.Female ? WNicks : Nicks);

    static readonly string[] Quirks = W("whistles through a missing tooth,counts everything twice,never takes the hat off indoors,talks to horses more than people,collects pressed flowers,quotes scripture and gets it wrong,hums the same hymn all day,swears by snake oil,is afraid of the telegraph wire,keeps a lucky bullet on a string,tells the same war story with a different ending,writes letters that never get sent,cannot abide whistling,bets on anything that moves,spits when lawyers are mentioned,names every stray dog,carries a dead brother's watch,laughs at funerals,reads the almanac like a novel,saves string,walks with a limp from a mule kick,is saving for a ticket to San Francisco,believes the new century will end the world,wants to see the ocean once,once shook hands with a president,always smells faintly of peppermint,sleeps with one eye open,can't read and hides it,sends money home every month,draws little birds on everything,talks only in the mornings,owes money in three towns,has an opinion on everybody's cooking,keeps a diary in code,swears the railroad will ruin us all,wants to own one of those motor carriages");
    public static string Quirk(Rng r) => r.Pick(Quirks);

    static readonly string[] Horses = W("Biscuit,Thunder,Molly,Duchess,Buttons,Cinder,Copper,Old Tom,Juniper,Pepper,Sable,Clementine,Ranger,Whiskey,Ghost,Daisy,Traveler,Sorrel,Chief,Penny,Major,Dolly,Ash,Banjo,Comet,Nutmeg,Rooster,Sugarfoot,Domino,Willow,Hazel,Tinker,Bandit,Maple,Smoke,Patience");
    public static string Horse(Rng r) => r.Pick(Horses);

    // ------------------------------------------------------------------ places

    public static string TownName(Rng r, string kind, string founder, HashSet<string> used)
    {
        for (var i = 0; i < 60; i++)
        {
            string[] own = kind switch
            {
                "city" => ["Providence Fork", "Saint Elmo", "Fort Larkin", "Union Bluff", "Merriam", "Concord Station", "New Hanover", "Fairmount", "Jubilee", "Capitol Bend"],
                "cattle" => ["Longhorn Wells", "Red Gate", "Dry Creek", "Brazos Flat", "Wild Mare", "Cimarron Bend", "Spur Junction", "Drover's Rest", "Dustwater"],
                "mining" => ["Hardpan", "Last Dollar", "Galena Gulch", "Broken Pick", "Coffin Ridge", "Silverlode", "Widow's Claim", "Tin Star", "Blackdamp"],
                "farming" => ["Canaan", "Goshen Valley", "New Bremen", "Harvest Home", "Plenty", "Sweetwater Ford", "Bethel Green", "Good Furrow"],
                _ => ["Tall Timber", "Cutbank", "Pinewell", "Axe Handle", "Cedar Landing", "Sawdust", "Whitepine", "Knothole"],
            };
            var n = r.F() < 0.55f ? r.Pick(own) : r.I(5) switch { 0 => founder + "ville", 1 => founder + "'s Crossing", 2 => founder + " Springs", 3 => "Fort " + founder, _ => founder + "ton" };
            n = n.Replace("eville", "eville").Replace("tton", "tton"); if (used.Add(n)) return n;
        }
        return founder + " City";
    }

    static readonly string[] Trees = W("Elm,Oak,Walnut,Cedar,Maple,Chestnut,Locust,Willow,Aspen,Juniper");
    public static string Street(Rng r, Town t, int rank)
    {
        if (rank == 0) return r.Chance(0.7f) ? "Main Street" : r.Pick(new[] { "Front Street", "Broad Street", "Commerce Street" });
        for (var i = 0; i < 30; i++)
        {
            var n = r.I(6) switch { 0 => r.Pick(Trees) + " Street", 1 => r.Pick(new[] { "Second", "Third", "Fourth", "Fifth" }) + " Street", 2 => r.Pick(new[] { "Church", "Mill", "Depot", "Market", "Water", "School", "Bank" }) + " Street", 3 => r.Pick(new[] { "Grant", "Lincoln", "Jefferson", "Jackson", "Union", "Liberty" }) + " Street", 4 => Last(r) + " Street", _ => t.Kind switch { "mining" => r.Pick(new[] { "Assay Row", "Powder Lane", "Tailings Street" }), "cattle" => r.Pick(new[] { "Stockyard Lane", "Saddler's Row", "Drover Street" }), "timber" => r.Pick(new[] { "Skid Row", "Chain Street", "Sawpit Lane" }), "farming" => r.Pick(new[] { "Orchard Lane", "Meeting Lane", "Granary Street" }), _ => r.Pick(new[] { "Exchange Street", "Capitol Street", "Foundry Row" }) } };
            if (t.Streets.TrueForAll(s => s.Name != n)) return n;
        }
        return $"{rank + 1}th Street";
    }

    static readonly string[] SalA = W("Silver,Golden,Lucky,Last,Broken,Painted,Thirsty,Crooked,Blind,Dancing,Iron,Velvet,Long,Laughing,Lonesome,Red"), SalB = W("Spur,Dollar,Chance,Mule,Lady,Nugget,Bull,Wheel,Rooster,Horseshoe,Star,Coyote,Branch,Garter,Bell,Anchor");
    public static string Biz(Rng r, BKind k, Person o, Town t, Tier c = Tier.Plain)
    {
        var n = o?.Last ?? Last(r); var tn = t?.Name ?? "Territory"; var kin = r.F() < 0.18f ? " & Sons" : r.F() < 0.12f ? " & Company" : "";
        return k switch
        {
            BKind.Saloon when c == Tier.Poor => r.Pick(new[] { $"{n}'s Place", "The Dirty Glass", "The Last Dime", "The Mule's Ear", "The Tin Cup", "The Broken Spur", $"{n}'s Grog" }), BKind.Saloon when c == Tier.Fine => r.Pick(new[] { $"The {tn} Music Hall", "The Alhambra", "The Eldorado", "The Bijou", $"{n}'s Palace of Varieties", "The Orpheum" }), BKind.Store when c == Tier.Poor => r.Pick(new[] { $"{n}'s Corner", $"{n}, Sundries", "The Penny Shop", $"{n}'s Bargains" }), BKind.Store when c == Tier.Fine => r.Pick(new[] { $"{n}{kin} Emporium", $"The {tn} Emporium", $"{n} & Company", "The Grand Magasin" }),
            BKind.Hotel when c == Tier.Fine => r.Pick(new[] { "The Grand Pacific", "The Continental", $"The {tn} Palace", "The Metropole", "The Imperial" }), BKind.Boarding when c == Tier.Poor => r.Pick(new[] { $"{n}'s Bunks", "Beds 5 Cents", $"{n}'s Lodgings", "The Rookery" }), BKind.Bakery when c == Tier.Poor => $"{n}'s Bread", BKind.Bakery when c == Tier.Fine => r.Pick(new[] { $"{n}, Confectioner", "The Vienna Tea Rooms", $"Maison {n}" }), BKind.Tailor when c == Tier.Poor => r.Pick(new[] { $"{n}, Old Clothes", $"{n}'s Slops" }), BKind.Tailor when c == Tier.Fine => r.Pick(new[] { $"{n}{kin}, Outfitters", $"{n}, Gentlemen's & Ladies' Outfitter" }),
            BKind.Saloon => r.Chance(0.75f) ? $"The {r.Pick(SalA)} {r.Pick(SalB)}" : $"{n}'s Saloon",
            BKind.Store => r.Pick(new[] { $"{n}{kin} General Store", $"{n}'s Dry Goods", $"{n} Mercantile", $"{tn} Trading Company" }),
            BKind.Hotel => r.Pick(new[] { $"Hotel {n}", "The Grand Hotel", $"The {tn} House", "The Palace Hotel", "The Occidental" }),
            BKind.Boarding => $"Mrs. {n}'s Rooms", BKind.Bank => r.Pick(new[] { $"{tn} Savings Bank", $"First Bank of {tn}", $"Stockmen's Bank", $"{n} & Trust" }),
            BKind.Church => r.Pick(new[] { "First Methodist Church", "Saint Brigid's Church", "Calvary Baptist Church", "Bethany Chapel", "Church of the Good Shepherd" }), BKind.School => $"{tn} School", BKind.Sheriff => "Sheriff's Office", BKind.TownHall => $"{tn} Town Hall",
            BKind.Doctor => $"Dr. {n}, Physician", BKind.Undertaker => $"{n}{kin} Undertaking", BKind.Blacksmith => $"{n}'s Forge", BKind.Gunsmith => r.Pick(new[] { $"{n} Firearms", $"{n}'s Gunsmith Shop" }), BKind.Livery => r.Pick(new[] { $"{n} Livery & Freight", $"{tn} Freight Company" }),
            BKind.Barber => r.Pick(new[] { $"{n}'s Barber Shop", $"{n}, Barber", "The Clean Shave", "The Tonsorial Parlor" }), BKind.Station => $"{tn} Depot", BKind.Tailor => $"{n}, Tailor", BKind.Leather => $"{n} Saddlery", BKind.Bakery => $"{n}'s Bakery", BKind.Carpenter => $"{n}{kin}, Builders", BKind.News => $"The {tn} {r.Pick(new[] { "Sentinel", "Courier", "Plain Dealer", "Clarion", "Gazette", "Examiner", "Epitaph" })}",
            BKind.Power => $"{tn} Electric Light Company", BKind.Foundry => $"{n} Iron Works", BKind.Kiln => $"{n} Brick & Glass", BKind.Sawmill => $"{n} Plank Mill", BKind.LumberCamp => $"{n}'s Lumber Camp",
            BKind.CoalMine => r.Pick(new[] { $"{n} Colliery", "Black Widow Colliery", "Deep Comfort Colliery" }), BKind.IronMine => r.Pick(new[] { "Ironclad Mine", $"{n} Iron Mine", "Old Rust Mine" }), BKind.CopperMine => r.Pick(new[] { "Copper Queen Mine", "Penny Mine", $"{n} Copper Mine" }), BKind.GoldMine => r.Pick(new[] { "Sweet Promise Mine", "The Long Odds", "Prodigal Son Mine", "Lucky Orphan Mine" }),
            BKind.Quarry => $"{n}'s Quarry", BKind.ClayPit => $"{n} Clay Pit", BKind.Farm => $"the {n} Farm", BKind.Ranch => r.Pick(new[] { $"the {n} Ranch", $"the Bar {n[0]} Ranch", $"the Rocking {n[0]} Ranch", $"the Lazy {n[0]} Ranch", $"the Double {n[0]} Ranch" }), BKind.Mill => $"{n}'s Mill", BKind.Distillery => $"{n} Distillery", BKind.Trapper => $"{n}'s Lodge", BKind.Hideout => "the hideout", BKind.Junk => r.Pick(new[] { $"{n} Salvage", $"{n}'s Scrap Yard", $"{n}, Rags & Iron", $"{n}'s Second Hand" }),
            _ => n,
        };
    }

    static readonly string[] RoadKinds = W("Road,Trail,Pike,Track,Cut-off,Wagon Road");
    public static string Road(Rng r, Node a, Node b, World w)
    {
        if (a.Gang >= 0 || b.Gang >= 0) return r.Pick(new[] { "Nobody's Track", "The Crow Path", "Hangman's Track", "Whisper Trail", "The Goat Track" });
        var small = a.Building >= 0 || b.Building >= 0; var far = a.Town >= 0 && b.Town >= 0;
        if (far) return r.I(4) switch { 0 => $"Old {Short(b.Name)} Road", 1 => $"{Short(a.Name)} Pike", 2 => r.Pick(new[] { "Drover's Trail", "Pilgrim Road", "The Long Mile", "Stage Road", "Company Road", "Harvest Road", "Lantern Road", "Widow Maker Road", "Cannonball Trail" }), _ => $"{Short(b.Name)} {r.Pick(RoadKinds)}" };
        var to = a.Building >= 0 ? a : b; return small ? $"{Short(to.Name.Replace("the ", "", StringComparison.OrdinalIgnoreCase))} {r.Pick(new[] { "Lane", "Track", "Road" })}" : $"{Short(b.Name)} {r.Pick(RoadKinds)}";
    }
    static string Short(string s) { s = s.Replace("'s Crossing", "").Replace(" Ranch", "").Replace(" Farm", "").Replace(" Mine", "").Replace(" Colliery", ""); return s; }

    public static string GangName(Rng r, Person boss) => r.Pick(new[] { $"the {boss.Last} Gang", $"the {boss.Last} Boys", "the Sundown Riders", "the Copperheads", "the Ash Creek Gang", "the Nine Mile Gang", "the Black Kerchiefs", "the Dry Gulch Boys" });

    // ------------------------------------------------------------------ old stories

    public static (string name, string story, int year) Landmark(Rng r, int kind, string near)
    {
        var l = Last(r); var f = First(r, r.Chance(0.4f)); var l2 = Last(r); var y = r.I(1846, 1882);
        return (kind, r.I(5)) switch
        {
            (0, 0) => ("Preacher's Rock", $"In {y} the Reverend {l} climbed this rock and preached to a wagon train for two days while the river was up. Nobody left because there was nowhere to go.", y),
            (0, 1) => ($"{l}'s Stand", $"{f} {l} held off four riders from behind this stone in {y}, with one rifle and a sack of dried apples. You can still find the lead in it.", y),
            (0, 2) => ("The Widow", $"{f} {l} waited by this rock every evening of {y} for a husband who had gone to {near} for flour. The road has gone around it ever since.", y),
            (0, 3) => ("Split Nickel Rock", $"Two partners named {l} and {l2} parted ways here in {y}. They cut everything they owned in half, down to the last nickel.", y),
            (0, _) => ("Sleeping Ox", $"A freight team balked here in {y} and would not pass on the left for love or whip. They went around it on the right, and so has everybody since.", y),
            (1, 0) => ("The Hanging Tree", $"Three men were hanged here in {y} for a horse that turned up grazing the next morning.", y),
            (1, 1) => ("Letter Oak", $"Before there was a post, folk left letters in the hollow of this tree. The last one, from {y}, was never collected.", y),
            (1, 2) => ($"{l}'s Shade", $"{f} {l} planted this tree in {y} and was buried under it eleven years after.", y),
            (1, _) => ("Lonesome Pine", $"The survey of {y} used this tree as a corner mark, which is why the county line has a kink in it.", y),
            (2, 0) => ($"The {l} Chimney", $"All that is left of the {l} place. The family went east in the winter of {y} and left the table set.", y),
            (2, 1) => ("Burnt Station", $"A stage station stood here until {y}. Some say lightning. Some say the insurance.", y),
            (2, _) => ("Old Soddy", $"{f} {l} wintered eleven people and a cow in this dugout in {y}.", y),
            (3, 0) => ("Stranger's Cross", $"A man was found here in the thaw of {y} with a ticket to {near} in his boot and no name on him.", y),
            (3, 1) => ("Three Graves", $"The {l} children, {y}. Someone still leaves flowers and nobody says who.", y),
            (3, _) => ("Cairn of Saint Nobody", $"Drovers add a stone for luck as they go by. It was begun in {y}, over a dog.", y),
            (_, 0) => ("The Piano Wreck", $"A wagon broke its axle here in {y} with a piano aboard. It was played once, the story goes, and left.", y),
            (_, 1) => ("Whiskey Wagon", $"Forty barrels were spilled here in {y}. Men came from {near} with spoons.", y),
            _ => ("Broken Wheel", $"{f} {l} gave up on California at this spot in {y} and started a farm instead.", y),
        };
    }
    /// <summary>What a county is called: after a general, a senator, a river people or a hope.</summary>
    /// <summary>What people call a river, a lake, a range, a forest or a desert.</summary>
    public static string Tract(Rng r, int kind, HashSet<string> used)
    {
        string[] of = kind switch { 0 => ["Little Sandy", "Cottonwood", "Bad Medicine", "Sweetgrass", "Muddy", "North Fork", "Lost Horse", "Powderhorn", "Willow", "Big Elk", "Stony", "Tongue"], 1 => ["Widow", "Mirror", "Crane", "Bitter", "Two Loon", "Sorrow", "Blue", "Heron"], 2 => ["Medicine", "Bald", "Wolf Tooth", "Saddle", "Crow", "Granite", "Thunder", "Broken Back", "Shining"], 3 => ["Black Pine", "Elkhorn", "Lodgepole", "Deadfall", "Owl", "Whispering", "Bear", "Longshadow"], _ => ["Alkali", "Rattlesnake", "Jornada", "Red", "Thirsty", "Buzzard", "Cinder"] };
        for (var i = 0; ; i++) { var o = i > 40 || r.Chance(0.25f) ? Last(r) : r.Pick(of); var n = kind switch { 0 => o == "North Fork" ? "The North Fork" : o + (r.Chance(0.4f) ? " Creek" : " River"), 1 => r.Chance(0.3f) ? "Lake " + Last(r) : o + " Lake", 2 => o + (r.Chance(0.5f) ? " Range" : " Mountains"), 3 => o + (r.Chance(0.6f) ? " Woods" : " Forest"), _ => o + (r.Chance(0.6f) ? " Flats" : " Desert") }; if (used.Add(n)) return n; }
    }
    public static string CountyName(Rng r, HashSet<string> used)
    {
        string[] of = ["Calloway", "Sweetwater", "Brazos", "Harker", "Lodgepole", "Medicine Bow", "Sublette", "Cimarron", "Pike", "Dawes", "Prairie Dog", "Fremont", "Lone Elk", "Custis", "Niobrara", "Granger", "Bitter Creek", "Lincoln", "Red Willow", "Sheridan", "Antelope", "Garfield", "Smoky Hill", "Meade", "Verdigris", "Colfax", "Greasewood", "Larimer", "Two Rivers", "Hancock"]; for (var i = 0; ; i++) { var n = r.Pick(of) + " County"; if (i > 60) n = Last(r) + " County"; if (used.Add(n)) return n; }
    }
    public static string RoadStory(Rng r, string name, string a, string b) => r.Pick(new[]
    {
        $"Surveyed in {r.I(1858, 1881)} by a man who was paid by the mile, which explains the bends.", $"Cattle made it before people did. The first herd came through to {b} in {r.I(1866, 1881)}.", $"The mail went this way twice a week until the rider was found sitting upright at the halfway stone, dead a day.",
        $"The women of {a} cut it themselves in {r.I(1872, 1884)} after the council had talked about it for three years.", $"It follows an older path that was here before any of the towns, worn by people nobody in {a} thought to write down.", $"A circus once came down it bound for {b}. One elephant is still unaccounted for."
    });
    public static string TownStory(Rng r, Town t, string founder) => t.Kind switch
    {
        "city" => $"{founder} sold the first lots from a tent in {t.FoundedYear}. The railroad came, then the iron works, and now the council talks of electric light in every street.",
        "cattle" => $"Founded in {t.FoundedYear} when {founder} fenced a spring and charged drovers a nickel a head to water.", "mining" => $"{founder} tripped over the vein in {t.FoundedYear} while chasing a mule. There are more holes than houses.",
        "farming" => $"Eleven families settled here in {t.FoundedYear} under {founder}, who promised rain. Some years there is some.", _ => $"A lumber camp that forgot to move on. {founder} raised the first bunkhouse in {t.FoundedYear}.",
    };
    public static string Backstory(Rng r, Person p, Town t) => r.Pick(new[]
    {
        $"Came west from {From(r)} with a trunk and a cough.", $"Lost a farm in {From(r)} to the bank and has not trusted one since.", $"Was born within sight of {t?.Name ?? "nowhere"} and means to die there.", $"Ran off from a seminary in {From(r)}.",
        $"Came to lay railroad track and stayed when the track moved on.", $"Buried a first family in {From(r)} and does not speak of it.", $"Won the fare out here at cards.", $"Followed a brother who was never found.", $"Answered an advertisement that turned out to be half true.", $"Served in the cavalry and still wakes before the bugle.", $"Walked most of the way from {From(r)}.", "Was a circus rigger until the fall.",
    });
    static string From(Rng r) => r.Pick(new[] { "Ohio", "Kentucky", "Bavaria", "County Cork", "Pennsylvania", "Missouri", "Sonora", "Georgia", "Norway", "Canton", "Illinois", "Sicily", "New York", "Tennessee", "Vermont", "Texas" });

    // ------------------------------------------------------------------ the dead, the papers

    public static readonly string[] Holdups = ["Hands up! Nobody has to be a hero.", "Money. Slowly.", "Evening. This is a robbery.", "Reach for the sky, friend.", "Let's have it, and no speeches.", "Empty the pockets and you'll see supper."];
    static readonly string[] Cries = ["You'll regret that!", "Come on, then!", "That's the last time!", "I've had enough of you!", "You want it? Here it is!", "Draw, damn you!"];
    public static string FightCry(Rng r) => r.Pick(Cries);

    public static string Epitaph(Rng r, Person p, World w)
    {
        var kids = p.Kids.Count > 0; var pro = p.Female ? "She" : "He"; var c = p.Cause ?? "";
        if (p.Age(p.DiedDay) < 14) return r.Pick(new[] { "Safe in the arms of Jesus", "Too good for this country", "Our lamb" });
        if (c.Contains("shot")) return r.Pick(new[] { $"{pro} drew second", "Called to a higher court", "Shot, but not forgotten", $"{pro} never saw it coming, which was a mercy" });
        if (c.Contains("drank") || p.Thirst > 0.8f) return "At last, a dry county"; if (c.Contains("starved")) return "The harvest came too late"; if (c.Contains("froze")) return "Gone where it is warm"; if (c.Contains("train")) return "Looked left";
        if (p.Calling == Trade.Outlaw) return "Paid in full"; if (kids) return r.Pick(new[] { $"Beloved {(p.Female ? "mother" : "father")}", "Rest now, the work is done", $"{pro} kept us all fed" });
        return r.Pick(new[] { "Rest in peace", "Came far", "Asleep in the valley", $"A good {Specs.TradeName(p.Calling)}", $"{pro} owed no one", "Known to God", "Home is the traveler" });
    }

    public static string Headline(Rng r, WorldEvent e, World w)
    {
        var who = w.P(e.Who)?.Last?.ToUpperInvariant() ?? "PERSON UNKNOWN"; var whom = w.P(e.Whom)?.Last?.ToUpperInvariant() ?? ""; var t = w.T(e.Town)?.Name.ToUpperInvariant() ?? "THE TERRITORY"; var pl = w.B(e.Place)?.Biz?.Name.ToUpperInvariant();
        return e.Kind switch
        {
            Ev.Killing => r.Pick(new[] { $"{whom} SLAIN", $"MURDER IN {t}", $"SHOTS FIRED, {whom} DEAD", $"{t} MOURNS {whom}" }), Ev.Death => r.Pick(new[] { $"{whom} IS DEAD", $"DEATH OF {whom}" }), Ev.Robbery => r.Pick(new[] { "HIGHWAY ROBBERY", "TRAVELER ROBBED AT GUNPOINT" }), Ev.ShopRobbery => $"DARING RAID ON {pl ?? t}", Ev.Assault => "OUTRAGE UPON A CITIZEN", Ev.Theft => r.Pick(new[] { "THIEF ABOUT", "PROPERTY GONE ASTRAY" }),
            Ev.Land => r.Pick(new[] { "MORE LAND UNDER THE PLOW", "SOD TO BE BROKEN", "LAND CHANGES HANDS" }), Ev.Birth => "A NEW CITIZEN", Ev.Wedding => "WEDDING BELLS", Ev.Arrest => "BEHIND BARS", Ev.Built => "GROUND IS BROKEN", Ev.Opened => $"NOW OPEN: {pl ?? "NEW CONCERN"}", Ev.Closed => $"{pl ?? "A BUSINESS"} SHUTS ITS DOORS", Ev.Shortage => $"{Goods.Name((G)Math.Clamp((int)e.Amount, 0, Goods.N - 1)).ToUpperInvariant()} SCARCE, PRICES CLIMB", Ev.Glut => "RELIEF AT THE COUNTER",
            Ev.Storm => "STORM LASHES TERRITORY", Ev.Drought => "NOT A DROP", Ev.Flood => "RIVERS OVER THEIR BANKS", Ev.Hail => "HAIL FLATTENS THE CROP", Ev.Tornado => r.Pick(new[] { "TORNADO!", "DEATH FROM THE SKY", "A FUNNEL ON THE PLAIN" }), Ev.Frost => "FROST TAKES THE CROP", Ev.Wolves => "WOLVES AMONG THE HERD", Ev.Gang => "OUTLAW NEWS", Ev.Paved => $"PROGRESS UNDERFOOT IN {t}", Ev.Lamps => "LET THERE BE LIGHT", Ev.Blackout => $"{t} IN DARKNESS", Ev.Bounty => r.Pick(new[] { "REWARD OFFERED", "WANTED" }), Ev.Rich => "A HORSELESS MARVEL", Ev.Arrival => "ARRIVALS BY RAIL", Ev.Hired => "A SKILLED HAND ARRIVES", Ev.Sick => "FEVER REPORTED", Ev.Trade => "CHANGE OF HANDS", Ev.Fight => e.Whom < 0 ? "SHOTS IN THE STREET" : "FISTICUFFS",
            Ev.Blast => r.Pick(new[] { $"EXPLOSION SHAKES {t}", "DYNAMITE OUTRAGE", $"{pl ?? "HOUSE"} IN RUINS" }), Ev.Broke => "WANTON DAMAGE",
            Ev.Unrest => r.Pick(new[] { $"BREAD, CRIES {t}", $"UNRULY CROWD IN {t}", "THE PRICE OF A LOAF" }), Ev.Cavein => r.Pick(new[] { $"DISASTER AT {pl ?? "THE MINE"}", "THE MOUNTAIN COMES DOWN", "MEN UNDER THE ROCK" }),
            Ev.Wire => r.Pick(new[] { "TELEGRAPH SILENT", "THE WIRE IS DOWN" }), Ev.Stage => r.Pick(new[] { "BY COACH", "THE STAGE LINE" }), Ev.StageRobbed => r.Pick(new[] { "STAGECOACH HELD UP", "STAND AND DELIVER", "ROAD AGENTS STOP THE STAGE" }),
            _ => "ITEM",
        };
    }

    public static string Advert(Rng r, Town t, World w)
    {
        var l = new List<string>(); foreach (var b in w.Buildings) { if (b.Town != t.Id || b.Biz == null || b.Biz.Closed || !b.Done) continue; foreach (var s in b.Biz.Slots) if (s.Worker < 0) { l.Add($"{b.Biz.Name} seeks a {Specs.TradeName(s.Trade)}, {Goods.Money(s.Wage)} a day."); break; } if (b.Spec.Sells.Length > 0 && r.Chance(0.25f)) { var g = r.Pick(b.Spec.Sells); if (b.Stock[(int)g] > 3) l.Add($"{Goods.Name(g)} at {b.Biz.Name}, {Goods.Money(w.Ask(b, g))}."); } if (b.ForSale) l.Add($"For sale: {b.Biz.Name}, apply within."); }
        if (r.Chance(0.5f)) l.Add(r.Pick(new[] { "Lost: one mule, answers to nothing.", "Dr. Pettibone's Nerve Tonic cures gout, melancholy and baldness.", "Widower seeks wife. Must own oxen.", "Found: glass eye, blue. Enquire at this office.", "Piano lessons. No drunkards.", "The undersigned is no longer responsible for the debts of his brother." }));
        return l.Count == 0 ? null : string.Join(" ", l.OrderBy(_ => r.F()).Take(3));
    }

    // ------------------------------------------------------------------ talk

    public static string Smalltalk(Rng r, Person a, Person b, WorldEvent news, World w)
    {
        if (news != null && r.Chance(0.75f)) return (a.Social > 0.6f ? r.Pick(new[] { "Did you hear? ", "You won't believe it. ", "Word is, " }) : r.Pick(new[] { "They say ", "I heard ", "Heard it at the store: " })) + Gist(news, w);
        var like = a.LikeOf(b.Id); if (like < -0.3f) return r.Pick(new[] { "I've nothing to say to you.", $"Out of my way, {b.Last}.", "Hmph." }); if (a.With(b.Id).Love > 0.4f) return r.Pick(new[] { $"You look well, {b.First}.", "I was hoping I'd see you.", "Walk with me a while?" });
        if (a.Food < 0.3f) return "I could eat a saddle."; if (a.Drunk > 0.4f) return r.Pick(new[] { "You're my best friend. You know that?", "Who moved the street?", "I'm not drunk. The town is crooked." }); if (w.Sky.Rain > 0.3f) return r.Pick(new[] { "Good for the corn, I suppose.", "Wet enough for you?" }); if (w.Sky.DryDays > 7) return "If it doesn't rain soon, I don't know."; if (w.TempAt(a.Pos) > 32) return "Hot as a forge out here."; if (w.TempAt(a.Pos) < 0) return "My fingers don't believe in spring.";
        var t = w.T(a.Town); if (t != null && t.Fear > 0.5f) return "I keep the door barred these nights."; if (t != null && t.Temper > 0.4f && r.Chance(t.Temper)) return a.Money < 400 ? r.Pick(new[] { "We had potatoes again. Without the potatoes.", "I pawned the clock. The children still ask what time it is.", "They weigh the flour with a thumb on the scale.", "Somebody is getting fat on this, and it isn't us." }) : r.Pick(new[] { "This town is one bad week from breaking windows.", "I heard shouting outside the store again.", "A dollar bought a week, once.", "I'd not want to be a storekeeper this month." }); foreach (var g in new[] { G.Bread, G.Meat, G.Coal, G.Ammo, G.Nails, G.Whiskey }) if (t != null && w.PriceIn(t.Id, g) > Goods.Of(g).Price * 1.8f && r.Chance(0.3f)) return $"Have you seen what they want for {Goods.Name(g).ToLowerInvariant()}?"; if (a.DaysJobless > 4) return "Know anybody hiring?"; if (a.DaysUnpaid > 0) return "They still owe me wages.";
        return r.Pick(new[] { $"Morning, {b.First}.", $"How's the family, {b.First}?", "Can't complain. Wouldn't help.", Cal.Year(w.Day) == 1899 ? "New century next year. Think of that." : "They say the whole country will be fenced before we're old.", "That was some sunset last night.", "My back's telling me it'll turn.", "They'll have wires on every house soon.", "Same as ever, I guess." });
    }

    /// <summary>One line of gossip, worn down the way gossip is.</summary>
    public static string Gist(WorldEvent e, World w)
    {
        var who = e.Masked ? "some masked stranger" : w.P(e.Who)?.Name ?? "somebody"; var whom = w.P(e.Whom)?.Name ?? "somebody"; var t = w.T(e.Town)?.Name ?? "the territory"; var pl = w.B(e.Place)?.Biz?.Name ?? t;
        return e.Kind switch
        {
            Ev.Killing => $"{who} killed {whom} over in {t}.", Ev.Death => $"{whom} is dead, over in {t}.", Ev.Robbery => $"{whom} got robbed on the road.", Ev.ShopRobbery => $"they hit {pl} for {Goods.Money(e.Amount)}.", Ev.Assault => $"{who} went for {whom} in broad day.", Ev.Theft => $"{who} is a thief.", Ev.Wedding => $"{who} and {whom} got married.", Ev.Birth => $"the {w.P(e.Who)?.Last} baby came.", Ev.Arrest => $"they've locked up {whom}.", Ev.Closed => $"{pl} has shut.", Ev.Unrest => $"there's been a crowd shouting over the price of bread in {t}.", Ev.Cavein => $"the roof came down at {pl}.", Ev.Opened => $"{pl} has opened.",
            Ev.Shortage => $"{Goods.Name((G)Math.Clamp((int)e.Amount, 0, Goods.N - 1)).ToLowerInvariant()} will be dear until somebody sorts it out.", Ev.Blackout => $"the lamps are out in {t}.", Ev.Rich => $"{who} has bought one of those motor carriages.", Ev.Bounty => $"there's money on {w.P(e.Who)?.Name ?? "somebody"}'s head.", Ev.Wolves => "wolves are taking cattle again.", Ev.Built => $"they're putting something up in {t}.", Ev.Fight => e.Whom < 0 ? $"{who} let off a gun in the street, at nothing." : $"{who} and {whom} had words, and then fists.", Ev.Gang => e.Text.Length < 90 ? char.ToLowerInvariant(e.Text[0]) + e.Text[1..] : "that gang is about again.", Ev.Sick => $"{who} has the fever.",
            _ => e.Text.Length < 110 ? e.Text : e.Text[..100] + "...",
        };
    }
}

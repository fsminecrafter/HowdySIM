using System.Numerics;

namespace HowdySim.Sim;

/// <summary>What the territory has brought in over the last twelve days, good by good, so that a price can be explained.</summary>
public sealed class Output
{
    public const int Days = 12;
    public int Head, Runs; public int[][] Made = new int[Days][]; public int[] Game = new int[Days], Beef = new int[Days]; public long[] Was;
    /// <summary>How much of a good was made in the six days before the last <paramref name="skip"/> days.</summary>
    public int Of(G g, int skip = 0) { var n = 0; for (var i = 0; i < 6; i++) if (Made[(Head + Days * 2 - i - skip) % Days] is { } d && (int)g < d.Length) n += d[(int)g]; return n; }
    public int Sum(int[] a, int skip = 0) { var n = 0; for (var i = 0; i < 6; i++) n += a[(Head + Days * 2 - i - skip) % Days]; return n; }
}

/// <summary>People who have had enough, gathered in front of a shop.</summary>
public sealed class Crowd { public int Town, Shop, Lead; public double Since; public List<int> Who = new(); public int Stage; }

/// <summary>Good and bad winters, what a day's food costs against a day's pay, and what people do when it costs too much.</summary>
public sealed partial class World
{
    public Output Book = new(); public Roll<Crowd> Crowds = new();

    // ------------------------------------------------------------------ winters

    /// <summary>How hard the winter is that begins in this year: 0 is mild, 1 the worst anybody remembers.</summary>
    public float WinterOf(int year) => year == 1886 ? 1 : year < Cal.Begins ? 0.33f : MathF.Pow(Mx.Hash01(year, Seed, 4471), 1.3f); // the winter of 1886 buried the herds of half the West
    /// <summary>The winter we are in, or the one that comes next.</summary>
    public float Winter => WinterOf(Cal.Month(Day) < 5 ? Cal.Year(Day) - 1 : Cal.Year(Day));
    /// <summary>Degrees the winter puts on or takes off, from its first cold nights in October until it lets go in spring. A hard one also stays longer.</summary>
    float Bite()
    {
        var x = (float)((Time / 1440 + Cal.AbsDay(0)) / Cal.DaysPerMonth % 12); x = (x + 3.5f) % 12; if (x > 8.4f) return 0; /* months since the middle of September */ var hard = Winter;
        return Mx.Lerp(3, -6, hard) * Mx.Smooth(0.2f, 2.6f - hard * 1.2f, x) * (1 - Mx.Smooth(5.6f + hard * 0.9f, 7.0f + hard * 1.2f, x));
    }

    // ------------------------------------------------------------------ the day's reckoning

    void DaySeasons()
    {
        var made = Ledger.Made; if (Book.Was == null || Book.Was.Length != made.Length) { Book.Was = (long[])made.Clone(); }
        else { var day = new int[made.Length]; for (var i = 0; i < day.Length; i++) day[i] = (int)(made[i] - Book.Was[i]); Book.Made[Book.Head] = day; Array.Copy(made, Book.Was, made.Length); Book.Runs++; Book.Head = (Book.Head + 1) % Output.Days; Book.Game[Book.Head] = Book.Beef[Book.Head] = 0; Book.Made[Book.Head] = null; }
        if (Cal.Month(Day) == 8 && Cal.Month(Day + 1) == 9)
        {
            var w = Winter; if (w > 0.6f) Happen(Ev.Frost, "The old hands say the deer have thick coats and the geese went early. They are laying in coal and flour for a long winter.", 0.6f, S / 2f, S / 2f, town: -1); else if (w < 0.2f) Happen(Ev.Glut, "The old hands expect a soft winter. The geese are in no hurry.", 0.3f, S / 2f, S / 2f, town: -1);
        }
        foreach (var t in Towns) if (t.Pop > 0) DayMood(t);
    }
    /// <summary>What it costs to eat for a day, in cents, buying whatever fills a stomach for the least.</summary>
    public long DayFood(Town t) { var best = float.MaxValue; foreach (var g in Goods.Food) { var at = false; foreach (var b in Buildings) if (b.Town == t.Id && b.Biz is { Closed: false } && b.Done && Free(b, g) > 3 && (Produces(b, g) || Stocks(b, g))) { at = true; break; } if (at) best = MathF.Min(best, PriceIn(t.Id, g) / Goods.Of(g).Meals); } return best == float.MaxValue ? 60 : (long)MathF.Round(best * 1.8f); }

    void DayMood(Town t)
    {
        long pay = 0; int hands = 0, grown = 0, hungry = 0, cold = 0, homes = 0; var purses = new List<long>(); foreach (var b in Buildings) { if (b.Town != t.Id) continue; if (b.Biz != null) foreach (var s in b.Biz.Slots) if (Other(s.Worker)) { pay += s.Wage; hands++; } if (b.Biz == null && b.Folk.Count > 0 && !Ours(b.Owner)) { homes++; if (TempAt(t) < 2 && b.Fuel <= 0 && b.Stock[(int)G.Coal] + b.Stock[(int)G.Log] == 0) cold++; } }
        foreach (var p in People) if (p.Alive && !p.IsPlayer && !p.Gone && p.Town == t.Id && p.Gang < 0) { if (p.Food < 0.22f) hungry++; if (!p.Adult(Day)) continue; grown++; purses.Add(p.Money); } if (grown == 0) return; purses.Sort(); t.Purse = purses[purses.Count / 2];
        var wage = hands > 0 ? pay / (float)hands : 150; t.Dear = DayFood(t) * 2.2f / wage; /* a worker feeds a little more than one other mouth */ var idle = t.Founder < 0 ? t.Jobless : Math.Max(0, t.Jobless - 5 - 3 * Projects.Count(p => !p.Done && p.Town == t.Id)); /* where everything is being built there is day work for whoever wants it */ var fed = t.Founder >= 0 && Pot(t) > grown * 2; var worst = (fed ? 0.3f : 0.95f) * Mx.Smooth(0.27f, 0.85f, t.Dear) * (t.Purse > 6000 ? 0.55f : t.Purse < 800 ? 1.15f : 1) + 1.6f * MathF.Max(0, hungry / (float)grown - 0.06f) + 0.7f * MathF.Max(0, idle / (float)grown - 0.1f) + 0.35f * cold / Math.Max(1, homes) + 0.18f * t.Fear;
        if (t.Founder >= 0) worst *= 0.25f + 0.75f * Mx.Smooth(4, 24, Day - t.Born); /* they knew it would be hard at first */ t.Temper += (Mx.Sat(worst) - t.Temper) * 0.3f; if (t.Temper > 0.5f && Day - t.LastCrowd > 5 && !Crowds.Exists(c => c.Town == t.Id)) t.Restless = true;
    }
    public static string TemperOf(Town t) => t.Temper switch { < 0.12f => "in good heart", < 0.28f => "easy enough", < 0.45f => "grumbling", < 0.62f => "bitter", _ => "close to breaking something" };
    public static string PurseOf(Town t) => t.Purse switch { < 500 => "poor", < 2500 => "getting by", < 9000 => "comfortable", _ => "well off" };

    // ------------------------------------------------------------------ bread, and what people do about it

    /// <summary>The shop whose food costs the most, of those people can walk to.</summary>
    Building Dearest(Town t) { Building at = null; var top = 0f; foreach (var b in Buildings) if (b.Town == t.Id && b.Kind is BKind.Store or BKind.Bakery && b.Done && b.Biz is { Closed: false } && OpenNow(b)) foreach (var g in Goods.Food) if (Free(b, g) > 5) { var k = b.Biz.Mult[(int)g] + Free(b, g) * 0.002f; if (k > top) { top = k; at = b; } } return at; }

    void HourCrowds(int hour)
    {
        if (hour is not (16 or 17)) return; foreach (var t in Towns)
        {
            if (!t.Restless || t.Alert >= 7 || Sky.Storm > 0.5f || !R.Chance(0.5f)) continue; if (Dearest(t) is not { } shop) continue; var c = new Crowd { Town = t.Id, Shop = shop.Id, Since = Time }; Person lead = null; var fit = 0f;
            foreach (var p in People) if (p.Alive && !p.IsPlayer && p.Town == t.Id && p.Gang < 0 && p.Adult(Day) && p.JailUntil < Time && p.FoeUntil < Time && p.Pose != Pose.Sleep && !IsLaw(p) && p.Job != shop.Id && p.Money < 6000 && !(p.Job >= 0 && Fronted(B(p.Job).Kind)) && Vector2.Distance(p.Pos, shop.Center) < 230 && c.Who.Count < 16 && R.Chance(0.25f + p.Temper * 0.5f + (p.Food < 0.4f ? 0.3f : 0))) { c.Who.Add(p.Id); var s = p.Temper + p.Social * 0.6f + p.Brave * 0.6f; if (s > fit) { fit = s; lead = p; } }
            if (c.Who.Count < 5) continue; c.Lead = lead.Id; t.Restless = false; t.LastCrowd = Day; Crowds.Add(c); var n = 0; foreach (var id in c.Who) { var p = P(id); AbortHauls(p); var a = (n++ + 0.5f) / c.Who.Count * MathF.PI + shop.DirOf(-1, 0); var r = 2.6f + n % 3 * 1.3f; Do(p, $"shouting for bread outside {shop.Biz.Name}", Go(shop.ToWorld(shop.DoorU + MathF.Cos((n + 0.5f) / c.Who.Count * MathF.PI) * r * 1.3f, -2.6f - MathF.Sin((n + 0.5f) / c.Who.Count * MathF.PI) * r)), Wait(80, Pose.Wave, "crowd")); }
            Happen(Ev.Unrest, $"{c.Who.Count} people are standing outside {shop.Biz.Name} in {t.Name}, shouting about the price of food. {lead.Name} is doing the talking.", 0.6f, shop.Front.X, shop.Front.Y, lead.Id, place: shop.Id, town: t.Id);
        }
    }

    void TickCrowds()
    {
        if (Crowds.Count == 0 || !Due(10)) return; for (var i = Crowds.Count - 1; i >= 0; i--)
        {
            var c = Crowds[i]; var b = B(c.Shop); var t = T(c.Town); var on = c.Who.Select(P).Where(p => p is { Alive: true } && p.Plan.Count > 0 && Vector2.Distance(p.Pos, b.Front) < 14 && p.JailUntil < Time).ToList(); var past = Time - c.Since;
            if (on.Count > 0 && R.Chance(0.35f)) { var p = R.Pick(on); p.Dir = MathF.Atan2(b.Center.Y - p.Y, b.Center.X - p.X); Say(p, R.Pick(new[] { "We can't eat promises!", "A day's pay for a loaf!", "My children had turnips!", "Open those sacks!", "What are you keeping it for?", "Shame! Shame!", "Bread at an honest price!" }), 4); Gesture(p, Gest.Shout, 1.5f); }
            if (past < 45 || c.Stage > 0) { if (past > 150) Crowds.RemoveAt(i); continue; } c.Stage = 1; if (on.Count < 4 || b.Biz == null) { Crowds.RemoveAt(i); continue; }
            var law = PeopleNear(b.Front.X, b.Front.Y, 25).Count(p => p.Alive && !p.IsPlayer && IsLaw(p) && p.Pose != Pose.Sleep); var lead = P(c.Lead); if (lead is not { Alive: true } || !on.Contains(lead)) lead = on.MaxBy(p => p.Temper);
            if (R.Chance(t.Temper * 1.3f - 0.42f - law * 0.13f))
            {
                // the first stone, and then everybody
                var wins = Shell.Windows(b); for (var w = 0; w < wins.Count; w++) if (wins[w].Side == 0 && wins[w].Level == 0) Smash(b, w, true); long worth = 0; var took = 0; foreach (var p in on) foreach (var g in Goods.Food) { var n = Math.Min(Free(b, g), R.I(2, 5)); if (n <= 0) continue; worth += Goods.Of(g).Price * Move(b.Stock, p.Inv, g, n); took++; Do(p, "running off with bread", In(p.Home >= 0 ? p.Home : b.Id, Spot.Stand, 0, true), new PlanStep(Step.Eat)); break; }
                Crime(lead, Ev.Unrest, $"A crowd led by {lead.Name} broke the windows of {b.Biz.Name} in {t.Name} and carried off {Goods.Money(worth)} worth of food.", 1500, b.Front.X, b.Front.Y, b.Biz.Owner, b.Id); t.Temper *= 0.75f; t.Fear = Math.Min(1, t.Fear + 0.12f); if (took > 0) t.CheapTill = Day + 2;
            }
            else
            {
                t.CheapTill = Day + 4; t.Temper *= 0.62f; var given = 0; if (t.Treasury > 6000) foreach (var p in on) if (p.Money < 300) { t.Treasury -= 60; p.Money += 60; given++; } foreach (var p in on) if (p.Plan.Count > 0) p.Plan.Clear(); if (PeopleNear(b.Center.X, b.Center.Y, 14).FirstOrDefault(q => q.In == b.Id && q.Job == b.Id && q.Alive && !q.IsPlayer) is { } k) Say(k, "All right! All right. Down it comes.", 5);
                Happen(Ev.Unrest, $"{b.Biz.Name} in {t.Name} has given way to the crowd and marked its food down{(given > 0 ? $". The town gave {given} of them the price of a supper" : "")}.", 0.5f, b.Front.X, b.Front.Y, lead.Id, place: b.Id, town: t.Id);
            }
        }
    }

    // ------------------------------------------------------------------ prices

    /// <summary>What sellers add because they can count: a thin granary, or a harvest that has just died in the field.</summary>
    /// <summary>Venison is what keeps the price of beef honest. When little game has come in for a week the ranchers know it.</summary>
    float Venison() => Book.Runs < 3 ? 1 : 1 + 0.32f * (1 - Mx.Smooth(0.1f, 0.9f, Book.Sum(Book.Game, 1) * 6f / Math.Min(6, Book.Runs) / MathF.Max(40, People.Count * 0.28f)));
    float Worry(G g) => g == G.Meat ? Venison() : g is G.Wheat or G.Flour or G.Bread or G.Corn or G.Vegetables or G.Canned ? 1 + 0.55f * (1 - Mx.Smooth(0.25f, 0.9f, FoodDays / MathF.Max(1, FoodGoal))) : 1;
    /// <summary>A crop is lost. Whoever still has grain knows it by evening.</summary>
    void Blighted(Field f) { var g = (int)GoodOf(f.Crop); var part = 1f / Math.Max(1, Fields.Count(x => x.Crop == f.Crop && x.State.Contains((byte)1))); foreach (var i in f.Crop == Crop.Wheat ? new[] { g, (int)G.Flour, (int)G.Bread } : new[] { g }) Scare[i] = MathF.Min(0.7f, Scare[i] + 0.15f + part); }

    void Bagged(Animal a) { if (Stocky(a.Kind)) Book.Beef[Book.Head] += a.MeatLeft; else Book.Game[Book.Head] += a.MeatLeft; }
    /// <summary>How much of a town's anger gets into this one's fists.</summary>
    float Bitter(Person p) => T(p.Town) is { } t && !p.IsPlayer ? t.Temper : 0;
    public int Deer { get { var n = 0; foreach (var a in Animals) if (a is { Dead: false, Kind: Species.Deer }) n++; return n; } }

    /// <summary>One line on why a thing costs what it does.</summary>
    public string Why(G g)
    {
        double sum = 0; var n = 0; foreach (var t in Towns) if (t.Pop > 0) { sum += PriceIn(t.Id, g) / (double)Goods.Of(g).Price; n++; } var k = n == 0 ? 1 : sum / n; var name = Goods.Name(g); var are = Plural(g) ? "are" : "is"; int now = Book.Of(g, 1), was = Book.Of(g, 7); var known = Book.Runs >= 6;
        string Rate() => !known || now + was == 0 ? "" : Book.Runs < 12 ? $" {now} made in the last six days." : $" {now} made in the last six days, {was} in the six before.";
        var dear = k > 1.42; var cheap = k < 0.8; if (Crowds.Count > 0 && Goods.Of(g).Meals > 0 && T(Crowds[0].Town) is { } angry) return $"There is a crowd in {angry.Name} shouting about it.";
        if (Specs.Makers(g) is { Length: > 0 } makers && Makers(g) == 0) return $"Nobody is left in the territory who makes {(Plural(g) ? "them" : "it")}. What there is comes by train, or is the last of the old stock.";
        if (dear) foreach (var b in Buildings) if (b.Biz is { Fallen: > 0 } && Produces(b, g)) return $"The roof has come down at {b.Biz.Name}, and nothing comes out until it is dug clear.{Rate()}";
        if (dear && g is not G.Coal && Ore(g) is var ore and not G.Count) foreach (var b in Buildings) if (b.Biz is { Fallen: > 0 } && Produces(b, ore)) return $"{Goods.Name(ore)} {(Plural(ore) ? "are" : "is")} short: the roof has come down at {b.Biz.Name}.";
        if (g is G.Meat or G.Hide)
        {
            var deer = Deer; int game = Book.Sum(Book.Game, 1), beef = Book.Sum(Book.Beef, 1), lodges = 0; foreach (var b in Buildings) if (b.Kind == BKind.Trapper && b.Biz is { Closed: false } && !b.Ruined) foreach (var s in b.Biz.Slots) if (P(s.Worker) is { Alive: true }) lodges++;
            var head = lodges == 0 ? "There is nobody left who hunts for a living." : deer < 34 ? $"Deer are getting scarce, and the hunters let the last of them be." : dear ? "More is eaten than the hunters and the ranches bring in." : cheap ? "The hunters have done well." : "The hunters and the ranches keep up."; return known ? $"{head} In six days {game} {(game == 1 ? "cut" : "cuts")} of game and {beef} of beef." : head;
        }
        if (g is G.Bread or G.Flour or G.Wheat or G.Corn or G.Vegetables or G.Canned)
        {
            var m = Cal.Month(Day); var lost = Scare[(int)g] > 0.12f; var left = $"There is food for {FoodDays:0} days in the territory{(FoodDays < FoodGoal * 0.7f ? $", and there ought to be {FoodGoal:0}" : "")}."; if (lost) return $"A crop has died in the field, and every seller knows it. {left}"; if (!dear) return left + Rate();
            return (Sky.Temp < 3 && m is >= 9 or <= 3 ? Winter > 0.6f ? "The winter is a hard one, and nothing grows." : "Nothing grows in the cold." : Sky.DryDays > 6 ? "The fields are dry." : "The shelves empty faster than they are filled.") + " " + left;
        }
        if (g == G.Coal) return (Sky.Temp < 6 ? "Every stove in the territory is burning it." : dear ? "The pits are not keeping up." : "The pits keep up with the stoves.") + Rate();
        if (Scare[(int)g] > 0.3f) return $"Somebody who made {(Plural(g) ? "them" : "it")} is dead, and the sellers are nervous."; if (Goods.Of(g).Import && now + was == 0) return dear ? $"{name} {(Plural(g) ? "come" : "comes")} by train, and the last one did not bring enough." : $"{name} {(Plural(g) ? "come" : "comes")} by train.";
        if (dear && Ore(g) is var raw and not G.Count && MeanOf(raw) > 1.42f) return $"{Goods.Name(raw)} {(Plural(raw) ? "are" : "is")} dear, and {(Plural(g) ? "these are" : "this is")} made of it.{Rate()}"; if (known && was > 4 && now < was * 0.6f) return $"Less of it is being made.{Rate()}"; return (dear ? $"{name} {are} wanted by more people than can have {(Plural(g) ? "them" : "it")}." : cheap ? "There is more about than anybody wants." : "The usual price.") + Rate();
    }
    float MeanOf(G g) { float sum = 0; var n = 0; foreach (var b in Buildings) if (b.Biz != null && Open(b) && (Produces(b, g) || Stocks(b, g))) { sum += b.Biz.Mult[(int)g]; n++; } return n == 0 ? 1 : sum / n; }
    /// <summary>What a thing is chiefly made of.</summary>
    static G Ore(G g) { foreach (var s in Specs.All) foreach (var r in s.Recipes) if (r.Out.Length > 0 && r.Out[0].Good == g && r.In.Length > 0) return r.In[0].Good; return G.Count; }
}

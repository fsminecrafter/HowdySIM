using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>A place and an hour that somebody and a player have agreed on.</summary>
public sealed class Meeting
{
    public int Id, Who, With, Place = -1; public float X, Y; public double At, Since = -1, Met = -1, Seen = -1; // when they got there, when the two came together, and when the player was last beside them
    public string Spot = "", About = "", State = "agreed", Why = ""; public bool Told, Called, Quiet; // agreed, going, waiting, together, done, missed (the player did not come), failed (they did not), off
    [JsonIgnore] public bool Open => State is "agreed" or "going" or "waiting" or "together";
}

/// <summary>
/// Meeting somebody later. What is agreed on in talk is only written down here; when the time comes they set out on their own feet,
/// from wherever they are, and wait there. Work, wounds, a cell or a grave can keep them from it.
/// </summary>
public sealed partial class World
{
    public List<Meeting> Meetings = new(); public int NextMeeting;
    const int MeetingsKept = 40, MeetingsOpen = 6; const float Trudge = 0.8f; /* minutes to walk a metre, with the odd corner */

    public Meeting MeetingWith(Person q) { foreach (var m in Meetings) if (m.Who == q.Id && m.With == You && m.Open) return m; return null; }
    /// <summary>What a player has agreed to and is still to come, the next one first.</summary>
    public List<Meeting> MyMeetings() => Meetings.Where(m => m.With == You && m.Open && !m.Quiet).OrderBy(m => m.At).ToList();
    Meeting Bespoken(Person p) { foreach (var m in Meetings) if (m.Who == p.Id && m.State is "going" or "waiting" or "together") return m; return null; }

    /// <summary>In words: tonight at 8:00 PM.</summary>
    public string WhenIs(double at) { var d = Cal.Day(at); var h = Cal.Hour(at); return $"{(d == Day ? h >= 18 ? "tonight" : "today" : d == Day + 1 ? h >= 18 ? "tomorrow night" : "tomorrow" : d == Day - 1 ? "yesterday" : d > Day && d - Day < 7 ? $"on {Cal.Weekday(d)}" : $"on {Cal.Date(d)[..^6]}")} at {Cal.Clock(at)}"; }
    static float WayTo(Vector2 a, Vector2 b) => Vector2.Distance(a, b) * Trudge;

    /// <summary>Two people agree to meet. Refused when it could not be kept: a closed door, a shift, too far, too soon.</summary>
    public Deed Arrange(Person q, string place, int days, float hour, string about)
    {
        if (q is not { Alive: true } || q.IsPlayer) return Deed.No("Refused: nobody is there to agree."); if (q.Age(Day) < 16) return Deed.No("Refused: you are a child, and your people would not have it."); if (WithMe(q)) return Deed.No("Refused: you are travelling with them already."); if (q.LikeOf(You) < -0.35f && q.With(You).Fear < 0.6f) return Deed.No("Refused: you want nothing to do with them.");
        if (hour is < 0 or >= 24 || days is < 0 or > 14) return Deed.No("Refused: say the hour from 0 to 23, and the day from 0 (today) to 14."); var at = (Day + days) * 1440.0 + hour * 60; if (at < Time + 5) return Deed.No($"Refused: it is {Cal.Clock(Time)} now, so that hour is over for today. For a day later, say day 1.");
        // where
        place = (place ?? "").Trim(); Building b = null; Vector2 to; string spot; var low = place.ToLowerInvariant();
        if (low is "" or "here") { b = B(q.In); to = b?.Front ?? q.Pos; spot = b != null ? NameOf(b) : PlaceName(q.X, q.Y); }
        else if (low is "my home" or "my place" or "home") { b = B(q.Home); if (b == null) return Deed.No("Refused: you have no home to ask them to."); to = b.Front; spot = NameOf(b); }
        else if (low is "their home" or "their place") { b = B(Player.Home) ?? (Me.RoomUntil > at ? B(Me.RoomAt) : null); if (b == null) return Deed.No("Refused: they have no home here."); to = b.Front; spot = NameOf(b); }
        else if (PlaceCalled(place, q) is { } called) { b = called; to = b.Front; spot = NameOf(b); }
        else if (Landmarks.Where(l => l.Name.Contains(place, StringComparison.OrdinalIgnoreCase) && Vector2.Distance(new(l.X, l.Y), q.Pos) < 450).MinBy(l => Vector2.Distance(new(l.X, l.Y), q.Pos)) is { } mark) { int x = (int)mark.X, y = (int)mark.Y + (int)MarkShape.Reach(mark) + 2; NearestOpen(ref x, ref y, 8); to = new(x + 0.5f, y + 0.5f); spot = mark.Name; }
        else return Deed.No($"Refused: there is no place called \"{place}\" within reach. Say here, my home, or the name of a business in town.");
        if (b != null && (b.Ruined || !b.Done || b.Harm is { Unfit: true })) return Deed.No("Refused: that place is no longer standing."); if (b != null && b.Biz == null && Specs.IsHome(b.Kind) && b.Id != q.Home && b.Id != Player.Home && b.Owner != You && b.Owner != q.Id) return Deed.No("Refused: that is somebody else's home. Name another place.");
        // when
        if (b?.Biz != null && b.Id != q.Home) { if (b.Biz.Closed) return Deed.No("Refused: it has closed for good."); var (o, c) = Hours(b, Cal.Day(at)); if (c <= o) return Deed.No($"Refused: {spot} does not open that day."); if (!Within(hour, o, c) || !Within(hour, o, c - 0.5f)) return Deed.No($"Refused: {spot} is open from {Clocked(o)} to {Clocked(c)}. Agree on an hour between."); }
        if (B(q.Job) is { Biz.Closed: false } job && SlotOf(q) is { } slot && job.Id != b?.Id && !(Cal.IsSunday(Cal.Day(at)) && RestsSunday(job.Kind))) { var (a, z) = Shift(job, slot, q); if (z > a && Within(hour, a - 0.5f, z)) return Deed.No($"Refused: you work at {job.Biz.Name} from {Clocked(a)} to {Clocked(z)}. Offer an hour outside that."); }
        if (hour is >= 0.5f and < 5 && BondStep(q) < 6) return Deed.No("Refused: you will be asleep at that hour. Offer another."); if (q.JailUntil > at) return Deed.No("Refused: you will still be locked up.");
        var far = Math.Min(WayTo(q.Pos, to), WayTo(B(q.Home)?.Center ?? q.Pos, to)); if (far > 420) return Deed.No("Refused: that is too far to go for a meeting. Name somewhere nearer."); if (Time + WayTo(q.Pos, to) > at + 45) return Deed.No($"Refused: you could not get there before {Cal.Clock(Time + WayTo(q.Pos, to))}. Offer a later hour.");
        var old = MeetingWith(q); if (Meetings.Exists(m => m != old && m.Open && m.Who == q.Id && Math.Abs(m.At - at) < 180)) return Deed.No("Refused: you are meeting somebody else around then. Offer another hour."); if (old == null && Meetings.Count(m => m.Open && m.With == You) >= MeetingsOpen) return Deed.No("Refused: they have agreed to meet too many people already."); if (old is { State: "together" }) { old.State = "done"; old = null; }
        about = (about ?? "").Trim().TrimEnd('.'); if (about.Length > 120) about = about[..120]; var n = old ?? new Meeting { Id = NextMeeting++, Who = q.Id, With = You }; if (old == null) { Meetings.Add(n); if (Meetings.Count > MeetingsKept) Meetings.Remove(Meetings.Find(m => !m.Open) ?? Meetings[0]); }
        n.Place = b?.Id ?? -1; n.X = to.X; n.Y = to.Y; n.Spot = spot; n.At = at; n.About = about; n.State = "agreed"; n.Since = n.Met = n.Seen = -1; n.Told = at - Time < 150; n.Called = false; n.Why = ""; Know(q, Player, 0.01f, 0.01f);
        Me.Journal.Add($"{Cal.Date(Day)}: {(old != null ? "now to meet" : "agreed to meet")} {q.Name} at {spot}, {WhenIs(at)}."); Toast($"You are to meet {q.First} at {spot}, {WhenIs(at)}."); return Deed.Done($"Agreed: you will be at {spot} {WhenIs(at)}, and they know it.");
    }

    /// <summary>It is not going to happen after all, and both of them know.</summary>
    public Deed CallOff(Person q) { if (MeetingWith(q) is not { } m) return Deed.No("Refused: nothing is agreed between you."); m.State = "off"; q.NextThink = Math.Min(q.NextThink, Time + 1); Me.Journal.Add($"{Cal.Date(Day)}: not meeting {q.Name} after all."); Toast($"You are not meeting {q.First} after all."); return Deed.Done("It is called off."); }

    /// <summary>Whether somebody is in a state to walk off to a meeting just now.</summary>
    bool AtLiberty(Person q) => q.JailUntil <= Time && q.Captor < 0 && q.Surrender <= 0 && q.FoeUntil <= Time && q.Bleed <= 0 && q.Health > 35 && q.Sick < 0.6f && q.Driving < 0 && !Engaged(q.Id) && !(q.Plan.Count > 0 && q.Plan[0].K is Step.Attack or Step.Rob or Step.RobShop or Step.Arrest or Step.Report or Step.Escort or Step.BoardTrain or Step.Stage or Step.Ride);
    string Hindrance(Person q) => q.JailUntil > Time ? "you were locked up" : q.Health <= 35 || q.Bleed > 0 ? "you were hurt" : q.Sick >= 0.6f ? "you lay in bed with a fever" : q.Driving >= 0 ? "you were out on the road with a wagon" : string.IsNullOrEmpty(q.Doing) ? "you could not get away" : $"something kept you: you were {q.Doing}";
    /// <summary>Whether somebody's words ask for a meeting later on.</summary>
    public static bool AsksToMeet(string said)
    {
        var l = " " + (said ?? "").ToLowerInvariant().Replace("'", "") + " "; foreach (var w in new[] { "nice to meet", "good to meet", "pleased to meet", "glad to meet", "pleasure to meet", "happy to meet" }) l = l.Replace(w, ""); bool Has(params string[] ws) { foreach (var w in ws) if (l.Contains(w)) return true; return false; }
        var when = Has("tonight", "later", "tomorrow", "evening", "oclock", " noon", "midnight", "afternoon", "this morning", "sundown", "sunset", "after work", " pm", " am ", "sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "next week"); return Has("meet me", "meet you", "meet up", "we meet", " meet again", "let us meet", "lets meet", "a meeting") || Has(" meet", "see you", "see me", "join me", "come by", "drop by", "come back", "wait for me", "be here", "be there", "a drink", "supper", "have dinner") && when;
    }
    /// <summary>For a narrator: whether this person would come, which is for their life to decide and not for a turn of phrase. Null when nobody asked.</summary>
    public string Invited(Person q, string said)
    {
        if (!AsksToMeet(said)) return null; var r = q.With(You); if (q.Age(Day) < 16) return "They are asking you to meet them later. You are a child and may not."; if (q.LikeOf(You) < -0.35f) return "They are asking you to meet them later. You cannot stand them, so you will not."; if (r.Fear > 0.6f) return "They are asking you to meet them later. You are afraid of them and would rather not."; if (Player.Bounty > 4000 && q.Gang < 0 && q.Honest > 0.5f && q.Knows.Exists(e => Events[e].Who == You)) return "They are asking you to meet them later. You will not meet somebody with a price on their head.";
        return $"They are asking you to meet them later, and you would come. It is an everyday thing here{(q.Spouse >= 0 ? ", also for married people," : "")} and needs no excuse. Settle it now with arrange_meeting, then say in your own way where and when you will be there. If they named no hour, name one yourself.";
    }
    /// <summary>They mind the counter at the very place they are to be met.</summary>
    bool AtTheirPost(Meeting m, Person q) => m.Place >= 0 && q.Job == m.Place && q.In == m.Place && q.Plan.Count > 0 && q.Plan[0].K == Step.Work;

    void TickMeetings()
    {
        foreach (var m in Meetings)
        {
            if (!m.Open) continue; var q = P(m.Who); var me = P(m.With); var seat = SeatOf(m.With); if (me is not { Alive: true } || seat == null) { m.State = "off"; continue; } using var _ = As(seat); if (seat.Left || me.Out) { if (Time > m.At + 60) m.State = "off"; continue; }
            if (!m.Told && !m.Quiet && m.At - Time < 120) { m.Told = true; Toast($"You are to meet {q?.First} at {m.Spot}, {WhenIs(m.At)}."); }
            var there = m.Place >= 0 && me.In == m.Place || me.In < 0 && Vector2.Distance(me.Pos, new(m.X, m.Y)) < (m.Place >= 0 ? 6 : 12);
            if (q is not { Alive: true } || q.Gone) { if (Time > m.At + 60) { m.State = "failed"; m.Why = "dead"; Toast(there ? $"You wait for {q?.First}, but nobody comes." : $"{q?.First} never came to {m.Spot}."); } continue; }
            if (WithMe(q)) { m.State = "done"; continue; } var came = m.Place >= 0 && q.In == m.Place || q.In < 0 && Vector2.Distance(q.Pos, new(m.X, m.Y)) < 4 && !(q.Plan.Count > 0 && q.Plan[0].K == Step.GoIn);
            switch (m.State)
            {
                case "agreed":
                    if (Time < m.At - WayTo(q.Pos, new(m.X, m.Y)) - 15) break; if (!AtLiberty(q)) { if (Time > m.At + 150) Failed(m, q, there); break; }
                    m.State = "going"; if (AtTheirPost(m, q)) break; AbortHauls(q); q.Plan.Clear(); q.Path = null; if (q.Pose is Pose.Sleep or Pose.Sit) q.Pose = Pose.Stand; q.NextThink = Time; break;
                case "going":
                    if (came) { m.State = "waiting"; m.Since = Time; if (q.Plan.Count > 0 && q.Plan[0].K is Step.Go) q.Plan.Clear(); } else if (Time > m.At + 150) Failed(m, q, there); break;
                case "waiting":
                    if (there && !Engaged(q.Id)) { Greet(m, q, me); break; } if (Conv?.With == q.Id) { Greet(m, q, me); break; }
                    if (!m.Called && Time >= m.At - 5) { m.Called = true; Toast($"{q.First} is waiting for you at {m.Spot}."); }
                    if (Time > Math.Max(m.At, m.Since) + 90 + 60 * Math.Clamp(q.LikeOf(m.With) - q.Temper * 0.5f, -0.5f, 1)) Missed(m, q, me); break;
                case "together":
                    if (Conv?.With == q.Id || me.In == q.In && Vector2.Distance(me.Pos, q.Pos) < 16) m.Seen = Time; if (Conv?.With == q.Id) break;
                    if (Time - m.Seen > 12 || Time - m.Met > 80) { m.State = "done"; if (Time - m.Seen < 2 && !AtTheirPost(m, q)) Say(q, R.Pick(new[] { "I had best be getting on. I'm glad you came.", "Well, it's time I went. Thank you for coming.", "I must be off. Let's do this again." }), 5); q.NextThink = Math.Min(q.NextThink, Time + 3); if (q.Plan.Count > 0 && q.Plan[0].K is Step.Wait) { q.Plan.Clear(); q.NextThink = Time + 3; } } break;
            }
        }
    }

    /// <summary>The two have found each other.</summary>
    void Greet(Meeting m, Person q, Person me)
    {
        var late = Time - Math.Max(m.At, m.Since); m.State = "together"; m.Quiet = false; m.Met = m.Seen = Time; var r = q.With(m.With); r.Trust = Math.Min(1, r.Trust + 0.06f); r.Like = Math.Min(1, r.Like + (late > 60 ? 0.02f : 0.05f)); q.Company = Math.Min(1, q.Company + 0.3f); q.Fun = Math.Min(1, q.Fun + 0.2f); me.Company = Math.Min(1, me.Company + 0.3f);
        Recollect(q, Dent.Kept, $"agreed to meet @ at {m.Spot}, and came", 0.25f); Me.Journal.Add($"{Cal.Date(Day)}: met {q.Name} at {m.Spot}, as agreed."); if (AtTheirPost(m, q) || Conv?.With == q.Id) return;
        q.Path = null; Do(q, $"meeting {me.First}", new PlanStep(Step.Back) { A = me.Id, Dur = 6, Text = late > 60 ? R.Pick(new[] { "There you are. I had nearly given you up.", "You took your time. I was about to go." }) : R.Pick(new[] { "There you are! I'm glad you came.", "You came. Good.", "Right on time. Sit down, sit down." }) });
    }
    void Missed(Meeting m, Person q, Person me)
    {
        m.State = "missed"; q.NextThink = Math.Min(q.NextThink, Time + 1); q.Plan.Clear(); Toast($"{q.First} waited for you at {m.Spot}, and has gone."); if (me.JailUntil > Time) { m.Why = "they were in jail"; return; } // nobody can hold that against them
        var r = q.With(m.With); r.Trust = Math.Max(0, r.Trust - 0.14f); r.Like = Math.Max(-1, r.Like - 0.04f - 0.07f * q.Temper); Recollect(q, Dent.Broke, $"agreed to meet @ at {m.Spot}, and never came", -0.35f); Me.Journal.Add($"{Cal.Date(Day)}: did not go to meet {q.Name} at {m.Spot}.");
    }
    void Failed(Meeting m, Person q, bool there) { m.State = "failed"; m.Why = Hindrance(q); Toast(there ? $"{q.First} has not come. Something must have kept them." : $"{q.First} could not come to {m.Spot}."); Me.Journal.Add($"{Cal.Date(Day)}: {q.Name} did not come to {m.Spot}."); }

    /// <summary>What somebody does who is on the way to a meeting, waiting there, or in the middle of it. False when something more pressing comes first.</summary>
    bool KeepMeeting(Person p)
    {
        if (Bespoken(p) is not { } m || !AtLiberty(p) || p.Food < 0.08f || P(m.With) is not { } me) return false; if (m.Place >= 0 && p.Job == m.Place && B(m.Place) is { Biz.Closed: false } own && SlotOf(p) is { } s && OnShift(p, own, s)) return false;
        var b = B(m.Place); var inside = b is { Ruined: false } && (b.Biz == null || p.Home == b.Id || OpenNow(b)); var doing = m.State == "going" ? $"off to meet {me.First}" : m.State == "waiting" ? $"waiting for {me.First}" : $"meeting {me.First}";
        if (m.State == "together" && me.In == p.In && me.Level == p.Level && Vector2.Distance(me.Pos, p.Pos) < 30) Do(p, doing, new PlanStep(Step.Back) { A = me.Id, Dur = 8 }); else { List<PlanStep> way = m.State == "going" && Vector2.Distance(p.Pos, new(m.X, m.Y)) > 900 ? Packed(p, Afoot(p.Pos, new(m.X, m.Y))) : []; if (inside) Do(p, doing, [.. way, In(b.Id, Spot.Seat), Wait(12, Pose.Sit)]); else Do(p, doing, [.. way, Go(new(m.X, m.Y)), Wait(12, Pose.Lean)]); } p.NextThink = Time; return true;
    }

    /// <summary>What a narrator has to know of it.</summary>
    string Agreed(Person q)
    {
        var s = Bargain(q); foreach (var m in Meetings) if (m.Who == q.Id && m.With == You)
        {
            var what = m.About.Length > 0 ? $" It is about this: {m.About}." : "";
            if (m.State == "together") s += $"You are meeting them right now at {m.Spot}, as the two of you agreed.{what}{(m.Met - m.At > 45 ? $" They kept you waiting for {(int)(m.Met - Math.Max(m.At, m.Since))} minutes." : "")} You came for this, so you have time for them.\n";
            else if (m.Open) s += $"You have agreed to meet them at {m.Spot}, {WhenIs(m.At)}.{what}\n";
            else if (m.State == "missed" && m.Why.Length > 0 && Time - m.At < 1440 * 6) s += $"You waited for them at {m.Spot} {WhenIs(m.At)}, but {m.Why} and could not come.\n";
            else if (m.State == "failed" && Time - m.At < 1440 * 6) s += $"You were to meet them at {m.Spot} {WhenIs(m.At)} and did not come: {m.Why}. You owe them a word about it.\n";
        }
        return s;
    }
}

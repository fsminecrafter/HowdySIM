using System.Collections.Concurrent;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Helpers;
using Anthropic.Models.Messages;
using HowdySim.Sim;

namespace HowdySim.Narration;

public enum Pen { Off, Checking, Ready, NoKey, Trouble, Spent }
/// <summary>How long the model may think before it answers.</summary>
public enum Depth { Low, Medium, High, Extra }
/// <summary>How much of the world is written by the storyteller. Each step holds everything in the one before.</summary>
public enum Amount { Low, Medium, High, Ultra, Matrix }
/// <summary>How the work is shared out between chats.</summary>
public enum Split { Single, Pair, Basic, Advanced }

/// <summary>A model that can be chosen. Prices are dollars per token; pace is roughly how much longer it takes than the quickest.</summary>
public sealed record Brain(string Id, string Name, decimal In, decimal Out, decimal Again, double Pace, string What, decimal Steep = 1)
{
    /// <summary>What one request costs. Haiku charges five times as much for the whole of it once more than 100,000 tokens go in.</summary>
    public decimal Bill(long fresh, long made, long again, long written) => (fresh * In + made * In * 1.25m + again * Again + written * Out) * (fresh + made + again > Ledge ? Steep : 1); public const long Ledge = 100_000;
    const decimal M = 1_000_000;
    public static readonly Brain[] All =
    [
        new("claude-haiku-5-5", "Haiku 5.5", 0.10m / M, 0.50m / M, 0.010m / M, 1, "Quickest and by far the cheapest. Good for talk.", 5),
        new("claude-sonnet-5-6", "Sonnet 5.6", 2 / M, 10 / M, 0.10m / M, 1.6, "Better plots and better memory. About 20 times the price of Haiku."),
        new("claude-opus-5-6", "Opus 5.6", 4 / M, 20 / M, 0.20m / M, 1.9, "Richer people and longer schemes. About 40 times the price of Haiku."),
        new("claude-fable-5-2", "Fable 5.2", 8 / M, 40 / M, 0.20m / M, 2.6, "The best writer, and the slowest. About 80 times the price of Haiku."),
    ];
    public static Brain Of(string id) => Array.Find(All, b => b.Id == id) ?? All[0];
}

/// <summary>One chat with a piece of the work, and a notebook the others can read. It sits down to one thing at a time.</summary>
public sealed class Desk
{
    public string Name; public string[] Duties; public bool Busy { get; internal set; } public string Doing { get; internal set; } = ""; public string Last { get; internal set; } = "";
    internal readonly Queue<(string what, Func<Task> work)> Due = new(); internal TaskCompletionSource Done; internal Desk Waits;
}

/// <summary>
/// Lets Claude tell the story: what people say, what the papers print, what places are called, and, as far as the player
/// wants, what is planned, what the mayors build and how lives turn out. It is told only what is true in the world and what
/// the player typed. It never touches the world itself: it asks for things through tools, and the simulation decides whether
/// they can be done. Without a connection, or once the limit is reached, the game carries on with its own built-in lines.
/// </summary>
public sealed partial class Storyteller : INarrator, IDisposable
{
    /// <summary>A Console key the player pasted into the game. Without one the machine's own sign-in is used.</summary>
    public string Key;
    /// <summary>The player's own Claude Code. When this is set, everything goes through it, on their claude.ai plan, and nothing is billed by the word.</summary>
    public ClaudeCode Code; public int Most = 400; DateTime _restUntil, _asked; Chat _spare;
    public Brain Brain = Brain.All[0]; public Depth Depth; public Amount Amount = Amount.Medium; Split _split = Split.Basic; public string NotesDir;
    public bool Enabled = true; public decimal Limit = 0.50m; public Pen State { get; private set; } = Pen.Off; public string Trouble { get; private set; } = "";
    long _in, _out; int _calls, _failed; decimal _spent; readonly object _purse = new(); public decimal Spent { get { if (Code != null) return 0; lock (_purse) return _spent; } } public int Calls => _calls; public int Failed => _failed; /* the last answer that could not be used, for whoever looks into it */ public string Odd { get; private set; }
    readonly string _url; readonly double _patience; AnthropicClient _client; readonly CancellationTokenSource _stop = new(); readonly ConcurrentQueue<Action<World>> _done = new(); readonly SemaphoreSlim _bench = new(2); double _nextLore; int _pending; World _last; Bench _host;
    readonly Dictionary<Talk, Chat> _talks = new(); public List<Desk> Desks { get; private set; } = new();

    /// <summary>What has been said so far. Claude Code remembers its own half, so there it also counts how much of it that line has heard.</summary>
    sealed class Chat
    {
        public readonly List<MessageParam> Sent = new(); public readonly List<(bool us, string text)> Said = new(); /* how many tokens it was the last time */ public long Full; /* told the answer so far, again and again while it is written */ public Action<string> Hear; public bool Live; public ClaudeCode.Line Line; public int Heard; public IReadOnlyList<Knack> Tools; public Hand Hand; public Bench.Seat Seat; public Bench Host; public string Note = "";
        public void End() { Line?.Dispose(); Line = null; Host?.Leave(Seat); Seat = null; }
    }

    int _fold = 50_000, _folds; /// <summary>A chat that has grown past this many tokens is summed up, and goes on from the summary. 0 never does it.</summary>
    public int Fold { get => _fold; set { if (_fold == value) return; _fold = value; Interlocked.Exchange(ref _spare, null)?.End(); } }
    /// <summary>How often a chat has been summed up this sitting.</summary>
    public int Folds => _folds + (Code?.Folds ?? 0);
    const string FoldText = "Stop here for a moment. The talk above has grown long and will be put away. Write down, for yourself, all you need to go on without it: who you are and what is being done, what was said and promised, every id, number and place that still matters, what has been done and what is left. Plain notes, no greeting, at most 500 words. Do not use a tool.";

    /// <param name="url">Another address to call, used by the test that runs against a stand-in server.</param>
    public Storyteller(string url = null, double patienceSeconds = 9) { _url = url; _patience = patienceSeconds; Split = Split.Basic; }
    public void Dispose() { _stop.Cancel(); foreach (var c in _talks.Values) c.End(); _talks.Clear(); Interlocked.Exchange(ref _spare, null)?.End(); _host?.Dispose(); }

    /// <summary>The setting can be changed while the game runs. Work that has begun is finished at the old desk.</summary>
    public Split Split { get => _split; set { if (Desks.Count > 0 && _split == value) return; _split = value; Desks = (value switch { Split.Single => new[] { "World Events People Newspaper Mayor" }, Split.Pair => ["World", "Events People Newspaper Mayor"], Split.Basic => ["World Events", "People Newspaper Mayor"], _ => ["World", "Events", "People", "Newspaper", "Mayor"] }).Select(x => new Desk { Name = value == Split.Single ? "Storyteller" : x.Replace(' ', '-'), Duties = x.Split(' ') }).ToList(); } }
    Desk DeskFor(string duty) => Desks.Find(d => d.Duties.Contains(duty));

    public string Effort => Depth switch { Depth.Low => "low", Depth.Medium => "medium", Depth.High => "high", _ => "xhigh" };
    /// <summary>Only the smallest model may answer without thinking at all, which is what makes it quick enough for talk.</summary>
    bool Quick => Depth == Depth.Low && Brain == Brain.All[0];
    double Slow => Brain.Pace * (Depth switch { Depth.Low => 1, Depth.Medium => 1.35, Depth.High => 2, _ => 3 });
    int Room(int max) => max + (Quick ? 0 : Depth switch { Depth.Low => 1500, Depth.Medium => 4000, Depth.High => 8000, _ => 14000 });

    public string Describe() => State switch
    {
        Pen.Off => "Off. People use their built-in lines.", Pen.Checking => "Looking for a Claude sign-in...", Pen.Ready when Resting => $"Your plan has reached its limit for now. {Brain.Name} is asked again at {_restUntil.ToLocalTime():t}.", Pen.Ready when Code != null && _calls > 0 => $"{Brain.Name} is writing. {_calls} of {Most} requests this sitting, counted against your plan.", Pen.Ready => _calls == 0 ? $"{Brain.Name} is ready to write." : $"{Brain.Name} is writing. {_calls} {(_calls == 1 ? "request" : "requests")} this sitting, {(Spent < 0.01m ? "less than a cent" : $"about ${Spent:0.00}")}.", Pen.NoKey when Code != null => (Trouble.Length > 0 ? Trouble : "Claude Code is not signed in") + ". People use their built-in lines.", Pen.Spent when Code != null => $"The limit of {Most} for this sitting is reached. Built-in lines from here on.", Pen.NoKey => Trouble.Length > 0 ? "Claude turned the sign-in down. It may have run out, or the key is wrong." : "Not signed in. People use their built-in lines.", Pen.Spent => $"The spending limit of ${Limit:0.00} is reached. Built-in lines from here on.", _ => $"{Brain.Name} cannot be reached: " + Trouble,
    };

    /// <summary>Roughly what an hour of play comes to with these settings, talking to somebody every other minute. Dollars and requests; the first is what the Console would charge.</summary>
    public static (double dollars, int requests, double start) Estimate(Brain b, Depth d, Amount a)
    {
        var think = d switch { Depth.Low => b == Brain.All[0] ? 0 : 150, Depth.Medium => 600, Depth.High => 2000, _ => 4500 }; double sum = 0, n = 0; void Add(double times, double rounds, double input, double output) { if (times <= 0) return; n += times * rounds; sum += times * rounds * (input * 0.4 * (double)b.In + input * 0.6 * (double)b.Again + (output + think) * (double)b.Out); }
        if (a >= Amount.Medium) { Add(30, 1.2, 3500, 160); Add(0.6, 11, 9000, 350); Add(0.4, 1.5, 3500, 900); Add(6, 1, 700, 120); } if (a >= Amount.High) { Add(1, 7, 11000, 300); Add(1.2, 7, 9000, 300); Add(2, 1.5, 3500, 900); } if (a >= Amount.Ultra) Add(70, 1, 1300, 140); if (a >= Amount.Matrix) Add(4.5, 9, 14000, 700);
        var start = (6000 * (double)b.In + (6000 + think * 2) * (double)b.Out) * 3 + (a == Amount.Matrix ? 40 * (3000 * (double)b.In + (3200 + think) * (double)b.Out) : 0); return (sum, (int)Math.Ceiling(n), start);
    }

    /// <summary>Is there anything to sign in with at all? Only looks whether it is there; what it holds is the library's business.</summary>
    bool SignedIn
    {
        get
        {
            if (Key != null) return true; foreach (var v in new[] { "ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "ANTHROPIC_PROFILE", "ANTHROPIC_FEDERATION_RULE_ID" }) if (Environment.GetEnvironmentVariable(v) is { Length: > 0 }) return true;
            foreach (var d in new[] { Environment.GetEnvironmentVariable("ANTHROPIC_CONFIG_DIR"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Anthropic"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "anthropic") }) if (!string.IsNullOrEmpty(d) && Directory.Exists(Path.Combine(d, "configs"))) return true; return false;
        }
    }
    /// <summary>Which sign-in is being used, in plain words.</summary>
    public string How => Code != null ? Code.Plan.Length > 0 ? $"your claude.ai {Code.Plan} plan" : "your claude.ai plan" : Key != null ? "a key kept by this game" : Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") is { Length: > 0 } ? "the ANTHROPIC_API_KEY set on this computer" : "your browser sign-in";

    // ------------------------------------------------------------------ getting connected

    /// <summary>Finds whatever sign-in the machine already has and makes one free request to see that it works.</summary>
    public async Task Check()
    {
        if (!Enabled) { State = Pen.Off; return; } if (Code != null) { State = Pen.Checking; Code.Sweep(); try { await Look().ConfigureAwait(false); } catch (Exception e) { State = Pen.Trouble; Trouble = e is OperationCanceledException ? "Claude Code did not answer" : "Claude Code would not start"; } return; } if (_url == null && !SignedIn) { State = Pen.NoKey; Trouble = ""; return; } State = Pen.Checking;
        try { using var d = Deadline(12); _client = Client(); await _client.Models.Retrieve(Brain.Id, cancellationToken: d.Token).ConfigureAwait(false); State = Pen.Ready; Trouble = ""; }
        catch (Exception e) { Explain(e); }
    }
    AnthropicClient Client() { var wait = TimeSpan.FromSeconds(280); return _url == null ? Key != null ? new AnthropicClient { ApiKey = Key, MaxRetries = 1, Timeout = wait } : new AnthropicClient { MaxRetries = 1, Timeout = wait } : new AnthropicClient { BaseUrl = _url, ApiKey = "test-only", MaxRetries = 0, Timeout = wait }; }
    async Task<bool> Look() { using var d = Deadline(20); var no = await Code.Status(d.Token).ConfigureAwait(false); _asked = DateTime.UtcNow; Trouble = no ?? ""; State = no == null ? Pen.Ready : Pen.NoKey; return no == null; }
    bool Resting => DateTime.UtcNow < _restUntil;
    CancellationTokenSource Deadline(double seconds) { var c = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token); c.CancelAfter(TimeSpan.FromSeconds(seconds)); return c; }

    void Explain(Exception e)
    {
        switch (e)
        {
            case AnthropicUnauthorizedException or AnthropicForbiddenException: State = Pen.NoKey; Trouble = "the sign-in was refused"; break;
            case AnthropicRateLimitException: Trouble = "too many requests just now"; break; // passes by itself
            case Anthropic5xxException: Trouble = "the service is having a bad moment"; break;
            case AnthropicApiException a: State = Pen.Trouble; Trouble = a.Message.Contains("credit", StringComparison.OrdinalIgnoreCase) ? "the account has no API credit" : $"the request was turned down ({(int)a.StatusCode})"; break;
            case OperationCanceledException or TimeoutException: Trouble = "no answer in time"; if (State == Pen.Checking) State = Pen.Trouble; break;
            case HttpRequestException or AnthropicIOException: State = State == Pen.Checking ? Pen.Trouble : State; Trouble = "no connection"; break;
            default: if (State == Pen.Checking) { State = Pen.NoKey; Trouble = ""; } else Trouble = e.GetType().Name; break;
        }
    }
    bool CanWrite { get { if (!Enabled || State is not (Pen.Ready or Pen.Spent) || Resting) return false; if (Code != null ? _calls >= Most : Spent >= Limit) { State = Pen.Spent; return false; } State = Pen.Ready; return true; } }
    /// <summary>Is the storyteller connected and allowed to write just now?</summary>
    public bool Writing => CanWrite;

    // ------------------------------------------------------------------ one request

    static Dictionary<string, JsonElement> Shape(string json) { using var d = JsonDocument.Parse(json); return d.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone()); }

    /// <summary>Asks for a piece of JSON in a fixed shape. Returns null if nothing usable came back.</summary>
    async Task<JsonDocument> Ask(string system, string text, Dictionary<string, JsonElement> shape, int max, double seconds) { var c = new Chat(); try { return Read(await Converse(c, system, shape, text, max, seconds * Slow).ConfigureAwait(false)); } finally { c.End(); } }
    JsonDocument Read(string s) { if (s == null) return null; var from = s.IndexOf('{'); var to = s.LastIndexOf('}'); try { if (from >= 0 && to > from) return JsonDocument.Parse(s[from..(to + 1)]); } catch (JsonException) { } Interlocked.Increment(ref _failed); return null; }

    /// <summary>Says one thing and waits for the answer, running any tools that are asked for on the way. Null if there was none; then the chat is as if nothing had been said.</summary>
    async Task<string> Converse(Chat c, string rules, Dictionary<string, JsonElement> shape, string text, int max, double seconds)
    {
        c.Said.Add((true, text)); var a = Code != null ? await ByCode(c, rules, shape, seconds).ConfigureAwait(false) : await ByConsole(c, rules, shape, text, Room(max), seconds).ConfigureAwait(false); if (a == null) c.Said.RemoveAt(c.Said.Count - 1); else c.Said.Add((false, a)); return a;
    }

    async Task<string> ByConsole(Chat c, string rules, Dictionary<string, JsonElement> shape, string text, int max, double seconds)
    {
        var before = c.Sent.ToList(); c.Sent.Add(new UserMessageParam { Content = text }); string answer = null;
        try
        {
            using var limit = Deadline(seconds); var tools = c.Tools?.Select(t => (ToolUnion)new Tool { Name = t.Name, Description = t.What, InputSchema = new() { Properties = t.Props, Required = t.Need } }).ToList();
            for (var round = 0; round < 18; round++)
            {
                if (round > 0 && Spent >= Limit) break; if (Fold > 0 && c.Full > Fold && c.Sent.Count > 1) await SumUp(c, rules, tools, round == 0 ? text : null, limit.Token).ConfigureAwait(false); Interlocked.Increment(ref _calls); var q = new MessageCreateParams { Model = Brain.Id, MaxTokens = max, System = rules, Messages = c.Sent.ToList(), OutputConfig = shape == null ? new OutputConfig { Effort = Effort } : new OutputConfig { Effort = Effort, Format = new JsonOutputFormat { Schema = shape } } };
                if (Quick) q = q with { Thinking = new ThinkingConfigDisabled() }; if (tools != null) q = q with { Tools = tools, CacheControl = new CacheControlEphemeral() };
                var m = c.Hear == null ? await _client.Messages.Create(q, limit.Token).ConfigureAwait(false) : await Listen(q, c.Hear, limit.Token).ConfigureAwait(false); Pay(c, m.Usage);
                if (m.StopReason == "refusal" || m.StopReason == "max_tokens") break; // a tool that was only half asked for is never run
                c.Sent.Add(new AssistantMessageParam { Content = m.Content.Select(b => new ContentBlockParam(b.Json)).ToList() }); var back = new List<ContentBlockParam>(); foreach (var b in m.Content) if (b.TryPickToolUse(out var use)) { var r = await Use(c, use.Name, use.Input, limit.Token).ConfigureAwait(false); back.Add(new ToolResultBlockParam { ToolUseID = use.ID, Content = r.Text, IsError = !r.Ok }); }
                if (back.Count == 0) { answer = string.Concat(m.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text)); break; } c.Sent.Add(new UserMessageParam { Content = back });
            }
        }
        catch (Exception e) { Explain(e); }
        if (answer == null) { Interlocked.Increment(ref _failed); c.Sent.Clear(); c.Sent.AddRange(before); } return answer;
    }
    void Pay(Chat c, Usage u) { long made = u.CacheCreationInputTokens ?? 0, again = u.CacheReadInputTokens ?? 0; c.Full = u.InputTokens + made + again + u.OutputTokens; Interlocked.Add(ref _in, u.InputTokens + made + again); Interlocked.Add(ref _out, u.OutputTokens); lock (_purse) _spent += Brain.Bill(u.InputTokens, made, again, u.OutputTokens); }

    /// <summary>The same request, but the words are passed on as they come.</summary>
    async Task<Message> Listen(MessageCreateParams q, Action<string> hear, CancellationToken stop)
    {
        var all = new MessageContentAggregator(); var b = new StringBuilder(); await foreach (var e in _client.Messages.CreateStreaming(q, stop).CollectAsync(all).ConfigureAwait(false)) { if (e.TryPickContentBlockDelta(out var d) && d.Delta.TryPickText(out var t)) { b.Append(t.Text); hear(b.ToString()); } } return all.Message();
    }

    /// <summary>Has the model write down what matters, and starts the chat anew from that. With tools in the middle of being used, their answers go into the notes as well.</summary>
    async Task SumUp(Chat c, string rules, List<ToolUnion> tools, string now, CancellationToken stop)
    {
        var l = c.Sent.ToList(); if (now != null) l.RemoveAt(l.Count - 1); l.Add(new UserMessageParam { Content = FoldText }); var q = new MessageCreateParams { Model = Brain.Id, MaxTokens = Room(1200), System = rules, Messages = l, OutputConfig = new OutputConfig { Effort = Effort } }; if (Quick) q = q with { Thinking = new ThinkingConfigDisabled() }; if (tools != null) q = q with { Tools = tools, ToolChoice = new ToolChoiceNone(), CacheControl = new CacheControlEphemeral() };
        Interlocked.Increment(ref _calls); var m = await _client.Messages.Create(q, stop).ConfigureAwait(false); Pay(c, m.Usage); c.Full = 0; var notes = m.StopReason == "refusal" ? "" : string.Concat(m.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text)).Trim(); if (notes.Length < 20) return;
        Interlocked.Increment(ref _folds); c.Sent.Clear(); c.Sent.Add(new UserMessageParam { Content = $"Your own notes on everything so far:\n{notes}\n\n{now ?? "Go on from there and finish."}" });
    }

    /// <summary>What is being said, out of an answer that is still being written. Nothing but the spoken words, and never half a letter.</summary>
    internal static string Spoken(string raw)
    {
        var i = raw.IndexOf("\"say\"", StringComparison.Ordinal); if (i < 0 || (i = raw.IndexOf(':', i + 5)) < 0 || (i = raw.IndexOf('"', i)) < 0) return ""; var b = new StringBuilder(); for (var k = i + 1; k < raw.Length; k++)
        {
            var ch = raw[k]; if (ch == '"') break; if (ch != '\\') { b.Append(ch); continue; } if (k + 1 >= raw.Length) break; var e = raw[++k]; if (e != 'u') { b.Append(e is 'n' or 't' or 'r' ? ' ' : e); continue; }
            if (k + 4 >= raw.Length) break; if (ushort.TryParse(raw.AsSpan(k + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out var u)) b.Append((char)u); k += 4;
        }
        return Clean(b.ToString()).Trim('"', ' ');
    }
    sealed class Murmur(Talk c) { public readonly Talk Of = c; public readonly int Token = c.Token; public volatile string Text = ""; } volatile Murmur _murmur;
    /// <summary>As much of the answer in this talk as has been written so far.</summary>
    public string Coming(Talk c) => c is { Waiting: true } && _murmur is { } m && m.Of == c && m.Token == c.Token ? m.Text : "";

    static string Rules(string system, Dictionary<string, JsonElement> shape) => shape == null ? system : system + "\n\nAnswer with one JSON object and nothing before or after it, not even a code fence. It must fit this JSON schema:\n" + JsonSerializer.Serialize(shape);

    /// <summary>The same question put to the player's Claude Code. A conversation stays on one line; anything else gets a line of its own.</summary>
    async Task<string> ByCode(Chat c, string rules, Dictionary<string, JsonElement> shape, double seconds)
    {
        var kept = false; Interlocked.Increment(ref _calls); ClaudeCode.Line line = null;
        try
        {
            // a login that has run out can make Claude Code fall back on some other account, so it is looked at again now and then
            if (DateTime.UtcNow - _asked > TimeSpan.FromMinutes(10) && !await Look().ConfigureAwait(false)) return null; using var limit = Deadline(seconds + (c is { Line.Ready: true } ? 0 : 4)); var text = c.Said[^1].text;
            if (c.Line is not { Ready: true } || c.Heard != c.Said.Count - 1)
            {
                Reopen(c, Rules(rules, shape)); if (c.Said.Count > 1) { var b = new StringBuilder("What has been said so far:\n"); var room = Fold > 0 ? Fold * 2 : int.MaxValue; var first = c.Said.Count - 1; for (var k = first - 1; k > 0 && (room -= c.Said[k].text.Length) > 0; k--) first = k; if (first > 1) { b.AppendLine(c.Said[0].text).AppendLine("(Some of what followed is left out.)"); } else first = 0; foreach (var (us, t) in c.Said.Take(c.Said.Count - 1).Skip(first)) b.Append(us ? "" : "You answered: ").AppendLine(t); text = b.AppendLine("\nNow:").Append(text).ToString(); }
            }
            line = c.Line; var a = await line.Say(text, limit.Token, c.Hear).ConfigureAwait(false); Interlocked.Add(ref _in, a.In); Interlocked.Add(ref _out, a.Out); Interlocked.Add(ref _calls, a.Rounds - 1); if (a.Failed) { Interlocked.Increment(ref _failed); Blame(a.Text); return null; }
            if (shape != null && (a.Text.IndexOf('{') is var from && (from < 0 || a.Text.LastIndexOf('}') < from))) { Interlocked.Increment(ref _failed); Trouble = "an answer came back broken"; Odd = a.Text; return null; } c.Heard = c.Said.Count + 1; kept = true; return a.Text;
        }
        catch (OperationCanceledException) { Interlocked.Increment(ref _failed); Trouble = "no answer in time"; return null; }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException) { Interlocked.Increment(ref _failed); Trouble = "Claude Code stopped"; return null; }
        finally { if (!kept) { c.Line?.Dispose(); c.Line = null; } }
    }
    /// <summary>Starts a Claude Code for this chat, with the game's tools on it if the chat has any.</summary>
    void Reopen(Chat c, string rules)
    {
        c.Line?.Dispose(); c.Heard = 0; string at = null; if (c.Tools != null) { if (c.Seat == null) { lock (_talks) _host ??= new Bench(); c.Host = _host; c.Seat = _host.Sit(c.Tools); c.Seat.Call = (name, args, stop) => Use(c, name, args, stop); } at = c.Host.Address(c.Seat); } c.Line = Code.Open(rules, Brain.Id, Effort, Quick, at, Fold, c.Live);
    }
    void Blame(string said)
    {
        bool Has(string s) => said.Contains(s, StringComparison.OrdinalIgnoreCase);
        if (Has("login") || Has("logged in") || Has("authenticat") || Has("401")) { State = Pen.NoKey; Trouble = "Claude Code's sign-in has run out"; } else if (Has("limit")) { _restUntil = DateTime.UtcNow.AddMinutes(15); Trouble = "the plan's limit is reached"; } else Trouble = "the service is having a bad moment";
    }

    // ------------------------------------------------------------------ tools

    /// <summary>How long the report of one tool may be. One look round a big land would fill a whole chat otherwise.</summary>
    int Longest => Fold is > 0 and <= 20_000 ? 5000 : 10_000;
    /// <summary>Runs a tool on the game's own thread, between two steps of the world, and hands back what came of it.</summary>
    async Task<Deed> Use(Chat c, string name, IReadOnlyDictionary<string, JsonElement> args, CancellationToken stop)
    {
        var k = c.Tools?.FirstOrDefault(t => t.Name == name); if (k == null) return Deed.No($"Refused: there is no tool called {name}."); var h = c.Hand; if (h == null) return Deed.No("Refused: nobody is there yet."); foreach (var n in k.Need) if (!args.ContainsKey(n)) return Deed.No($"Refused: {n} is missing.");
        if (h.Left <= 0) return Deed.No("Refused: that was all you can do for now. Finish with your answer."); h.Left--; if (name == "wait_for") return await WaitFor(h, new Args(args).S("chat"), stop).ConfigureAwait(false);
        var done = new TaskCompletionSource<Deed>(TaskCreationOptions.RunContinuationsAsynchronously); _done.Enqueue(w => { if (stop.IsCancellationRequested) { done.TrySetCanceled(); return; } if (w != h.World) { done.TrySetResult(Deed.No("Refused: that world has been closed.")); return; } try { var r = k.Do(h, new Args(args)); if (r.Ok && !k.Reads) h.Did.Add(r.Text); done.TrySetResult(r.Text?.Length > Longest ? r with { Text = r.Text[..(r.Text.LastIndexOf('\n', Longest) is var cut && cut > Longest / 2 ? cut : Longest)] + "\n(There is more. Ask about something narrower to see it.)" } : r); } catch (Exception e) when (e is not OutOfMemoryException) { done.TrySetResult(Deed.No("Refused: that could not be done.")); Trouble = $"{name}: {e.GetType().Name}"; } });
        try { return await done.Task.WaitAsync(TimeSpan.FromSeconds(20), stop).ConfigureAwait(false); } catch (TimeoutException) { return Deed.No("Refused: the game is not running just now."); }
    }

    static string S(JsonElement e, string k, int max = 600) { if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(k, out var v) || v.ValueKind != JsonValueKind.String) return ""; var s = Clean(v.GetString()); return s.Length > max ? s[..max].TrimEnd() + "..." : s; }
    static float N(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? (float)Math.Clamp(d, -1000, 100000) : 0;
    static IEnumerable<JsonElement> L(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
    /// <summary>The fonts in the game are plain Latin ones, and the 1880s had no emoji.</summary>
    internal static string Clean(string s) { var b = new StringBuilder(); foreach (var c in (s ?? "").Replace('\u2014', ',').Replace('\u2013', '-').Replace('\u2019', '\'').Replace('\u2018', '\'').Replace('\u201c', '"').Replace('\u201d', '"').Replace("\u2026", "...")) if (c == '\n' || c >= ' ' && c < 0x250) b.Append(c); return b.ToString().Trim().Replace(" ,", ","); }


    static readonly Dictionary<string, JsonElement> HowdyShape = Shape("""{"type":"object","additionalProperties":false,"required":["line"],"properties":{"line":{"type":"string"}}}""");
    /// <summary>One real, tiny request, made when the player asks for it. Only this shows whether the account has credit.</summary>
    public async Task<string> Howdy()
    {
        if (State == Pen.Trouble) await Check().ConfigureAwait(false); if (!CanWrite) return null; using var d = await Ask($"You are an old ranch hand in {Cal.First}. Greet a stranger in one short sentence, at most twelve words.", "Howdy.", HowdyShape, 120, 20).ConfigureAwait(false); var s = d == null ? "" : S(d.RootElement, "line", 160); return s.Length > 1 ? s : null;
    }
}

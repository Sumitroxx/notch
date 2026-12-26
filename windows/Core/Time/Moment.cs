// Moment: when is that? Turns "at 1 p.m.", "in 20 minutes", "kal subah" or "raat ko 2 baje" into a day and a time, in English, Hindi and both mixed.
// Claude doesn't know the date and shouldn't work times out, so it passes on the user's words and this does it. What could mean two times is asked, not guessed.
// Only calculations, no clock of its own: the self test checks all of it.
using System.Globalization; using System.Text; using System.Text.Json.Serialization; using System.Text.RegularExpressions;
namespace Blinkline;

public sealed record Moment(DateTimeOffset At) {
    /// What the clock on the wall shows. It stays 1 PM when you travel. A stretch such as "in 20 minutes" has none: it stays the same moment everywhere.
    [method: JsonConstructor] public readonly record struct Face([property: JsonRequired] int Y, [property: JsonRequired] int Mo, [property: JsonRequired] int D, [property: JsonRequired] int H, [property: JsonRequired] int M);
    /// Comes again. Days: 1 is Sunday, empty is every day. Day: of the month, the last one in shorter months. Every: seconds.
    public sealed record Again(int H = 0, int M = 0, int[]? Days = null, int? Day = null, int? Every = null) {
        public int[] Days { get; init; } = Days ?? [];
        public bool Equals(Again? o) => o != null && H == o.H && M == o.M && Day == o.Day && Every == o.Every && Days.AsSpan().SequenceEqual(o.Days); public override int GetHashCode() => HashCode.Combine(H, M, Day, Every, Days.Length);
    }
    /// One of the three: the moment, a question for the user, or neither: no time is named.
    public readonly record struct Got(Moment? At, string? Ask = null) { [JsonIgnore] public bool None => At == null && Ask == null; }

    public Face? Wall { get; init; } public Again? Rule { get; init; } public string[] Notes { get; init; } = [];
    public bool Clock { get; init; } = true; public bool Dated { get; init; }                          // Clock: a time was named, not only "tomorrow" or "in the evening". Dated: a day was named

    // MARK: the calendar

    static Face With(DateOnly d, int h, int m) => new(d.Year, d.Month, d.Day, h, m);
    static DateOnly Day(DateTimeOffset d, TimeZoneInfo z) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(d, z).DateTime);
    static int Weekday(DateOnly d) => (int)d.DayOfWeek + 1;
    static int Weekday(DateTimeOffset d, TimeZoneInfo z) => Weekday(Day(d, z));
    static double Secs(DateTimeOffset a, DateTimeOffset b) => (a - b).TotalSeconds;
    /// 2:30 in the night the clocks go forward doesn't exist: then it is 3:00. When they go back, 1:30 comes twice: then it is the first one.
    public static DateTimeOffset? Date(Face w, TimeZoneInfo z) {
        if (w.Y is < 1 or > 9998 || w.Mo is < 1 or > 12 || w.D < 1 || w.D > DateTime.DaysInMonth(w.Y, w.Mo) || w.H is < 0 or > 23 || w.M is < 0 or > 59) return null;
        var t = new DateTime(w.Y, w.Mo, w.D, w.H, w.M, 0, DateTimeKind.Unspecified); int k = 0; while (z.IsInvalidTime(t)) { if (++k > 1440) return null; t = t.AddMinutes(1); }
        return new DateTimeOffset(t, z.IsAmbiguousTime(t) ? z.GetAmbiguousTimeOffsets(t).Max() : z.GetUtcOffset(t)).ToUniversalTime();
    }
    public static Face Shown(DateTimeOffset d, TimeZoneInfo z) { var x = TimeZoneInfo.ConvertTime(d, z); return new(x.Year, x.Month, x.Day, x.Hour, x.Minute); }
    /// The next time the clock shows this.
    public static DateTimeOffset? Coming(int h, int m, DateTimeOffset now, TimeZoneInfo z) { var d = Day(now, z); return Date(With(d, h, m), z) is { } t && t > now ? t : Date(With(d.AddDays(1), h, m), z); }
    /// The next time after a moment. last: when it was before, so an hour that comes twice counts once.
    public static DateTimeOffset? Next(Again r, DateTimeOffset after, TimeZoneInfo z, DateTimeOffset? last = null) {
        if (r.Every is int s) { if (s < 60) return null; var l = last ?? after; return l.AddSeconds((Math.Max(0, Math.Floor(Secs(after, l) / s)) + 1) * s); }
        var day = Day(after, z);
        for (int i = 0; i < 800; i++, day = day.AddDays(1)) {
            bool fits = r.Day is int n ? day.Day == Math.Min(n, DateTime.DaysInMonth(day.Year, day.Month)) : r.Days.Length == 0 || r.Days.Contains(Weekday(day));
            if (fits && Date(With(day, r.H, r.M), z) is { } t && t > after && (last is not { } b || t > b && Day(t, z) != Day(b, z))) return t;
        }
        return null;
    }

    // MARK: how it says a time

    public static string Time(int h, int m) => m == 0 && h % 12 == 0 ? h == 0 ? "midnight" : "noon" : $"{(h % 12 == 0 ? 12 : h % 12)}" + (m == 0 ? "" : $":{m:00}") + (h < 12 ? " AM" : " PM");
    public static string Time(DateTimeOffset d, TimeZoneInfo z) { var w = Shown(d, z); return Time(w.H, w.M); }
    static readonly string[] days = ["", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"], months = ["", "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
    public static int Away(DateTimeOffset d, DateTimeOffset now, TimeZoneInfo z) => Day(d, z).DayNumber - Day(now, z).DayNumber;
    /// "Today, 5 PM", "Tomorrow, Sat 26 Dec, 1 PM". The date is always there when it isn't today, so nobody has to work out what tomorrow means after midnight.
    public static string Say(DateTimeOffset d, DateTimeOffset now, TimeZoneInfo z) {
        var w = Shown(d, z); var o = Shown(now, z); var date = $"{days[Weekday(d, z)][..3]} {w.D} {months[w.Mo][..3]}" + (w.Y == o.Y ? "" : $" {w.Y}"); var t = Time(w.H, w.M);
        return Away(d, now, z) switch { 0 => $"Today, {t}", 1 when w.H < 5 && o.H >= 4 => $"Tonight, {date}, {t}", 1 => $"Tomorrow, {date}, {t}", -1 => $"Yesterday, {t}", _ => $"{date}, {t}" };
    }
    /// For the ear: two to four words.
    public static string Short(DateTimeOffset d, DateTimeOffset now, TimeZoneInfo z) {
        var w = Shown(d, z); var t = Time(w.H, w.M); return Away(d, now, z) switch { 0 => $"Today at {t}", 1 => w.H < 5 && Shown(now, z).H >= 4 ? $"Tonight at {t}" : $"Tomorrow at {t}", >= 2 and <= 6 => $"{days[Weekday(d, z)]} at {t}", _ => $"{w.D} {months[w.Mo]}, {t}" };
    }
    public static string Say(Again r) {
        if (r.Every is int s) return s % 3600 == 0 ? s == 3600 ? "every hour" : $"every {s / 3600} hours" : $"every {s / 60} minutes"; var t = $" at {Time(r.H, r.M)}"; if (r.Day is int d) return $"every month on day {d}" + t;
        return (r.Days.Length == 0 ? "every day" : r.Days.AsSpan().SequenceEqual([2, 3, 4, 5, 6]) ? "Monday to Friday" : r.Days.AsSpan().SequenceEqual([1, 7]) ? "every Saturday and Sunday" : "every " + string.Join(" and ", r.Days.Select(x => days[x]))) + t;
    }
    /// The date and time for Claude, who doesn't know them. Windows has its own names for time zones, and Claude knows the common ones better.
    public static string Today(DateTimeOffset now, TimeZoneInfo z) { var w = Shown(now, z); return $"{days[Weekday(now, z)]} {w.D} {months[w.Mo]} {w.Y}, {Time(w.H, w.M)} ({(!z.HasIanaId && TimeZoneInfo.TryConvertWindowsIdToIanaId(z.Id, out var id) ? id : z.Id)})"; }

    // MARK: the words

    static readonly string[] ones = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
    static readonly Dictionary<string, int> numbers = Numbers();
    static Dictionary<string, int> Numbers() {
        var n = new Dictionary<string, int>(); for (int i = 1; i < 20; i++) n[ones[i]] = i; foreach (var (w, v) in new[] { ("twenty", 20), ("thirty", 30), ("forty", 40), ("fourty", 40), ("fifty", 50) }) { n[w] = v; for (int i = 1; i < 10; i++) n[w + ones[i]] = v + i; }
        foreach (var (v, l) in new[] { (1, "ek"), (2, "do"), (3, "teen"), (4, "chaar char"), (5, "paanch panch"), (6, "chhe che chhah cheh"), (7, "saat"), (8, "aath"), (9, "nau"), (10, "das dus"), (11, "gyarah gyara"), (12, "barah bara"), (15, "pandrah pandra"), (20, "bees"), (25, "pachchis pachis"), (30, "tees"), (40, "chalis chaalis"), (45, "paintalis"), (50, "pachas pachaas") }) foreach (var w in l.Split(' ')) n[w] = v;
        return n;
    }
    /// A letter with a dot below can be written in two ways that look the same, as in रोज़. For the list they are one.
    static string Dots(string s) { const string one = "\u0929\u0931\u0934\u0958\u0959\u095a\u095b\u095c\u095d\u095e\u095f", two = "नरळकखगजडढफय"; if (!s.Any(c => one.Contains(c))) return s; var b = new StringBuilder(); foreach (var c in s) { int i = one.IndexOf(c); if (i < 0) b.Append(c); else b.Append(two[i]).Append('\u093c'); } return b.ToString(); }
    /// One spelling for each word: Devanagari, the many ways to write Hindi in Latin letters, and short forms.
    static readonly Dictionary<string, string> same = Spellings();
    static Dictionary<string, string> Spellings() {
        var o = new Dictionary<string, string>();
        foreach (var (k, l) in new Dictionary<string, string> { ["raat"] = "रात raath", ["subah"] = "सुबह subha subeh sube", ["shaam"] = "शाम sham", ["dopahar"] = "दोपहर dophar dopeher dupahar dopehar dopaher", ["kal"] = "कल", ["parso"] = "परसों परसो parson parsu", ["aaj"] = "आज aj", ["baje"] = "बजे bje bajay bajey", ["baj"] = "बज बजकर bajkar", ["ke"] = "के kay", ["ka"] = "का", ["ki"] = "कि की", ["ko"] = "को", ["ek"] = "एक", ["do"] = "दो", ["teen"] = "तीन", ["chaar"] = "चार", ["paanch"] = "पांच पाँच", ["chhe"] = "छह छः छे", ["saat"] = "सात", ["aath"] = "आठ", ["nau"] = "नौ", ["das"] = "दस", ["gyarah"] = "ग्यारह", ["barah"] = "बारह", ["pandrah"] = "पंद्रह पन्द्रह", ["bees"] = "बीस", ["tees"] = "तीस", ["chalis"] = "चालीस", ["paintalis"] = "पैंतालीस", ["pachas"] = "पचास",
                     ["minute"] = "minutes min mins minat मिनट मिनिट", ["hour"] = "hours hr hrs ghante ghanta ghanton घंटे घंटा घंटों घण्टे घण्टा", ["day"] = "days din दिन", ["week"] = "weeks hafte hafta हफ्ते हफ़्ते हफ्ता", ["month"] = "months mahine mahina महीने", ["second"] = "seconds sec secs सेकंड सेकेंड", ["baad"] = "बाद", ["mein"] = "में main", ["pehle"] = "पहले pahle", ["aadhi"] = "आधी adhi", ["aadhe"] = "आधे आधा aadha adha adhe", ["saadhe"] = "साढ़े साढे sadhe saade sadhey", ["sava"] = "सवा sawa", ["paune"] = "पौने pone", ["dedh"] = "डेढ़ डेढ derh", ["dhai"] = "ढाई dhaai adhai",
                     ["har"] = "हर", ["daily"] = "रोज रोज़ roz rozana रोज़ाना रोजाना everyday", ["lunch"] = "लंच", ["dinner"] = "डिनर", ["khane"] = "खाने khaane", ["tomorrow"] = "tmrw tomorow tommorow", ["tonight"] = "tonite", ["noon"] = "midday", ["tareekh"] = "तारीख tarikh", ["agle"] = "अगले agla agli", ["yaad"] = "याद yad", ["dila"] = "दिला", ["dilana"] = "दिलाना dilaana dilane दिलाने dilao दिलाओ dilaiye दिलाइए dilaiyega", ["mujhe"] = "मुझे muje mujhko", ["liye"] = "लिए lie", ["aur"] = "और",
                     ["sunday"] = "रविवार इतवार ravivar raviwar itvaar itwar", ["monday"] = "सोमवार somvar somwar", ["tuesday"] = "मंगलवार mangalvar mangalwar mangalvaar tues", ["wednesday"] = "बुधवार budhvar budhwar", ["thursday"] = "गुरुवार बृहस्पतिवार guruvar guruwar thurs", ["friday"] = "शुक्रवार shukravar shukrawar jumma", ["saturday"] = "शनिवार shanivar shaniwar" }) foreach (var w in l.Split(' ')) o[Dots(w)] = k;
        return o;
    }
    /// Whole words between spaces.
    static Match? Found(string p, string l) { try { var m = Like.Of("(?<!\\S)(?:" + p + ")(?!\\S)").Match(l); return m.Success && m.Length > 0 ? m : null; } catch (RegexMatchTimeoutException) { return null; } }
    /// The words side by side with one spelling for each. What was used for the time is blanked out, and the rest keeps the way it was said.
    public sealed class Scan {
        public string[] Said, Norm; public readonly HashSet<int> Used = [];
        static readonly (string, string)[] tidy = [("(\\d) ?([ap])\\.? ?m\\b\\.?", "$1 $2m"), ("(\\d)(st|nd|rd|th)\\b", "$1$2"), ("\\bo ?'? ?clock\\b", "oclock"), ("(\\d{1,2})\\.(\\d{2})(?= ?(am|pm|baje|bje|oclock|बजे)\\b)", "$1:$2"), ("(?<=\\b(?:at|by|around|till|until) )(?<!(?:\\d ?[ap]\\.?m\\b|\\d:\\d\\d).*)([01]?\\d|2[0-3])\\.([0-5]\\d)(?!\\d|\\.\\d| ?(?:[%$€£₹]|(?:percent|per cent|dollars?|euros?|pounds?|rupees?|degrees?|lakhs?|crores?|million|billion|thousand|points?|kg|km|gb|mb)\\b))", "$1:$2"), ("(\\d)-(?=[a-z])", "$1 "), ("(\\d)(?=(min|mins|minutes?|hrs?|hours?|baje|bje|ghante|sec)\\b)", "$1 "), ("(?<=[\\p{L}\\p{N}])([,;!?।])(?=\\S)", "$1 "), ("\\b(\\d{4}-\\d\\d-\\d\\d)T(?=\\d)", "$1 ")];
        public Scan(string t) {
            var s = string.Concat(t.Replace("’", "'").Replace('\u202F', ' ').Select(c => !char.IsAscii(c) && CharUnicodeInfo.GetNumericValue(c) is var v && v is >= 0 and <= 9 && v == Math.Floor(v) ? (char)('0' + (int)v) : c));
            foreach (var (p, r) in tidy) s = Like.Swap(s, p, r, true);
            Said = s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            Norm = [.. Said.Select(w => { var x = w.ToLowerInvariant().Trim(".,;!?।\"“”'()…-–".ToCharArray()); return same.GetValueOrDefault(Dots(x), x); })];
            for (int i = 0; i < Norm.Length; i++) if (Norm[i] == "") { Used.Add(i); Norm[i] = "•"; }
        }
        Scan(Scan o, int n) { Said = o.Said[..n]; Norm = o.Norm[..n]; Used = [.. o.Used.Where(i => i < n)]; }
        /// The first n words, on their own.
        public Scan Copy(int? n = null) => new(this, n ?? Norm.Length);
        public string Line => string.Join(" ", Norm.Select((w, i) => Used.Contains(i) ? "•" : w));
        /// What was found, with its groups, and the first and last word of it.
        public (string[] m, int from, int to)? Find(string p) {
            var l = Line; if (Found(p, l) is not Match x) return null; int a = l.AsSpan(0, x.Index).Count(' '); return ([.. x.Groups.Cast<Group>().Select(g => g.Value)], a, a + x.ValueSpan.Count(' '));
        }
        public string[]? Take(string p) { if (Find(p) is not { } f) return null; for (int i = f.from; i <= f.to; i++) Used.Add(i); return f.m; }
        public bool Has(string p) => Find(p) != null;
        public string Rest => string.Join(" ", Said.Where((_, i) => !Used.Contains(i)));
    }
    static int? Whole(string s) => s != "" && s.Length < 9 && s.All(char.IsAsciiDigit) ? int.Parse(s) : null;
    static int? Value(string s) => Whole(s) ?? (numbers.TryGetValue(s.Replace(" ", ""), out var v) ? v : null);
    static readonly string num = "\\d{1,4}|(?:twenty|thirty|forty|fifty) (?:one|two|three|four|five|six|seven|eight|nine)|" + string.Join("|", numbers.Keys.OrderByDescending(k => k.Length).ThenBy(k => k, StringComparer.Ordinal));
    const string wd = "sunday|monday|tuesday|wednesday|thursday|friday|saturday", mon = "january|february|march|april|may|june|july|august|september|october|november|december|jan|feb|mar|apr|jun|jul|aug|sept|sep|oct|nov|dec";
    static int Named(string s) => Math.Max(0, Array.FindIndex(wd.Split('|'), s.Starts)) + 1;
    static int Month(string s) => Math.Max(1, Array.FindIndex(months, x => x.ToLowerInvariant().Starts(s[..3])));
    enum Part { None, Morning, Noon, Evening, Night }

    /// job: it is for Blinky, which may act while nobody looks, so less is guessed.
    /// rest: the words without the time.
    public static (Got read, string rest) Read(string text, DateTimeOffset now, TimeZoneInfo z, bool job = false) { var s = new Scan(text); var r = Read(s, now, z, job); return (r, s.Rest); }
    /// This one marks in s what it used.
    public static Got Read(Scan s, DateTimeOffset now, TimeZoneInfo z, bool job = false) {
        const string u = "minute|hour|day|week"; var W = Shown(now, z); var today = Day(now, z); var n = num; var notes = new List<string>();
        static Got ask(string q) => new(null, q); static int I(string x) => int.Parse(x);
        Face on(int add, int h, int m) => With(today.AddDays(add), h, m);
        // 2026-12-26 14:00, for what Claude had to work out itself
        if (s.Take("(\\d{4})-(\\d\\d)-(\\d\\d) (\\d{1,2}):(\\d\\d)") is { } iso) { var f = new Face(I(iso[1]), I(iso[2]), I(iso[3]), I(iso[4]), I(iso[5])); return Date(f, z) is not { } d ? ask("That day or time doesn't exist. Which one?") : d > now ? new(new Moment(d) { Wall = f, Dated = true }) : ask($"{Say(d, now, z)} is over. Which time?"); }
        if (s.Has("(?:am|pm|baje|oclock|\\d{1,2}(?::\\d\\d)?|noon|midnight) (?:ist|est|edt|cst|pst|pdt|gmt|utc|cet|bst|(?:in )?(?:[^ •]+ ){1,2}time)") && !s.Has("(?:lunch|dinner|bed|this|same|that|the) time")) return ask("What time is that here?");
        if (s.Has($"(?:every|each|har) (?:other|second|{n}) (?:day|week|month)|(?:every|each|har) (?:year|saal)|yearly")) return ask("I can repeat daily, on weekdays, weekly or monthly. Which one?");

        // comes again
        Again? rule = null;
        if ((s.Take($"(?:every|each|har) (?:(half) (?:an )?|({n}) )?(minute|hour)") ?? s.Take("(hourly)()()")) is { } ev) {
            int k = ev[1] == "half" ? 1800 : (Value(ev[2]) ?? 1) * (ev[3] == "minute" ? 60 : 3600); if (k < (job ? 900 : 300)) return ask($"That is too often. Every {(job ? 15 : 5)} minutes at least?");
            return new(new Moment(now.AddSeconds(k)) { Rule = new(Every: k) });
        }
        if (s.Take("(?:(?:on|every|each|har) )?(?:weekdays?|working day|monday (?:to|se) friday)") != null) rule = new(Days: [2, 3, 4, 5, 6]);
        else if (s.Take("(?:every|each|har) weekend|(?:on )?weekends") != null) rule = new(Days: [1, 7]);
        else if ((s.Take($"(?:every|each|har|daily) ((?:{wd})s?(?: (?:and |aur |& )?(?:{wd})s?)*)(?: ko)?") ?? s.Take($"(?:on )?((?:{wd})s(?: (?:and |aur )?(?:{wd})s)*)")) is { } wk) rule = new(Days: [.. wk[1].Split(' ').Where(x => x.Length > 5).Select(Named).Distinct().Order()]);
        else if ((s.Take("(?:every|each|har) month (?:on )?(?:the )?(\\d{1,2})(?:st|nd|rd|th)?(?: tareekh)?(?: ko)?") ?? s.Take("(?:on )?(?:the )?(\\d{1,2})(?:st|nd|rd|th)? (?:of )?(?:every|each|har) month")) is { } mo) { if (I(mo[1]) is < 1 or > 31) return ask("Which day of the month?"); rule = new(Day: I(mo[1])); }
        else if (s.Has("(?:every|each|har) month|monthly")) return ask("On which day of the month?");
        else if (s.Take("(?:every|each|har) week|weekly") != null) { if (s.Take($"(?:on )?({wd})(?: ko)?") is not { } x) return ask("On which day of the week?"); rule = new(Days: [Named(x[1])]); }
        else if (s.Take("(?:every|each|har) day|(?:har )?daily") != null) rule = new();
        else if (s.Find("(?:every|each|har) (?:morning|afternoon|evening|night|subah|dopahar|shaam|raat)") is { } ed) { s.Used.Add(ed.from); rule = new(); }

        // a stretch from now
        int lead = 0;
        if (s.Take($"(?:({n}|half an|an|a) (minute|hour) )(?:before|pehle)") is { } be) lead = be[1] == "half an" ? 30 : (Value(be[1]) ?? 1) * (be[2] == "hour" ? 60 : 1);
        if (rule == null && lead == 0) {
            const string after = "(?: from now| later| baad| mein| me| ke baad| ke andar)"; string amount = $"({n}|half an|a couple of|a few|an|a|half|aadhe|dedh|dhai|sava)", tail = $"( and a half| (?:and )?(?:{n}) minute)?";
            var m = s.Take($"(?:in|after|within) (?:about |around |exactly |like )?(?:the next )?{amount} ({u}|second){tail}(?: time)?{after}?") ?? s.Take($"(?:about |abhi )?{amount} ({u}|second){tail}{after}"); double? given = null;
            if (m == null && s.Take($"(?:in|after) (an) (hour) and ({n})") is { } a) m = [a[0], a[1], a[2], $" and {a[3]} minute"];
            if (m == null && s.Take($"(?:in|after|within) (?:about )?({n}) and a half (hour|minute)") is { } b) { given = (Value(b[1]) ?? 1) + 0.5; m = [b[0], Plain(given.Value), b[2], ""]; }
            if (m == null && (s.Take("(?:in|after|within) (?:about )?(\\d{1,2}\\.\\d{1,2}) (hour|minute)") ?? s.Take($"(\\d{{1,2}}\\.\\d{{1,2}}) (hour|minute){after}")) is { } c) { given = double.Parse(c[1], CultureInfo.InvariantCulture); m = [c[0], c[1], c[2], ""]; }
            if (m == null && s.Take($"(paune|sava|saadhe) ({n}) (hour){after}") is { } e) { given = (Value(e[2]) ?? 1) + (e[1] == "paune" ? -0.25 : e[1] == "sava" ? 0.25 : 0.5); m = [e[0], Plain(given.Value), e[3], ""]; }
            if (m != null) {
                double k = given ?? m[1] switch { "half an" or "half" or "aadhe" => 0.5, "an" or "a" => 1, "sava" => 1.25, "dedh" => 1.5, "dhai" => 2.5, "a couple of" => 2, "a few" => 5, _ => Value(m[1]) ?? 1 }, x = m[3].Contains("half") ? 0.5 : 0, more = x == 0 && m[3].Parts(' ') is { Length: > 1 } y ? (Value(y[^2]) ?? 0) * 60 : 0;
                if (m[2] is "day" or "week") {
                    int d = (int)k * (m[2] == "week" ? 7 : 1); if (d is <= 0 or >= 740) return ask("When exactly?");
                    if (Hour(s, job, true) is { } t) { if (t.ask != null) return ask(t.ask); var f = on(d, t.h, t.m); return Date(f, z) is { } at1 ? new(new Moment(at1) { Wall = f, Notes = [.. notes], Dated = true }) : ask("When exactly?"); }
                    var g = on(d, W.H, W.M); return Date(g, z) is { } at2 ? new(new Moment(at2) { Wall = g, Dated = true }) : ask("When exactly?");
                }
                double sec = Math.Round((k + x) * (m[2] == "hour" ? 3600 : m[2] == "minute" ? 60 : 1) + more, MidpointRounding.AwayFromZero); if (sec is < 10 or > 86_400 * 7) return ask("When exactly?");
                if (s.Has($"(?:at|by) (?:{n})(?: (?:am|pm))?|(?:{n}) (?:am|pm|baje)") && !s.Has("(?:that|ki|to|for) .*")) return ask($"In {m[1]} {m[2]}s, or at that time?");
                return new(new Moment(now.AddSeconds(sec)) { Notes = m[1] == "a few" ? ["I took five for a few"] : [] });
            }
            const string vague = "(?:in (?:a (?:bit|while)|some time)|later|sometime|thodi der (?:mein|baad)|baad mein)"; if (s.Has(vague) && !s.Has($"(?:{n}) (?:am|pm|baje)|at (?:{n})")) { s.Take(vague); return ask("When exactly?"); }
        }

        // the day
        int? off = null, week = null; (int? y, int mo, int d)? date = null; string spoken = ""; bool tonight = false;
        if (rule == null) {
            if (s.Take("(?:the )?day after (?:tomorrow|kal)|parso(?: ko)?|overmorrow") != null) off = 2;
            else if (s.Take("tomorrow(?: ko)?|kal(?: ko)?") != null) { off = 1; spoken = "tomorrow"; }
            else if (s.Take("aaj raat(?: ko)?|(?:for |later )?tonight|this night") != null) { off = 0; tonight = true; spoken = "today"; }
            else if (s.Take("(?:later )?today|aaj(?: ko)?") != null) { off = 0; spoken = "today"; }
            else if (s.Take($"(?:on )?(?:the )?(\\d{{1,2}})(?:st|nd|rd|th)?(?: of)? ({mon})(?: (\\d{{4}}))?(?: ko)?") is { } a) date = (Whole(a[3]), Month(a[2]), I(a[1]));
            else if (s.Take($"(?:on )?({mon}) (?:the )?(\\d{{1,2}})(?:st|nd|rd|th)?(?: (\\d{{4}}))?(?: ko)?") is { } b) date = (Whole(b[3]), Month(b[1]), I(b[2]));
            else if (s.Take("(?:on )?the (\\d{1,2})(?:st|nd|rd|th)|(\\d{1,2}) tareekh(?: ko)?") is { } c) { int d = I(c[1] == "" ? c[2] : c[1]); date = (null, d >= W.D ? W.Mo : W.Mo % 12 + 1, d); }
            else if (s.Take($"(?:on |this |coming |is )?(next |agle )?({wd})(?: ko)?( next week)?") is { } e) {
                int w = Named(e[2]), d = (w - Weekday(today) + 7) % 7; week = w;
                if (e[1] != "" || e[3] != "") { if (d == 0) d = 7; else if (d <= 3) { Face x = on(d, 0, 0), y = on(d + 7, 0, 0); return ask($"{days[w]} {x.D} or {y.D} {months[y.Mo]}?"); } } off = d;
            } else if (s.Take("(?:on |this |over )?(?:the )?weekend") != null) { off = (7 - Weekday(today) + 7) % 7; notes.Add("I took Saturday"); }
            else if (s.Has("next (?:week|month|year)|agle (?:week|month)")) return ask("Which day?");
        }
        if (date is { d: < 1 or > 31 }) return ask("Which day?");
        bool dated = off != null || date != null;

        // the time
        int hh = 0, mm = 0; bool clock = true;
        if (Hour(s, job, dated || rule != null, tonight ? Part.Night : Part.None, W.H, rule != null) is { } h0) { if (h0.ask != null) return ask(h0.ask); hh = h0.h; mm = h0.m; clock = h0.took == ""; if (!clock) notes.Add(h0.took); }
        else {
            if (!dated && rule == null) return default; if (job || rule != null) return ask("At what time?");
            if (tonight) { if (W.H >= 21) return ask("At what time tonight?"); hh = 21; notes.Add("No time named, so 9 PM"); } else { if (spoken == "today") return ask("At what time today?"); hh = 9; notes.Add("No time named, so 9 AM"); } clock = false;
        }
        if (Hour(s, job, true, only: true) is { ask: null }) return ask("Which of the two times? One at a time");
        bool deep = hh < 5 && (tonight || s.Used.Any(i => s.Norm[i] is "raat" or "night"));          // "raat ko 2 baje" belongs to the evening before

        if (rule != null) {
            var r = rule with { H = hh, M = mm }; if (Next(r, now, z) is not { } first) return ask("When exactly?"); if (lead > 0) { int t = hh * 60 + mm - lead; if (t < 0) return ask("At what time?"); r = r with { H = t / 60, M = t % 60 }; first = Next(r, now, z) ?? first; } return new(new Moment(first) { Rule = r, Notes = [.. notes], Clock = clock });
        }
        // After midnight "tomorrow" may mean the day that has begun.
        if (spoken == "tomorrow" && W.H < 4 && Date(on(0, hh, mm), z) is { } t0 && t0 > now && Date(on(1, hh, mm), z) is { } t1) return ask($"{days[Weekday(t0, z)]} or {days[Weekday(t1, z)]} at {Time(hh, mm)}?");
        Face wall;
        if (date is { } dd) {
            wall = new(dd.y ?? W.Y, dd.mo, dd.d, hh, mm);
            if (dd.y == null) { if (Date(wall, z) is { } x && x <= now) { var v = Shown(x, z); if (v.Mo == W.Mo && v.D == W.D) return ask($"{Time(hh, mm)} is over today. Which day?"); wall = wall with { Y = wall.Y + 1 }; notes.Add("That day is over this year, so next year"); } else if (dd.mo < W.Mo) wall = wall with { Y = wall.Y + 1 }; }
        } else { bool night = deep && dated && !(off == 0 && W.H < 5); wall = on((off ?? 0) + (night ? 1 : 0), hh, mm); if (night && off == 1) notes.Add("The night after tomorrow evening"); }
        if (Date(wall, z) is not { } at) return ask("That day doesn't exist. Which one?");
        if (lead > 0) { at = at.AddMinutes(-lead); wall = Shown(at, z); }
        if (at <= now) {
            var t = Time(at, z); if (Secs(now, at) < 60 && !dated) return ask($"It is {t} right now. Now or tomorrow?");
            var v = Shown(at, z); if (week != null) { at = Date(With(new DateOnly(v.Y, v.Mo, v.D).AddDays(7), v.H, v.M), z) ?? at; notes.Add($"{t} is over today, so next week"); }
            else if (dated) return ask($"{t} is over today. Tomorrow at {t}?");
            else { if (Date(on(1, wall.H, wall.M), z) is not { } d) return ask("When exactly?"); at = d; if (hh >= 5) notes.Add(clock ? $"{t} is over today, so tomorrow" : "Today it is over, so tomorrow"); }
            var w = Shown(at, z); wall = w with { H = lead > 0 ? w.H : hh, M = lead > 0 ? w.M : mm };
        }
        if (Secs(at, now) >= 86_400.0 * 740) return ask("That is over two years away. Which day?");
        if (lead == 0 && Shown(at, z) is var real && (real.H != hh || real.M != mm)) notes.Add($"The clocks change that night: {Time(hh, mm)} doesn't exist, so {Time(real.H, real.M)}");
        return new(new Moment(at) { Wall = wall, Notes = [.. notes], Clock = clock, Dated = dated });
    }
    /// 2.0 and 2.5, as they are said back.
    static string Plain(double d) => d.ToString("0.0##", CultureInfo.InvariantCulture);

    /// The time of day. day: a day or a rhythm was named, so a bare "at 9" means the morning. again: it repeats. only: just whether there is another one.
    /// took: what was assumed, empty when the time was named. ask: it isn't clear, and this is the question.
    static (int h, int m, string took, string? ask)? Hour(Scan s, bool job, bool day, Part part = Part.None, int now = 0, bool again = false, bool only = false) {
        static (int, int, string, string?) at(int h, int m, string took = "") => (h, m, took, null); static (int, int, string, string?) ask(string q) => (0, 0, "", q);
        var p0 = part; var n = num; int h = -1, m = 0; string ap = ""; bool exact = false;
        void set(string a, int b, string c = "") { h = Value(a) ?? -1; m = b; ap = c; }
        void before(int k) { m = 60 - k; h = h == 1 ? 12 : h - 1; }
        const string pre = "(?:(?:at|by|around|about|till|until|for|exactly|sharp) )?", post = "(?: (?:sharp|ko|par|pe|tak|ke baad|exactly))?";
        // the part of the day comes first, because "raat ko 2 baje" and "2 in the night" need it
        bool half = s.Take($"{pre}(aadhi raat|midnight){post}") != null, noon = !half && s.Take($"{pre}(?:12 )?noon{post}") != null;
        if (!only && !half && !noon && (s.Take("(?:early |late )?(?:in the |this |at |by )(?:early |late )?(morning|afternoon|evening|night)") ?? s.Take("(?:(?<=• )|(?<=\\d )|^)(?:early |late )?(morning|afternoon|evening|night)") ?? s.Take("(?:early |late )?(?:in the |this |at |by )?(?:early |late )?(subah|dopahar|shaam|raat)(?: subah)?(?: (?:ko|mein|me|tak))?") ?? s.Take("(?:is |us )(subah|shaam|raat)(?: ko)?")) is { } pt)
            part = pt[1] switch { "morning" or "subah" => Part.Morning, "afternoon" or "dopahar" => Part.Noon, "evening" or "shaam" => Part.Evening, _ => Part.Night };
        if (half) { h = 0; exact = true; } else if (noon) { h = 12; exact = true; }
        else if (s.Take($"{pre}(\\d{{1,2}}):(\\d\\d)(?: (am|pm))?(?: baje| oclock)?{post}") is { } a) { set(a[1], int.Parse(a[2]), a[3]); if (h < 0) h = 0; exact = a[1].Starts("0") && a[3] == ""; }
        else if (s.Take($"{pre}half past ({n})(?: (am|pm))?") is { } b) set(b[1], 30, b[2]);
        else if (s.Take($"{pre}(?:a )?(quarter|{n})(?: minutes?)? (past|to) ({n})(?: (am|pm))?(?! (?:minute|hour|people|percent))") is { } c && (c[2] == "past" || c[1] == "quarter" || (Value(c[1]) ?? 0) % 5 == 0)) { int k = c[1] == "quarter" ? 15 : Value(c[1]) ?? 0; set(c[3], k, c[4]); if (c[2] == "to") before(k); }
        else if (s.Take($"(saadhe|sava|paune) ({n})(?: baje)?{post}") is { } d) { set(d[2], d[1] == "saadhe" ? 30 : 15); if (d[1] == "paune") before(15); }
        else if (s.Take($"(dedh|dhai) baje{post}") is { } e) { h = e[1] == "dedh" ? 1 : 2; m = 30; }
        else if (s.Take($"({n}) baj(?: ke| kar)? ({n}) minute{post}") is { } f) set(f[1], Value(f[2]) ?? 0);
        else if (s.Take($"{pre}({n})(?: ([0-5]\\d|fifteen|thirty|forty five))? (am|pm){post}") is { } g) set(g[1], Value(g[2]) ?? 0, g[3]);
        else if (s.Take($"{pre}({n}) (?:baje|oclock){post}") is { } i) set(i[1], 0);
        else if (s.Take($"(?:at|by|around) (?:about |around )?({n})(?: ([0-5]\\d|fifteen|thirty|forty five))?(?= •|$| (?:to|that|about|for|on|in|and|please|sharp|i|we|ki|every|or|upload|post|send)(?: |$))(?: sharp)?") is { } j) set(j[1], Value(j[2]) ?? 0);
        else if (s.Take($"(?:(?<=• |remind me |dilana )|^)(?:at|by|around) ({n})(?: ([0-5]\\d|fifteen|thirty|forty five))?(?= \\p{{L}})(?! (?:{n}|minute|hour|day|week|month|percent|people|places|different|street)(?: |$))") is { } l) set(l[1], Value(l[2]) ?? 0);
        else if (!only && (part != Part.None || day) && s.Take($"(?:(?<=• )|^)({n})(?: ([0-5]\\d))?(?= *$|(?: •)+ *$)") is { } o) set(o[1], Value(o[2]) ?? 0);
        else if (!only && s.Norm.Length - s.Used.Count == 1 && s.Take($"({n})") is { } q) set(q[1], 0);
        if (h < 0) {
            if (only) return null;
            var x = s.Take("(?:right )?(before|after|at|during|ke baad|se pehle) (?:the |my )?(lunch|dinner|breakfast)(?: time| break)?") ?? (s.Take("(lunch|dinner|breakfast|khane)(?: time)? (?:ke |se |ka )?(baad|pehle|time)") is { } y ? [y[0], y[2], y[1]] : s.Take("()(lunch|dinner) ?time"));
            if (x != null) {
                int when = x[1] is "before" or "pehle" ? 0 : x[1] is "after" or "baad" ? 2 : 1; var meal = x[2] == "khane" ? now < 14 ? "lunch" : "dinner" : x[2]; if (job) return ask("At what time exactly?");
                (int h, int m) t = (meal == "lunch" ? new[] { (12, 30), (13, 0), (14, 0) } : meal == "dinner" ? [(19, 30), (20, 0), (21, 0)] : [(7, 30), (9, 0), (10, 0)])[when]; return at(t.h, t.m, $"I took {Time(t.h, t.m)} for {(when == 0 ? "before " : when == 2 ? "after " : "")}{meal}");
            }
            if (s.Take("(?:before|at) bed ?time|before (?:bed|sleeping|i sleep)|sone se pehle") != null) return job ? ask("At what time exactly?") : at(22, 0, "I took 10 PM for bedtime");
            if (part == Part.None) return null; if (job) return ask("At what time exactly?"); int p = part switch { Part.Morning => 9, Part.Noon => 15, Part.Evening => 18, _ => 21 };
            return day && part == Part.Night && p0 != Part.None && now >= 21 ? ask("At what time tonight?") : at(p, 0, $"I took {Time(p, 0)} for the {(part == Part.Noon ? "afternoon" : part.ToString().ToLowerInvariant())}");
        }
        if (h > 23 || m > 59) return ask("Which time is that?"); if (only) return at(h, m);
        if (ap != "") return at(h > 12 ? h : h % 12 + (ap == "pm" ? 12 : 0), m);
        if (exact || h > 12 || h == 0) return at(h, m);
        switch (part) {
            case Part.Morning: return at(h % 12, m);
            case Part.Noon: return at(h == 11 ? 11 : h % 12 + 12, m);
            case Part.Evening: return at(h % 12 + 12, m);
            case Part.Night: return at(h == 12 ? 0 : h < 6 ? h : h + 12, m);
        }
        // Only a number. In the daytime it is clear enough, at the edges of the night it is asked.
        int am = h % 12, pm = am + 12; var both = ask($"{Time(am, m)} or {Time(pm, m)}?");
        if (day) return h is >= 7 and < 12 ? at(am, m) : h == 12 ? at(12, m) : job || h > 4 && again ? both : at(pm, m);
        int till(int x) => x > now ? x - now : x + 24 - now; int first = till(am) < till(pm) ? am : pm;
        if (first is >= 7 and < 23) return at(first, m); return first is < 7 and > 4 || till(first) <= 9 || job ? both : at(first == am ? pm : am, m);
    }
}

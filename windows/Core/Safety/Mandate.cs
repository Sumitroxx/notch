// Mandate: what your own words already allow, so "publish this video on YouTube" isn't asked about again at the last button.
// It reads only what you said, once. A page, a chat, a file or the model can't add to it, and whatever isn't clear is asked as before.
// Only calculations, no screen: the checks test all of it.
using System.Globalization; using System.Text.RegularExpressions;
namespace Blinkline;

public sealed class Mandate {
    /// Publish: put it where others see it. Send: to one person. Upload: only hand the file over, such as to Drive.
    public enum What { Publish, Send, Upload }
    /// Who may see it, from narrow to wide.
    public enum Audience { Me, Link, All }
    public enum Kind { Send, Trust }
    /// Picks: it asks who may see it every time, so an answer is part of the job.
    public sealed record Place(string Name, string Said, string[] Hosts, string[] Apps, What Does, string[] Go, bool Picks = false) {
        public bool Equals(Place? o) => o?.Name == Name; public override int GetHashCode() => Name.GetHashCode();
        /// The address decides. A name in a title or another part of the address doesn't. Without an address only the app itself counts.
        /// It has to be the whole address: "https://" may not be missing here, because then nobody knows whether the page is the real one.
        public bool At(string app, string url) => url == "" ? Apps.Contains(Flat(app)) : url.Contains("://") && Sure.Web(url) is { Scheme: "https", UserInfo: "", IsDefaultPort: true } u && Hosts.Contains(u.Host);
    }
    public static readonly Place[] Places = [
        new("YouTube", "you ?tube|u ?tube|youtub|यू ?ट्यूब|यूटयूब|यूट्यूब", ["studio.youtube.com", "www.youtube.com", "youtube.com"], [], What.Publish, ["publish"], true),
        new("Instagram", "instagram|insta|इंस्टाग्राम|इंस्टा", ["www.instagram.com", "instagram.com"], [], What.Publish, ["share", "post"]),
        new("X", "twitter|x|ट्विटर", ["x.com", "twitter.com"], [], What.Publish, ["post", "tweet"]),
        new("LinkedIn", "linked ?in|लिंक्डइन|लिंकडइन", ["www.linkedin.com", "linkedin.com"], [], What.Publish, ["post"]),
        new("Facebook", "facebook|face book|fb|फेसबुक", ["www.facebook.com", "facebook.com"], [], What.Publish, ["post", "publish", "share now"]),
        new("TikTok", "tik ?tok", ["www.tiktok.com"], [], What.Publish, ["post", "publish"]),
        new("WhatsApp", "whats ?app|what'?s ?app|what'?s up|व्हाट्सएप|व्हाट्सऐप|वॉट्सऐप|वॉट्सएप", ["web.whatsapp.com"], ["whatsapp"], What.Send, ["send"]),
        new("Messages", "i ?messages?|messages", [], ["messages", "phone link"], What.Send, ["send"]),
        new("Telegram", "telegram|टेलीग्राम", ["web.telegram.org"], ["telegram", "telegram desktop"], What.Send, ["send"]),
        new("Mail", "g ?mail|e ?mail|mail|ईमेल|मेल", ["mail.google.com"], ["mail", "outlook", "outlook (new)"], What.Send, ["send"]),
        new("Drive", "(?:google )?drive|गूगल ड्राइव", ["drive.google.com"], [], What.Upload, []),
        new("Claude", "claude|clot|cloud", ["claude.ai"], ["claude"], What.Upload, [])];
    static readonly (string said, string[] ends)[] kinds = [
        ("video|reel|short|clip|film|movie|vlog|recording|वीडियो|विडियो|रील", ["mp4", "mov", "m4v", "avi", "mkv", "webm"]), ("photo|picture|image|pic|screenshot|poster|logo|foto|फोटो|तस्वीर", ["png", "jpg", "jpeg", "heic", "gif", "webp"]),
        ("audio|song|podcast|गाना", ["mp3", "wav", "m4a", "aac"]), ("pdf", ["pdf"]), ("presentation|slides|deck|ppt", ["ppt", "pptx", "key", "pdf"]), ("sheet|spreadsheet|excel", ["xlsx", "xls", "csv", "numbers"]), ("file|document|doc|report|फाइल", [])];
    static readonly string atAll = string.Join("|", Places.Select(p => p.Said)), kindAll = string.Join("|", kinds.Select(k => k.said));

    /// What is about to happen. Files: all that went to this place in this task or lies in the message. Gift: the file a chooser is about to hand over. Shown: who may see it, if the page says so.
    public sealed record Act {
        public Kind Kind = Kind.Send; public string Label = "", Role = "button", App = "", Url = "", Title = "", To = "", Draft = ""; public IReadOnlyList<string> Files = []; public string? Gift; public Audience? Shown;
    }

    public What Does { get; private set; } public List<Place> Where { get; private set; } = []; public Audience? Who { get; private set; } public string? Text { get; private set; } public string Person { get; private set; } = ""; public string Ask { get; private set; } = "";
    public DateTimeOffset Begun { get; private set; }
    // Filed: it is about a file. Off: you took it back. named: the words of the request still tell which file. extra: a thumbnail and the like: allowed there, but not the thing itself.
    // files: known to be the one you meant. used: places where it is done.
    HashSet<string> ends = [], extra = [], files = [], used = []; List<string> heard = []; bool named = true; public bool Filed { get; private set; } public bool Off { get; private set; }
    public IReadOnlyCollection<string> Ends => ends; public IReadOnlyCollection<string> Files => files;
    Mandate() { }
    public Mandate Copy() { var m = new Mandate(); m.Take(this); return m; }
    void Take(Mandate o) { Does = o.Does; Where = [.. o.Where]; Who = o.Who; Text = o.Text; Person = o.Person; Ask = o.Ask; Begun = o.Begun; ends = [.. o.ends]; extra = [.. o.extra]; files = [.. o.files]; used = [.. o.used]; heard = [.. o.heard]; named = o.named; Filed = o.Filed; Off = o.Off; }
    bool Same(Mandate o) => Does == o.Does && Where.SequenceEqual(o.Where) && Who == o.Who && Text == o.Text && Person == o.Person && Ask == o.Ask && Begun == o.Begun && ends.SetEquals(o.ends) && extra.SetEquals(o.extra) && files.SetEquals(o.files) && used.SetEquals(o.used) && heard.SequenceEqual(o.heard) && named == o.named && Filed == o.Filed && Off == o.Off;

    // MARK: words

    /// When a sentence takes too long this throws, and whoever began it says no.
    static bool Hit(string p, string s) => Like.Of(p, true).IsMatch(s);
    static Match[] All(string p, string s) => [.. Like.Of(p, true).Matches(s).Cast<Match>()];
    static string[]? Part(string p, string s) => Like.Of(p, true).Match(s) is { Success: true } m ? [.. m.Groups.Cast<Group>().Select(g => g.Value)] : null;
    static string Cut(string p, string s, string w = " ") => Like.Swap(s, p, w, true);
    static string Flat(string s) => Like.Swap(string.Concat(s.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format)).ToLowerInvariant().Replace('’', '\''), "[“”„«»]", "\"").Flat();
    const string end = "(?=$|[ ,.;:!?।\"])", start = "(?:^|(?<=[ ,.;:!?।\"]))";
    const string fill = "(?:hey|hi|ok|okay|so|now|just|please|plz|kindly|also|then|and|blinky|quickly|directly|go ahead and|i want you to|i need you to|i'd like you to|help me(?: to)?|(?:can|could|would|will) you|ab|aur|phir|bhai|yaar)";
    const string verb = "(?:upload|up load|uplode|publish|post|put|share|tweet)";
    /// An order, not a story: at the start of a clause in English, with karo or kar do in Hindi.
    const string order = $"(?:^|[,.;!] ?|{start}(?:and|then|also|aur|phir) )(?:{fill}[ ,]+)*({verb}|(?:click|press|hit|tap)(?: on)?(?: the)? (?:post|publish|share))(?! (?:karna|karne|karun|karoon|karu|kiya|ho|hua|kar (?:doon|dun|raha|rahi|liya|diya|chuka))){end}";
    const string hindi = $"{start}(?:(?:upload|up load|publish|post|share|tweet|अपलोड|पब्लिश|पोस्ट|शेयर)(?: bhi)? (?:karo|kar ?do|kar ?de|kar ?dena|kar dijiye|kijiye|karna(?! hai| tha| chah)|kr do|करो|कर दो|कर दे|कर देना|कर दीजिए|कीजिए|करना(?! है| था| चाह))|(?:daal|dal|chadha) (?:do|de|dena|dijiye)|(?:डाल|चढ़ा) (?:दो|दे|देना|दीजिए)){end}";
    const string neg = "don'?t|do not|dont|never|not|no|without|won'?t|shouldn'?t|can'?t|cannot|nahi|nahin|nai|mat|naa|na|नहीं|मत|ना|न";
    /// You take it back, want to see it first, want it later, or only under a condition.
    const string hold = $"{start}(?:{neg}|draft|drafts|prepare|preview|only (?:upload|write|make|fill|prepare)|sirf (?:upload|likh|bana)|unless|until|till|if|agar|when|whenever|once|jab|before|pehle|पहले|अगर|जब|later|baad|बाद|tomorrow|tonight|kal|कल|or|ya|या|schedule[d]?|monday|tuesday|wednesday|thursday|friday|saturday|sunday|next week|(?:at|by) \\d.*|in \\d+ (?:min|hour|day).*|after (?:i|my|he|she|they|we|you)|wait|hold|stop|cancel|ruko|ruk|रुको|रुक|check with|ask me|ask .{{1,20}} first|show me|let me|dikha\\w*|दिखा\\S*|i'?ll|i will|i'm going to|main khud|myself|maybe|perhaps|shayad|शायद|pretend|example|remember|always|every|everyday|har|learn|paid|ads?|boost|promote\\w*|campaign|sponsor\\w*|yet|abhi mat|leave|just save|save it|get ready|(?:write|make|create|compose) (?:a |an |the |one |me )*(?:post|tweet|message|reel|story)){end}";
    const string tale = $"{start}(?:said|says|saying|told|asked|asks|wrote|writes|bola|bole|boli|kaha|kehta|kehti|likha|कहा|बोला|लिखा){end}";
    const string wonder = $"\\?|^(?:how|why|what|which|where|when|who|is(?! \\S+ ko )|are|did|do|does|has|have|should|shall|may|can i|could i|kya|kaise|क्या|कैसे){end}|{start}(?:kaise|kahan|kyun|kaun\\w*|kitn\\w*|कैसे|कहाँ|कहां|क्यों|कौन\\S*){end}";
    /// A yes that isn't yours alone, or an account the words don't settle.
    const string whom = $"{start}(?:group|page|community|close friends|(?:for|with|to|only) (?:my |the |our )?(?:close )?(?:friends|family|team|followers|subscribers|members|client|clients|kids|children|class|school)|(?:other|second|old|new|work|office|business|company|client'?s?|brand|his|her|their|doosr\\w+|dusr\\w+) (?:account|channel|profile|page|id)|(?:these|those|both|all|all of|every|ye sab|saari|sabhi) (?:the |my |of )?(?:\\w+ )?(?:videos|photos|pictures|clips|files|reels|images|them|places)|share (?:\\S+ ){{1,7}}with (?!(?:the |a |an |this |my )*(?:\\w+ )?(?:title|caption|thumbnail|text|description|words|hashtags?))){end}";
    /// Words that sound like no but say yes, or that wait for something that belongs to the job itself.
    static string Ease(string s) {
        var t = Cut($"{start}(?:(?:please )?(?:don'?t|do not|no need to|without|stop) (?:ask|asking|wait for|waiting for|bother|bothering|check with|checking with)(?: me| my (?:yes|permission|ok))?(?: again| anything| every time| for (?:permission|a yes))*|mujh ?se mat (?:pucho|puchna|poocho|poochna)|(?:bina|without) (?:puche|pooche|permission)){end}", s);
        t = Cut($"{start}(?:and )?(?:when|once|after|jab) (?:it|that|this|the upload|the video)(?:'s| is| has)?(?: been)? (?:done|finished|uploaded|processed|over|complete|completed){end}", t); t = Cut($"{start}(?:it'?s |it is |this is |they'?re )?(?:not|nahi) (?:made )?for (?:kids|children){end}|{start}(?:bachon ke liye nahi)(?: hai)?{end}", t);
        return t.Flat().Trim(' ', ',', '.', ';');
    }
    /// Null: nothing was said. Two at once: unclear, so the narrow one. The second value says that they didn't agree.
    static (Audience? who, bool both) Seen(string s) {
        var l = new List<Audience>(); if (Hit($"{start}(?:private|privately|only me|just me|only i|sirf (?:main|mere liye|mujhe)|प्राइवेट){end}", s)) l.Add(Audience.Me); if (Hit($"{start}(?:un ?listed|on listed|link only|(?:only )?(?:people |anyone )?with the link|अनलिस्टेड){end}", s)) l.Add(Audience.Link);
        if (Hit($"{start}(?:public|publicly|everyone|everybody|the world|sab ?ko|sabke liye|पब्लिक|सबके लिए|सबको){end}", s)) l.Add(Audience.All); return (l.Count > 0 ? l[0] : null, l.Count > 1);
    }
    /// The places that belong to the order: named in its own clause. Otherwise the only one that was named at all.
    static List<Place>? Find(string s) {
        List<Place> on(string x, bool loose) => [.. Places.Where(p => Hit($"{start}(?:on|onto|to|in|into|at|via|over|open|and)(?: to)?(?: my| our| the)?(?: own)? (?:{p.Said}){end}|{start}(?:{p.Said}) (?:par|pe|pr|per|mein|me|ko|पर|पे|में|को){end}", x) || loose && Hit($"{start}(?:{p.Said}) (?:videos?|shorts?|reels?|post|story|tweet|channel|वीडियो){end}", x))];
        var cuts = All($"[,;!।] ?|\\.(?= |$) ?|{start}(?:and|then|aur|phir|और|फिर) ", s).Where(c => !Hit($"^(?:(?:on|to|also|bhi) )*(?:{atAll}){end}", s[(c.Index + c.Length)..])).ToArray();
        var mine = new List<Place>(); foreach (var (at, len) in All(order, s).Select(m => (m.Groups[1].Index, m.Groups[1].Length)).Concat(All(hindi, s).Select(m => (m.Index, m.Length)))) {
            int a = cuts.LastOrDefault(c => c.Index + c.Length <= at) is { } u ? u.Index + u.Length : 0, b = cuts.FirstOrDefault(c => c.Index >= at + len)?.Index ?? s.Length; var x = s[a..b];
            var l = on(x, false); foreach (var p in l.Count == 0 && Hit($"{start}(?:upload|up load|uplode|publish|अपलोड|पब्लिश|daal|dal|डाल){end}", x) ? on(x, true) : l) if (!mine.Contains(p)) mine.Add(p);
        }
        if (mine.Count == 0) { mine = on(s, false); if (mine.Count != 1) return null; }
        return mine;
    }
    const string about = "(?:titles?|captions?|thumbnails?|covers?|descriptions?|tags?|hashtags?)";
    static readonly string at = atAll, what = kindAll, on = $"(?:on|onto|to|in|into|at|via|over)(?: to)?(?: my| our| the)?(?: own)? (?:{at})|(?:{at}) (?:par|pe|pr|per|mein|me|ko|पर|पे|में|को)";
    static readonly string free = $"{start}(?:{fill}|{verb}|अपलोड|पब्लिश|पोस्ट|शेयर|jao|jaao|jaake|jaakar|जाओ|जाकर|karo|kar|do|de|dena|kr|kijiye|dijiye|daal|dal|chadha|करो|कर|दो|दे|देना|दीजिए|कीजिए|डाल|चढ़ा|भी|bhi|to|on|and|as|a|an|the|my|our|it|its|this|that|is|ye|yeh|yah|isko|ise|इसे|इस|यह|ये|को|ko|me|for|go|first|open|click|press|hit|tap|button|pick|choose|select|file|chooser|manager|finder|from|in|desktop|downloads|movies|documents|pictures|folder|mera|meri|मेरा|मेरी|public|publicly|private|privately|unlisted|everyone|everybody|sab|sabko|sabke|liye|keep|make|set|visibility|only|link|with|today|right|away|too|well|once|by|yourself|there|site|website|app|channel|page|studio|all|way|steps?|done|finish|whole|thing|new|again|और|फिर|अब|पब्लिक|सबके|लिए|{what}|{at}){end}";
    /// Every part of the sentence has to be one it knows. A word it can't place may be the one that says later, not all of it, or not you: then it is asked.
    static bool Clear(string h) {
        if (Hit($"{start}(?:this evening|evening|night(?=$|[,.]| ko)|at (?:night|noon|midnight|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)|morning|afternoon|raat|shaam|sham|subah|dopahar|baje|शाम|रात|सुबह|बजे|next (?:month|year)|except|skip|avoid|pause|unpublished|forget|scratch|sorry|i mean|parso\\w*|परसों|afterwards|sends|gives|brings|review|approv\\w*|decide\\w*|sees?|check\\w*|look|dekh\\w*|देख\\S*|chhod\\w*|chod\\w*|test){end}", Cut($"{start}(?:when|once) i(?:'m| am) done{end}", h))) return false;
        return Cut($"[,;:!।] ?|\\. |{start}(?:and|then|aur|phir|और|फिर) ", h, "\n").Parts('\n').All(c => {
            var x = c.Trim(' ', '.', '"'); if (x == "") return true;
            if (Hit($"{start}{about}{end}", x) && Sure.Hit($"^(?:{fill} )*(?:choose|pick|select|add|write|use|set|give|make|put|find|create|with|title|caption|description|thumbnail){end}|^(?:a |an |the |my )?(?:good |nice )?{about}$|(?:likh\\w*|chun\\w*|laga\\w*|bana\\w*|daal|dal)(?: (?:do|de|dena|lena|lo))?$|(?:लिख|चुन|लगा|बना|डाल)\\S*(?: (?:दो|दे|देना|लो))?$", x)) return true;          // how to dress it is Blinky's to decide
            x = Cut($"^(?:(?:{fill}) )*(?:{verb})(?: up)? .{{1,90}}? (?={on}{end})", x, ""); x = Cut($"^.{{1,90}}? (?=(?:{at}) (?:par|pe|pr|per|mein|me|ko|पर|पे|में|को){end})", x, ""); x = Cut($"{start}(?:{on}){end}", x);
            x = Cut($"{start}with (?:a |an |the |my )*(?:\\w+ )?(?:{about})(?: and (?:a |an |the )*(?:\\w+ )?(?:{about}))*(?: \\S+\\.\\w+)?{end}", x); return Cut(free, x, "").Trim(' ', ',', '.', '\'', '"') == "";
        });
    }
    static bool Orders(string s) => Hit(order, s) || Hit(hindi, s);

    // MARK: reading the request

    /// Null: it allows nothing by itself, and everything is asked as before.
    /// others: what else you may have said, from the second recognizer. If one of them says no, or another place or person, that counts. phone: the words came through a model. sure: nobody else can have said it.
    public static Mandate? Of(string said, IReadOnlyList<string>? others = null, bool phone = false, bool sure = true, DateTimeOffset? at = null) {
        var now = at ?? DateTimeOffset.UtcNow; try {
            if (phone || !sure || One(said, now) is not { } m) return null; var good = new List<string>();
            foreach (var o in others ?? []) {
                var x = Ease(Head(Flat(o)).h); if (Hit(hold, x) || Hit(whom, x) || Hit(tale, x) || Hit($"^(?:did|do i|should|shall|how|has|have|is it){end}", x)) return null;
                if (One(o, now) is not { } v) continue; good.Add(Flat(o));
                if (v.Does != m.Does || !v.Where.SequenceEqual(m.Where) || v.Who != m.Who || v.Person != m.Person || (v.Text == null) != (m.Text == null) || !Words(v.Text ?? "").SequenceEqual(Words(m.Text ?? "")) || !v.ends.SetEquals(m.ends)) return null;
            }
            m.heard = good; return m;          // a file is known by its name only if every version has that name
        } catch (RegexMatchTimeoutException) { return null; }          // too long to be sure of it
    }
    /// What is to be written is taken out first, so a "not" in a message isn't a no to sending it. The order, the words in it, and whether they are only a title.
    static (string h, string? words, bool title) Head(string s) {
        if (Part("^(.*?)(\\b(?:title|name|called|titled|naam)\\b(?: is| as)? ?)?\"([^\"]+)\"(.*)$", s) is { } a) return a[4].Contains('"') ? (s, null, false) : ((a[1] + a[2] + a[4]).Flat(), a[3], a[2] != "");
        if (Part($"^(.*?){start}(?:with (?:the )?title|titled|title is|called){end} ?(.+?)((?:,| and| then) (?:then |and )?(?:{verb})\\b.*| (?:on|to) (?:my )?(?:{atAll}).*)?$", s) is { } b) return (b[1] + b[3], b[2], true);
        if (Part("^(.*?)(?: (?:that|saying|which says|ki|कि)|:) (.+)$", s) is { } c && Hit("\\b(?:send|tell|message|text|whatsapp|e?mail|post|tweet|write|bol|bolo|bata|batao|bhej\\w*|likho)\\b|भेज|बोल|बता|लिख|पोस्ट", c[1])) return (c[1], c[2], false); return (s, null, false);
    }
    static Mandate? One(string said, DateTimeOffset at) {
        var s = Flat(said); if (s.Len() is <= 5 or >= 900) return null; var (h, words, title) = Head(s);
        h = Cut("[.!]+$", Ease(Cut("^(?:(?:hey|hi|ok|okay|please|so|blinky)[ ,]+)*(?:can|could|would|will) you (.*?)\\??$", h, "$1")), "");
        if (Hit(hold, h) || Hit(tale, h) || Hit(wonder, h) || Hit(whom, h)) return null;
        // "…that I'm late, but don't send it yet": the no is behind the message.
        if (words != null && !title && Hit($"{start}(?:{neg}|before|first|draft|later|until|wait|pehle|baad){end}.{{0,30}}(?:send|post|publish|upload|bhej|भेज|see|check|dikha|draft)|(?:send|post|publish|bhej\\w*|भेज\\S*) .{{0,12}}(?:later|mat|nahi|मत|नहीं|draft|tomorrow|kal)|{start}(?:show me|let me (?:see|check|read)|as a draft|mujhe dikha\\w*)", words)) return null;
        var who = Seen(h); if (who.both) return null;
        var m = new Mandate { Begun = at, Ask = s, Who = who.who };
        foreach (var k in kinds) if (Hit($"{start}(?:{k.said}){end}", Cut($"{start}(?:youtube )?(?:thumbnail|cover)(?: {start}(?:image|picture|photo))?", h))) { m.ends.UnionWith(k.ends); m.Filed = true; }
        if (Part($"\\S\\.([a-z0-9]{{2,5}}){end}", Cut($"{start}(?:thumbnail|cover) \\S+", h))?[1] is { } e && kinds.Any(k => k.ends.Contains(e))) { m.ends = [e]; m.Filed = true; }
        if (Orders(h) && Find(h) is { } l) {
            if (!Clear(h)) return null;
            var p = l.Where(x => x.Does == What.Publish).ToList(); var u = l.Where(x => x.Does == What.Upload).ToList();
            if (p.Count > 0) {
                m.Does = What.Publish; m.Where = p; m.Text = title ? null : words?.Trim();
                if (m.Text == null && !m.Filed) { if (!title && !Hit($"{start}(?:this|it|ye|yeh|is(?= \\S+ ko)|isko|ise|yah|इसे|यह|इस){end}", h)) return null; m.Filed = true; }          // "upload speed on YouTube" is no order
                return m;
            }
            if (u.Count == 0 || u.Count != l.Count || words != null || !m.Filed) return null; m.Does = What.Upload; m.Where = u; return m;
        }
        h = Cut($" (?:a|the|one|ek) (?:quick |short )?(?:message|msg|text|mail|email){end}", h, "");
        // To one person, by name, in a place that was named, with the words or the file.
        m.Does = What.Send; var chat = Places.Where(p => p.Does == What.Send).ToArray(); string any = string.Join("|", chat.Select(p => p.Said)), name = "([\\p{L}\\p{M}]+(?: [\\p{L}\\p{M}]+){0,2}?)", off = end;
        string[] forms = [$"^(?:{fill}[ ,]+)*(?:send|message|text|tell|write|dm|ping)(?: a| an)?(?: message| mail| email| text)?(?: to)? {name} (?:on|via|over|in|by) (?:my )?({any}){off}(.*)$", $"^(?:{fill}[ ,]+)*(whatsapp|e?mail) {name}$", $"^(?:{fill}[ ,]+)*send(?: this| the)?(?: message| mail| text| words)? to {name} (?:on|via|over|in) (?:my )?({any})$",
                          $"^(?:{fill}[ ,]+)*{name} ko ({any}) (?:par|pe|per) (?:message |msg )?(?:bolo|bol do|bata do|batao|bhejo|bhej do|likho|kar do|karo)$", $"^{name} को ({any}) (?:पर|पे) (?:मैसेज )?(?:बोलो|बोल दो|बता दो|बताओ|भेजो|भेज दो|लिखो)$"];
        for (int i = 0; i < forms.Length; i++) {
            if (Part(forms[i], h) is not { } g) continue; var (n, w) = i == 1 ? (g[2], g[1]) : (g[1], g[2]); var rest = i == 0 ? g[3].Trim(' ', ',', ':') : "";
            if (chat.FirstOrDefault(p => Sure.Hit($"^(?:{p.Said})$", w)) is not { } to || Hit($"{start}(?:everyone|everybody|all|them|him|her|it|this|that|me|us|the|a|my|our|and|or|team|family|friends|sab|sabko|usko|unko|message|file|video|photo|picture){end}", n)) return null;
            var t = words ?? (rest == "" ? null : rest); if (t == null || words != null && rest != "" || m.Filed || title) return null;
            if (words == null && (Hit(hold.Replace(neg + "|", ""), t) || Hit($"{start}(?:{neg}) (?:send|post|bhej)", t))) return null;
            m.Where = [to]; m.Person = n; m.Text = t; return m;
        }
        return null;
    }

    // MARK: what you say later

    /// Halfway through. Fewer rights always, more only in your own clear words. aside: said while the task rests, so it may be about something else and can only take away. True: something changed.
    public bool Correct(string said, IReadOnlyList<string>? others = null, bool phone = false, bool sure = true, bool aside = false) {
        var was = Copy(); try { Hear(said, others ?? [], !phone && sure && !aside, aside, was); } catch (RegexMatchTimeoutException) { Off = true; } return !Same(was);
    }
    void Hear(string said, IReadOnlyList<string> others, bool mine, bool aside, Mandate was) {
        if (aside && (Of(said) != null || !Hit($"{start}(?:{verb}|publish\\w*|post\\w*|send|bhej\\w*|public|private|unlisted|draft|video|photo|reel|file|it|that|this|ise|isko|go live|wait|hold|stop|pause|cancel|ruko?|{atAll}){end}|भेज|पब्लिश|पोस्ट|अपलोड|रुक", Flat(said))) && said.Parts(' ').Length > 3) return;
        if (mine && Of(said, others) is { } m) {
            Take(m); used = [.. was.used.Where(n => m.Does == was.Does && m.Where.Any(p => p.Name == n))]; if (files.Count == 0 && m.Does == was.Does && (was.ends.IsSupersetOf(m.ends) || m.ends.Count == 0)) { files = Points(m.Ask) ? [.. was.files] : []; if (ends.Count == 0) ends = [.. was.ends]; }
            if (m.Does == was.Does && m.Does == What.Publish && !was.Off && Points(m.Ask) && Hit($"{start}(?:also|too|as well|bhi|भी){end}", Ask)) { Where = [.. was.Where, .. m.Where.Where(p => !was.Where.Contains(p))]; used = [.. was.used]; } return;
        }
        int i = -1; foreach (var o in others.Prepend(said)) {
            i++; var raw = Flat(o); var s = Ease(raw); if (s == "") continue;
            // About the title or the thumbnail, not about whether.
            if (Hit($"{start}(?:thumbnail|title|caption|description|tags?|playlist){end}", s) && !Hit($"{start}(?:{verb}|publish\\w*|post\\w*|send|bhej\\w*|wait|hold|pause|stop|cancel|ruko?|go(?:es)? live|show me|let me|ask me|i want to|before|first|pehle|dikha\\w*|public|private|unlisted|draft){end}|भेज|रुक|पहले|दिखा", s)) continue;
            string shy = $"{start}(?:(?:{neg}) (?:make |keep |set )?(?:it |this |that )?(?:to )?(?:public|publicly)|(?:public|पब्लिक) (?:mat|nahi|मत|नहीं)(?: karo| karna| करो)?){end}"; bool less = Hit(shy, s); if (less) s = Cut(shy, s);
            var (who, both) = Seen(s); if (less) { var narrow = new[] { who, Who, Audience.Me }.OfType<Audience>().Where(x => x != Audience.All).ToArray(); Who = narrow.Min(); }
            else if (who is { } w) { if (both || w < (Who ?? Audience.All)) Who = w; else if (mine && i == 0 && !Hit(hold, s)) Who = w; }
            s = Cut("^(?:no|nahi|nahin|नहीं)[ ,]+(?=" + (who != null ? "" : "(?:on|to) |.*instead") + ")", s, "");
            if (Hit($"{start}(?:wrong|another|different|other|not (?:this|that)|doosr\\w+|dusr\\w+|galat|गलत|दूसर\\S+) ?(?:one|file|video|photo|picture|clip|wal\\w+)?{end}", s) && !Hit($"{start}(?:stop|wait|ruko){end}", s)) { files = []; named = mine && i == 0; Ask = raw; continue; }
            if (Hit($"{start}(?:instead|rather|ke bajaye|ki jagah|की जगह){end}", s)) {
                var l = Places.Where(p => Hit($"{start}(?:on|to) (?:{p.Said}){end}|{start}(?:{p.Said}) (?:par|pe|पर|instead){end}", s)).ToArray(); if (mine && i == 0 && others.All(x => !Hit(hold, Ease(Flat(x)))) && l.Length == 1 && l[0].Does == Does && Does != What.Send && !Hit(whom, s)) Where = [.. l]; else Off = true; continue;
            }
            if (Hit(hold, s) || Hit(whom, s) || Hit($"{start}(?:pause|skip|avoid|forget|scratch|evening|tonight|raat|shaam|subah|baje|शाम|रात|go live|(?:want|like|has|have|needs?|should|must) (?:to )?(?:see|check|read|look|approve)|(?:see|check|read|look at) .{{0,20}}first){end}", s)) { Off = true; continue; }
            if (Off && was.Off && mine && i == 0 && others.Count == 0 && !Hit(wonder, s) && Sure.Hit($"^(?:{fill}[ ,]+|yes[ ,]+|haan[ ,]+)*(?:{verb}|send)(?: it| this| that| now| ab| please)*$|^(?:ab |abhi |haan |ise |isko )*(?:publish|post|upload) (?:karo|kar do|kar de)$|^(?:अब |हाँ |इसे )*(?:पब्लिश|पोस्ट|अपलोड) (?:करो|कर दो)$", s)) Off = false;          // you said it after all
        }
    }

    // MARK: which file

    static string Last(string f) => Sure.Last(f).ToLowerInvariant();
    /// The one you meant, as far as the PC itself can tell when you say it. chosen: selected in File Explorer. front: open in front. newest: the newest of its kind, newest first. Never what the model looked for.
    public void Look(IReadOnlyList<string> chosen, string? front = null, IReadOnlyList<string>? newest = null) {
        if (!Filed || files.Count > 0 || !named) return; bool fits(string f) => Sure.End(f) is var e && e != "" && (ends.Count == 0 || ends.Contains(e));
        if (Sure.Hit($"{start}(?:latest|newest|most recent|last|sabse nay[aie]|सबसे (?:नया|नई|नयी)) (?:{thing}){end}", Ask)) { if (newest?.Count > 0 && fits(newest[0])) files = [newest[0]]; return; }
        if (Points(Ask)) { if (chosen.Count == 1 && fits(chosen[0])) files = [chosen[0]]; else if (chosen.Count == 0 && front != null && fits(front)) files = [front]; }
    }
    static readonly string thing = $"(?:new |youtube |instagram |short |selected )*(?:{kindAll})";
    /// "This video", "upload it": the one in front of you. "This evening" and "make it public" point at no file.
    static bool Points(string s) => Sure.Hit($"{start}(?:this|the selected|ye|yeh|is|yah|यह|ये|इस) (?:{thing}){end}|{start}(?:{verb}) (?:this|it){end}|{start}(?:ise|isko|इसे|इसको){end}", s);
    public void Halt() => Off = true;
    /// You said yes to giving exactly this file.
    public void Pin(string f) { if (Cover(f) || ends.Count > 0 && !ends.Contains(Sure.End(f))) extra.Add(f); else files.Add(f); }
    /// By the path when both are known, otherwise by the name. Or every word of its name that means something was in the request.
    public bool Knows(string f) {
        static bool bare(string x) => !x.StartsWith('~') && !x.Contains(':') && x.Parts('/', '\\').Length < 2;
        if (extra.Contains(f) || files.Any(x => Path(x) == Path(f) || (bare(x) || bare(f)) && Last(x) == Last(f))) return true;
        if (!named || files.Count > 0 || Sure.End(f) is var e && (e == "" || ends.Count > 0 && !ends.Contains(e))) return false; return Tells(f, Ask) && heard.All(x => Tells(f, x));
    }
    /// Windows takes C:\A.mov and c:/a.mov for the same file.
    static string Path(string f) => f.Replace('/', '\\').ToLowerInvariant();
    /// A picture for it, only when you named it.
    bool Cover(string f) => Sure.End(f) is "png" or "jpg" or "jpeg" or "webp" && Sure.Hit($"{start}(?:thumbnail|cover|thumb){end}", Ask) && Tells(f, Ask);
    static readonly HashSet<string> dull = [.. "file files video videos image photo picture document with from this that your upload publish post send youtube instagram facebook linkedin twitter whatsapp mail public thumbnail title then please reel short shorts clip movie film recording screenshot export karo wala wali drive google choose click open latest the and for our new mera meri made kids when done make pick first name called now can you blinky channel page one two".Split(' ')];
    static bool Tells(string f, string ask) {
        var w = Sure.Words(Sure.Stem(Last(f))).Where(x => (x.Len() > 2 || x.Any(char.IsNumber)) && !dull.Contains(x)).ToArray(); var a = Sure.Words(ask); return w.Length > 0 && w.All(a.Contains);
    }

    // MARK: is this it?

    public const double Hours = 6;
    /// "My latest video": worth a search of the app's own.
    public bool Latest => Filed && Sure.Hit($"{start}(?:latest|newest|most recent|last|sabse nay[aie]|सबसे (?:नया|नई|नयी)){end}", Ask);
    /// Null: your request was the yes for exactly this. Otherwise why it is asked.
    public string? Refuses(Act a, DateTimeOffset? when = null) {
        var now = when ?? DateTimeOffset.UtcNow; try {
            if (Off) return "taken back"; if ((now - Begun).TotalSeconds > Hours * 3600 || now < Begun) return "too long ago";
            if (Where.FirstOrDefault(x => x.At(a.App, a.Url)) is not { } p) return "another place"; if (used.Contains(p.Name)) return "done there already";
            if (a.Gift is { } g) return a.Kind != Kind.Trust ? "not a file question" : Knows(g) || Cover(g) ? null : "a file you didn't name";
            string l = Cut("\\s*\\([^)]*\\)\\s*$", Flat(a.Label), ""); bool main = a.Files.Any(f => Knows(f) && !extra.Contains(f));
            if (a.Kind == Kind.Trust && Declares(l)) return Declared(l) ? null : "only you can declare that";
            // The only answer it may give a page: public, where the page asks that every time.
            if (a.Kind == Kind.Trust) return Does == What.Publish && p.Picks && l == "public" && a.Role == "option" && Filed && main && Who is null or Audience.All ? null : "a permission or an agreement";
            if (Does == What.Upload || !p.Go.Contains(l) || a.Role != "button" && !(a.Role == "key" && Does == What.Send)) return "another button";
            if (!a.Files.All(f => Knows(f) || Cover(f))) return "a file you didn't name"; if (!(Filed ? main : a.Files.Count == 0)) return Filed ? "the file isn't there" : "a file you didn't name";
            var d = a.Draft.Trim();
            if (Text is { } t) { if (!(Filed && d == "" || Alike(d, t, Person))) return "other words"; } else if (Loaded(d, Ask)) return "the text carries more";
            if (Does == What.Send) { var w = Words(Cut("^\\(\\d+\\) ?", a.To == "" ? Flat(a.Title) : Flat(a.To), "")).Where(x => a.To != "" || x is not ("whatsapp" or "telegram" or "messages" or "web")).ToArray(); return w.Length > 0 && w.SequenceEqual(Words(Person)) ? null : "it isn't certain who gets it"; }
            // Nothing said means as usual there. Said narrower: the page has to show it.
            if (a.Shown is { } s && s > (Who ?? Audience.All)) return "more people than you said"; return Who is null or Audience.All || a.Shown != null ? null : "the page doesn't show who sees it";
        } catch (RegexMatchTimeoutException) { return "too long to be sure"; }
    }
    /// One request, one time in each place. Noted before the click, so a click that seems to do nothing is asked about and never repeated.
    public void Spend(string app, string url) { foreach (var p in Where) if (p.At(app, url)) used.Add(p.Name); }
    /// What was done there, to know the same thing again.
    public HashSet<string> Sign(string app, string url) { var w = Text == null ? "" : string.Join(' ', Words(Text)); return [.. Where.Where(p => p.At(app, url)).SelectMany(p => files.Count == 0 ? [p.Name + "|" + Person + "|" + w] : files.Select(f => p.Name + "|" + Last(f)))]; }

    static string[] Words(string t) {
        var s = Flat(t); foreach (var (a, b) in new[] { ("won't", "will not"), ("can't", "can not"), ("cannot", "can not"), ("n't", " not"), ("i'm", "i am"), ("'re", " are"), ("'ll", " will"), ("'ve", " have"), ("it's", "it is"), ("that's", "that is") }) s = s.Replace(a, b);
        return Sure.Words(s);
    }
    /// Your words, letter for letter apart from commas. A hello with the name may stand in front. Dots inside numbers and addresses count.
    public static bool Alike(string draft, string said, string person = "") {
        var b = Words(said); var a = Words(draft); if (a.Length > 0 && a[0] is "hi" or "hey" or "hello" && b.FirstOrDefault() != a[0]) { a = a[1..]; var n = Words(person); if (n.Length > 0 && a.Take(n.Length).SequenceEqual(n)) a = a[n.Length..]; }
        static IEnumerable<string> marks(string t) => All("[\\p{L}\\p{N}]+(?:[.:/@,_-][\\p{L}\\p{N}]+)+|[₹$€£%#@+?]", Flat(t)).Select(m => m.Value); return b.Length > 0 && a.SequenceEqual(b) && marks(draft).SequenceEqual(marks(said));
    }
    /// A title or a description may be Blinky's own. It may not carry out an address, a number, a link, a tag or a key that you didn't say.
    static bool Loaded(string d, string ask) =>
        d.Length > 1500 || All("https?:\\S+|www\\.\\S+|\\S+@\\S+|@[\\p{L}\\p{N}_]+|\\b\\p{L}[\\p{L}\\d-]*\\.(?!(?:mp4|mov|m4v|mp3|wav|pdf|png|jpe?g|psd|pptx?|js|ts|py|css|html|final)\\b)[a-z]{2,}\\b\\S*|\\+?\\d[\\d -]{5,}\\d|\\b(?=\\w*\\d)(?=\\w*[a-z])\\w{16,}\\b|₹|\\$ ?\\d|paid partnership|sponsored", d).Any(m => !Flat(ask).Contains(Flat(m.Value)));
    /// What only you can declare: for children or not, whose work it is, paid, made with AI. Always a question, unless you said that very thing.
    public static bool Declares(string label) => Like.Hit("made for (?:kids|children)|for (?:kids|children)|child.?directed|paid (?:promotion|partnership)|branded content|altered (?:or synthetic )?content|synthetic|\\bai.generated\\b|made with ai|i (?:confirm|certify|declare|own|have the rights?)|rights? (?:holder|owner)|copyright|age.?restrict|18 (?:and|or) over|terms (?:of|and)|बच्चों के लिए", Flat(label));
    bool Declared(string label) {
        var l = Flat(label); if (!Sure.Hit("made for (?:kids|children)", l) || Hit("feature|policy|learn", l)) return false; bool no = Sure.Hit($"{start}(?:not|nahi) (?:made )?for (?:kids|children){end}|bachon ke liye nahi", Ask), yes = !no && Sure.Hit($"{start}made for (?:kids|children){end}", Ask); return Hit("^no\\b|\\bnot\\b", l) ? no : yes;
    }
    /// Blinky asks whether it may do what you already told it to: "Shall I publish it now?"
    public bool Needless(string said) {
        if (Off || Where.All(p => used.Contains(p.Name)) || Does == What.Upload) return false; var l = Flat(said).Split('.', '!', '\n').LastOrDefault(x => x.Contains('?'))?.Trim(' ', '?') ?? "";
        return Sure.Hit("^(?:so |ok |okay |now )*(?:(?:shall|should|can|may) i|(?:do|would) you (?:want|like) me to) (?:now |just |go ahead and )*(?:" + (Does == What.Send ? "send" : "publish|post|upload|share") + $") (?:it|this|that|the (?:video|photo|reel|post|message))(?: now| (?:on|to) (?:{atAll}))*$", l);
    }
}

/// The yes of the open task and the one of the request you made last. Something else in between can't use up or widen the task's.
public sealed class Mandates {
    public Mandate? Task { get; private set; } public Mandate? Now { get; private set; } HashSet<string> done = [], met = []; Dictionary<string, HashSet<string>> went = [];          // went: what was handed to each site since the request began. met: who got something with your yes in this task
    public IReadOnlyCollection<string> Done => done;
    /// "Don't ask me again", and since when.
    public DateTimeOffset? Free { get; private set; } DateTimeOffset? hadFree;
    /// The same for a request you make while another task rests. Each has its own: a yes for one isn't a yes for the other.
    DateTimeOffset? side, hadSide, last, hadLast; bool beside;          // last: when you said it. It also counts for what you ask for in the half hour after that
    bool aside;                             // you asked for something else while the task rests: its yes isn't for that
    (Mandate? now, Mandate? task) was;              // before the last words
    public Mandates(IEnumerable<string>? done = null) { this.done = [.. done ?? []]; }
    public Mandates Copy() { var m = (Mandates)MemberwiseClone(); m.Task = Task?.Copy(); m.Now = Now?.Copy(); m.done = [.. done]; m.met = [.. met]; m.went = went.ToDictionary(x => x.Key, x => x.Value.ToHashSet()); m.was = (was.now?.Copy(), was.task?.Copy()); return m; }
    static DateTimeOffset Clock => DateTimeOffset.UtcNow;
    public void Permit(DateTimeOffset? at = null) { var t = at ?? Clock; last = t; hadLast = t; if (beside) { side = t; hadSide = t; } else { Free = t; hadFree = t; } }
    /// A job that was given earlier begins with nothing.
    public void Forget() { Free = null; side = null; last = null; hadFree = null; hadSide = null; hadLast = null; }
    public const double Span = 1800;
    public bool Freed(bool alone, DateTimeOffset? now = null) => (alone || !beside ? Free : side) is { } t && ((now ?? Clock) - t).TotalSeconds < Goal.Hours * 3600;
    public void Meets(string app, string to) { if (to.Len() > 1) met.Add(app + "|" + to.ToLowerInvariant()); }
    /// Somebody you named in the task, or who already got something with your yes.
    public bool Knows(string app, string to, string words) {
        var n = to.ToLowerInvariant().Trim(); if (met.Contains(app + "|" + to.ToLowerInvariant())) return true; if (n.Len() < 3) return false; var w = words.ToLowerInvariant();
        for (int i = w.IndexOf(n, StringComparison.Ordinal); i >= 0; i = w.IndexOf(n, i + 1, StringComparison.Ordinal)) if ((i == 0 || !part(w[i - 1])) && (i + n.Length == w.Length || !part(w[i + n.Length]))) return true;
        return false; static bool part(char c) => char.IsLetterOrDigit(c) || c is '@' or '.' || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
    }
    /// It is the task after all.
    public void Resume() { aside = false; beside = false; side = null; Now = null; }
    Mandate? Which(bool alone) => alone ? Task : aside ? Now : Now ?? Task;
    /// Every sentence for Blinky, once. open: a longer task waits. more: it belongs to what it is doing, as an answer or a word in between.
    public void Hear(string said, IReadOnlyList<string>? others = null, bool phone = false, bool sure = true, bool open = false, bool more = false) {
        hadFree = Free; hadSide = side; hadLast = last; if (!more) { beside = open; side = null; if (!open) met = []; } if (!open && !more) Free = null; if (!more && !phone && sure && last is { } l && (Clock - l).TotalSeconds < Span) { if (beside) side = l; else Free = l; }
        if (Leave.Withdrawn(said) || others?.Any(Leave.Opposite) == true) { Free = null; side = null; last = null; } else if (!phone && sure && Leave.Given(said)) { last = Clock; if (beside) side = last; else Free = last; }
        was = (Now?.Copy(), Task?.Copy()); aside = open && !more; if (!open) Task = null; Task?.Correct(said, others, phone, sure, !more);
        if (more && Now != null) Now.Correct(said, others, phone, sure); else if (more && open) Now = null; else { Now = Mandate.Of(said, others, phone, sure); if (!open && !more) went = []; }
    }
    public void Look(IReadOnlyList<string> chosen, string? front = null, IReadOnlyList<string>? newest = null) { if (Task?.Begun == Now?.Begun) Task?.Look(chosen, front, newest); Now?.Look(chosen, front, newest); }
    /// A job at its time: the only file of that kind that came since you gave the job is the one you meant.
    public void Found(IReadOnlyList<string> l) { if (l.Count == 1 && Task is { Filed: true, Off: false } m && m.Files.Count == 0 && (m.Ends.Count == 0 || m.Ends.Contains(Sure.End(l[0])))) m.Pin(l[0]); }
    /// A longer task begins with the request it came from, and ends with it. It began from these words, so they were for Blinky: a dash later on doesn't forget them.
    public void Begin() { if (beside) { Free = side; side = null; beside = false; } Task = Now?.Copy() ?? Task; was = (Now?.Copy(), Task?.Copy()); }
    public void End() { Task = null; Free = null; if (!beside) met = []; }
    public void Stop() { Task = null; Now = null; met = []; went = []; Forget(); beside = false; aside = false; was = default; }

    static string Site(string app, string url) => Sure.Web(url)?.Host is { Length: > 0 } h ? h : app.Trim().ToLowerInvariant();
    public void Handed(string f, string app, string url) { var s = Site(app, url); if (!went.TryGetValue(s, out var l)) went[s] = l = []; l.Add(f); }
    IEnumerable<Mandate> Both => new[] { Task, Now }.OfType<Mandate>();
    /// You answered yes to giving this file there, so it is the one.
    public void Gave(string f, string app, string url) { foreach (var m in Both) if (m.Where.Any(p => p.At(app, url))) m.Pin(f); }
    /// It is about a file, and this isn't it. Then it is asked even if the kind fits: "upload the video" isn't a yes for every video.
    public bool Strange(string f, bool alone, string app = "", string url = "") => Which(alone) is { Filed: true, Off: false } m && (!m.Knows(f) || url != "" && !m.Where.Any(p => p.At(app, url)));
    /// alone: Blinky goes on by itself, so only the task's own request counts.
    public string? Refuses(Mandate.Act a, bool alone, DateTimeOffset? now = null) {
        if (Which(alone) is not { } m) return "nothing was allowed"; if (a.Gift == null) a = a with { Files = [.. a.Files.Union(went.GetValueOrDefault(Site(a.App, a.Url)) ?? [])] };
        if (m.Refuses(a, now) is { } r) return r; if (a.Gift == null && a.Kind == Mandate.Kind.Send && done.Overlaps(Pinned(m, a.Files).Sign(a.App, a.Url))) return "you had that done already"; return null;
    }
    static Mandate Pinned(Mandate m, IEnumerable<string> files) { var x = m.Copy(); if (x.Files.Count == 0) foreach (var f in files.Where(m.Knows)) x.Pin(f); return x; }
    /// Before the click, and also after a yes of yours to the question. Both copies are used up.
    public void Spend(Mandate.Act a) { var l = (went.GetValueOrDefault(Site(a.App, a.Url)) ?? []).Union(a.Files).ToArray(); foreach (var m in Both) { m.Spend(a.App, a.Url); done.UnionWith(Pinned(m, l).Sign(a.App, a.Url)); } }
    public bool Needless(string said, bool alone = false) => Which(alone)?.Needless(said) ?? false;
    /// The last words weren't for Blinky after all. An order in them is forgotten; a no in them stays, to be safe.
    public void Unheard() { Free = Free == null ? null : hadFree; side = side == null ? null : hadSide; last = last == null ? null : hadLast; if (Now?.Begun != was.now?.Begun) Now = was.now?.Copy(); if (Task?.Begun != was.task?.Begun) Task = was.task?.Copy(); }
    /// You said no to a question: from here on everything is asked.
    public void No() { Task?.Halt(); Now?.Halt(); Free = null; side = null; last = null; }
}

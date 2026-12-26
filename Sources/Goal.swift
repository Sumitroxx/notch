// Goal: a task that goes on by itself until it is finished, such as getting another chat to do a job.
// Claude does the steps. This decides when it goes on, when it has to stop, and what it may not say yes to while you aren't talking to it.
// Only calculations, no screen: the self test checks all of it.
import Foundation

struct Goal: Equatable {
    /// working: it is busy with it. waiting: it watches a window for something. held: only you can go on, with an answer or with "go on".
    enum Phase: Equatable { case working, waiting, held }
    /// Why it goes on. came: what it waited for is there. late: it never came. closed: the window is gone. broke: the connection or an answer failed.
    /// unfinished: it ended its turn too early. own: it asked you for something it can do or decide itself. aside: you asked for something else in between. asked: you said "go on".
    /// back: Claude can answer again. hitch: something went wrong where it waits. peek: nothing moves there any more.
    enum Why: Equatable { case came, late, closed, broke, unfinished, own, aside, asked, back, hitch, peek }
    enum Next: Equatable { case go(String), stop(String) }
    static let tries = 3, nudges = 3, most = 60, hours = 6.0          // failed tries, turns that ended early in a row, rounds, and how long in all

    let id: UUID, ask: String, until: String; private(set) var begun: Date
    var phase = Phase.working { didSet { if phase == .held, oldValue != .held { paused = Date() } else if phase != .held, let p = paused { begun += max(0, Date().timeIntervalSince(p)); paused = nil } } }          // the time it waits for you isn't its own
    private var paused: Date?; func age(_ now: Date = Date()) -> Double { (paused ?? now).timeIntervalSince(begun) }
    /// phone: it came through the phone, also after a restart. old: it comes out of the file, so no word of it is a yes any more. log: see Memory.
    var phone = false, old = false, log = Log()
    var fails = 0, idle = 0, rounds = 0, pushed = 0, gains = 0
    var place = "", words = "", then = ""                    // what it waits for, and what comes after that
    var job = Job(), auto = false, hinted = false, peeks = 0        // its milestones. auto: the app saw by itself that this is a longer job
    /// No internet, or the plan limit. It rests until then, and that is no failed try.
    struct Rest: Equatable { let until: Date, net: Bool, say: String }
    private(set) var rest: Rest?; var pauses = 0
    private(set) var story: [String] = []                    // what happened so far, for a connection that knows nothing of it
    init(_ ask: String, until: String, at: Date = Date(), id: UUID = UUID()) { self.id = id; self.ask = String(ask.prefix(600)); self.until = String(until.prefix(300)); begun = at }

    mutating func tell(_ s: String) {
        let t = s.split(whereSeparator: \.isWhitespace).joined(separator: " "); guard t.count > 1, story.last != t else { return }; story.append(String(t.prefix(240))); if story.count > 8 { story.removeFirst() }
    }
    mutating func wait(_ app: String, _ w: String, then t: String) { phase = .waiting; place = app; words = w; then = String(t.prefix(400)) }
    /// One way didn't work. Nil: it may try another. Otherwise why it stops.
    mutating func failed(_ why: String, looked: Bool = false) -> String? { fails += 1; log.failed(why); job.failed(looked: looked); tell("Try \(fails) failed: " + why); return fails >= Goal.tries ? "\(Goal.tries) tries failed" : nil }

    /// This round really changed something, so it isn't one more without progress. Not endlessly: clicking around changes the screen too.
    mutating func gained() { if gains < 6 { gains += 1; idle = 0 } }
    /// What the screen shows now. A milestone that is proven is real progress.
    mutating func see(_ screen: String) -> [Int] { let l = job.see(screen); if !l.isEmpty { proven() }; return l }
    mutating func proven() { idle = 0; pushed = 0; gains = 0; peeks = 0 }
    func over(_ now: Date) -> Bool { age(now) > Goal.hours * 3600 }
    /// Claude can't answer now. Nil: it waits until rest. Otherwise why it can't.
    mutating func pause(_ h: Halt, now: Date = Date()) -> String? {
        pauses += 1; let i = min(pauses, 5) - 1, at: Date, say: String
        switch h { case .net: at = now; say = "No internet"; case .limit(let d): at = d?.addingTimeInterval(60) ?? now.addingTimeInterval([15.0, 30, 60, 60, 60][i] * 60); say = "Your Claude limit is reached"; default: at = now.addingTimeInterval([1.0, 3, 10, 20, 30][i] * 60); say = "Claude isn't answering" }
        guard pauses < 10, !over(at) else { return say + ", for longer than a task may take" }; phase = .waiting; rest = Rest(until: at, net: h == .net, say: say); tell(say + ", so it paused"); return nil
    }
    /// Goes on, or stops for good. The limits are here and not with Claude, so no page and no model can lift them.
    mutating func next(_ why: Why, now: Date = Date()) -> Next {
        if why == .asked { fails = 0; idle = 0; pushed = 0; gains = 0 }                          // you said so yourself
        if why == .came { proven(); job.answered() }; if why == .peek { peeks += 1 }; rest = nil
        let bad: String? = switch why { case .late: "“\(words)” never came in \(place)"; case .closed: "the window of \(place) was closed"; case .broke: "the connection broke off"; default: nil }
        if let bad, let s = failed(bad) { return .stop(s) }
        if why == .own { pushed += 1 }; if why == .unfinished { idle += 1; if idle >= Goal.nudges { return .stop("It got no further") } }
        rounds += 1; if rounds > Goal.most { return .stop("\(Goal.most) rounds were not enough") }
        if over(now), why != .asked { return .stop("It took over \(Int(Goal.hours)) hours") }
        phase = .working
        let gap = old && ["…", "an address"].contains(where: (ask + until).contains) ? "Where … or “an address” stands, the app left something out of its notes. Ask the user for that part in one short question when you need it. Never type it as it stands and never guess it.\n" : ""
        let what = switch why {
        case .back: "Claude couldn't answer for a while, and now it can. The last step may or may not have happened. Look how far it got, and don't do again what is already done."
        case .hitch: "While you waited, \(place) showed that something went wrong. Read what it says. If only the user can solve it, such as a sign-in, tell them. Otherwise put it right: its own Retry first, then another way."
        case .peek: "Nothing has moved in \(place) for a while, and “\(words)” isn't there. Look what is going on. If it is finished after all, go on. If it is still busy, call when again with words that fit better. If it is stuck, put it right."
        case .came: "What you waited for in \(place) has happened. Now: \(then)"
        case .late, .closed: "It didn't work out: \(bad ?? ""). Look what is going on and take another way."
        case .broke: "The connection broke off. Look how far it got, and don't do again what is already done."
        case .unfinished: "You ended your turn, but the task is still open. If it is finished, call goal with action finished. If you wait for something, call when with then. If only the user can go on, ask one short question. Otherwise do the next step now."
        case .own: "You asked the user for something you can do or decide yourself. They gave you the whole job and are not at the Mac. Take the most sensible choice, do that step now with your tools, and go on with the ones after it. The app itself asks them before anything is sent, paid or deleted."
        case .aside: "The user asked for something else in between, and that is over. Go on with the task."
        case .asked: "The user said to go on. A yes to a question is still needed when the app asks for it." + (old ? " You were interrupted, so the screen may be another one now. Look first how far it got, then go on from there." : "")
        }
        return .go("(This is no new message from the user. You are going on by yourself with their task.)\nThe task, in their words: “\(ask)”\nFinished when: \(until)\n" + (story.isEmpty ? "" : "So far:\n" + story.map { "- " + $0 }.joined(separator: "\n") + "\n") + job.brief + gap + log.text + what + (job.ways > 0 && ![.came, .back].contains(why) ? " " + job.other : ""))
    }
    /// The line on the Helper page.
    var label: String { if let r = rest { return r.say + ", goes on later: " + ask.prefix(120) }; let s: String = switch phase { case .waiting: "Waiting for “\(words)” in \(place)"; case .held: "Needs you"; case .working: "Working on it" }; return s + ": " + ask.prefix(120) }
    /// For a request of yours that comes in between.
    var open: String { "(Another task of theirs is still open: “\(ask.prefix(200))”. " + (phase == .waiting ? "It waits for “\(words)” in \(place) and goes on by itself. " : "It waits for the user. ") + "If this message belongs to it, call goal with action resume first. Otherwise leave it alone.) " }

    // MARK: what you say about it

    enum Word { case on, off }
    static func word(_ t: String) -> Word? {
        let p = t.lowercased().components(separatedBy: CharacterSet.alphanumerics.union(.nonBaseCharacters).inverted).filter { !$0.isEmpty }.joined(separator: " ")
        func hit(_ r: String) -> Bool { (p as NSString).range(of: "^(please |ok |okay |hey |now )*(\(r))( please| now)*$", options: .regularExpression).location != NSNotFound }
        if hit("stop|(stop|cancel|end|forget|leave|drop)( doing)? (it|that|this|(the|that|this|my) (task|job)|everything)|stop (watching|waiting|working)( .{1,30})?|never ?mind|ruko|ruk jao|bas|bas karo|रुको|रुक जाओ|बस|बस करो") { return .off }
        if hit("go on|continue|carry on|keep going|resume|(continue|resume|go on with|carry on with|finish) (it|that|(the|that|my) (task|job))|aage badho|jaari rakho") { return .on }; return nil
    }

    // MARK: what it doesn't agree to by itself

    private static func hit(_ p: String, _ s: String) -> Bool { (s as NSString).range(of: p, options: [.regularExpression, .caseInsensitive]).location != NSNotFound }
    /// Words about what can't be taken back, reaches others, costs something or needs you. Whoever says one of them is asking for a reason.
    private static let grave = "\\b(password|passcode|pin|otp|codes?|captcha|touch id|face id|sign(ing)? ?in|log(ging)? ?in|sign ?up|account\\w*|permi\\w*|allow\\w*|approv\\w*|authori\\w*|agree\\w*|accept\\w*|terms|settings|pay\\w*|paid|buy\\w*|purchas\\w*|order\\w*|cost\\w*|price\\w*|charg\\w*|credit\\w*|money|budget\\w*|card|bank|transfer\\w*|donat\\w*|book|booking\\w*|upgrad\\w*|subscri\\w*|unsubscri\\w*|membership\\w*|trial|plan|campaign\\w*|launch\\w*|live|livestream\\w*|stream\\w*|send\\w*|sent|post(s|ed|ing)?|tweet\\w*|publi\\w*|unpublish\\w*|visib\\w*|everyone|anyone|submit\\w*|shar(e|es|ed|ing)|invit\\w*|e-?mail\\w*|messag\\w*|call|contact\\w*|delet\\w*|eras\\w*|remov\\w*|trash|bin|empty|replac\\w*|overwrit\\w*|discard\\w*|cancel\\w*|deactivat\\w*|disabl\\w*|terminat\\w*|truncat\\w*|format|wip(e|es|ed|ing)|clear\\w*|clean\\w*|reset\\w*|revert\\w*|undo\\w*|leave|install\\w*|uninstall\\w*|merg\\w*|push\\w*|commit\\w*|deploy\\w*|releas\\w*|migrat\\w*|production|access|token\\w*|secret\\w*|credential\\w*|sudo|rm|command\\w*|script\\w*|terminal|force\\w*|permanent\\w*|irreversibl\\w*|quit|restart\\w*|shut)\\b|[₹$€£]|\\b(bhej|hata|mita|uda d|paise|paisa|kharid|khareed|bhugtan|nikal d|band kar)|हटा|मिटा|भेज|भुगतान|पैसे|खरीद|डिलीट|डिलिट|पब्लिश|पोस्ट|शेयर|पासवर्ड|ईमेल|मैसेज|रद्द|कैंसल|इंस्टॉल|अनुमति|बंद कर"
    /// It hands a step back that it can do itself, such as "Shall I click Upload?" or "Please drag the file in". What only you can do or decide is not in here.
    static func own(_ said: String) -> Bool {
        let s = said.replacingOccurrences(of: "’", with: "'"); guard !hit(grave, s) else { return false }
        // Which one, what to write, this or that: only you know.
        if hit("\\b(which|what|whats|where|when|who|whom|whose|why|how (many|much|long)|kaun|kaunsa|kaunsi|kya likh|kahan|kab|kitn\\w+)\\b|कौन|कहाँ|कहां|कब|कितन", s), !hit("\\b(let me know|tell me) when you\\b", s) { return false }
        if s.contains("?"), hit("\\b(or|ya)\\b|(^| )या( |$)", s) { return false }; if hit("\\btell me (if|whether)\\b", s) { return false }
        let hand = "(click|press|tap|open|close (the|that|this)|go (on|ahead)|continue|proceed|carry on|keep (going|watching)|upload|attach|add|place|put|drop|drag|copy|paste|type|fill|scroll|download|save|wait|check|look|read|find|search|start|finish|try|switch|do (it|that|this|the))"
        let mine = "(\(hand)|(answer|reply to) (the |that |its )?(other )?(chat|claude|assistant|question)s?)", yours = "(\(hand)|select|choose|pick|move|answer (the|that) (other )?chat)"
        return hit("\\b(shall|should|can|may|could) (i|we)( now| also| just| then)? \(mine)\\b", s) || hit("\\b(want|like|need) me to( now| also| just| then)? \(mine)\\b", s)
            || hit("(^|[.!?\\n] *)((now|then|next),? )*(please |just )\(yours)\\b", s) || hit("(^|[.!?\\n] *)(now|next),? \(yours)\\b", s) || hit("\\b(can|could|would|will) you( please| now| just)* \(yours)\\b", s) || hit("\\byou can (now|then) \(yours)\\b", s)
            || hit("\\b(you('ll)? (need|have) to|you (must|should)|waiting for you to|(let me know|tell me) (when|once) you)( now| just| then|'ve| have)* \(yours)", s) || hit("\\bsay (go on|continue|yes|next)\\b", s)
            || hit("\\b(main?|mai|hum)\\b.*\\b(upload|attach|click|open|continue|start|copy|paste|aage|shuru|jaari|khol)\\w*\\b.*\\b(doon|dun|du|karoon|karun|karu|karoo|badhun|badhoon|badhu|rakhun|rakhoon)\\b", s) || hit("\\b(aage|shuru) (badhun|badhoon|karun|karoon)\\b", s)
            || hit("\\b(dabaiye|dabaiyega|dabaye|dabayein|daba (do|dijiye|dein)|kholiye|khol (do|dijiye)|daal (do|dijiye|dein)|(click|upload|attach|open|drag|copy|paste) (karo|kijiye|karein|karen|kar (do|dijiye|dein)))\\b", s)
            || hit("(मैं|हम).*(अपलोड|अटैच|क्लिक|ओपन|खोल|आगे|शुरू|जारी|कॉपी).*(दूँ|दूं|करूँ|करूं|बढ़ूँ|बढ़ूं|बढ़ूँ|रखूँ|रखूं)|(दबाइए|दबाइये|दबाएँ|दबाएं|दबा दीजिए|खोलिए|खोलें|डाल दीजिए|डालें|(क्लिक|अपलोड|अटैच|ओपन|कॉपी) (करें|कीजिए|कर दीजिए))", s)
    }
    private static let work = "\\b(scenes?|captions?|subtitles?|render\\w*|frames?|video|clips?|audio|music|voice ?over|animation|shots?|cuts?|timeline|part|step|section|chapter|slides?|page|draft|design|colou?rs?|fonts?|text|title|layout|images?|pictures?|photos?|files?|found|ready|done|finished|next|test|preview|seconds|minutes)\\b"
    /// A matter of taste that they left open, such as a title or a thumbnail. In a job it takes a sensible one itself.
    static func taste(_ said: String) -> Bool {
        let s = said.replacingOccurrences(of: "’", with: "'"); guard s.contains("?"), !hit(grave, s), !hit("\\b(who|whom|which (video|file|account|channel|person|one of)|your|photos?|pictures?|pics?|selfies?|screenshots?|phone|number|address|birthday|private|public|unlisted|audience|sponsor\\w*|declar\\w*|disclos\\w*|altered|synthetic|kids|children|age|copyright|licen[cs]e|rights|paid promotion|legal|date|time|amount|name of the)\\b", s) else { return false }
        return hit("\\b(titles?|thumbnails?|cover|description|caption|hash ?tags?|tags|categor(y|ies)|playlist|headline|font|layout|file ?name|wording)\\b", s)
    }
    /// It ends with a question that has to be answered. "Anything else?" is none.
    static func asksYou(_ said: String) -> Bool { let s = said.replacingOccurrences(of: "(?i)[^.!?\\n]*\\b(anything else|what('|’)?s next|something else|help with anything)\\b[^.!?\\n]*\\?", with: "", options: .regularExpression); return s.contains("?") }
    /// It says itself that something is still going on.
    static func busy(_ said: String) -> Bool { hit("\\b(still|uploading|downloading|exporting|processing|waiting|in progress|not (yet|done|finished)|\\d+ ?(%|percent))", said) }
    /// It can't go on without you, and says so without a question: a sign-in, a code, a permission.
    static func needs(_ said: String) -> Bool { hit("\\b(needs?|wants|requires?|waiting for|asks?( you)? (for|to)|asking( you)? (for|to)|please|you (have|need) to|only you can)\\b.{0,50}\\b(sign(ing)?[ -]?in|log(ging)?[ -]?in|password|passcode|(verification|security|sms|one.?time|\\d.digit|2fa|login) code|code (from|sent|on|in) .{0,24}(phone|e-?mail|sms|app)|captcha|permission|touch id|verify (your|it.?s)|your yes)\\b|macos is asking", said) }
    /// What a plain yes may be said to while you aren't there: only whether it should go on, asked at the very end, with nothing grave anywhere near. Everything else is yours, also what isn't understood.
    /// talk: the end of what is in the window. Nil: it couldn't be read, so it is not harmless.
    static func harmless(_ talk: String?, job: String = "") -> Bool {
        guard let t = talk?.replacingOccurrences(of: "’", with: "'"), let q = t.lastIndex(where: { $0 == "?" }), t.distance(from: q, to: t.endIndex) < 240, case let near = String(t[..<q].suffix(1200) + t[q...]), !hit(grave, near), !hit("\\b(above|earlier|as (discussed|described|agreed|planned)|step \\w+|phase|option)\\b", near) else { return false }
        // Code, paths, amounts and other languages aren't understood here, so they are yours.
        if hit("[|`~\\\\{}]|&&|://|\\d{5,}|\\b(curl|wget|ssh|chmod|chown|kill\\w*|drop\\w*|nuk\\w*|wire[ds]?|funds?|prod|database|db|git|npm|pip|brew|keys?|world.readable|hand (it|them|the .{1,20}) over|void|rename\\w*|mov(e|ing) (all|every\\w*))\\b", near) || near.unicodeScalars.contains(where: { $0.properties.isAlphabetic && $0.value > 127 && !(0x900...0x97F).contains($0.value) }) { return false }
        // The sentence before the question has to be about the job, when there is one.
        let said = String(t[..<q].suffix(1200)).replacingOccurrences(of: "[.!?।](?=\\s)", with: "\n", options: .regularExpression).components(separatedBy: "\n").map { $0.trimmingCharacters(in: .whitespaces) }.filter { $0.count > 3 }, mine = Set(job.lowercased().components(separatedBy: CharacterSet.alphanumerics.inverted).filter { $0.count > 3 })
        if said.count > 1 { let b = said[said.count - 2].lowercased(); guard hit(Goal.work, b) || b.components(separatedBy: CharacterSet.alphanumerics.inverted).contains(where: mine.contains) else { return false } }
        let last = t[..<q].components(separatedBy: CharacterSet(charactersIn: ".!?\n।")).last!.trimmingCharacters(in: .whitespaces)
        return hit("^(so |ok |okay |then |now )?,? ?((shall|should|can|may) (i|we)|(do|would) you (want|like) me to) (just |now )?(go on|continue|carry on|keep going|proceed|go ahead|start)( now| here| like this| this way| with (it|this|that|the (next |remaining |other )?(one|part|scene|page|section|file|clip|caption)s?|the rest))?$", last)
            || hit("^(is|are) (that|this|it|these|those) (the )?(right|correct) (one|file|folder|video|image|picture|page)s?$", last) || hit("^(kya )?(main )?(aage badhun|aage badhoon|jaari rakhun|jaari rakhoon)$|^(क्या )?(मैं )?(आगे बढ़ूँ|आगे बढ़ूं|आगे बढ़ूँ|जारी रखूँ|जारी रखूं)$", last)
    }
    /// Did they speak of this file, by its name or by what kind it is? What they didn't speak of isn't given away without a question.
    static func named(_ file: String, in ask: String) -> Bool {
        let n = file as NSString, e = n.pathExtension.lowercased(), a = ask.lowercased(), w = n.deletingPathExtension.lowercased().components(separatedBy: CharacterSet.alphanumerics.union(.nonBaseCharacters).inverted).filter { $0.count > 3 && !["copy", "final", "file", "files", "video", "image", "photo", "document", "with", "from", "this", "that", "your"].contains($0) && Int($0) == nil }
        // What nobody means by "the photo" or "the pdf".
        let own = "passport|aadhaa?r|\\bpan card|\\bvisa\\b|licen[cs]e|salary|payslip|\\bbank|statement|\\btax|\\bitr\\b|contract|\\bnda\\b|medical|prescription|passwords?|\\blogins?\\b|secret|recovery|private|confidential", bare = n.deletingPathExtension.replacingOccurrences(of: "_", with: " ").lowercased() as NSString
        // The very word has to be in the request: "send the bank statement" is no yes for a passport.
        if let r = try? NSRegularExpression(pattern: own, options: .caseInsensitive), r.matches(in: bare as String, range: NSRange(location: 0, length: bare.length)).contains(where: { !a.lowercased().contains(bare.substring(with: $0.range)) }) { return false }
        if w.contains(where: { x in (a as NSString).range(of: "(^|[^\\p{L}\\p{N}])" + NSRegularExpression.escapedPattern(for: x), options: .regularExpression).location != NSNotFound }) { return true }
        let kinds: [(Set<String>, String)] = [(["mp4", "mov", "m4v", "avi", "mkv", "webm"], "video|reel|film|movie|clip|recording|वीडियो|विडियो"), (["png", "jpg", "jpeg", "heic", "gif", "webp", "tiff", "svg"], "photo|picture|image|screenshot|logo|thumbnail|poster|फोटो|तस्वीर"), (["mp3", "wav", "m4a", "aac", "aiff"], "audio|song|music|voice ?over|sound|गाना"), (["ppt", "pptx", "key"], "presentation|slides|deck"), (["srt", "vtt"], "subtitle|caption")]
        return kinds.contains { $0.0.contains(e) && hit($0.1, a) }
    }
    /// Only yes and nothing more, so everything depends on what was asked.
    static func bareYes(_ t: String) -> Bool { hit("^(yes|yeah|yep|yup|ok|okay|sure|go ahead|proceed|haan|हाँ|हां|जी|absolutely|definitely|of course|certainly|please do|sounds good|that works( for me)?|perfect|👍|✅|👌)( please| continue| go on| go ahead| proceed)?[ ,.!]*( ?(please|continue|go on|go ahead|proceed)[.!]*)?$", t.trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: ", ", with: " ")) }
    /// "1" to "Two columns or one column?": the number stands for the words behind it, so those are judged. A yes in disguise, or anything grave near it, isn't one.
    static func picks(_ d: String, _ talk: String?) -> Bool {
        guard let t = talk, hit("^\\d$", d) else { return false }; let near = String(t.suffix(1200)); guard near.contains("?"), !hit(grave, near), !hit("\\b(above|earlier|as (discussed|described|agreed|planned))\\b", near) else { return false }
        let l = near.components(separatedBy: "\n").compactMap { x -> String? in guard let r = x.range(of: "^\\W*\(d)[.):] +", options: .regularExpression) else { return nil }; return String(x[r.upperBound...]) }
        return l.count == 1 && l[0].split(separator: " ").count > 1 && !agrees(l[0]) && !hit("^(yes|no|ok|sure|continue|proceed|go)\\b", l[0])
    }
    /// Other assistants do things when they are told yes. So a yes there counts like the thing itself.
    static func assistant(_ app: String, _ url: String) -> Bool {
        let h = (URL(string: url)?.host ?? "").lowercased(); return hit("\\b(claude|chatgpt|codex|cursor|copilot|gemini|perplexity)\\b", app) || ["claude.ai", "chatgpt.com", "chat.openai.com", "gemini.google.com", "copilot.microsoft.com", "perplexity.ai"].contains { h == $0 || h.hasSuffix("." + $0) }
    }
    /// Does this answer agree to something, or order something that can't be taken back?
    static func agrees(_ t: String) -> Bool {
        let s = t.trimmingCharacters(in: .whitespacesAndNewlines)
        return hit("^(👍|✅|👌)|^(absolutely|definitely|of course|certainly|please do|sounds good|(that )?works for me|that works|perfect|both|all of them|ja|oui|si)\\b.{0,24}$", s) || hit("^(y|yes|yeah|yep|yup|ok|okay|sure|fine|approved?|agreed?|go( ahead)?|proceed|confirm(ed)?|do it|lgtm|haan|ha|theek hai|\\d{1,2}|option \\w+)\\b|^(हाँ|हां|जी|ठीक है)", s)
            || hit("\\b(go ahead|go live|you (can|may)|approved?|allow(ed)?|permission|publish|push|merge|deploy|release|make .{0,24}public|delete|erase|wipe|overwrite|rm -|reset --hard|rewrite (the )?history|send (it|the|this|that|them|him|her)|e-?mail (it|them|him|her)|submit|pay|buy|purchase|order|subscribe|install|sudo)\\b|हटा|भेज|भुगतान", s)
    }
    /// While it goes on by itself, this is what needs your yes on top of everything Guard asks for. It can only add questions, never take one away.
    /// step: click, key or menu. label: the button or the keys. draft: the text that is waiting to be sent. talk: what it answers, see harmless.
    static func asks(_ step: String, _ label: String, draft: String, app: String, url: String, talk: String? = nil, job: String = "") -> String? {
        let ai = assistant(app, url), d = draft.split(whereSeparator: \.isWhitespace).joined(separator: " "), l = label.trimmingCharacters(in: .whitespaces).lowercased(), short = d.count > 150 ? d.prefix(100) + " … " + d.suffix(40) : d[...]
        if step == "key" {
            guard ai else { return nil }; let k = l.replacingOccurrences(of: " ", with: "").split(separator: "+").map(String.init), last = k.last ?? ""
            if ["return", "enter"].contains(last), k.count == 1 || !k.contains("shift") || k.contains("cmd") || k.contains("command") { return d.isEmpty ? "Press \(label) in \(app)?" : agrees(d) && !(bareYes(d) && harmless(talk, job: job)) && !picks(d, talk) ? "Answer this in \(app)?\n“\(short)”" : nil }
            return k.count == 1 && last.count == 1 && (last == "y" || last.first?.isNumber == true) ? "Press \(label) in \(app)?" : nil          // the short way to answer a question there
        }
        guard step == "click" || step == "menu" else { return nil }
        if hit("^(yes\\b.*|confirm\\b.*|proceed\\b.*)$", l) || ai && hit("^(\\d{1,2}[.):]? .*|approve.*|accept.*|allow.*|always.*|run.*|push.*|publish.*|deploy.*|merge.*|commit.*|create (pr|pull request|repo).*|submit.*|ok|okay|delete.*|discard.*)$", l) { return "Click “\(label.prefix(60))” in \(app)?" }
        return nil
    }
}

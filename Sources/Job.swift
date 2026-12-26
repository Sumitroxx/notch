// Job: the milestones of a longer task, and what counts as proof that one is reached. It knows where to go on after something broke.
// Claude writes the milestones and does the steps. This only believes the screen. It gives no rights: what may be sent or given away is up to Guard.
// Only calculations, no screen: the self test checks all of it.
import Foundation

struct Job: Equatable {
    /// signs: words that are on the screen once it is reached. skipped: a later one is proven, but nobody saw this one.
    struct Mark: Equatable { let what: String, signs: [String]; var seen = false, skipped = false }
    private(set) var marks: [Mark] = [], thing = ""          // thing: how the result is called, such as the title of the video
    private(set) var ways = 0, doubts = 0, last = "", out = 0         // ways that led nowhere at this milestone; how often the end couldn't be shown; the button that finishes it, once pressed; out: how many milestones lie behind what has gone out
    private var spot = "", before = Set<String>(), start = Set<String>(), now: [String] = [], warned = false
    /// The first one that isn't proven: that is where it goes on.
    var at: Int? { marks.firstIndex { !$0.seen && !$0.skipped } }
    var done: Bool { marks.last?.seen == true }
    static let most = 20

    // MARK: reading the screen

    private static func hit(_ p: String, _ s: String) -> Bool { (s as NSString).range(of: p, options: [.regularExpression, .caseInsensitive]).location != NSNotFound }
    static func plain(_ s: String) -> String { s.lowercased().components(separatedBy: CharacterSet.alphanumerics.union(.nonBaseCharacters).inverted).filter { !$0.isEmpty }.joined(separator: " ") }
    /// Whole words only, or "unpublished" would show that something is published.
    static func has(_ line: String, _ words: String) -> Bool { let w = plain(words); return !w.isEmpty && (" " + plain(line) + " ").contains(" " + w + " ") }
    /// The front window without numbers and places. The other windows, the Dock and pop-ups that are gone prove nothing.
    static func lines(_ screen: String) -> [String] {
        var o: [String] = []
        for l in screen.components(separatedBy: "\n") {
            if ["Open windows", "Changed by the last step", "Just happened by itself", "Dock:", "The user's pointer", "Selected text"].contains(where: l.hasPrefix) { break }
            let t = l.replacingOccurrences(of: #"^\s*\[\d+\] |\s@\d+,\d+"#, with: "", options: .regularExpression).trimmingCharacters(in: .whitespaces); if t.count > 1 { o.append(t) }
        }
        return o
    }
    /// A button only offers something, and in a field are your own words. Neither shows that it happened.
    private static func offers(_ l: String) -> Bool { hit("^(button|menu|text|combo|check|radio|switch|tab|slider)", l) }
    private static let not = "\\b(not|no|isn.?t|can.?t|cannot|couldn.?t|wasn.?t|won.?t|hasn.?t|fail(ed|ure)?|error|unable|draft|pending|processing|uploading|will be|ready to|about to|save or|before you)\\b|नहीं"
    /// Is this sign on the screen, and wasn't it there before? end: the outcome of all of it, which has to be next to the name of the thing.
    private func shown(_ sign: String, _ old: Set<String>, end: Bool) -> Bool {
        if end, !here { return false }
        return now.indices.contains { i in
            let l = now[i]; guard Job.has(l, sign), !old.contains(l), !end || !Job.offers(l), Job.hit(Job.not, sign) || !Job.hit(Job.not, thing.isEmpty ? l : l.replacingOccurrences(of: thing, with: "", options: .caseInsensitive)) else { return false }; guard end, !thing.isEmpty else { return true }
            let name = Job.plain(thing).split(separator: " ").prefix(6).joined(separator: " ")
            return now.indices.contains { k in abs(k - i) < 7 && !Job.offers(now[k]) && Job.has(now[k], name) && !now[min(i, k)...max(i, k)].contains { Job.hit(Job.not, $0) && !Job.has($0, name) } }
        }
    }

    /// The site or the app, from the first lines of the screen.
    private static func place(_ l: [String]) -> String {
        guard let p = l.first(where: { $0.hasPrefix("Page: ") }) else { return l.first { $0.hasPrefix("App in front: ") } ?? "" }
        return (p.dropFirst(6).components(separatedBy: "://").last ?? "").prefix { !"/?# ".contains($0) }.split(separator: ".").suffix(2).joined(separator: ".")
    }
    /// The outcome shows where the last button was pressed. A chat with another assistant may only say so.
    private var here: Bool {
        let p = Job.place(now); if !spot.isEmpty { return p == spot }
        return !(Job.hit("\\b(publish|post|send|submit|upload|tweet)", marks.last?.what ?? "") && Job.hit("\\b(claude|chatgpt|codex|cursor|copilot|gemini|perplexity|openai)\\b", p))
    }

    // MARK: going through them

    /// Claude's list. Returns what is wrong with it, or nil. What is proven stays proven when the list is written again.
    mutating func plan(_ l: [(what: String, sign: String)], thing t: String, screen: String) -> String? {
        let new = l.map { x in Mark(what: String(x.what.split(whereSeparator: \.isWhitespace).joined(separator: " ").prefix(90)), signs: x.sign.split(separator: "|").map { String($0.trimmingCharacters(in: .whitespaces).prefix(60)) }.filter { Job.plain($0).count > 1 }) }
        guard (2...Job.most).contains(new.count) else { return "steps has to be 2 to \(Job.most) milestones." }; if let i = new.firstIndex(where: { $0.what.count < 3 || $0.signs.isEmpty }) { return "Milestone \(i + 1) needs do, and sign: words that are on the screen once it is reached." }
        if new.last!.signs.contains(where: { Job.hit("^(done|ok|okay|yes|success|finished|complete|publish|post|send|upload|submit|save)$", Job.plain($0)) }) { return "The sign of the last milestone has to show the result itself, such as Video published, not a button and not just Done." }
        let old = marks.filter(\.seen).map(\.what); marks = new; for i in marks.indices.dropLast() where old.contains(marks[i].what) { marks[i].seen = true }
        if start.isEmpty { start = Set(Job.lines(screen)) }; now = Job.lines(screen); before = Set(now); thing = String(t.prefix(80)); return nil
    }
    private mutating func reach(_ i: Int) { if let a = at, a < i { for k in a..<i { marks[k].skipped = true } }; marks[i].seen = true; marks[i].skipped = false; ways = 0; doubts = 0; before = Set(now); if !last.isEmpty, !last.hasPrefix("upload|"), !last.hasSuffix("|") || i >= marks.count - 2 { out = i + 1 }; if i < marks.count - 1 { last = "" } }
    /// Every new look at the screen. Returns the milestones it proves.
    mutating func see(_ screen: String) -> [Int] {
        let l = Job.lines(screen); guard !l.isEmpty else { return [] }; now = l; guard let i = at, marks[i].signs.contains(where: { shown($0, i == marks.count - 1 ? start : before, end: i == marks.count - 1) }) else { return [] }; reach(i); return [i]
    }
    /// Claude says that one is reached, and with which words. They have to be there. Returns why it isn't believed, or nil.
    mutating func claim(_ n: Int, _ words: String) -> String? {
        let i = n - 1; guard marks.indices.contains(i) else { return "There is no milestone \(n)." }; let end = i == marks.count - 1; guard Job.plain(words).count > 1 else { return "seen has to be words that are on the screen now." }
        guard shown(words, end ? start : [], end: end) else { return end ? "“\(words.prefix(60))” doesn't show it: it has to be new on the screen, not a button or a field, and close to “\(thing.isEmpty ? "the result" : thing)”. Look at the place that lists the result." : "“\(words.prefix(60))” isn't on the screen. Look again, or do the step first." }
        reach(i); return nil
    }
    /// The page or the window was lost, and what was there has to be done again from here. What has gone out stays out, so it never goes back before that.
    mutating func back(_ n: Int) -> Bool { guard marks.indices.contains(n - 1), n > out, !done, last.isEmpty || last.hasPrefix("upload|") else { return false }; for i in (n - 1)..<marks.count { marks[i].seen = false; marks[i].skipped = false }; before = Set(now); return true }
    /// looked: Claude saw for itself that it isn't there. After a broken connection nobody knows, so the button stays pressed.
    mutating func failed(looked: Bool) { ways += 1; if looked { last = "" } }
    mutating func missed() { last = "" }          // it wasn't pressed after all
    /// The last one surely went out, and now comes another: the chat has answered, or the next text is typed.
    mutating func another() { if !last.isEmpty, !last.hasPrefix("upload|") { out = max(out, at ?? 0); last = "" } }
    mutating func answered() { if last.hasPrefix("send|") || Job.keyed(last) { another() } }
    private static func keyed(_ k: String) -> Bool { hit("^[^|]*\\b(return|enter)\\|", k) }

    // MARK: the button that finishes it

    /// Without the shortcut behind it: "Send (⌘Enter)".
    private static func name(_ l: String) -> String { plain(l.replacingOccurrences(of: #"\s*\([^)]*\)\s*$"#, with: "", options: .regularExpression)) }
    static func ends(_ label: String) -> Bool { hit("^(send|post|publish|submit|tweet|schedule|share( now)?|upload)$", name(label)) }
    /// Before it is pressed. Pressed twice, the same thing goes out twice. Returns why not now, or nil.
    /// text: what goes out with it, so the next message is another one.
    mutating func press(_ label: String, _ text: String = "") -> String? {
        guard at != nil || marks.isEmpty else { return nil }; let key = Job.name(label) + "|" + Job.plain(text)
        if marks.isEmpty, key.hasPrefix("upload|") { return nil }; if last == key, now.contains(where: { Job.hit("\\b(ready|sure).{0,24}\\b(publish|post|send)|\\bbefore (publishing|posting|sending)\\b", $0) }) { return nil }          // the page itself asks once more
        if last == key || !last.isEmpty && !last.hasPrefix("upload|") && (Job.keyed(last) || Job.keyed(key)) && last.hasSuffix("|" + Job.plain(text)) { return "“\(label)” was already pressed for this, and whether it worked isn't clear yet. Don't press it again. Look where the result shows. If it surely isn't there, call goal with action failed, and then you may." }
        let open = marks.indices.dropLast(2).filter { !marks[$0].seen }; if !warned, Job.ends(label), let a = at, a >= marks.count - 2 || marks.count < 3, !open.isEmpty { warned = true; return "Not yet: " + open.map { "\($0 + 1). \(marks[$0].what)" }.joined(separator: "; ") + ". Nobody has seen that this is done. Check it, call goal with action reached for each, and then press it." }
        return nil
    }
    mutating func pressed(_ label: String, _ text: String = "") { let k = Job.name(label) + "|" + Job.plain(text); if last.isEmpty || last.hasPrefix("upload|") || !k.hasPrefix("upload|") { last = k }; if at == marks.count - 1 { start = Set(now) }; if Job.ends(label) { spot = Job.place(now) } }

    // MARK: the end

    enum End: Equatable { case yes(String), no(String), unproven }
    /// Is it really finished? Saying it twice doesn't make it true. After three times without proof it ends, but not as a success.
    mutating func end(_ words: String, _ screen: String) -> End {
        now = Job.lines(screen); if !done { let bad = marks.isEmpty ? (Job.plain(words).count > 1 && now.contains { Job.has($0, words) && !Job.hit("^(button|menu|tab)", $0) && (Job.hit(Job.not, words) || !Job.hit(Job.not, $0)) } ? nil : "Those words aren't on the screen now.") : claim(marks.count, words); if let bad { doubts += 1; return doubts > 2 ? .unproven : .no(bad + " If it really is finished, go to the place that shows the result and call this again with words that are there. If not, go on.") } }
        let open = marks.filter { !$0.seen }.map(\.what); return .yes(open.isEmpty ? "" : "Nobody saw these, so say it in your answer: " + open.joined(separator: "; ") + ".")
    }

    // MARK: what Claude is told

    /// For a round that knows nothing of the ones before.
    var brief: String {
        let sent = last.isEmpty ? "" : "The button that sends it (\(last.split(separator: "|").first ?? "")) was pressed already. Look for the result first.\n"; guard !marks.isEmpty else { return sent }; let a = at
        return "Milestones\(thing.isEmpty ? "" : " for “\(thing)”"):\n" + marks.enumerated().map { i, m in "\(i + 1). \(m.what): " + (m.seen ? "proven" : m.skipped ? "not checked" : i == a ? "HERE, sign “\(m.signs.joined(separator: "” or “"))”" : "open") }.joined(separator: "\n") + "\n" + sent + "Go on at the first one that isn't proven. Don't do proven ones again. If the page lost them, call goal with action back and the number of the first one that is gone.\n"
    }
    /// Another way each time, never the same step again.
    var other: String {
        switch ways {
        case 0: return ""
        case 1: return "Look with picture: true at what is really there. Close what lies over it. Then use another control for the same thing."
        default: return "Leave that control alone. Take another route: the menu bar, a shortcut, the direct address, the search of that site, or load the page again and go on from its draft."
        }
    }

    // MARK: when a request is such a job

    /// Told by the words alone: publishing something, several things to do, or all of many. One click or a question isn't one.
    static func long(_ ask: String) -> Bool {
        let s = ask.lowercased().replacingOccurrences(of: "’", with: "'"), n = plain(s).split(separator: " ").count
        guard n > 2, !hit("^\\W*(how|what|why|where|when|who|which|is|are|was|do you|does|did|click|press|scroll|type|kya|kaise|explain|tell me|show me|remind|stop|don't)\\b|^\\W*(क्या|कैसे)|\\b(don't|do not|without) (upload|publish|post|send)", s) else { return false }
        if hit("\\b(upload|publish)\\b.{0,60}\\b(video|reel|short|film|clip|episode|podcast|app|photos?|pictures?|files?|folder|article|blog|post|page|site|slides|presentation)\\b|\\b(video|reel|photos?|files?|वीडियो|विडियो|फ़ाइल|फाइल)\\b.{0,30}(upload|publish|अपलोड|पब्लिश)|\\b(upload|publish|post)\\b.{0,60}\\b(on|to) (youtube|vimeo|instagram|linkedin|tiktok|facebook|the app store|github|drive|dropbox|wordpress|medium)\\b", s) { return true }
        if !hit("\\b(every|each|all (of )?(the|my|this|these)) (text|words?|lines?|windows?|tabs?|paragraphs?)\\b", s), hit("\\b(until|till) (it|that|this|they|everything|all)\\b.{0,40}\\b(done|finished|ready|works?|complete)\\b|\\bone by one\\b|\\b(each|every|all (of )?(the|my|these|those)) \\w+.{0,60}\\b(rename|move|add|fill|put|copy|convert|export|answer|reply|sort|update)\\w*\\b|\\b(rename|move|add|fill|put|copy|convert|export|answer|sort|update)\\b.{0,40}\\b(each|every|all (of )?(the|my|these|those))\\b", s) { return true }
        let verbs = ["open", "go", "find", "search", "download", "upload", "copy", "paste", "attach", "write", "create", "make", "add", "rename", "move", "fill", "select", "choose", "pick", "send", "save", "export", "convert", "edit", "change", "put", "publish", "post", "submit", "book", "compare", "collect"], w = plain(s).split(separator: " ").map(String.init)
        return Set(w.indices.filter { verbs.contains(w[$0]) && ($0 == 0 || !["the", "a", "an", "my", "this", "that", "your", "its"].contains(w[$0 - 1])) }.map { w[$0] }).count >= 3
    }
}

extension Job {
    /// They gave the whole thing away: "take the lead", "finish the whole process", "keep going until it's done".
    static func leads(_ ask: String) -> Bool {
        let s = ask.lowercased().replacingOccurrences(of: "’", with: "'"); func has(_ p: String) -> Bool { s.range(of: p, options: .regularExpression) != nil }
        guard !has("^\\W*(how|what|why|where|when|who|which|is|are|was|did|does|explain|tell me|stop|don't|do not)\\b|\\b(don't|do not|never) (take the lead|take over|keep going|finish)\\b") else { return false }
        return has("\\b(take the lead|take over|take charge|see it through|don't stop (until|till)|keep (going|working|watching|at it)|(do|handle|finish|manage) everything|get (it|this|that|everything) done)\\b|\\b(do|finish|complete|handle|run|manage) (the |this |that |my )?(whole|entire|full|complete|rest of the) \\w+|\\b(until|till) (it|that|this|they|everything|all|the \\w+)\\b.{0,40}\\b(done|finished|ready|works?|complete)\\b|\\b(poora|pura|poori|puri|sab|sara) .{0,24}\\b(karo|kar do|kar dena|khatam|complete)\\b|(पूरा|सब).{0,24}(करो|कर दो|कर देना|खत्म)")
    }
}

/// The answer of another assistant. Nobody has to know which words will be on the screen, or how long it takes: it is there when the chat is no longer busy and has come to rest.
struct Answered: Equatable {
    private(set) var moved: Date, saw = false, changed = false; private var last: String?, patience: Double, still: Double
    /// looked: how often in a row it looked and nothing had happened. Then it takes longer until the next look.
    init(at: Date, looked: Int = 0) { moved = at; let k = pow(2, Double(min(looked, 6))); patience = min(3600, 600 * k); still = min(3600, 60 * k) }
    /// These are names of buttons, so they have to be a whole line. The same words in a sentence say nothing.
    static func busy(_ l: [String]) -> Bool { l.contains { hit("^(stop|interrupt|(stop|cancel) (response|generating|streaming|answering|generation|message|claude|task)( button)?)$", $0) || hit("\\besc to (interrupt|cancel)\\b", $0) } }
    /// It wants a permission. That is no answer, but it goes no further either.
    static func asks(_ l: [String]) -> Bool { l.contains { hit("^(allow once|always allow|allow always|allow for this (chat|session|task)|deny|don.t allow)( button)?$", $0) } }
    private static func hit(_ p: String, _ s: String) -> Bool { s.count < 200 && s.range(of: p, options: [.regularExpression, .caseInsensitive]) != nil }
    /// This step sends something to a chat.
    static func sends(_ step: String, _ label: String) -> Bool {
        let l = label.lowercased().trimmingCharacters(in: .whitespaces); if step == "key" { return ["return", "enter", "cmd+return", "cmd+enter", "command+return", "command+enter"].contains(l.replacingOccurrences(of: " ", with: "")) }
        return step == "click" && hit("^(send|submit)( (message|prompt|reply|now))?( button)?$", l)
    }
    static let then = "read the whole new answer. If it asks something, answer it from the task. If work is left, give the next step and send it. Go on like that until the whole job is done, then call goal with action finished"
    /// lines: what is in the window, the end first. Nil: it couldn't be read now.
    mutating func look(_ lines: [String]?, now: Date) -> Goal.Why? {
        guard let l = lines else { return now.timeIntervalSince(moved) > patience ? .peek : nil }
        let t = String(l.joined(separator: "\n").prefix(4000)).replacingOccurrences(of: #"\b\d+(:\d\d)+\b( ?[ap]m)?|\b(\d+ \w+ ago|just now)\b"#, with: "", options: .regularExpression)
        if let a = last { if a != t { changed = true; moved = now } } else { moved = now }; last = t; let quiet = now.timeIntervalSince(moved)
        if Answered.asks(l) { return quiet >= 6 ? .came : nil }
        if Answered.busy(l) { saw = true; return quiet > patience ? .peek : nil }
        // With a Stop button it is clear when it is over. Without one, a pause has to be long enough to be no pause for thought.
        if saw || changed { return quiet >= (saw ? 6 : 40) ? .came : nil }; return quiet > still ? .peek : nil
    }
}

/// Watches a window while something takes its time: an upload, a build, an answer.
struct Stay: Equatable {
    let words: [String], gone: Bool, chat: Bool, begun: Date; private(set) var moved: Date, there = 0; private var raw = "", last = "", first: Set<String>?, patience: Double
    init(_ w: String, gone: Bool, at: Date, looked: Int = 0, chat: Bool = false) { self.chat = chat; words = Stay.parts(w); self.gone = gone; begun = at; moved = at; patience = min(3600, 600 * pow(2, Double(looked))) }
    /// "Upload complete | Checks complete": any of them will do, as nobody knows the exact words before.
    static func parts(_ w: String) -> [String] { w.lowercased().split(separator: "|").map { $0.trimmingCharacters(in: .whitespaces) }.filter { $0.count > 1 }.prefix(4).map { $0 } }
    private static let bad = try! NSRegularExpression(pattern: "(upload|download|export|build|processing|connection|payment|saving|request) (has )?(failed|stopped|was interrupted|error)|\\b(something went wrong|couldn.?t (upload|save|connect|finish|be uploaded)|network error|no internet|try again|session (has )?expired|(you.?ve been |you are )?signed out|sign in to continue|verify (it.?s you|your identity)|not enough (space|storage)|limit reached|processing abandoned)\\b")
    /// text: everything in the window. Nil: another tab is in front or it didn't answer, so nothing can be said.
    /// came: it is there. hitch: something went wrong. peek: nothing has moved for long, so it is worth a look.
    /// whole: it could be read to its end. Only then something can be missing in it.
    mutating func look(_ text: String?, whole: Bool = true, now: Date) -> Goal.Why? {
        guard let t = text?.lowercased() else { there = 0; return now.timeIntervalSince(moved) > patience ? .peek : nil }
        let there_ = words.contains(where: t.contains); if there_ != gone, there_ || whole { there += 1; if there >= (gone ? 2 : 1) { return .came } } else { there = 0 }
        guard t != raw else { return now.timeIntervalSince(moved) > patience ? .peek : nil }; raw = t          // most of the time nothing is new
        let x = t as NSString, bad = chat ? [] : Set(Stay.bad.matches(in: t, range: NSRange(location: 0, length: x.length)).map { x.substring(with: $0.range) }); if first == nil { first = bad } else if !bad.subtracting(first!).isEmpty { return .hitch }
        let calm = t.replacingOccurrences(of: #"\b\d+(:\d\d)+\b( ?[ap]m)?|\b(\d+ \w+ ago|just now)\b"#, with: "", options: .regularExpression); if calm != last { last = calm; moved = now }; return now.timeIntervalSince(moved) > patience ? .peek : nil
    }
    /// The time is up, but it still moves, as with a big file on a slow line. Then it gets the same time once more.
    func moving(_ now: Date, _ until: Date) -> Bool { now.timeIntervalSince(moved) < 120 && now < until.addingTimeInterval(until.timeIntervalSince(begun)) }
    /// The time is up. While something still moves, it wasn't a way that failed, only worth a look.
    func ends(_ now: Date) -> Goal.Why { now.timeIntervalSince(moved) < 120 ? .peek : .late }
}

/// Why Claude couldn't answer. Nothing of this is a way that failed, so it waits and doesn't use up a try. A sign-out isn't in here: that needs you.
enum Halt: Equatable {
    case net, busy, limit(Date?)
    static func of(_ said: String, up: Bool, now: Date) -> Halt? {
        func hit(_ p: String) -> Bool { (said as NSString).range(of: p, options: [.regularExpression, .caseInsensitive]).location != NSNotFound }
        if !up || hit("^no internet") { return .net }; if hit("/login|invalid api key|not logged in|expired|credit balance") { return nil }
        if hit("hit your .{0,24}limit|limit reached|out of (extra usage|usage credits)|rate.?limit") { return .limit(reset(said, now)) }
        return hit("isn.?t answering|overloaded|\\b(429|500|502|503|504|529)\\b|timed? ?out|connection (error|reset|refused)|econn|fetch failed|temporarily") ? .busy : nil
    }
    /// "…limit reached|1766700000" or "resets 3pm". Nil when it doesn't say, or says it with a date.
    static func reset(_ s: String, _ now: Date, _ cal: Calendar = .current) -> Date? {
        if let r = s.range(of: #"\|\d{10}"#, options: .regularExpression), let t = Double(s[r].dropFirst()) { let d = Date(timeIntervalSince1970: t); return d > now && d < now.addingTimeInterval(8 * 86400) ? d : nil }
        guard let r = s.range(of: #"resets? (at )?\d{1,2}(:\d\d)? ?(am|pm)"#, options: [.regularExpression, .caseInsensitive]) else { return nil }; let t = s[r].lowercased(), n = t.components(separatedBy: CharacterSet.decimalDigits.inverted).compactMap(Int.init); guard let h = n.first, (1...12).contains(h) else { return nil }
        return cal.nextDate(after: now, matching: DateComponents(hour: h % 12 + (t.hasSuffix("pm") ? 12 : 0), minute: n.count > 1 ? n[1] : 0), matchingPolicy: .nextTime)
    }
}

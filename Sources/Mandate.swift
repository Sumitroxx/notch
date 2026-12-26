// Mandate: what your own words already allow, so "publish this video on YouTube" isn't asked about again at the last button.
// It reads only what you said, once. A page, a chat, a file or the model can't add to it, and whatever isn't clear is asked as before.
// Only calculations, no screen: the self test checks all of it.
import Foundation

struct Mandate: Equatable {
    /// publish: put it where others see it. send: to one person. upload: only hand the file over, such as to Drive.
    enum Does: Equatable { case publish, send, upload }
    /// Who may see it, from narrow to wide.
    enum Audience: Int { case me, link, all }
    enum Kind: Equatable { case send, trust }
    struct Place: Equatable {
        let name: String, said: String, hosts: [String], apps: [String], does: Does, go: [String]
        var picks = false                                 // it asks who may see it every time, so an answer is part of the job
        static func == (a: Place, b: Place) -> Bool { a.name == b.name }
        /// The address decides. A name in a title or another part of the address doesn't. Without an address only the app itself counts.
        func at(_ app: String, _ url: String) -> Bool {
            guard !url.isEmpty else { return apps.contains(Mandate.flat(app)) }; guard let u = URL(string: url), u.scheme?.lowercased() == "https", u.user == nil, let h = u.host?.lowercased() else { return false }; return hosts.contains(h)
        }
    }
    static let places = [
        Place(name: "YouTube", said: "you ?tube|u ?tube|youtub|यू ?ट्यूब|यूटयूब|यूट्यूब", hosts: ["studio.youtube.com", "www.youtube.com", "youtube.com"], apps: [], does: .publish, go: ["publish"], picks: true),
        Place(name: "Instagram", said: "instagram|insta|इंस्टाग्राम|इंस्टा", hosts: ["www.instagram.com", "instagram.com"], apps: [], does: .publish, go: ["share", "post"]),
        Place(name: "X", said: "twitter|x|ट्विटर", hosts: ["x.com", "twitter.com"], apps: [], does: .publish, go: ["post", "tweet"]),
        Place(name: "LinkedIn", said: "linked ?in|लिंक्डइन|लिंकडइन", hosts: ["www.linkedin.com", "linkedin.com"], apps: [], does: .publish, go: ["post"]),
        Place(name: "Facebook", said: "facebook|face book|fb|फेसबुक", hosts: ["www.facebook.com", "facebook.com"], apps: [], does: .publish, go: ["post", "publish", "share now"]),
        Place(name: "TikTok", said: "tik ?tok", hosts: ["www.tiktok.com"], apps: [], does: .publish, go: ["post", "publish"]),
        Place(name: "WhatsApp", said: "whats ?app|what'?s ?app|what'?s up|व्हाट्सएप|व्हाट्सऐप|वॉट्सऐप|वॉट्सएप", hosts: ["web.whatsapp.com"], apps: ["whatsapp"], does: .send, go: ["send"]),
        Place(name: "Messages", said: "i ?messages?|messages", hosts: [], apps: ["messages"], does: .send, go: ["send"]),
        Place(name: "Telegram", said: "telegram|टेलीग्राम", hosts: ["web.telegram.org"], apps: ["telegram"], does: .send, go: ["send"]),
        Place(name: "Mail", said: "g ?mail|e ?mail|mail|ईमेल|मेल", hosts: ["mail.google.com"], apps: ["mail"], does: .send, go: ["send"]),
        Place(name: "Drive", said: "(?:google )?drive|गूगल ड्राइव", hosts: ["drive.google.com"], apps: [], does: .upload, go: []),
        Place(name: "Claude", said: "claude|clot|cloud", hosts: ["claude.ai"], apps: ["claude"], does: .upload, go: [])]
    static let kinds: [(said: String, ends: Set<String>)] = [
        ("video|reel|short|clip|film|movie|vlog|recording|वीडियो|विडियो|रील", ["mp4", "mov", "m4v", "avi", "mkv", "webm"]), ("photo|picture|image|pic|screenshot|poster|logo|foto|फोटो|तस्वीर", ["png", "jpg", "jpeg", "heic", "gif", "webp"]),
        ("audio|song|podcast|गाना", ["mp3", "wav", "m4a", "aac"]), ("pdf", ["pdf"]), ("presentation|slides|deck|ppt", ["ppt", "pptx", "key", "pdf"]), ("sheet|spreadsheet|excel", ["xlsx", "xls", "csv", "numbers"]), ("file|document|doc|report|फाइल", [])]

    /// What is about to happen. files: all that went to this place in this task or lies in the message. gift: the file a chooser is about to hand over. shown: who may see it, if the page says so.
    struct Act {
        var kind = Kind.send, label = "", role = "button", app = "", url = "", title = "", to = "", draft = "", files: [String] = [], gift: String?, shown: Audience?
    }

    private(set) var does: Does, places: [Place], audience: Audience?, text: String?, person = "", ask: String
    let begun: Date
    private(set) var ends = Set<String>(), filed = false, off = false, named = true          // filed: it is about a file. off: you took it back. named: the words of the request still tell which file
    private(set) var extra = Set<String>(), heard: [String] = []                                                   // a thumbnail and the like: allowed there, but not the thing itself
    private(set) var files = Set<String>(), used = Set<String>()                             // files: known to be the one you meant. used: places where it is done

    // MARK: words

    private static func hit(_ p: String, _ s: String) -> Bool { (s as NSString).range(of: p, options: [.regularExpression, .caseInsensitive]).location != NSNotFound }
    private static func all(_ p: String, _ s: String) -> [NSTextCheckingResult] { ((try? NSRegularExpression(pattern: p, options: .caseInsensitive))?.matches(in: s, range: NSRange(location: 0, length: (s as NSString).length))) ?? [] }
    private static func part(_ p: String, _ s: String) -> [String]? { all(p, s).first.map { m in (0..<m.numberOfRanges).map { m.range(at: $0).location == NSNotFound ? "" : (s as NSString).substring(with: m.range(at: $0)) } } }
    private static func cut(_ p: String, _ s: String, _ w: String = " ") -> String { s.replacingOccurrences(of: p, with: w, options: [.regularExpression, .caseInsensitive]) }
    static func flat(_ s: String) -> String { String(String.UnicodeScalarView(s.unicodeScalars.filter { $0.properties.generalCategory != .format })).lowercased().replacingOccurrences(of: "’", with: "'").replacingOccurrences(of: "[“”„«»]", with: "\"", options: .regularExpression).split(whereSeparator: \.isWhitespace).joined(separator: " ") }
    private static let end = "(?=$|[ ,.;:!?।\"])", start = "(?:^|(?<=[ ,.;:!?।\"]))"            // \b isn't sure in Hindi
    private static let fill = "(?:hey|hi|ok|okay|so|now|just|please|plz|kindly|also|then|and|blinky|quickly|directly|go ahead and|i want you to|i need you to|i'd like you to|help me(?: to)?|(?:can|could|would|will) you|ab|aur|phir|bhai|yaar)"
    private static let verb = "(?:upload|up load|uplode|publish|post|put|share|tweet)"
    /// An order, not a story: at the start of a clause in English, with karo or kar do in Hindi.
    private static let order = "(?:^|[,.;!] ?|\(start)(?:and|then|also|aur|phir) )(?:\(fill)[ ,]+)*(\(verb)|(?:click|press|hit|tap)(?: on)?(?: the)? (?:post|publish|share))(?! (?:karna|karne|karun|karoon|karu|kiya|ho|hua|kar (?:doon|dun|raha|rahi|liya|diya|chuka)))\(end)"
    private static let hindi = "\(start)(?:(?:upload|up load|publish|post|share|tweet|अपलोड|पब्लिश|पोस्ट|शेयर)(?: bhi)? (?:karo|kar ?do|kar ?de|kar ?dena|kar dijiye|kijiye|karna(?! hai| tha| chah)|kr do|करो|कर दो|कर दे|कर देना|कर दीजिए|कीजिए|करना(?! है| था| चाह))|(?:daal|dal|chadha) (?:do|de|dena|dijiye)|(?:डाल|चढ़ा) (?:दो|दे|देना|दीजिए))\(end)"
    private static let neg = "don'?t|do not|dont|never|not|no|without|won'?t|shouldn'?t|can'?t|cannot|nahi|nahin|nai|mat|naa|na|नहीं|मत|ना|न"
    /// You take it back, want to see it first, want it later, or only under a condition.
    private static let hold = "\(start)(?:\(neg)|draft|drafts|prepare|preview|only (?:upload|write|make|fill|prepare)|sirf (?:upload|likh|bana)|unless|until|till|if|agar|when|whenever|once|jab|before|pehle|पहले|अगर|जब|later|baad|बाद|tomorrow|tonight|kal|कल|or|ya|या|schedule[d]?|monday|tuesday|wednesday|thursday|friday|saturday|sunday|next week|(?:at|by) \\d.*|in \\d+ (?:min|hour|day).*|after (?:i|my|he|she|they|we|you)|wait|hold|stop|cancel|ruko|ruk|रुको|रुक|check with|ask me|ask .{1,20} first|show me|let me|dikha\\w*|दिखा\\S*|i'?ll|i will|i'm going to|main khud|myself|maybe|perhaps|shayad|शायद|pretend|example|remember|always|every|everyday|har|learn|paid|ads?|boost|promote\\w*|campaign|sponsor\\w*|yet|abhi mat|leave|just save|save it|get ready|(?:write|make|create|compose) (?:a |an |the |one |me )*(?:post|tweet|message|reel|story))\(end)"
    private static let tale = "\(start)(?:said|says|saying|told|asked|asks|wrote|writes|bola|bole|boli|kaha|kehta|kehti|likha|कहा|बोला|लिखा)\(end)"
    private static let wonder = "\\?|^(?:how|why|what|which|where|when|who|is(?! \\S+ ko )|are|did|do|does|has|have|should|shall|may|can i|could i|kya|kaise|क्या|कैसे)\(end)|\(start)(?:kaise|kahan|kyun|kaun\\w*|kitn\\w*|कैसे|कहाँ|कहां|क्यों|कौन\\S*)\(end)"
    /// A yes that isn't yours alone, or an account the words don't settle.
    private static let whom = "\(start)(?:group|page|community|close friends|(?:for|with|to|only) (?:my |the |our )?(?:close )?(?:friends|family|team|followers|subscribers|members|client|clients|kids|children|class|school)|(?:other|second|old|new|work|office|business|company|client'?s?|brand|his|her|their|doosr\\w+|dusr\\w+) (?:account|channel|profile|page|id)|(?:these|those|both|all|all of|every|ye sab|saari|sabhi) (?:the |my |of )?(?:\\w+ )?(?:videos|photos|pictures|clips|files|reels|images|them|places)|share (?:\\S+ ){1,7}with (?!(?:the |a |an |this |my )*(?:\\w+ )?(?:title|caption|thumbnail|text|description|words|hashtags?)))\(end)"
    /// Words that sound like no but say yes, or that wait for something that belongs to the job itself.
    private static func ease(_ s: String) -> String {
        var t = cut("\(start)(?:(?:please )?(?:don'?t|do not|no need to|without|stop) (?:ask|asking|wait for|waiting for|bother|bothering|check with|checking with)(?: me| my (?:yes|permission|ok))?(?: again| anything| every time| for (?:permission|a yes))*|mujh ?se mat (?:pucho|puchna|poocho|poochna)|(?:bina|without) (?:puche|pooche|permission))\(end)", s)
        t = cut("\(start)(?:and )?(?:when|once|after|jab) (?:it|that|this|the upload|the video)(?:'s| is| has)?(?: been)? (?:done|finished|uploaded|processed|over|complete|completed)\(end)", t); t = cut("\(start)(?:it'?s |it is |this is |they'?re )?(?:not|nahi) (?:made )?for (?:kids|children)\(end)|\(start)(?:bachon ke liye nahi)(?: hai)?\(end)", t)
        return t.split(whereSeparator: \.isWhitespace).joined(separator: " ").trimmingCharacters(in: CharacterSet(charactersIn: " ,.;"))
    }
    /// Nil: nothing was said. Two at once: unclear, so the narrow one. The second value says that they didn't agree.
    private static func seen(_ s: String) -> (who: Audience?, both: Bool) {
        var l: [Audience] = []; if hit("\(start)(?:private|privately|only me|just me|only i|sirf (?:main|mere liye|mujhe)|प्राइवेट)\(end)", s) { l.append(.me) }; if hit("\(start)(?:un ?listed|on listed|link only|(?:only )?(?:people |anyone )?with the link|अनलिस्टेड)\(end)", s) { l.append(.link) }
        if hit("\(start)(?:public|publicly|everyone|everybody|the world|sab ?ko|sabke liye|पब्लिक|सबके लिए|सबको)\(end)", s) { l.append(.all) }; return (l.first, l.count > 1)
    }
    /// The places that belong to the order: named in its own clause. Otherwise the only one that was named at all.
    private static func find(_ s: String) -> [Place]? {
        func on(_ x: String, loose: Bool) -> [Place] { places.filter { p in hit("\(start)(?:on|onto|to|in|into|at|via|over|open|and)(?: to)?(?: my| our| the)?(?: own)? (?:\(p.said))\(end)|\(start)(?:\(p.said)) (?:par|pe|pr|per|mein|me|ko|पर|पे|में|को)\(end)", x) || loose && hit("\(start)(?:\(p.said)) (?:videos?|shorts?|reels?|post|story|tweet|channel|वीडियो)\(end)", x) } }
        let n = s as NSString, cuts = all("[,;!।] ?|\\.(?= |$) ?|\(start)(?:and|then|aur|phir|और|फिर) ", s).filter { c in let r = n.substring(from: c.range.location + c.range.length); return !hit("^(?:(?:on|to|also|bhi) )*(?:\(places.map(\.said).joined(separator: "|")))\(end)", r) }.map(\.range)
        var mine: [Place] = []; for m in all(order, s).map({ $0.range(at: 1) }) + all(hindi, s).map(\.range) {
            let a = cuts.last { $0.location + $0.length <= m.location }.map { $0.location + $0.length } ?? 0, b = cuts.first { $0.location >= m.location + m.length }?.location ?? n.length, x = n.substring(with: NSRange(location: a, length: b - a))
            let l = on(x, loose: false); for p in l.isEmpty && hit("\(start)(?:upload|up load|uplode|publish|अपलोड|पब्लिश|daal|dal|डाल)\(end)", x) ? on(x, loose: true) : l where !mine.contains(p) { mine.append(p) }
        }
        if mine.isEmpty { mine = on(s, loose: false); if mine.count != 1 { return nil } }
        return mine.isEmpty ? nil : mine
    }
    /// Every part of the sentence has to be one it knows. A word it can't place may be the one that says later, not all of it, or not you: then it is asked.
    private static func clear(_ h: String) -> Bool {
        let at = places.map(\.said).joined(separator: "|"), what = kinds.map(\.said).joined(separator: "|"), on = "(?:on|onto|to|in|into|at|via|over)(?: to)?(?: my| our| the)?(?: own)? (?:\(at))|(?:\(at)) (?:par|pe|pr|per|mein|me|ko|पर|पे|में|को)", about = "(?:titles?|captions?|thumbnails?|covers?|descriptions?|tags?|hashtags?)"
        if hit("\(start)(?:this evening|evening|night(?=$|[,.]| ko)|at (?:night|noon|midnight|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)|morning|afternoon|raat|shaam|sham|subah|dopahar|baje|शाम|रात|सुबह|बजे|next (?:month|year)|except|skip|avoid|pause|unpublished|forget|scratch|sorry|i mean|parso\\w*|परसों|afterwards|sends|gives|brings|review|approv\\w*|decide\\w*|sees?|check\\w*|look|dekh\\w*|देख\\S*|chhod\\w*|chod\\w*|test)\(end)", cut("\(start)(?:when|once) i(?:'m| am) done\(end)", h)) { return false }
        let free = "\(start)(?:\(fill)|\(verb)|अपलोड|पब्लिश|पोस्ट|शेयर|jao|jaao|jaake|jaakar|जाओ|जाकर|karo|kar|do|de|dena|kr|kijiye|dijiye|daal|dal|chadha|करो|कर|दो|दे|देना|दीजिए|कीजिए|डाल|चढ़ा|भी|bhi|to|on|and|as|a|an|the|my|our|it|its|this|that|is|ye|yeh|yah|isko|ise|इसे|इस|यह|ये|को|ko|me|for|go|first|open|click|press|hit|tap|button|pick|choose|select|file|chooser|manager|finder|from|in|desktop|downloads|movies|documents|pictures|folder|mera|meri|मेरा|मेरी|public|publicly|private|privately|unlisted|everyone|everybody|sab|sabko|sabke|liye|keep|make|set|visibility|only|link|with|today|right|away|too|well|once|by|yourself|there|site|website|app|channel|page|studio|all|way|steps?|done|finish|whole|thing|new|again|और|फिर|अब|पब्लिक|सबके|लिए|\(what)|\(at))\(end)"
        return cut("[,;:!।] ?|\\. |\(start)(?:and|then|aur|phir|और|फिर) ", h, "\n").split(separator: "\n").allSatisfy { c in
            var x = c.trimmingCharacters(in: CharacterSet(charactersIn: " .\"")); if x.isEmpty { return true }
            if hit("\(start)\(about)\(end)", x), hit("^(?:\(fill) )*(?:choose|pick|select|add|write|use|set|give|make|put|find|create|with|title|caption|description|thumbnail)\(end)|^(?:a |an |the |my )?(?:good |nice )?\(about)$|(?:likh\\w*|chun\\w*|laga\\w*|bana\\w*|daal|dal)(?: (?:do|de|dena|lena|lo))?$|(?:लिख|चुन|लगा|बना|डाल)\\S*(?: (?:दो|दे|देना|लो))?$", x) { return true }          // how to dress it is Blinky's to decide
            x = cut("^(?:(?:\(fill)) )*(?:\(verb))(?: up)? .{1,90}? (?=\(on)\(end))", x, ""); x = cut("^.{1,90}? (?=(?:\(at)) (?:par|pe|pr|per|mein|me|ko|पर|पे|में|को)\(end))", x, ""); x = cut("\(start)(?:\(on))\(end)", x)
            x = cut("\(start)with (?:a |an |the |my )*(?:\\w+ )?(?:\(about))(?: and (?:a |an |the )*(?:\\w+ )?(?:\(about)))*(?: \\S+\\.\\w+)?\(end)", x); return cut(free, x, "").trimmingCharacters(in: CharacterSet(charactersIn: " ,.'\"")).isEmpty
        }
    }
    private static func orders(_ s: String) -> Bool { hit(order, s) || hit(hindi, s) }

    // MARK: reading the request

    /// Nil: it allows nothing by itself, and everything is asked as before.
    /// others: what else you may have said, from the second recognizer. If one of them says no, or another place or person, that counts. phone: the words came through a model. sure: nobody else can have said it.
    init?(_ said: String, others: [String] = [], phone: Bool = false, sure: Bool = true, at: Date = Date()) {
        guard !phone, sure, let m = Mandate(one: said, at) else { return nil }
        for o in others {
            let x = Mandate.ease(Mandate.head(Mandate.flat(o)).0); if Mandate.hit(Mandate.hold, x) || Mandate.hit(Mandate.whom, x) || Mandate.hit(Mandate.tale, x) || Mandate.hit("^(?:did|do i|should|shall|how|has|have|is it)\(Mandate.end)", x) { return nil }
            if let v = Mandate(one: o, at) { guard v.does == m.does, v.places == m.places, v.audience == m.audience, v.person == m.person, v.text.map(Mandate.words) == m.text.map(Mandate.words), v.ends == m.ends else { return nil } }
        }
        self = m; heard = others.map(Mandate.flat).filter { Mandate(one: $0, at) != nil }          // a file is known by its name only if every version has that name
    }
    /// What is to be written is taken out first, so a "not" in a message isn't a no to sending it.
    private static func head(_ s: String) -> (String, String?, Bool) {          // the order, the words in it, and whether they are only a title
        if let m = part("^(.*?)(\\b(?:title|name|called|titled|naam)\\b(?: is| as)? ?)?\"([^\"]+)\"(.*)$", s) { return m[4].contains("\"") ? (s, nil, false) : ((m[1] + m[2] + m[4]).split(separator: " ").joined(separator: " "), m[3], !m[2].isEmpty) }
        if let m = part("^(.*?)\(start)(?:with (?:the )?title|titled|title is|called)\(end) ?(.+?)((?:,| and| then) (?:then |and )?(?:\(verb))\\b.*| (?:on|to) (?:my )?(?:\(places.map(\.said).joined(separator: "|"))).*)?$", s) { return (m[1] + m[3], m[2], true) }
        if let m = part("^(.*?)(?: (?:that|saying|which says|ki|कि)|:) (.+)$", s), hit("\\b(?:send|tell|message|text|whatsapp|e?mail|post|tweet|write|bol|bolo|bata|batao|bhej\\w*|likho)\\b|भेज|बोल|बता|लिख|पोस्ट", m[1]) { return (m[1], m[2], false) }; return (s, nil, false)
    }
    private init?(one said: String, _ at: Date) {
        let s = Mandate.flat(said); guard s.count > 5, s.count < 900 else { return nil }; var (h, words, title) = Mandate.head(s)
        h = Mandate.cut("[.!]+$", Mandate.ease(Mandate.cut("^(?:(?:hey|hi|ok|okay|please|so|blinky)[ ,]+)*(?:can|could|would|will) you (.*?)\\??$", h, "$1")), "")
        guard !Mandate.hit(Mandate.hold, h), !Mandate.hit(Mandate.tale, h), !Mandate.hit(Mandate.wonder, h), !Mandate.hit(Mandate.whom, h) else { return nil }
        // "…that I'm late, but don't send it yet": the no is behind the message.
        if let w = words, !title, Mandate.hit("\(Mandate.start)(?:\(Mandate.neg)|before|first|draft|later|until|wait|pehle|baad)\(Mandate.end).{0,30}(?:send|post|publish|upload|bhej|भेज|see|check|dikha|draft)|(?:send|post|publish|bhej\\w*|भेज\\S*) .{0,12}(?:later|mat|nahi|मत|नहीं|draft|tomorrow|kal)|\(Mandate.start)(?:show me|let me (?:see|check|read)|as a draft|mujhe dikha\\w*)", w) { return nil }
        let who = Mandate.seen(h); guard !who.both else { return nil }
        begun = at; ask = s; audience = who.who
        for k in Mandate.kinds where Mandate.hit("\(Mandate.start)(?:\(k.said))\(Mandate.end)", Mandate.cut("\(Mandate.start)(?:youtube )?(?:thumbnail|cover)(?: \(Mandate.start)(?:image|picture|photo))?", h)) { ends.formUnion(k.ends); filed = true }
        if let e = Mandate.part("\\S\\.([a-z0-9]{2,5})\(Mandate.end)", Mandate.cut("\(Mandate.start)(?:thumbnail|cover) \\S+", h))?[1], Mandate.kinds.contains(where: { $0.ends.contains(e) }) { ends = [e]; filed = true }
        if Mandate.orders(h), let l = Mandate.find(h) {
            guard Mandate.clear(h) else { return nil }
            let p = l.filter { $0.does == .publish }, u = l.filter { $0.does == .upload }
            if !p.isEmpty {
                does = .publish; places = p; text = title ? nil : words.map { $0.trimmingCharacters(in: .whitespaces) }
                if text == nil, !filed { guard Mandate.hit("\(Mandate.start)(?:this|it|ye|yeh|is(?= \\S+ ko)|isko|ise|yah|इसे|यह|इस)\(Mandate.end)", h) || title else { return nil }; filed = true }          // "upload speed on YouTube" is no order
                return
            }
            guard !u.isEmpty, u.count == l.count, words == nil, filed else { return nil }; does = .upload; places = u; return
        }
        h = Mandate.cut(" (?:a|the|one|ek) (?:quick |short )?(?:message|msg|text|mail|email)\(Mandate.end)", h, "")
        // To one person, by name, in a place that was named, with the words or the file.
        does = .send; places = []; let chat = Mandate.places.filter { $0.does == .send }, any = chat.map(\.said).joined(separator: "|"), name = "([\\p{L}\\p{M}]+(?: [\\p{L}\\p{M}]+){0,2}?)", off = "\(Mandate.end)"
        let forms = ["^(?:\(Mandate.fill)[ ,]+)*(?:send|message|text|tell|write|dm|ping)(?: a| an)?(?: message| mail| email| text)?(?: to)? \(name) (?:on|via|over|in|by) (?:my )?(\(any))\(off)(.*)$", "^(?:\(Mandate.fill)[ ,]+)*(whatsapp|e?mail) \(name)$", "^(?:\(Mandate.fill)[ ,]+)*send(?: this| the)?(?: message| mail| text| words)? to \(name) (?:on|via|over|in) (?:my )?(\(any))$",
                     "^(?:\(Mandate.fill)[ ,]+)*\(name) ko (\(any)) (?:par|pe|per) (?:message |msg )?(?:bolo|bol do|bata do|batao|bhejo|bhej do|likho|kar do|karo)$", "^\(name) को (\(any)) (?:पर|पे) (?:मैसेज )?(?:बोलो|बोल दो|बता दो|बताओ|भेजो|भेज दो|लिखो)$"]
        for (i, f) in forms.enumerated() {
            guard let m = Mandate.part(f, h) else { continue }; let (n, w) = i == 1 ? (m[2], m[1]) : (m[1], m[2]), rest = i == 0 ? m[3].trimmingCharacters(in: CharacterSet(charactersIn: " ,:")) : ""
            guard let p = chat.first(where: { Mandate.hit("^(?:\($0.said))$", w) }), !Mandate.hit("\(Mandate.start)(?:everyone|everybody|all|them|him|her|it|this|that|me|us|the|a|my|our|and|or|team|family|friends|sab|sabko|usko|unko|message|file|video|photo|picture)\(Mandate.end)", n) else { return nil }
            guard let t = words ?? (rest.isEmpty ? nil : rest), words == nil || rest.isEmpty, !filed, !title else { return nil }
            if words == nil, Mandate.hit(Mandate.hold.replacingOccurrences(of: "\(Mandate.neg)|", with: ""), t) { return nil }; if words == nil, Mandate.hit("\(Mandate.start)(?:\(Mandate.neg)) (?:send|post|bhej)", t) { return nil }
            places = [p]; person = n; text = t; return
        }
        return nil
    }

    // MARK: what you say later

    /// Halfway through. Fewer rights always, more only in your own clear words. aside: said while the task rests, so it may be about something else and can only take away. true: something changed.
    @discardableResult mutating func correct(_ said: String, others: [String] = [], phone: Bool = false, sure: Bool = true, aside: Bool = false) -> Bool {
        let was = self, mine = !phone && sure && !aside
        if aside, Mandate(said) != nil || !Mandate.hit("\(Mandate.start)(?:\(Mandate.verb)|publish\\w*|post\\w*|send|bhej\\w*|public|private|unlisted|draft|video|photo|reel|file|it|that|this|ise|isko|go live|wait|hold|stop|pause|cancel|ruko?|\(places.map(\.said).joined(separator: "|")))\(Mandate.end)|भेज|पब्लिश|पोस्ट|अपलोड|रुक", Mandate.flat(said)), said.split(separator: " ").count > 3 { return false }
        if mine, let m = Mandate(said, others: others) { let old = self; self = m; used = Set(old.used.filter { n in m.does == old.does && m.places.contains { $0.name == n } }); if files.isEmpty, m.does == old.does, old.ends.isSuperset(of: m.ends) || m.ends.isEmpty { files = Mandate.points(m.ask) ? old.files : []; if ends.isEmpty { ends = old.ends } }
            if m.does == old.does, m.does == .publish, !old.off, Mandate.points(m.ask), Mandate.hit("\(Mandate.start)(?:also|too|as well|bhi|भी)\(Mandate.end)", ask) { places = old.places + m.places.filter { !old.places.contains($0) }; used = old.used }; return true }
        for (i, o) in ([said] + others).enumerated() {
            let raw = Mandate.flat(o); var s = Mandate.ease(raw); guard !s.isEmpty else { continue }
            // About the title or the thumbnail, not about whether.
            if Mandate.hit("\(Mandate.start)(?:thumbnail|title|caption|description|tags?|playlist)\(Mandate.end)", s), !Mandate.hit("\(Mandate.start)(?:\(Mandate.verb)|publish\\w*|post\\w*|send|bhej\\w*|wait|hold|pause|stop|cancel|ruko?|go(?:es)? live|show me|let me|ask me|i want to|before|first|pehle|dikha\\w*|public|private|unlisted|draft)\(Mandate.end)|भेज|रुक|पहले|दिखा", s) { continue }
            let shy = "\(Mandate.start)(?:(?:\(Mandate.neg)) (?:make |keep |set )?(?:it |this |that )?(?:to )?(?:public|publicly)|(?:public|पब्लिक) (?:mat|nahi|मत|नहीं)(?: karo| karna| करो)?)\(Mandate.end)", less = Mandate.hit(shy, s); if less { s = Mandate.cut(shy, s) }
            let who = Mandate.seen(s); if less { audience = [who.who, audience, .me].compactMap { $0 }.filter { $0 != .all }.min { $0.rawValue < $1.rawValue } }
            else if let w = who.who { if who.both || w.rawValue < (audience ?? .all).rawValue { audience = w } else if mine, i == 0, !Mandate.hit(Mandate.hold, s) { audience = w } }
            s = Mandate.cut("^(?:no|nahi|nahin|नहीं)[ ,]+(?=\(who.who != nil ? "" : "(?:on|to) |.*instead"))", s, "")
            if Mandate.hit("\(Mandate.start)(?:wrong|another|different|other|not (?:this|that)|doosr\\w+|dusr\\w+|galat|गलत|दूसर\\S+) ?(?:one|file|video|photo|picture|clip|wal\\w+)?\(Mandate.end)", s), !Mandate.hit("\(Mandate.start)(?:stop|wait|ruko)\(Mandate.end)", s) { files = []; named = mine && i == 0; ask = raw; continue }
            if Mandate.hit("\(Mandate.start)(?:instead|rather|ke bajaye|ki jagah|की जगह)\(Mandate.end)", s) {
                let l = Mandate.places.filter { p in Mandate.hit("\(Mandate.start)(?:on|to) (?:\(p.said))\(Mandate.end)|\(Mandate.start)(?:\(p.said)) (?:par|pe|पर|instead)\(Mandate.end)", s) }; if mine, i == 0, others.isEmpty || others.allSatisfy({ !Mandate.hit(Mandate.hold, Mandate.ease(Mandate.flat($0))) }), l.count == 1, l[0].does == does, does != .send, !Mandate.hit(Mandate.whom, s) { places = l } else { off = true }; continue
            }
            if Mandate.hit(Mandate.hold, s) || Mandate.hit(Mandate.whom, s) || Mandate.hit("\(Mandate.start)(?:pause|skip|avoid|forget|scratch|evening|tonight|raat|shaam|subah|baje|शाम|रात|go live|(?:want|like|has|have|needs?|should|must) (?:to )?(?:see|check|read|look|approve)|(?:see|check|read|look at) .{0,20}first)\(Mandate.end)", s) { off = true; continue }
            if off, was.off, mine, i == 0, others.isEmpty, !Mandate.hit(Mandate.wonder, s), Mandate.hit("^(?:\(Mandate.fill)[ ,]+|yes[ ,]+|haan[ ,]+)*(?:\(Mandate.verb)|send)(?: it| this| that| now| ab| please)*$|^(?:ab |abhi |haan |ise |isko )*(?:publish|post|upload) (?:karo|kar do|kar de)$|^(?:अब |हाँ |इसे )*(?:पब्लिश|पोस्ट|अपलोड) (?:करो|कर दो)$", s) { off = false }          // you said it after all
        }
        return self != was
    }

    // MARK: which file

    private static func last(_ f: String) -> String { (f as NSString).lastPathComponent.lowercased() }
    /// The one you meant, as far as the Mac itself can tell when you say it. chosen: selected in Finder. front: open in front. newest: the newest of its kind, newest first. Never what the model looked for.
    mutating func look(chosen: [String], front: String? = nil, newest: [String] = []) {
        guard filed, files.isEmpty, named else { return }; func fits(_ f: String) -> Bool { let e = (f as NSString).pathExtension.lowercased(); return !e.isEmpty && (ends.isEmpty || ends.contains(e)) }
        if Mandate.hit("\(Mandate.start)(?:latest|newest|most recent|last|sabse nay[aie]|सबसे (?:नया|नई|नयी)) (?:\(Mandate.thing))\(Mandate.end)", ask) { if let f = newest.first, fits(f) { files = [f] }; return }
        if Mandate.points(ask) { if chosen.count == 1, fits(chosen[0]) { files = [chosen[0]] } else if chosen.isEmpty, let f = front, fits(f) { files = [f] } }
    }
    private static let thing = "(?:new |youtube |instagram |short |selected )*(?:\(kinds.map(\.said).joined(separator: "|")))"
    /// "This video", "upload it": the one in front of you. "This evening" and "make it public" point at no file.
    private static func points(_ s: String) -> Bool { hit("\(start)(?:this|the selected|ye|yeh|is|yah|यह|ये|इस) (?:\(thing))\(end)|\(start)(?:\(verb)) (?:this|it)\(end)|\(start)(?:ise|isko|इसे|इसको)\(end)", s) }
    mutating func halt() { off = true }
    /// You said yes to giving exactly this file.
    mutating func pin(_ f: String) { if cover(f) || !ends.isEmpty && !ends.contains((f as NSString).pathExtension.lowercased()) { extra.insert(f) } else { files.insert(f) } }
    /// By the path when both are known, otherwise by the name. Or every word of its name that means something was in the request.
    func knows(_ f: String) -> Bool {
        func bare(_ x: String) -> Bool { !x.hasPrefix("~") && x.split(separator: "/").count < 2 }
        if extra.contains(f) { return true }; if files.contains(where: { $0 == f || (bare($0) || bare(f)) && Mandate.last($0) == Mandate.last(f) }) { return true }
        guard named, files.isEmpty else { return false }; let e = (f as NSString).pathExtension.lowercased(); guard !e.isEmpty, ends.isEmpty || ends.contains(e) else { return false }; return Mandate.tells(f, ask) && heard.allSatisfy { Mandate.tells(f, $0) }
    }
    /// A picture for it, only when you named it.
    private func cover(_ f: String) -> Bool { ["png", "jpg", "jpeg", "webp"].contains((f as NSString).pathExtension.lowercased()) && Mandate.hit("\(Mandate.start)(?:thumbnail|cover|thumb)\(Mandate.end)", ask) && Mandate.tells(f, ask) }
    private static let dull: Set<String> = ["file", "files", "video", "videos", "image", "photo", "picture", "document", "with", "from", "this", "that", "your", "upload", "publish", "post", "send", "youtube", "instagram", "facebook", "linkedin", "twitter", "whatsapp", "mail", "public", "thumbnail", "title", "then", "please", "reel", "short", "shorts", "clip", "movie", "film", "recording", "screenshot", "export", "karo", "wala", "wali", "drive", "google", "choose", "click", "open", "latest", "the", "and", "for", "our", "new", "mera", "meri", "made", "kids", "when", "done", "make", "pick", "first", "name", "called", "now", "can", "you", "blinky", "channel", "page", "one", "two"]
    private static func tells(_ f: String, _ ask: String) -> Bool {
        let w = (last(f) as NSString).deletingPathExtension.components(separatedBy: CharacterSet.alphanumerics.union(.nonBaseCharacters).inverted).filter { ($0.count > 2 || $0.contains(where: \.isNumber)) && !dull.contains($0) }; return !w.isEmpty && w.allSatisfy { hit("(?:^|[^\\p{L}\\p{N}])\(NSRegularExpression.escapedPattern(for: $0))(?![\\p{L}\\p{N}])", ask) }
    }

    // MARK: is this it?

    static let hours = 6.0
    /// "My latest video": worth a search of the app's own.
    var latest: Bool { filed && Mandate.hit("\(Mandate.start)(?:latest|newest|most recent|last|sabse nay[aie]|सबसे (?:नया|नई|नयी))\(Mandate.end)", ask) }
    /// Nil: your request was the yes for exactly this. Otherwise why it is asked.
    func refuses(_ a: Act, now: Date = Date()) -> String? {
        if off { return "taken back" }; if now.timeIntervalSince(begun) > Mandate.hours * 3600 || now < begun { return "too long ago" }
        guard let p = places.first(where: { $0.at(a.app, a.url) }) else { return "another place" }; if used.contains(p.name) { return "done there already" }
        if let g = a.gift { return a.kind != .trust ? "not a file question" : knows(g) || cover(g) ? nil : "a file you didn't name" }
        let l = Mandate.cut("\\s*\\([^)]*\\)\\s*$", Mandate.flat(a.label), ""), main = a.files.contains { knows($0) && !extra.contains($0) }
        if a.kind == .trust, Mandate.declares(l) { return declared(l) ? nil : "only you can declare that" }
        if a.kind == .trust {          // the only answer it may give a page: public, where the page asks that every time
            return does == .publish && p.picks && l == "public" && a.role == "option" && filed && main && (audience == nil || audience == .all) ? nil : "a permission or an agreement"
        }
        guard does != .upload, p.go.contains(l), a.role == "button" || a.role == "key" && does == .send else { return "another button" }
        guard a.files.allSatisfy({ knows($0) || cover($0) }) else { return "a file you didn't name" }; guard filed ? main : a.files.isEmpty else { return filed ? "the file isn't there" : "a file you didn't name" }
        let d = a.draft.trimmingCharacters(in: .whitespacesAndNewlines)
        if let t = text { guard filed && d.isEmpty || Mandate.same(d, t, person) else { return "other words" } } else if Mandate.loaded(d, ask) { return "the text carries more" }
        if does == .send { let w = Mandate.words(Mandate.cut("^\\(\\d+\\) ?", a.to.isEmpty ? Mandate.flat(a.title) : Mandate.flat(a.to))).filter { a.to.isEmpty ? !["whatsapp", "telegram", "messages", "web"].contains($0) : true }; return !w.isEmpty && w == Mandate.words(person) ? nil : "it isn't certain who gets it" }
        // Nothing said means as usual there. Said narrower: the page has to show it.
        if let s = a.shown, s.rawValue > (audience ?? .all).rawValue { return "more people than you said" }; return audience == nil || audience == .all || a.shown != nil ? nil : "the page doesn't show who sees it"
    }
    /// One request, one time in each place. Noted before the click, so a click that seems to do nothing is asked about and never repeated.
    mutating func spend(_ app: String, _ url: String) { for p in places where p.at(app, url) { used.insert(p.name) } }
    /// What was done there, to know the same thing again.
    func sign(_ app: String, _ url: String) -> Set<String> { let w = text.map { Mandate.words($0).joined(separator: " ") } ?? ""; return Set(places.filter { $0.at(app, url) }.flatMap { p in files.isEmpty ? [p.name + "|" + person + "|" + w] : files.map { p.name + "|" + Mandate.last($0) } }) }

    private static func words(_ t: String) -> [String] {
        var s = flat(t); for (a, b) in [("won't", "will not"), ("can't", "can not"), ("cannot", "can not"), ("n't", " not"), ("i'm", "i am"), ("'re", " are"), ("'ll", " will"), ("'ve", " have"), ("it's", "it is"), ("that's", "that is")] { s = s.replacingOccurrences(of: a, with: b) }
        return s.components(separatedBy: CharacterSet.alphanumerics.union(.nonBaseCharacters).inverted).filter { !$0.isEmpty }
    }
    /// Your words, letter for letter apart from commas. A hello with the name may stand in front. Dots inside numbers and addresses count.
    static func same(_ draft: String, _ said: String, _ person: String = "") -> Bool {
        let b = words(said); var a = words(draft); if let f = a.first, ["hi", "hey", "hello"].contains(f), b.first != f { a.removeFirst(); let n = words(person); if !n.isEmpty, a.starts(with: n) { a.removeFirst(n.count) } }
        func marks(_ t: String) -> [String] { all("[\\p{L}\\p{N}]+(?:[.:/@,_-][\\p{L}\\p{N}]+)+|[₹$€£%#@+?]", flat(t)).map { (flat(t) as NSString).substring(with: $0.range) } }; return !b.isEmpty && a == b && marks(draft) == marks(said)
    }
    /// A title or a description may be Blinky's own. It may not carry out an address, a number, a link, a tag or a key that you didn't say.
    static func loaded(_ d: String, _ ask: String) -> Bool {
        d.count > 1500 || all("https?:\\S+|www\\.\\S+|\\S+@\\S+|@[\\p{L}\\p{N}_]+|\\b\\p{L}[\\p{L}\\d-]*\\.(?!(?:mp4|mov|m4v|mp3|wav|pdf|png|jpe?g|psd|pptx?|js|ts|py|css|html|final)\\b)[a-z]{2,}\\b\\S*|\\+?\\d[\\d -]{5,}\\d|\\b(?=\\w*\\d)(?=\\w*[a-z])\\w{16,}\\b|₹|\\$ ?\\d|paid partnership|sponsored", d).contains { !flat(ask).contains(flat((d as NSString).substring(with: $0.range))) }
    }
    /// What only you can declare: for children or not, whose work it is, paid, made with AI. Always a question, unless you said that very thing.
    static func declares(_ label: String) -> Bool { hit("made for (?:kids|children)|for (?:kids|children)|child.?directed|paid (?:promotion|partnership)|branded content|altered (?:or synthetic )?content|synthetic|\\bai.generated\\b|made with ai|i (?:confirm|certify|declare|own|have the rights?)|rights? (?:holder|owner)|copyright|age.?restrict|18 (?:and|or) over|terms (?:of|and)|बच्चों के लिए", flat(label)) }
    private func declared(_ label: String) -> Bool {
        let l = Mandate.flat(label); guard Mandate.hit("made for (?:kids|children)", l), !Mandate.hit("feature|policy|learn", l) else { return false }; let no = Mandate.hit("\(Mandate.start)(?:not|nahi) (?:made )?for (?:kids|children)\(Mandate.end)|bachon ke liye nahi", ask), yes = !no && Mandate.hit("\(Mandate.start)made for (?:kids|children)\(Mandate.end)", ask); return Mandate.hit("^no\\b|\\bnot\\b", l) ? no : yes
    }
    /// Blinky asks whether it may do what you already told it to: "Shall I publish it now?"
    func needless(_ said: String) -> Bool {
        guard !off, places.contains(where: { !used.contains($0.name) }), does != .upload else { return false }; let l = Mandate.flat(said).components(separatedBy: CharacterSet(charactersIn: ".!\n")).last { $0.contains("?") }?.trimmingCharacters(in: CharacterSet(charactersIn: " ?")) ?? ""
        return Mandate.hit("^(?:so |ok |okay |now )*(?:(?:shall|should|can|may) i|(?:do|would) you (?:want|like) me to) (?:now |just |go ahead and )*(?:\(does == .send ? "send" : "publish|post|upload|share")) (?:it|this|that|the (?:video|photo|reel|post|message))(?: now| (?:on|to) (?:\(places.map(\.said).joined(separator: "|"))))*$", l)
    }
}

/// The yes of the open task and the one of the request you made last. Something else in between can't use up or widen the task's.
struct Mandates: Equatable {
    private(set) var task: Mandate?, now: Mandate?, done = Set<String>(), went: [String: Set<String>] = [:]          // went: what was handed to each site since the request began

    /// "Don't ask me again", and since when. met: who got something with your yes in this task.
    private(set) var leave: Date?, met = Set<String>(); private var hadLeave: Date?
    /// The same for a request you make while another task rests. Each has its own: a yes for one isn't a yes for the other.
    private var side: Date?, beside = false, hadSide: Date?, last: Date?, hadLast: Date?          // last: when you said it. It also counts for what you ask for in the half hour after that
    mutating func permit(_ t: Date = Date()) { last = t; hadLast = t; if beside { side = t; hadSide = t } else { leave = t; hadLeave = t } }
    /// A job that was given earlier begins with nothing.
    mutating func forget() { leave = nil; side = nil; last = nil; hadLeave = nil; hadSide = nil; hadLast = nil }
    static let span = 1800.0
    func free(_ alone: Bool, now t: Date = Date()) -> Bool { (alone || !beside ? leave : side).map { t.timeIntervalSince($0) < Goal.hours * 3600 } == true }
    mutating func meets(_ app: String, _ to: String) { if to.count > 1 { met.insert(app + "|" + to.lowercased()) } }
    /// Somebody you named in the task, or who already got something with your yes.
    func knows(_ app: String, _ to: String, in words: String) -> Bool {
        let n = to.lowercased().trimmingCharacters(in: .whitespaces); return met.contains(app + "|" + to.lowercased()) || n.count > 2 && (words.lowercased() as NSString).range(of: "(^|[^\\p{L}\\p{N}@.])" + NSRegularExpression.escapedPattern(for: n) + "($|[^\\p{L}\\p{N}@.])", options: .regularExpression).location != NSNotFound
    }
    private var aside = false                             // you asked for something else while the task rests: its yes isn't for that
    /// It is the task after all.
    mutating func resume() { aside = false; beside = false; side = nil; now = nil }
    private func which(_ alone: Bool) -> Mandate? { alone ? task : aside ? now : now ?? task }
    private var was: [Mandate?] = [nil, nil]              // before the last words
    /// Every sentence for Blinky, once. open: a longer task waits. more: it belongs to what it is doing, as an answer or a word in between.
    mutating func hear(_ said: String, others: [String] = [], phone: Bool = false, sure: Bool = true, open: Bool, more: Bool) {
        hadLeave = leave; hadSide = side; hadLast = last; if !more { beside = open; side = nil; met = open ? met : [] }; if !open, !more { leave = nil }; if !more, !phone, sure, let l = last, Date().timeIntervalSince(l) < Mandates.span { if beside { side = l } else { leave = l } }
        if Leave.withdrawn(said) || others.contains(where: Leave.opposite) { leave = nil; side = nil; last = nil } else if !phone, sure, Leave.given(said) { last = Date(); if beside { side = Date() } else { leave = Date() } }
        was = [now, task]; aside = open && !more; if !open { task = nil }; task?.correct(said, others: others, phone: phone, sure: sure, aside: !more)
        if more, now != nil { now?.correct(said, others: others, phone: phone, sure: sure) } else if more, open { now = nil } else { now = Mandate(said, others: others, phone: phone, sure: sure); if !open, !more { went = [:] } }
    }
    mutating func look(chosen: [String], front: String?, newest: [String]) { if task?.begun == now?.begun { task?.look(chosen: chosen, front: front, newest: newest) }; now?.look(chosen: chosen, front: front, newest: newest) }
    /// A job at its time: the only file of that kind that came since you gave the job is the one you meant.
    mutating func found(_ l: [String]) { guard l.count == 1, let m = task, m.filed, !m.off, m.files.isEmpty, m.ends.isEmpty || m.ends.contains((l[0] as NSString).pathExtension.lowercased()) else { return }; task?.pin(l[0]) }
    /// A longer task begins with the request it came from, and ends with it.
    mutating func begin() { if beside { leave = side; side = nil; beside = false }; task = now ?? task; was = [now, task] }          // a task began from these words, so they were for Blinky: a dash later on doesn't forget them
    mutating func end() { task = nil; leave = nil; if !beside { met = [] } }
    mutating func stop() { self = Mandates(done: done) }
    init(done: Set<String> = []) { self.done = done }

    private static func site(_ app: String, _ url: String) -> String { URL(string: url)?.host?.lowercased() ?? Mandate.flat(app) }
    mutating func handed(_ f: String, _ app: String, _ url: String) { went[Mandates.site(app, url), default: []].insert(f) }
    /// You answered yes to giving this file there, so it is the one.
    mutating func gave(_ f: String, _ app: String, _ url: String) { for k in [\Mandates.task, \Mandates.now] where self[keyPath: k]?.places.contains(where: { $0.at(app, url) }) == true { self[keyPath: k]?.pin(f) } }
    /// It is about a file, and this isn't it. Then it is asked even if the kind fits: "upload the video" isn't a yes for every video.
    func strange(_ f: String, alone: Bool, app: String = "", url: String = "") -> Bool { which(alone).map { m in m.filed && !m.off && (!m.knows(f) || !url.isEmpty && !m.places.contains { $0.at(app, url) }) } ?? false }
    /// alone: Blinky goes on by itself, so only the task's own request counts.
    func refuses(_ a: Mandate.Act, alone: Bool, now t: Date = Date()) -> String? {
        guard let m = which(alone) else { return "nothing was allowed" }; var a = a; if a.gift == nil { a.files = Array(Set(a.files).union(went[Mandates.site(a.app, a.url)] ?? [])) }
        if let r = m.refuses(a, now: t) { return r }; if a.gift == nil, a.kind == .send { var x = m; if x.files.isEmpty { a.files.filter(m.knows).forEach { x.pin($0) } }; if !done.isDisjoint(with: x.sign(a.app, a.url)) { return "you had that done already" } }; return nil
    }
    /// Before the click, and also after a yes of yours to the question. Both copies are used up.
    mutating func spend(_ a: Mandate.Act) {
        let l = went[Mandates.site(a.app, a.url)] ?? []; for k in [\Mandates.task, \Mandates.now] { guard var m = self[keyPath: k] else { continue }; m.spend(a.app, a.url); var x = m; if x.files.isEmpty { l.union(a.files).filter(m.knows).forEach { x.pin($0) } }; done.formUnion(x.sign(a.app, a.url)); self[keyPath: k] = m }
    }
    func needless(_ said: String, alone: Bool = false) -> Bool { which(alone)?.needless(said) ?? false }
    /// The last words weren't for Blinky after all. An order in them is forgotten; a no in them stays, to be safe.
    mutating func unheard() { leave = leave == nil ? nil : hadLeave; side = side == nil ? nil : hadSide; last = last == nil ? nil : hadLast; if now?.begun != was[0]?.begun { now = was[0] }; if task?.begun != was[1]?.begun { task = was[1] } }
    /// You said no to a question: from here on everything is asked.
    mutating func no() { task?.halt(); now?.halt(); leave = nil; side = nil; last = nil }
}

// Leave: which commands in a terminal are harmless, and what "don't ask me again" allows for the rest of a task.
// Whatever isn't recognized here is asked as before. Only text, no screen: the self test checks all of it.
import Foundation

enum Shell {
    private static func hit(_ p: String, _ s: String) -> Bool { (s as NSString).range(of: p, options: [.regularExpression, .caseInsensitive]).location != NSNotFound }
    /// Places and words that stand for secrets. What a command prints is read by Claude, so showing them isn't harmless.
    private static let private_ = "\\.(ssh|aws|gnupg|kube|docker|netrc|npmrc|pypirc|env|pgpass|config|password-store)|/dev/|/etc/|/private/|library/|keychain|id_(rsa|ed25519|ecdsa|dsa)|\\.(pem|key|p12|pfx|kdbx|keystore)\\b|history|cookie|credential|secret|passw|passcode|passphrase|token|api.?key|private.?key|recovery|wallet|seed"
    /// The parts of a line, each as its words. Nil: there is something in it that can do more than call a program by its name.
    static func parts(_ line: String) -> [[String]]? {
        guard line.count < 400, line.unicodeScalars.allSatisfy({ $0.value >= 32 && $0.value < 127 }), !hit("[$`\\\\;<>(){}!^#\\[\\]=]", line.replacingOccurrences(of: "--?[a-z-]+=[a-z0-9.,/_-]+", with: "", options: [.regularExpression, .caseInsensitive])) else { return nil }
        var all: [[String]] = [], now: [String] = [], word = "", open: Character?, has = false, l = Array(line), i = 0; l.append(" ")
        func close() { if has { now.append(word); word = ""; has = false } }
        while i < l.count {
            let c = l[i]; if let q = open { if c == q { open = nil } else { word.append(c) }; i += 1; continue }
            switch c {
            case "\"", "'": open = c; has = true
            case " ": close()
            case "|", "&":
                close(); let two = i + 1 < l.count && l[i + 1] == c; if c == "&", !two { return nil }; if now.isEmpty { return nil }; all.append(now); now = []; if two { i += 1 }
            default: word.append(c); has = true
            }; i += 1
        }
        guard open == nil, !now.isEmpty else { return nil }; all.append(now); return all
    }
    /// It only looks, or makes an empty folder. A list of what is known, not of what is forbidden.
    static func safe(_ text: String) -> Bool {
        let l = text.split(separator: "\n").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }; guard !l.isEmpty, l.count < 7 else { return false }
        return l.allSatisfy { x in !hit(private_, x) && parts(x)?.allSatisfy(one) == true }
    }
    private static func one(_ w: [String]) -> Bool {
        let a = Array(w.dropFirst()), flags = a.filter { $0.hasPrefix("-") }, rest = a.filter { !$0.hasPrefix("-") }, star = a.contains { hit("[*?]", $0) }
        func only(_ p: String) -> Bool { flags.allSatisfy { hit("^(\(p))$", $0) } }
        switch w[0] {
        case "pwd", "whoami", "uptime", "sw_vers", "clear", "date", "uname", "id": return rest.isEmpty && only("-[a-zA-Z]+")
        case "ls", "cd", "echo", "wc", "du", "df", "stat", "basename", "dirname", "which", "nl", "mkdir": return true
        case "cat", "head", "tail": return !rest.contains { hit("(^|/)\\.", $0) && hit("[*?]", $0) }
        case "file": return only("-[bihLs]+")
        case "grep", "egrep", "fgrep": // Through whole folders only for real words, or it shows every file there is, the hidden ones too.
            let deep = flags.contains { $0.hasPrefix("--") ? hit("recursive", $0) : hit("r", $0) }; return only("-[rRnilcowvEHhs]+|-[mABC]\\d+|--(recursive|ignore-case|line-number|count)") && !(deep && (flags.contains { hit("v", $0) } || !hit("[a-z0-9]{3}", rest.first ?? "")))
        case "sort": return !star && only("-[nrufhkbdt0-9,]+")
        case "uniq": return rest.isEmpty && only("-[cdui]+")
        case "cut": return true
        case "ps": return a.isEmpty || a == ["aux"] || a == ["-ef"] || a == ["-A"]
        case "find": return flags.allSatisfy { hit("^-(name|iname|path|ipath|type|maxdepth|mindepth|size|mtime|mmin|newer|not|or|o|and|a|print|empty)$", $0) || hit("^-\\d+[a-zA-Z]?$", $0) }
        case "git":
            guard let v = a.first, !star else { return false }; let f = a.dropFirst(), fine = f.allSatisfy { !$0.hasPrefix("-") || hit("^(-\\d+|-n|-[svabp]|-vv|--(short|branch|oneline|stat|name-only|name-status|cached|staged|all|graph|decorate|porcelain|shortstat|show-toplevel|abbrev-ref))$", $0) }
            switch v { case "status", "log", "diff", "show", "ls-files", "rev-parse": return fine; case "branch", "remote", "tag": return fine && f.allSatisfy { ["-a", "-v", "-vv", "--all", "--show-current"].contains($0) }; case "--version": return a.count == 1; default: return false }
        case "brew": return a == ["list"] || a == ["--version"] || a == ["outdated"]
        case "node", "npm", "npx", "python", "python3", "pip", "pip3", "ruby", "swift", "swiftc", "go", "cargo", "rustc", "java", "gh", "ffmpeg", "claude", "make", "yarn", "pnpm", "xcodebuild": return a.count == 1 && ["--version", "-version", "-V"].contains(a[0]) || w[0] == "go" && a == ["version"]
        default: return false
        }
    }
    /// Asked even after "don't ask me again": what deletes, needs the administrator, opens the Mac, reaches others, or hides what it does.
    static func grave(_ text: String) -> Bool {
        let t = text.replacingOccurrences(of: "[\"'\\\\]", with: "", options: .regularExpression)          // r"m" is rm too
        return t.unicodeScalars.contains { $0.value > 126 } || hit(private_, t) || hit("[`]|\\(\\)|\\$\\(|\\$\\{?[a-z_@*0-9]|<\\(|\\|&|(^|[^0-9&>])>(?!>)(?! ?/dev/null| ?&)", t)
            || hit("(^|[^a-z0-9_.-])(rm|rmdir|unlink|srm|shred|truncate|sudo|doas|dd|mkfs\\w*|newfs\\w*|diskutil|hdiutil|fdisk|chmod|chown|chflags|xattr|pbpaste|ln|mv|kill|killall|pkill|launchctl|crontab|osascript|spctl|csrutil|tccutil|systemsetup|networksetup|scutil|dscl|pmset|nvram|softwareupdate|plutil|shutdown|reboot|halt|passwd|visudo|ssh\\S*|scp|sftp|rsync|ftp|telnet|nc|ncat|netcat|socat|ngrok|cloudflared|sendmail|eval|exec|xargs|tee|base64|xxd|openssl|gpg|printenv|aws|gcloud|az|kubectl|helm|terraform|pulumi|ansible\\S*|docker|podman|vercel|netlify|heroku|flyctl|firebase|wrangler|supabase|stripe|psql|mysql|sqlite3|mongo\\S*|redis-cli|blinkline)($|[^a-z0-9_.-])", t)
            // These are ordinary words too: "git commit -m 'look at this'" isn't the program at.
            || hit("(?m)(^|[;&|(]|\\b(xargs|time|nohup|command|exec)\\s)\\s*(\\w+=\\S*\\s+)*(\\S*/)?(su|trash|at|security|profiles|defaults|env|export|set|source|alias|mail|fly|installer|asr)(\\s|$)", t)
            || hit("(^|\\s)(curl|wget)\\b.*(\\s-[a-z]*[dftuxo]|--(data|form|upload|request|post|header|user|output)|\\|)|\\|\\s*(ba|z|da|k)?sh\\b|\\|\\s*(python|perl|ruby|node|php)|\\b(python|python3|perl|ruby|node|php|ba?sh|zsh|sh|osascript|swift) +-[a-z]*[cer]\\b", t)
            || hit("(^|\\s)-{1,2}(delete|exec\\w*|ok|force\\S*|hard|prune|purge|all-yes|no-verify|mirror)\\b|\\s-f\\b|\\bgit\\b.*\\b(push|clean|reset|checkout|restore|rebase|filter\\S*|gc|config|stash)\\b|\\bbranch\\b.* -d\\b|\\bgh\\b.*\\b(create|delete|edit|merge|close|api|auth|secret|release|transfer|archive)\\b|\\b(npm|yarn|pnpm|cargo|gem|twine|pod|poetry)\\b.*\\b(publish|push|upload|unpublish|login|adduser|owner)\\b|\\b(uninstall|unlink|deploy|destroy|drop|wipe|erase|publish|release|production|prod)\\b|\\b(purchase|payment|checkout|billing)\\b|(^|[;&| ])\\. ", t)
    }
    /// Without the parts that only write a new file in your own folder. exists: is there something already? Then it would be overwritten, and that stays grave.
    static func eased(_ text: String, _ exists: (String) -> Bool) -> String {
        guard let r = try? NSRegularExpression(pattern: "(^|[;&|] ?)(pbpaste )? ?(?<![0-9&>])> ?(~/[A-Za-z0-9_][A-Za-z0-9_-]*(?:[./][A-Za-z0-9_-]+)*)(?=$|\\s|;)|(?<![0-9&>])> ?(~/[A-Za-z0-9_][A-Za-z0-9_-]*(?:[./][A-Za-z0-9_-]+)*)(?=$|\\s|;)") else { return text }
        var s = text; for m in r.matches(in: text, range: NSRange(text.startIndex..., in: text)).reversed() {
            let g = m.range(at: 3).location != NSNotFound ? 3 : 4; guard let a = Range(m.range, in: s), let f = Range(m.range(at: g), in: s) else { continue }; let p = String(s[f])
            guard !p.contains("/."), !hit("^~/(library|applications)(/|$)", p), !hit(private_, p), !exists(p) else { continue }; s.replaceSubrange(a, with: g == 3 ? "; echo " : " ")
        }
        return s
    }
    /// Is there nothing on that line but the prompt and what Blinky typed? Somebody may have begun a line there, or another program waits for an answer.
    static func before(_ tail: String?, _ typed: String) -> String? {
        func bare(_ s: String) -> String { s.replacingOccurrences(of: "\u{a0}", with: " ").trimmingCharacters(in: .whitespaces) }
        guard let l = tail?.components(separatedBy: "\n").map(bare).filter({ !$0.isEmpty }), var line = l.last else { return nil }; let t = bare(typed), want = t.filter { $0 != " " }
        // Some prompts show the time or a mark at the right edge. Nothing in it may be able to do something.
        if let r = line.range(of: "\\s{3,}[\\w:./%~✓✔✘ -]{1,40}$", options: .regularExpression), want.isEmpty || !line.filter({ $0 != " " }).hasSuffix(want) { line = String(line[..<r.lowerBound]) }
        // A long command goes over several lines, and the breaks may be in the text. They count only inside the command itself.
        for x in l.dropLast().suffix(7).reversed() { let have = line.filter { $0 != " " }; if have.count >= want.count || !want.hasSuffix(have) { break }; line = x + line }
        var left = want.count, end = line.endIndex; guard line.filter({ $0 != " " }).hasSuffix(want) else { return nil }
        while left > 0 { end = line.index(before: end); if line[end] != " " { left -= 1 } }
        let p = bare(String(line[..<end]))
        return p
    }
    /// signs: the ends of unusual prompts after which you already said yes to a command.
    static func ready(_ tail: String?, _ typed: String, signs: Set<String> = []) -> Bool {
        guard let p = before(tail, typed) else { return false }
        return hit("^[^%$❯➜✗λ]{0,120}[%$❯λ]$|^➜ +\\S+( git:\\(\\S+\\))?( ✗)?$|^[^%$❯➜✗λ]{0,120}✗$", p)
            || sign(p).map(signs.contains) == true && !hit("[;|&]|\\b(sudo|rm|quote|dquote|pipe|heredoc|cmdsubst)\\b", p)
    }
    /// The mark at the end of a prompt. Letters and digits are none, "#" is the administrator's, and ">" alone also stands before a line that goes on.
    static func sign(_ p: String) -> String? { guard p.count < 160, let c = p.last, !c.isLetter, !c.isNumber, !"#\"'?:)],.".contains(c), c != ">" || hit("[@~/]", p) else { return nil }; return String(c) }
}

/// "Don't ask me again" in the middle of a task. It counts for the rest of that task, and only when you said it yourself at the Mac.
enum Leave {
    private static func hit(_ p: String, _ s: String) -> Bool { (s as NSString).range(of: p, options: [.regularExpression, .caseInsensitive]).location != NSNotFound }
    private static func plain(_ t: String) -> String { t.lowercased().replacingOccurrences(of: "’", with: "'").components(separatedBy: CharacterSet.alphanumerics.union(.nonBaseCharacters).union(CharacterSet(charactersIn: "'?")).inverted).filter { !$0.isEmpty }.joined(separator: " ") }
    private static let ask = "(ask|asking|bother|bothering|check with|checking with|wait for|waiting for|need|request|requesting)"
    /// Words to somebody else, a question, or only a part of the matter.
    private static let not = "^(\\w+ ){0,3}(type|write|send|say|tell|text|message|reply|answer|paste|note|remember|search|find)\\b|\\?|^(why|what|how|when|did|do you|does|should|can you explain)\\b|\\b(if|unless|until|except|tomorrow|but (do )?ask|agar|jab tak)\\b"
    static func given(_ t: String) -> Bool {
        let p = plain(t); guard !hit(not, p), !withdrawn(t) else { return false }
        if hit("\\b(yes|yeah|ok|okay|allow|approve|accept|haan) (to |for )?(all|everything|all of (them|it|these|those)|every (one|box|step|command|time)|sab|sabko)( (of them|the rest|boxes|commands|steps|please|now))*$|\\byes to all\\b", p) { return true }
        if hit("\\b(don't|dont|do not|stop|never) (ask|asking|as|asked|us)( me)?( (this|that|it|the same( thing)?))?( (again|any ?more|every time))+\\b", p) || hit("\\b(don't|dont|do not|stop) (ask|asking)( me)?$", p) || hit("\\b(don't|dont|do not|stop|never) (show|showing)( me)? (this|that|the)( \\w+)?( (again|any ?more|every time))+\\b", p) { return true }
        return hit("\\b(don't|dont|do not|stop|never|no need to|without|quit) (ever |always |keep |please )?\(ask) (me|my|for|again|every|each|permission|approval|confirmation|any ?more)\\b(?! (about|to|what|which|for (?!(my |a |any )?(permission|approval|confirmation|yes|ok)\\b)))", p)
            || hit("\\b(don't|dont|do not|no) (need|have) to ask\\b|\\byou (don't|dont) (need|have) to ask\\b|\\b(don't|dont|do not) need (my|any) (permission|approval|yes)\\b|\\bno more (questions|asking|boxes|permissions?|prompts)\\b|\\b(stop|quit) (asking|with the) (questions|permissions?|boxes)\\b|\\b(do|run) (it |them )?all without\\b", p)
            || hit("\\b(you have|i give you|i'm giving you) (my |the |full |all )*permissions?\\b", p) || hit("\\b(mujh ?se |mujhse |baar baar |bar bar |phir se |dobara |permission )+(mat|na|nahi) (pucho|poocho|puchna|poochna|puchho|maango|mango|maangna)\\b|\\b(bina|without) (puche|pooche|puchhe)\\b", p) || hit("\\b(ab |aur )?(mat|na) (puch|pooch)\\w*|\\b(puch|pooch)\\w* (mat|band)\\b|^(haan |yes )?(sab|sabko|sabke liye|saare)( ko)?( ke liye)? (haan|yes|allow)\\b|मत पूछ|पूछना (मत|बंद)|(सब|सबको|सबके लिए) (हाँ|हां)|(मुझसे|मुझ से|बार बार|दोबारा|फिर से).{0,16}(मत|न) पूछ|बिना पूछे", p)
    }
    /// Only while a box is open, where nothing else can be meant: the way the recognizer often writes these words down.
    static func sounds(_ t: String) -> Bool {
        let p = plain(t); guard !hit("\\?|^(\\w+ ){0,2}(type|write|send|tell|text|message|paste)\\b|\\b(if|unless|until|first|before|but)\\b", p), p.split(separator: " ").count < 10 else { return false }
        return hit("^((yes|yeah|yep|yup|ok|okay|sure|haan|please|blinky) )*(yes|yeah|yep|allow|approve|accept|ok|okay) (to|too|two|2|do|tu|for|the|them|it)? ?(all|oil|hall|ol|everything|always)( (of )?(them|it|these|those|please|now))?$|^(to all|for all|all of them|yes always|always|always yes|always allow)( please)?$", p)
            || hit("\\b(don't|dont|don|do not|donot|donut|doughnut|dawn|down|not|no|never|stop|without)\\b.{0,14}\\b(ask\\w*|as|us|asc|ax|aks|task|tasks|mask|bask|ass|permission)\\b.{0,16}\\b(again|a gain|agen|against|any ?more|every ?time|gain)\\b", p)
            || hit("^(yes |yeah |ok |okay |please )*(don't|dont|do not|donot|donut|stop|never) (ask\\w*|asc|ax|aks|task|mask)( me| my| for| permission)*$", p)
    }
    /// Clearly the other way round. "Ask me again" isn't: that is how a "don't" that got lost looks.
    static func opposite(_ t: String) -> Bool { withdrawn(t) && !hit("^(yes |yeah |ok |okay |do |please )*ask me (again|every ?time|each time)( .*)?$", plain(t)) }
    static let promise = "For this task and the next 30 minutes. I still ask before paying, deleting, publishing and writing to new people."
    static func withdrawn(_ t: String) -> Bool {
        let p = plain(t); return hit("^((ok|okay|please|now|and|from now on|no|wait|actually) )*(ask me|always ask|check with me)\\b|\\b(ask|check with) me (first|before|again before|every time|each time)\\b|\\bstart asking\\b|\\b(pehle|mujhse|mujh se) (pucho|poocho|puchna|poochna|puch lena)\\b", p) && !hit("\\b(don't|dont|do not|stop|never|no need to|without)\\b.{0,16}\\bask", p)
    }
    /// It says nothing else, so there is nothing to do but to go on.
    static func only(_ t: String) -> Bool { given(t) && plain(t).split(separator: " ").count <= 14 && !hit("\\b(and|then|also|aur|phir) (open|send|upload|post|delete|write|make|change|add|use|put|go to)\\b", plain(t)) }
    /// Money, losing, going public, reaching others, secrets. Near one of these it asks all the same.
    /// These are sentences, so only what is announced counts: "nothing was pushed" is harmless, "shall I push it" isn't.
    static func grave(_ t: String) -> Bool {
        hit("\\b(pay(s|ing|ment)?|buy(s|ing)?|purchas(e|es|ing)|subscrib(e|es|ing)|checkout|charge (you|your)|delet(e|es|ing|ion)|eras(e|es|ing)|wip(e|es|ing)|overwrit(e|es|ing)|discard(s|ing)?|force.?push\\w*|push(es|ing)?|publish(es|ing)?|deploy(s|ing|ment)?|merg(e|es|ing)|releas(e|es|ing) (it|this|the|v?\\d)|go(es|ing)? (public|live)|public(ly)?|post(ing)? (it|this|that|to|on|the)|tweet\\w*|send(s|ing)?|e-?mail(s|ing)? (it|this|them|him|her|to|the|your)|invit(e|es|ing)|shar(e|es|ing) (it|this|your|the|with)|passwords?|passcode|api.?keys?|private keys?|access tokens?|secrets?|credentials?|sign(ing)? ?in|log(ging)? ?in|permanent(ly)?|irreversibl[ey]|(cannot|can ?not|can't|can’t) be undone|administrator|always allow|full access|all sites)\\b|\\b(will|would|to|gets?|gonna) be \\w* ?(paid|bought|deleted|erased|wiped|removed|overwritten|discarded|pushed|published|deployed|merged|released|posted|sent|shared)\\b|\\b(remov(e|es|ing)|replac(e|es|ing)|reset(s|ting)?)\\b.{0,30}\\b(files?|folders?|director(y|ies)|repo\\w*|accounts?|branch(es)?|data|database|everything|history)\\b|\\bsudo\\b|\\brm +-?\\w|\\bgit +(push|reset|clean|checkout|restore|rebase)\\b|\\bchmod\\b|\\bdiskutil\\b|\\|\\s*(ba|z)?sh\\b|[$€£₹] ?\\d|हटा|भेज|भुगतान", t)
    }
    /// A message nobody should send without looking.
    static func secretive(_ t: String) -> Bool { hit("\\b(passwords?|passcode|otp|cvv|pin( (code|number|is))|api.?key|private key|recovery (code|phrase|key)|seed phrase|card number|account number)\\b", t) }
    /// Another assistant wants a yes for one step. talk: the end of what it wrote. Without it nobody knows what the yes is for.
    static func agrees(_ step: String, _ label: String, _ draft: String, talk: String?) -> Bool {
        guard let t = talk, t.count > 20, !grave(String(t.suffix(900))), !grave(draft) else { return false }; if step == "key" { return true }
        return step == "click" && hit("^(allow( once| this time)?|approve( once)?|yes( ?,? .{0,40})?|proceed|continue|confirm|ok|okay|accept|run|\\d[.):]? .{1,60})$", label.trimmingCharacters(in: .whitespaces)) && !grave(label) && !hit("\\b(always|don.?t ask|session|every)\\b", label)
    }
    /// An assistant that runs in the terminal, such as Claude Code, shows a menu for each step: "Do you want to proceed?  ❯ 1. Yes". answer: what is pressed or typed, empty for Return.
    /// Only the plain yes to this one step, only at the very end of the window, and only when what it is for can be read and isn't grave.
    static func menu(_ tail: String?, _ answer: String) -> Bool {
        guard let tail, ["", "1", "y"].contains(answer.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()) else { return false }
        let l = tail.components(separatedBy: "\n").map { $0.replacingOccurrences(of: "\u{a0}", with: " ").trimmingCharacters(in: CharacterSet(charactersIn: " │┃|╭╮╰╯─━╌")) }.filter { !$0.isEmpty }
        guard let y = l.lastIndex(where: { hit("^[❯›>] ?1[.)] ?yes(, (proceed|allow once|just this once))?( \\(y\\))?$", $0) }), l.count - y < 9, l[(y + 1)...].allSatisfy({ hit("^\\d[.)] |\\b(esc|escape|enter|tab|ctrl)\\b", $0) }) else { return false }
        guard let q = l[..<y].lastIndex(where: { hit("^(do you want|would you like|allow|proceed|approve)\\b.*\\?$", $0) }), y - q < 4 else { return false }
        // A change to a file: its name is in the question, and what is in it may be anything.
        if hit("^do you want to (make this edit to|create|edit|write to) ", l[q]) { return !hit("/\\.|\\s\\.\\w|\\.(env|pem|key|command|plist)\\b|secret|credential|token|passw|library/|/etc/", l[q]) }
        guard let h = l[..<q].lastIndex(where: { hit("^(bash|zsh|shell|run|execute)( command)?( \\(.*\\))?:?$|^running command", $0) }), q - h > 1, q - h < 24 else { return false }
        return !Shell.grave(l[(h + 1)..<q].filter { !hit("^this command requires approval$", $0) }.joined(separator: "\n"))
    }
    /// The line where you write to such an assistant, with what Blinky typed in it.
    static func chat(_ tail: String?, _ typed: String) -> Bool {
        let l = (tail ?? "").components(separatedBy: "\n").map { $0.replacingOccurrences(of: "\u{a0}", with: " ").trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.suffix(9), t = typed.trimmingCharacters(in: .whitespacesAndNewlines)
        guard t.count > 1, let i = l.lastIndex(where: { hit("^[│┃]? ?[❯›>] ", $0) && $0.contains(String(t.prefix(24))) }), i > l.startIndex else { return false }
        return hit("^[╭─━]{9,}", l[i - 1]) && l[(i + 1)...].contains { hit("^[╰─━]{9,}", $0) } && l[(i + 1)...].contains { hit("shortcuts|auto-?accept|accept edits|plan mode|esc to interrupt|auto mode", $0) }
    }
    /// It asks for permission although you said not to. Which one, or what to write, is another matter.
    static func begs(_ said: String) -> Bool { said.contains("?") && !grave(said) && !hit("\\b(which|what|who|whom|where|when|how)\\b|\\bor\\b", said) && hit("\\b(shall|should|can|may|could) i\\b|\\b(want|like) me to\\b|\\b(ok|okay|alright|fine) (if|to|with)\\b|^(proceed|continue|go (on|ahead)|run it|ready)\\b", said) }
}

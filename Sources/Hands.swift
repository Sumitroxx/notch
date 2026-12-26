// Hands: how the voice helper sees and uses other apps. It reads the front window through macOS's Accessibility,
// can take a picture when that isn't enough, and clicks, types and scrolls. Every action passes Guard first.
import AppKit
import SwiftUI
import ApplicationServices
import ScreenCaptureKit
import Carbon

/// One control on screen, with the number the helper uses for it.
struct Thing { let n: Int, el: AXUIElement, role: String, name: String, frame: CGRect, secure: Bool }

final class Hands {
    static let shared = Hands()
    /// Where the last look was. All of it changes at once, so nobody ever sees half of the old place and half of the new one.
    struct Where { var pid: pid_t = 0, app = "", bundle = "", url = "", title = "", window = CGRect.zero, dialog = false }
    private var here = Where(), all: [Int: Thing] = [:], latest: [Int: Thing] = [:], photo: (scale: CGFloat, origin: CGPoint)?
    private let brief = NSLock()               // held for a moment only, so nobody waits for a whole read just to ask for one name
    private func locked<T>(_ f: () -> T) -> T { brief.lock(); defer { brief.unlock() }; return f() }
    var at: Where { locked { here } }
    var pid: pid_t { at.pid }
    var app: String { at.app }
    var bundle: String { at.bundle }
    var url: String { at.url }
    var title: String { at.title }
    var window: CGRect { at.window }
    /// What the last look found.
    private var things: [Thing] { locked { Array(latest.values) } }
    private var shot: (scale: CGFloat, origin: CGPoint)? { get { locked { photo } } set { locked { photo = newValue } } }
    private var woken: [pid_t: Date] = [:]
    /// Every control keeps the number it got first, and a number is never given to anything else.
    /// So a plan made a moment ago can't end up on a different button.
    private struct Key: Hashable { let e: AXUIElement; static func == (a: Key, b: Key) -> Bool { CFEqual(a.e, b.e) }; func hash(into h: inout Hasher) { h.combine(CFHash(e)) } }
    private var numbers: [Key: Int] = [:], lastNumber = 0, found: [Int: Thing] = [:]
    private func number(_ e: AXUIElement) -> Int { let k = Key(e: e); if let n = numbers[k] { return n }; lastNumber += 1; numbers[k] = lastNumber; return lastNumber }
    private var frames: [String: CGRect] = [:], private_: [CGRect] = [], covered = Set<Int>(), veil: [CGRect] = []          // where each line stands, private fields, those that once hid what was typed, and what pictures must not show
    var veiled: [CGRect] { front?.processIdentifier == pid ? locked { veil } : [] }
    /// A password app or a page with passwords is in front.
    var shut: Bool { Guard.enter(front?.bundleIdentifier ?? "") != .fine || front?.processIdentifier == pid && Secret.vault(url) }
    private let reading = NSRecursiveLock()             // one look at a time

    static var allowed: Bool { AXIsProcessTrusted() }
    static var canSee: Bool { CGPreflightScreenCaptureAccess() }

    // MARK: looking

    private func get(_ e: AXUIElement, _ k: String) -> AnyObject? { var v: AnyObject?; return AXUIElementCopyAttributeValue(e, k as CFString, &v) == .success ? v : nil }
    private func part(_ e: AXUIElement, _ k: String) -> AXUIElement? { get(e, k).flatMap { CFGetTypeID($0) == AXUIElementGetTypeID() ? ($0 as! AXUIElement) : nil } }
    private static let keys = ["AXRole", "AXSubrole", "AXTitle", "AXDescription", "AXValue", "AXPosition", "AXSize", "AXChildren", "AXPlaceholderValue", "AXEnabled", "AXFocused", "AXSelected"]
    private var missed = 0                              // questions an app didn't answer in time during this look
    private func many(_ e: AXUIElement) -> [String: AnyObject] {
        var v: CFArray?; let r = AXUIElementCopyMultipleAttributeValues(e, Hands.keys as CFArray, AXCopyMultipleAttributeOptions(), &v); if r == .cannotComplete { missed += 1 }
        guard r == .success, let a = v as? [AnyObject] else { return [:] }; var o: [String: AnyObject] = [:]
        for (k, x) in zip(Hands.keys, a) where !(CFGetTypeID(x) == AXValueGetTypeID() && AXValueGetType(x as! AXValue) == .axError) && !(x is NSNull) { o[k] = x }
        return o
    }
    private func rect(_ a: [String: AnyObject]) -> CGRect {
        var p = CGPoint.zero, s = CGSize.zero
        if let v = a["AXPosition"] { AXValueGetValue(v as! AXValue, .cgPoint, &p) }; if let v = a["AXSize"] { AXValueGetValue(v as! AXValue, .cgSize, &s) }
        return CGRect(origin: p, size: s)
    }
    private static let kinds = ["AXButton": "button", "AXLink": "link", "AXTextField": "text field", "AXTextArea": "text box", "AXCheckBox": "checkbox", "AXRadioButton": "option", "AXPopUpButton": "menu button", "AXMenuButton": "menu button",
                                "AXComboBox": "text field", "AXSlider": "slider", "AXMenuItem": "menu item", "AXSwitch": "switch", "AXDisclosureTriangle": "expander", "AXTab": "tab", "AXIncrementor": "stepper", "AXColorWell": "color", "AXCell": "row", "AXRow": "row"]
    private static let dialogs: Set<String> = ["AXApplicationDialog", "AXApplicationAlertDialog", "AXApplicationAlert", "AXDialog", "AXSystemDialog"]
    /// The app in front. The notch itself never counts, because it never becomes the front app.
    var front: NSRunningApplication? { if let p = Hands.pretend { return p }; return NSWorkspace.shared.frontmostApplication.flatMap { $0.processIdentifier == getpid() ? nil : $0 } }
    static var pretend: NSRunningApplication?           // for testing: reads this app without bringing it to the front

    /// Describes the front window as text, with a number for everything that can be used.
    /// new: another request begins, so what isn't on the screen any more is forgotten. What is still there keeps its number, so a plan made a moment ago stays right.
    func look(new: Bool = false) -> String {
        reading.lock(); defer { reading.unlock() }; if new, numbers.count > 4000 { numbers = [:]; covered = [] }; let began = Date()
        guard let r = front else { return "No app is in front. Use open to start one." + Windows.report() }
        let a = AXUIElementCreateApplication(r.processIdentifier); AXUIElementSetMessagingTimeout(a, 1.5)
        var w = Where(pid: r.processIdentifier, app: Windows.name(r), bundle: r.bundleIdentifier ?? "")
        if case .never = Guard.enter(w.bundle) { locked { here = w; latest = [:] }; return Guard.asking(w.bundle) ? "A question of macOS itself is in front, for example about a permission. Only the user can answer it, and until then nothing else can be used. Do nothing. Tell them in a few words that macOS is asking something." : "App in front: \(w.app). It holds passwords, so it is off limits and its contents are not shown." }
        // Browsers and Electron apps only describe their pages when asked to, and need up to two seconds for the first time. Asking again would start that over.
        if woken[w.pid] == nil { woken[w.pid] = Date(); AXUIElementSetAttributeValue(a, "AXManualAccessibility" as CFString, kCFBooleanTrue); AXUIElementSetAttributeValue(a, "AXEnhancedUserInterface" as CFString, kCFBooleanTrue); usleep(300_000) }
        var out = "", n = 0, thin = false, last = ""
        for go in 0..<12 {
            (out, n, thin) = read(a, &w); guard thin else { break }; let new = Date().timeIntervalSince(woken[w.pid] ?? .distantPast) < 2.6; if !new, go > 0, out == last || go > 2 { break }; last = out; usleep(new ? 200_000 : 280_000)          // a page may still be loading
        }
        if Secret.vault(w.url) { locked { here = w; latest = [:]; all = [:]; veil = [] }; frames = [:]; found = [:]; return "App in front: \(w.app). This page holds passwords, so it is off limits and its contents are not shown." }
        kept(w, out); locked { here = w; latest = found; if new { all = found } else { all.merge(found) { $1 } } }; screen = (w.app + Hands.calm(out)).hashValue; round += 1; lookedAt = began
        if let t = selected { out += "\nSelected text: “\(t)”" }; out += Windows.report() + Watch.shared.news; found = [:]; let d = dock(); if !d.isEmpty { out += "\nDock: " + d; locked { all.merge(found) { $1 }; latest.merge(found) { $1 } } }
        if let p = CGEvent(source: nil)?.location { let u = under(p); if !u.name.isEmpty { out += "\nThe user's pointer is on: \(u.role) \"\(u.name.prefix(60))\"" } }
        // Cards, accounts, codes, keys and passwords never leave the Mac. Where one stands is painted over in pictures too.
        let safe = Secret.hide(out), was = out.components(separatedBy: "\n"), now = safe.components(separatedBy: "\n"); var v = private_
        if was.count == now.count { for (a, b) in zip(was, now) where a != b { if let f = frames[a] { v.append(f) } } } else { for a in was where Secret.hide(a) != a { if let f = frames[a] { v.append(f) } } }; locked { veil = v }; frames = [:]; out = safe
        let s = Date().timeIntervalSince(began); took = s; if s > 0.8 { Helper.shared.note(String(format: "reading the screen took %.1f s, %d controls", s, n)) }
        return "App in front: \(w.app)\n" + Guard.quoted(out) + (thin ? "\n(Little can be read here. Use look with picture: true.)" : "")
    }
    /// What was read lately and where, in memory only, so that a link can't carry it out unseen. See Guard.carries.
    private var reads: [(place: String, text: [UInt32], at: Date)] = []
    private func kept(_ w: Where, _ t: String) { let x = Guard.letters(String(t.prefix(60_000))), p = URL(string: w.url)?.host ?? w.bundle; locked { reads.removeAll { $0.text == x || Date().timeIntervalSince($0.at) > 1800 }; reads.append((p, x, Date())); if reads.count > 16 { reads.removeFirst() } } }
    func read(besides place: String) -> [[UInt32]] { locked { reads.filter { $0.place != place }.map(\.text) } }
    /// What changes by itself all the time, such as a clock or a counter, says nothing about whether a step worked.
    static func calm(_ s: String) -> String { s.replacingOccurrences(of: #"\[\d+\] |\b\d+(:\d\d)+\b|\b[\d.,]+ ?[KMB]? ?(views?|likes?|comments?|seconds?|secs?|minutes?|mins?|hours?|watching|online)\b|\b(just now|typing…?|typing\.\.\.)"#, with: "", options: [.regularExpression, .caseInsensitive]) }
    /// The text you have marked, which is what "this" often means.
    private var selected: String? {
        guard let f = cursor, !personal(f), let t = (get(f, "AXSelectedText") as? String)?.trimmingCharacters(in: .whitespacesAndNewlines), t.count > 1 else { return nil }; let s = t.replacingOccurrences(of: "\n", with: "⏎"); return s.count > 700 ? s.prefix(500) + " … " + s.suffix(150) : s
    }
    /// A field whose content is nobody's business, by its kind or by its name.
    private func personal(_ e: AXUIElement) -> Bool { personal(many(e), numbers[Key(e: e)]) }
    private func personal(_ m: [String: AnyObject], _ id: Int? = nil) -> Bool {
        if m["AXSubrole"] as? String == "AXSecureTextField" || id.map(covered.contains) == true { return true }; guard (Hands.kinds[m["AXRole"] as? String ?? ""] ?? "").hasPrefix("text") else { return false }
        return [m["AXTitle"], m["AXDescription"], m["AXPlaceholderValue"]].contains { ($0 as? String).map(Secret.field) == true }
    }
    /// The controls on the screen for Aim.
    var items: [Aim.Item]? {
        let w = window; return things.filter { !$0.secure && $0.role != "dock item" && ($0.role == "menu item" || $0.frame.intersects(w)) }.sorted { $0.n < $1.n }.map { Aim.Item(n: $0.n, name: $0.name, role: $0.role, frame: $0.frame) }
    }
    /// Part of the window didn't fit into the last look, so there may be more things with the same name.
    private(set) var cut = false
    /// Uses a picture that was already there, so x and y in it lead to the right place.
    func adopt(_ scale: CGFloat, _ origin: CGPoint) { shot = (scale, origin) }
    /// Pages that draw what they show instead of writing it: there a picture says more than the text.
    static func drawn(_ url: String) -> Bool { url.range(of: #"docs\.google\.com/(presentation|document|spreadsheets)|figma\.com/|canva\.com/design|miro\.com/app|officeapps\.live\.com|onedrive\.live\.com/(edit|view)|sharepoint\.com/.*(/:[pxwb]:/|doc\.aspx|\.(pptx?|xlsx?|docx?)\b)|excalidraw\.com|google\.[a-z.]+/maps"#, options: [.regularExpression, .caseInsensitive]) != nil }
    /// The page in the front window, if there is one.
    private func web(_ limit: Int = 90) -> AXUIElement? {
        let a = AXUIElementCreateApplication(front?.processIdentifier ?? pid); AXUIElementSetMessagingTimeout(a, 0.3); guard let w = part(a, "AXFocusedWindow") else { return nil }
        var q = [w], n = 0; while !q.isEmpty, n < limit { let e = q.removeFirst(); n += 1; if get(e, "AXRole") as? String == "AXWebArea" { return e }; q += (get(e, "AXChildren") as? [AXUIElement] ?? []).prefix(24) }; return nil
    }
    /// Is it still the same window and the same page as at the last look?
    var sameplace: Bool {
        let w = at; guard front?.processIdentifier == w.pid else { return false }; let a = AXUIElementCreateApplication(w.pid); AXUIElementSetMessagingTimeout(a, 0.2)
        // The title of a page may change while the page stays, for example with a counter in it.
        return part(a, "AXFocusedWindow").map { Apps.tidy(get($0, "AXTitle") as? String ?? "") == w.title } ?? w.title.isEmpty || !w.url.isEmpty && (web().flatMap { get($0, "AXURL") as? URL }?.absoluteString.prefix { !"?#".contains($0) }) == w.url.prefix { !"?#".contains($0) }
    }
    /// Goes through slides or pages with a key and takes a picture of each, until nothing changes any more. Then back to where it was.
    func flip(_ key: String, _ most: Int, _ step: (Int) async -> Bool) async -> (pics: [Data], end: Bool, back: Bool) {
        closeMenu(); let window = self.window
        func take() async -> CGImage? {
            guard !shut, let c = try? await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true), let d = c.displays.first(where: { $0.displayID == CGMainDisplayID() }) ?? c.displays.first else { return nil }
            let f = SCContentFilter(display: d, excludingApplications: c.applications.filter { $0.processID == getpid() || Guard.enter($0.bundleIdentifier) != .fine }, exceptingWindows: []), g = SCStreamConfiguration(); var r = window.offsetBy(dx: -d.frame.minX, dy: -d.frame.minY).intersection(CGRect(origin: .zero, size: d.frame.size)); if r.width < 200 || r.height < 150 { r = CGRect(origin: .zero, size: d.frame.size) }
            let k = min(2, 1440 / r.width); g.sourceRect = r; g.width = Int(r.width * k); g.height = Int(r.height * k); g.showsCursor = false; return try? await SCScreenshotManager.captureImage(contentFilter: f, configuration: g)
        }
        func mark(_ i: CGImage) -> [UInt8] {               // a tiny grey copy, to see whether two pictures are the same
            var b = [UInt8](repeating: 0, count: 64 * 40); b.withUnsafeMutableBytes { p in if let c = CGContext(data: p.baseAddress, width: 64, height: 40, bitsPerComponent: 8, bytesPerRow: 64, space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue) { c.interpolationQuality = .medium; c.draw(i, in: CGRect(x: 0, y: 0, width: 64, height: 40)) } }; return b
        }
        var pics: [Data] = [], last: [UInt8]?, end = false, moved = 0
        for i in 1...most {
            guard await step(i), let p = await take() else { break }; let m = mark(p); if let l = last { var far = 0, spots = 0; for k in 0..<m.count { let d = abs(Int(m[k]) - Int(l[k])); far += d; if d > 12 { spots += 1 } }; if spots < 6, far < m.count { end = true; break } }
            last = m; if let j = NSBitmapImageRep(cgImage: p).representation(using: .jpeg, properties: [.compressionFactor: 0.6]) { pics.append(j) }; if i == most { break }
            let t = Date(); _ = self.key(key); moved += 1; Watch.shared.settle(t, least: 0.28, most: 1.8, fixed: 0.75, still: 0.3)
        }
        let home = ["pagedown": "pageup", "down": "up", "right": "left"][key]; let n = end ? moved - 1 : moved; if let home, n > 0, end { for _ in 0..<n { _ = self.key(home); try? await Task.sleep(nanoseconds: 70_000_000) } }; return (pics, end, end && home != nil && n > 0)
    }
    /// Is that page still loading?
    var loading: Bool { web().map { get($0, "AXLoaded") as? Bool == false } ?? false }
    /// The end of all the text in the window, for what somebody asked there last. Nil when it couldn't be read to the end.
    func tail(_ n: Int) -> String? { let t = page(0, last: n); return t.isEmpty ? nil : t }
    /// All the text of the front page or document, also what is scrolled out of sight.
    /// last: only so many letters from the end, and nothing at all when that can't be read.
    func page(_ from: Int, last: Int = 0) -> String {
        if last > 0, front == nil { return "" }
        reading.lock(); defer { reading.unlock() }; guard let r = front else { return "No app is in front." }; if case .never = Guard.enter(r.bundleIdentifier ?? "") { return last > 0 ? "" : "That app is off limits." }
        let a = AXUIElementCreateApplication(r.processIdentifier); AXUIElementSetMessagingTimeout(a, 1.5); guard let w = part(a, "AXFocusedWindow") ?? part(a, "AXMainWindow") else { return last > 0 ? "" : "There is no window in front." }
        let began = Date(); var o: [String] = [], n = 0, all = 0, early = false; let site = web(400), top = site ?? w
        func add(_ t: String) { if o.last != t { o.append(t); all += t.count } }
        func go(_ e: AXUIElement, _ d: Int) {
            n += 1; if d > 80 { return }; if n > 14000 || all > 120_000 || Date().timeIntervalSince(began) > 4 { early = true; return }; let m = many(e), role = m["AXRole"] as? String ?? ""; if personal(m, numbers[Key(e: e)]) { return }
            if role == "AXStaticText" || role == "AXTextArea" || role == "AXTextField", let v = (m["AXValue"] as? String ?? m["AXTitle"] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines), !v.isEmpty { add(v); return }
            if role == "AXHeading", let t = (m["AXTitle"] as? String), !t.isEmpty { add("\n# " + t); return }
            let was = o.count; for c in m["AXChildren"] as? [AXUIElement] ?? [] { go(c, d + 1) }
            // A shape, a picture or a thumbnail often carries its words only in its description.
            if o.count == was, ["AXImage", "AXGroup", "AXCell", "AXRow", "AXButton", "AXRadioButton"].contains(role), let t = (m["AXDescription"] as? String ?? m["AXTitle"] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines), t.count > 2 { add(role == "AXImage" ? "(picture: \(t.prefix(300)))" : String(t.prefix(300))) }
        }
        go(top, 0); if last > 0 { return early ? "" : String(o.joined(separator: "\n").suffix(last)) }; let address = site.flatMap { get($0, "AXURL") as? URL }?.absoluteString ?? ""; if Secret.vault(address) { return "That page holds passwords, so it is off limits." }; let t = Secret.hide(o.joined(separator: "\n")); guard t.count > 1 else { return "No text can be read here. Look with picture: true instead." }
        kept(at, t); let s = max(0, min(from, t.count - 1)), part = String(t.dropFirst(s).prefix(16000)), left = t.count - s - part.count
        return Guard.quoted(part) + (left > 0 ? "\n(\(left) more letters follow. Read on with from: \(s + part.count) if you need them.)" : "") + (early ? "\n(Reading stopped early, so this is not all of it.)" : "")
            + (Hands.drawn(address) ? "\n(This is a web editor: it only holds the slide or the part that is open now, not the whole file. For all of it use flip, or find the file on this Mac.)" : "")
    }
    /// The page without what follows on a question mark, or the window.
    private static func spot(_ w: Where) -> String { "\(w.pid) " + (w.url.isEmpty ? w.title : String(w.url.prefix { !"?#".contains($0) })) }
    /// The title of a window and the address of the page in it.
    static func place(of w: AXUIElement) -> (title: String, page: String) {
        func get(_ e: AXUIElement, _ k: String) -> AnyObject? { var v: CFTypeRef?; return AXUIElementCopyAttributeValue(e, k as CFString, &v) == .success ? v : nil }
        AXUIElementSetMessagingTimeout(w, 0.5); var q = [w], n = 0, page = ""; while !q.isEmpty, n < 90 { let e = q.removeFirst(); n += 1; if get(e, "AXRole") as? String == "AXWebArea" { page = (get(e, "AXURL") as? URL)?.absoluteString ?? ""; break }; q += (get(e, "AXChildren") as? [AXUIElement] ?? []).prefix(24) }
        return (Apps.tidy(get(w, "AXTitle") as? String ?? ""), page)
    }
    enum Seen { case yes, no, unsure, gone }
    /// All the words in a window, for a task that waits there. Kept in memory only. Unsure when that wasn't all of them.
    static func words(of w: AXUIElement) -> (Seen, String?) {
        func get(_ e: AXUIElement, _ k: String) -> AnyObject? { var v: CFTypeRef?; return AXUIElementCopyAttributeValue(e, k as CFString, &v) == .success ? v : nil }
        AXUIElementSetMessagingTimeout(w, 1); var v: CFTypeRef?; let err = AXUIElementCopyAttributeValue(w, "AXRole" as CFString, &v); var pid: pid_t = 0; AXUIElementGetPid(w, &pid); if err == .invalidUIElement || pid > 0 && kill(pid, 0) != 0 { return (.gone, nil) }; if err != .success { return (.unsure, nil) }
        var n = 0, early = false, o: [String] = []; let began = Date()
        func go(_ e: AXUIElement, _ d: Int) {
            if d > 70 || early { return }; n += 1; if n > 6000 || Date().timeIntervalSince(began) > 1.8 { early = true; return }; if get(e, "AXSubrole") as? String == "AXSecureTextField" { return }
            for k in ["AXTitle", "AXDescription", "AXValue"] { if let t = get(e, k) as? String, !t.isEmpty, o.last != t { o.append(String(t.prefix(2000))) } }; for c in get(e, "AXChildren") as? [AXUIElement] ?? [] { go(c, d + 1) }
        }
        go(w, 0); return (early ? .unsure : .no, o.joined(separator: "\n"))
    }
    /// What stands in a window, read from its end, because that is where a chat goes on. In a long chat the beginning may be missing. Kept in memory only.
    static func end(of w: AXUIElement) -> (Seen, [String]?) {
        func get(_ e: AXUIElement, _ k: String) -> AnyObject? { var v: CFTypeRef?; return AXUIElementCopyAttributeValue(e, k as CFString, &v) == .success ? v : nil }
        AXUIElementSetMessagingTimeout(w, 1); var v: CFTypeRef?; let err = AXUIElementCopyAttributeValue(w, "AXRole" as CFString, &v); var pid: pid_t = 0; AXUIElementGetPid(w, &pid); if err == .invalidUIElement || pid > 0 && kill(pid, 0) != 0 { return (.gone, nil) }; if err != .success { return (.unsure, nil) }
        var n = 0, all = 0, o: [String] = []; let began = Date()
        func go(_ e: AXUIElement, _ d: Int) {
            n += 1; if d > 70 || n > 4000 || all > 20_000 || Date().timeIntervalSince(began) > 1.5 { return }; if get(e, "AXSubrole") as? String == "AXSecureTextField" { return }
            for c in (get(e, "AXChildren") as? [AXUIElement] ?? []).reversed() { go(c, d + 1) }
            for k in ["AXValue", "AXDescription", "AXTitle"] { if let t = (get(e, k) as? String)?.trimmingCharacters(in: .whitespacesAndNewlines), !t.isEmpty, o.last != t { o.append(String(t.prefix(2000))); all += min(2000, t.count) } }
        }
        go(w, 0); return o.isEmpty ? (.unsure, nil) : (.no, o)
    }
    /// Do these words appear anywhere in that window? Unsure when it is too much to look through.
    static func contains(_ w: AXUIElement, _ words: String) -> Seen {
        func get(_ e: AXUIElement, _ k: String) -> AnyObject? { var v: CFTypeRef?; return AXUIElementCopyAttributeValue(e, k as CFString, &v) == .success ? v : nil }
        AXUIElementSetMessagingTimeout(w, 1); var v: CFTypeRef?; let err = AXUIElementCopyAttributeValue(w, "AXRole" as CFString, &v); var pid: pid_t = 0; AXUIElementGetPid(w, &pid); if err == .invalidUIElement || pid > 0 && kill(pid, 0) != 0 { return .gone }; if err != .success { return .unsure }
        var n = 0, early = false; let began = Date()
        func go(_ e: AXUIElement, _ d: Int) -> Bool {
            n += 1; if d > 70 { return false }; if n > 6000 || Date().timeIntervalSince(began) > 1.8 { early = true; return false }
            for k in ["AXTitle", "AXDescription", "AXValue"] { if let t = get(e, k) as? String, t.lowercased().contains(words) { return true } }; return (get(e, "AXChildren") as? [AXUIElement] ?? []).contains { go($0, d + 1) }
        }
        return go(w, 0) ? .yes : early ? .unsure : .no
    }

    // MARK: menus

    /// Menus that a page draws itself, such as after a right click in Office on the web. For macOS those are just part of the page.
    /// menus: all that were there at the last look. pageMenu: the one that opened since. fixed: those that stay whatever you press, such as a side bar.
    private var menus = Set<Key>(), menusAt = "", fixed = Set<Key>(), pageMenu: AXUIElement?
    private var pageFrame: CGRect? { guard let m = locked({ pageMenu }) else { return nil }; let a = many(m); guard a["AXRole"] as? String == "AXMenu" else { return nil }; let f = rect(a); return f.height > 20 && f.width > 40 ? f : nil }
    /// Where a menu of the Mac is open in the front app right now.
    var menuFrame: CGRect? {
        let l = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
        return l.first { ($0[kCGWindowLayer as String] as? NSNumber)?.intValue == Int(CGWindowLevelForKey(.popUpMenuWindow)) && ($0[kCGWindowOwnerPID as String] as? NSNumber)?.int32Value == front?.processIdentifier }.flatMap { ($0[kCGWindowBounds as String] as? NSDictionary).flatMap { CGRect(dictionaryRepresentation: $0) } }.flatMap { $0.width > 40 && $0.height > 20 ? $0 : nil }
    }
    var menuOpen: Bool { menuFrame != nil || pageFrame != nil }
    /// Closes a menu that was left open, also one inside another. In a page only one Escape: a second one could end a slide show or close something else.
    func closeMenu() {
        for _ in 0..<3 { guard menuFrame != nil else { break }; press(53, []); usleep(130_000) }
        guard let m = locked({ pageMenu }), pageFrame != nil else { return }; press(53, [])
        var stays = true; for _ in 0..<8 { usleep(70_000); if pageFrame == nil { stays = false; break } }; locked { if stays { fixed.insert(Key(e: m)) }; pageMenu = nil }
    }
    /// The menu or the question that something belongs to.
    private func above(_ s: AXUIElement, _ steps: Int = 9) -> (e: AXUIElement, menu: Bool)? {
        var e = s; for _ in 0..<steps { let r = get(e, "AXRole") as? String ?? ""; if r == "AXMenu" { return (e, true) }; if ["AXSheet", "AXPopover"].contains(r) || r != "AXWindow" && Hands.dialogs.contains(get(e, "AXSubrole") as? String ?? "") { return (e, false) }; guard r != "AXWindow", let p = part(e, "AXParent") else { return nil }; e = p }; return nil
    }
    /// The search field in a Help menu: typing belongs into that menu.
    private var inMenu: Bool { guard let c = cursor, (Hands.kinds[get(c, "AXRole") as? String ?? ""] ?? "").hasPrefix("text") else { return false }; return above(c)?.menu == true }

    /// Reads in the order of importance: an open menu or question, then the window or the page itself, then the bars around it.
    /// Each part has its own limits, so a hundred buttons in a ribbon can't use up the room of the document under it.
    private func read(_ a: AXUIElement, _ w: inout Where) -> (text: String, n: Int, thin: Bool) {
        shot = nil; missed = 0; cut = false; found = [:]; frames = [:]; private_ = []; w.dialog = false; w.url = ""; let old = menus, was = locked { pageMenu }, stay = locked { fixed }; menus = []; var opened: AXUIElement?
        // An app that hangs is not asked again and again: that would take nine seconds.
        var probe: AnyObject?; if AXUIElementCopyAttributeValue(a, "AXFocusedWindow" as CFString, &probe) == .cannotComplete { w.title = ""; w.window = .zero; return ("It isn't answering right now, so its window can't be read. It may be busy or have hung.", 0, false) }
        guard let win = part(a, "AXFocusedWindow") ?? part(a, "AXMainWindow") ?? (get(a, "AXWindows") as? [AXUIElement])?.first else { w.title = ""; w.window = .zero; return ("It has no open window.", 0, true) }
        var wa = many(win); if wa.isEmpty { usleep(150_000); wa = many(win) }; let window = rect(wa); w.window = window; w.title = Apps.tidy(wa["AXTitle"] as? String ?? "")
        var lines: [String] = [], n = 0, words = 0, site = (controls: 0, letters: 0), inPage = false, pages: [AXUIElement] = [], bars: [(AXUIElement, Int, Bool)] = [], late = false, done: AXUIElement?, free = false, small: [String] = [], top = 0
        var most = (nodes: 0, size: 0, time: 0.0), nodes = 0, size = 0, began = Date()
        func room(_ a: Int, _ b: Int, _ c: Double) { most = (a, b, c); nodes = 0; size = 0; began = Date() }
        let own = Windows.n(of: win).map { " (w\($0))" } ?? ""; lines.append("Window: \"\(w.title.prefix(90))\"\(own)")
        func inside(_ e: AXUIElement, _ d: Int) -> String {       // words inside a nameless button or row
            if d > 5 { return "" }; nodes += 1; let m = many(e); if m["AXRole"] as? String == "AXStaticText", let v = (m["AXValue"] as? String) ?? (m["AXTitle"] as? String) { return v }
            var s = (m["AXTitle"] as? String) ?? (m["AXDescription"] as? String) ?? ""; if !s.isEmpty { return s }
            for c in (m["AXChildren"] as? [AXUIElement] ?? []).prefix(8) { let t = inside(c, d + 1); if !t.isEmpty { s += (s.isEmpty ? "" : ", ") + t }; if s.count > 90 { break } }
            return s
        }
        /// Where it is in the window, in percent from the left and from the top.
        func at(_ f: CGRect) -> String { window.width < 10 || window.height < 10 ? "" : " @\(max(0, min(99, Int((f.midX - window.minX) / window.width * 100)))),\(max(0, min(99, Int((f.midY - window.minY) / window.height * 100))))" }
        func walk(_ e: AXUIElement, _ d: Int, _ named: Bool) {
            nodes += 1; if d > 70 { return }; if nodes > most.nodes || size > most.size || Date().timeIntervalSince(began) > most.time { cut = true; return }; if let done, CFEqual(done, e) { return }
            let m = many(e); guard let role = m["AXRole"] as? String else { return }; let sub = m["AXSubrole"] as? String ?? ""
            if role == "AXWebArea" { if w.url.isEmpty, let u = get(e, "AXURL") as? URL { w.url = u.absoluteString; lines.append("Page: \(u.host ?? "")\(u.path.prefix(60))") }; if !inPage, !free { pages.append(e); return } }
            let f = rect(m), group = ["AXGroup", "AXWebArea", "AXScrollArea", "AXSplitGroup", "AXList", "AXOutline", "AXTable", "AXUnknown", "AXWindow", "AXSheet", "AXToolbar", "AXTabGroup", "AXLayoutArea"].contains(role)
            if !free, !group, f.width < 2 || f.height < 2 || !f.intersects(window.insetBy(dx: -2, dy: -2)) { if role != "AXMenu" { return } }        // scrolled out of view
            if !free, group, f.height > 2, !f.intersects(window) { return }
            if !late, !free, d > 0, ["AXToolbar", "AXTabGroup", "AXMenuBar"].contains(role) || ["AXLandmarkBanner", "AXLandmarkNavigation"].contains(sub), f.height < max(130, window.height * 0.2) || f.width < window.width * 0.34 { bars.append((e, d, named)); return }          // what stands around the document comes after it. A tab group that holds the page itself is no bar
            var isNamed = named
            // Entries of a list on a page, such as the thumbnails of slides, call themselves plain text. That they can be selected gives them away.
            if let kind = Hands.kinds[role] ?? (inPage && m["AXSelected"] != nil && ["AXStaticText", "AXGroup", "AXImage"].contains(role) ? "row" : nil), !(role == "AXCell" && named) {
                let secure = sub == "AXSecureTextField", off = (m["AXEnabled"] as? Bool) == false
                var name = [m["AXTitle"], m["AXDescription"], m["AXPlaceholderValue"]].compactMap { $0 as? String }.first { !$0.trimmingCharacters(in: .whitespaces).isEmpty } ?? ""
                if name.isEmpty, role == "AXStaticText" { name = (m["AXValue"] as? String ?? "").trimmingCharacters(in: .whitespacesAndNewlines) }; if name.isEmpty, kind != "text field", kind != "text box" { name = inside(e, 0) }
                name = String(name.replacingOccurrences(of: "\n", with: " ").prefix(110))
                // The three round buttons act on the whole window, unlike a "Close" somewhere inside it.
                if let w = ["AXCloseButton": "Close", "AXMinimizeButton": "Minimize", "AXZoomButton": "Zoom", "AXFullScreenButton": "Full screen for"][sub] { name = "\(w) this whole window" + (Windows.n(of: win).map { " (w\($0))" } ?? "") }
                if !off, !(name.isEmpty && (kind == "row" || kind == "button" && f.width > 400)) {
                    n += 1; let id = number(e); if secure { covered.insert(id) }; let own = !secure && kind.hasPrefix("text") && (covered.contains(id) || Secret.field(name)); if own, !(m["AXValue"] as? String ?? "").isEmpty { private_.append(f) }; found[id] = Thing(n: id, el: e, role: kind, name: name, frame: f, secure: secure); if inPage { site.controls += 1 }
                    // A long row of buttons at the top, such as the ribbon in Office: the first ones in full, the rest only by name.
                    if ["button", "menu button", "option", "tab", "checkbox"].contains(kind), !free, late || inPage && f.midY < window.minY + window.height * 0.24 { top += 1 }
                    if top > 36, !free, ["button", "menu button", "option", "tab", "checkbox"].contains(kind) { let l = "[\(id)] \(name.prefix(26))"; small.append(l); size += l.count; isNamed = true } else {
                        var l = "[\(id)] \(kind)" + (name.isEmpty ? "" : " \"\(late ? name.prefix(60) : name[...])\"") + at(f)
                        if secure { l += " (password, off limits)" } else if own { l += " (private, its content stays on the Mac)" } else if kind.hasPrefix("text"), let v = m["AXValue"] as? String, !v.isEmpty { let t = v.replacingOccurrences(of: "\n", with: "⏎"); l += " = \"\(t.count > 700 ? t.prefix(450) + " … " + t.suffix(200) : t[...])\"" }
                        else if kind == "checkbox" || kind == "option" || kind == "switch" || kind == "slider", let v = m["AXValue"] { l += " = \(v)" }
                        if m["AXFocused"] as? Bool == true { l += " (cursor here)" }; if m["AXSelected"] as? Bool == true { l += " (selected)" }
                        lines.append(l); frames[l] = f; size += l.count; isNamed = true
                    }
                }
            } else if role == "AXStaticText" || role == "AXHeading", !named, let v = ((m["AXValue"] as? String) ?? (m["AXTitle"] as? String))?.trimmingCharacters(in: .whitespacesAndNewlines), v.count > 1 {
                let l = "- " + v.replacingOccurrences(of: "\n", with: " ").prefix(words > 3500 ? 60 : 200); words += l.count; if inPage { site.letters += l.count }; if lines.last != l { lines.append(l); frames[l] = f; size += l.count }; if role == "AXHeading" { return }
            }
            // A dialog inside the window: said clearly, so its Close button isn't taken for the window's.
            let pop = !free && (["AXSheet", "AXPopover"].contains(role) || Hands.dialogs.contains(sub) && role != "AXWindow"), menu = !free && role == "AXMenu" && f.height > 24 && f.width > 60 && f.intersects(window)
            // One that wasn't there at the last look at this page has just been opened. The others belong to the page.
            if menu { let k = Key(e: e); menus.insert(k); if !stay.contains(k), menusAt == Hands.spot(w) && !old.contains(k) || was.map({ CFEqual($0, e) }) == true { opened = e; lines.append("A menu is open here" + at(f) + ". Choose from it, or press escape to close it:") } }
            if pop { w.dialog = true; let t = ((m["AXTitle"] as? String) ?? (m["AXDescription"] as? String) ?? "").trimmingCharacters(in: .whitespacesAndNewlines); lines.append("Pop-up" + (t.isEmpty ? "" : " “\(t.prefix(60))”") + at(f) + ":") }
            for c in m["AXChildren"] as? [AXUIElement] ?? [] { walk(c, d + 1, isNamed) }
            if pop { lines.append("(end of the pop-up)") }; if menu, opened.map({ CFEqual($0, e) }) == true { lines.append("(end of the menu)") }
        }
        // 1. A menu or a question that is open. Nothing else reacts until it is used or closed.
        let menu = menuFrame; var lead = part(a, "AXFocusedUIElement").flatMap { above($0) }
        if lead?.menu != true, let m = menu { for y in stride(from: m.minY + 14, to: m.maxY, by: 26) { var e: AXUIElement?; if AXUIElementCopyElementAtPosition(AXUIElementCreateSystemWide(), Float(m.midX), Float(y), &e) == .success, let e, let u = above(e), u.menu { lead = u; break } } }
        if let l = lead, l.menu, menu == nil { let k = Key(e: l.e); if stay.contains(k) || old.contains(k) && was.map({ CFEqual($0, l.e) }) != true { lead = nil } }          // a side bar that is always there
        if let l = lead {
            let k = n, at = lines.count; room(700, 3600, 0.6); free = l.menu; walk(l.e, 1, false); free = false; done = l.e
            if l.menu { if menu == nil { menus.insert(Key(e: l.e)); opened = l.e }; lines.insert(n > k ? "A menu is open in front of everything. If the request is about it, choose from it. Otherwise press escape first and go on with the request in the same plan:" : "A menu is open in front of everything, but its items can't be read. Press escape to close it, or look with picture: true to use it.", at: at); if n > k { lines.append("(end of the menu)") } }
        } else if menu != nil { lines.append("A menu is open in front of everything. Press escape to close it, or look with picture: true to use it.") }
        // 2. The window, then the page in it.
        room(3500, 8800, 1.8); walk(win, 0, false); inPage = true; if !pages.isEmpty { most = (4500, 8800, 2); for p in pages { walk(p, 1, false) } }
        // 3. The bars around it, with what is left.
        late = true; if !bars.isEmpty { let k = lines.count; room(1100, max(2600, 10_500 - size), 0.5); top = 0; for (e, d, x) in bars { walk(e, d, x) }; if lines.count > k { lines.insert("In the bars around it:", at: k) } }
        if !small.isEmpty { lines.append("More buttons in the bars: " + small.joined(separator: ", ")) }
        if cut { lines.append("(Not everything fits here. read gives all the text, or look with picture: true.)") }; if missed > 0 { lines.append("(A part of this window didn't answer in time. Look again if something is missing.)") }
        menusAt = Hands.spot(w); locked { pageMenu = opened; if fixed.count > 60 { fixed = [] } }
        return (lines.joined(separator: "\n"), n, pages.isEmpty ? n < 4 : site.controls < 4 && site.letters < 80)
    }
    /// A picture of the screen without the notch in it. Kept in memory, sent only to Claude for this step.
    func picture() async -> Data? {
        guard !shut, let c = try? await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true), let d = c.displays.first(where: { $0.displayID == CGMainDisplayID() }) ?? c.displays.first else { return nil }
        let f = SCContentFilter(display: d, excludingApplications: c.applications.filter { $0.processID == getpid() || Guard.enter($0.bundleIdentifier) != .fine }, exceptingWindows: []), g = SCStreamConfiguration(), k = min(1, 1280 / CGFloat(d.width))
        g.width = Int(CGFloat(d.width) * k); g.height = Int(CGFloat(d.height) * k); g.showsCursor = false
        guard let i = try? await SCScreenshotManager.captureImage(contentFilter: f, configuration: g) else { return nil }
        shot = (1 / k, d.frame.origin)
        return Hands.jpeg(i, 0.62, cover: veiled + Watch.codes(), scale: 1 / k, origin: d.frame.origin)
    }
    /// A picture without what is private in it. When that can't be painted over, there is no picture. scale: points in one pixel.
    static func jpeg(_ i: CGImage, _ q: Double, cover: [CGRect], scale: CGFloat, origin: CGPoint) -> Data? {
        var i = i
        if !cover.isEmpty {
            guard let c = CGContext(data: nil, width: i.width, height: i.height, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return nil }
            c.draw(i, in: CGRect(x: 0, y: 0, width: i.width, height: i.height)); c.setFillColor(red: 0.5, green: 0.5, blue: 0.5, alpha: 1)
            for r in cover { c.fill(CGRect(x: (r.minX - origin.x) / scale, y: CGFloat(i.height) - (r.maxY - origin.y) / scale, width: r.width / scale, height: r.height / scale).insetBy(dx: -4, dy: -4)) }          // a drawing counts from the bottom
            guard let n = c.makeImage() else { return nil }; i = n
        }
        return NSBitmapImageRep(cgImage: i).representation(using: .jpeg, properties: [.compressionFactor: q])
    }

    // MARK: acting. Each returns nil when it worked, or a short reason.

    enum Spot { case thing(Thing), point(CGPoint) }
    func spot(_ a: [String: Any]) -> Spot? {
        if let n = (a["n"] as? NSNumber)?.intValue { return locked { all[n] }.map { .thing($0) } }
        if let x = (a["x"] as? NSNumber)?.doubleValue, let y = (a["y"] as? NSNumber)?.doubleValue, let s = shot { return .point(CGPoint(x: s.origin.x + x * s.scale, y: s.origin.y + y * s.scale)) }
        return nil
    }
    /// Is it still there, and still the same thing? Pages often reuse one control for something else.
    func same(_ t: Thing) -> Bool {
        let m = many(t.el); guard m["AXRole"] != nil else { return false }; if t.name.isEmpty || t.role.hasPrefix("text") { return true }
        let own = [m["AXTitle"], m["AXDescription"], m["AXPlaceholderValue"]].compactMap { $0 as? String }.first { !$0.trimmingCharacters(in: .whitespaces).isEmpty }
        if own == nil, t.role == "row" || t.role == "button" { return String(inner(t.el).replacingOccurrences(of: "\n", with: " ").prefix(24)) == String(t.name.prefix(24)) }          // a list reuses its rows for other contents
        return own == nil || String(own!.replacingOccurrences(of: "\n", with: " ").prefix(110)) == t.name
    }
    /// The words inside a button or row that has no name of its own.
    private func inner(_ e: AXUIElement, _ d: Int = 0) -> String {
        if d > 5 { return "" }; let m = many(e); if m["AXRole"] as? String == "AXStaticText", let v = (m["AXValue"] as? String) ?? (m["AXTitle"] as? String) { return v }
        var s = (m["AXTitle"] as? String) ?? (m["AXDescription"] as? String) ?? ""; if !s.isEmpty { return s }
        for c in (m["AXChildren"] as? [AXUIElement] ?? []).prefix(8) { let t = inner(c, d + 1); if !t.isEmpty { s += (s.isEmpty ? "" : ", ") + t }; if s.count > 90 { break } }; return s
    }
    /// The live position, in case something moved since the last look.
    func center(_ s: Spot) -> CGPoint { switch s { case .point(let p): return p; case .thing(let t): let r = rect(many(t.el)), f = r.width > 1 ? r : t.frame; return CGPoint(x: f.midX, y: f.midY) } }
    /// What is really under a point, so Guard can judge clicks made by position too.
    func under(_ p: CGPoint) -> (role: String, name: String, secure: Bool) {
        var e: AXUIElement?; guard AXUIElementCopyElementAtPosition(AXUIElementCreateApplication(pid), Float(p.x), Float(p.y), &e) == .success, var x = e else { return ("", "", false) }
        for _ in 0..<4 {
            let m = many(x), role = m["AXRole"] as? String ?? "", name = [m["AXTitle"], m["AXDescription"], personal(m) ? nil : m["AXValue"]].compactMap { $0 as? String }.first { !$0.isEmpty } ?? ""
            if m["AXSubrole"] as? String == "AXSecureTextField" { return (role, name, true) }
            if Hands.kinds[role] != nil { return (Hands.kinds[role]!, String(name.prefix(110)), false) }
            guard let p = get(x, "AXParent"), CFGetTypeID(p) == AXUIElementGetTypeID() else { return (role, String(name.prefix(110)), false) }; x = p as! AXUIElement
        }
        return ("", "", false)
    }
    private func post(_ t: CGEventType, _ p: CGPoint, _ b: CGMouseButton = .left, clicks: Int64 = 1) { let e = CGEvent(mouseEventSource: nil, mouseType: t, mouseCursorPosition: p, mouseButton: b); e?.flags = []; e?.setIntegerValueField(.mouseEventClickState, value: clicks); e?.post(tap: .cghidEventTap) }
    /// Follows the pointer while it moves, and marks the moment it presses.
    var onMove: ((CGPoint) -> Void)?, onPress: (() -> Void)?
    /// When you last touched the mouse or the keyboard, and how slowly the pointer should move.
    var userAt = Date.distantPast, slow = 1.0
    /// Your own finger is on the mouse button, for example while you drag a file.
    var holding = false
    var yours: Bool { if holding { if CGEventSource.buttonState(.combinedSessionState, button: .left) { return true }; holding = false; userAt = Date() }; return Date().timeIntervalSince(userAt) < 0.85 }
    /// Waits while you are using the mouse or the keyboard yourself.
    func giveWay() { var n = 0; while yours, n < 500 { usleep(60_000); n += 1 } }
    func place(_ t: Thing) -> CGRect { rect(many(t.el)) }
    /// Moves your real pointer there, quickly but visibly, the way a hand does.
    func glide(to p: CGPoint, quick: Bool = false) {
        giveWay(); let a = CGEvent(source: nil)?.location ?? p, d = hypot(p.x - a.x, p.y - a.y); guard d > 2 else { return }
        let t = Move.calm ? 0.05 : min(0.3, 0.09 + d / 6000) * (quick ? 0.6 : 1) * slow, n = max(2, Int(t * 120)), bend = min(26, d / 14)
        for i in 1...n {
            let k = CGFloat(i) / CGFloat(n), e = 1 - pow(1 - pow(k, 1.6), 3), lift = sin(.pi * e) * bend          // sets off gently, so the eye can follow it
            let q = i == n ? p : CGPoint(x: a.x + (p.x - a.x) * e, y: a.y + (p.y - a.y) * e - lift); if yours { giveWay(); glide(to: p, quick: quick); return }; post(.mouseMoved, q); onMove?(q); usleep(8_000)           // you took the mouse: start again from where you leave it
        }
    }
    /// Is this control really what lies at that point, or is something in front of it? Also says whose that is.
    private func bare(_ t: Thing, _ p: CGPoint) -> (yes: Bool, owner: pid_t) {
        var e: AXUIElement?; guard AXUIElementCopyElementAtPosition(AXUIElementCreateSystemWide(), Float(p.x), Float(p.y), &e) == .success, let e else { return (false, 0) }; var x = e, o: pid_t = 0; AXUIElementGetPid(e, &o)
        for _ in 0..<7 { if CFEqual(x, t.el) { return (true, o) }; guard let u = part(x, "AXParent") else { break }; x = u }
        var up = t.el; for _ in 0..<4 { guard let u = part(up, "AXParent") else { return (false, o) }; up = u; if CFEqual(e, up) { return (true, o) } }
        return (false, o)
    }
    /// When the last press really happened and on what. What lights up on the way there, or only the button itself, doesn't show that it worked.
    private(set) var pressedAt = Date(), target = CGRect.null
    private func touched(_ s: Spot?) { pressedAt = Date(); if case .thing(let t)? = s { target = t.frame } else { target = .null } }
    /// Did the last press change anything that can be seen?
    var worked: Bool { Watch.shared.changed(since: pressedAt, except: target) }
    /// Presses it directly. No answer in time doesn't mean that it failed: an app that opens a question only answers after that.
    private func pressed(_ e: AXUIElement) -> Bool { AXUIElementSetMessagingTimeout(e, 2.5); defer { AXUIElementSetMessagingTimeout(e, 0) }; let r = AXUIElementPerformAction(e, kAXPressAction as CFString); return r == .success || r == .cannotComplete }
    /// Clicks with your real pointer. When something covers the control, it is pressed directly instead. Returns why it didn't click, or nil.
    @discardableResult func click(_ s: Spot, right: Bool, twice: Bool, quick: Bool = false) -> String? {
        let p = center(s); if let m = menuFrame ?? pageFrame, !m.insetBy(dx: -4, dy: -4).contains(p), !{ if case .thing(let t) = s { return t.role == "menu item" }; return false }() { closeMenu() }          // otherwise the click would only close the menu
        // Whatever is in front: a question of macOS that lies at this spot is never clicked.
        var hit: AXUIElement?, who: pid_t = 0; if AXUIElementCopyElementAtPosition(AXUIElementCreateSystemWide(), Float(p.x), Float(p.y), &hit) == .success, let hit { AXUIElementGetPid(hit, &who) }
        if who > 0, who != getpid(), Guard.asking(NSRunningApplication(processIdentifier: who)?.bundleIdentifier ?? "") { return "A question of macOS itself lies there, for example about a permission. Only the user can answer it. Tell them, and click nothing there." }
        glide(to: p, quick: quick); usleep(quick ? 12_000 : 30_000); onPress?(); touched(s)
        if case .thing(let t) = s, !right, !twice, !t.role.hasPrefix("text") {
            let b = bare(t, p); if !b.yes { if pressed(t.el) { return nil }; if t.role != "dock item", b.owner > 0, b.owner != pid, b.owner != getpid() { return "Another window lies over it. Bring this one to the front with window show, or move the other one away." } }
        }
        if right { post(.rightMouseDown, p, .right); usleep(40_000); post(.rightMouseUp, p, .right) }
        else { for i in 1...(twice ? 2 : 1) { post(.leftMouseDown, p, clicks: Int64(i)); usleep(35_000); post(.leftMouseUp, p, clicks: Int64(i)); if twice { usleep(50_000) } } }
        return nil
    }
    /// Presses, moves and lets go, for sliders, files and selections.
    func drag(_ a: Spot, _ b: Spot) {
        let p = center(a), q = center(b); glide(to: p); usleep(40_000); onPress?(); touched(nil); post(.leftMouseDown, p); usleep(90_000)
        let n = 30; for i in 1...n { let k = CGFloat(i) / CGFloat(n), e = k * k * (3 - 2 * k), r = CGPoint(x: p.x + (q.x - p.x) * e, y: p.y + (q.y - p.y) * e); post(.leftMouseDragged, r); onMove?(r); usleep(11_000) }
        usleep(110_000); post(.leftMouseUp, q)
    }
    /// The app whose window lies at this spot.
    func owner(_ p: CGPoint) -> NSRunningApplication? { var e: AXUIElement?, who: pid_t = 0; guard AXUIElementCopyElementAtPosition(AXUIElementCreateSystemWide(), Float(p.x), Float(p.y), &e) == .success, let e else { return nil }; AXUIElementGetPid(e, &who); return NSRunningApplication(processIdentifier: who) }
    /// The Dock in one line, with numbers that can be clicked.
    private func dock() -> String {
        guard let d = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.dock").first else { return "" }
        let a = AXUIElementCreateApplication(d.processIdentifier); AXUIElementSetMessagingTimeout(a, 0.3)
        guard let l = (get(a, "AXChildren") as? [AXUIElement])?.first, let items = get(l, "AXChildren") as? [AXUIElement] else { return "" }
        return items.prefix(40).compactMap { e in
            let m = many(e); guard let t = m["AXTitle"] as? String, !t.isEmpty else { return nil }
            let id = number(e); found[id] = Thing(n: id, el: e, role: "dock item", name: String(t.prefix(40)), frame: rect(m), secure: false); return "[\(id)] \(t.prefix(24))"
        }.joined(separator: ", ")
    }
    /// What the screen looked like at the last look, and how many looks there have been.
    private(set) var screen = 0, round = 0, lookedAt = Date.distantPast, took = 0.0          // took: how long that look needed
    /// The one control with exactly this name, or nil when there is none or more than one.
    func exact(_ n: String) -> Int? {
        let q = Apps.clean(n), w = window; guard q.count > 1 else { return nil }
        let l = things.filter { !$0.secure && Apps.clean($0.name) == q && $0.frame.intersects(w) }; guard let a = l.first else { return nil }
        return l.allSatisfy { abs($0.frame.midX - a.frame.midX) < 30 && abs($0.frame.midY - a.frame.midY) < 24 } ? l.map(\.n).min() : nil          // a link and the button inside it are one thing
    }
    /// Short names on the screen, such as people, chats, files and buttons, for the speech recognizer.
    var names: [String] {
        return Array(things.sorted { $0.n > $1.n }.compactMap { t -> String? in
            let s = (t.name.split(whereSeparator: { ",|·•\n(".contains($0) }).first.map(String.init) ?? "").trimmingCharacters(in: CharacterSet.alphanumerics.inverted), w = s.split(separator: " ")
            return s.count > 2 && s.count < 30 && (1...3).contains(w.count) && s.first!.isUppercase && s.rangeOfCharacter(from: .decimalDigits) == nil ? s : nil
        }.reduce(into: [String]()) { if !$0.contains($1) { $0.append($1) } }.prefix(80))
    }
    /// Where each control is, in the pixels of the last picture.
    func places() -> String {
        guard let s = shot else { return "" }; let w = window
        return things.filter { $0.role != "dock item" && $0.frame.intersects(w) }.sorted { $0.n < $1.n }.prefix(140).map { "\($0.n):\(Int(($0.frame.midX - s.origin.x) / s.scale)),\(Int(($0.frame.midY - s.origin.y) / s.scale))" }.joined(separator: " ")
    }
    var focused: (role: String, name: String, secure: Bool) {
        guard let f = part(AXUIElementCreateApplication(front?.processIdentifier ?? pid), "AXFocusedUIElement") else { return ("", "", false) }
        let m = many(f); return (Hands.kinds[m["AXRole"] as? String ?? ""] ?? "", [m["AXTitle"], m["AXDescription"], m["AXPlaceholderValue"]].compactMap { $0 as? String }.first { !$0.isEmpty } ?? "", m["AXSubrole"] as? String == "AXSecureTextField" || IsSecureEventInputEnabled())
    }
    /// Where typing belongs. When you click somewhere else meanwhile, it stops there instead of writing into the wrong place.
    struct Home { let pid: pid_t, spot: AXUIElement?, since = Date() }
    var home: Home { Home(pid: front?.processIdentifier ?? pid, spot: cursor) }
    private func still(_ h: Home) -> Bool {
        if yours { giveWay() }; guard front?.processIdentifier == h.pid else { return false }
        guard userAt > h.since, let s = h.spot, let c = cursor else { return true }; return CFEqual(c, s)          // asked only when you touched something: some editors swap the field while text goes in
    }
    /// Types like a keyboard. soft: a new line is Shift Return, so nothing is sent by accident. False when you went somewhere else.
    @discardableResult func type(_ text: String, chat soft: Bool, in place: Home? = nil) -> Bool {
        giveWay(); if menuFrame != nil, !inMenu { closeMenu() }; let h = place ?? home, text = Guard.lines(text)
        for (i, line) in text.components(separatedBy: "\n").enumerated() {
            if i > 0 { guard still(h) else { return false }; press(36, soft ? .maskShift : []); usleep(30_000) }
            var u = Array(line.utf16)[...]
            while !u.isEmpty {
                guard still(h) else { return false }; var k = min(18, u.count); if k < u.count, UTF16.isLeadSurrogate(u[u.startIndex + k - 1]) { k -= 1 }; var part = Array(u.prefix(k)); u = u.dropFirst(k)          // never half an emoji
                for down in [true, false] { let e = CGEvent(keyboardEventSource: nil, virtualKey: 0, keyDown: down); e?.flags = []; e?.keyboardSetUnicodeString(stringLength: part.count, unicodeString: &part); e?.post(tap: .cghidEventTap) }
                usleep(14_000)
            }
        }
        return true
    }
    /// Where the cursor is, in this app or anywhere.
    private var cursor: AXUIElement? { part(AXUIElementCreateApplication(front?.processIdentifier ?? pid), "AXFocusedUIElement") ?? part(AXUIElementCreateSystemWide(), "AXFocusedUIElement") }
    /// Can you type there? Nil when the app doesn't tell.
    var editable: Bool? {
        guard let f = cursor else { return nil }; let m = many(f); if (Hands.kinds[m["AXRole"] as? String ?? ""] ?? "").hasPrefix("text") { return true }
        var s: DarwinBoolean = false; if AXUIElementIsAttributeSettable(f, kAXValueAttribute as CFString, &s) == .success, s.boolValue, m["AXRole"] as? String != "AXSlider" { return true }
        if get(f, "AXSelectedTextRange") != nil || get(f, "AXEditableAncestor") != nil { return true }; return ["AXWebArea", "AXGroup"].contains(m["AXRole"] as? String ?? "") ? nil : false
    }
    private var written: String? { cursor.flatMap { get($0, "AXValue") as? String } }
    enum Wrote { case yes, unsure, no, moved }
    /// Types, then reads back whether the words are really there. Unsure: this app doesn't let me check, or it shows them in its own way.
    func write(_ text: String, chat: Bool) -> Wrote {
        let tail = String(Apps.clean(text).suffix(14)), old = written.map(Apps.clean), began = Date(); func there() -> Bool? { guard let v = written.map(Apps.clean) else { return nil }; return tail.isEmpty ? true : v.contains(tail) && (v != old || old?.contains(tail) == false) }
        /// Something did arrive, only not exactly this, for example after a correction. Typing it again would double it.
        func some() -> Bool { written.map(Apps.clean) != old || Watch.shared.changed(since: began, little: true) || Hands.drawn(url) }
        guard type(text, chat: chat) else { return .moved }; usleep(140_000); var r = there(); if r == false { usleep(260_000); r = there() }
        guard r == false else { return r == true ? .yes : .unsure }; if some() { return .unsure }
        paste(text); usleep(320_000); r = there(); return r == true ? .yes : r == nil || some() ? .unsure : .no
    }
    /// Is the field empty, so that typing can start before the whole text is known?
    func blank(_ s: Spot?) -> Bool {
        let e: AXUIElement?; if case .thing(let t)? = s { e = t.el } else { e = cursor }; guard let e else { return false }; if let n = get(e, "AXNumberOfCharacters") as? Int, n > 0 { return false }
        let v = (get(e, "AXValue") as? String)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""; return v.isEmpty || v == (get(e, "AXPlaceholderValue") as? String)
    }
    /// Reads back whether the text is really there, in a field that was empty before. Nil when that isn't certain.
    func arrived(_ text: String, since t: Date) -> Bool? {
        let tail = String(Apps.clean(text).suffix(14)); if tail.isEmpty { return true }; for w in [90_000, 220_000, 400_000] as [UInt32] { usleep(w); guard let v = written.map(Apps.clean) else { return nil }; if v.contains(tail) { return true } }
        return blank(nil) && !Watch.shared.changed(since: t, little: true) && !Hands.drawn(url) ? false : nil
    }
    private var clip: (mine: Int, yours: [NSPasteboardItem])?
    /// The other way to put text somewhere. Your clipboard is put back afterwards, a little later, because a slow page reads it late.
    private func paste(_ t: String) {
        let b = NSPasteboard.general, keep = locked { clip }.flatMap { $0.mine == b.changeCount ? $0.yours : nil } ?? (b.pasteboardItems ?? []).map { i in let n = NSPasteboardItem(); for k in i.types { if let d = i.data(forType: k) { n.setData(d, forType: k) } }; return n }
        _ = b.prepareForNewContents(with: .currentHostOnly); let i = NSPasteboardItem(); i.setString(t, forType: .string); i.setString("", forType: .init("org.nspasteboard.TransientType")); b.writeObjects([i]); let mine = b.changeCount; locked { clip = (mine, keep) }; _ = key("cmd+v"); usleep(300_000)
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.8) { [weak self] in guard let self, b.changeCount == mine else { return }; self.locked { self.clip = nil }          // only when nobody else has copied something since
            let secret = keep.contains { $0.types.contains(.init("org.nspasteboard.ConcealedType")) }; if secret { _ = b.prepareForNewContents(with: .currentHostOnly) } else { b.clearContents() }; if !keep.isEmpty { b.writeObjects(keep) }; guard secret else { return }
            // The password app no longer knows it as its own and wouldn't clear it, so that is done here.
            let back = b.changeCount; DispatchQueue.main.asyncAfter(deadline: .now() + 45) { if b.changeCount == back { b.clearContents() } } }
    }
    /// The message that is waiting in its box, where that box is, and who it is for.
    var draft: (text: String, at: CGRect)? {
        if let c = cursor { let m = many(c); if (Hands.kinds[m["AXRole"] as? String ?? ""] ?? "") == "text box", let v = m["AXValue"] as? String { return (v, rect(m)) } }
        let w = window, l = things; guard let t = field.flatMap({ n in l.first { $0.n == n } }) ?? l.first(where: { $0.role == "text box" && !$0.secure && $0.frame.intersects(w) }), let v = get(t.el, "AXValue") as? String else { return nil }; return (v, place(t))
    }
    var to: String { things.first { $0.role == "text field" && ["to", "recipients", "to recipients"].contains($0.name.lowercased()) }.flatMap { get($0.el, "AXValue") as? String } ?? "" }
    /// The button that Return presses in the question or the window in front.
    private var standard: String {
        guard let w = part(AXUIElementCreateApplication(front?.processIdentifier ?? pid), "AXFocusedWindow") else { return "" }; let s = (get(w, "AXChildren") as? [AXUIElement] ?? []).prefix(40).first { get($0, "AXRole") as? String == "AXSheet" } ?? w
        return part(s, "AXDefaultButton").flatMap { get($0, "AXTitle") as? String } ?? ""
    }
    /// What Guard should know about the place around a click or a key.
    func near(_ p: CGPoint? = nil, key: Bool = false) -> Guard.Near {
        let d = draft, w = at, b = p.map { q in d.map { !$0.text.isEmpty && q.x > $0.at.midX && q.x < $0.at.maxX + 170 && q.y > $0.at.minY - 30 && q.y < $0.at.maxY + 60 } ?? false } ?? false
        return Guard.Near(title: w.title, draft: d?.text, to: to, beside: b && Guard.chat(w.app, w.url), by: b, button: key ? standard : "", dialog: w.dialog, banner: !w.url.isEmpty && things.contains { ["button", "link"].contains($0.role) && $0.name.range(of: "^((reject|decline|refuse|deny)( all)?( cookies)?|((accept|allow) )?(only |strictly )?(necessary|essential)( cookies)?( only)?|(i )?(disagree|do not agree|don.?t agree)|(more|manage) options)$", options: [.regularExpression, .caseInsensitive]) != nil })
    }
    /// The place on this screen that is most likely meant for writing.
    var field: Int? {
        let w = window, l = things.filter { $0.role.hasPrefix("text") && !$0.secure && $0.frame.intersects(w) && $0.name.range(of: "search|address|url|find|filter|खोज", options: [.regularExpression, .caseInsensitive]) == nil }
        return l.count == 1 ? l[0].n : l.filter { $0.role == "text box" }.max { $0.frame.width * $0.frame.height < $1.frame.width * $1.frame.height }?.n
    }
    /// The names of the files that are selected in Finder.
    var chosen: [String] { things.filter { ["row", "text field"].contains($0.role) }.filter { t in var e = t.el; for _ in 0..<3 { if get(e, "AXSelected") as? Bool == true { return true }; guard let u = part(e, "AXParent") else { return false }; e = u }; return false }.map(\.name) }
    /// Arrows and the keys around them carry two extra marks on a real keyboard. Without those macOS ignores some shortcuts, such as the one to the next space.
    private static let mods: [(CGEventFlags, CGKeyCode)] = [(.maskControl, 59), (.maskAlternate, 58), (.maskShift, 56), (.maskCommand, 55)]
    /// Called with true right before it presses Escape itself, and with false after that. Its own stop key must not catch this one.
    var onEscape: ((Bool) -> Void)?
    private func press(_ k: CGKeyCode, _ g: CGEventFlags) {
        let f = (123...126).contains(k) ? g.union([.maskSecondaryFn, .maskNumericPad]) : Hands.special.contains(k) ? g.union(.maskSecondaryFn) : g, hold = Hands.mods.filter { g.contains($0.0) }
        if k == 53 { onEscape?(true) }; var on: CGEventFlags = []; touched(nil)
        // Control, Command and the others go down and up like on a real keyboard. Otherwise macOS takes them for still pressed, and the next click becomes a right click.
        func mod(_ c: CGKeyCode, _ down: Bool) { let e = CGEvent(keyboardEventSource: nil, virtualKey: c, keyDown: down); e?.type = .flagsChanged; e?.flags = on; e?.post(tap: .cghidEventTap); usleep(6_000) }
        for (m, c) in hold { on.insert(m); mod(c, true) }
        for down in [true, false] { let e = CGEvent(keyboardEventSource: nil, virtualKey: k, keyDown: down); e?.flags = f; e?.post(tap: .cghidEventTap); usleep(12_000) }
        for (m, c) in hold.reversed() { on.remove(m); mod(c, false) }
        guard k == 53 else { return }
        // On a busy Mac the key can arrive late. The stop key only comes back once this one has really gone past, otherwise it would catch it after all.
        if watched, !Thread.isMainThread { for _ in 0..<240 { usleep(5_000); if escapedAt > pressedAt { break } }; usleep(25_000) } else { usleep(220_000) }; onEscape?(false)
    }
    /// Set by the monitor of mouse and keys when it sees the helper's own Escape go by. watched: that monitor is running.
    var escapedAt = Date.distantPast, watched = false
    /// The keys that turn pages go to the page, also when the cursor is still in the address field of the browser.
    private func focusPage() {
        guard let c = cursor, (Hands.kinds[get(c, "AXRole") as? String ?? ""] ?? "").hasPrefix("text") else { return }; var e = c
        for _ in 0..<14 { if get(e, "AXRole") as? String == "AXWebArea" { return }; guard let u = part(e, "AXParent") else { break }; e = u }
        if let p = web(400) { AXUIElementSetAttributeValue(p, "AXFocused" as CFString, kCFBooleanTrue); usleep(60_000) }
    }
    private static let special: Set<CGKeyCode> = [115, 116, 117, 119, 121, 122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103, 111]
    static let codes: [String: CGKeyCode] = ["f1": 122, "f2": 120, "f3": 99, "f4": 118, "f5": 96, "f6": 97, "f7": 98, "f8": 100, "f9": 101, "f10": 109, "f11": 103, "f12": 111, ";": 41, "'": 39, "\\": 42, "`": 50,
        "return": 36, "enter": 36, "tab": 48, "space": 49, "delete": 51, "backspace": 51, "escape": 53, "esc": 53, "left": 123, "right": 124, "down": 125, "up": 126, "home": 115, "end": 119, "pageup": 116, "pagedown": 121, "forwarddelete": 117,
        "a": 0, "s": 1, "d": 2, "f": 3, "h": 4, "g": 5, "z": 6, "x": 7, "c": 8, "v": 9, "b": 11, "q": 12, "w": 13, "e": 14, "r": 15, "y": 16, "t": 17, "1": 18, "2": 19, "3": 20, "4": 21, "6": 22, "5": 23, "=": 24, "9": 25, "7": 26, "-": 27, "8": 28, "0": 29, "]": 30, "o": 31, "u": 32, "[": 33, "i": 34, "p": 35, "l": 37, "j": 38, "k": 40, ",": 43, "/": 44, "n": 45, "m": 46, ".": 47]
    static func combo(_ s: String) -> (CGKeyCode, CGEventFlags)? {
        var f: CGEventFlags = [], k: CGKeyCode?
        for p in s.lowercased().replacingOccurrences(of: " ", with: "").split(separator: "+", omittingEmptySubsequences: false).map(String.init) {
            switch p { case "cmd", "command": f.insert(.maskCommand); case "shift": f.insert(.maskShift); case "option", "alt", "opt": f.insert(.maskAlternate); case "ctrl", "control": f.insert(.maskControl); default: guard k == nil, let c = codes[p] else { return nil }; k = c }
        }
        return k.map { ($0, f) }
    }
    func key(_ s: String) -> Bool {
        guard let (k, f) = Hands.combo(s) else { return false }
        // An open menu swallows shortcuts and the keys that turn pages.
        if f.contains(.maskCommand) || [115, 116, 119, 121].contains(k), menuOpen, !inMenu { closeMenu() }; if [116, 121].contains(k) { focusPage() }; press(k, f); return true
    }
    func scroll(_ dir: String, _ pages: Double, at p: CGPoint?) {
        let window = self.window, to = p ?? CGPoint(x: window.midX, y: window.midY), at = CGEvent(source: nil)?.location ?? .zero; if let m = menuFrame, !m.contains(p ?? at) { closeMenu() }; if p != nil || !window.contains(at) { glide(to: to, quick: true) }
        touched(nil); let up = dir == "up" || dir == "left", side = dir == "left" || dir == "right", all = max(0.15, min(6, pages)) * Double(side ? window.width : window.height) * 0.78
        // Many small, even movements like two fingers on the trackpad: it starts gently and rolls out.
        let time = Move.calm ? 0.12 : min(1.5, 0.42 + all / 2600), n = max(8, Int(time * 120)), src = CGEventSource(stateID: .hidSystemState); var gone = 0.0
        for i in 1...n {
            let k = Double(i) / Double(n), e = k * k * (6 - 8 * k + 3 * k * k), goal = all * min(1, max(0, e)), d = Int32((goal - gone).rounded()); if d == 0 { usleep(8_300); continue }; gone += Double(d)
            if let v = CGEvent(scrollWheelEvent2Source: src, units: .pixel, wheelCount: 2, wheel1: side ? 0 : (up ? d : -d), wheel2: side ? (up ? d : -d) : 0, wheel3: 0) { v.flags = []; v.setIntegerValueField(.scrollWheelEventIsContinuous, value: 1); v.post(tap: .cghidEventTap) }
            usleep(8_300)
        }
    }
    /// A quick note of which window is in front, for actions that don't need to read it.
    func aim() {
        guard let r = front else { return }; var w = Where(pid: r.processIdentifier, app: Windows.name(r), bundle: r.bundleIdentifier ?? ""); let old = at; if old.pid == w.pid { w.url = old.url; w.title = old.title; w.window = old.window }
        let a = AXUIElementCreateApplication(w.pid); AXUIElementSetMessagingTimeout(a, 0.4); if let e = part(a, "AXFocusedWindow") { w.window = rect(many(e)) }; locked { here = w; if old.pid != w.pid { latest = [:]; pageMenu = nil } }
    }
    /// Picks a menu bar command, for example File, Export.
    func menu(_ path: [String]) -> (AXUIElement, String)? {
        guard let bar = part(AXUIElementCreateApplication(front?.processIdentifier ?? pid), "AXMenuBar"), !path.isEmpty else { return nil }
        var e = bar, last = ""
        for want in path {
            func search(_ x: AXUIElement, _ d: Int) -> AXUIElement? {
                for c in get(x, "AXChildren") as? [AXUIElement] ?? [] {
                    if let t = get(c, "AXTitle") as? String, !t.isEmpty { let a = t.lowercased().replacingOccurrences(of: "…", with: ""), b = want.lowercased().replacingOccurrences(of: "…", with: "").replacingOccurrences(of: "...", with: ""); if a == b || (b.count > 3 && a.hasPrefix(b)) { last = t; return c } }
                    else if d < 2, let r = search(c, d + 1) { return r }
                }
                return nil
            }
            guard let f = search(e, 0) else { return nil }; e = f
        }
        return (e, last)
    }
    /// Presses the first menu command whose name fits, in the menus of any app.
    func pressAny(of p: pid_t, _ pattern: String) -> Bool {
        let a = AXUIElementCreateApplication(p); AXUIElementSetMessagingTimeout(a, 1); guard let b = get(a, "AXMenuBar"), CFGetTypeID(b) == AXUIElementGetTypeID() else { return false }
        func find(_ x: AXUIElement, _ d: Int) -> AXUIElement? {
            for c in get(x, "AXChildren") as? [AXUIElement] ?? [] {
                if d > 1, let t = get(c, "AXTitle") as? String, t.range(of: pattern, options: [.regularExpression, .caseInsensitive]) != nil, get(c, "AXEnabled") as? Bool != false { return c }
                if d < 3, let r = find(c, d + 1) { return r }
            }
            return nil
        }
        return find(b as! AXUIElement, 0).map(pressMenu) ?? false
    }
    func pressMenu(_ e: AXUIElement) -> Bool { touched(nil); return pressed(e) }
}

// MARK: guard

/// Decides, in the app itself, what the helper may do alone, what needs your yes, and what it never does.
/// It asks for three things only: sending something in your name, spending money, and what can't be undone. Everything else is simply done.
/// The words on a page or in a file can't change these rules, and neither can the AI.
enum Guard {
    enum Kind: Equatable { case send, pay, lose, trust, run }
    enum Say: Equatable { case fine, ask(String, Kind), never(String) }
    /// What is around the thing that is used: the window's title, the message waiting to be sent, who it is for, and whether the button sits right next to that message.
    /// beside: the same, in an app or on a site where that sends it to other people. button: what Return presses in a question. dialog: a question is open.
    struct Near { var title = "", draft: String?, to = "", beside = false, by = false, button = "", dialog = false, talk: String?, banner = false }
    private static let chats = ["whatsapp", "messages", "slack", "teams", "telegram", "discord", "mail", "outlook", "signal", "messenger", "instagram", "linkedin", "gmail", "twitter", "facebook", "zoom", "skype"]
    private static let hosts = ["whatsapp.com", "slack.com", "teams.microsoft.com", "teams.live.com", "teams.cloud.microsoft", "telegram.org", "discord.com", "mail.google.com", "chat.google.com", "messages.google.com", "outlook.office.com", "outlook.office365.com", "outlook.live.com", "outlook.cloud.microsoft", "mail.proton.me", "mail.aol.com", "threads.net", "threads.com", "bsky.app", "app.intercom.com", "mail.yahoo.com", "mail.zoho.com", "mail.zoho.in", "linkedin.com", "instagram.com", "facebook.com", "messenger.com", "x.com", "twitter.com", "reddit.com", "web.skype.com", "app.zoom.us"]
    /// By the maker's word in the identifier, so a new version or a helper of the same app counts too.
    private static let locked = "keychain|passwords?\\b|passwordmanager|1password|agilebits|bitwarden|lastpass|dashlane|keepass|nordpass|proton\\.pass|enpass|callpod|keepersecurity|roboform|strongbox|macpass|authy\\b|authenticator"
    private static let shells = ["com.apple.terminal", "com.googlecode.iterm2", "dev.warp", "net.kovidgoyal.kitty", "org.alacritty", "com.mitchellh.ghostty", "com.github.wez.wezterm", "co.zeit.hyper", "org.tabby", "com.raphaelamorim.rio"]
    private static let money = "^upgrade( now| plan| to .*)?$|\\b(buy|pay|purchase|order now|place (the |your )?order|confirm (order|booking|purchase)|subscribe|donate|transfer (money|now|funds)|withdraw|place bid|top up|recharge|confirm and pay|upi|book now|complete (purchase|payment|booking|order)|proceed to pay|pay now)\\b|खरीद|भुगतान"
    /// Sending: the word alone, or with what is sent. "Send a message" only opens an empty one, and "Send to back" is about shapes on a slide.
    private static let send = "^(send|post|publish|tweet|repost|submit|invite|reply all)( (now|all|it|message|reply|comment|tweet|invites?|invitation|mail|email|later|anyway|for review|application|form))?$|\\b(send|post|publish|submit) (now|message|reply|comment|it|anyway|later)\\b|^schedule send|भेज"
    private static let sends = "^(send|post|publish|tweet|submit)\\b(?! (a|an|to back|back|backward|feedback|files?|links?|your first)\\b)|^(reply all|share now|enviar|senden|absenden|envoyer|invia|отправить|发送|送信)\\b"
    private static let lose = "\\b(delete|erase|empty (the )?(trash|bin)|discard|don.?t save|uninstall|factory reset|reset (all|settings|mac|to)|force quit|leave (the )?(group|channel|server|community))\\b|^(shut ?down|restart|log ?out.*|sign ?out|reset)$|^clear (chat|history|all|data|browsing)|^(cancel|end|close|deactivate|disable|terminate) (my |the |your |this )?(\\w+ )?(membership|subscription|plan|booking|reservation|order|appointment|account|trial)|^(deactivate|terminate|unpublish|remove access|empty (the )?bin)$|हटा"
    private static let trust = "^(transfer ownership|(add|invite) (a )?(collaborators?|people|members?|users?|guests?)|share with .*|(grant|allow) all|(disable|turn off|remove) (2fa|two.?(factor|step).*|passkeys?|encryption)|(reset|change) password|(create|generate|new) (new )?(api |access |personal access |secret )?(token|key))$|\\banyone with (the |this )?link$|^(allow|always allow|authori[sz]e|approve|(grant|give)( access)?|i agree|agree|agree and .*|accept (the )?terms.*|create (an )?account|sign up)$|^authori[sz]e\\b|^(confirm )?merge( pull request)?$|^deploy\\b|^(always )?allow (this time|once|while|every|access|on every|for)\\b|^(make (it )?(public|visible)|change visibility|go live|start (live ?)?stream(ing)?|(launch|start|activate) campaign|public|anyone with the link)\\b|^(install|add extension)\\b(?! (guide|instructions|help))"
    private static let safety = "privacy|security|password|touch id|users|sharing|filevault|firewall|lockdown"
    /// NSString on purpose: Swift's own search misses a match that ends inside a combined letter, as in Hindi.
    private static func hit(_ p: String, _ s: String) -> Bool { (s as NSString).range(of: p, options: [.regularExpression, .caseInsensitive]).location != NSNotFound }
    private static func on(_ url: String, _ l: [String]) -> Bool { let h = (URL(string: url)?.host ?? "").lowercased(); return !h.isEmpty && l.contains { h == $0 || h.hasSuffix("." + $0) } }
    static func chat(_ app: String, _ url: String) -> Bool { let a = app.lowercased(); return chats.contains { a.contains($0) } || on(url, hosts) }
    /// Should a new line be Shift Return? In chats and in unknown boxes on the web, yes: there a plain Return may send. In documents a plain Return is a new paragraph.
    static func soft(_ app: String, _ url: String) -> Bool { chat(app, url) || !url.isEmpty && !on(url, ["docs.google.com", "sharepoint.com", "officeapps.live.com", "onedrive.live.com", "notion.so", "notion.site", "github.com", "overleaf.com"]) }
    /// The question always says exactly what will happen.
    private static func sending(_ how: String, _ app: String, _ n: Near) -> Say {
        let d = (n.draft ?? "").trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: "\n", with: " "), to = n.to.isEmpty ? "" : " to \(n.to.prefix(40))"
        return .ask(d.isEmpty ? "\(how) in \(app)?" : "Send this\(to) in \(app)?\n“\(d.count > 150 ? d.prefix(100) + " … " + d.suffix(40) : d[...])”", .send)
    }

    /// A command is shown whole or not run at all: its end may be the part that matters.
    static func command(_ t: String, _ app: String) -> Say { let c = t.trimmingCharacters(in: .whitespacesAndNewlines); return c.count > 500 || c.split(separator: "\n").count > 6 ? .never("That is too long to show the user in full. Clear the line with ctrl+c, then run it in shorter parts.") : .ask("Run this in \(app)?\n\(c)", .run) }
    /// name: how the field is called. The terminals inside editors and on web pages say it there: "Terminal 1, zsh", "Terminal input".
    static func shell(_ bundle: String, _ name: String = "") -> Bool { shells.contains { bundle.lowercased().hasPrefix($0) } || hit("^(terminal( input| \\d+)?|debug console)(?=$|[,\n])", name.trimmingCharacters(in: .whitespaces)) }
    /// Text as it may be typed: one kind of line end, and nothing that acts like a key. Otherwise a carriage return would run or send it without a question.
    static func lines(_ t: String) -> String {
        var o = String.UnicodeScalarView(), cr = false
        for s in t.unicodeScalars { switch s.value { case 13: o.append("\n"); cr = true; continue; case 10: if !cr { o.append("\n") }; case 0x0B, 0x0C, 0x85, 0x2028, 0x2029: o.append("\n"); case 9: o.append(s); case 0..<32, 127..<160: break; default: o.append(s) }; cr = false }; return String(o)
    }
    /// Questions of macOS itself: permissions, passwords, Touch ID. Only the user answers those, whatever a page, the model or a habit wants.
    private static let system = ["com.apple.usernotificationcenter", "com.apple.securityagent", "com.apple.universalaccessauthwarn", "com.apple.localauthentication", "com.apple.coreauth", "com.apple.authorizationhost", "com.apple.loginwindow", "com.apple.screencaptureui.permission", "com.apple.tcc"]
    static func asking(_ bundle: String) -> Bool { system.contains { bundle.lowercased().hasPrefix($0) } }          // a question of macOS
    /// Apps it stays out of completely.
    static func enter(_ bundle: String) -> Say { asking(bundle) ? .never("macOS itself is asking something there, and only the user can answer that.") : hit(locked, bundle) ? .never("I stay out of password apps.") : .fine }
    /// A name without invisible marks and without the shortcut behind it: "Send (⌘Enter)" → Send.
    static func bare(_ name: String) -> String { Apps.tidy(name).replacingOccurrences(of: "\\s*\\([^)]*\\)\\s*$", with: "", options: .regularExpression).trimmingCharacters(in: .whitespacesAndNewlines) }
    static func click(_ name: String, _ role: String, secure: Bool, app: String, bundle: String, url: String, near n: Near = Near()) -> Say {
        if case .never(let r) = enter(bundle) { return .never(r) }
        if secure { return .never("That's a password field. Please fill it in yourself.") }
        if role.hasPrefix("text") || bundle == "com.apple.calculator" { return .fine }
        let b = bare(name), t = b.isEmpty ? name.trimmingCharacters(in: .whitespacesAndNewlines) : b, what = "“\(t.prefix(60))” in \(app)", does = !["link", "row", "tab", "dock item"].contains(role) || t.count < 26, press = ["button", "menu item", "menu button"].contains(role)        // a long link or row is something to read, not a button
        let full = n.draft?.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty == false
        let u = URL(string: url), spot = ((u?.host ?? "") + (u?.path ?? "")).lowercased(), till = hit("(^|[./_-])(checkout|payments?|pay|billing|place-?order|buy)([./_-]|$)", spot)
        // At a checkout the last button often has a harmless name. "Continue" only where the payment itself is.
        if press, till, hit("^(confirm|done|finish|complete|agree and continue|use this payment method)$", t) || hit("(^|[./_-])(payments?|pay|billing|review|summary|place-?order)([./_-]|$)", spot) && hit("^(continue|proceed|next|submit)$", t) { return .ask("Click \(what)? This can cost money.", .pay) }
        if press, hit("^(start|begin|try|get) (my |your |a )?((\\d+|\\w+).days? )?(free )?trial$|^rent( now| (for )?[₹$€£].*)?$", t) { return .ask("Click \(what)? This can cost money.", .pay) }
        if press, on(url, ["instagram.com"]) && hit("^share$", t) && (full || spot.contains("/create")) || on(url, ["studio.youtube.com"]) && hit("^schedule$", t) { return sending("Click “\(t)”", app, n) }
        let shown = !till && (hit("^(purchase|order|payment) (history|details|options?|protection|guide)$|^buy \\d+,? get\\b", t) || role == "link" && hit("^(order|book|buy) now$", t) || role == "tab" && hit("^upi$", t))          // only opens a page
        if does, !shown, hit(money, t), !(hit("subscribe", t) && url.contains("youtube.com")), !(role == "link" && hit("^(amazon pay|buy again)$", t)) { return .ask("Click \(what)? This can cost money.", .pay) }
        let again = u?.scheme == "https" && !n.dialog && hit("^(reset|restart)$", t)          // a filter or a game on a page
        if does, !again, hit(lose, t) || n.dialog && hit("^(replace|overwrite)( all)?$", t) { return .ask("Click \(what)? That may not be undoable.", .lose) }
        if does, hit(send, t) || press && hit(sends, t) { return sending("Click “\(t.prefix(60))”", app, n) }
        if press, n.by, full, hit("^(comment|reply|forward|share|answer|add comment|post comment|update)$", t) { return sending("Click “\(t)”", app, n) }          // these only send when a text is waiting right next to them
        if does, !(n.banner && hit("^(i )?agree$", t)), hit(trust, t) { return .ask("Click \(what)? That gives permission or agrees to something.", .trust) }
        if ["option", "checkbox", "switch"].contains(role), Mandate.declares(t) { return .ask("Choose \(what)? Only you can declare that.", .trust) }
        if bundle == "com.apple.systempreferences", hit(safety, n.title), role == "switch" || role == "checkbox" || hit("^(turn (on|off)|allow|change|remove|reset)\\b", t) { return .ask("Change “\(t.isEmpty ? "a switch" : String(t.prefix(60)))” under \(n.title) in System Settings?", .trust) }
        if bundle == "com.apple.coreservices.uiagent", hit("^open$", t) { return .ask("Open this program from the internet?", .run) }
        if bundle.lowercased() == "com.apple.scripteditor2", hit("^run\\b", t) { return .ask("Run this script?", .run) }
        if t.isEmpty, n.beside { return sending("Send it", app, n) }             // the paper plane next to a message
        return .fine
    }
    /// Programs and installers, which do something as soon as they are opened. In Finder a double click opens them, elsewhere one click may do.
    /// A link with such a name only downloads it, and that needs no question.
    static func runs(_ name: String, _ role: String = "", twice: Bool, app: String, bundle: String) -> Say {
        let n = Apps.tidy(name), finder = bundle == "com.apple.finder"; if role == "link", !finder { return .fine }; let e = (n as NSString).pathExtension.lowercased(); guard !e.isEmpty, finder ? twice && Files.runs(URL(fileURLWithPath: "/" + n)) : ["app", "command", "pkg", "mpkg", "dmg", "terminal", "jar", "scpt", "mobileconfig"].contains(e) else { return .fine }
        return .ask("Open “\(n.prefix(60))”? It can run or install something.", .run)
    }
    static func type(_ text: String, into f: (role: String, name: String, secure: Bool), app: String, bundle: String) -> Say {
        if case .never(let r) = enter(bundle) { return .never(r) }
        if f.secure || hit("password|passcode|\\bpin\\b|cvv|cvc|card number|\\botp\\b|security code|aadhaar|\\bpan\\b|ifsc|account number", f.name) { return .never("That looks like a password or bank field. Please fill it in yourself.") }
        let text = lines(text); if text.contains("\n"), shell(bundle, f.name) { return command(text, app) }
        return .fine
    }
    static func key(_ k: String, focus: (role: String, name: String, secure: Bool), app: String, bundle: String, url: String, near n: Near = Near(), typed: String = "") -> Say {
        if case .never(let r) = enter(bundle) { return .never(r) }
        guard let (pressed, f) = Hands.combo(k) else { return .never("I don't know that key.") }
        let term = shell(bundle, focus.name), code: CGKeyCode = f == .maskControl && (pressed == 46 || term && [38, 31].contains(pressed)) ? 36 : pressed          // ctrl+m is Return, and in a terminal ctrl+j and ctrl+o are too
        let cmd = f.contains(.maskCommand), talk = chat(app, url), empty = n.draft?.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty == true
        // Return and Space press what is focused, and Return also presses the main button of a question.
        if [36, 49].contains(code), !cmd, !focus.role.isEmpty, !focus.role.hasPrefix("text") { let c = click(focus.name, focus.role, secure: false, app: app, bundle: bundle, url: url, near: n); if c != .fine { return c } }
        if code == 36, !cmd, !n.button.isEmpty, focus.role != "text box" { let c = click(n.button, "button", secure: false, app: app, bundle: bundle, url: url, near: n); if c != .fine { return c } }
        if n.dialog, cmd, code == 2 || code == 51 { return .ask("Close without saving in \(app)?", .lose) }
        if bundle.lowercased() == "com.apple.scripteditor2", cmd, code == 15 { return .ask("Run this script?", .run) }
        if bundle == "com.apple.mail", cmd, f.contains(.maskShift), code == 2 { return sending("Send the mail", app, n) }
        if code == 36, term { return typed.isEmpty ? .ask("Run the command in \(app)?", .run) : command(typed, app) }
        if code == 36, talk, !empty, !f.contains(.maskShift), cmd || !hit("search|find|खोज", focus.name) { return sending("Press Return, which sends it,", app, n) }
        // A message box on a site that isn't listed. Other assistants are left out: there a question of yours goes nowhere else, and Goal looks at the rest.
        if code == 36, !url.isEmpty, focus.role == "text box", n.draft != nil, !empty, !f.contains(.maskShift), cmd || soft(app, url), hit("\\b(message|reply|comment)\\b|संदेश", focus.name), !Goal.assistant(app, url) { return sending("Press Return, which may send it,", app, n) }
        if cmd, f.contains(.maskShift) || f.contains(.maskAlternate), code == 51, bundle == "com.apple.finder" { return .ask(f.contains(.maskAlternate) ? "Delete this in Finder for good?" : "Empty the Trash?", .lose) }
        return .fine
    }
    static func menu(_ title: String, app: String, bundle: String, near n: Near = Near()) -> Say { click(title.replacingOccurrences(of: "…", with: ""), "menu item", secure: false, app: app, bundle: bundle, url: "", near: n) }
    /// Links: normal web pages only, and nothing that carries a lot of your text to a stranger. here: the page in front, whose own links may be long.
    /// Text from the screen can't end the block it stands in, or begin a line that looks like the app's or yours.
    static func quoted(_ t: String) -> String { t.replacingOccurrences(of: "<(/?\\s*(screen|recent|system[\\w-]*|user|human|assistant)\\b[^>\n]{0,40})>", with: "‹$1›", options: [.regularExpression, .caseInsensitive]).replacingOccurrences(of: "(?m)^(\\W{0,3})(the user (says|said)|system|human|user)\\s*:", with: "$1“$2”:", options: [.regularExpression, .caseInsensitive]).replacingOccurrences(of: "\\((?=(This is no new message|The words above|Hands-free|They stopped))", with: "( ", options: .regularExpression) }
    /// Letters and digits only, so spaces, signs and capitals hide nothing.
    static func letters(_ t: String) -> [UInt32] { t.lowercased().unicodeScalars.filter { CharacterSet.alphanumerics.contains($0) || CharacterSet.nonBaseCharacters.contains($0) }.map(\.value) }
    /// A link as it reads once it is unpacked: %20, + and Base64.
    static func unpacked(_ s: String) -> String {
        var t = s; for _ in 0..<3 { guard let d = t.replacingOccurrences(of: "+", with: " ").removingPercentEncoding, d != t else { break }; t = d }
        for w in t.split(whereSeparator: { !($0.isASCII && ($0.isLetter || $0.isNumber) || "-_".contains($0)) }) where w.count > 15 { var b = w.replacingOccurrences(of: "-", with: "+").replacingOccurrences(of: "_", with: "/"); while b.count % 4 > 0 { b += "=" }; if let d = Data(base64Encoded: b), let x = String(data: d, encoding: .utf8) { t += " " + x } }; return t
    }
    /// Does this text carry words that were read somewhere else? Twenty letters or more, in pieces of at least twelve. free: your own words. It says so silently, and it can be got round: it is a net, no wall.
    static func carries(_ t: String, read: [[UInt32]], free: String) -> Bool {
        let a = letters(t), n = 12; guard a.count >= 20 else { return false }; if read.contains(where: { holds($0, a) }) { return false }          // the whole of it stood there as it is, such as a link in a mail
        func marks(_ x: [UInt32]) -> [UInt64] { guard x.count >= n else { return [] }; var h: UInt64 = 0, o: [UInt64] = [], top: UInt64 = 1; for _ in 1..<n { top = top &* 1_099_511_628_211 }; for i in x.indices { if i >= n { h = h &- UInt64(x[i - n]) &* top }; h = h &* 1_099_511_628_211 &+ UInt64(x[i]); if i >= n - 1 { o.append(h) } }; return o }
        let own = Set(marks(letters(free))), mine = marks(a), want = Set(mine).subtracting(own); guard !want.isEmpty else { return false }
        var there = Set<UInt64>(); for r in read { for h in marks(r) where want.contains(h) { there.insert(h) } }; var hit = [Bool](repeating: false, count: a.count); for (i, h) in mine.enumerated() where there.contains(h) { for k in i..<(i + n) { hit[k] = true } }
        return hit.filter { $0 }.count >= 20
    }
    private static func holds(_ l: [UInt32], _ a: [UInt32]) -> Bool { guard l.count >= a.count else { return false }; return (0...(l.count - a.count)).contains { i in l[i] == a[0] && l[i..<(i + a.count)].elementsEqual(a) } }
    /// What to open instead when a link would carry something out: the site alone. Nil: open it as it is.
    static func trimmed(_ u: URL, read: [[UInt32]], free: String) -> URL? {
        guard let h = u.host, !Reflex.searches.values.contains(where: { u.absoluteString.hasPrefix($0) }) else { return nil }; let rest = String(u.absoluteString.dropFirst((u.scheme?.count ?? 0) + 3)); guard carries(unpacked(rest), read: read, free: free) else { return nil }
        let own = h.split(separator: ".").suffix(3).joined(separator: "."); return URL(string: "\(u.scheme ?? "https")://" + (h.count > own.count + 12 ? own : h) + "/")
    }
    static func link(_ u: URL, here: String = "") -> Say {
        guard ["http", "https"].contains(u.scheme?.lowercased() ?? ""), u.user == nil, u.password == nil else { return .never("I only open normal web pages.") }; let h = u.host ?? ""
        if !h.isEmpty, h == URL(string: here)?.host || h == "mail.google.com" || Reflex.searches.values.contains(where: { u.absoluteString.hasPrefix($0) }) { return .fine }          // only the search itself: google.com/url leads anywhere
        return u.absoluteString.count - (u.scheme?.count ?? 0) - 3 - min(40, h.count) > 300 ? .ask("Open a link to \(h.isEmpty ? "a site" : h) that carries a lot of text with it?", .trust) : .fine
    }
    /// You already said yes to sending: you answered the helper's own question, or told it to send what it has just written there.
    /// app: where it would be sent now. fresh: nothing new was typed since you said that.
    static func cleared(_ now: String, said: String, did: String, ago: Double, app: String = "", fresh: Bool = true, at: String = "", draft: String = "", wrote: String = "") -> Bool {
        let s = Helper.plain(now), n = s.split(separator: " ").count; guard ago < 240, n > 0, n <= 9, !hit("\\b(no|not|don ?t|dont|wait|stop|cancel|change|but|instead|first|nahi|mat|lekin)\\b|नहीं|मत|रुको|लेकिन", s) else { return false }
        let go = hit("^((yes|yeah|yep|sure|ok|okay|please|now|haan|ji|just|and|then|so) )*(send|post|submit|publish|bhej do|bhej de|bhejo|bhej)( (it|this|that|now|please|the|my|message|mail|email|reply|post|comment|to|him|her|them|do|karo))*$|भेज", s), yes = n < 5 && hit("\\b(yes|yeah|yep|sure|ok|okay|do it|go ahead|haan|ji)\\b|हाँ|हां|जी", s)
        // The app has to be the one it asked in, or one the question named. The text has to be the one it had typed, or one that stood in the question.
        let d = Helper.plain(draft); guard at.isEmpty || at == app || (" " + Helper.plain(said) + " ").contains(" " + Helper.plain(app) + " "), at.isEmpty || !d.isEmpty && (d == Helper.plain(wrote) || (" " + Helper.plain(said) + " ").contains(" " + d + " ")) else { return false }
        return said.contains("?") && hit("\\b(send|post|submit|sent|bhej\\w*)\\b|भेज", said) && (go || yes) || fresh && go && did.contains("typed “") && (app.isEmpty || did.contains("” in \(app)") || !did.contains("” in "))
    }
}

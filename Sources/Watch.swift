// Watch: looks at the screen along with you, only while the helper listens or works.
// It notices pop-ups, notifications and small windows that come and go, knows when a page has come to rest after a click,
// and has a picture ready at once. Pictures stay in memory for a minute at most. Password apps are never in them.
import AppKit
import ScreenCaptureKit
import VideoToolbox

final class Watch: NSObject, ObservableObject, SCStreamOutput, SCStreamDelegate {
    static let shared = Watch()
    static var on: Bool { Prefs.bool("helperWatch", true) }
    struct Event: Equatable { let at: Date, what: String; var gone = false }
    private let work = DispatchQueue(label: "blinkline.watch", qos: .userInitiated), side = DispatchQueue(label: "blinkline.watch.look", qos: .utility), lock = NSLock()          // side: for looking closer, which can be slow. The pictures must not wait for that
    private var stream: SCStream?, wanted = false, starting = false, quick = false, seen: NSObjectProtocol?
    private var frame: CVPixelBuffer?, moved = Date.distantPast, own = Date.distantPast, started = Date.distantPast
    private var scale: CGFloat = 1, screen = CGRect.zero, events: [Event] = [], stills: [(at: Date, jpg: Data)] = [], recent: [(at: Date, box: CGRect, area: CGFloat)] = []
    var running: Bool { lock.lock(); defer { lock.unlock() }; return stream != nil }

    // MARK: on and off

    func start() {
        guard Watch.on, Hands.canSee else { return }; lock.lock(); wanted = true; let go = stream == nil && !starting; if go { starting = true }; lock.unlock(); guard go else { return }
        Task.detached(priority: .userInitiated) { [self] in
            func off() { lock.lock(); starting = false; lock.unlock() }
            guard let c = try? await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true), let d = c.displays.first(where: { $0.displayID == CGMainDisplayID() }) ?? c.displays.first else { off(); return }
            let s = SCStream(filter: Watch.filter(c, d), configuration: Watch.setup(d, fast: false), delegate: self)
            guard (try? s.addStreamOutput(self, type: .screen, sampleHandlerQueue: work)) != nil, (try? await s.startCapture()) != nil else { off(); return }
            lock.lock(); starting = false; let keep = wanted; if keep { stream = s; scale = CGFloat(d.width) / CGFloat(Watch.width(d)); screen = d.frame; started = Date(); recent = [] }; lock.unlock(); if keep { work.async { self.heat = [:] }; side.async { self.known = nil } }
            if !keep { try? await s.stopCapture() } else { await MainActor.run { self.follow(); Helper.shared.note("watching the screen") } }
        }
    }
    func stop() {
        lock.lock(); wanted = false; let s = stream; stream = nil; frame = nil; stills = []; events = []; quick = false; lock.unlock()
        if let o = seen { NSWorkspace.shared.notificationCenter.removeObserver(o); seen = nil }; if let s { Task.detached { try? await s.stopCapture() } }
    }
    private static func width(_ d: SCDisplay) -> Int { min(1280, d.width) }
    private static func filter(_ c: SCShareableContent, _ d: SCDisplay) -> SCContentFilter { SCContentFilter(display: d, excludingApplications: c.applications.filter { $0.processID == getpid() || Guard.enter($0.bundleIdentifier) != .fine }, exceptingWindows: []) }
    private static func setup(_ d: SCDisplay, fast: Bool) -> SCStreamConfiguration {
        let g = SCStreamConfiguration(); g.width = width(d); g.height = Int(Double(d.height) * Double(g.width) / Double(d.width)); g.minimumFrameInterval = CMTime(value: 1, timescale: fast ? 15 : 4)
        g.showsCursor = false; g.queueDepth = 3; g.pixelFormat = kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange; return g
    }
    /// A password app that opens while it watches is taken out of the picture at once.
    private func follow() {
        guard seen == nil else { return }
        seen = NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didLaunchApplicationNotification, object: nil, queue: .main) { [weak self] n in
            guard let self, let r = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication, Guard.enter(r.bundleIdentifier ?? "") != .fine else { return }
            self.lock.lock(); self.frame = nil; let s = self.stream; self.lock.unlock(); guard let s else { return }
            Task.detached { for w in [0.0, 0.7, 2.5] { try? await Task.sleep(nanoseconds: UInt64(w * 1e9)); if let c = try? await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: false), let d = c.displays.first(where: { $0.displayID == CGMainDisplayID() }) { try? await s.updateContentFilter(Watch.filter(c, d)) } } }
        }
    }
    /// Looks more often while the helper works, so it notices sooner that something has settled.
    func hurry(_ fast: Bool) {
        lock.lock(); let s = stream, change = fast != quick; quick = fast; lock.unlock(); guard change, let s else { return }
        Task.detached { if let c = try? await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true), let d = c.displays.first(where: { $0.displayID == CGMainDisplayID() }) { try? await s.updateConfiguration(Watch.setup(d, fast: fast)) } }
    }
    func stream(_ s: SCStream, didStopWithError e: Error) { lock.lock(); if stream === s { stream = nil; frame = nil }; lock.unlock() }

    // MARK: every new picture

    private static let across = 20, down = 12
    private var heat: [Int: (n: Double, at: Date)] = [:]                 // places that change all the time, such as a video, say nothing
    private var spot = CGRect.null, spotAt = Date.distantPast, check: DispatchWorkItem?
    func stream(_ s: SCStream, didOutputSampleBuffer b: CMSampleBuffer, of t: SCStreamOutputType) {
        guard let a = (CMSampleBufferGetSampleAttachmentsArray(b, createIfNecessary: false) as? [[SCStreamFrameInfo: Any]])?.first, let r = a[.status] as? Int, SCFrameStatus(rawValue: r) == .complete, let p = CMSampleBufferGetImageBuffer(b) else { return }
        let w = CGFloat(CVPixelBufferGetWidth(p)), h = CGFloat(CVPixelBufferGetHeight(p)), l = (a[.dirtyRects] as? [Any] ?? []).compactMap { x -> CGRect? in (x as? NSDictionary).flatMap { CGRect(dictionaryRepresentation: $0) } ?? (x as? CGRect) }
        lock.lock(); let ours = Date().timeIntervalSince(own) < 1.2; lock.unlock()
        let now = Date(), new = calm(l.map { CGRect(x: $0.minX / w, y: $0.minY / h, width: $0.width / w, height: $0.height / h) }, now, heats: !ours)          // what the helper's own steps change is no sign of a video
        lock.lock(); frame = p; if new.area > 0.0012 { moved = now }; if new.area > 0.0002 { recent.append((now, new.box, new.area)); if recent.count > 80 { recent.removeFirst(30) } }; let first = now.timeIntervalSince(started) < 1; lock.unlock()
        if !first, new.area > 0.003 { notice(new.box, new.area, now) }
    }
    /// The part of a change that is really new: how much of the screen, and where. Counted in shares of the screen.
    func calm(_ rects: [CGRect], _ now: Date, heats: Bool = true) -> (area: CGFloat, box: CGRect) {
        let A = Watch.across, D = Watch.down, cw = 1 / CGFloat(A), ch = 1 / CGFloat(D); var area: CGFloat = 0, box = CGRect.null, hit = Set<Int>()
        for r in rects where r.width > 0 && r.height > 0 {
            for y in max(0, Int(r.minY * CGFloat(D)))...min(D - 1, max(0, Int(r.maxY * CGFloat(D) - 0.001))) { for x in max(0, Int(r.minX * CGFloat(A)))...min(A - 1, max(0, Int(r.maxX * CGFloat(A) - 0.001))) {
                let i = y * A + x, part = r.intersection(CGRect(x: CGFloat(x) * cw, y: CGFloat(y) * ch, width: cw, height: ch)); guard !part.isNull else { continue }; hit.insert(i)
                let k = heat[i].map { max(0, $0.n - now.timeIntervalSince($0.at) * 0.7) } ?? 0; if k < 4 { area += part.width * part.height; box = box.union(part) }
            } }
        }
        if heats { for i in hit { let k = heat[i].map { max(0, $0.n - now.timeIntervalSince($0.at) * 0.7) } ?? 0; heat[i] = (min(9, k + 1), now) } }; return (min(1, area), box)
    }

    // MARK: things that appear by themselves

    /// Seconds since you last clicked, scrolled or typed. What follows on that is your own doing.
    private static var touched: Double { [CGEventType.leftMouseDown, .rightMouseDown, .scrollWheel, .keyDown].map { CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: $0) }.min() ?? 99 }
    /// The helper itself is about to do something, so changes right after it are no news.
    func mine() { lock.lock(); own = Date(); lock.unlock() }
    private func notice(_ box: CGRect, _ area: CGFloat, _ now: Date) {
        if spot.isNull || now.timeIntervalSince(spotAt) > 1.2 { spot = box } else { spot = spot.union(box) }; spotAt = now; lock.lock(); let busy = now.timeIntervalSince(own) < 1; lock.unlock()
        let self_ = Watch.touched > 0.8 && !busy; check?.cancel()
        let w = DispatchWorkItem { [weak self] in self?.examine(self_) }; check = w; work.asyncAfter(deadline: .now() + 0.32, execute: w)
    }
    private var looking = false, again = false
    /// Looks closer, one at a time. What changes meanwhile is looked at right after that.
    private func examine(_ alone: Bool) {
        guard !looking else { again = true; return }; guard !spot.isNull else { return }; looking = true; let b = spot; spot = .null
        side.async { [weak self] in guard let self else { return }; self.look(b, alone: alone && b.width * b.height < 0.3 && b.width * b.height > 0.004); self.work.async { self.looking = false; if self.again { self.again = false; self.examine(alone) } } }
    }
    private var known: [Windows.Win]?, passing: [CGWindowID: (Date, String)] = [:]
    /// Something changed and has come to rest. What is it?
    private func look(_ b: CGRect, alone: Bool) {
        if Helper.telling { print(String(format: "        · change at %.2f,%.2f size %.2f×%.2f, by itself: %@, you were busy %.1f s ago", b.minX, b.minY, b.width, b.height, alone ? "yes" : "no", Watch.touched)) }
        let now = Date(), l = Windows.all().filter { $0.place == .here }, s = screen.size
        if let old = known {                                   // windows that were only there for a moment
            for w in l where !old.contains(w) && w.frame.width * w.frame.height < s.width * s.height * 0.4 { passing[w.id] = (now, "a small window of \(w.app)" + (w.told.isEmpty ? "" : " “\(w.told.prefix(60))”") + " at the \(Watch.place(w.frame, s))") }
            for w in old where !l.contains(w) { if let p = passing.removeValue(forKey: w.id), now.timeIntervalSince(p.0) < 25, alone { add(p.1, at: p.0, gone: true) } }
        }; known = l
        let r = CGRect(x: screen.minX + b.minX * s.width, y: screen.minY + b.minY * s.height, width: b.width * s.width, height: b.height * s.height)
        for t in Watch.banners() { add("a notification at the top right: “\(t)”", at: now) }
        guard alone, let t = Watch.popup(r) else { return }; add("\(t.kind) at the \(Watch.place(r, s)): “\(t.text)”", at: now)
    }
    private func add(_ what: String, at: Date, gone: Bool = false) {
        guard !Watch.hidden else { return }; let cover = Hands.shared.veiled + Watch.codes(); lock.lock(); defer { lock.unlock() }
        if let i = events.lastIndex(where: { $0.what == what && at.timeIntervalSince($0.at) < 40 }) { if gone { events[i].gone = true }; return }
        events.append(Event(at: at, what: what, gone: gone)); if events.count > 12 { events.removeFirst() }
        stills.removeAll { Date().timeIntervalSince($0.at) > 60 }; if let p = frame, let j = Watch.jpeg(p, cover, scale, screen.origin) { stills.append((at, j)); if stills.count > 3 { stills.removeFirst() } }
        let n = events.count; DispatchQueue.main.async { Helper.shared.note("noticed something (\(n))") }
    }
    private static var hidden: Bool { Hands.shared.shut }
    static func place(_ r: CGRect, _ s: CGSize) -> String {
        let x = r.midX / max(1, s.width), y = r.midY / max(1, s.height), v = y < 0.35 ? "top" : y > 0.65 ? "bottom" : "", h = x < 0.35 ? "left" : x > 0.65 ? "right" : ""; return v.isEmpty && h.isEmpty ? "middle" : (v + " " + h).trimmingCharacters(in: .whitespaces)
    }
    private static func get(_ e: AXUIElement, _ k: String) -> AnyObject? { var v: CFTypeRef?; return AXUIElementCopyAttributeValue(e, k as CFString, &v) == .success ? v : nil }
    /// The words in a part of the screen, one after the other.
    static func words(_ e: AXUIElement, _ most: Int = 180, raw: Bool = false) -> String {
        var o: [String] = [], n = 0, long = 0
        func go(_ e: AXUIElement, _ d: Int) {
            n += 1; if n > 120 || d > 14 || long > most { return }; let role = get(e, "AXRole") as? String ?? ""
            let t = ((role == "AXStaticText" ? get(e, "AXValue") as? String : nil) ?? (get(e, "AXTitle") as? String) ?? (get(e, "AXDescription") as? String) ?? "").trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: "\n", with: " ")
            if t.count > 1, !(o.contains { $0.contains(t) }) { o.append(t); long += t.count }; if role == "AXStaticText" { return }; for c in (get(e, "AXChildren") as? [AXUIElement] ?? []).prefix(30) { go(c, d + 1) }
        }
        go(e, 0); let s = o.joined(separator: ", "); return String((raw ? s : Watch.secret(Secret.hide(s))).prefix(most))
    }
    /// Codes and long numbers stay on the Mac.
    static func secret(_ s: String) -> String { s.replacingOccurrences(of: #"\b\d(?:[ -]?\d){3,}\b"#, with: "…", options: .regularExpression) }
    /// Is there a dialog, an alert or a short message in this place?
    private static func popup(_ r: CGRect) -> (kind: String, text: String)? {
        for p in [CGPoint(x: r.midX, y: r.midY), CGPoint(x: r.midX, y: r.minY + r.height * 0.25), CGPoint(x: r.minX + r.width * 0.3, y: r.midY)] {
            var e: AXUIElement?; guard AXUIElementCopyElementAtPosition(AXUIElementCreateSystemWide(), Float(p.x), Float(p.y), &e) == .success, var x = e else { continue }          // no time limit of its own here: on this element it would count for every question the whole app asks
            var pid: pid_t = 0; AXUIElementGetPid(x, &pid); if pid == getpid() || Guard.enter(NSRunningApplication(processIdentifier: pid)?.bundleIdentifier ?? "") != .fine { continue }
            for _ in 0..<10 {
                let role = get(x, "AXRole") as? String ?? "", sub = get(x, "AXSubrole") as? String ?? ""
                if ["AXSheet", "AXPopover", "AXHelpTag"].contains(role) || ["AXApplicationAlert", "AXApplicationAlertDialog", "AXApplicationDialog", "AXApplicationStatus", "AXDialog", "AXSystemDialog", "AXUserInterfaceTooltip"].contains(sub) {
                    let t = words(x); return t.count > 2 ? (sub == "AXApplicationStatus" ? "a short message" : "a pop-up", t) : nil
                }
                guard let u = get(x, "AXParent"), CFGetTypeID(u) == AXUIElementGetTypeID() else { break }; x = u as! AXUIElement
            }
        }
        return nil
    }
    /// What the notifications say that are showing right now.
    private static func banners() -> [String] {
        guard let nc = NSRunningApplication.runningApplications(withBundleIdentifier: NoticeStore.host).first else { return [] }; let a = AXUIElementCreateApplication(nc.processIdentifier); AXUIElementSetMessagingTimeout(a, 0.25); var o: [String] = []
        func go(_ e: AXUIElement, _ d: Int) { if d > 7 || o.count > 2 { return }; if (get(e, "AXSubrole") as? String ?? "").hasPrefix("AXNotificationCenter") { let t = words(e, 150); if t.count > 2 { o.append(t) }; return }; for c in get(e, "AXChildren") as? [AXUIElement] ?? [] { go(c, d + 1) } }
        for w in get(a, "AXWindows") as? [AXUIElement] ?? [] { go(w, 0) }; return o
    }
    /// Where a notification with a code in it stands right now, so no picture shows it. Its other words come as text.
    static func codes() -> [CGRect] {
        guard let nc = NSRunningApplication.runningApplications(withBundleIdentifier: NoticeStore.host).first else { return [] }; let a = AXUIElementCreateApplication(nc.processIdentifier); AXUIElementSetMessagingTimeout(a, 0.25); var o: [CGRect] = []
        func go(_ e: AXUIElement, _ d: Int) {
            if d > 7 || o.count > 5 { return }; guard (get(e, "AXSubrole") as? String ?? "").hasPrefix("AXNotificationCenter") else { for c in get(e, "AXChildren") as? [AXUIElement] ?? [] { go(c, d + 1) }; return }
            let t = words(e, 600, raw: true); guard Secret.hide(t) != t else { return }; var p = CGPoint.zero, s = CGSize.zero
            if let v = get(e, "AXPosition"), CFGetTypeID(v) == AXValueGetTypeID() { AXValueGetValue(v as! AXValue, .cgPoint, &p) }; if let v = get(e, "AXSize"), CFGetTypeID(v) == AXValueGetTypeID() { AXValueGetValue(v as! AXValue, .cgSize, &s) }; if s.width > 0 { o.append(CGRect(origin: p, size: s)) }
        }
        for w in get(a, "AXWindows") as? [AXUIElement] ?? [] { go(w, 0) }; return o
    }
    /// What happened by itself in the last minute, for Claude.
    var news: String {
        lock.lock(); let l = events.filter { Date().timeIntervalSince($0.at) < 45 }.suffix(4); lock.unlock(); return Watch.tell(Array(l), Date())
    }
    static func tell(_ l: [Event], _ now: Date) -> String { l.isEmpty ? "" : "\nJust happened by itself:" + l.map { "\n- \(max(1, Int(now.timeIntervalSince($0.at)))) s ago \($0.what)" + ($0.gone ? ", gone again" : "") }.joined() }
    var lately: Bool { lock.lock(); defer { lock.unlock() }; return events.contains { Date().timeIntervalSince($0.at) < 45 } }

    // MARK: pictures

    private static func jpeg(_ p: CVPixelBuffer, _ cover: [CGRect], _ scale: CGFloat, _ origin: CGPoint) -> Data? { var i: CGImage?; VTCreateCGImageFromCVPixelBuffer(p, options: nil, imageOut: &i); return i.flatMap { Hands.jpeg($0, 0.6, cover: cover, scale: scale, origin: origin) } }
    /// The screen as it is right now, without having to take a picture first.
    func now() -> (jpg: Data, scale: CGFloat, origin: CGPoint)? { guard !Watch.hidden else { return nil }; let cover = Hands.shared.veiled + Watch.codes(); lock.lock(); let p = stream == nil ? nil : frame, k = scale, o = screen.origin; lock.unlock(); return p.flatMap { Watch.jpeg($0, cover, k, o) }.map { ($0, k, o) } }
    /// The screen at the moment something popped up.
    func then() -> Data? { lock.lock(); defer { lock.unlock() }; return stills.last { Date().timeIntervalSince($0.at) < 60 }?.jpg }

    // MARK: waiting exactly long enough

    /// Waits until the screen has reacted to a step and come to rest again. Without watching it waits the fixed time.
    func settle(_ since: Date, least: Double, most: Double, fixed: Double, still: Double = 0.17, loading: () -> Bool = { false }) {
        guard running else { Thread.sleep(forTimeInterval: fixed); return }; Thread.sleep(forTimeInterval: least)
        while Date().timeIntervalSince(since) < most {
            lock.lock(); let m = moved; lock.unlock(); let now = Date(), t = now.timeIntervalSince(since)
            if m > since ? now.timeIntervalSince(m) >= still : t >= max(least, 0.4) { if !loading() { return } }; usleep(15_000)
        }
    }

    /// Did anything on the screen change since then? A playing video or a blinking cursor doesn't count, and neither does a button that only lights up under the pointer.
    /// little: also something as small as a word.
    func changed(since t: Date, little: Bool = false, except r: CGRect = .null) -> Bool {
        lock.lock(); defer { lock.unlock() }; guard stream != nil else { return false }; let b = r.insetBy(dx: -14, dy: -14), x = r.isNull || screen.width < 1 ? CGRect.null : CGRect(x: (b.minX - screen.minX) / screen.width, y: (b.minY - screen.minY) / screen.height, width: b.width / screen.width, height: b.height / screen.height)
        return Watch.any(recent, t, little ? 0.0002 : 0.0012, x)
    }
    static func any(_ l: [(at: Date, box: CGRect, area: CGFloat)], _ t: Date, _ least: CGFloat, _ but: CGRect) -> Bool { l.contains { $0.at > t && $0.area > least && (but.isNull || !but.contains($0.box)) } }

    // MARK: tell me when

    struct Wait: Identifiable { let id = UUID(); var task: UUID?; let window: AXUIElement; let app: String, words: String, gone: Bool, say: String, until: Date; var place: (title: String, page: String); var there = 0; var stay: Stay?; var reply: Answered? }
    @Published private(set) var waits: [Wait] = []
    private var clock: Timer?
    /// Keeps an eye on one window and speaks up when some words appear in it, or go away.
    func tell(_ w: AXUIElement, _ app: String, _ words: String, gone: Bool, say: String, minutes: Double, task: UUID? = nil, looked: Int = 0, reply: Bool = false) {
        if let task { waits.removeAll { $0.task == task } }          // a task waits for one thing at a time
        // A task that waits for another assistant waits for its answer, however long that takes. Anything else in a task gets at least 20 minutes: a guess that was too short is no way that failed.
        let at = Hands.place(of: w), chat = Goal.assistant(app, at.page), answer = reply || task != nil && chat, long = task == nil ? max(1, min(240, minutes)) : answer ? Goal.hours * 60 : max(20, min(240, minutes))
        waits.append(Wait(task: task, window: w, app: app, words: words.lowercased(), gone: gone, say: say, until: Date().addingTimeInterval(long * 60), place: at, stay: task == nil || answer ? nil : Stay(words, gone: gone, at: Date(), looked: looked, chat: chat), reply: answer ? Answered(at: Date(), looked: looked) : nil)); if waits.count > 5 { waits.remove(at: waits.firstIndex { $0.task == nil } ?? 0) }
        if clock == nil { clock = Timer.scheduledTimer(withTimeInterval: 2.5, repeats: true) { [weak self] _ in self?.tick() } }
    }
    func drop(_ id: UUID) { waits.removeAll { $0.id == id }; if waits.isEmpty { clock?.invalidate(); clock = nil } }
    func drop(task: UUID) { waits.filter { $0.task == task }.forEach { drop($0.id) } }
    /// Tells you, or lets the task go on that waited for it.
    private func over(_ w: Wait, _ why: Goal.Why, _ say: String, _ more: String) { drop(w.id); if let t = w.task { Helper.shared.woke(t, why) } else { Helper.shared.announce(say, more) } }
    private var reading = false
    /// Another tab is in front in that window. A chat may change its title or its address while it answers, but not both.
    static func elsewhere(_ a: (title: String, page: String), _ b: (title: String, page: String)) -> Bool { a.title != b.title && a.page != b.page }
    private func tick() {
        guard !reading, !waits.isEmpty else { return }; reading = true; Helper.shared.stayUp(); let l = waits
        DispatchQueue.global(qos: .utility).async { [weak self] in
            let r = l.map { w -> (UUID, Hands.Seen, (title: String, page: String), String?, [String]?) in let p = Hands.place(of: w.window); if Watch.elsewhere(w.place, p) { return (w.id, .unsure, p, nil, nil) }; if w.reply != nil { let t = Hands.end(of: w.window); return (w.id, t.0, p, nil, t.1) }; guard w.stay != nil else { return (w.id, Hands.contains(w.window, w.words), p, nil, nil) }; let t = Hands.words(of: w.window); return (w.id, t.0, p, t.1, nil) }
            DispatchQueue.main.async { guard let self else { return }; self.reading = false
                for (id, seen, place, text, lines) in r {
                    guard let i = self.waits.firstIndex(where: { $0.id == id }) else { continue }; let w = self.waits[i]; if !Watch.elsewhere(w.place, place) { self.waits[i].place = place }
                    if w.reply != nil, seen != .gone {
                        if let why = self.waits[i].reply!.look(lines, now: Date()), why == .came || w.task != nil { self.over(w, why, w.say, w.app) } else if Date() > w.until { self.over(w, .late, "Still no answer", "I stopped watching \(w.app)") }; continue
                    }
                    if w.stay != nil, seen != .gone, let why = self.waits[i].stay!.look(text, whole: seen == .no, now: Date()) { self.over(w, why, w.say, w.app); continue }; if w.stay?.moving(Date(), w.until) == true, seen != .gone { continue }
                    if Date() > w.until { self.over(w, w.stay?.ends(Date()) ?? .late, "Still waiting for it", "I stopped watching \(w.app)"); continue }
                    if w.stay != nil, seen != .gone { continue }
                    switch seen {
                    case .gone: self.over(w, .closed, "That window was closed", w.app)
                    case .unsure: self.waits[i].there = 0
                    case .yes, .no: if (seen == .yes) != w.gone { self.waits[i].there += 1; if self.waits[i].there >= (w.gone ? 2 : 1) { self.over(w, .came, w.say, w.app) } } else { self.waits[i].there = 0 }
                    }
                }
            }
        }
    }
}

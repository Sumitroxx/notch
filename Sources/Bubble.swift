// Bubble: the one place where the helper says something. Answers, notes and questions all appear here, next to your pointer.
// It goes away by itself after you had time to read it, or at once with a click on the cross or when you say so.
import AppKit
import SwiftUI

final class Bubble: ObservableObject {
    static let shared = Bubble()
    @Published private(set) var line = ""
    @Published private(set) var facts = ""
    /// The word on the button that says yes. Nil when nothing is asked.
    @Published private(set) var ask: String?
    /// There is a third button: yes to this one and to those that follow.
    @Published private(set) var all = false
    /// The reminder it shows. Then the buttons are "In 10 min" and "Got it".
    @Published private(set) var ring: Int?
    @Published private(set) var writing = false
    /// It thinks or does something, and there is nothing to read yet: the line says what, and three dots move.
    @Published private(set) var working = false
    @Published private(set) var copied = false
    @Published private(set) var over = false
    /// The small picture in front. Kept, so it doesn't change with every word of an answer that is still being written.
    @Published private(set) var face = ""
    /// How big it is. "Make the bubble bigger" changes this too.
    @Published var scale = CGFloat(Double(Prefs.str("helperBubble", "1")) ?? 1) { didSet { Prefs.d.set(String(Double(scale)), forKey: "helperBubble") } }
    static let sizes: [CGFloat] = [0.85, 1, 1.25, 1.55, 1.9, 2.3]
    private var panel: NSPanel?, bye: DispatchWorkItem?, due: DispatchWorkItem?, since = Date.distantPast, top = CGPoint.zero, closing = false, aside = false
    var visible: Bool { panel?.isVisible == true && (panel?.alphaValue ?? 0) > 0.05 }

    func say(_ l: String, _ f: String = "", ask a: String? = nil, more: Bool = false, ring r: Int? = nil, all every: Bool = false) {
        guard !l.isEmpty, Helper.fake == nil, Helper.dry == nil else { return }
        due?.cancel()
        if a != nil || !more || !visible || closing || face.isEmpty || l.unicodeScalars.first?.properties.isEmojiPresentation == true { face = Note.face(l, f, asks: a != nil) }
        line = l; facts = f; ask = a; all = every && a != nil; ring = r; writing = more; working = false; copied = false; if a != nil || !more { aside = false }; show(); bye?.cancel(); if a == nil, !more { leave(r == nil ? Note.stay(l + f) : 45) }
    }
    /// What it is busy with. Clicks go through it, and an answer takes its place.
    func work(_ l: String) {
        guard Helper.fake == nil, Helper.dry == nil, working || !visible || closing else { return }
        due?.cancel(); let t = String((l.isEmpty ? "Thinking" : l).prefix(70))
        if working, visible, !closing {          // each line stays long enough to be read
            if t == line { return }
            let left = 0.45 - Date().timeIntervalSince(since)
            if left > 0 { let w = DispatchWorkItem { [weak self] in if self?.working == true { self?.work(l) } }; due = w; DispatchQueue.main.asyncAfter(deadline: .now() + left, execute: w); return }
        }
        since = Date(); bye?.cancel(); line = t; face = Note.face(t, works: true); facts = ""; ask = nil; ring = nil; writing = false; copied = false; working = true; aside = true; show()
    }
    private func leave(_ s: Double) { bye?.cancel(); let w = DispatchWorkItem { [weak self] in guard let self else { return }; self.over ? self.leave(1.2) : self.close() }; bye = w; DispatchQueue.main.asyncAfter(deadline: .now() + s, execute: w) }          // not while your pointer is on it
    func close() {
        due?.cancel(); bye?.cancel(); ask = nil; writing = false; working = false; over = false; guard let p = panel, p.isVisible else { return }
        closing = true; NSAnimationContext.runAnimationGroup({ $0.duration = 0.12; p.animator().alphaValue = 0 }) { if self.closing { self.closing = false; p.orderOut(nil) } }
    }
    func hover(_ on: Bool) { over = on }
    /// Shows one moment of it, for pictures.
    func pose(_ l: String, _ f: String, _ a: String?, _ k: CGFloat, _ on: Bool) { line = l; facts = f; ask = a; scale = k; over = on; face = Note.face(l, f, asks: a != nil) }
    func copy() { guard ask == nil, !writing, !working else { return }; copyText(line + (facts.isEmpty ? "" : "\n" + facts)); copied = true; leave(0.9) }
    /// One size up or down. Shows itself, so you see how big it is now.
    func size(_ up: Bool) {
        let l = Bubble.sizes, i = l.indices.min { abs(l[$0] - scale) < abs(l[$1] - scale) } ?? 1, n = max(0, min(l.count - 1, i + (up ? 1 : -1))), same = n == i
        withAnimation(Move.pop) { scale = l[n] }; if !visible || ask == nil { say(same ? (up ? "This is the biggest" : "This is the smallest") : up ? "Bigger" : "Smaller", "This is how I write now") }
    }
    /// While the helper clicks, the bubble lets everything through.
    func step(aside on: Bool) { aside = on && ask == nil; if let p = panel, p.ignoresMouseEvents != aside { p.ignoresMouseEvents = aside } }
    private func show() {
        // The last one may still be fading out. Then this is a new one: it appears at your pointer and isn't taken away with the old one.
        if closing { closing = false; NSAnimationContext.runAnimationGroup { $0.duration = 0; panel?.animator().alphaValue = 0 }; panel?.alphaValue = 0 }; if let p = panel, p.ignoresMouseEvents != aside { p.ignoresMouseEvents = aside }
        if panel == nil {
            let p = NSPanel(contentRect: CGRect(x: 0, y: 0, width: 80, height: 36), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
            p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = false; p.level = .statusBar; p.hidesOnDeactivate = false; p.isMovableByWindowBackground = true; p.alphaValue = 0
            p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]; 
            // Only fit() sizes the window. Until it has, the content hangs from the top left corner, so the first word never moves.
            let v = BubbleHost(rootView: BubbleView().frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)); v.sizingOptions = []; p.contentView = v; panel = p
        }
        guard let p = panel, !visible, let s = NSScreen.screens.first(where: { $0.frame.contains(NSEvent.mouseLocation) }) ?? NSScreen.main else { return }
        // just below and right of your pointer, or on the other side when there is no room
        let m = NSEvent.mouseLocation, f = s.visibleFrame, w = 320 * scale + 60, h = 190 * scale
        top = CGPoint(x: m.x + 18 + w < f.maxX ? m.x + 18 : max(f.minX + 8, m.x - 18 - w), y: m.y - h > f.minY ? m.y - 16 : min(f.maxY - 8, m.y + h)); fit(p.frame.size)
        p.orderFrontRegardless(); NSAnimationContext.runAnimationGroup { $0.duration = 0.12; p.animator().alphaValue = 1 }
    }
    /// Grows from its top left corner, so the first word stays where it is, and never off the screen.
    func fit(_ s: CGSize) {
        guard let p = panel, s.width > 10, s.height > 10 else { return }; if visible { top = CGPoint(x: p.frame.minX, y: p.frame.maxY) }
        var r = CGRect(x: top.x, y: top.y - s.height, width: s.width, height: s.height); if let f = (NSScreen.screens.first { $0.frame.contains(CGPoint(x: r.midX, y: top.y - 20)) } ?? NSScreen.main)?.visibleFrame { r.origin.x = max(f.minX, min(r.minX, f.maxX - r.width)); r.origin.y = max(f.minY, min(r.minY, f.maxY - r.height)) }; p.setFrame(r, display: true)
    }
}

/// Its buttons work with the first click, although the window never comes to the front.
final class BubbleHost<V: View>: NSHostingView<V> { override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true } }

struct BubbleView: View {
    @ObservedObject private var b = Bubble.shared
    private var width: CGFloat {
        let k = b.scale, a = NSFont.systemFont(ofSize: 15.5 * k, weight: .semibold), c = NSFont.systemFont(ofSize: 14.5 * k, weight: .medium), side = (face.isEmpty ? 0 : 25 * k) + (moves ? 27 * k : 0)
        func w(_ t: String, _ f: NSFont) -> CGFloat { t.components(separatedBy: "\n").map { ceil(($0 as NSString).size(withAttributes: [.font: f]).width) }.max() ?? 0 }
        return min(320 * k, max(b.ask == nil && b.ring == nil ? 40 : 230 * k, w(b.line, a) + side, w(b.facts, c) + (face.isEmpty ? 0 : 25 * k)) + 3)
    }
    private var moves: Bool { b.working || b.writing }
    private var face: String { b.copied ? "📋" : b.face }
    var body: some View {
        let k = b.scale
        VStack(alignment: .leading, spacing: 5 * k) {
            HStack(alignment: .firstTextBaseline, spacing: 6 * k) {
                if !face.isEmpty { Text(face).font(.system(size: 14.5 * k)).frame(width: 19 * k).id(face).transition(Move.calm ? .opacity : .scale(scale: 0.4).combined(with: .opacity)).accessibilityHidden(true) }
                Text(b.copied ? "Copied" : b.line).font(.system(size: 15.5 * k, weight: .semibold)).lineLimit(6)
                if moves { Dots(size: 4.5 * k).padding(.leading, 1 * k) }
            }.animation(Move.pop, value: face)
            if !b.facts.isEmpty { Text(b.facts).font(.system(size: 14.5 * k, weight: .medium)).lineSpacing(2 * k).foregroundStyle(.white.opacity(0.88)).lineLimit(b.ask == nil ? 6 : nil).padding(.leading, face.isEmpty ? 0 : 25 * k) }
            if b.ask == nil, let n = b.ring { HStack(spacing: 8 * k) { Spacer(minLength: 0); button("In 10 min", .white.opacity(0.17)) { AgendaDesk.shared.later(n) }; button("Got it", Color(hex: 0x1E7F4C)) { AgendaDesk.shared.seen(n) } }.padding(.top, 5 * k) }
            if let y = b.ask { HStack(spacing: 8 * k) { Spacer(minLength: 0); button("No", .white.opacity(0.17)) { Helper.shared.reply(false) }; if b.all { button("Yes to all", .white.opacity(0.17)) { Helper.shared.yesToAll() } }; button(y, Color(hex: 0x1E7F4C)) { Helper.shared.reply(true) } }.padding(.top, 5 * k) }
        }
        .foregroundStyle(.white).fixedSize(horizontal: false, vertical: true).frame(width: width, alignment: .leading)
        .padding(.horizontal, 15 * k).padding(.vertical, 11 * k)
        .background { RoundedRectangle(cornerRadius: 15 * k, style: .continuous).fill(.black).shadow(color: .black.opacity(0.35), radius: 8, y: 3) }.overlay(RoundedRectangle(cornerRadius: 15 * k, style: .continuous).strokeBorder(.white.opacity(0.14), lineWidth: 0.7))
        .contentShape(Rectangle()).onTapGesture { b.copy() }
        .overlay(alignment: .topTrailing) { if b.over { Button { b.ask != nil ? Helper.shared.reply(false) : b.close() } label: { Image(systemName: "xmark").font(.system(size: 9.5, weight: .heavy)).foregroundStyle(.white).frame(width: 22, height: 22).background(Color(white: 0.28), in: Circle()) }.buttonStyle(Press()).offset(x: 8, y: -8).accessibilityLabel("Close") } }
        .padding(13).onHover { b.hover($0) }.fixedSize()
        .background(GeometryReader { g in Color.clear.onChange(of: g.size, initial: true) { _, s in DispatchQueue.main.async { b.fit(s) } } })
    }
    private func button(_ t: String, _ c: Color, _ f: @escaping () -> Void) -> some View { Button(action: f) { Text(t).font(.system(size: 13 * b.scale, weight: .semibold)).padding(.horizontal, 17 * b.scale).frame(height: 30 * b.scale).background(c, in: Capsule()) }.buttonStyle(Press()) }
}

/// Three dots that move one after another while it works. With Reduce Motion on they stand still.
private struct Dots: View {
    let size: CGFloat
    var body: some View {
        TimelineView(.animation(minimumInterval: 1 / 30, paused: Move.calm)) { t in
            HStack(spacing: size * 0.75) { ForEach(0..<3, id: \.self) { i in
                let v = Move.calm ? 0.6 : max(0, sin(t.date.timeIntervalSinceReferenceDate.truncatingRemainder(dividingBy: 1.1) / 1.1 * 2 * .pi - Double(i) * 0.75))
                Circle().fill(.white.opacity(0.4 + 0.6 * v)).frame(width: size, height: size).offset(y: -size * 0.8 * v)
            } }
        }.frame(width: size * 4.5, height: size * 2).accessibilityLabel("Working")
    }
}

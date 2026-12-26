// Phrases: what a sentence is, worked out from its words alone. Is it finished, is it only small talk, does it mean the helper itself, or is it a small command.
using System.Globalization;
namespace Blinkline;

public static class Phrases {
    /// Small letters, digits and single spaces.
    public static string Plain(string t) => string.Join(" ", Letters.Cut(t.ToLowerInvariant()));
    static readonly HashSet<string> small = ["hmm", "hm", "mm", "uh", "um", "ah", "oh", "ok", "okay", "yeah", "yes", "yep", "no", "haan", "ha", "achha", "acha", "accha", "theek", "thik", "hai", "right", "cool", "nice", "wow", "so", "and", "the", "well", "like", "you", "know", "thanks", "thank", "good", "great", "i", "a", "it", "man", "yaar", "हाँ", "अच्छा", "ठीक", "है"];
    /// Small words that ask for nothing.
    public static bool Filler(string t) => Plain(t).Parts().All(small.Contains);
    static readonly HashSet<string> goodbyes = ["goodbye", "good bye", "bye", "bye bye", "thats all", "that s all", "that is all", "end session", "end the session", "go to sleep", "sleep now", "band ho jao", "बंद हो जाओ"];
    /// "Stop listening", "don't listen to me", "mic off", "sunna band karo": however it is said, as long as it is a short sentence about listening.
    public static bool Bye(string t) {
        var p = Plain(t); if (p.Parts().Length is 0 or > 9) return false;
        if (goodbyes.Contains(p)) return true;          // "band karo" alone means closing what is open
        if (p.Has("\\blisten(ing)? to (the |this |some |my )?(music|songs?|spotify|podcast|radio|audio|video|playlist|album|gaana|voice ?notes?)\\b") || p.Has("\\b(don t|dont|do not|never) (stop|quit|end|pause)\\b")) return false;
        // The microphone of a call isn't this one. Anything about listening still ends it, and so does "your mic".
        if (!p.Has("\\b(listen|listening|your|blinky)\\b") && p.Has("\\b(mic|mike|microphone)\\b") && p.Has("\\b(in|on) (the |this |my )?(zoom|google meet|meet|teams|facetime|slack|discord|webex)\\b|\\b(zoom|meet|teams|facetime|slack|discord|webex) (mein |me |pe |par |ka |ki )?(mera |my |the )?(mic|mike|microphone)\\b|\\bmy (mic|mike|microphone)\\b.{0,8}\\b(call|meeting)\\b")) return false;
        return leaves.Any(r => p.Has(r)) || t.Contains("सुनना बंद") || t.Contains("मत सुन") || t.Contains("माइक बंद");
    }
    static readonly string[] leaves = ["\\b(stop|quit|end|pause|don t|dont|do not|no more|enough|not|without|turn off|switch off)\\b.{0,24}\\b(listen|listening)\\b",
        "\\blistening\\b.{0,12}\\b(off|stop|band)\\b",
        "\\b(mic|mike|microphone)\\b.{0,14}\\b(off|band|mute|close|stop)\\b",
        "\\b(mute|turn off|switch off|close|stop)\\b.{0,14}\\b(mic|mike|microphone)\\b",
        "\\b(turn off|switch off)\\b.{0,6}\\byourself\\b|\\bturn yourself off\\b",
        "\\b(sunna|sunana|sun na)\\b.{0,14}\\b(band|bandh|chod|chhod|mat|nahi)\\b",
        "^suno (mat|band|bandh)( karo)?$|\\b(mat|nahi|na)\\b.{0,8}\\b(suno|sunna|suniye|suniye|sun)\\b"];
    /// What you can ask about the helper itself. Done here at once, without Claude. Anything said in another way still reaches Claude, which has the same commands.
    public enum Wish { Hide, Bigger, Smaller, Mute, Speak }
    /// The command Claude has for the same thing.
    public static string Command(Wish w) => w switch { Wish.Hide => "bubble close", Wish.Bigger => "bubble bigger", Wish.Smaller => "bubble smaller", Wish.Mute => "voice off", _ => "voice on" };
    /// bubble: is an answer on the screen?
    public static Wish? Wants(string t, bool bubble) {
        var p = Plain(t); if (p.Parts().Length is 0 or > 8) return null; const string it = "(bubble|bubbles|note|answer box|text bubble|black box)";
        if (p.Has("\\b(remove|close|hide|dismiss|clear|delete|get rid of|take away|hatao|hata do|hata|band karo)\\b.{0,16}\\b" + it + "\\b") || p.Has("\\b" + it + "\\b.{0,8}\\b(hatao|hata do|hata|band karo|band kar do|away|close)\\b")) return bubble || p.Contains("bubble") ? Wish.Hide : null;
        bool big = p.Has("\\b(bigger|larger|big|large|increase|enlarge|bada|badi|bade)\\b"), little = p.Has("\\b(smaller|small|decrease|reduce|chota|chhota|choti|chhoti)\\b");
        if (big != little && (p.Contains("bubble") || bubble && p.Has("\\b(text|font|letters|answer|note|writing)\\b"))) return big ? Wish.Bigger : Wish.Smaller;
        if (p.Has("^(please )?(mute|unmute)( (yourself|your voice|the voice|voice|the helper|blinky))?( please)?$")) return p is "mute" or "please mute" or "mute please" or "unmute" or "please unmute" or "unmute please" ? null : p.Contains("unmute") ? Wish.Speak : Wish.Mute;          // "mute" alone is about the PC's sound
        if (p.Has("\\b(don t|dont|do not|stop|no more|without)\\b.{0,10}\\b(speak|speaking|talk|talking|say it|reading)\\b") && !p.Has("\\b(to|with|about)\\b") || p.Has("^(be quiet|quiet|shut up|chup|chup raho|chup ho jao|awaaz band karo|awaz band karo|voice off|turn off (your|the) voice|only text|just text|text only|just write)( please)?$")) return Wish.Mute;
        if (p.Has("^(please )?(speak|talk)( to me)?( again| out loud| aloud)( please)?$") || p.Has("^(voice on|turn on (your|the) voice|bolo|speak your answers)$")) return Wish.Speak;
        return null;
    }
    /// Three dots: Claude thinks the sentence was cut off.
    public static bool Dots(string t) => t != "" && t.All(".… \n".Contains);
    /// Words about a place or a look: then it needs to see the screen, not only read it.
    public static bool Visual(string t) => t.Has("\\b(right(?![ -]?(click|now|away))|left|top|bottom|upper|lower|middle|cent(er|re)|corner|side|above|below|next to|icons?|symbol|logo|arrow|dots?|colou?r(ed)?|red|blue|green|yellow|orange|purple|pink|white|black|gr[ae]y|circle|square|chart|graph|slider|drag|daa?yen|baa?yen|idhar|udhar|kone)\\b|दाएं|बाएं|इधर|उधर|कोने", true);
    static readonly HashSet<string> maybe = ["close", "play", "save", "share", "like", "follow", "more", "back", "open"];
    static readonly HashSet<string> open = ["and", "then", "the", "a", "an", "to", "for", "of", "in", "on", "with", "or", "my", "your", "his", "her", "their", "our", "at", "from", "by", "about", "called", "named", "titled", "saying", "says", "that", "is", "are", "was", "if", "when", "while", "because", "but", "so", "also", "into", "as", "some", "any",
        "um", "uh", "umm", "hmm", "like", "actually", "basically", "maybe", "aur", "phir", "ki", "ke", "ka", "ko", "se", "mein", "par", "pe", "toh", "matlab", "wala", "wali", "jo", "agar", "ya", "और", "फिर", "का", "की", "के", "को", "से", "में", "पर", "तो", "मतलब", "जो", "अगर"];
    static readonly HashSet<string> verb = ["open", "click", "type", "write", "send", "search", "find", "go", "select", "message", "call", "reply", "tell", "ask", "create", "add", "make", "play", "set", "turn", "move", "drag", "change", "switch", "show", "rename", "delete", "copy", "press", "put"];
    /// How long a pause may last before it counts as the end. A command that is complete needs little, one that sounds unfinished gets time to think.
    /// clear: is it something that can be done at once? See Quick.Find. asked: it is the answer to a question.
    public static double Patience(string t, bool asked = false, Func<string, bool>? clear = null) {
        var p = Plain(t); var w = p.Parts(); if (w.Length == 0) return 6; var l = w[^1];
        if (asked) return 0.5; if ((clear ?? (x => !Aim.Single(x) && Reflex.All(x) != null))(t)) return maybe.Contains(p) ? 0.8 : 0.38;          // nothing to think about, unless a word more would change it
        // "Turn it on" and "what is this about" are complete, although they end in such a word.
        if (w.Length > 2 && t.Has("^\\W*(please |can you |could you )?((turn|switch|put|log|sign|zoom|scroll|come|move|bring) .*(on|in|to|at)|(what|who|which)\\b.*(about|for|from|with|in|on|at|to))\\W*$", true)) return 0.9;
        if (open.Contains(l) || verb.Contains(l) || t.EndsWith(',') || t.EndsWith('…')) return 2.3;
        // "send a message to Riya" usually goes on: what should it say?
        if (w.Length <= 8 && ((string[])["send", "message", "reply", "tell", "write", "email", "mail"]).Any(w.Contains) && !((string[])["saying", "that", "say", "hi", "hello", "ki"]).Any(w.Contains)) return 1.5;
        return w.Length < 3 ? 0.9 : 0.7;
    }
    /// "Are you there?", "what happened?", "jaldi karo": no request of its own.
    /// They said its name, the way recognizers write it, so it is meant for certain.
    public static bool Named(string t) => t.Has("(?i)\\b(blink(y|i|ie|ey|ee)|blinkys)\\b|ब्लिंकी|ब्लिन्की");
    public static bool Nudge(string t) { var p = Plain(t); return p != "" && p.Parts().Length <= 8 && p.Has("^(hey |hi |ok |okay |so |but |arre |arey )?(hello|hello hello|are you (there|listening|working|alive|still there)( now)?|you there|(so )?what happened( now)?|what are you doing( now)?|why (are|re) you not (replying|answering|doing anything|working)|you (are|re) not (even )?(replying|answering|doing anything)( to me)?|come on|come on man|hurry( up)?|faster|jaldi|jaldi karo|jaldi kar|kya hua|kya kar rahe ho|kya ho raha hai|sun rahe ho|ho gaya|still (there|working|thinking)|any update|done yet)$"); }
    static readonly HashSet<string> thin = ["the", "a", "an", "is", "are", "there", "any", "in", "on", "of", "to", "for", "at", "this", "that", "my", "me", "i", "you", "please", "can", "could", "just", "now", "hey", "and", "so", "do", "ppt", "powerpoint", "presentation", "ka", "ki", "ke", "ko"];
    /// The same request again. Every word that carries a meaning has to be in both: "send it to Riya" and "send it to Maya" are two different things.
    public static bool Same(string a, string b) {
        string[] x = Aim.Words(Reflex.Tidy(a)), y = Aim.Words(Reflex.Tidy(b)); if (x.Length < 3 || y.Length < 3) return x.Length > 0 && x.SequenceEqual(y); if (Learn.Corrects(a)) return false;
        static bool Covers(string[] p, string[] q) => p.Where(w => !thin.Contains(w)).All(w => q.Any(v => Aim.Like(v, w) > 0.8 || Aim.Like(w, v) > 0.8));
        return x.Any(w => !thin.Contains(w)) && Covers(x, y) && Covers(y, x);
    }
    static string[] Rows(string t) => [.. t.Split('\n').Select(l => l.Bare()).Where(l => l != "")];
    /// Without empty lines.
    public static string Whole(string t) => string.Join("\n", Rows(t));
    /// The first line is spoken, two to four words. The rest is only shown.
    public static (string Say, string Show) Split(string t) {
        var l = Rows(t); if (l.Length == 0) return ("Done", "Done"); var a = l[0]; var rest = string.Join("\n", l.Skip(1));
        return (a.Parts().Length <= 5 ? a : a.EndsWith('?') ? "Shall I?" : rest == "" ? "" : "Done", rest == "" ? a : rest);
    }

    // MARK: small commands

    /// A small command such as "timer 10", "volume 40" or "23*7". Say is what is shown under the text box while you type. Nil: a question for Claude.
    /// apps and running: the names for "open" and "quit". copied: is there text on the clipboard that could be rewritten?
    public static Move? Quick(string raw, IReadOnlyList<(string Name, string Target)>? apps = null, IReadOnlyList<string>? running = null, bool copied = false) {
        var s = raw.Bare().ToLowerInvariant(); if (s == "") return null; var w = s.Parts(); var rest = string.Join(" ", w.Skip(1)); bool one = w.Length == 1, two = w.Length <= 2, off = w[^1] == "off";
        double? num = null; foreach (var x in w) if (double.TryParse(x.Replace("%", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)) { num = Math.Clamp((int)Math.Clamp(v, -1e6, 1e6), 0, 100); break; }
        switch (w[0]) {
            case "timer" or "focus": return Minutes(string.Concat(w.Skip(1))) is { } m ? new($"Starts a {m} minute timer", "timer", N: m) : null;
            case "break": return Minutes(string.Concat(w.Skip(1))) is { } b ? new($"Starts a {b} minute break", "break", N: b) : null;
            case "vol" or "volume" or "sound": return num is { } n ? new($"Sets the volume to {n}%", "volume", "set", n) : null;
            case "bright" or "brightness": return num is { } l ? new($"Sets the brightness to {l}%", "brightness", "set", l) : null;
            case "dark" when two: return new("Turns dark mode on", "dark", "on");
            case "light" when two: return new("Turns dark mode off", "dark", "off");
            case "awake" when two: return new($"Turns Awake {(off ? "off" : "on")}", "awake", off ? "off" : "on");
            case "beast" when one: return new("Turns Beast Mode on", "power", "beast");
            case "normal" when one: return new("Back to normal power", "power", "normal");
            case "humanize" or "rewrite": return one && copied ? new("Rewrites the text you copied", "rewrite") : null;     // rewrites the text you copied and puts the result back on the clipboard
            case "lock" when one: return new("Locks the screen", "lock");
            case "mute" when one: return new("Mutes the sound", "mute", "on");
            case "unmute" when one: return new("Turns the sound back on", "mute", "off");
            case "note" when !one: return new("Adds this to your notes", "note", raw.Bare()[5..]);
            case "open" when !one: return AppNames.Named(rest, apps ?? []) is { } a ? new("Opens " + a.Name, "app", a.Name, Target: a.Target) : null;
            case "quit" when !one: return running?.FirstOrDefault(r => r.ToLowerInvariant().StartsWith(rest, StringComparison.Ordinal)) is { } q ? new("Quits " + q, "quit", q) : null;
        }
        return Maths.Eval(s) is { } r ? new("= " + Maths.Show(r, 6), "copy", Maths.Show(r, 6).Replace(",", "")) : null;
    }
    /// What the text box asks Claude for "rewrite".
    public static string Rewrite(string t) => "Rewrite the text below so it reads like a person wrote it. Keep the meaning, the language and roughly the length. Output only the rewritten text.\n\n---\n" + t;
    /// What is said once it is done.
    public static string Did(Move m) => m.Kind switch {
        "timer" => $"Timer started: {m.N} minutes.", "break" => $"Break started: {m.N} minutes.", "volume" when m.Arg == "set" => $"Volume is {m.N}%.", "brightness" when m.Arg == "set" => $"Brightness is {m.N}%.", "dark" => m.Arg == "on" ? "Dark mode is on." : "Light mode is on.",
        "awake" => $"Awake is {m.Arg}.", "power" => m.Arg == "beast" ? "Beast Mode is on." : "Back to normal.", "lock" => "Locked.", "mute" => m.Arg == "on" ? "Muted." : "Sound is on.", "note" => "Added to your notes.", "app" => $"Opening {m.Arg}.", "quit" => $"Asked {m.Arg} to quit.", "copy" => m.Say + "   (copied)", "rewrite" => "", _ => m.Say
    };
    /// "10", "1h30m", "45 min": minutes, at most ten hours.
    public static int? Minutes(string s) {
        var t = s.Replace("minutes", "m").Replace("mins", "m").Replace("min", "m").Replace("hours", "h").Replace("hour", "h");
        if (int.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)) return n is > 0 and <= 600 ? n : null; long total = 0; var cur = "";
        foreach (var c in t) { if (char.IsAsciiDigit(c)) { cur += c; continue; } if (c is not ('h' or 'm') || !int.TryParse(cur, out var k)) return null; total += c == 'h' ? k * 60L : k; cur = ""; }
        return cur == "" && total is > 0 and <= 600 ? (int)total : null;
    }
}
/// Small calculator: + - * / ^ % and brackets.
public static class Maths {
    public static double? Eval(string s) {
        var c = s.Replace(",", "").Replace("x", "*").Replace("×", "*").Replace("÷", "/").Replace(" ", ""); int i = 0, deep = 0; bool bad = false;
        if (c.Length > 500 || !c.Any(char.IsAsciiDigit) || !c.Any("+-*/^%".Contains) || !c.All(x => char.IsAsciiDigit(x) || "+-*/^%().".Contains(x))) return null;
        double Atom() {
            if (i >= c.Length || ++deep > 200) { bad = true; return 0; }
            if (c[i] == '-') { i++; return -Power(); }
            if (c[i] == '(') { i++; var v = Sum(); if (i < c.Length && c[i] == ')') i++; else bad = true; return v; }
            int a = i; while (i < c.Length && (char.IsAsciiDigit(c[i]) || c[i] == '.')) i++;
            if (double.TryParse(c[a..i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n)) return n; bad = true; return 0;
        }
        double Percent() { var v = Atom(); while (i < c.Length && c[i] == '%' && (i + 1 == c.Length || "+-*/)".Contains(c[i + 1]))) { v /= 100; i++; } return v; }
        double Power() { var b = Percent(); if (i < c.Length && c[i] == '^') { i++; return Math.Pow(b, Power()); } return b; }
        double Product() { var v = Power(); while (i < c.Length && "*/%".Contains(c[i])) { var o = c[i++]; var r = Power(); v = o == '*' ? v * r : o == '/' ? v / r : v % r; } return v; }
        double Sum() { var v = Product(); while (i < c.Length && "+-".Contains(c[i])) { var o = c[i++]; var r = Product(); v = o == '+' ? v + r : v - r; } return v; }
        var x = Sum(); return bad || i != c.Length || !double.IsFinite(x) ? null : x;
    }
    /// "1,610.5", with so many places at most.
    public static string Show(double v, int places) => Math.Round(v, places).ToString("#,##0." + new string('#', places), CultureInfo.InvariantCulture);
}

// Reply: what a sentence means while a question is open. Only a clear yes counts as yes.
namespace Blinkline;

public static class Reply {
    /// Change: it says what you want instead. Other: a new request. Vague: a word that could mean yes, but isn't enough here.
    public enum Means { Yes, No, Other, Change, Vague }
    /// An "okay" may come from anyone in the room, so for money and for what can't be undone it takes the word itself. Null: just talk, the question stays.
    /// world: the apps that are there, see Reflex.
    public static Means? Of(string t, Guard.Kind k, bool live = true, Reflex.World? world = null) {
        string p = Text.Plain(t); int n = p.Parts(' ').Length; if (n == 0) return null; bool hit(string r) => Like.Hit(r, p); bool sure(string r) => Sure.Hit(r, p);
        bool no = hit("\\b(no|nope|don t|dont|do not|stop|cancel|wait|nahi|nahin|mat|ruko)\\b|नहीं|मत|रुको"), more = hit("\\b(but|change|instead|first|make it|add|remove|lekin|badal|badlo)\\b|लेकिन|बदल");          // "yes, but change Friday to Monday" is not a yes
        if (k != Guard.Kind.Pay && n < 9 && sure("^((yes|yeah|yep|yup|yah|yess|yas|haan|sure|ok|okay|please|of course|go ahead|proceed|do it|do that|run it|run this|run that|you can|now|ji|just|and|allow it|fine|that s fine) ?)+$") && sure("\\b(yes|yeah|yep|yup|yah|yess|yas|haan|sure|of course|go ahead|proceed)\\b")) return Means.Yes;
        if (hit("^(know|nah|naa|naah|noh|no way)$")) return Means.No;          // how a short no often arrives
        if (hit("\\b(don t|dont|do not|stop|never)\\b.*\\b(ask\\w*|permission)\\b") && !hit("^(no|nope)\\b")) return null;          // about the asking, not about this step. See Leave
        if (more && n > 2) return Means.Change; if (no) return n <= 5 ? Means.No : Means.Change;
        string act = k switch { Guard.Kind.Pay => "pay|buy|order|confirm|kar do", Guard.Kind.Lose => "delete|remove|erase|discard|replace|clear|hata do|empty|log out|restart|shut down|kar do", Guard.Kind.Run => "run|open|start|chalao|kar do", Guard.Kind.Trust => "allow|accept|agree|approve|install|kar do", _ => "send|post|submit|publish|bhej do|bhejo|bhej" };
        const string small = "(it|this|that|the|my|now|please|message|mail|email|reply|post|comment|to|him|her|them|file|files|order|all|haan|yes|yeah|ok|okay|sure|ji|just|so|then|and|go ahead|do it)", word = "(yes|yes please|yep|haan|haan ji|ji haan|ha|go ahead|do it|sure|yes do it|हाँ|हां|जी|जी हाँ)";
        if (sure($"^({small} )*({act})( {small})*$") && (n <= 6 || hit("^(send|delete|pay|run)\\b") && n <= 5)) return Means.Yes;
        if (sure($"^({word} ?)+( (please|now|ji|it))*$")) return k != Guard.Kind.Pay || !live || sure("\\b(yes|haan|go ahead|do it)\\b|हाँ|हां") ? Means.Yes : Means.Vague;
        if (sure("^((yeah|ok|okay|right|theek hai|thik hai|ठीक है) ?)+(please|now)?$")) return live ? Means.Vague : Means.Yes;
        return Reflex.All(t, world) != null || AsksFor(t) ? Means.Other : null;
    }
    /// Is the answer complete? As soon as your voice stops, and a clear yes or no even while something else in the room goes on.
    public static bool Answered(string t, Guard.Kind k, double voice, double words) {
        bool hit(string r) => Like.Hit(r, Text.Plain(t));
        // "Yes, don't …" goes on, and a yes alone often does too: "yes, don't ask me again".
        if (hit("\\b(don t|dont|do not|don t ask|dont ask|do not ask|stop|without|and|never)$") && (voice < 1.2 || words < 1)) return false; if (hit("^(yes|yeah|yep|yup|ok|okay|haan)$") && words < 0.7) return false;
        if (hit("^(yes|yeah|yep|yup|ok|okay|haan)( to| do| for)?$") && voice < 0.35 && words < 1.3) return false;          // still talking
        if (voice > 0.35 && words > 0.25) return true; if (words <= 0.6) return false; return Leave.Given(t) || Of(t, k) is Means.Yes or Means.No;
    }
    /// A plain yes is enough for everything but money. There, while the microphone stays open, the answer names it unless you asked for just that, because anyone in the room can say yes.
    public static bool Enough(string t, Guard.Kind k, string asked) {
        if (k != Guard.Kind.Pay) return true; const string w = "pay|buy|order|purchase|book|subscribe|upgrade|donate|recharge|kharid\\w*";
        static bool hit(string s, string r) => Sure.Hit($"\\b({r})\\b", Text.Plain(s)); return hit(t, w + "|do it|kar do") || hit(asked, w);
    }
    /// Does it begin like something you'd say to a helper?
    public static bool AsksFor(string t) => Like.Hit("^(open|click|go to|go back|show|close|search|find|type|write|read|scroll|play|pause|stop|start|send|reply|tell me|turn|set|take|make|create|delete|move|copy|paste|press|select|switch|check|remind|summari[sz]e|translate|what|whats|what's|when|where|who|how|which|why|is there|are there|can you|could you)\\b|\\b(kholo|khol do|dikhao|batao|bata do|karo|kar do|likho|bhejo|chalao|band karo)$", Reflex.Tidy(t));
}

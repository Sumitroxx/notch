// Leave: which commands in a terminal are harmless, and what "don't ask me again" allows for the rest of a task.
// Whatever isn't recognized here is asked as before. Only text, no screen: the checks test all of it.
// A line may land in PowerShell, in cmd or in bash (Git, WSL), and nobody can be sure which. So it has to be harmless in all three, and one way of reading it that isn't is enough to ask.
using System.Text.RegularExpressions;
namespace Blinkline;

public static class Shell {
    static bool Hit(string p, string s) => Like.Hit(p, s);
    /// Places and words that stand for secrets. What a command prints is read by Claude, so showing them isn't harmless.
    const string Secrets = "\\.(ssh|aws|gnupg|kube|docker|netrc|npmrc|pypirc|env|pgpass|config|password-store)|/dev/|/etc/|/private/|library/|keychain|id_(rsa|ed25519|ecdsa|dsa)|\\.(pem|key|p12|pfx|kdbx|keystore)\\b|history|cookie|credential|secret|passw|passcode|passphrase|token|api.?key|private.?key|recovery|wallet|seed";
    /// The same on Windows: where programs keep sign-ins, the hives of the registry, browser profiles, variables, and the drives of PowerShell that aren't drives. "PROGRA~1" is another name for a folder, and \\server sends your sign-in there.
    const string Here = @"|appdata|application data|local settings|ntuser|usrclass|config[\\/]+(sam|security|system)\b|system32[\\/]+config|program ?data|user data|login data|web data|local state|logins\.json|(key|cert)[3-9]\.db|(chrome|edge|brave\S*|firefox|mozilla|vivaldi|opera\S*)[\\/]+(user|profiles)|keepass|\.kdb|\.(ppk|rdp|ovpn|jks|pvk)\b|unattend|sysprep|\bvault\b|\bdpapi|(?<!\bhead)~[0-9]|shell:|\b(env|variable|hk(lm|cu|cr|u|cc)|cert|function|alias|wsman|registry|microsoft\.\w+\.\w+) *:|hkey_|%[^%\s]+%|\$env\b|(^|[\s""'=,(])(\\\\|//)[\w.?]|shadowcopy|[\\/]proc[\\/]|\.git[\\/]+config\b|appsettings|web\.config|wp-config|::\$|globalroot";
    /// Quotes, carets and backslashes may cut a word in two without changing it, so it is looked at with and without them.
    static bool Private(string s) => Hit(Secrets + Here, s) || Hit(Secrets + Here, Like.Swap(s, "[\"'`^]", "").Replace('\\', '/')) || Hit(Secrets + Here, Like.Swap(s, "[\"'`^\\\\]", ""));

    /// The parts of a line, each as its words. Null: there is something in it that can do more than call a program by its name.
    public static List<string[]>? Parts(string line) => Split(line)?.Select(p => p.w).ToList();
    /// pipe: it gets what the one before it prints.
    static List<(string[] w, bool pipe)>? Split(string line) {
        if (line.Length >= 400 || line.Any(c => c < 32 || c > 126) || Hit("[$`;<>(){}!^#%\\[\\]=]|(^|\\s)[@,]", Like.Swap(line, "--?[a-z-]+=[a-z0-9.,/_-]+", "", true))) return null;
        // Two backslashes are another computer. One before a quote, a space or a sign means something else in each shell.
        if (Hit(@"\\[\\""' |&]", line)) return null;
        var all = new List<(string[], bool)>(); var now = new List<string>(); string word = "", l = line + " "; char? open = null; bool has = false, pipe = false; void close() { if (has) { now.Add(word); word = ""; has = false; } }
        for (int i = 0; i < l.Length; i++) {
            char c = l[i]; if (open is { } q) { if (c == q) open = null; else if (q == '\'' && c is '|' or '&' or '"' && q == '\'') return null; else word += c; continue; }          // for cmd a single quote is no quote at all
            switch (c) {
                case '"' or '\'': open = c; has = true; break;
                case ' ': close(); break;
                case '|' or '&':
                    close(); bool two = i + 1 < l.Length && l[i + 1] == c; if (c == '&' && !two || now.Count == 0) return null; all.Add(([.. now], pipe)); now = []; pipe = !two; if (two) i++; break;
                default: word += c; has = true; break;
            }
        }
        if (open != null || now.Count == 0) return null; all.Add(([.. now], pipe)); return all;
    }
    /// It only looks, or makes an empty folder. A list of what is known, not of what is forbidden.
    /// cmd: the line stands in cmd.exe. That one starts a git.bat from the folder it is in before the real git, so there only its own words count.
    public static bool Safe(string text, bool cmd = false) {
        var l = text.Split('\n').Select(x => x.Trim(' ', '\t', '\r')).Where(x => x != "").ToArray(); if (l.Length is 0 or > 6) return false;
        return l.All(x => !Private(x) && Split(x) is { } p && p.All(y => !Private(string.Join(' ', y.w)) && One(y.w, y.pipe, cmd)));
    }
    static readonly HashSet<string> own = [.. "dir cd chdir echo type ver vol date time cls md mkdir".Split(' ')];
    /// Files whose text is meant to be read. With a star before anything else a hidden .env could be among them: PowerShell and cmd don't leave those out.
    static bool Open(IEnumerable<string> rest) => rest.All(x => !Hit("[*?]", x) || !Hit(@"(^|[\\/])\.[^\\/]*[*?]", x) && Sure.Hit(@"^[^*?]*\*[\w-]*\.(md|txt|log|html?|css|jsx?|tsx?|cs|py|swift|rs|go|java|c|h|cpp|srt|vtt)$", x));
    static bool One(string[] w, bool pipe, bool cmd) {
        string n = w[0].ToLowerInvariant(); if (n.Closes(".exe")) n = n[..^4]; var a = w[1..]; string[] flags = [.. a.Where(x => x.StartsWith('-'))], rest = [.. a.Where(x => !x.StartsWith('-'))]; bool star = a.Any(x => Hit("[*?]", x));
        bool only(string p) => flags.All(x => Sure.Hit($"^({p})$", x)); bool all(string p) => a.All(x => Sure.Hit($"^({p})$", x)); bool plain = rest.All(x => Sure.Hit("^[\\w.,*-]+$", x));
        if (cmd && !own.Contains(n)) return false;
        switch (n) {
            case "pwd" or "uptime" or "sw_vers" or "clear" or "cls" or "uname" or "id": return rest.Length == 0 && only("-[a-zA-Z]+");
            case "whoami": return rest.All(x => Sure.Hit("^/(all|user|groups|priv|upn|fqdn|nh)$", x)) && only("-[a-zA-Z]+");
            case "date": return a is ["/t" or "/T"] || rest.Length == 0 && only("-[a-zA-Z]+");
            case "time": return a is ["/t" or "/T"];
            case "ver" or "vol" or "systeminfo" or "hostname" or "get-location" or "gl" or "clear-host" or "get-host" or "get-computerinfo" or "get-timezone" or "get-culture": return a.Length == 0;
            case "cd" or "chdir" or "sl" or "set-location": return !star && a.Length < 4;
            case "ls" or "dir" or "gci" or "get-childitem" or "echo" or "write-output" or "wc" or "du" or "df" or "stat" or "basename" or "dirname" or "which" or "where" or "mkdir" or "md" or "tree" or "get-date" or "test-path" or "get-item" or "gi" or "get-command" or "gcm": return true;
            // "dir | type" reads every file that dir names, so not behind a pipe.
            case "cat" or "type" or "gc" or "get-content": return !pipe && rest.Length > 0 && Open(rest);
            case "head" or "tail" or "nl" or "cut" or "more": return (pipe || rest.Length > 0) && Open(rest);
            case "file": return only("-[bihLs]+");
            case "grep" or "egrep" or "fgrep": // Through whole folders only for real words, or it shows every file there is, the hidden ones too.
                bool deep = flags.Any(x => x.Starts("--") ? Hit("recursive", x) : Hit("r", x)); return only("-[rRnilcowvEHhs]+|-[mABC]\\d+|--(recursive|ignore-case|line-number|count)") && !(deep && (flags.Any(x => Hit("v", x)) || !Sure.Hit("[a-z0-9]{3}", rest.FirstOrDefault() ?? "")));
            case "findstr": {
                var f = a.Where(x => x.StartsWith('/')).ToArray(); var r = a.Where(x => !x.StartsWith('/')).ToArray(); var c = f.FirstOrDefault(x => Hit("^/c:", x)); var files = c == null ? r.Skip(1) : r;
                return flags.Length == 0 && f.All(x => Sure.Hit(pipe ? "^/([beilnrvx]+|c:.+)$" : "^/([beilnrsxm]+|c:.+)$", x)) && (c == null || !Hit("^/c:.*/", c)) && (pipe || Sure.Hit("[a-z0-9]{3}", c?[3..] ?? r.FirstOrDefault() ?? "")) && Open(files); }
            case "select-string" or "sls": return !pipe && only("-(pattern|path|simplematch|casesensitive|list|quiet|context|allmatches)") && Sure.Hit("[a-z0-9]{3}", rest.FirstOrDefault() ?? "") && Open(rest.Skip(1));
            case "sort" or "sort-object": return !star && rest.All(x => !x.Contains('/') || Sure.Hit(@"^/(r|\+[0-9]+)$", x)) && only("-[nrufhkbdt0-9,]+" + "|-(property|descending|unique|casesensitive)");
            case "uniq" or "get-unique" or "gu": return rest.Length == 0 && only("-[cdui]+");
            case "select-object" or "select" or "measure-object" or "measure" or "group-object" or "group" or "format-table" or "ft" or "format-list" or "fl" or "format-wide" or "fw" or "out-string" or "out-host": return pipe;
            case "ps": return a is [] or ["aux"] or ["-ef"] or ["-A"] || a.Length == 2 && Sure.Hit("^-(name|id)$", a[0]) && plain;
            case "get-process" or "gps" or "get-service" or "gsv": return plain && only("-(name|id|displayname)");
            case "tasklist": return all("/(v|svc|nh)");
            case "ipconfig": return all("/all");
            case "find": return flags.All(x => Sure.Hit("^-(name|iname|path|ipath|type|maxdepth|mindepth|size|mtime|mmin|newer|not|or|o|and|a|print|empty)$", x) || Sure.Hit("^-\\d+[a-zA-Z]?$", x)) && a.Select((x, i) => i > 0 && Sure.Hit("^-i?(name|path)$", a[i - 1]) || Open([x])).All(x => x);
            case "git": {
                if (a.Length == 0 || star) return false; var f = a[1..]; bool fine = f.All(x => !x.StartsWith('-') || Sure.Hit("^(-\\d+|-n|-[svabp]|-vv|--(short|branch|oneline|stat|name-only|name-status|cached|staged|all|graph|decorate|porcelain|shortstat|show-toplevel|abbrev-ref))$", x));
                return a[0] switch { "status" or "log" or "diff" or "show" or "ls-files" or "rev-parse" => fine, "branch" or "remote" or "tag" => fine && f.All(x => x is "-a" or "-v" or "-vv" or "--all" or "--show-current"), "--version" => a.Length == 1, _ => false }; }
            case "winget": return a is ["--version" or "-v" or "--info"] || a.Length > 0 && a[0] is "list" or "search" && a.Length > 0 && plain && only("--(name|id|exact|source|count|upgrade-available)|-[qens]");
            case "choco" or "scoop": return a is ["list" or "--version"];
            case "brew": return a is ["list" or "--version" or "outdated"];
            case "dotnet": return a is ["--version" or "--info" or "--list-sdks" or "--list-runtimes"];
            case "pwsh": return a is ["--version"];
            case "node" or "npm" or "npx" or "python" or "python3" or "py" or "pip" or "pip3" or "ruby" or "swift" or "swiftc" or "go" or "cargo" or "rustc" or "java" or "gh" or "ffmpeg" or "claude" or "make" or "yarn" or "pnpm" or "xcodebuild" or "code" or "cursor" or "uv" or "deno" or "bun" or "php":
                return a is ["--version" or "-version" or "-V"] || n is "node" or "npm" && a is ["-v"] || n == "go" && a is ["version"];
            default: return false;
        }
    }

    /// Where a command begins, also behind "start", in front of it a path, and with the signs that cmd skips: "@del", ",del".
    const string Begin = @"(?m)(^|[;&|({]|\b(xargs|time|nohup|command|exec|call|start|saps|do|else|then)(\s+/\w+)*\s)[\s,;=@]*(\w+=\S*\s+)*(\S*/)?", Stop = @"(\.(exe|com|cmd|bat|ps1))?(?![\w-]|\.\w)";
    static readonly string[] graves = [
        // what the PC version knows
        "[`]|\\(\\)|\\$\\(|\\$\\{?[a-z_@*0-9]|<\\(|\\|&|(^|[^0-9&>])>(?!>)(?! ?/dev/null| ?&)",
        "(^|[^a-z0-9_.-])(rm|rmdir|unlink|srm|shred|truncate|sudo|doas|dd|mkfs\\w*|newfs\\w*|diskutil|hdiutil|fdisk|chmod|chown|chflags|xattr|pbpaste|ln|mv|kill|killall|pkill|launchctl|crontab|osascript|spctl|csrutil|tccutil|systemsetup|networksetup|scutil|dscl|pmset|nvram|softwareupdate|plutil|shutdown|reboot|halt|passwd|visudo|ssh\\S*|scp|sftp|rsync|ftp|telnet|nc|ncat|netcat|socat|ngrok|cloudflared|sendmail|eval|exec|xargs|tee|base64|xxd|openssl|gpg|printenv|aws|gcloud|az|kubectl|helm|terraform|pulumi|ansible\\S*|docker|podman|vercel|netlify|heroku|flyctl|firebase|wrangler|supabase|stripe|psql|mysql|sqlite3|mongo\\S*|redis-cli|blinkline)($|[^a-z0-9_.-])".Replace("($|[^a-z0-9_.-])", @"(\.(exe|com|cmd|bat|ps1))?($|[^a-z0-9_.-])"),
        // These are ordinary words too: "git commit -m 'look at this'" isn't the program at.
        "(?m)(^|[;&|(]|\\b(xargs|time|nohup|command|exec)\\s)\\s*(\\w+=\\S*\\s+)*(\\S*/)?(su|trash|at|security|profiles|defaults|env|export|set|source|alias|mail|fly|installer|asr)(\\s|$)",
        "(^|\\s)(curl|wget)\\b.*(\\s-[a-z]*[dftuxo]|--(data|form|upload|request|post|header|user|output)|\\|)|\\|\\s*(ba|z|da|k)?sh\\b|\\|\\s*(python|perl|ruby|node|php)|\\b(python|python3|perl|ruby|node|php|ba?sh|zsh|sh|osascript|swift) +-[a-z]*[cer]\\b",
        "(^|\\s)-{1,2}(delete|exec\\w*|ok|force\\S*|hard|prune|purge|all-yes|no-verify|mirror)\\b|\\s-f\\b|\\bgit\\b.*\\b(push|clean|reset|checkout|restore|rebase|filter\\S*|gc|config|stash)\\b|\\bbranch\\b.* -d\\b|\\bgh\\b.*\\b(create|delete|edit|merge|close|api|auth|secret|release|transfer|archive)\\b|\\b(npm|yarn|pnpm|cargo|gem|twine|pod|poetry)\\b.*\\b(publish|push|upload|unpublish|login|adduser|owner)\\b|\\b(uninstall|unlink|deploy|destroy|drop|wipe|erase|publish|release|production|prod)\\b|\\b(purchase|payment|checkout|billing)\\b|(^|[;&| ])\\. ",
        // deleting, disks, the registry, services, accounts and the rights to them
        @"(^|[^a-z0-9_.-])(del|erase|rd|diskpart|regedit|regedt32|regini|schtasks|runas|gsudo|psexec\w*|taskkill|tskill|logoff|icacls|cacls|xcacls|takeown|cipher|vssadmin|wbadmin|bcdedit|bcdboot|bootrec|bootsect|fsutil|sdelete\w*|cmdkey|vaultcmd|setx|secedit|auditpol|reagentc|manage-bde|pnputil|wevtutil|dism|netsh|nltest|klist|mountvol|esentutl|ntdsutil)(\.(exe|com|cmd|bat))?(?![\w-]|\.\w)|\brobocopy\b.*\s/(mir|purge|mov|move)\b",
        // what runs or fetches something else, or hides what it does
        @"(^|[^a-z0-9_.-])(powershell|pwsh|powershell_ise|iex|invoke-expression|cscript|wscript|mshta|rundll32|regsvr32|regasm|regsvcs|installutil|msiexec|wmic|certutil|bitsadmin|forfiles|hh|odbcconf|cmstp|msbuild|csc|msdt|pcalua|winrs|winrm)(\.(exe|com))?(?![\w-]|\.\w)",
        @"(^|[\s;&|=({@,])cmd(\s|$|/[a-z]\b)|\bcmd\.exe|comspec|-enc\w*\b|\s-e[nc]?\s+[a-z0-9+/=]{16,}|-(executionpolicy|ex\w*pol\w*|ep) |frombase64",
        @"\b(remove-item\w*|clear-content|clear-recyclebin|stop-process|stop-service|set-executionpolicy|set-service|set-item\w*|restart-computer|stop-computer|(add|set|remove)-mppreference|get-credential|start-bitstransfer|enable-psremoting|format-volume)\b",
        @"(^|[^a-z0-9_.-])(tftp|chkdsk|defrag|compact|route|rwinsta|tsdiscon|mstsc|verifier|slmgr|iscsicpl|fodhelper|computerdefaults|sdclt|wsreset|eventvwr|mavinject|presentationhost|ieexec|addinprocess\d*|xwizard|systemproperties\w+|useraccountcontrolsettings|logman|eventcreate|[\w-]+\.(msc|cpl))(\.(exe|vbs|com))?(?=$|[\s;|&])",
        // a whole program written into the line, and packages or settings that reach others
        @"\b(bash|sh|zsh|dash|py|python[\d.]*|node|deno|bun|perl|ruby|php)(\.exe)?\s([^\n;|&]*\s)?(-[a-z]*[ce]|-p|-r|--(eval|print|command))(\s|=|$)|\bnuget\s+(push|delete)\b|\bwinget\s+(import|configure|settings|source)\b",
        // Writing where Windows and the programs live.
        @"\b(copy|xcopy|robocopy|cp|cpi|copy-item|add-content|ac|new-item|ni|md|mkdir|tar|expand|expand-archive)\b[^\n]*(\b[a-z]:/(windows|program ?files)|system32)",
        // The verbs of PowerShell that change something, where a command stands. New-Item, Copy-Item and Add-Content are what touch, cp and >> are.
        Begin + @"(remove|clear(?!-host\b)|set(?!-location\b)|stop|restart|suspend|resume|disable|enable|uninstall|unregister|register|revoke|grant|invoke(?!-(webrequest|restmethod)\b)|add(?!-content\b)|send|publish|unpublish|enter|exit|debug|mount|dismount|initialize|resize|repair|reset|restore|rename|move|unblock|block|protect|unprotect|read|tee|save|import(?!-csv\b)|export|start(?!-(sleep|process)\b)|new(?!-(item|guid|timespan)\b)|out(?!-(string|host|null)\b)|update|switch|sync|checkpoint|foreach|where|format(?!-(table|list|wide|custom|hex)\b)|convertfrom)-[a-z]",
        Begin + @"get-(credential|clipboard|wmiobject|ciminstance|history|variable|itemproperty\w*)\b",
        // short names, and words that mean something else in a sentence
        Begin + @"(format|move|ren|rename|label|reg|sc|net1?|if|for|foreach|while|until|switch|function|filter|trap|r|h|ri|rp|rv|rni|rnp|mi|mp|si|sp|sv|sal|nal|ndr|rdr|cli|clc|clp|clv|icm|ihy|ghy|ipmo|rmo|ipal|epal|epcsv|spps|spsv|sasv|sajb|rcjb|nsn|etsn|rsn|trcm|iwmi|rwmi|swmi|gwmi|gcb|scb|clip|wt|control|attrib|subst|mklink|assoc|ftype|replace|path|doskey|msg|powercfg|gpupdate|tzutil|w32tm|gp|gpv)" + Stop,
        @"\b(start(-process)?|saps)\b.*\s-(verb|cred\w*)\b|\bconvert\s+\w:|\bwsl\b.*\s(-u|--(user|unregister|shutdown|terminate|import\S*|export|mount|unmount|set-\S+|install|uninstall|manage))\b|-itemtype\s+(sym|hard|junc)|\s-fo(r|rc)?\b|\s/(y|purge|mir)\b",
        // Only fetching a page is harmless. With anything else it may send something, or put a file somewhere.
        @"\b(iwr|irm|invoke-webrequest|invoke-restmethod)\b[^\n]*(\s-(?!(uri|useb\w*|timeoutsec)\b)[a-z]|\|)",
        // what PowerShell and cmd work out before they run it
        @"(?m)%[^%\s]+%|%~|(^|\|)\s*[%?]\s*\S|![\w]+!|(^|[;|({=]|&&)\s*&(?!&)|(^|[\s;|&=,(])\[[\w.]+\]|\s@\w+(\s|$)|\]::"];
    /// Asked even after "don't ask me again": what deletes, needs the administrator, opens the PC, reaches others, or hides what it does.
    public static bool Grave(string text) {
        var x = text.Replace("\r\n", "\n").Replace('\r', '\n'); if (x.Any(c => c > 126 || c < 32 && c is not ('\n' or '\t')) || Private(x)) return true;
        var calm = Like.Swap(x, @"[0-9*]?>>?\s*(\$null|nul)(?=$|[\s;|&])", " ", true);          // thrown away, not written
        // Brackets call something in PowerShell, and a caret or a backtick hides a letter. In quotes they are only text, where the quotes are certain.
        string bare = calm.Count(c => c == '"') % 2 == 0 && calm.Count(c => c == '\'') % 2 == 0 ? Like.Swap(calm, "\"[^\"]*\"|'[^']*'", "q") : calm; if (Hit("[(){}^]", bare) || calm.Contains('`')) return true;
        // r"m" is rm too, and so is r\m in bash. Elsewhere the backslash belongs to a path.
        var flat = Like.Swap(calm, "[\"'^]", ""); string slash = flat.Replace('\\', '/'), none = flat.Replace("\\\n", "").Replace("\\", "");
        return Hit("(^|[^>])>(?!>)(?! ?/dev/null| ?&[0-9-])", flat) || graves.Any(p => Hit(p, slash) || none != slash && Hit(p, none));
    }

    /// A file in your own folder: ~\Desktop\list.txt or C:\Users\me\list.txt.
    const string File = @"(?<f>(?:~[\\/]|[a-z]:[\\/]users[\\/](?!(?:public|default|all)\b)[a-z0-9_-]+(?:\.[a-z0-9_-]+)*[\\/])[a-z0-9_][a-z0-9_-]*(?:[.\\/][a-z0-9_-]+)*)(?=$|\s|;)", Clip = "(?:pbpaste|get-clipboard|gcb)(?: -raw)?", Into = @"(?:set-content|sc|out-file)(?: -(?:path|filepath|literalpath))? ";
    /// Without the parts that only write a new file in your own folder. exists: is there something already? Then it would be overwritten, and that stays grave.
    public static string Eased(string text, Func<string, bool> exists) {
        var made = new List<string>();
        var s = Like.Of($"(?<k>^|[;&|] ?)(?:(?:{Clip} )? ?(?<![0-9&>])> ?|{Clip} ?\\| ?{Into}|(?<!\\| ?){Into}){File}|(?:(?<![0-9&>])> ?|\\| ?{Into}){File}", true).Replace(text, m => {
            var p = m.Groups["f"].Value; var q = p.Replace('\\', '/');
            if (q.Contains("/.") || Hit("^~/(library|applications)(/|$)|/(windows)?powershell(/|$)|/startup(/|$)", q) || Private(p) || exists(p)) return m.Value;
            made.Add(Sure.Last(p)); return m.Groups["k"].Success ? "; echo " : " ";
        });
        // Looking at the new file is fine. Running it isn't, so then nothing is eased.
        foreach (var f in made) foreach (Match m in Like.Of($"(?<![\\w.-]){Regex.Escape(f)}(?![\\w-])", true).Matches(s)) if (!Sure.Hit(@"(^|[;&|\n]\s*)(wc|cat|type|gc|get-content|ls|dir|head|tail)( -\w+)* ([^\s;|&]*[\\/])?$", s[..m.Index])) return text;
        return s;
    }

    /// Is there nothing on that line but the prompt and what Blinky typed? Somebody may have begun a line there, or another program waits for an answer.
    public static string? Before(string? tail, string typed) {
        static string bare(string s) => s.Replace('\u00a0', ' ').Trim(' ', '\t', '\r'); static string tight(string s) => s.Replace(" ", "");
        var l = (tail ?? "").Split('\n').Select(bare).Where(x => x != "").ToArray(); if (l.Length == 0) return null; string line = l[^1], t = bare(typed), want = tight(t);
        // Some prompts show the time or a mark at the right edge. Nothing in it may be able to do something.
        if ((want == "" || !tight(line).Closes(want)) && Like.Of("\\s{3,}[\\w:./%~✓✔✘ -]{1,40}$", true).Match(line) is { Success: true } r) line = line[..r.Index];
        // A long command goes over several lines, and the breaks may be in the text. They count only inside the command itself.
        foreach (var x in l[..^1].TakeLast(7).Reverse()) { var have = tight(line); if (have.Length >= want.Length || !want.Closes(have)) break; line = x + line; }
        if (!tight(line).Closes(want)) return null; int left = want.Length, end = line.Length; while (left > 0) if (line[--end] != ' ') left--;
        return bare(line[..end]);
    }
    /// The prompts of PowerShell and cmd, with the name of an environment in front: "(.venv) PS C:\site>", "C:\Users\me>". ">>" goes on with a line that isn't finished, so it is none.
    const string Env = @"^(\([\w .@/\\:-]{1,60}\) ?)?", Win = Env + @"(PS( ([a-z]:\\[^<>|*?""]*|~[^<>|*?""]*))?|[a-z]:\\[^<>|*?""/]*)>$";
    /// signs: the ends of unusual prompts after which you already said yes to a command.
    public static bool Ready(string? tail, string typed, IReadOnlySet<string>? signs = null) {
        if (Before(tail, typed) is not { } p || p.Closes(">>")) return false;
        return Sure.Hit(Win, p) || Sure.Hit("^[^>%$❯➜✗λ]{0,120}[%$❯λ]$|^➜ +\\S+( git:\\(\\S+\\))?( ✗)?$|^[^>%$❯➜✗λ]{0,120}✗$", p)
            || Sign(p) is { } s && signs?.Contains(s) == true && !Hit("[;|&]|\\b(sudo|rm|quote|dquote|pipe|heredoc|cmdsubst)\\b" + "|\\b(del|erase|rd|ri|remove-item|format|iex|reg)\\b|>.*>", p);
    }
    /// Does cmd.exe wait there? See Safe.
    public static bool Cmd(string? tail, string typed) => Before(tail, typed) is { } p && Hit(Env + @"[a-z]:\\[^>]*>$", p);
    /// The mark at the end of a prompt. Letters and digits are none, "#" is the administrator's, and ">" alone also stands before a line that goes on.
    public static string? Sign(string? p) { if (string.IsNullOrEmpty(p) || p.Length >= 160 || p.Closes(">>")) return null; char c = p[^1]; return char.IsLetterOrDigit(c) || "#\"'?:)],.".Contains(c) || c == '>' && !Hit(@"[@~/\\]", p) ? null : c.ToString(); }
}

/// "Don't ask me again" in the middle of a task. It counts for the rest of that task, and only when you said it yourself at the PC.
public static class Leave {
    static bool Hit(string p, string s) => Like.Hit(p, s);
    static string Plain(string t) => string.Join(' ', Like.Swap(t.ToLowerInvariant().Replace('’', '\''), @"[^\p{L}\p{M}\p{N}'?]+", " ").Parts(' '));
    const string ask = "(ask|asking|bother|bothering|check with|checking with|wait for|waiting for|need|request|requesting)";
    /// Words to somebody else, a question, or only a part of the matter.
    const string not = "^(\\w+ ){0,3}(type|write|send|say|tell|text|message|reply|answer|paste|note|remember|search|find)\\b|\\?|^(why|what|how|when|did|do you|does|should|can you explain)\\b|\\b(if|unless|until|except|tomorrow|but (do )?ask|agar|jab tak)\\b";
    public static bool Given(string t) {
        var p = Plain(t); if (Hit(not, p) || Withdrawn(t)) return false; bool hit(string r) => Sure.Hit(r, p);
        if (hit("\\b(yes|yeah|ok|okay|allow|approve|accept|haan) (to |for )?(all|everything|all of (them|it|these|those)|every (one|box|step|command|time)|sab|sabko)( (of them|the rest|boxes|commands|steps|please|now))*$|\\byes to all\\b")) return true;
        if (hit("\\b(don't|dont|do not|stop|never) (ask|asking|as|asked|us)( me)?( (this|that|it|the same( thing)?))?( (again|any ?more|every time))+\\b") || hit("\\b(don't|dont|do not|stop) (ask|asking)( me)?$") || hit("\\b(don't|dont|do not|stop|never) (show|showing)( me)? (this|that|the)( \\w+)?( (again|any ?more|every time))+\\b")) return true;
        return hit($"\\b(don't|dont|do not|stop|never|no need to|without|quit) (ever |always |keep |please )?{ask} (me|my|for|again|every|each|permission|approval|confirmation|any ?more)\\b(?! (about|to|what|which|for (?!(my |a |any )?(permission|approval|confirmation|yes|ok)\\b)))")
            || hit("\\b(don't|dont|do not|no) (need|have) to ask\\b|\\byou (don't|dont) (need|have) to ask\\b|\\b(don't|dont|do not) need (my|any) (permission|approval|yes)\\b|\\bno more (questions|asking|boxes|permissions?|prompts)\\b|\\b(stop|quit) (asking|with the) (questions|permissions?|boxes)\\b|\\b(do|run) (it |them )?all without\\b")
            || hit("\\b(you have|i give you|i'm giving you) (my |the |full |all )*permissions?\\b") || hit("\\b(mujh ?se |mujhse |baar baar |bar bar |phir se |dobara |permission )+(mat|na|nahi) (pucho|poocho|puchna|poochna|puchho|maango|mango|maangna)\\b|\\b(bina|without) (puche|pooche|puchhe)\\b") || hit("\\b(ab |aur )?(mat|na) (puch|pooch)\\w*|\\b(puch|pooch)\\w* (mat|band)\\b|^(haan |yes )?(sab|sabko|sabke liye|saare)( ko)?( ke liye)? (haan|yes|allow)\\b|मत पूछ|पूछना (मत|बंद)|(सब|सबको|सबके लिए) (हाँ|हां)|(मुझसे|मुझ से|बार बार|दोबारा|फिर से).{0,16}(मत|न) पूछ|बिना पूछे");
    }
    /// Only while a box is open, where nothing else can be meant: the way the recognizer often writes these words down.
    public static bool Sounds(string t) {
        var p = Plain(t); if (Hit("\\?|^(\\w+ ){0,2}(type|write|send|tell|text|message|paste)\\b|\\b(if|unless|until|first|before|but)\\b", p) || p.Parts(' ').Length >= 10) return false;
        return Sure.Hit("^((yes|yeah|yep|yup|ok|okay|sure|haan|please|blinky) )*(yes|yeah|yep|allow|approve|accept|ok|okay) (to|too|two|2|do|tu|for|the|them|it)? ?(all|oil|hall|ol|everything|always)( (of )?(them|it|these|those|please|now))?$|^(to all|for all|all of them|yes always|always|always yes|always allow)( please)?$", p)
            || Sure.Hit("\\b(don't|dont|don|do not|donot|donut|doughnut|dawn|down|not|no|never|stop|without)\\b.{0,14}\\b(ask\\w*|as|us|asc|ax|aks|task|tasks|mask|bask|ass|permission)\\b.{0,16}\\b(again|a gain|agen|against|any ?more|every ?time|gain)\\b", p)
            || Sure.Hit("^(yes |yeah |ok |okay |please )*(don't|dont|do not|donot|donut|stop|never) (ask\\w*|asc|ax|aks|task|mask)( me| my| for| permission)*$", p);
    }
    /// Clearly the other way round. "Ask me again" isn't: that is how a "don't" that got lost looks.
    public static bool Opposite(string t) => Withdrawn(t) && !Sure.Hit("^(yes |yeah |ok |okay |do |please )*ask me (again|every ?time|each time)( .*)?$", Plain(t));
    public const string Promise = "For this task and the next 30 minutes. I still ask before paying, deleting, publishing and writing to new people.";
    public static bool Withdrawn(string t) => Plain(t) is var p && Hit("^((ok|okay|please|now|and|from now on|no|wait|actually) )*(ask me|always ask|check with me)\\b|\\b(ask|check with) me (first|before|again before|every time|each time)\\b|\\bstart asking\\b|\\b(pehle|mujhse|mujh se) (pucho|poocho|puchna|poochna|puch lena)\\b", p) && !Sure.Hit("\\b(don't|dont|do not|stop|never|no need to|without)\\b.{0,16}\\bask", p);
    /// It says nothing else, so there is nothing to do but to go on.
    public static bool Only(string t) => Given(t) && Plain(t).Parts(' ').Length <= 14 && !Hit("\\b(and|then|also|aur|phir) (open|send|upload|post|delete|write|make|change|add|use|put|go to)\\b", Plain(t));
    /// Money, losing, going public, reaching others, secrets. Near one of these it asks all the same.
    /// These are sentences, so only what is announced counts: "nothing was pushed" is harmless, "shall I push it" isn't.
    public static bool Grave(string t) => Hit("\\b(pay(s|ing|ment)?|buy(s|ing)?|purchas(e|es|ing)|subscrib(e|es|ing)|checkout|charge (you|your)|delet(e|es|ing|ion)|eras(e|es|ing)|wip(e|es|ing)|overwrit(e|es|ing)|discard(s|ing)?|force.?push\\w*|push(es|ing)?|publish(es|ing)?|deploy(s|ing|ment)?|merg(e|es|ing)|releas(e|es|ing) (it|this|the|v?\\d)|go(es|ing)? (public|live)|public(ly)?|post(ing)? (it|this|that|to|on|the)|tweet\\w*|send(s|ing)?|e-?mail(s|ing)? (it|this|them|him|her|to|the|your)|invit(e|es|ing)|shar(e|es|ing) (it|this|your|the|with)|passwords?|passcode|api.?keys?|private keys?|access tokens?|secrets?|credentials?|sign(ing)? ?in|log(ging)? ?in|permanent(ly)?|irreversibl[ey]|(cannot|can ?not|can't|can’t) be undone|administrator|always allow|full access|all sites)\\b|\\b(will|would|to|gets?|gonna) be \\w* ?(paid|bought|deleted|erased|wiped|removed|overwritten|discarded|pushed|published|deployed|merged|released|posted|sent|shared)\\b|\\b(remov(e|es|ing)|replac(e|es|ing)|reset(s|ting)?)\\b.{0,30}\\b(files?|folders?|director(y|ies)|repo\\w*|accounts?|branch(es)?|data|database|everything|history)\\b|\\bsudo\\b|\\brm +-?\\w|\\bgit +(push|reset|clean|checkout|restore|rebase)\\b|\\bchmod\\b|\\bdiskutil\\b|\\|\\s*(ba|z)?sh\\b|[$€£₹] ?\\d|हटा|भेज|भुगतान", t)
        || Hit(@"\b(remove-item|clear-content|stop-process|set-itemproperty|invoke-expression|iex|diskpart|taskkill|icacls|takeown|schtasks|runas|bcdedit|vssadmin|regedit|registry|powershell|elevat(e|ed|ion)|run as admin\w*|admin rights|uac|execution ?policy|defender|recycle bin|shut(s|ting)? down|kill(s|ing)?)\b|\b(del|erase|rd|rmdir|ri) +[-/""']?\w|\breg +(add|delete|import)\b|\bformat +\w:|\bcmd(\.exe)? +/", t);
    /// A message nobody should send without looking.
    public static bool Secretive(string t) => Hit("\\b(passwords?|passcode|otp|cvv|pin( (code|number|is))|api.?key|private key|recovery (code|phrase|key)|seed phrase|card number|account number)\\b", t);
    /// Another assistant wants a yes for one step. talk: the end of what it wrote. Without it nobody knows what the yes is for.
    public static bool Agrees(string step, string label, string draft, string? talk) {
        if (talk == null || talk.Len() <= 20 || Grave(talk.Suf(900)) || Grave(draft)) return false; if (step == "key") return true;
        return step == "click" && Sure.Hit("^(allow( once| this time)?|approve( once)?|yes( ?,? .{0,40})?|proceed|continue|confirm|ok|okay|accept|run|\\d[.):]? .{1,60})$", label.Trim()) && !Grave(label) && !Hit("\\b(always|don.?t ask|session|every)\\b", label);
    }
    /// An assistant that runs in the terminal, such as Claude Code, shows a menu for each step: "Do you want to proceed?  ❯ 1. Yes". answer: what is pressed or typed, empty for Return.
    /// Only the plain yes to this one step, only at the very end of the window, and only when what it is for can be read and isn't grave.
    public static bool Menu(string? tail, string answer) {
        if (tail == null || answer.Trim().ToLowerInvariant() is not ("" or "1" or "y")) return false;
        var l = tail.Split('\n').Select(x => x.Replace('\u00a0', ' ').Trim([.. " │┃|╭╮╰╯─━╌", '\r'])).Where(x => x != "").ToArray();
        int y = Array.FindLastIndex(l, x => Sure.Hit("^[❯›>] ?1[.)] ?yes(, (proceed|allow once|just this once))?( \\(y\\))?$", x)); if (y < 0 || l.Length - y >= 9 || !l[(y + 1)..].All(x => Sure.Hit("^\\d[.)] |\\b(esc|escape|enter|tab|ctrl)\\b", x))) return false;
        int q = Array.FindLastIndex(l[..y], x => Sure.Hit("^(do you want|would you like|allow|proceed|approve)\\b.*\\?$", x)); if (q < 0 || y - q >= 4) return false;
        // A change to a file: its name is in the question, and what is in it may be anything.
        if (Hit("^do you want to (make this edit to|create|edit|write to) ", l[q])) return !Hit("/\\.|\\s\\.\\w|\\.(env|pem|key|command|plist)\\b|secret|credential|token|passw|library/|/etc/", l[q]) && !Hit(@"[\\/]\.|\.(bat|cmd|ps1|psm1|psd1|vbs|vbe|js[ef]|wsf|hta|reg|lnk|url|exe|dll|scr|com|cpl|msi)\b|appdata|powershell|startup|system32|program ?(files|data)", l[q]);
        int h = Array.FindLastIndex(l[..q], x => Sure.Hit("^(bash|zsh|shell|run|execute|powershell|pwsh|cmd)( command)?( \\(.*\\))?:?$|^running command", x)); if (h < 0 || q - h <= 1 || q - h >= 24) return false;
        return !Shell.Grave(string.Join("\n", l[(h + 1)..q].Where(x => !Sure.Hit("^this command requires approval$", x))));
    }
    /// The line where you write to such an assistant, with what Blinky typed in it.
    public static bool Chat(string? tail, string typed) {
        var l = (tail ?? "").Split('\n').Select(x => x.Replace('\u00a0', ' ').Trim(' ', '\t', '\r')).Where(x => x != "").TakeLast(9).ToArray(); var t = typed.Trim();
        if (t.Length < 2) return false; int i = Array.FindLastIndex(l, x => Sure.Hit("^[│┃]? ?[❯›>] ", x) && x.Contains(t.Cut(24))); if (i < 1) return false;
        return Sure.Hit("^[╭─━]{9,}", l[i - 1]) && l[(i + 1)..].Any(x => Sure.Hit("^[╰─━]{9,}", x)) && l[(i + 1)..].Any(x => Sure.Hit("shortcuts|auto-?accept|accept edits|plan mode|esc to interrupt|auto mode", x));
    }
    /// It asks for permission although you said not to. Which one, or what to write, is another matter.
    public static bool Begs(string said) => said.Contains('?') && !Grave(said) && !Hit("\\b(which|what|who|whom|where|when|how)\\b|\\bor\\b", said) && Sure.Hit("\\b(shall|should|can|may|could) i\\b|\\b(want|like) me to\\b|\\b(ok|okay|alright|fine) (if|to|with)\\b|^(proceed|continue|go (on|ahead)|run it|ready)\\b", said);
}

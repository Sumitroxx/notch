// SelfTest: runs every class in Core whose name ends in "Checks". The same checks run inside the app with --self-test.
using System.Reflection;
namespace Blinkline;
public static class SelfTest {
    public static (int all, int bad) Run(Action<string> say) {
        int all = 0, bad = 0; void check(string n, bool ok) { all++; if (!ok) { bad++; say("FAILED: " + n); } }
        foreach (var t in typeof(SelfTest).Assembly.GetTypes().Where(t => t.Name.EndsWith("Checks")).OrderBy(t => t.Name)) { int a = all; try { t.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [(Action<string, bool>)check]); } catch (Exception e) { check(t.Name + " stopped: " + (e.InnerException ?? e), false); } say($"{t.Name}: {all - a} checks"); }
        say(bad == 0 ? $"All checks passed ({all})" : $"{bad} of {all} checks failed"); return (all, bad);
    }
}
public static class BaseChecks {
    public static void Run(Action<string, bool> check) {
        check("a key", Combo.Of("Ctrl + Shift+T") == new Combo("t", true, true, false, false) && Combo.Of("cmd+c")!.Ctrl && Combo.Of("ctrl+zz") == null && Combo.Of("enter")!.Key == "return");
        check("plain", Text.Plain("Don’t, ask me!") == "don t ask me" && Text.Clean("What's App") == "whatsapp" && Text.Far("chrome", "crome") == 1);
        check("secrets", Secret.Hide("key sk-ant-abcdefghijklmnopqrstuv end") == "key (hidden) end" && Secret.Hide("Your code is 482913") == "Your code is (hidden)" && Secret.Hide("card 4111 1111 1111 1111") == "card (hidden)" && Secret.Hide("on 192.168.100.200 at 12:30") == "on 192.168.100.200 at 12:30" && Secret.Hide("password: hunter22") == "password: (hidden)" && Secret.Hide("the password is incorrect") == "the password is incorrect");
        check("cut text shows it", "Delete it?".Upto(48) == "Delete it?" && "That may not be undoable".Upto(17) == "That may not be…" && "a b".Upto(3) == "a b");
        check("private window", Secret.Closed("New tab - InPrivate - Microsoft Edge") && Secret.Closed("New Tab - Google Chrome (Incognito)") && !Secret.Closed("Incognito mode explained - Wikipedia, the free one"));
    }
}

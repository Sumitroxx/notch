# Changelog

What changed for people who use Blinkline, newest first. Each version's section is also the text of its [GitHub release](https://github.com/Sumitroxx/blinkline/releases).

## 0.5.3 (26 December 2026)

Blinky on Windows waits only as long as a page needs.

- **No more guessed waiting:** Claude used to add a pause of one or two seconds after many clicks. In one evening of real use that was 22 of 95 seconds. Now the app itself notices when a page or an app opens, and goes on as soon as it is there, also between the steps of one plan.
- **Slow servers:** a link names the page it leads to, so Blinky waits for that page for up to 3.5 seconds. The same goes for Return in an address or search field. A click that opens nothing costs about a third of a second.

Tested in Edge with a page that takes 1.6 seconds, a quick one, one that changes without loading, plain buttons and the address field, with a stand-in for Claude. With the real Claude, eight requests led to 0 waiting steps instead of 4.

## 0.5.2 (26 December 2026)

Blinky on Windows hears you better.

- **Soft voices and noisy rooms:** speech had to be ten decibels louder than the room to count, so a fan or some distance cut off words or whole sentences. Now it is told apart by the quiet moments between words. In a simulation with twelve sentences, a soft voice and a fan, the old way missed 4 sentences and cut 8, the new one none.
- **Calmer words while you speak:** a word is shown once two readings agree on it. In a test with noise, wrong words in the live text went from 5 in 100 to fewer than 1. They appear a little later for that, by about two words.
- **While you hold the talk key,** everything counts as meant for Blinky. A long pause no longer ends the sentence.
- **The language is decided once in a sentence,** and one you are unlikely to speak needs far more certainty. This also makes the reading along twice as fast.
- **The speech model is loaded soon after the start** on PCs with a real graphics card, so the first sentence needn't wait for it.
- **Cleaner sound:** high tones are filtered out before the sound is slowed down to what the model hears.
- **The log has numbers about each sentence:** its length, how loud voice and room were, the language, and how long reading took. Never the words.

Tested with computer voices, noise and echo on one Windows 11 laptop. How it does with different accents hasn't been measured.

## 0.5.1 (26 December 2026)

Blinky on Windows starts sooner and stays quiet when you talk to somebody else.

- **Steps begin while Claude is still writing the plan,** as on the Mac. Opening, typing and ordinary clicks start with the first finished step. Whatever sends, ends or can't be undone still waits for the whole plan, and every step passes the same safety check as before.
- **Talk in the room:** while the microphone stays open, no "Thinking" bubble pops up for words that weren't meant for Blinky. It appears once Claude has decided, after three seconds, or at once when you say its name.
- **The log shows where the time went:** when Claude began to answer, when the first step was there, and how much text was asked with. Only numbers.

Tested on one Windows 11 laptop with a stand-in for Claude: a plan that arrives slowly, one that changes halfway, one that breaks off, and a stop in the middle. The gain with the real Claude depends on the length of the plan. For a short one it is a few tenths of a second.

## 0.5.0 (26 December 2026)

Blinkline for Windows, as a preview.

- **The panel and Blinky on Windows 11 and Windows 10,** written again in C# with the same rules for what it asks first. It needs no administrator rights to install or to run.
- **Speech stays on the PC.** Whisper runs on the graphics card, on the real one if the PC has two. The model is downloaded once, when you ask for it, and checked against its fingerprint.
- **What you say while the speech model still loads** is kept and understood afterwards.
- **An instruction isn't typed as text.** `type "See you at six" into the message box, do not send it` types only the words in quotes.
- **Times with a dot** such as "remind me tomorrow at 9.15" are understood, which is how the speech model writes them.
- **`install.cmd`** installs, updates and builds from source. Windows lists the app in Settings, where it can be removed.

Tested on one Windows 11 laptop, mostly with a stand-in for Claude and with recorded speech: clicking and typing in four apps, the question box by mouse and by voice, volume, brightness, music, reminders, a job at a set time, installing, updating and removing. 2,572 checks of the logic pass.

The real Claude, a real voice and the talk key worked in a first short try.

Not tried yet: longer work with the real Claude on Windows, a real night job, the camera mirror, switching Wi-Fi and dark mode, several screens, Windows 10.

## 0.4.5 (26 December 2026)

Fewer questions, and "yes to all" is understood.

- **A "Yes to all" button** in the box, for when your voice isn't understood.
- **"Don't ask me again" and "yes to all" are heard better:** also when the recognizer writes them down a little wrong, when only one of the two recognizers got it, and when a pause after "yes" cuts the sentence in two. You can also say it when no box is open.
- **It lasts longer:** for the task, and for everything you ask for in the next 30 minutes. A "no" to a box or "ask me first" ends it. It never counts for requests from the phone or for night jobs.
- **Ordinary words no longer count as risky.** "Look at this" or "set the title" was taken for the programs `at` and `set`, so Blinky asked again in Terminal and in chats with other assistants.
- **Unusual prompts:** after one yes, Blinky knows how the prompt of your terminal ends. A clock at the right edge doesn't matter any more.
- **If it still asks, the box always says why.**

## 0.4.4 (26 December 2026)

"Don't ask me again" holds for every command that follows.

- **It counts for what you are doing now,** also when an older task is still open. Before, it was saved for the older task, and the next command asked again.
- **"Yes, don't ask me again" is heard as one sentence.** A short pause after "yes" could cut it in two.
- **Blinky waits up to five seconds** for the command before to finish, instead of asking because Terminal is still busy. Long commands that go over several lines are recognized too.
- **Claude Code inside Terminal:** its "Do you want to proceed?" menus asked again at each step. After "don't ask me again" Blinky now chooses the plain "Yes" for each one that isn't risky. It never chooses "don't ask again" there.
- **"Yes to all"** means the same as "don't ask me again".
- **It carries on when you are away.** A step that always needs your yes is skipped after 90 seconds. Blinky does the rest and names what is still open.
- **If it still asks, the box says why.**

## 0.4.3 (26 December 2026)

Your spoken answer to a question counts.

- **A spoken "yes" or "no" works in a noisy room too.** While a question was open, Blinky didn't notice that you had stopped talking until the room was quiet for a second. Now a clear answer counts after about half a second.
- **Words from before the question** no longer stick to your answer.
- **More ways to say it:** "yes you can", "of course", "nah", "don't ask again", "stop asking", "don't show this again".
- **The box shows what it heard** when it can't use your answer.
- After "don't ask me again", a command may write a new file in your own folder without a question. Overwriting a file still asks, and the box says why.

**Not tried yet:** a real microphone in a noisy room.

## 0.4.2 (26 December 2026)

Blinky asks less.

- **Commands that only look run at once.** In Terminal, `ls`, `git status`, `cat README.md` and similar commands no longer need a yes. Everything else still does.
- **A plain "yes" is enough,** also "yeah" and "yep". Before, it often had to be "yes, run it". Only paying still needs "yes, pay", unless you asked for exactly that.
- **"Don't ask me again" works.** Blinky used to hear it as a no. Now it stops asking until the task ends. Say "ask me first" to change it back. It still asks before it pays, deletes, uses administrator rights, publishes, pushes code, gives away a file you didn't name, or writes to somebody new.
- While another app plays sound, the bubble now says that a spoken yes doesn't count and that you have to press the button.

**Not tried yet:** a real Terminal on a real Mac. If your prompt has an unusual sign at its end, Blinky goes on asking before every command.

## 0.4.1 (26 December 2026)

Blinky keeps going when another chat needs minutes, or an hour, to answer.

**Fixed**

- **It stopped watching after it had sent a message to another assistant.** You had to wake it for every answer. Now the app itself waits until the answer is complete, reads it, does the next step and goes on until the job is done.
- An answer that took longer than expected counted as a failed try. It no longer does.
- In very long chats the end of an answer could go unnoticed.

**Better**

- "Take the lead", "finish the whole process" and similar words now open a task that stays open until it is done.
- If you only send one message to an assistant, Blinky tells you when the answer is there.
- A task may take 60 rounds instead of 30. It still ends after three failed tries or six hours, and still asks before anything is paid, deleted or sent that you didn't name.
- While a task runs, the screen stays on, for up to an hour after you last touched the Mac. If you lock it, the task waits until you unlock it.

**Not tried yet**

- A real chat on a real Mac. It was tested with simulated chats that took between 20 seconds and 45 minutes for each answer.

## 0.4.0 (26 December 2026)

Blinky does longer jobs by itself, remembers them, and can be used from your phone.

**New**

- **From your phone:** control Blinky through the official Claude app. Needs Claude Code with a claude.ai account on a paid plan.
- **Your request can be the yes:** if you name what to post, where, and which file, Blinky does it without asking again. Paying, deleting, permissions and running code always ask.
- **Reminders and jobs at a set time:** "remind me at 1 PM", or "at 2 AM, upload the video". For a job at night the Mac has to be on, plugged in, open and unlocked.
- **It remembers:** open tasks survive a restart, and "go on" picks them up.
- **Undo for files:** take back what the last job moved, renamed or put in the Trash.
- **Refresh button** for plan usage on Home, and loading animations and emojis in Blinky's bubble.

**Better listening**

- Two recognizers are compared. If they disagree, nothing is done on the spot: Claude gets both versions.
- A short pause no longer loses the first half of a sentence.
- Fewer everyday words are given to the recognizer as hints, because they pulled your words towards them.
- **Voice check** on Blinky's page finds the kind of English and the recognizer that make the fewest mistakes with your voice.

**Privacy and safety**

- Passwords, codes, keys and account numbers that Blinky recognizes are hidden in text and painted over in pictures. This is best effort and can miss one.
- Hooks from your own Claude Code settings are switched off in the phone session.

**Fixed**

- The Allow button for Accessibility did nothing when macOS had already asked once. It now opens the settings page.

**Not tried yet**

- A real upload, a real phone and a real job at night. The logic was tested in simulations, and the app was built and self-checked on one Mac, before the last fix to the Allow button. Whether listening got better hasn't been measured with real voices. Stay near for the first jobs.

**When you update:** if Blinky can't click afterwards, remove Blinkline under System Settings, Privacy & Security, Accessibility, and add it again.

## 0.3.1 (25 December 2026)

See how much of your Claude plan is left, right in the panel.

- **Plan usage:** Home shows your 5-hour and weekly limits, and a page shows whether you'll run out early. The numbers come from Claude's own `/usage` command. If your Claude Code gives none, the page stays hidden, and the app asks for them less often.
- The README opens with a real recording of Blinky doing five tasks in one take.

## 0.3.0 (25 December 2026)

Notch is now called Blinkline, and the voice helper is called Blinky.

- **Longer tasks:** Blinky can get another chat to finish a job. It waits for the reply, answers and goes on. It stops after three failed tries, 30 rounds or six hours.
- While it goes on by itself, an earlier "send it" no longer counts, and agreeing to something in another assistant's chat needs a yes.
- The terminal command is now `blinkline`, and the files are in `~/Library/Application Support/Blinkline`.
- New README with diagrams, a guide for contributors, a security page and issue forms.

**When you update from Notch:** Blinkline is a separate app to macOS. Quit Notch and move it to the Trash, or both will run. Permissions have to be given again.

## 0.2.0 (25 December 2026)

The first public version, still under the name Notch.

- A line of light at the top of the screen that opens into a panel, on Macs with or without a camera notch.
- Pages for music, a focus timer, controls, a file shelf, notes with a teleprompter, and the state of the Mac.
- With Claude Code: your chats, a box to ask Claude, and a voice helper that clicks and types for you.
- No account and no tracking.
- The folder path of the person who builds the app is kept out of it.

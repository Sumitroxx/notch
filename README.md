<img src="docs/icon.png" width="96" align="right" alt="Blinkline icon: two white eyes on black">

# Blinkline

**Talk to your Mac, and it does it. Blinkline is a small line of light at the top of your screen, and Blinky, the voice helper, lives in it.**

Free and open source, for Macs with or without a camera notch.

[![Blinky does five tasks in a row: it fixes the spelling in a list, adds three items, makes the title bold, checks the weather and sets a timer](docs/blinky.gif)](docs/blinky.mp4)

*A real screen recording: five tasks, one take, normal speed. The tasks were typed; you can also say them. [Watch it as a video](docs/blinky.mp4), without sound.*

## Two features in one app

| | What it does | What it needs |
|---|---|---|
| **1. Blinky, the voice helper** | You say what you want, and it clicks, types and opens things on your Mac while you watch. | [Claude Code](https://code.claude.com/docs/en/overview), signed in on this Mac |
| **2. The panel** | Music, a focus timer, switches, a file shelf, notes and more, one move of the pointer away. | nothing |

They share one app because Blinky shows itself in the panel: that it is listening, what it heard, the step it is on, and a Stop button. Without Claude Code, Blinky's page stays hidden and the panel works on its own.

## Install

You need **macOS 15 or later**, on an Apple or Intel Mac. The glass look needs macOS 26. For a PC, see [Blinkline for Windows](#blinkline-for-windows-preview).

**With Terminal.** This builds the app on your own Mac, so macOS opens it without a warning. If Apple's free Command Line Tools are missing, it asks macOS to install them first.

```sh
git clone https://github.com/Sumitroxx/blinkline.git && zsh blinkline/install.command
```

**With the ready-made app.** **[Download Blinkline.dmg](https://github.com/Sumitroxx/blinkline/releases/latest/download/Blinkline.dmg)** and drag **Blinkline** to Applications. The app isn't signed with a paid Apple developer account, so macOS stops it the first time:

1. Open Blinkline, then close the message that appears.
2. Go to **System Settings, Privacy & Security**, scroll down and press **Open Anyway**.

A short guide then asks what you use and sets it up.

<details>
<summary>See the guide</summary>

![Four steps of the first-time guide, with sample data](docs/setup.png)

</details>

## Blinkline for Windows (preview)

The same panel and the same Blinky, written again for Windows in C#. You need **Windows 11, or Windows 10 version 2004 or later**, on a 64-bit Intel or AMD PC. Blinky also needs [Claude Code](https://code.claude.com/docs/en/setup), signed in on that PC. It needs no administrator rights.

Build it on your own PC with the free .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`). It takes about a minute. There is no ready-made download for Windows yet.

```bat
git clone https://github.com/Sumitroxx/blinkline.git
blinkline\windows\install.cmd
```

Run it again to update. To remove Blinkline, use **Settings, Apps, Installed apps**. Your notes, reminders and settings stay unless you type `yes` when it asks.

**First steps:** open Blinky's page and press **Get it** to download the speech model from Hugging Face, 574 MB for a PC with a real graphics card and 190 MB for others. Then hold the right `Alt` key and talk, or tap it to keep listening. `Esc` stops Blinky. Right `Ctrl` and `F8` can be the talk key too.

**What is different from the Mac:**

- Speech is turned into text only on the PC, with [Whisper](https://github.com/ggml-org/whisper.cpp). No sound leaves it.
- There is no phone control, no `blinkline` command, no voice check and no alert when a Claude chat needs you. The Claude page still shows it.
- Reminders and jobs at a set time only run while Blinkline is open and the PC is awake. For a job it also has to be unlocked.
- Blinky recognizes the buttons of system dialogs in English and Hindi only.
- Settings are in `%APPDATA%\Blinkline`, the speech model and the log in `%LOCALAPPDATA%\Blinkline`.

**What was tested,** on one Windows 11 laptop with an Nvidia RTX 4050:

- *Clicking and typing* in a test chat, Calculator, Notepad and Edge, and reading File Explorer. The plans came from a stand-in for Claude, not from the real one.
- *The question box:* yes, no and "yes to all", with the mouse and spoken. Deleting and paying asked every time, also after "yes to all".
- *Speech* with recordings of a computer voice. A command was understood about half a second after the last word, and about two seconds after it for the first one after a start. The small model on the graphics inside the processor took about 1.1 seconds per sentence, or 0.4 with a fixed language.
- *Volume, brightness, play, pause and next, a timer, reminders,* also one that was missed while the app was closed, and a job one minute later.
- *Installing, updating while it runs, and removing.*
- *The real Claude, with a real voice and the talk key,* so far only for a few minutes. In one longer request it wrote in Notepad, calculated in Calculator and opened a web page. It then reported that it never saw the result, because the request named none.

**Not tested yet:** longer work with the real Claude, a real night job, the camera mirror, switching Wi-Fi and dark mode, several screens, a screen scale other than 100%, Windows 10, and AMD graphics cards. Stay near while you try it.

## 1. Blinky, the voice helper

Switch Blinky on from its page, tap the right `Option` key, and talk. For example:

- "Open the budget and make the title bold"
- "Search YouTube for lo-fi music"
- "Reply that I'll be ten minutes late"
- "Next slide"

Blinky reads the window in front, decides the steps with your own Claude, and carries them out with your real pointer and keyboard. Simple commands such as "next slide" run at once, without asking Claude.

![Flowchart: you speak, words become text, a simple command runs at once and anything else goes to your own Claude, every step passes a safety check, risky steps ask you first, then Blinky looks again until the task is done](docs/fig/how-blinky-works.svg)

**It can finish longer tasks.** Ask Blinky to get another chat to do a job, and it waits for the reply, however long that takes, answers and goes on until the job is done. It does every step itself: it finds and attaches files, answers what the task already settles, and doesn't hand a click back to you. While you're away it says yes to another assistant only to plain questions such as "Shall I continue?", with nothing about sending, paying, deleting, publishing or permissions near them. Before it gives away a file you didn't speak of, it asks. Everything else waits for your yes. It gives up after three failed tries, 60 rounds or six hours.

**It listens with two recognizers.** Apple's older one shows the words as you speak. On macOS 26 the newer one listens along, and if its language model is missing, Blinky asks macOS to install it from Apple. When the two disagree, nothing is done on the spot: Claude gets both versions and the screen. If Blinky often mishears you, run **Voice check** on its page. You read five English sentences aloud, and it picks the kind of English and the recognizer that make the fewest mistakes. The sound stays in memory and is dropped afterwards.

**Your request can be the yes.** "Upload the video from Downloads to YouTube and post it" names the outcome, the place and the file, so Blinky does every step, the last click included, once. It still asks when something doesn't match: another site, a file you didn't name, a sensitive name such as "passport", an audience you haven't mentioned, or a sentence it may have misheard. Paying, deleting and permissions always ask, and so does running code, with two exceptions below.

**Fewer questions.** In Terminal, commands that only look, such as `ls` or `git status`, run without a question. A plain "yes" is enough for everything but paying. If you say "don't ask me again" at the Mac during a task, or "yes to all", Blinky stops asking for that task and for what you ask in the next 30 minutes. The box has a button for it too. It still asks before it pays, deletes, uses administrator rights, publishes, pushes code, gives away a file you didn't name, or writes to somebody new.

**It remembers.** What is open, what is done and what failed is written down. After a restart, "go on" or "what were you doing?" works.

**Reminders and jobs at a set time.** "Remind me at 1 PM to call the bank" rings at 1 PM. "At 2 AM, upload the video that chat is making" is done by itself. Ask "will you be able to do it at 1 AM?" and Blinky checks this Mac and tells you what stands in the way. For a job at night the Mac has to be on, plugged in, with the lid open, and **unlocked**: Blinky opens no lock. Anyone in the room can then use the Mac. If it can't finish, it says so when you're back, and never tries a step twice that may have gone out.

*Posting without a second question, reminders and jobs at a set time are new in 0.4. They passed simulated jobs and nights, and the app was built and self-checked on one Mac. A real upload and a real night job haven't been tried yet, so stay near for the first ones.*

**You stay in charge.** Otherwise Blinky asks before it sends, pays, deletes or changes a permission. It never types passwords. "Undo what you did with the files" takes back what it moved, renamed or put in the Trash in the last job. Move the mouse and it waits. `Esc` stops it.

**It isn't perfect.** In one morning's log of an earlier version, 51 of 69 requests were done. It recognizes buttons by their labels, so it can miss one. The five tasks in the recording above were filmed three times, and all 15 got done. In two of those takes it first made the whole list bold, noticed, undid it and then did it right. Watch it while it works, and don't leave it alone with anything important.

### From your phone

Phone control puts Blinky into the official Claude app on your phone. It uses Claude Code's [Remote Control](https://code.claude.com/docs/en/remote-control), so there is no second app, no tunnel and no server of ours.

You need Claude Code signed in with a claude.ai account on a paid plan (an API key doesn't work), and the same account on the phone. On a Team or Enterprise plan an owner has to allow Remote Control first, in [the admin settings](https://claude.ai/admin-settings/claude-code).

1. On the Mac, open Blinky's page and switch on **Use it from your phone**. A Terminal window opens.
2. The first time, answer `y` to the questions in that window. Leave it open; you can minimize it.
3. On the phone, install **Claude** from the App Store or Play Store and sign in with the same account.
4. Open **Code** in the app and choose **Blinky**.
5. Write what you want: "set a 10 minute timer", "what's on my Mac's screen?", "open the budget and tell me the total".

| Tool | What it does | Phone asks first |
|---|---|---|
| `do` | gives Blinky a task on the Mac's screen | no, but Blinky's own questions still come |
| `wait` | waits for the task that is under way | no |
| `status` | task, open question, timer, battery, chats, usage, notes, shelf, settings and more | no |
| `stop` | stops Blinky and ends its task | no |
| `control` | volume, timer, music, notes, shelf, panel and other things done at once | no |
| `setting` | changes a setting | no |
| `sure` | empties the Trash, clears lists, opens AirDrop, turns on the microphone, quits an app and the like | **yes** |
| `screen` | a picture of the screen | no |
| `approve` | passes on your yes to Blinky's question | **yes**, with the exact question |
| `decline` | passes on your no | no |

- **The Mac has to be awake and unlocked** for tasks and pictures. While the window is open it keeps the Mac from going to sleep by itself. On a locked Mac only `status`, `stop` and the direct controls work.
- **A question waits 15 minutes** while phone control is on, instead of 90 seconds. Then it counts as a no.
- **To end it,** switch it off on Blinky's page, close the Terminal window, or tell the phone to switch phone control off.

This part is new. The connection inside the Mac was tested with a pretend app on Linux and with the real Claude Code. The whole way from a real phone to a real Mac has not been tested yet.

## 2. The panel

[![Blinky works on a request, then the panel opens and shows its pages](docs/demo.gif)](docs/demo.mp4)

*Illustration: the app's own interface, drawn with sample data. Not a live recording. [Watch the 40-second film](docs/demo.mp4), without sound.*

- **Closed, it's one line.** Grey means quiet, gliding means Claude is working, amber means a chat needs you, green means a chat is done.
- **Music:** artwork, a scrubber, and a button that jumps to the tab or app that's playing.
- **Focus:** a dial you turn like a kitchen timer. During breaks the screen can go dark, except while your microphone is in use.
- **Controls:** keep awake, dark mode, Wi-Fi, mic, lock, screenshot, color picker, mirror, read aloud and more.
- **Shelf:** drag files, images or text to the line and take them out again anywhere, or drop them on the AirDrop side.
- **Notes:** a notepad that turns into a teleprompter right under the camera.
- **Mac:** processor, memory, network, battery, and the apps using the most memory.
- **Claude:** every Claude Code chat on this Mac, and a box that asks Claude or does small things directly, such as `timer 10`, `volume 40` or `23*7`. This page also needs Claude Code.
- **Plan usage:** how much of your 5-hour and weekly Claude limits is left, and whether you'll run out early. A button on Home fetches the numbers again. The numbers come from Claude's own `/usage` command, which costs nothing.

You choose which pages you see.

![Four pages: Home, Claude, Focus and Controls](docs/pages.png)

*Drawn with sample data.*

## Keys

| Key | What it does |
|---|---|
| right `Option`, or `Control Option L` | talks to Blinky |
| `Control Option N` | opens and closes the panel |
| `Control Option K` | opens the ask box |
| arrow keys, `Command 1` to `9`, or a two-finger swipe | changes the page |
| `Esc` | stops Blinky, or closes the panel |

## Privacy

![Diagram: Blinky, the claude tool and the panel run on your Mac. Your words, name, window text and sometimes a picture go to Claude, speech goes to Apple only if your Mac can't handle your language, and weather or currency questions go to public services](docs/fig/what-leaves-your-mac.svg)

- **No account, no tracking, no server of ours.** The app opens no network ports. With phone control on, it opens one local socket file that only your own user can use.
- **Your Claude sign-in stays with Claude.** Blinkline starts the `claude` tool that is already on your Mac. It never asks for your password, and it has no code that reads or stores your sign-in. The plan usage numbers come from that same tool.
- **What Blinky sends to Claude:** what you said, your name as set on this Mac, the rules and names you taught it, your open reminders and jobs, the text of the window in front, marked text, the titles of open windows, pop-ups and notifications of the last 45 seconds, and, when text isn't enough, a picture of your screen. Codes, passwords, keys and account numbers it recognizes become (hidden) in text and are painted over in pictures. This is best effort: it can miss one, and other windows in a picture aren't checked. Password managers are cut out, and titles of private browsing windows are left out. When it needs the web, it searches with words that Claude chooses. Pictures are kept in memory for a minute at most.
- **What Blinky remembers of a task:** your request, what is done, the files, links and titles it needs, and what failed. That stays in one file on this Mac that only you can read, for a week at most, so “go on” works after a restart. Nothing goes on by itself then, and an old yes no longer counts. Passwords, codes and long numbers are taken out as far as they can be recognized. The names of the buttons that led to a finished task are kept for 90 days. Blinky's page shows all of it, and you can delete it there.
- **Reminders and jobs** are in one file on this Mac that only you can read. Blinky's page shows them, and you can cancel each one there.
- **When Blinky looks:** only when you talk to it, or while it works on a task you gave it. For a longer task it checks one window for the words it waits for, also when it isn't listening.
- **What phone control sends:** what you write on the phone, Blinky's answers and questions, and what you ask to see, such as notes, chat titles, notifications, clipboard history or a picture of the screen. All of it becomes part of a Claude Code session in your account. That session gets Blinky's tools only: no shell, no files, no web, none of your connected services and none of your other MCP servers. Hooks from your own Claude Code settings are switched off there. What you see on the phone stays in that session, in your account and in `~/.claude/projects` on this Mac, until you delete it.
- **What the ask box sends to Claude:** your question, or a file from the shelf when you ask about it. Nothing of it is saved on this Mac, and Claude can read only a copy of that one file. It can't run or change anything.
- **Your voice** is turned into text on your Mac when macOS supports that for your language. If not, Apple's speech service does it, and the names you taught Blinky and the names of open apps go along to help it understand. On macOS 26, Apple's newer speech model is downloaded from Apple when it's missing.
- **Weather and currency** questions go to open-meteo.com and open.er-api.com, with just the place or the currency.
- **Clipboard history** is off by default, kept in memory only, and skips what password managers mark as secret.

## Use it from your own scripts

```sh
blinkline say "Backup finished" "42 GB copied" --icon externaldrive.fill
blinkline progress film 35 "Exporting"     # a ring that fills up
blinkline done film "Export finished"      # with confetti
blinkline timer 25
```

The command can only show things and start timers. It can't run anything. To use it, link it once:

```sh
sudo ln -s "$HOME/Library/Application Support/Blinkline/blinkline" /usr/local/bin/blinkline
```

## FAQ

**Does Blinky cost anything?**
Blinkline is free. What Blinky uses counts toward your own Claude plan or API bill, under [Anthropic's terms](https://code.claude.com/docs/en/legal-and-compliance). This is an independent project. It isn't made or endorsed by Anthropic.

**Which permissions does it need?**
The panel needs none to start. Blinky needs Accessibility, Microphone and Speech Recognition, and Screen Recording for pictures. Showing other apps' notifications needs Accessibility too. macOS asks you each time, and you can say no.

**Why does macOS warn me about the download?**
Apple charges for the developer account that removes the warning. The Terminal install avoids it, because the app is built on your own Mac.

**Why isn't it in the App Store?**
Now Playing, brightness and the screen lock use parts of macOS that Apple doesn't document. A macOS update can break them, and the App Store doesn't allow them.

**Does it change my Claude Code settings?**
Yes, if "Tell me when a chat needs me" is on. The setup guide suggests it, and you can switch it off there. It adds itself to `~/.claude/settings.json` and keeps a copy of the old file next to it.

**How do I remove it?**
Turn off "Tell me when a chat needs me" if you use it, quit Blinkline from its Settings page, and move it to the Trash. Its files are in `~/Library/Application Support/Blinkline`.

## How it works

Building an agent that shares a microphone, a pointer and a screen with a person went wrong in interesting ways. [How Blinky works](docs/how-it-works.md) covers the mechanisms, the measurements and the failures.

```sh
zsh make-app.sh                                               # makes dist/Blinkline.app and dist/Blinkline.dmg
dist/Blinkline.app/Contents/MacOS/Blinkline --self-test       # checks the logic, clicks nothing
```

It's plain Swift, built without Xcode and without packages. The name and version are in `app.conf`.

## Help and ideas

[CHANGELOG.md](CHANGELOG.md) lists what changed in each version. Found a bug, or have an idea? [Open an issue](https://github.com/Sumitroxx/blinkline/issues/new/choose). [CONTRIBUTING.md](CONTRIBUTING.md) shows how to build it, test it and send a change. If Blinkline is useful to you, a star helps other people find it.

## Licence

[MIT](LICENSE)

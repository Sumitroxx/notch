# An agent on a shared Mac

*Mechanisms, measurements and failures of a voice-driven computer-use agent*

This is Blinky, the voice helper in [Blinkline](../README.md), a macOS app in the notch area of the screen. It takes spoken requests and carries them out in other apps, with the user's real pointer and keyboard. It has about 13,600 lines of Swift in 56 files and is built without Xcode and without packages. Before version 0.4, 23 of the files with about 4,400 lines were the agent and its tests.

The model is reached through the `claude` command line tool. It runs as one long child process and exchanges JSON lines with the app over two pipes. On the same pipes the app is also the tool server that the model calls, by the Model Context Protocol (MCP). So no port is open. A request that can mean only one thing on the current screen is carried out without the model.

Two things make this hard. App and user share one microphone, keyboard, pointer, clipboard and screen, so the app's own output comes back to it as input. And nothing announces its end. When a sentence is over, when a page has loaded and whether a click worked have to be inferred from outside.

**Four measurements that changed the design**

| Measured | How |
|---|---|
| The same request took 1.24 to 2.30 s, depending on the connection that carried it. 90 more lines of screen text cost no measurable time ([latency](#the-connection-decides-the-wait)) | Opus, five connections, three repeats per condition, paired |
| Echo cancellation that measured as silence in the lab let a video narrator give an order. The recogniser still understood what was left, at −61 to −69 dBFS ([sound](#echo-cancellation-leaves-enough-to-understand)) | one lab recording, one real session |
| A shortcut sent with only the modifier flag leaves Control pressed, still so after 3.0 s. Ordinary clicks become right clicks ([keys](#a-modifier-flag-outlives-its-key)) | keyboard state read at four moments |
| A dictated message appears in the other app while the model is still writing it. The first letters came 1.21 s after the end of the sentence, and all of it was done after 1.96 s ([plans](#the-plan-overtakes-its-own-request)) | one trace |

![Two requests on one time axis. For a clear command the pointer moves 460 ms after the last word. A dictated message shows its first letters after 2,030 ms, while the model is still writing](fig/two-requests.svg)

*Zero is the last word. One trace each. The rows are different tasks, so the distance between them is no factor of speed.*

In one morning of real use, the log of an earlier version counts 51 of 69 sentences as done. After 13 nothing visible happened, and 5 were judged not meant for the app. That is one user on one Mac, and there is no later measurement.

Most single ideas here are public elsewhere, and [Where others are better](#where-others-are-better) says where. For four I found no public description in one day of searching. Two are measurements: the lasting speed of a connection, and an echo residue that a recogniser still understands. Two are mechanisms: typing a tool argument while it is generated, and a sentence timer that asks the screen.

[Clock](#two-requests-on-the-clock) · [Loops](#the-apps-own-output-comes-back-as-input) · [Sound](#echo-cancellation-leaves-enough-to-understand) · [Window as text](#a-window-becomes-numbered-text) · [End of a sentence](#words-and-screen-decide-when-a-sentence-ends) · [Matching](#one-control-or-none) · [Protocol](#two-protocols-share-one-pair-of-pipes) · [Latency](#the-connection-decides-the-wait) · [Plans](#the-plan-overtakes-its-own-request) · [State machine](#speech-during-work-holds-back-the-next-step) · [Keys and clicks](#a-modifier-flag-outlives-its-key) · [Windows](#a-closed-window-looks-like-an-open-one) · [Did it work](#how-the-app-knows-that-a-click-worked) · [What needs a yes](#five-kinds-of-step-need-a-yes) · [Phone](#a-phone-reaches-the-app-without-a-port) · [Threats](#the-threat-model-has-gaps) · [Memory](#what-is-remembered-has-no-extra-rights) · [Promises](#a-promise-is-kept-outside-the-model) · [Tests](#the-tests-miss-what-needs-a-real-desktop) · [**Incidents by symptom**](#incidents-by-symptom) · [Limits](#what-does-not-work) · [Related work](#where-others-are-better) · [Check it](#how-to-check-these-numbers) · [Build](#build-and-run)

**How to read it.** All measurements come from one laptop with Apple silicon and macOS 27. Opus is Claude Opus 5.6 and Sonnet is Claude Sonnet 5.5, both at low effort. *Computed* means worked out from constants or log stamps. *Found by reading* means seen in the code and never observed. Swift excerpts are verbatim from one frozen copy of the source, re-wrapped also at semicolons, and `// …` marks a cut. Gaps closed since then are described as closed. Those repairs have not been measured.

## Two requests on the clock

For a clear command the pointer moved 460 ms after the last word. 380 ms of that is deliberate waiting.

| ms after the last word | Clear command, no model | Dictated message, with the model |
|---:|---|---|
| 0 | last word arrives as text | last word arrives as text |
| 380 | enough silence for a complete command (constant) | |
| 410 | sentence over, control chosen | |
| 460 | the step starts: the pointer moves, then clicks | |
| 820 | | sentence over |
| 950 | change confirmed on the screen | |
| 2,030 | | first letters appear, the model is still writing |
| 2,780 | | text complete and read back |

*One trace each, computed from log stamps with a resolution of 10 ms.*

The log stamps a step when it starts. The mouse button goes down once the pointer has arrived. By the constants that is 60 to 180 ms later, depending on the distance.

Slow work is moved in front of the zero. Switching voice processing on took 1,680 ms (measured once), so it happens when the app starts. The prepared microphone then opens in 40 to 110 ms. The model process starts when the key is tapped, and the window is read from the first word on, in 96 to 108 ms.

Over all timed runs the pointer moved 450 to 480 ms after the last word. How many runs there were isn't recorded. The words were fed in as text, so the recogniser's own delay is missing. I assume the same for the two traces. The log doesn't say when the request for the message left, so 820 to 2,030 ms can't be called model time. It doesn't say either why that sentence ended after 820 ms, when its words ask for 700.

```mermaid
flowchart TB
  MIC["Microphone<br/>voice processing, level gate"] --> REC["Two recognisers"]
  LOOK["Front window<br/>as numbered text"] -. "names as hints" .-> REC
  REC --> OVER{"Sentence over?"}
  LOOK --> OVER
  OVER -- "exactly one control fits" --> GUARD{"Guard"}
  OVER -- "anything else, sent early" --> CLI["claude process<br/>JSON lines over pipes"]
  LOOK --> CLI
  CLI -- "steps, while they are written" --> GUARD
  GUARD -- "fine" --> ACT["Pointer, keys, windows"]
  GUARD -- "send, pay, lose, trust, run" --> ASK["Question to the user"]
  ASK -- "yes, and nothing changed" --> ACT
  ACT --> WATCH["Watcher<br/>changed rectangles"]
  WATCH -- "reacted and at rest" --> LOOK
```

The state of a conversation lives on the main thread, and the model's output is parsed there too. Accessibility questions, clicks and keys run on worker queues, because the stop key and the monitor for the user's hands need the main thread. Sound arrives on the thread of the audio tap, pictures on a queue of their own.

Five words have a fixed meaning in this text. A *look* is one reading of the front window. A *step* is one click, key or text, and a *plan* is the list of steps in one tool call. A *guess* is a request that leaves before the sentence is over. A *connection* is one running `claude` process.

## The app's own output comes back as input

Thirteen of the app's own outputs can return to it as inputs, and each needs a cut of its own. Several of the failures in this text come from one of these cuts missing.

| Its own … | can be taken for | What separates them |
|---|---|---|
| sound from the speakers | the user's voice | [voice processing, then a level gate](#echo-cancellation-leaves-enough-to-understand) |
| spoken answer | an order, or a yes | its words are compared until 0.7 s after it ends |
| Escape key | the user's stop key | [the hot key is released around its own key press](#a-modifier-flag-outlives-its-key) |
| Control flag | a key the user holds | [a key-up event, and empty flags on every click](#a-modifier-flag-outlives-its-key) |
| Option in a shortcut | the key the user talks with | the left key is sent (code 58), the right one listens (61) |
| pointer and key events | the user taking over | the process number in the event |
| typing that swaps the focused field | the user clicking elsewhere | focus is compared only after a foreign event |
| highlight on a button | proof that the click worked | [the button's frame plus 14 points doesn't count](#how-the-app-knows-that-a-click-worked) |
| steps | something that appeared by itself | changes within 1 s of a step don't count |
| windows | part of the screen it reads | its process is left out of looks and pictures |
| text on the clipboard | the user's clipboard | the change count |
| early steps of a plan | steps of the finished plan | [a prefix comparison](#the-plan-overtakes-its-own-request) |
| conclusions from its mistakes | rules the user taught | [marked as its own, never replace a taught rule](#what-is-remembered-has-no-extra-rights) |

So it is worth asking in every review of such an agent what happens when the app does this to itself.

## Echo cancellation leaves enough to understand

Behind Apple's voice processing, a recogniser still understood a video narrator at −61 to −69 dBFS. So a level gate at −44 dBFS follows, and while it is closed the recognisers get digital zeros.

Neither part is enough alone. In the plain microphone, a narrator from the Mac's own speakers arrives at −26 to −30 dBFS. A person at the Mac was measured at −12 to −26, through the cleaned one. The ranges touch, so no threshold fits between them. Voice processing [takes out what the device itself plays](https://developer.apple.com/videos/play/wwdc2019/510/), and that includes the sound of other apps. In the lab it brought the narrator to −74.5 dBFS on average, and nothing was recognised.

<a name="i-narrator"></a>
**Incident: a narrator gives an order**

- *Symptom.* The app clicks on something that a video has said.
- *Evidence.* One real session. The residue had peaks, and the recogniser understood it.
- *Mechanism.* The lab had asked whether anything is recognised. That is a yes-or-no test of a quantity that has a level, so it said nothing about the margin.
- *Repair.* The level gate below.
- *Left open.* It has no automated test, and its error rate was never measured.
- *Changed since.* The gate also cut soft speech. It now works only while another app plays sound, or while that isn't known yet. The state is read about once a second, so the first moment of a video can pass. This hasn't been tried on a real Mac yet.

A [paper from this month](https://arxiv.org/html/2612.14970v1) found a similar residue in its own setup, −68.3 dBFS. Its detector for interruptions raised no false alarm in 30 trials with echo alone. So a level at which one detector stays quiet was still enough for a recogniser here.

![Where the level gate sits. The level of a person touches that of a narrator in the plain microphone. After voice processing 35 dB lie between them](fig/level-gate.svg)

The level gate is a leaky counter with a short memory (`Door.pass()`, Sound.swift:86). It returns the buffer, everything it has held back, or silence of the same length:

```swift
func pass(_ b: AVAudioPCMBuffer, _ m: Float) -> [AVAudioPCMBuffer] {
    let s = Double(b.frameLength) / b.format.sampleRate; peak = max(peak, m)
    above = m > Door.level ? above + s : max(0, above - s)
    quiet = m > Door.level * 0.6 ? 0 : quiet + s
    if open { if quiet > 0.6 { open = false; above = 0 } else { return [b] } }
    held.append(b); time += s
    if above > 0.045 {
        open = true; quiet = 0; let l = held; held = []; time = 0
        return l }                               // not for a single click or knock
    var out: [AVAudioPCMBuffer] = []
    while time > 0.28, let f = held.first {
        held.removeFirst(); time -= Double(f.frameLength) / f.format.sampleRate
        out.append(Door.silence(like: f)) }
    return out
}
```

`Door.level` is 0.006, or −44.4 dBFS. The level gate opens after 45 ms above it and closes after 0.6 s below 60 % of it (−48.9 dBFS). Without the 0.28 s it holds back, the first sound of the first word would be lost. Without the zeros, pauses would lose their length. A threshold relative to the noise floor would be the wrong tool. The floor would settle on the residue, and the peaks of the residue could then open it.

How short a noise can open the level gate depends on the size of the buffers. With 21 ms each it takes three loud ones, with 100 ms a single one (computed). The app asks for 1,024 frames, and [the system may choose another size](https://developer.apple.com/documentation/avfaudio/avaudionode/installtap(onbus:buffersize:format:block:)).

**A working and a broken microphone can deliver the same bytes.** While a video plays, the cleaned microphone should deliver digital silence. A broken signal path does so too. So on a microphone that isn't proven yet, a second, plain `AVAudioEngine` listens along (`Twin`, Sound.swift:60). It takes over if it hears 1.4 s of voice within 9 s and the cleaned one less than 0.12 s. While another app plays sound, silence is the right answer, so this doesn't count. Up to 5 s of kept sound are handed on, including the sentence just spoken.

**Two recognisers make different mistakes.** `SFSpeechRecognizer` takes [up to 100 phrases](https://developer.apple.com/documentation/speech/sfspeechrecognitionrequest/contextualstrings) as hints: running apps, learned names, names from the front window. `SpeechTranscriber` hears the same sound and [takes no hints at present](https://developer.apple.com/forums/thread/811083). When their words differ, the model receives both. Together with the hints this lowered word errors from 9 % to 5 %, in a small test with two synthetic Indian English voices.

A user reported that the app often heard something else than what was said. No recording exists, so the cause isn't known. Reading the code gave four suspects, and each has been changed. None of the changes has been measured on a real Mac.

- **A sentence could lose its first half.** After a pause the older recogniser may start its text over, and the app took the new text for the whole sentence. `Hearing.Sentence` now keeps the earlier part. After a pause of 0.35 s, words count as a new start when they share few letters with the old ones, or are far fewer. Otherwise they count as a correction. This is a guess from the text alone and can be wrong.
- **One recogniser decided alone.** A quick command ran on the older one's words, even when the newer one had heard something else. Now such a command runs only if the newer one heard the same words, or nothing yet. Otherwise the request goes to the model with both versions.
- **The newer recogniser was often missing.** It was used only if its language model was already on the Mac. The app now asks the system once per start to [install it](https://developer.apple.com/documentation/speech/assetinventory). The download comes from Apple and is shared with other apps.
- **Up to 100 hints pulled words towards them.** Now at most 84 go along: learned names first, then names from the window, and no everyday words such as "Notes" or "Back" (`Hearing.hints()`).

**Voice check** replaces guessing with a count. The user reads five sentences, the same sound goes through the chosen language, Indian and US English, through both recognisers, on the Mac only, and the errors are counted against the text. The settings change only if another combination makes at least two mistakes fewer. Five sentences are a small sample, which is why a difference of one word changes nothing. The check exists in English only.

**Talk that isn't meant for the app.** One tap on the right Option key opens a listening session. The microphone then stays open until 120 s have passed without a request. Filters run from cheap to expensive: the level gate, the app's own words, 45 filler words. The rest goes to the model, which answers with a single dash if the words weren't meant for it. If the same words come again within 45 s, the model is told so.

<details>
<summary><b>Constants of the sound path</b>, and how sentences overlap</summary>

- Voice processing [can't be switched on while an engine runs](https://developer.apple.com/videos/play/wwdc2019/510/). So one engine is prepared at the start. Until it is ready, and after the hardware has changed, the plain microphone is used. The change back waits for 0.35 s without voice and an empty sentence.
- Voice processing [changes the number of channels](https://developer.apple.com/forums/thread/710151), and the usual mix to mono [can return zeros](https://github.com/hey-proxie/atomaut/pull/2345). The app copies channel 0 and never mixes. The plain engine can run beside the cleaned one and then delivers 3 channels at 48 kHz (measured).
- Voice processing also [lowers the other audio of the Mac](https://developer.apple.com/videos/play/wwdc2023/10235). The app sets this ducking to its minimum, so that music stays as loud as possible.
- On the plain microphone, while another app plays sound, nothing is done without the model, and a spoken yes doesn't count.
- The noise floor falls by 20 % of the difference per buffer and rises by 0.4 %, or by 0.04 % during speech. Each time 0.000001 is added, because digital silence takes the floor to almost zero, and multiplying wouldn't bring it back.
- Loud means above −46 dBFS and above 2.8 times the floor.
- The tap callback copies the buffer and takes a lock. These engines play nothing, so a late block delays the text and can't cause a drop-out.
- Each sentence has its own recognition request. `finish()` ends one and starts the next in the same call, so new words are heard while the last ones are still being corrected. The old request gets 0.35, 0.12 or 0 s for that.
- An empty request is renewed once it is older than 45 s, checked every 15 s. [Apple stops recognition tasks after one minute](https://developer.apple.com/documentation/speech/sfspeechrecognizer).
- In a listening session the name of an app or a site alone does nothing. "Open" plus the name does.
- Tap or hold is decided at 0.45 s, from the time stamp of the key event, because the handler may run late. If no word was said, a press of up to 1.3 s counts as a tap.

</details>

**Open:** How often the level gate opens for the wrong sound, and how often talk is taken for a request, was never measured. The threshold comes from one Mac and one microphone, with [Apple's automatic gain control](https://developer.apple.com/documentation/avfaudio/avaudioinputnode/isvoiceprocessingagcenabled) left on. The size of the buffers in use was never logged. The level gate measures loudness only, so every near voice passes.

## A window becomes numbered text

A front window with 88 controls becomes 6.5 thousand characters of text in 96 to 108 ms. The first time an app is asked it takes 760 ms, of which 300 ms are a fixed pause. The source is the Accessibility tree, the description of a window that screen readers use.

A screenshot with each request would be less work. It delays the first step by 0.35 s (Opus) or 0.43 s (Sonnet), and it gives no exact targets and no names for the recogniser. Writing out the whole tree fails in another way. In an earlier version tabs, ribbon and toolbars used up the limits before the document was reached, and nothing said so. So text goes first, and a picture goes along only when text fails.

```text
App in front: Mail
Window: "Inbox" (w3)
[31] row "Riya, Meeting moved to Friday" @40,22 (selected)
- Can we move it to Friday?
[44] text box "Reply" @60,88 = "Friday works" (cursor here)
In the bars around it:
[12] button "Compose" @8,4
Open windows, front to back:
w3 Mail “Inbox”: large, 1300×820 (in front)
w5 Notes “Ideas”: small, 420×560, bottom right, just opened
Just happened by itself:
- 6 s ago a small window of Messages at the top right, gone again
The user's pointer is on: button "Compose"
```

*Built from the format rules in the code, not captured. The line with the Dock is left out.*

`@40,22` is the middle of the control in percent of the window, so text alone can answer "the one on the right". Each element is asked for 12 attributes in one call. Values of password fields are never written down, and runs of 11 or more digits are replaced.

**Reading goes by importance.** An open menu or question comes first, because nothing else reacts until it is closed. Then come the window and its pages, and last the bars that were put aside. Each pass has its own budget, so a hundred buttons in a ribbon can't use up the room of the document.

| Pass | What | Elements | Characters | Seconds |
|---|---|---:|---:|---:|
| 1 | an open menu, or the sheet or dialog with the focus | 700 | 3,600 | 0.6 |
| 2 | the window without its bars, then the pages in it | 3,500, then 4,500 | 8,800 | 1.8, then 2.0 |
| 3 | the bars that were put aside | 1,100 | 2,600 | 0.5 |

![One look in three passes. The open menu is read first, then the window and its page, then the bars around them, each with its own budget](fig/three-passes.svg)

If a budget runs out, the text says that something is missing, and the matcher accepts only complete names.

**A number belongs to an element.** A plan arrives a second or more after the look it is based on. A number in it must still mean the same control. So numbers go to Accessibility elements, compared with `CFEqual`, and no number is ever given to a second element (Hands.swift:32):

```swift
private struct Key: Hashable {
    let e: AXUIElement
    static func == (a: Key, b: Key) -> Bool { CFEqual(a.e, b.e) }
    func hash(into h: inout Hasher) { h.combine(CFHash(e)) }
}
private var numbers: [Key: Int] = [:], lastNumber = 0, found: [Int: Thing] = [:]
private func number(_ e: AXUIElement) -> Int {
    let k = Key(e: e); if let n = numbers[k] { return n }
    lastNumber += 1; numbers[k] = lastNumber; return lastNumber
}
```

With new numbers at each look, "click 7" would mean whatever is seventh when the plan arrives. The element can still change under its number, for example when a list reuses a row. So right before a click it is asked again for its role, name and position.

<a name="i-browser"></a>
**A browser is woken once.** Chromium describes its pages only on request, for example after `AXEnhancedUserInterface` is set. It then [waits 2.0 s, and each new request restarts the wait](https://chromium.googlesource.com/chromium/src/+/main/chrome/browser/chrome_browser_application_mac.mm). Code that sets the flag before every look, and looks more often than every two seconds, never gets a page. [Another project measured it](https://github.com/trycua/cua/pull/7410) with one read per second. In 24 runs no page appeared within 20 s.

Here the flag is set once per process, together with [Electron's `AXManualAccessibility`](https://www.electronjs.org/docs/latest/tutorial/accessibility). The page is then read again every 0.2 s for up to 2.6 s. Meanwhile a browser can answer with a full toolbar and [an empty page](https://chromium.googlesource.com/chromium/src/+/main/ui/accessibility/ax_mode.h). So only what is inside the page counts. With fewer than 4 controls and fewer than 80 letters it isn't there yet.

<a name="i-timeout"></a>
**Incident: a local timeout that was global**

- *Symptom.* At first a busy app can block one question for 6 s. After the first check for a pop-up, every question is cut off at 0.3 s.
- *Evidence.* Found in review. [Apple documents the rule](https://developer.apple.com/documentation/applicationservices/1459345-axuielementsetmessagingtimeout).
- *Mechanism.* That check had set 0.3 s on the system-wide element for its own question. On that element the call sets the limit for the whole process. On any other element it counts for that object alone, so limits set on an app never reached its windows and buttons.
- *Repair.* One limit of 1 s for the process, set once at the start (Helper.swift:49).
- *Left open.* No check covers it. The fault depended on what had run since the start, so a fresh test wouldn't find it.

<details>
<summary><b>What "that" can mean</b>, when a picture goes along, menus, slides, traps of the API</summary>

A pointing word has no name to match, so the text has to carry the evidence:

| Words | What goes along with the request |
|---|---|
| "this", "it" | selected text, the control under the pointer, the field with the cursor |
| "the one on the right", "the second" | the place of each control in percent |
| "the small one" | all windows with size, place and "just opened" |
| "what was that?" | pop-ups, notifications and small windows of the last 45 s, and the picture from that moment |
| "again", "the other one" | what was asked, done and answered before |

- **A picture goes along** on a page with almost nothing to read and on sites that draw their content. Words about a place or a colour, a correction and a pop-up ask for one too. It is the newest frame of the stream that watches the screen, so nothing has to be captured.
- **Missing values look like values.** Asked for 12 attributes at once, the call puts [an `AXValue` that holds an error](https://github.com/phracker/MacOSX-SDKs/blob/master/MacOSX11.3.sdk/System/Library/Frameworks/ApplicationServices.framework/Versions/A/Frameworks/HIServices.framework/Versions/A/Headers/AXUIElement.h) in the place of each missing one. It has the same type ID as a position or a size and has to be filtered out.
- **The first hit test in Chromium is an estimate.** It is [answered from bounding boxes](https://chromium.googlesource.com/chromium/src/+/main/docs/accessibility/browser/how_a11y_works_3.md) while a proper one runs in the background, and only the next question gets that result. The code asks each point once, so overlapping layers can mislead it.
- **Native menus** are windows at the pop-up level. If the focus doesn't lead to one, the app asks what lies on its middle line, every 26 points. **Menus drawn by a page** are part of the page, so the code compares with the last look: a new one has been opened. It gets one Escape only, because a second could end a slide show.
- **Slides.** A tool takes a picture, presses a key and compares grey copies of 64 × 40 cells. If fewer than 6 cells changed, the end is reached, and it pages back. Answering a question from the pictures of 12 slides took 4.5 s (Opus) and 5.1 s (Sonnet), both correct. By the constants the paging alone takes at least 5.0 s, so it comes on top.
- **Whole documents** are read up to 14,000 elements, 120,000 characters or 4 s.
- **One look at a time**, published in one step. Queued double looks had sent out numbers that no longer existed. A look stays valid for 15 s if the watcher saw no change, and for 6 s without the watcher.
- **Password managers** are never read and are cut out of every picture. A capture filter is a list of apps at one moment. So when one starts, the current picture is dropped and the filter renewed three times.

</details>

**Open:** In [one study](https://arxiv.org/html/2507.16704v1) 36 % of 99 popular Mac apps had a complete tree and 18 % none. The wake-up flag is the one VoiceOver sets, and the app never takes it back. [Others report misplaced windows](https://github.com/Hammerspoon/hammerspoon/issues/3224) from it. Rows that are scrolled away are still asked for their place, so long tables run into the limit. `AXVisibleRows` would avoid that for native tables and isn't used. A row that takes its name from its children passes the check before a click even if its content is new.

## Words and screen decide when a sentence ends

"Open Settings" needs 0.38 s of silence, "open the report and" needs 2.3 s. The words decide it, together with the current screen.

One fixed limit is too long for the first and too short for the second. A developer [replayed 412 recorded answers](https://dev.to/ji_ai/silero-vad-endpointing-500ms-of-silence-cut-off-97-of-412-answers-4kfo). A limit of 500 ms cut off 97 of them, and 1,200 ms still 19. A rule that looks at the last word cut off 11.

`patience()` (Helper.swift:282) returns the silence that a sentence needs. The checks run in this order:

| Said so far | Silence needed |
|---|---|
| an answer to an open question | 0.5 s, in practice 1.1 s, because only the second timer runs then |
| exactly one control on this screen fits, or a known command | 0.38 s. For nine single words that often go on, such as "play" or "back", 0.8 s |
| the last word is one of some 80 small words or 30 bare verbs, or a comma follows | 2.3 s |
| up to 8 words about a message, without its content | 1.5 s |
| fewer than three words | 0.9 s |
| anything else | 0.7 s |

The second row calls the matcher that would carry the command out. So the same words can be complete on one page and unfinished on another. Some sentences that end in a small word, such as "turn it on", are recognised as complete.

Every 40 ms the result is compared with two clocks:

```text
v = seconds since the last loud sound     w = seconds since the words last changed
need  = patience(words, screen)
limit = need               no guess is running, or its first step is there
        max(need, 1.7)     the model is still working on the guess
        max(need, 2.4)     it answered "...", so the sentence was cut off
over  = v > limit and w > 0.3
```

In rooms that never get quiet, a second timer goes by the words alone. It fires `need` plus 0.6 s after their last change. While the model is at work it waits at least 1.9 s, and after three dots 2.6 s. A complete plan ends the wait after at most 1 s.

**The model starts before the end.** After 0.2 s without voice (0.36 s above 45 characters) the unfinished sentence leaves as a guess. The model may plan, answer and call tools, while an action gate holds back every step. If the final sentence has the same letters and digits, the action gate opens and the plan starts. If the words change, the guess is interrupted and the conversation kept. A sentence gets at most 4 guesses plus one per 60 characters.

The first action of a normal sentence then comes 1.60 s after the last sound, against 2.08 s without guessing. With 1.5 s of patience it is 1.60 against 2.88 s. All of this is computed, for words that are still 0.1 s after the sound and 1.36 s from request to first step. The guess also helps to decide when the sentence is over. While it runs, listening on costs nothing, because the answer needs that long anyway. One action passes the action gate on purpose: an app or a site opens 0.32 s after its complete name.

<a name="i-dots"></a>
**Incident: three dots, two orders of arrival**

- *Symptom.* A complete sentence gets no answer.
- *Evidence.* Found in review, now forced by a scripted conversation.
- *Mechanism.* The model has two control replies: three dots for "cut off" and a dash for "not meant for me". The test for the dash also strips dots. The reply to a guess can arrive before or after the app decides that the sentence is over. Dots that came later were read as "not for me", and the request ended in silence.
- *Repair.* Each order has its own path, and both cause one more request.
- *Left open.* "Dots first, then nothing more" has no test.

<details>
<summary><b>A guess as the model reads it</b></summary>

The text around the words is written by `send()` (Helper.swift:652). Every uncertainty of the pipeline is passed on in plain language, and the model has a cheap way to say no.

```text
open the shopping list and
(A second speech recognizer heard: “open the shopping list in”. Take what makes sense,
above all for names you can see on the screen.)
(They may not have finished talking. If this is clearly cut off in the middle, so that
acting now would be acting on half of it, use no tools and answer only with three dots.)
(Hands-free: the microphone stays open, so it also hears other people, calls and videos.
Act only when this is clearly said to you: … use no tools and answer only with a dash.)

<screen>
App in front: Notes
…
</screen>
```

</details>

**Open:** How often people are cut off was never counted. That is the most important missing number. Pitch and rhythm are ignored. How many guesses are thrown away isn't known either, and each one is a paid request.

## One control or none

Matching a sentence against 88 to 200 controls takes 0.5 ms. If two controls could be meant, the matcher returns nothing, and the model decides.

The usual measure for nearly right names is edit distance. It fails on misheard words, since "clawed" and "Claude" differ in 3 of 6 letters. And the nearest name is a wrong click whenever the right one isn't on the screen.

The matcher (Aim.swift) splits a sentence into a verb and a name. Words that point, such as "it", send it to the model at once. Words such as "second" or "red" demand an exact name. For *n* said words and a name whose head has *H* words, the score is

```math
\mathrm{score} = 0.7 \cdot \frac{1}{n}\sum_{i=1}^{n} s_i
  \; + \; 0.3 \cdot \min\left(1, \frac{n}{\min(6, H)}\right)
```

The head is the part before the first comma, colon, bar or bracket. "Riya, see you at 5" is about Riya. If both sides are equal when written in one piece, the score is 1, so "back end" finds "Backend". Otherwise each said word takes its best unused partner:

| Said word against word on the screen | *s* |
|---|---:|
| equal | 1 |
| the screen word begins with it (4 letters or more), and only digits follow | 0.97 |
| they differ by a plural | 0.96 |
| one word said as two, or two as one | 0.95 |
| the screen word begins with it (4 letters or more) | 0.90 |
| same sound key | 0.88 |
| nearly the same spelling, another sound | 0.82, never enough alone |
| no partner at all | the control is out |

A partner behind the head, from the fourth word on, counts 72 %. Digits rule out the looser comparisons, so "invoice 2023" doesn't find "Invoice 2025". The sound key folds groups such as `ph`, `ck` and `th`, drops the vowels and merges repeats. "Clawed" and "Claude" both become `kld`.

`pick()` (Aim.swift:100) returns a control only if its score is at least 0.74 and leads the next one by 0.12. A link and the button inside it count as one. These scores come from a port of the code, on invented names:

| Said | Best | Second | Result |
|---|---|---|---|
| open setings | 0.916 Settings | 0.716 Settings and privacy | click |
| open medow budget | 0.858 Meadow Budget Overview | none | click |
| open the invoice | 0.850 Invoice 2025 | 0.850 Invoice 2024 | to the model |
| open friday | 0.804 "Riya, Meeting moved to Friday" | none | click, which is debatable |
| open slack | 0.916 Slick, Slack isn't on the screen | none | wrong click |

The score comes last in a fixed order. Before it stand the user's own rules, sentences that failed here in the last day (they go to the model), slide keys and exact names. Then come apps, general shortcuts and habits. Without the slide keys, "back" in a web presentation would press the browser's own button and leave the deck.

<details>
<summary><b>The scoring function</b> (Aim.swift:68)</summary>

```swift
static func score(_ g: Goal, _ name: String) -> Double? {
    let w = g.words, all = Array(words(name).prefix(18)), top = words(head(name))
    guard !all.isEmpty, !w.isEmpty else { return nil }
    if g.joined == top.joined() || g.joined == all.joined()
        || w.joined() == top.joined() { return 1 }
    if g.exact { return nil }
    // …
    var used = Set<Int>(), sum = 0.0, sure = 0
    for (k, x) in w.enumerated() {
        var best = 0.0, at = -1
        for (i, y) in all.enumerated() where !used.contains(i) {
            let v = like(x, y); if v > best { best = v; at = i } }
        // …
        guard best >= 0.8 else { return nil }
        if best > 0.85 { sure += 1 }
        used.insert(at); sum += at < max(3, top.count) ? best : best * 0.72
        // …
    }
    guard sure > 0 else { return nil }
    return 0.7 * sum / Double(w.count) + 0.3 * min(1, Double(w.count)
        / Double(max(1, min(6, top.count))))
}
```

The second cut handles one word on the screen that was said as two, or the other way round. The result is cached per sentence and look, because `patience()` asks 25 times a second.

</details>

**Open:** The constants were chosen by hand, without a sweep. A said number of four or more digits also matches a longer one that begins with it. No unit check calls `score()` or `pick()`. Only the pretend screens of the [judge](#the-tests-miss-what-needs-a-real-desktop) cover them.

## Two protocols share one pair of pipes

Requests to the model and tool calls back to the app travel on the same two pipes. Both sides send requests, and no port is open.

The direct way would be the Messages API over HTTPS. It gives full control over streaming and connections, but it needs an API key and code for history, retries and cache markers. `claude` brings these along and runs on the user's plan. The price is a process per connection and a dependency on its behaviour. The two were never compared by measurement.

Two other ways to offer the tools were judged by their documentation and not tried. An MCP server over stdio [is started by its client](https://modelcontextprotocol.io/specification/2025-06-18/basic/transports), so it would need another channel to the app that holds the permissions. A server on localhost would be a port that can click and type. Its calls would also travel apart from the fragments they were written in, and [acting on an unfinished plan](#the-plan-overtakes-its-own-request) depends on their order.

The flags turn a coding agent into an engine that can use only what the app offers ([documentation](https://code.claude.com/docs/en/cli-reference), Helper.swift:1309):

```text
claude -p --model … --effort low --verbose --include-partial-messages
  --input-format stream-json --output-format stream-json
  --mcp-config {"mcpServers":{"mac":{"type":"sdk","name":"mac"}}} --strict-mcp-config
  --tools WebSearch --allowedTools mcp__mac__do,…,WebSearch
  --system-prompt … --setting-sources "" --no-session-persistence
```

`"type":"sdk"` makes whoever holds the other end of the pipes the tool server, and `--strict-mcp-config` keeps other servers out. `--tools WebSearch` removes the built-in tools, the shell among them. By the documentation it also saves a round trip. `claude` [defers MCP tools behind a search](https://code.claude.com/docs/en/mcp#configure-tool-search) by default, and without the search tool they load at once.

One message on the wire:

```text
app> {"type":"control_request","request_id":"hello",
      "request":{"subtype":"initialize","hooks":null}}
      … MCP "initialize" and its answer, in the same envelopes as here:
cli> {"type":"control_request","request_id":"r1","request":{"subtype":"mcp_message",
      "server_name":"mac","message":{"jsonrpc":"2.0","id":1,"method":"tools/list"}}}
app> {"type":"control_response","response":{"subtype":"success","request_id":"r1",
      "response":{"mcp_response":{"jsonrpc":"2.0","id":1,"result":{"tools":[…]}}}}}

app> {"type":"user","message":{"role":"user","content":[{"type":"text",
      "text":"write a message to Riya … <screen>…</screen>"}]}}
cli> {"type":"stream_event","event":{"type":"message_start",…}}       first sign of life
cli> {"type":"stream_event","event":{"type":"content_block_start","index":0,
      "content_block":{"type":"tool_use","name":"mcp__mac__do",…}}}
cli> {"type":"stream_event","event":{"type":"content_block_delta","index":0,
      "delta":{"type":"input_json_delta","partial_json":"{\"steps\": [{\"do\":"}}}
      … more fragments, and the app is already clicking …
cli> {"type":"control_request","request_id":"r2","request":{"subtype":"mcp_message",
      "server_name":"mac","message":{"jsonrpc":"2.0","id":2,"method":"tools/call",
      "params":{"name":"do","arguments":{"steps":[…],"final":"Typed it"}}}}}
app> {"type":"control_response","response":{"subtype":"success","request_id":"r2",
      "response":{"mcp_response":{"jsonrpc":"2.0","id":2,"result":{"content":[{"type":
      "text","text":"Done, and the user has been told. Answer only with a dash."}]}}}}}

app> {"type":"control_request","request_id":"cut1","request":{"subtype":"interrupt"}}
app> {"type":"user","message":{…}}                  the next sentence, right behind it
cli> {"type":"result","subtype":"error_during_execution",…}      ends the old turn
cli> {"type":"stream_event",…}                      from here on the new one
```

*Reconstructed from the code, the test double and the [source of the public SDK](https://github.com/anthropics/claude-agent-sdk-python/blob/main/src/claude_agent_sdk/_internal/query.py). `…` marks content left out. I found no specification of the control envelope.*

**Interrupting without waiting.** The last four lines hold a trap. An interrupted turn still ends with its own `result`, and [the documentation](https://code.claude.com/docs/en/agent-sdk/python) tells callers to drain it before the next question. The app counts instead. Each interrupt adds 1 to `skip`, and each `result` takes 1 away. While `skip` is above zero, events are ignored and tool calls refused (Helper.swift:1400). If no `result` comes within 2.5 s, the process is replaced.

**Repeating only while nothing can have happened.** Before the first event of an answer no step can have run. After it, a repeat could click twice. A watchdog checks twice a second:

| Silence | What the app does |
|---|---|
| a tool call is with the app, for example an open question | resets the clock, however long it takes |
| no network path for 1.2 s | says so |
| no first event for 5 s, or 7 s on a new connection | asks a second connection in parallel. The first to answer wins, the other is closed |
| no first event for 8 s | tells the user, and gives up after 32 s |
| 28 s without a byte once the answer has begun | gives up |

The second connection gets a summary of what came before and the whole screen. It isn't opened while the kernel reports memory pressure. The wait for the first event is counted from the request. When it was counted from the last byte, every `api_retry` line of the tool restarted the wait.

<a name="i-sigpipe"></a>
**Incident: a child that could take its parent down**

- *Symptom.* None was seen. If `claude` ended while a tool call was open, the app could have ended with it.
- *Evidence.* Found by reading, while this text was written.
- *Mechanism.* The app writes the tool result into a pipe without a reader. [The system answers with SIGPIPE](https://pubs.opengroup.org/onlinepubs/9799919799/functions/write.html), which ends a process by default. The write stood behind `try?`, which catches errors and no signals.
- *Repair.* The signal is ignored from the first line of `main`. The bytes of a closed process can't reach the next request any more either.
- *Left open.* The records hold no test of these repairs.

<details>
<summary><b>The complete MCP server</b> in one <code>switch</code>, and the 20 tools</summary>

It needs no library, no port and no thread. A notification has no id, yet the envelope around it still needs an answer (Helper.swift:1385).

```swift
case "control_request":
    guard let id = o["request_id"] as? String, let r = o["request"] as? [String: Any]
    else { return }
    func answer(_ x: [String: Any]) {
        send(["type": "control_response", "response": ["subtype": "success",
              "request_id": id, "response": x] as [String: Any]]) }
    guard r["subtype"] as? String == "mcp_message",
          let m = r["message"] as? [String: Any] else {
        answer(["behavior": "deny", "message": "Not available"]); return }
    func rpc(_ x: [String: Any]) {
        var j: [String: Any] = ["jsonrpc": "2.0", "result": x]
        if let i = m["id"] { j["id"] = i }
        answer(["mcp_response": j]) }
    let q = m["params"] as? [String: Any] ?? [:]
    switch m["method"] as? String {
    case "initialize": rpc(["protocolVersion": q["protocolVersion"] as? String
        ?? "2024-11-05", "capabilities": ["tools": [:] as [String: Any]],
        "serverInfo": ["name": "mac", "version": "1"]])
    case "tools/list": rpc(["tools": Helper.tools])
    // …
    default: rpc([:])
    }
```

The cut is `tools/call`. It hands the arguments and a reply closure to the app, or refuses while `skip` is above zero.

The tools are `do`, `window`, `drag`, `look`, `read`, `flip`, `find`, `file`, `facts`, `when`, `learn`, `click`, `type`, `key`, `scroll`, `menu`, `open`, `mac`, `point` and `wait`. Nearly everything goes through the first one, which takes a list of steps with 12 kinds of action. `MAX_MCP_OUTPUT_TOKENS=120000` makes room for up to 24 pictures in one result.

Four traps for anyone who rebuilds this:

- A `result` line carries tokens for one turn, but dollars [for the whole process so far](https://code.claude.com/docs/en/agent-sdk/cost-tracking). The app adds the tokens and takes differences of the dollars, discarded guesses included.
- When an API failure ends a turn, [`is_error` is true and the subtype can still say success](https://code.claude.com/docs/en/headless).
- A picture has two encodings. In a user message it is `{"type":"image","source":{"type":"base64","media_type":…,"data":…}}`, in a tool result `{"type":"image","data":…,"mimeType":…}`.
- An interrupt stops what is running. Messages still in the queue are processed afterwards and may share one `result`. Counting alone could hang then, and the limit of 2.5 s catches that.

</details>

**Open:** The app doesn't check which `claude` it talks to, although the tool's `init` event can [name the protocol features it supports](https://code.claude.com/docs/en/headless). The same page announces a bare mode as the future default of `-p`. That mode doesn't use the subscription login, which this app relies on. System prompt (about 8,700 characters) and tool schemas stay fixed while a process lives, which the prompt cache needs. But the tool list is sent without sorted keys, and [random key order breaks caches](https://platform.claude.com/docs/en/build-with-claude/prompt-caching). What that costs after a restart wasn't measured. Neither was the time the main thread spends on parsing the model's output and writing pictures into the pipe.

## The connection decides the wait

With Opus the same request took 1.24 s on the fastest of five connections and 2.30 s on the slowest. 90 fewer lines of screen text saved nothing. A picture cost 0.35 to 0.43 s.

The clock runs from sending the request to the first step that can be executed. The screens were pretend ones, with six kinds of request in mixed order. The first experiment gave each condition a connection of its own and seven requests, 56 in all. Medians in seconds:

| Unpaired | long screen, 130 lines | short, 40 lines | long + picture, 1280 px | long + picture, 900 px |
|---|---:|---:|---:|---:|
| Opus | 1.52 | **1.02** | 1.54 | 2.14 |
| Sonnet | 1.64 | 1.64 | 2.01 | 1.46 |

Read alone, it says that a short screen saves Opus half a second. But the table contradicts itself. For Opus the smaller picture costs 0.62 s and the larger one 0.02 s. For Sonnet a request with a picture is 0.18 s faster than the same request without one. No real effect looks like that. Seven requests on one connection are seven readings of one sample, so the rows had compared connections.

The second experiment sent every condition over the same five connections, three times each. The difference was taken inside each connection:

| Paired, 15 requests per condition | long, median (mean) | short | + picture | same screen, not sent again |
|---|---:|---:|---:|---:|
| Opus | 1.36 (1.55) | +0.03 | +0.35 | −0.09 |
| Sonnet | 1.32 (1.44) | +0.02 | +0.43 | +0.04 |

The long request alone, connection by connection, shows the reason (last two columns computed):

| | 1 | 2 | 3 | 4 | 5 | Standard deviation | Pairs that differ by 0.5 s or more |
|---|---:|---:|---:|---:|---:|---:|---:|
| Opus | 1.24 | 1.36 | 1.27 | 1.57 | 2.30 | 0.44 | 4 of 10 |
| Sonnet | 1.07 | 1.26 | 1.33 | 1.88 | 1.64 | 0.32 | 4 of 10 |

*The record calls the five values "per connection". They average to the overall means of 1.55 and 1.44 s, so I read them as means of three requests.*

Take any two of these connections and send both the same prompt. In 4 of 10 cases they differ by as much as the "effect" in the first table. For Opus all four cases contain the slowest connection, so one bad draw is enough.

![Three panels. Unpaired medians suggest that a short screen saves half a second. The same request differs by up to a second between five connections. Inside each connection the short screen saves nothing](fig/connections.svg)

Pooled medians mislead even in the second experiment. Sonnet's short screen has a median of 1.52 s against 1.32 s, and the paired difference is 0.02 s. For compilers, [Mytkowicz and colleagues](https://sape.inf.usi.ch/publications/asplos09) showed in 2009 that a harmless detail of the setup can be larger than the effect.

Token counts predict the wait badly. The 90 lines are 1,890 tokens and cost no measurable time. A 1280 px picture is only 1,337 tokens, and a picture cost 0.35 s or more. (Token counts are differences in the first experiment.)

**Choosing instead of repeating.** I also sent each request to two or three connections that were already quick and took the first answer. That gave medians of 1.11 to 1.13 s, against 1.14 to 1.16 s for one of them alone. Write the time of a request as *C* + *E*, where *C* belongs to the connection and *E* to the single request. [Hedging](https://www.barroso.org/publications/TheTailAtScale.pdf) takes the minimum over *E*, and that pays off where *E* has a long tail. Here *C* varies by up to a second and stays. So the choice is made once per connection. Hedging has kept one job, the second copy after 5 s without a first event.

In a quiet moment the app opens three processes and asks each three questions with a one-word answer (`pick()`, Helper.swift:395). The first answer is dropped, and the slower of the other two counts. The app changes over only if that takes at most 88 % of the current time. The log shows three candidates and the connection in use, in seconds to the first sign of an answer:

```text
connections: 0.74 0.93 0.71, now 2.37
```

With the five measured values the best of three would average 1.26 s, against 1.55 s for a random one (computed over all triples of the Opus row). That is an upper estimate. A short probe can choose wrongly, and the lowest of three noisy values is partly luck.

<a name="i-four"></a>
Choosing too early has a price. One request took 10.56 s to react, because four connections were being opened at once and memory ran short. Now one is warmed first, and the search waits for 1.5 s of silence.

<details>
<summary><b>More log lines</b>, web search, the race between two models, cost</summary>

Seconds to the first sign of an answer, for three candidates and the connection in use. One line has no value for the latter:

```text
0.89 0.91 0.82, now 1.59
0.78 0.77 1.10, now 1.21
1.41 0.71 0.95
0.74 0.93 0.71, now 2.37
1.20 1.13 10.88, now 13.05
```

- Offering web search cost nothing until it was used, and then 6 to 8 s. So weather, time zones and currencies go to direct services, in about 1 s.
- A race gave 1.26 s for Opus against 1.54 and 1.78 s for Sonnet. It has the flaw of the first table, because two models never share a connection. So this text ranks none.
- A connection counts as tired after more than 24 requests and is closed after more than 60. A comment in the code says that long conversations get slower. No measurement stands behind that.
- All latency experiments together cost about 6 dollars at list price.

</details>

**Open:** Five connections are few, and all ran on one network. The differences per connection weren't kept, so no interval can be given. The picture size of the paired run isn't recorded. Why connections differ is unknown. Requests before and after a change of connection were never compared under control.

## The plan overtakes its own request

A step runs as soon as its own closing brace has arrived. At that moment the tool call it belongs to doesn't exist yet. In one trace the first letters of a message stood in the other app 750 ms before the text was complete.

The [documented way](https://platform.claude.com/docs/en/agents-and-tools/tool-use/fine-grained-tool-streaming) is to collect the fragments and parse when the block closes. Then the first click waits for the last word of the plan. A tolerant parser is no way out. [One in a public SDK](https://github.com/anthropics/anthropic-sdk-typescript/blob/main/src/_vendor/partial-json-parser/parser.ts) drops an unfinished number and closes the object, so `{"do":"click","n":4` becomes `{"do":"click"}`. [Another](https://gregale.dev/articles/openai-streaming-tool-calls-partial-arguments) kept the number, and a refund of 1,250 dollars became 1.25.

The model is told to put every step it already knows into one tool, `do`, whose argument is a list. A scanner counts brackets outside of strings, byte by byte, and hands out only complete objects (`scan()`, Helper.swift:1414):

| Fragment | What the app can use |
|---|---|
| `{"steps": [{"do":` | nothing |
| ` "click", "n": 4` | nothing, 44 is cut in two |
| `4}, {"do": "type", "n": 44,` | step 1, click 44. The pointer starts to move |
| ` "text": "On my` | the open text `On my`, typed as soon as the click is done |
| ` way, ten` | the open text `On my way, ten` |
| ` minutes."}],` | step 2 is complete |
| ` "final": "Typed it"}` | nothing new, `tools/call` follows |

*The cut points are an example. The right column was computed with a port of the scanner.*

A `Plan` object stands in for the missing request. It holds the position, the first failure and an empty slot for the reply. If step 1 fails while step 3 is still being written, the error waits there for its request. When the call arrives, `act()` checks that what was done is the beginning of what was asked (Helper.swift:847):

```swift
if name == "do", let p = plan, p.turn == mine, !p.whole {
    let l = a["steps"] as? [[String: Any]] ?? []
    if !(Array(l.prefix(p.list.count)) as NSArray).isEqual(to: p.list) {
        p.bad = "The plan changed while it was being carried out. Look again."
    } else { p.list = l }
    p.last = a["final"] as? String; p.whole = true; p.back = back; written(p)
    if let q = pen, q.plan === p { q.whole = true }; pump(); return
}
```

Without the comparison, a changed plan would go on at the old position. The same check now runs on every longer version of the plan. So a stream that breaks and starts over with other steps ends the plan too. If the call carries a `final` sentence and the screen has changed, the app tells the user itself. That saves one more round trip.

![The plan overtakes its own request. The click and the first letters happen while the tool call is still being written](fig/plan-overtakes.svg)

**Typing into an open string.** The scanner also reports a step whose text isn't finished. Two statements complete the document and leave the rest to the normal parser (`typing()`, Helper.swift:1433):

```swift
if let u = t.range(of: #"\\u[0-9a-fA-F]{0,3}$"#, options: .regularExpression) {
    t.removeSubrange(u) }
guard let o = try? JSONSerialization.jsonObject(with: Data((t + "\"}").utf8))
        as? [String: Any],
      let x = o["text"] as? String, !x.isEmpty else { return nil }
return (s.done.count, o, x)
```

Half a `\u` escape is cut off, a quote and a brace are added, and the real parser does the unescaping. If it fails, the app waits for the next fragment. It types along only into an empty, editable field that isn't secure, and never into a terminal. The position counts UTF-16 units, and a lone first half of a surrogate pair waits for its second. In Swift [a combining mark can change the last `Character` without changing the count](https://github.com/swiftlang/swift-book/blob/main/TSPL.docc/LanguageGuide/StringsAndCharacters.md), so counting characters would skip Hindi vowel signs.

**The order of the fields is only a wish.** The app needs the target `n` before the text. Without it, it types into the field that has the cursor, if that is empty. The tool's description asks for that order in words. The schema can't, because Swift dictionaries are written out in random key order. If text was typed before its target arrived, that is noticed and reported to the model.

**Fragments alone don't prove streaming.** By default the API [buffers each value until it is complete](https://platform.claude.com/docs/en/agents-and-tools/tool-use/fine-grained-tool-streaming) and then sends it in pieces that look like a stream. `claude` [turns that off on the Anthropic API and leaves it on for gateways](https://code.claude.com/docs/en/env-vars). There the early start would vanish without an error.

Acting early also gives up a guarantee. If a stream breaks after a complete tool call, `claude` [doesn't repeat the request](https://code.claude.com/docs/en/errors#automatic-retries), because the call could run twice. It can't know that this app has already carried out half of an unfinished one.

<details>
<summary><b>The scanner</b> that decides when a real click may happen</summary>

```swift
guard let k = d.range(of: Data("\"steps\"".utf8))
else { return ([], nil, false, false) }
// …
for i in k.upperBound..<d.endIndex {
    let c = d[i]
    if inText { if skip { skip = false } else if c == 0x5C { skip = true }
                else if c == 0x22 { inText = false }; continue }
    switch c {
    case 0x22: if !open { return ([], nil, false, false) }; inText = true
    case 0x5B: if open { depth += 1 } else { open = true }
    case 0x7B: if depth == 0 { from = i }; depth += 1
    case 0x7D, 0x5D:
        if depth == 0 { return (out, nil, false, false) }; depth -= 1
        if c == 0x7D, depth == 0, let f = from {
            guard let o = try? JSONSerialization.jsonObject(with:
                d.subdata(in: f..<i + 1)) as? [String: Any]
            else { return (out, nil, false, false) }; out.append(o); from = nil }
    default: break
    }
}
return (out, from, inText, skip)
```

It works on bytes. All structural characters are ASCII, and [ASCII values don't occur inside longer UTF-8 sequences](https://www.rfc-editor.org/rfc/rfc3629.txt). It starts from the front at every fragment. That is quadratic, about 143,000 byte visits for a plan of 2,000 bytes in fragments of 14 (computed). In return it needs no state, so each test is a single string.

</details>

**Open:** There is no transaction, so steps that were done stay done. Unit checks cover the scanner and the open string. The loop that types along is switched off in the scripted tests, and nothing automated covers it.

## Speech during work holds back the next step

Speech stops the next step and nothing else. The step under way finishes, the model goes on thinking, and the finished sentence decides.

Cancelling on any speech would be less code. But then talk in the room ends a task, and a repeated request starts over. Users do repeat what seems not to work. In an earlier version each repetition cancelled the running attempt and began at zero, so a slow request never ended.

```mermaid
stateDiagram-v2
    direction LR
    state "listening, work held back" as cut
    state working {
        thinking --> acting: first step
        acting --> thinking: result to the model
    }
    [*] --> listening: key tapped
    listening --> listening: guess sent, action gate closes
    listening --> working: sentence over
    listening --> done: general shortcut
    working --> asking: Guard asks
    asking --> working: yes, no, or 90 s
    working --> done: answer, or plan finished
    working --> failed: error, or no answer
    working --> cut: the user speaks
    cut --> working: goes on, or is corrected
    done --> listening: 1.5 s, or speech
    failed --> listening: 3 s, or speech
```

| The user says | The running task |
|---|---|
| the same request again, or "are you there" | goes on |
| "stop", "cancel it", "ruko" | is dropped |
| anything else | is interrupted, and the new request says what was going on |
| … and the model answers with a dash | is given back: that wasn't meant for you, carry on |
| one short word, such as "next" | isn't held back. The word is done afterwards, if the task ends within 9 s |

"The same" means that every word with a meaning has a partner in the other sentence, in both directions. "Send it to Riya" and "send it to Maya" stay different.

Three variables decide what may happen next:

- `gate` is the action gate. It is closed exactly while a guess runs or the user talks over the work. I checked that at all 12 places that write it, by reading.
- `running` is the single permit to act. It is taken in 3 places, and every way out has to give it back.
- `turn` is an epoch counter. Each callback carries the value it was made for and does nothing once that is out of date, like a write with an old [fencing token](https://martin.kleppmann.com/2016/02/08/how-to-do-distributed-locking.html).

One case shows what the counter is for. When a plan carries a `final` sentence, the app ends the request itself, tells the model to answer with a dash and raises `turn`. The dash that comes back is out of date, so it can't be read as "not meant for me".

Written down, the machine has eight invariants. 27 of the 60 defects from a [review of the source](#the-tests-miss-what-needs-a-real-desktop) broke one of them (my count):

| Invariant | Broken by |
|---|---:|
| The permit to act comes back on every way out | 2 |
| No request ends without an action, an answer, a question or a sign | 5 |
| The same words again don't start the work again | 2 |
| A step is carried out at most once | 3 |
| Every spoken word is used once, by the reader whose turn it is | 5 |
| The first interrupted task is remembered | 2 |
| A yes counts for this text, in this app | 4 |
| Nothing old decides: no old numbers, pictures or fading windows | 4 |

<a name="i-permit"></a>
**Incident: the permit that was never given back**

- *Symptom.* The user interrupts while text is being typed. After that no request can act until the app is restarted.
- *Evidence.* Found in review. There is no log of it.
- *Mechanism.* On an interruption the permit stays with the step under way, which returns it when it ends. The typing loop ended without doing so. Two safety nets failed with it. Escape went through the same function. The watchdog stood still, because it doesn't count while a tool call is with the app.
- *Repair.* `leave()` on all three early exits of the loop (Helper.swift:889).
- *Left open.* No test reaches the loop. A permit object that returns itself when it is destroyed would rule out the whole class.

<details>
<summary><b>The two releases that belong together</b> (Helper.swift:554 and 889)</summary>

The condition in `drop()` is right only because `leave()` exists.

```swift
private func drop() {
    turn += 1; late = nil; parked = nil; let w = waiting; waiting = []
    w.forEach { $0.3([["type": "text", "text": "Stopped by the user."]]) }
    if let p = plan {
        plan = nil; chain = false; if !p.busy { running = false }
        p.back?([["type": "text", "text": "Stopped by the user."]]) }
    brain.interrupt()
}
// …
func leave() {
    if self.pen === q { self.pen = nil }; self.running = false; self.next() }
```

</details>

**Open:** Two candidates were found by reading. A single word in the last 0.55 s of a task can be lost. The same request, said again while a question is open, still counts as a no.

## A modifier flag outlives its key

Control + right arrow is four events. Sent as two, with the flag only on the arrow, it left Control pressed for as long as it was measured, 3.0 s.

Synthetic events enter where hardware events do (`.cghidEventTap`), because the Dock's shortcuts need that. So each of them passes every filter on its way, the app's own included.

<a name="i-circle"></a>
**Incident: a circle of two faults**

- *Symptom.* Ordinary clicks open context menus. Then a request does nothing, and neither does the next.
- *Evidence.* After a synthetic Control + arrow, `CGEventSource.flagsState` reported Control as down at 0.05, 0.3, 1.0 and 3.0 s. The session and the hardware state agreed, and a new click would have carried the flag. One log holds 18 requests that cancelled themselves.
- *Mechanism, first half.* The arrow carried the flag, and no event ever said that Control went up. [These state tables accumulate](https://developer.apple.com/documentation/coregraphics/cgeventsourcestateid) what posted events put into effect. Control + click is a right click, so a menu opens.
- *Mechanism, second half.* The next plan begins with Escape to close the menu. While the app works, plain Escape is its own stop key. It is a Carbon hot key, which is [matched before the front app gets the key](https://github.com/lwouis/alt-tab-macos/blob/master/src/macos/api-wrappers/CGSSymbolicHotKey.swift). The request cancels itself, the menu stays open, and the next plan begins with Escape again.
- *Repair.* Modifiers are events of their own, and clicks, text and scrolling carry empty flags. The hot key is released around the app's own Escape.
- *The first repair was too short.* It took the hot key back 70 ms after the key. In a live test on a busy Mac only one of three Escapes reached the page. The others came later than that, and the hot key was there again. Now the app waits until its own monitor has seen the event go by, recognised by the process number in it, for at most 1.2 s. In the two live tests since then every Escape arrived, three in all.
- *Left open.* While the key is lent out, the user's own Escape stops nothing. No automated test covers either half.

![The circle of Control and Escape. A shortcut leaves Control down, a click opens a menu, and the Escape that should close it is caught by the app itself. Below, the same sequence after the first repair, with the fixed 70 ms](fig/control-escape.svg)

| | Event | Key code | Flags | Then wait |
|---|---|---|---|---:|
| 1 | flagsChanged | 59, left Control | control | 6 ms |
| 2 | keyDown | 124, right arrow | control, fn, numeric pad | 12 ms |
| 3 | keyUp | 124 | control, fn, numeric pad | 12 ms |
| 4 | flagsChanged | 59 | none | 6 ms |

Without the fn and numeric pad marks the Dock ignores the shortcut. `press()` sends every key this way (Hands.swift:492). Key code 53 is Escape, and `onEscape` lends the stop key out:

```swift
private func press(_ k: CGKeyCode, _ g: CGEventFlags) {
    let f = (123...126).contains(k) ? g.union([.maskSecondaryFn, .maskNumericPad])
          : Hands.special.contains(k) ? g.union(.maskSecondaryFn) : g,
        hold = Hands.mods.filter { g.contains($0.0) }
    if k == 53 { onEscape?(true) }; var on: CGEventFlags = []; touched(nil)
    // Control, Command and the others go down and up like on a real keyboard. Otherwise
    // macOS takes them for still pressed, and the next click becomes a right click.
    func mod(_ c: CGKeyCode, _ down: Bool) {
        let e = CGEvent(keyboardEventSource: nil, virtualKey: c, keyDown: down)
        e?.type = .flagsChanged; e?.flags = on
        e?.post(tap: .cghidEventTap); usleep(6_000)
    }
    for (m, c) in hold { on.insert(m); mod(c, true) }
    for down in [true, false] {
        let e = CGEvent(keyboardEventSource: nil, virtualKey: k, keyDown: down)
        e?.flags = f; e?.post(tap: .cghidEventTap); usleep(12_000)
    }
    for (m, c) in hold.reversed() { on.remove(m); mod(c, false) }
    guard k == 53 else { return }
    // On a busy Mac the key can arrive late. The stop key only comes back once this one
    // has really gone past, otherwise it would catch it after all.
    if watched, !Thread.isMainThread {
        for _ in 0..<240 { usleep(5_000); if escapedAt > pressedAt { break } }
        usleep(25_000)
    } else { usleep(220_000) }
    onEscape?(false)
}
```

Four other projects reported modifiers that stay down in 2026, in [May](https://github.com/WilliamIsted/agent-remote-hands/issues/96), [August](https://github.com/NousResearch/hermes-agent/pull/93702), [November](https://github.com/TomBadash/Mouser/issues/348) and [December](https://github.com/Surfire/Vela/pull/18). The last one had a private event source, so that alone is no cure. A [fifth](https://github.com/AprilNEA/OpenLogi/issues/1653) found that Control + arrow needs both a real Control press and the two marks. In [another agent](https://github.com/code-yeongyu/oh-my-openagent/issues/10444) the stop shortcut also fires on synthetic keys, its own among them. The rule asked for there accepts only events whose source process is 0. That is the stronger repair, but a Carbon handler isn't told the source.

**A click asks first what lies there.** The app takes the control's position at that moment, glides there and asks Accessibility what lies at the point. If something else covers the control, it is pressed through `AXPress`. If that fails and another app's window is on top, the click is refused, with a sentence the model can act on. This holds for single left clicks on numbered controls that aren't text fields. A click by coordinates has no element to compare.

**Typed text is read back.** Text goes out as key events of at most 18 UTF-16 units, because the system call [keeps only 20](https://github.com/enigo-rs/enigo/blob/main/src/macos/macos_impl.rs). In chats and on unknown web pages a line break is Shift + Return, so no half message is sent. Then the last 14 letters or digits are looked for in the field. The result is yes, unsure, no or moved. The clipboard is used only if no sign of the text arrived at all. What was on it comes back if nobody has copied something since.

<a name="i-confirm"></a>
**Incident: a missing confirmation read as failure**

- *Symptom.* Text appears twice. A button is pressed twice.
- *Evidence.* Found in review.
- *Mechanism.* Some editors don't show their text to Accessibility. And a button that opens a question may answer only once that question is closed, so the call ends with `kAXErrorCannotComplete`. [Apple's header](https://github.com/phracker/MacOSX-SDKs/blob/master/MacOSX11.3.sdk/System/Library/Frameworks/ApplicationServices.framework/Versions/A/Frameworks/HIServices.framework/Versions/A/Headers/AXUIElement.h) says that this doesn't necessarily mean failure.
- *Repair.* That error counts as pressed. After "unsure" nothing is typed again. The model gets the screen and decides.
- *Left open.* How often "unsure" happens wasn't counted.

**A touch by the user holds the app back.** While the app works, a monitor compares the process number in each event with the app's own. After a foreign click, a key or 14 points of movement the app holds still, until 0.85 s after the last touch. It looks before each step, each 8 ms frame of the pointer's path and each piece of text.

<details>
<summary><b>One step in the order of its checks</b> (Helper.swift:961)</summary>

1. Does the step belong to the current request? If `turn` has changed, nothing is touched.
2. Was exactly this step tried on exactly this screen before the last look? Then it is refused. Arrows, Tab, Space and Delete are exempt, because repeating them is normal.
3. New text cancels an earlier yes to sending.
4. A request has at most 40 steps.
5. Is the app in front still the one that was read? If not, the model gets the new screen instead.
6. The number is resolved to its element, and role and name are read again.
7. `Guard` answers *fine*, *ask* or *never*.
8. The action runs on a worker queue.
9. If more steps follow, the app pauses for at most 90 ms, and after `open` it reads the new app first. After the last step it waits until the screen is at rest and reads it again.

</details>

<details>
<summary><b>Lending the stop key out</b>, telling the user from the app, and the curves of motion</summary>

Releasing the hot key alone isn't enough. Without the flag `lent`, the next change of state would take it back in the middle (Helper.swift:832):

```swift
private func lendEsc(_ mine: Bool) {
    func go() {
        if mine { lent = true
            if let e = esc { HotKeys.shared.release(e); esc = nil } }
        else { lent = false
            grabEsc(busy || state == .listening && free && !live) } }
    if Thread.isMainThread { go() } else { DispatchQueue.main.sync { go() } }
}
private func grabEsc(_ on: Bool) {
    if lent, on { return }
    // …
}
```

One field of the event tells a person from the app. A path under 14 points is no takeover (Helper.swift:512):

```swift
guard let self, let c = e.cgEvent else { return }
let way = hypot(c.location.x - self.spot.x, c.location.y - self.spot.y)
self.spot = c.location
guard c.getIntegerValueField(.eventSourceUnixProcessID) != Int64(getpid())
else { return }               // its own movements don't count
if e.type == .mouseMoved {
    if Date().timeIntervalSince(self.driftAt) > 0.3 { self.drift = 0 }
    self.driftAt = Date(); self.drift += way
    guard self.drift > 14 else { return } }        // not for a bump of the table
```

The curves of pointer, wheel and drag:

```text
glide   T = min(0.3, 0.09 + d/6000) s, times 0.6 inside a plan      one frame per 8 ms
        e(k) = 1 - (1-k^1.6)^3       lift = sin(pi * e) * min(26, d/14) points
scroll  T = min(1.5, 0.42 + S/2600) s                               one frame per 8.3 ms
        e(k) = k^2 (6 - 8k + 3k^2)     what rounding cuts off goes into the next frame
drag    40 + 90 + 30 * 11 + 110 = 570 ms       e(k) = k^2 (3 - 2k)
```

The pointer sets off gently, covers 70 % of its way in half the time (computed) and slows down before it arrives. The scroll curve starts at speed zero, is fastest after a third of the time and rolls out like a flick.

</details>

**Open:** Shortcuts use the key positions of a US keyboard. On a French one Command + A would arrive as Command + Q (derived, not tested). The fn mark of a plain arrow may outlive its key in the same way. [OpenJDK's `Robot`](https://github.com/openjdk/jdk/blob/master/src/java.desktop/macosx/native/libawt_lwawt/awt/CRobot.m) clears exactly this bit before each key event. During a drag, a scroll and the walk between spaces the app doesn't yield to the user.

## A closed window looks like an open one

In every public list, a window that its app has closed and kept looks like an open window on another space. One private query tells them apart in under 0.1 ms.

AppKit can [take a closed window off the screen without releasing it](https://developer.apple.com/documentation/appkit/nswindow/isreleasedwhenclosed). It keeps its size, title and space. "Close the small one" needs to know which windows really exist.

| Window | Public list | Marked "on screen" | Private query, option 2 | Option 7 | `AXMinimized` |
|---|---|---|---|---|---|
| in front | yes | yes | yes | yes | |
| on another space | yes | **no** | **yes** | yes | |
| minimised | yes | no | no | yes | yes |
| closed, kept by its app | yes | **no** | **no** | yes | no |

*An empty cell means that the question isn't needed.*

Rows two and four differ only in the answer to option 2. The window manager yabai [passes the same two values](https://github.com/koekeishiya/yabai/blob/master/src/space.c). The call is made in `content()` (Spaces.swift:19), and the whole window list takes 13 ms:

```swift
static func content(_ space: UInt64, hidden: Bool) -> [CGWindowID] {
    typealias F = @convention(c) (Int32, UInt32, CFArray, UInt32,
        UnsafeMutablePointer<UInt64>, UnsafeMutablePointer<UInt64>)
        -> Unmanaged<CFArray>?
    guard let f = call("CGSCopyWindowsWithOptionsAndTags", F.self)
               ?? call("SLSCopyWindowsWithOptionsAndTags", F.self) else { return [] }
    var a: UInt64 = 0, b: UInt64 = 0
    return (f(me, 0, [NSNumber(value: space)] as CFArray, hidden ? 7 : 2, &a, &b)?
        .takeRetainedValue() as? [NSNumber] ?? []).map(\.uint32Value)
}
```

With option 7 alone, every closed window would come back as an open one. All private functions are looked up at run time with `dlsym`, the `CGS` ones in SkyLight, the private client library of the window server. If those are missing, the app falls back to the windows on the current space.

<details>
<summary><b>The private functions</b> and their signatures</summary>

| Private function | Signature as used | For |
|---|---|---|
| `CGSMainConnectionID` | `() -> Int32` | the connection to the window server, first argument of the others |
| `CGSCopyManagedDisplaySpaces` | `(Int32 cid) -> CFArray` | the spaces of each display from left to right, and the current one |
| `CGSCopyWindowsWithOptionsAndTags` | `(Int32 cid, UInt32 owner, CFArray spaces, UInt32 options, UInt64* set, UInt64* clear) -> CFArray` | the window numbers on a space |
| `CGSCopySpacesForWindows` | `(Int32 cid, Int32 mask, CFArray windows) -> CFArray` | the space of a window, [mask 7 for all](https://github.com/NUIKit/CGSInternal/blob/master/CGSSpace.h) |
| `_AXUIElementGetWindow` | `(AXUIElement, UInt32*) -> AXError` | from an Accessibility element to its window number |
| `SACLockScreenImmediate` | `() -> Int32` | locks the screen |
| `DisplayServicesSetBrightness` | `(UInt32 display, Float) -> Int32` | brightness |

</details>

For windows and spaces the private calls only read. What changes something goes through public ones.

**Going to another space is a walk.** [macOS has no call to activate a space](https://github.com/koekeishiya/yabai/blob/master/src/space_manager.c). The app computes the distance, presses Control + arrow every 330 ms and reads the distance again, in up to three rounds. That corrects a swallowed key, and no system protection has to be off.

**Closing means one window by number.** The app presses the window's own close button through `AXPress` and ignores the return value. Proof is that the window's number is gone within 1.3 s. If a sheet appears instead, the app is asking something, and that is reported. Command + W closes whatever has the focus. So it comes last, and only once this window is proven to have it.

**Open:** If a function stays and changes its meaning, nothing notices. Two displays were never tested. One developer [reports](https://jorvik-software.pages.dev/notes/2026/04/10/when-the-stars-align) that macOS 27 ended the instant ways to change a space.

## How the app knows that a click worked

Neither pixels nor text can answer this alone. The app asks the pixels first and the text second, because each is wrong where the other is right.

The return value of an `AXPress` doesn't settle it either. An error may still mean that the button was pressed, as described above. In Chromium even success says little. Actions run asynchronously there, and [it reports success if the action seems valid](https://chromium.googlesource.com/chromium/src/+/main/docs/accessibility/browser/how_a11y_works_3.md).

A slide editor changes the slide while its text stays the same. A clock changes the text while nothing has happened. A checkbox changes only inside its own frame, and so does a button that merely lights up. An earlier version judged by text alone. Pages that draw their content failed wrongly, and pages with a clock succeeded wrongly.

A ScreenCaptureKit stream runs at 4 pictures a second while the app listens and at 15 while it works. With each picture the system reports [which rectangles were redrawn or moved](https://developer.apple.com/documentation/screencapturekit/scstreamframeinfo/dirtyrects), so nothing has to be compared. Three rules decide what counts:

- **What always moves is ignored.** A heat map has 20 × 12 fields. Each change adds 1 to a field, up to 9, and 0.7 per second decays. From 4 on the field doesn't count, so a video is out after 1.25 s at 4 pictures a second (computed).
- **Small changes are ignored.** Movement means more than 0.12 % of the screen.
- **The button itself is ignored.** A change inside the clicked control, plus 14 points on each side, doesn't count.

`settle()` decides how long to wait, and `any()` whether the step had an effect (Watch.swift:175 and 189):

```swift
func settle(_ since: Date, least: Double, most: Double, fixed: Double,
            still: Double = 0.17, loading: () -> Bool = { false }) {
    guard running else { Thread.sleep(forTimeInterval: fixed); return }
    Thread.sleep(forTimeInterval: least)
    while Date().timeIntervalSince(since) < most {
        lock.lock(); let m = moved; lock.unlock()
        let now = Date(), t = now.timeIntervalSince(since)
        if m > since ? now.timeIntervalSince(m) >= still : t >= max(least, 0.4) {
            if !loading() { return } }
        usleep(15_000)
    }
}
// …
static func any(_ l: [(at: Date, box: CGRect, area: CGFloat)], _ t: Date,
                _ least: CGFloat, _ but: CGRect) -> Bool {
    l.contains { $0.at > t && $0.area > least && (but.isNull || !but.contains($0.box)) }
}
```

The screen is at rest 0.17 s after the last movement, or after 0.4 s if nothing moved. After a click the wait ends at 1.6 s in any case. If the pixels say no, the window is read again and compared, without clocks, counters and control numbers.

![Changed area of sixteen pictures against the three thresholds, and one field of the heat map while a video plays](fig/settling.svg)

If neither has changed, the plan isn't done, and the model is told to find another way. The model can claim success too. If it answers "Opened it" without having used a tool, it gets the sentence back once, with the remark that nothing happened.

<details>
<summary><b>What else the watcher does</b>: pop-ups, "tell me when it's done", its cost</summary>

- **Things that appear by themselves.** A change of more than 0.3 % is examined if the user was still for 0.8 s and the app for 1 s. The app asks Accessibility at three points of the area and climbs to a sheet, an alert or a status message. Browsers [set these roles from ARIA](https://www.w3.org/TR/core-aam-1.2/). The model hears of the last four events.
- **Two queues.** Those questions can be slow. When they ran on the queue that receives the pictures, "at rest" and the newest picture were both stale.
- **"Tell me when this is finished."** A window is checked every 2.5 s until some words appear or go away. For words that appear one reading is enough. For words that go away it takes two in a row.
- **Its own steps teach the heat map nothing.** For 1.2 s after each step it doesn't learn. Otherwise paging quickly through slides would look like a video. The price is that a page with a playing video keeps the app waiting nearly to the limit.
- **Limits of waiting.** 1.6 s after a click, 1.3 s after typing or scrolling, 2.0 s after opening an app, 3.5 s after an address.
- **Cost.** The first picture came after 0.34 s. The app's own share was 0.28 % CPU at 4 pictures a second. The base of that percentage wasn't recorded, and what the system spends on capturing isn't in it.

</details>

**Open:** A video in full screen hides everything, and then only the text decides. A chat message that arrives right after a useless click counts as success. Neither error has a measured rate. Only the main display is watched.

## Five kinds of step need a yes

Sending, paying, losing something, granting a permission and running code need a yes. About 95 lines of the app, called `Guard`, decide which steps those are. The model can't change them or answer the question. It can't describe a step wrongly either, because the app reads the label from the screen itself.

Leaving the question to the model isn't enough. [A browser agent of 2025](https://openai.com/index/operator-system-card) asked before 92 % of the risky steps. Asking every time has its own cost. Users of a coding agent [accepted 93 % of its prompts](https://anthropic.com/engineering/claude-code-auto-mode), and a prompt that nearly always gets a yes protects little.

| Kind | Asks for, among others |
|---|---|
| send | Send, Post, Submit. Reply or Comment with text beside them. A nameless button beside a waiting message. Return in a chat |
| pay | Buy, Pay, Subscribe, Place order |
| lose | Delete, Discard, Don't save, Force quit, Log out. Replace in a dialog |
| trust | Allow, I agree, Install, security switches in System Settings, links that carry more than 300 characters to a stranger |
| run | Return in 6 terminals, 25 file types that run or install something |

"Book now", "Proceed to pay", "Authorize …", "Merge pull request" and "Deploy" were added after the frozen copy. Password managers, secure fields and fields named after cards or codes are refused.

Everything else is done without a question, against the rule of [fail-safe defaults](https://web.mit.edu/Saltzer/www/publications/protection/Basic.html). Under that rule nearly every click would ask, because most labels are unknown. For names that hide what they do, such as "Confirm" at a checkout, the model is told to ask itself.

**The request itself can be the yes.** "Upload this video to YouTube and post it" names an outcome, a place and a file. `Mandate` reads that from the user's own words, never from a page, a file or the model. The last step then needs no question if everything matches what the app itself reads from the screen: the label, the site, the file and the title. It covers sending and agreeing, is used up by one click, and ends with the task. Paying, losing and running always ask. Words that came through the phone, "if", "don't", an unsure hearing, or a second site switch it off.

**A key is judged as the click it causes.** Return and Space press the focused control, and Return also presses the default button of a dialog. Both names go through the same function as a click. An earlier version judged only clicks, and Space on a focused button went around it.

**A yes has to clear a bar that rises with the harm,** because the microphone also hears others. In a listening session:

| Said | send | trust | pay | lose | run |
|---|---|---|---|---|---|
| "yes", "go ahead" | yes | yes | yes | yes | yes |
| "sure" | yes | yes | vague | vague | vague |
| "okay", "yeah" | vague | vague | vague | vague | vague |
| "send it" | yes | new request | new request | new request | new request |
| "yes but on Monday" | change | change | change | change | change |
| "that sounds great" | talk | talk | talk | talk | talk |

*Vague* and *talk* leave the question open. *Change* and *new request* answer no, and the sentence is handled as a request. After 90 s the question itself counts as a no, after 900 s for a task from the phone, or for one that goes on by itself while phone control is on. A spoken yes counts for 90 s only. With two common voice stacks, an "ok" spoken over the agent became an agreement [in 5 of 30 test calls](https://arxiv.org/html/2611.19118v1).

**Which commands run without a question.** `Shell.safe` is a list of commands that only look, with the options allowed for each. Anything with a variable, a redirection, a substitution or an unknown word isn't on it, and neither is a path that sounds like a secret. The last line of the terminal must hold nothing but a prompt and what Blinky typed, or somebody else's half-written `sudo rm` would run along. If the prompt has an unusual sign, it asks. One gap is known: a `git` command in a folder from a stranger can start a program that the folder's own settings name.

**"Don't ask me again."** `Leave` recognizes the sentence only from the user's own voice or typing at the Mac, not from the phone, and not while another app plays sound. It counts for the task, at most six hours, and for requests in the 30 minutes after it was said. A "no" to a box or "ask me first" ends it, and a night job never has it. Until then commands run unless `Shell.grave` knows them, another assistant gets its "Allow once" unless its last words name something grave, and messages go to people the user named or already approved in this task. `Shell.grave` is a list of what is forbidden, so it can miss something: a script the user's project contains can do anything.

**Waiting for another assistant.** Until 0.4.0 the model had to ask for the wait itself, and to guess which words would show the end and how many minutes it would take. If it forgot, nobody looked again. If it guessed too short, that counted as a failed try. In a long chat the page couldn't be read to its end in time, so the disappearance of "Stop response" was never certain. Now the app does it. When a round sent a message to an assistant, or one is still busy at the end of it, `Helper` starts the wait. `Answered` reads the window from its end every 2.5 s. An answer is complete when the Stop button is gone and nothing has changed for 6 s, or, where no such button was seen, after 40 s without a change. If the user only sent one message and gave no job away, it only tells them. While a task runs, the screen stays on for an hour after the last touch, because behind a locked screen nothing can be done. Tested with simulated chats of 20 s to 45 min for each answer, not yet with a real one.

**A request can be the yes itself.** "Publish this video on YouTube" covers the last Publish. `Mandate` reads the outcome, the place, the file and the audience from the user's own words, never from a page, a file or the phone. Then it compares them with the button, the address, the files handed over and the text. One request counts once in each place, for six hours at most. "Don't", "draft", "show me first", "tomorrow" or "if" leave everything as before, and so does whatever isn't clear. Money, deleting, sign-ins and running something are never looked up there. Not yet tried on a real upload page.

**A task that goes on by itself gets no extra rights, and a few more questions.** It wakes when the words it waited for appear, or go away. In such a round nobody has just spoken, so an earlier "send it" no longer counts. In another assistant's chat, an answer that agrees to something ("push it", "1") needs the user's yes too, and so do buttons such as "Yes" or "Approve". When nobody answers, nothing is done and the task waits.

At first a plain "yes" always asked as well, and tasks stopped at "Shall I go on with the captions?". Now `Goal.harmless()` reads the last 4,000 letters of the window. The yes goes through only if the last question there matches a short list completely, such as "Shall I continue?" or "Is that the right file?", and no word about sending, paying, deleting, publishing, installing or access stands near it. A first version looked for bad words only. A review got "Should I cancel your membership?" and a Hindi "Shall I delete the old files?" past it, so now everything that isn't on the good list asks, in any language.

The opposite fault was a task that hands a step back: "Please click Upload", "Shall I continue?". `Goal.own()` recognises such sentences and sends the model on, at most twice in a row. It leaves out passwords, sign-ins, permissions, money, sending and deleting, and every question about which, where or what, which stay the user's.

A file is given to a page, a chat or an upload without a question only if the request spoke of it, by its name or as "the video" or "the photo". Otherwise `Goal.named()` makes the app ask once, with the file's name. A file pasted into a messenger always asks before it is sent. When the plan limit is used up or Claude is signed out, the task goes on hold instead of trying again. These rules have unit checks. They haven't been tried in a long task on a real Mac.

**A longer task has milestones, and only the screen proves them.** Claude writes the list with `goal`, action `plan`: what is reached, and which words show it. `Job.swift` compares every new screen with it. A button, a field, a draft or "will be published" proves nothing, and the last one has to stand next to the name of the thing. After a failure the next round goes on at the first milestone without proof. Send or Publish isn't pressed twice for the same thing while its result is unknown. After three claims without proof the app itself says "Please check it". When a request is clearly long, or ten steps have gone by, the app keeps it open without being told. None of this answers a question of `Guard`.

In every case a round never starts while the user types, uses the mouse or is away behind a locked screen. `Goal.swift` holds these limits, outside the model's reach.

<a name="i-yes"></a>
**Incident: a yes for something else**

- *Symptom.* A confirmed key lands in another app, or a message goes out without a question.
- *Evidence.* Found in review.
- *Mechanism.* A question stays open while the user thinks. The stored step knew what to do and nothing about where. Meanwhile another app came to the front, or the text changed. An old "typed" also counted as approval for a new message. This is [time of check against time of use](https://cwe.mitre.org/data/definitions/367.html).
- *Repair.* App and text are stored with the question and compared after the yes (Helper.swift:1017, below). Since the frozen copy the control is compared as well.
- *Left open.* A yes to a question that the model itself asked is bound to neither app nor text.

```swift
// You may have gone somewhere else while the question was open. The yes was about
// what was there then.
DispatchQueue.global(qos: .userInitiated).async {
    var bad: String?
    if ["click", "type", "key", "drag", "scroll", "menu"].contains(name) {
        if H.front?.processIdentifier != aimed {
            bad = "The user said yes, but another app came in front …" }
        else if k == .send, let d = near?.draft, flat(H.draft?.text) != flat(d) {
            bad = "The text or the chat changed while the question was open, …" }
    }
    DispatchQueue.main.async {
        if k == .send, bad == nil || H.front?.processIdentifier != aimed {
            self?.okayed = true }
        if let bad { out(bad) } else { run() }
    }
}
```

`aimed` is the process that was in front when the question came up. Without the check, a yes would mean "yes to whatever is in front now". A step made with a key or a menu also checks that the window, its text and its main button are still the same. A command is shown whole. If it is longer than 500 letters or 6 lines, it isn't run.

<a name="i-hindi"></a>
**A rule can be dead in one language.** Since macOS 14, Swift's own regex search [works on whole visible letters](https://forums.swift.org/t/str-range-result-changes-in-macos-14-0-sonoma/67915). In "भेजें" (send) the last consonant and its signs are one letter, so a pattern that ends in "भेज" finds nothing, without an error. `Guard` searches as `NSString`, and the word is in the unit checks.

<a name="i-wiring"></a>
**Two clicks without a verdict.** For this text, every caller of the click function was listed. Two tools clicked a control on the way to their own work and didn't ask `Guard`. The 365 unit checks, 26 scripted conversations and 141 requests to the model that existed then hadn't seen it. They test `Guard` by itself or replace the hands. Both are closed now. The lasting repair would be a click function that accepts only a verdict.

<details>
<summary><b>The policy as ordered lines</b> (Hands.swift:617 to 632), and the button without a name</summary>

The first match wins, and the last line is the open default.

```swift
if does, hit(money, t), !(hit("subscribe", t) && url.contains("youtube.com")),
   !(role == "link" && hit("^(amazon pay|buy again)$", t)) {
    return .ask("Click \(what)? This can cost money.", .pay) }
if does, hit(lose, t) || n.dialog && hit("^replace( all)?$", t) {
    return .ask("Click \(what)? That may not be undoable.", .lose) }
if does, hit(send, t) || press && hit(sends, t) {
    return sending("Click “\(t.prefix(60))”", app, n) }
// …
if does, hit(trust, t) {
    return .ask("Click \(what)? That gives permission or agrees to something.",
                .trust) }
// …
if t.isEmpty, n.beside {
    return sending("Send it", app, n) }        // the paper plane next to a message
return .fine
```

`does` leaves out long links and rows, which are something to read. Hosts are compared by whole parts, because `dropbox.com` ends in `x.com`.

Invisible format characters (Unicode category Cf) and a shortcut in brackets are removed from a label first. Otherwise "Send (⌘Enter)" with direction marks around the bracket would not match `^send$`. Letters from another alphabet that only look like the right ones are not unified.

In many chats the button that sends has no label. `n.beside` is true if it lies next to a message box that isn't empty, in a chat (Hands.swift:478, in points, y downwards):

```text
box.midX < x < box.maxX + 170   and   box.minY - 30 < y < box.maxY + 60
```

</details>

**Open:** Labels are known in English and Hindi only, plus "send" in Spanish, French and German. The wiring between `Guard` and the hands still has no automated test. Between the comparison after a yes and the step itself some time passes. Before a click the app asks once more what lies at its point. Before a Return it compares the window, its text and its main button, but the key event still goes to whatever has the focus.

## A phone reaches the app without a port

The Claude app can show a Claude Code session that runs on the user's own computer. So the app needs no server for a phone. It only has to be a tool server for that session:

```text
phone -> Claude app -> claude remote-control (a Terminal window on the Mac)
      -> Blinkline --phone (MCP over stdio) -> phone.sock -> the running app
```

`Phone.swift` holds everything up to the socket, and `PhoneDesk.swift` carries the calls out. The socket has mode 0600, takes only processes of the same user, and refuses requests over 64 KB. Each action is a case of one `enum`, and one `switch` without a default performs them. An action without an implementation doesn't compile.

**The model in the session is treated like a page.** It reads foreign text, so it could be talked into a call. Three things limit that:

- Claude Code's own tools (shell, files, web, agents) are denied in the session, bypass and auto mode are switched off, connected services aren't loaded, and `allowedMcpServers` shuts out every other MCP server. The project setting `disableAllHooks` stops the user's own hooks too; that was tried with the real Claude Code on Linux, not in a phone session.
- `approve` and `sure` carry a rule that always asks. The phone shows the question word for word, and the app compares its number and its text before it counts. A question over 2,000 letters is cut and marked, and gets no yes on the phone.
- A task from the phone went through a model, so its words never count as a yes. "Send it" from the phone still leads to a question.

The rules rest on Claude Code's permission system. The app answers the socket only when the caller is the app's own program, started below the phone window. This is a hurdle, not a wall: a program that already runs as you can start such a window itself.

**Tested:** every action and every status view against a stand-in for the Mac that contains the real `PhoneDesk.swift`; broken, oversized and slow callers; the script under zsh with a pretend `claude`, also with an outage and with switching off and on quickly; and the real Claude Code with its real rules, where emptying the Trash stopped at the permission. **Not tested:** the app on a real Mac, Remote Control itself, and a phone.

## The threat model has gaps

The app holds the user's rights and reads text from strangers. Private data, foreign text and a way out come together, known as [the lethal trifecta](https://simonwillison.net/2025/Jun/16/the-lethal-trifecta/). `Guard` limits what an obeyed order can do. It doesn't make obeying less likely.

| Threat | What stops it | What is left |
|---|---|---|
| Text on a page gives orders | a prompt rule, 20 tools without a shell, `Guard`, a visible pointer, at most 40 steps | everything outside the five kinds: opening pages, typing, unknown labels |
| Something is sent in the user's name | labels, keys judged as clicks, the real text in the question | chats that aren't listed, other languages |
| Money, loss, permission | labels in English and Hindi, card fields refused, Trash with undo | labels nobody listed, such as "Remove" or "Overwrite" |
| Code is run | terminals and file types ask | terminals inside editors |
| The phone session is talked into something | Blinky's tools only, `approve` and `sure` ask on the phone | notes, clipboard, notifications, chat titles and pictures can be read without a question; codes in notifications are masked, best effort |
| Private text is carried out | long links to strangers ask, only `http` and `https` | typing into the page in front, links to that site. An app can't tell typing the user wants from typing a page asked for |
| A yes nobody meant | a yes graded by harm, 90 s (900 s with the phone), app, text and control compared | anyone near the microphone who says "yes" |
| A permission question of macOS is answered by the app | windows of the system's own dialogs are refused by process, for clicks, keys and text, whatever is in front | dialogs with a bundle identifier that isn't listed |
| A page writes the memory | only words the user said, no addresses | a wrong meaning for words just said |
| Secrets on the screen | secure fields, password apps by maker, codes, keys and long numbers hidden in text and painted over in pictures | best effort. In pictures only the front window and notifications are checked |
| A request taken as the yes covers too much | `Mandate`: outcome, place and file must match the user's own words, once, for sending and agreeing only | a page that puts a wrong draft into the right place |
| A job at a set time runs with nobody there | the same limits as by day, one try for a step that can't be taken back, only on an unlocked Mac | whoever is in the room can use an unlocked Mac |

What leaves the Mac: the words of a request, the text of the front window, the titles of all windows, and a picture when needed. The user's name and the learned rules go along with every connection. In a listening session this includes talk that wasn't meant for the app, because the model is the one that decides. Sound is recognised on the Mac where the language allows it.

<a name="i-system"></a>
**Incident: a question of macOS looked like any other window**

- *Symptom.* In a live test a request about a slide was carried out while a system dialog was open. It asked whether the app may record the screen.
- *Evidence.* The log names the dialog's process as the app in front. One click demonstrably reached the page beside the dialog. The dialog stayed open, so none of its buttons was pressed.
- *Mechanism.* The dialog becomes the front app, so the app read it like a program. "Allow" would have asked first, but a yes meant for something else could have granted the app its own permission.
- *Repair.* The system's dialogs are refused by bundle identifier, and the owner of the window under every click is checked right before it. The model is told to say that macOS is asking something.
- *Left open.* The list of identifiers was made by hand.

**Open:** How often a hostile page wins was never measured, and no test contains one. No voice is recognised as the user's.

## What is remembered has no extra rights

A request that went well is done without the model the next time, if its words are clear. Every replayed step still passes `Guard` like a fresh one.

The model could write its own memory. But a page the model reads could then write it too. [A study from 2026](https://arxiv.org/abs/2605.15338) got poisoned memories stored in up to 99.8 % of cases on one model. So there are three stores with different entry conditions, in a file that only the user's account can read:

- **Habits.** A phrase of up to 8 words with up to 5 steps, for one app and site. It is kept after 20 s without a complaint. One good run is enough if the control's name was said, otherwise two. It is replayed only if exactly one control has the same role and name, and with at most one click. What lies behind a click isn't on the screen yet. Typing, Return, closing and quitting are never part of it.
- **Lessons.** The model may note what the user's words mean. At least 60 % of the longer words must be words the user has really said, and an address counts only if it was spoken (`add()`, Learn.swift:141). A rule that is itself a clear command, such as "next" for the next slide, works from the first time on.
- **Mistakes.** After a listening session a `claude` process without any tool reads up to 14 of them. It may draw at most three rules, and none can replace a rule the user taught.

A complaint within 60 s, the same request within 20 s, or a step without a visible effect switches a habit off. For a day the model then handles that sentence, whatever else could do it at once.

<details>
<summary><b>What a lesson has to pass</b> (Learn.swift:145 to 150)</summary>

`mine` holds the words the user really said, `s` is the trigger and `m` the meaning. `own` marks rules the app drew from its mistakes, to which the check on the user's words can't apply.

```swift
guard (s + " " + m).range(of: Learn.danger, options: [.regularExpression,
    .caseInsensitive]) == nil else { return "That can't be learned, for safety." }
let mine = Set(heard.flatMap(Aim.words)), w = Aim.words(s).filter { $0.count > 2 }
// …
guard own || w.isEmpty || Double(w.filter { x in
    mine.contains { Aim.like(x, $0) > 0.8 } }.count) >= Double(w.count) * 0.6
else { return "said has to be words the user really used." }
```

The list `danger` names passwords, codes, "without asking", "always send" and the like, in English only. What the model says a word means isn't checked any further.

</details>

**Open:** A page can't invent a trigger the user never said. If the model obeys it, it can attach a wrong meaning to words the user has just said. Whether habits and lessons reduce errors was never measured.

## The tests miss what needs a real desktop

A review of the source returned 60 defects. All 19 that a function of text decides have an automated check in the frozen copy. Of the 19 that need a real window, clock or hand, none has one.

| Layer | Size | Real | Pretended | Can't find |
|---|---|---|---|---|
| unit checks | 370, with the build about 50 s | pure functions | the rest | order, time, windows |
| scripted conversations | 32, in about 50 s with five or six parallel copies | state machine, pipes, JSON, a process that dies | model, screen, hands, microphone | what a model understands |
| judge | 143 requests to the real model | prompt, tools, model, pipes | screen as text, canned results | whether a click lands, timing |
| review | 5 reading agents with one question each, 2 told to refute them | the source text | nothing runs | what macOS does |

In the last full run of the judge, on 25 December 2026, Opus passed all 141 cases of that day. They ran once, in four parts side by side, and the median reaction of the parts was 1.43 to 1.58 s. Two cases were added after it. An earlier run of the first 71 cases had 70 right. The number shows that known mistakes stay fixed. It is no estimate for new requests, because prompt and code were changed until these cases passed, and a few expectations that turned out to be wrong were corrected.

**The scripted model is a process.** It has 65 lines of Python and speaks the real protocol. It streams plans in pieces of 14 characters and waits for the tool result. It can stay mute, fail, or exit in the middle of a JSON document. A mock object would skip the pipe, the half documents and the death of the process, which are the parts under test.

With it a race can be written down as data. Here a step takes 3.2 s, the correction starts at 4.2 s, and step two must never run:

```json
{ "name": "it is corrected while it works",
  "step": 3.2,
  "events": [ { "at": 0,   "say": "open the notes about the trip" },
              { "at": 4.2, "say": "no open the shopping list instead" } ],
  "brain": [ { "if": ["cut in", "shopping"],
               "do": [ { "do": "click", "n": 4 } ], "final": "Shopping list" },
             { "if": "trip", "do": [ { "do": "click", "n": 3 },
                                     { "do": "click", "n": 9 } ], "then": "Trip" } ],
  "did": ["click 4"], "never": ["click 9"],
  "unasked": ["carry on with your task"], "says": ["Shopping list"], "rest": 9 }
```

`unasked` lists what the model must not have been told. A right action can come from a wrong path, and only the text that reached the model tells the paths apart.

I sorted the 60 defects by what a check would need:

| The broken rule | Defects | With a check |
|---|---:|---:|
| is decided by a function of text | 19 | 19 |
| is about the order of a conversation | 22 | 13 |
| needs a window, a clock, another process or a hand on the mouse | 19 | 0 |

![Where the checks are and where the defects were. 19 of 19 for rules about text, 13 of 22 for the order of a conversation, 0 of 19 for the real desktop](fig/checks-and-defects.svg)

17 of the 60 were blockers, and 8 of those have no check. Two things limit what the number 60 says. Each of the five readers returned exactly twelve, so it is where they stopped and no estimate of how many there are. Some were found twice, and by my reading 55 are different. The verifiers confirmed all of them. That may say as much about the verifiers as about the defects, because no false one was planted.

**Writing this text was one more review.** It brought up the [two clicks](#i-wiring) and the [closed pipe](#i-sigpipe) above. A second plan in the same turn wasn't compared with the steps already done. The second timer ended sentences while the model was still at work, so the longer limits were hardly ever reached. A question never expired. An app that hangs could hold up one look for about nine seconds (computed). All of this is closed now.

**Open:** The conversations run on the real clock, so a machine that stalls can break one. A [deterministic simulation](https://apple.github.io/foundationdb/testing.html) would be the stronger answer. Nothing compares the scripted model with the real tool.

## Incidents by symptom

As far as the records show, no automated layer found one of these first. They came from the review, from logs, measurements, use and reading.

| Symptom | Cause | Repair |
|---|---|---|
| [Ordinary clicks open context menus](#i-circle) | a modifier flag was posted without a key-up of its own | send modifiers as keys, set the flags on every event |
| [A request cancels itself, and so does the next](#i-circle) | the app's hot key takes the app's own Escape | release the hot key around it |
| [A video gives orders although the echo is cancelled](#i-narrator) | the residue is loud enough for a recogniser | pass on zeros below a level |
| [After the first check for a pop-up every Accessibility call is cut short](#i-timeout) | a timeout on the system-wide element counts for the whole process | set it there once, at the start |
| [A browser has a full toolbar and an empty page](#i-browser) | setting the wake-up flag again restarts a two-second wait | set it once, then only read |
| [A complete sentence gets no answer](#i-dots) | a control reply arrived after the state had changed | give each order of arrival its own path |
| [A repeated request never finishes](#speech-during-work-holds-back-the-next-step) | each repetition cancels the run before it | compare the words and go on |
| [After one interruption nothing works until a restart](#i-permit) | the path for cancelling kept the permit to act | return it on every exit |
| [Text appears twice, a button is pressed twice](#i-confirm) | a missing confirmation was read as failure. Some editors don't show their text, and a button answers "cannot complete" while its own question is open | never repeat it, look at the screen |
| [A closed window is listed as one on another space](#a-closed-window-looks-like-an-open-one) | its app kept it, and the window server still knows it | ask with option 2 |
| [A confirmed key lands in another app](#i-yes) | the yes wasn't bound to a place | compare app, text and control after it |
| [One request takes ten seconds](#i-four) | four processes were opened at once and memory ran short | warm one, search for a quicker one later |
| [A benchmark shows half a second that the next one doesn't](#the-connection-decides-the-wait) | every condition had a connection of its own | compare inside each connection |
| [A text rule works in English and never in Hindi](#i-hindi) | the regex engine compares whole visible letters | search as `NSString` |
| [An app could end together with its child process](#i-sigpipe) | a write into a closed pipe raises a signal | ignore SIGPIPE |
| The app crashes while a page is drawn | the main thread waited for a child process. [`waitUntilExit()` polls the run loop](https://developer.apple.com/documentation/foundation/process/waituntilexit()), so views were drawn inside the wait | load in the background |

## A promise is kept outside the model

"Remind me at one" is lost if only the conversation holds it. So promises are in a list the app keeps, and the app tells the model about it with every request.

- **Times.** `Moment` turns words into a time without the model: "1 p.m.", "kal subah", "every Friday". If the words fit two times, it says which one it took. A change of the clock or the time zone moves what was meant as a time of day.
- **Reminders.** `Agenda` decides what rings, `AgendaDesk` saves first and then answers. A reminder rings again until somebody is there. What came due while the Mac slept is told late, as late.
- **Jobs.** `Night` is a state machine without any access to the Mac: open, running, asks, done, failed, missed, unsure. Before a step that can't be taken back, that is written down. If the app dies after it, the job counts as unsure and is never repeated.
- **Will you be there?** The answer is computed from the lock, the lid, the power, the plan limit and the other chat, not guessed.

A program can keep a Mac awake, but it can't open the lock, and this one doesn't try.

**Tested:** 20,622 checks with simulated nights, power cuts and clock changes, and 3,016 simulated jobs with up to five faults each. None published twice. Five of those jobs ended early after the user asked for something else in between. **Not tested:** a real night on a real Mac.

## What does not work

- **Rates.** False cut-offs, false accepts, wrong clicks and obeyed orders from pages have no measured rate.
- **Working beside it.** It takes the user's pointer and the keyboard focus.
- **Somebody else's yes.** A clear "yes" from the next desk answers a question about money.
- **Drawn content.** A canvas has no names. It needs pictures, and `Guard` has no label to judge there.
- **A quick way that fails slowly.** One "open" took 7.40 s, because the quick way needed 5 s to fail. I found no repair for that in the frozen source.
- **Long tasks.** A round ends after 40 steps, and each round sends the whole window again. A longer task may take 60 rounds and 6 hours, and ends after three failed tries. No internet and a used-up plan limit aren't tries: it pauses and goes on. After a restart its notes are still there, but it goes on only when you say so, it rests while the screen is locked, and when the watched tab is out of sight it only looks again after ten minutes. Its milestones were tested in simulated jobs, not in a long task on a real Mac.
- **Flags without a lock.** The time of the user's last touch and the flag for the microphone in use are shared between threads without a lock. By Swift's rules that is a data race (found by reading).
- **Another Mac.** Everything was measured on one. Second displays and other keyboard layouts are untested, and the next macOS can change every private function.

## Where others are better

Others are ahead in measured turn detection, in rejecting speech that isn't meant for the device, in working beside the user, and in tests with hostile pages. The links were opened on 23 December 2026. "Vendor" marks a maker's own numbers.

By that day at least five open Mac projects used voice and the Accessibility tree: two called Glide ([one](https://github.com/kendrekaran/glide), [two](https://github.com/ashixlab/glide)), [Kelpie](https://github.com/HenriGrimm/Kelpie), [OpenDive](https://github.com/Amixx/opendive) and [Skybridge](https://github.com/fabaor/skybridge). Apple's own [Voice Control](https://support.apple.com/guide/mac-help/mh40719) clicks by spoken name and number.

| Topic | Published | Here |
|---|---|---|
| End of a turn | [LiveKit](https://livekit.com/blog/turn-detector-v1-1) (vendor): 414 ms of waiting at 10 % false cut-offs, 635 ms for short turns. People start [a median of 151 ms before the end](https://arxiv.org/html/2608.25218v2) | words and screen, cut-offs never counted |
| Starting early | on [by default in LiveKit](https://docs.livekit.io/reference/agents/turn-handling-options/). [Deepgram](https://developers.deepgram.com/docs/flux/voice-agent-eager-eot) (vendor) puts the price at 50 to 70 % more calls. [Pipecat](https://docs.pipecat.ai/api-reference/server/utilities/turn-management/filter-incomplete-turns) lets the model mark a cut-off turn | tool calls wait behind the action gate |
| Meant for the device | [Apple's researchers](https://arxiv.org/html/2411.00023v2): 4.8 % wrongly accepted at 10 % lost, with the previous request and eight transcripts. 11.4 % from one transcript alone | the model decides, no error rate |
| Reading a screen | [UFO2](https://arxiv.org/html/2504.14603v2) merges detections from the picture into the tree. [Hybrid Computer Use](https://arxiv.org/html/2610.41432v1) returns only what changed | a picture when text fails, the whole window each time |
| Steps while the model writes | [Glide](https://github.com/kendrekaran/glide) runs one command per line as it is written, which needs no scanner. [Conveyor](https://arxiv.org/abs/2406.00059) starts parts of tools during decoding | closed JSON steps, and text inside an open string |
| Slow servers | [Prequal](https://arxiv.org/abs/2312.10172) probes servers for latency and load | three probes by the client |
| Waiting after a step | [settled-computer](https://glama.ai/mcp/servers/Remote-Skills/settled-computer): a reaction, then 0.12 to 0.15 s of rest, measured on Windows | the same principle, fed by rectangles from the system |
| Whose pointer | [Codex](https://openai.com/index/codex-for-almost-everything/), [Claude](https://claude.com/changelog/computer-use-background-mode), [Gemini](https://9to5google.com/2026/11/19/gemini-mac-computer-use/), [Cua](https://cua.ai/blog/inside-macos-window-internals) and [agent-desktop](https://flaviocopes.com/agent-desktop/) leave the user's pointer or screen free | takes the pointer, yields to a touch |
| Orders on a page | [CaMeL](https://arxiv.org/abs/2503.18813) fixes the plan before it reads foreign data. [Kelpie](https://github.com/HenriGrimm/Kelpie) has a deterministic check outside the model and tests with an injected page | a deterministic check, no such test |

[Skydive](https://openai.com/index/meet-skydive/) came out for the Mac on 14 December 2026. A live video of the desktop and the voice itself go into one model, which removes the transcript and its errors. OpenAI states responses 17 times faster than its existing computer use with the same model, and no seconds for a single reaction. This project makes the opposite bet: recognise and match on the Mac, and send text before pictures. No common measure says which is faster.

No public benchmark was run. [OSWorld 2.0](https://arxiv.org/html/2606.29537v1) (108 long tasks, best model 20.6 %) and [macOSWorld](https://arxiv.org/html/2506.04135v4) (202 tasks) check the result on a desktop. The 143 own cases check only decisions.

## How to check these numbers

These results would refute a claim of this text. None of the experiments was run separately for it.

| Claim | Refuted if |
|---|---|
| The connection sets the latency. The length of the screen text doesn't, between 40 and 130 lines | the short prompt wins inside most connections |
| 0.38 s of silence is enough when the words name one control on the screen | recorded commands are cut off more often than with a fixed timer of the same mean length |
| Steps can run while their tool call is being written, without half steps and without running twice | an executed prefix differs from the final arguments and passes |
| A modifier flag on a synthetic key event outlives the key | `CGEventSource.flagsState` is clear a second after key code 124 was posted with `.maskControl` |
| Behind echo cancellation a recogniser needs zeros | a narrator at −61 to −69 dBFS yields no text |
| Public window lists can't tell a closed window from one on another space | their entries differ |

Whoever tries the fourth one has to post a key-up for key code 59 afterwards, or ordinary clicks stay right clicks.

<details>
<summary><b>What stands behind each number</b></summary>

| Number | Observations | Weak point |
|---|---|---|
| text, picture, repeated screen | 120 requests: 2 models, 4 conditions, 5 connections, 3 repeats | one network, no interval, version of `claude` not recorded, an older prompt with 13 tools |
| 450 to 480 ms until the pointer moves | runs not recorded | words fed in as text, the pointer's travel not included |
| sound levels | one lab recording, one real session | one microphone |
| Control stays pressed | four moments in one series | one version of macOS |
| the app's own Escape | 18 cases in one log | total not recorded, so no rate |
| real use | 69 sentences in 25 minutes | one user, an earlier version. "Done" is the app's own verdict |
| judge, 70 of 71 | one run | cases chosen by hand |

</details>

A script compared every Swift excerpt with the source. Model agents reviewed the app and drafted this text from the code and the measurement notes. A wrong reading that all of them shared would have got through.

## Build and run

The app builds with Apple's Command Line Tools (`xcode-select --install`, Swift 6.4). Build and checks take about 50 s with eight threads, and nothing is installed unless all checks pass. The installed app is about 8 MB. The model side needs the `claude` tool with an account. macOS asks for Accessibility, Screen Recording, Microphone and Speech Recognition. Only macOS 27 was tested.

```text
<app> --self-test                              the unit checks
<app> --judge opus low                         pretend screens, real model
<app> --judge opus low --cases my-cases.json   your own cases, without a build
BLINKLINE_FLOW="$PWD/scenes.json" BLINKLINE_CLAUDE="$PWD/claude.py" <app> --flow
                                               the scripted conversations
```

None of these commands clicks anything. In daily use, 129 real tasks took about 0.7 % of a weekly plan limit, where 1 % is worth about 9 dollars at list price. That is about 5 cents per task (computed), with discarded guesses in the cost and commands without the model in the count.

<details>
<summary><b>Smaller mechanisms</b> that have no chapter</summary>

| Mechanism | How |
|---|---|
| SwiftUI without Xcode | `@State` is [a macro in current SDKs](https://developer.apple.com/documentation/swiftui/state()) and needs Xcode. A wrapper around the plain `State` struct does the same job (below) |
| Panel over the menu bar | it takes the keyboard without making the app active, so the app in front stays the target |
| Bringing an app forward | [only the active app can influence activation](https://developer.apple.com/documentation/appkit/passing-control-from-one-app-to-another-with-cooperative-activation). So the app activates itself for a moment first, checks after 0.45 s and has System Events as a second way |
| Leaving full screen | by attribute, then Escape, then Control + Command + F |
| Secure input | `IsSecureEventInputEnabled()` is also true when some other process has switched it on. One careless app then makes this one refuse to type |
| Files | `mdfind` without a shell: by name, by content, by the longest word, then in the folder itself, because new files aren't indexed yet. Nothing is overwritten, and the last change can be undone |
| `.key` files | a private key or a Keynote file. The second is a folder or a zip that begins with "PK" |
| Misheard names | if the model clicks a name that sounds like a said word, the pair is counted. The second time it is kept |
| Speech output | `say` as a child process, because apps get only the plain voices |
| Now Playing | a small library loaded into Apple's `/usr/bin/perl`, a technique of [mediaremote-adapter](https://github.com/ungive/mediaremote-adapter) |
| Restart after a crash | `launchd` revives only the copy it started. A copy opened by hand starts the job and leaves |
| Installed apps | rescanning the list every five minutes had stalled the main thread. Now the old list serves until the new one is there |
| Overlays | panels show each step and let clicks through |
| No progress | the same step on the same screen is refused |

```swift
/// Same job as SwiftUI's @State. Newer SDKs turned @State into a macro
/// that needs Xcode; this plain wrapper also builds with only the Command Line Tools.
@propertyWrapper struct Local<V>: DynamicProperty {
    private var s: State<V>
    init(wrappedValue: V) { s = State(initialValue: wrappedValue) }
    var wrappedValue: V {
        get { s.wrappedValue } nonmutating set { s.wrappedValue = newValue } }
    var projectedValue: Binding<V> { s.projectedValue }
}
```

The same app has pages for timers, music, files and notes, which aren't described here.

</details>

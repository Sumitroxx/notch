# Contributing

Thanks for looking. Small, focused changes are the easiest to review.

## Build and test

You need macOS 15 or later and Apple's free Command Line Tools. Xcode isn't needed.

```sh
ARCHS=$(uname -m) DMG=no zsh make-app.sh                       # dist/Blinkline.app for this Mac
dist/Blinkline.app/Contents/MacOS/Blinkline --self-test        # must end with "All checks passed"
```

The self-test clicks nothing and sends nothing. [How Blinky works](docs/how-it-works.md) describes two longer tests, `--judge` and `--flow`.

The Windows version is in `windows/` and needs the free .NET 10 SDK:

```bat
dotnet run --project windows\Tests
windows\build.cmd
```

The first line runs the checks and must end with "All checks passed". They cover only the logic, so they also run on Linux. The second line makes the package in `windows\dist`. A change to a safety rule needs a check in `windows/Core/Safety/SafetyChecks.cs`.

## Where things are

| Part | Files in `Sources/` |
|---|---|
| Blinky: deciding, acting | `Helper`, `Reflex`, `Aim`, `Hands`, `Watch`, `Files`, `Learn` |
| Listening: microphone, both recognizers, the voice check | `Sound`, `SecondEar`, `Hearing`, `VoiceCheck` |
| Tasks that go on by themselves, and their limits | `Goal` |
| What was promised: times in words; the list; the file and the ringing | `Moment`, `Agenda`, `AgendaDesk` |
| Jobs at a set time: deciding; the Mac around it | `Night`, `NightDesk` |
| The milestones of such a task, what proves them, waiting and pauses | `Job` |
| Phone control: tools, socket and permission rules; what each action does | `Phone`, `PhoneDesk` |
| Blinky's safety check | `Guard`, in `Hands.swift` |
| What your own request already allows | `Mandate` |
| Harmless commands, and "don't ask me again" | `Leave` |
| Notes of open tasks and ways that worked | `Memory` |
| Hiding secrets; taking file changes back | `Secret`, `Undo` |
| The panel: window, pages, cards | `Notch`, `PagesA`, `PagesB`, `Cards`, `Live` |
| Chats and the ask box | `Chats` |
| Tests | `SelfTest`, `Judge`, `Flow`, and `tests/` |

## Rules that don't bend

- **Safety first.** A change to `Guard` needs a test in `SelfTest.swift`. Blinky must ask before it pays, deletes, grants a permission or runs code, and before it sends anything your own words didn't name. Two exceptions are in `Leave.swift`: commands on the list in `Shell.safe`, and "don't ask me again", which the user has to say at the Mac and which counts for the task and for requests in the next 30 minutes, never for the phone or a night job. `Shell.grave` and `Leave.grave` still ask after that. A command goes on the safe list only if no option of it can write, run or send something. It must never type a password. The same goes for `Goal.harmless` and `Goal.own`, which decide what a task may answer or settle by itself, and for `Mandate`, which decides when a request was the yes. Its default is to ask.
- **The phone gets no extra rights.** An action that sends, deletes, listens or ends something belongs in the group `sure` in `Phone.swift`, so the phone asks first.
- **No sign-ins.** Nothing may read, copy or store a Claude sign-in or anything from the keychain.
- **No tracking, and no new servers** without an issue that discusses it first.
- **Text that is stored or leaves the Mac** goes through `Secret.hide`. What is stored also goes through `Memory.clean`, has mode 0600 and an end date.
- **No private data** in code, tests, screenshots or logs. Use invented names.

## Sending a change

Open an issue first if the change is large. In the pull request, say what changed, why, and how you tested it.

If people who use the app will notice the change, add a line to [CHANGELOG.md](CHANGELOG.md), under the version in `app.conf` or, once that is released, under the next one.

## Making a release

1. Set the version in `app.conf`, and give it a section in `CHANGELOG.md`: what is new, better, fixed, and what hasn't been tried yet.
2. `zsh make-app.sh` builds `dist/Blinkline.dmg`. It stops if the version has no notes.
3. Tag the commit, and publish the release with the `.dmg` and the output of `zsh release-notes.sh`. The README's download link always points to the newest release, so it needs the `.dmg`.

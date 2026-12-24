# Social Chat sample

`Samples~/SocialChat` is a chat panel built on the package's MVVM pattern: a `BaseScreenViewModel` that holds the state and a `BaseBindableView` that binds to it. It runs against an
in-sample fake chat source and has no dependency on Netcode, Nakama or Shared.GameLogic. This page explains how it
is built and how a game replaces the fake source with a real chat backend. For import and run steps, see the
sample's own `README.md`.

## Architecture

```
SocialChatSampleBootstrap (MonoBehaviour)
  creates PanelSettings + UIDocument + RootUIDocument + SocialChatSampleScope
SocialChatSampleScope (LifetimeScope)
  RegisterUIToolkit, RegisterScreenFlow, FakeChatSource as IChatSource,
  SocialChatThemeSwitcher, RegisterScreen<SocialChatViewModel, SocialChatView>
SocialChatViewModel ──► IChatSource ◄── FakeChatSource
        ▲
        │ bindings (commands, properties, BindableList)
        │
SocialChatView (BaseBindableView) ──► UXML/USS in Resources/SocialChat/
```

| Type | File | Role |
|---|---|---|
| `IChatSource`, `ChatMessage`, `ChatSendResult`, `ChatSendStatus`, `ChatLimits` | `ChatModel.cs` | The only contract the screen knows. |
| `FakeChatSource` | `FakeChatSource.cs` | In-memory source: history, timed incoming messages, filter, rate limit. |
| `ChatWordFilter` | `ChatWordFilter.cs` | Masks banned words. Plain C#. |
| `SlidingWindowRateLimiter` | `SlidingWindowRateLimiter.cs` | Allows N sends per window. Time is passed in. Plain C#. |
| `SocialChatViewModel` | `SocialChatViewModel.cs` | All state and rules over an `IChatSource`: tabs, list, input, counter, sending, feedback, cooldown. No UI Toolkit elements. |
| `ChatTabViewModel`, `ChatLineViewModel` | `SocialChatViewModel.cs` | One tab (active, unread, badge) and one message row. |
| `SocialChatView` | `SocialChatScreen.cs` | `BaseBindableView<SocialChatViewModel>`: queries named elements and declares bindings in `OnBind`. No chat rules. |
| `ChatLineView` | `SocialChatScreen.cs` | `BaseBindableItemView<ChatLineViewModel>`: one recycled list row. |
| `SocialChatThemeSwitcher` | `SocialChatThemeSwitcher.cs` | Light and dark switching through `ICuvaraThemeService`. |
| `SocialChatAssets`, `SocialChatResourcesLoader` | `SocialChatAssets.cs` | `Resources` keys and the `IVisualTreeAssetLoader` that reads them. |

### `IChatSource`

```csharp
public interface IChatSource
{
    string LocalName { get; }
    string DefaultWhisperPeer { get; }
    event Action<ChatMessage> MessageReceived;
    IReadOnlyList<ChatMessage> GetHistory(ChatChannel channel, string whisperPeer = null);
    ChatSendResult Send(ChatChannel channel, string text, string whisperPeer = null);
}
```

- `ChatChannel` is `Zone`, `Party`, `Guild` or `Whisper`. A whisper is keyed by the peer's name.
- `DefaultWhisperPeer` supplies the initial peer shown when the Whisper tab opens. A backend can return an empty
  string when it has no default conversation.
- `MessageReceived` is raised for every message to show: incoming messages **and** the echo of a delivered send,
  the way a server echoes them. The ViewModel therefore has a single path that adds a line.
- `Send` returns a `ChatSendResult`: a `ChatSendStatus` (`Sent`, `Filtered`, `RateLimited`, `TooLong`, `Empty`,
  `NoRecipient`), the delivered `ChatMessage` (masked text when filtered) and `RetryAfterSeconds` for `RateLimited`.

### The fake source

`FakeChatSource` implements `IChatSource` and `ITickable`. VContainer ticks it, and it delivers a simulated incoming
message every 2.5 to 6 seconds. Zone is the busiest channel and whispers the rarest, so the unread badges move at
different speeds. A whisper sent to a peer gets a reply after 1.5 to 3 seconds.

`Send` checks in this order: empty, too long, whisper without a peer, rate limit, then filter. A refused message
never spends a rate-limit slot. History is capped at 200 messages per conversation.

### The ViewModel and the view

`SocialChatViewModel` takes `IChatSource` and `SocialChatThemeSwitcher`. It exposes get-only commands
(`SelectTab`, `Send`, `ToggleTheme`, `FillBannedWord`, `FillTooLong`, `Flood`), a `BindableList<ChatLineViewModel>`
of messages and notifying properties (`ActiveChannel`, `PeerName`, `InputText`, `CounterText`, `IsOverLimit`,
`FeedbackText`, `FeedbackKind`, `InputEnabled`, `ThemeButtonText`). `OnInitializeAsync` subscribes to
`MessageReceived` through `ScreenSubscriptions`.

`SocialChatView.OnBind` declares the bindings: the input and peer fields two way with `b.Value`, the counter and
feedback text with `b.Text`, class toggles for the active tab, badges and counter, `b.Command` for Send, the theme
button and the demo buttons, and `b.List` with `ChatLineView` rows for the messages. Each tab element takes its
`ChatTabViewModel` as data source, so its badge binds relative to the tab. The Enter key and tab clicks are plain
element events registered in `OnBind` and released on unbind. Two chores only a view can do, focusing the input and
scrolling to the newest line, are requests: the ViewModel bumps `FocusRequest` / `ScrollRequest` and the view reacts.

Per-tab unread counts live in `ChatTabViewModel`. A message that is not for the visible conversation raises the badge of
its channel, and switching to a tab clears its badge. Your own messages never raise a badge.

## Feedback states

The screen has one feedback line under the list. The ViewModel sets `FeedbackKind` (`Info`, `Warn`, `Error`, or `None` to hide it) and `FeedbackText`; the view binds the text and maps the kind to a style class.

| State | Who decides | What the ViewModel does |
|---|---|---|
| **Rate-limited** | The source returns `RateLimited` with `RetryAfterSeconds`. | Sets `InputEnabled` and `Send.CanExecute` to false, shows an `Error` line with a countdown ("wait 6.4 s"), and re-enables both when the wait ends. A 100 ms UniTask loop bound to the screen's `Lifetime` drives the countdown, so it stops with the screen. Switching tabs keeps the line while the cooldown runs. |
| **Filtered** | The source returns `Filtered` with the masked message. | The line is delivered with the masked text and a `filtered` flag in the list, and a `Warn` line tells the sender. |
| **Too long** | The ViewModel, before the source is asked. The source also refuses with `TooLong`. | Shows an `Error` line, and the counter turns red (`cuvara-chat-counter--over`). Nothing is sent. |

`NoRecipient` (a whisper with an empty peer name) and `Empty` show a short `Warn` or `Info` hint.

The fake source limit is `FakeChatSource.RateLimitMessages` (5) per `FakeChatSource.RateLimitWindowSeconds` (10 s).
The word list is `darn`, `heck`, `gosh` and `badword`. The demo buttons (**Banned word**, **Too long**, **Flood x6**)
put the screen in each state on demand.

## The chat contract: 200 and `*`

Two numbers in `ChatLimits` match the game's chat contract:

- **`MaxMessageLength = 200`**, counted in UTF-16 code units. That is `string.Length`, not code points or grapheme
  clusters. One emoji outside the Basic Multilingual Plane counts as 2. The counter shows `length/200`. The
  ViewModel refuses a longer message before it calls the source, and the fake source refuses it again.
- **`MaskChar = '*'`**. `ChatWordFilter.Mask` replaces each banned word with `*` characters of the same length.
  Matching is case-insensitive and by substring. Same length in and out means a masked message never grows past 200.

Keep both equal to what your backend enforces. The filter in this sample is a stand-in: in a real game the
authoritative filter runs on the server, and a client filter only masks text before it is shown.

## Theming and theme switching

The sample ships two mode sheets, `SocialChatLight.uss` and `SocialChatDark.uss`. Each sets the package `--cuvara-*`
roles and the sample's `--cuvara-chat-*` tokens on `:root` of the document. `SocialChatScreen.uss` only reads them,
every colour with a fallback, and sets none.

`SocialChatThemeSwitcher` loads both sheets from `Resources`, registers them with `ICuvaraThemeService`
(`RegisterModeSheets`) and switches with `SetModeSheet`. A switch is one call on the document root, and no screen code
re-binds. The built-in dialog and toasts read the same `--cuvara-*` roles, so they follow the mode too. The entry
point applies light mode at start, and the **Dark mode** / **Light mode** header button toggles it. Add a third mode
with a third sheet that sets the same tokens. See [THEMING.md](THEMING.md) for the token contract.

## Replacing the fake source with a real backend

The ViewModel and the view depend only on `IChatSource`, so the change is in the composition root.

1. Write a class that implements `IChatSource` over your chat backend (for example a Nakama chat channel client).
2. In `SocialChatSampleScope.Configure`, replace `builder.RegisterEntryPoint<FakeChatSource>()` with your
   registration, for example `builder.Register<MyChatSource>(Lifetime.Singleton).As<IChatSource>()`. If your source
   needs a tick, register it as an entry point instead.
3. Keep the contract:
   - Raise `MessageReceived` for incoming messages **and** for the echo of your own delivered sends.
   - Return `RateLimited` with `RetryAfterSeconds` when the backend refuses for rate.
   - Return `Filtered` with the masked message when the backend masked text.
   - Return `TooLong`, `Empty` or `NoRecipient` for the refusals the screen can show.
4. Keep `ChatLimits.MaxMessageLength` equal to the limit your backend enforces.

`Send` is synchronous in this sample to keep it small. A network source usually answers later. Return from `Send`
at once, deliver the outcome through your own callback, and adapt the ViewModel's `Submit` to await it. The
cooldown, the badges and the list code do not change.

Delete `FakeChatSource`, `ChatWordFilter` and `SlidingWindowRateLimiter` when you no longer need them. Your
`IChatSource.DefaultWhisperPeer` implementation supplies the initial peer, or it can return an empty string.

## Sample tests

`Samples~/SocialChat/Tests/` holds the sample's PlayMode tests. They import with the sample, so they
need no change in the importing project.

| | |
|---|---|
| Assembly | `Cuvara.UIToolkit.Samples.SocialChat.Tests` (asmdef in `Samples~/SocialChat/Tests/`, `UNITY_INCLUDE_TESTS`, references the sample assembly) |
| Mode | PlayMode |
| Fake backend | A fake social chat service shaped like Netcode's client chat API, registered behind the sample's own `IChatSource` in place of `FakeChatSource`. It pushes messages per channel and can simulate a send failure and a rate limit. The tests do not reference Netcode. |
| Cases | the zone, party, guild and whisper tabs, a send failure, a rate limit (the cooldown line and the disabled input) and the 200-unit counter |

The tests drive the real `SocialChatViewModel` through its `SocialChatView`, with the real `ChatWordFilter` and
`SlidingWindowRateLimiter`. Only the source is replaced, which is the same seam
[a real backend uses](#replacing-the-fake-source-with-a-real-backend). They act on the elements the way a player
does (a `ClickEvent` on a tab, a `NavigationSubmitEvent` on Send, a value typed into the input and peer fields)
and read the result from the message list's `ChatLineViewModel` rows, the USS classes and the bound labels.
ViewModel commands, the list and class toggles apply at once. Label text, field values and the input's enabled
state are `DataBinding`s that the panel applies in its update loop, so the tests are `[UnityTest]`s that yield a
few frames before reading them.

**Run them in a project that imported the sample:** import **Social Chat** from the Package
Manager, then open **Window > General > Test Runner > PlayMode** and run
`Cuvara.UIToolkit.Samples.SocialChat.Tests`. A package installed from disk or git needs no
`testables` entry for a sample, because the imported copy lives under `Assets/Samples/`. The
project needs `com.unity.test-framework`.

**CI** runs them in the `Compile and test samples` job, after the compile step, and fails the job
if the assembly is missing from the results or executes zero tests. See
[CI.md](CI.md#sample-tests-in-the-samples-job).

See also [SOCIAL-FRIENDS-GUILDS-SAMPLE.md](SOCIAL-FRIENDS-GUILDS-SAMPLE.md) for the friends, guild and matchmaking sample built in the same style.

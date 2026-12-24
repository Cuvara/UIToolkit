# Social Chat

A chat panel built on the package's MVVM pattern (`BaseScreenViewModel` plus a bindable view), running against an in-sample fake chat
source. It has no dependency on Netcode, Nakama or Shared.GameLogic, so it imports and runs in any
project that has the package, UniTask and VContainer.

What it shows:

- four channel tabs (Zone, Party, Guild, Whisper), each with an unread badge while you are on another tab
- a message list (`BindableList` of row ViewModels bound to a `ListView` with `b.List`) with sender, time and text per line
- a text input with a live counter against the 200 UTF-16 code unit limit, and a Send button
- three feedback states: rate-limited, filtered and too long
- light and dark themes, switched from a button in the header

## Import and run

1. Package Manager → Cuvara UI Toolkit → Samples → **Social Chat** → Import.
2. Open any scene (an empty one is fine), create an empty GameObject and add **SocialChatSampleBootstrap** to it.
3. Press Play.

There is no scene in this sample. The bootstrap creates its own `PanelSettings`, `UIDocument`, `RootUIDocument`
and `SocialChatSampleScope` at runtime, and loads its UXML and USS from `Resources/SocialChat/`. Delete the
GameObject and the sample is gone.

A project that uses only the Input System package needs an `EventSystem` with the Input System UI module in the
scene for pointer and keyboard input to reach the panel. This applies to every UI Toolkit runtime panel.

## What each feedback state demonstrates

| State | How to trigger it | What you see |
|---|---|---|
| **Rate-limited** | Click **Flood x6**, or send six messages within ten seconds | The sixth is refused. The input and Send are disabled, the feedback line counts down ("wait 6.4 s"), and both come back when the wait ends. The limit is 5 messages per 10 seconds, in `FakeChatSource`. |
| **Filtered** | Click **Banned word**, then Send | The message is delivered with the banned words masked by `*`, tagged `filtered` in the list, and a hint tells the sender. The word list is `darn`, `heck`, `gosh`, `badword`. |
| **Too long** | Click **Too long**, then Send | The counter turns red (230/200) and the send is refused before the source is asked. Remove characters until the counter is back at 200 or less. |

Other things to try:

- Leave the Zone tab and wait: incoming messages raise the badges of the tabs you are not on. Switching to a tab clears its badge.
- Whisper: the peer field names the conversation. Type `Mira` (the default), `Tobin` or `Rue` to read their whispers; peers reply to a whisper after a moment. A whisper with an empty peer name is refused.
- The **Dark mode** / **Light mode** button swaps one mode sheet on the document root. The screen re-renders from tokens; no screen code runs.

## How it is put together

| File | Role |
|---|---|
| `SocialChatSampleBootstrap.cs` | The MonoBehaviour you add to a GameObject. Creates the panel, the document and the scope. |
| `SocialChatSampleScope.cs` | `LifetimeScope`: `RegisterUIToolkit`, `RegisterScreenFlow`, the source, `RegisterScreen<SocialChatViewModel, SocialChatView>`. Also the entry point that opens the screen. |
| `SocialChatViewModel.cs` | `SocialChatViewModel` (all state and rules), `ChatTabViewModel`, `ChatLineViewModel` (one row). No UI Toolkit elements. |
| `SocialChatScreen.cs` | `SocialChatView` (`BaseBindableView`) and `ChatLineView` (`BaseBindableItemView`): element queries and bindings only. |
| `ChatModel.cs` | `IChatSource`, `ChatMessage`, `ChatSendResult`, `ChatLimits`. The only contract the screen knows. |
| `FakeChatSource.cs` | The in-memory source: history, timed incoming messages, filter and rate limit. |
| `ChatWordFilter.cs`, `SlidingWindowRateLimiter.cs` | The two rules the fake source applies. Plain C#, no Unity types. |
| `SocialChatThemeSwitcher.cs` | Swaps the light and dark mode sheets through `ICuvaraThemeService`. |
| `SocialChatAssets.cs` | The `Resources` keys, and the `IVisualTreeAssetLoader` that reads them. |
| `Resources/SocialChat/` | `SocialChatScreen.uxml`/`.uss`, `ChatLine.uxml`, `SocialChatRoot.uxml`, `SocialChatTheme.tss`, `SocialChatLight.uss`, `SocialChatDark.uss`. |

The ViewModel never touches a view. The view declares its bindings in `OnBind` (values one way, the input and peer
fields two way with `b.Value`, Send and the demo buttons as commands) and the navigator binds and unbinds it. The
ViewModel releases its source subscription through `ScreenSubscriptions`, and the cooldown loop stops with the
screen's `Lifetime`, so there is no `Dispose`.

### Theming

`SocialChatLight.uss` and `SocialChatDark.uss` each set the package `--cuvara-*` roles and the sample's
`--cuvara-chat-*` tokens on `:root` of the document. `SocialChatScreen.uss` only reads them, every colour with a
fallback, and sets none. Add a third mode by adding a third sheet with the same tokens.

## Replacing `FakeChatSource` with a real backend

The screen depends only on `IChatSource`:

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

1. Write a class that implements it over your chat backend.
2. In `SocialChatSampleScope.Configure`, replace `builder.RegisterEntryPoint<FakeChatSource>()` with your registration,
   for example `builder.Register<MyChatSource>(Lifetime.Singleton).As<IChatSource>()`.
3. Keep the contract: raise `MessageReceived` for incoming messages **and** for the echo of your own delivered
   sends; return `RateLimited` with `RetryAfterSeconds` when the backend refuses for rate, and `Filtered` with the
   masked message when the backend masked text.

`Send` is synchronous here to keep the sample small. A network source usually answers later: return from `Send`
immediately, deliver the outcome through your own callback, and adapt the ViewModel's `Submit` to await it.

The 200 limit is `ChatLimits.MaxMessageLength`, counted in UTF-16 code units (`string.Length`). Keep it equal to the
limit your backend enforces; the screen refuses longer text before calling the source.

## Tests

The sample ships PlayMode tests in `Tests/`, in their own assembly, `Cuvara.UIToolkit.Samples.SocialChat.Tests`.
They import with the sample and need no extra setup.

They boot the real screen through `SocialChatSampleBootstrap` and replace `FakeChatSource` with an adapter
(`FakeSocialChatSource`) over a fake social chat service (`FakeSocialChatService`). The service copies the shape of
a chat client API (channel ids, a `MessageReceived` event, an async send that throws an error with a code); it
references no other package. They drive the real `SocialChatViewModel` through its `SocialChatView`: a click on a
tab element, a submit on the Send button, a value typed into the input and peer fields, and a read of the message
list's `ChatLineViewModel` rows. ViewModel commands, the list and USS class toggles apply at once; label text,
field values and the input's enabled state are `DataBinding`s that the panel applies in its update loop, so the
tests are `[UnityTest]`s that yield a few frames before they read those. The tests cover:

- each of the Zone, Party, Guild and Whisper tabs shows the messages of its own channel only, and a message on a
  hidden tab raises that tab's badge;
- a send reaches the active channel, and a banned word is masked and reported;
- a send failure shows feedback, appends nothing and keeps the typed text;
- the rate limit blocks the send, shows the wait, then lets it through;
- the 200-unit counter follows the typed length, accepts exactly 200 and blocks 201;
- `SlidingWindowRateLimiter` and `ChatWordFilter` on their own.

To run them after importing the sample, open **Window > General > Test Runner**, choose **PlayMode** and run the
`Cuvara.UIToolkit.Samples.SocialChat.Tests` assembly. In batch mode:

```bash
Unity -batchmode -projectPath <project> -runTests -testPlatform PlayMode \
      -assemblyNames Cuvara.UIToolkit.Samples.SocialChat.Tests -testResults results.xml
```

The sample's `IChatSource` has no status for a transport failure, so the fake adapter maps an error such as a
mute or a refusal to `ChatSendStatus.Empty`, and a missing whisper peer to `NoRecipient`. The screen then shows its
generic text. A game that needs a precise message adds a status to `ChatSendStatus` and a case to `Submit`.

# Social Friends and Guilds

A social hub built on the package's MVVM pattern (a `BaseScreenViewModel` hub, one ViewModel per panel and bound views), running against in-sample fake backends. It has no
dependency on Netcode, Nakama or Shared.GameLogic, so it imports and runs in any project that has the package,
UniTask and VContainer.

What it shows:

- a **Friends** tab: add a friend, accept or decline incoming invites, remove friends, cancel sent invites, block and unblock
- a **Guild** tab: members with Leader, Officer and Member roles, invite, promote, demote, kick and leave, with the buttons gated by the guild permission matrix
- a **matchmaking queue widget** docked under the tabs: queue, cancel and the timeout outcome
- light and dark themes, switched from a button in the header

## Import and run

1. Package Manager → Cuvara UI Toolkit → Samples → **Social Friends and Guilds** → Import.
2. Open any scene (an empty one is fine), create an empty GameObject and add **SocialFriendsGuildsSampleBootstrap** to it.
3. Press Play.

There is no scene in this sample. The bootstrap creates its own `PanelSettings`, `UIDocument`, `RootUIDocument` and
`SocialFriendsGuildsSampleScope` at runtime, and loads its UXML and USS from `Resources/SocialFriendsGuilds/`.
Delete the GameObject and the sample is gone.

A project that uses only the Input System package needs an `EventSystem` with the Input System UI module in the
scene for pointer and keyboard input to reach the panel. This applies to every UI Toolkit runtime panel.

## The three panels

### Friends

Sections appear only while they have rows: **Incoming invites**, **Friends** (with an online dot), **Sent invites**
and **Blocked**. One request runs at a time; the content is disabled while it is in flight, and a refusal comes back
as a toast.

Things to try:

- Type `Mira`, `Tobin`, `Rue`, `Kestrel`, `Ash`, `Grim`, `Vale` or `Brindle` (name or id such as `u-vale`) and press **Invite**.
- Accept **Kestrel**'s invite. Invite **Kestrel** instead and the two invites meet and become a friendship.
- Refused on purpose, to show the error path: inviting yourself (`You`), inviting twice, inviting a user you blocked, inviting `Nox` (who blocked you), and any unknown name.
- Presence flips every 5 to 10 seconds, and a new incoming invite arrives every 20 to 30 seconds.

### Guild

Members are listed leader first, then by name, each with a role badge. Your own row is marked "(you)" and never
shows buttons. Buttons and the invite row appear only when the permission matrix allows the action.

The **Play as** row is sample-only. Pick **Leader**, **Officer** or **Member** to rebuild the roster with you in that
role and watch the buttons change. **Rejoin** rebuilds the guild after you left.

| Action | Leader | Officer | Member |
|---|---|---|---|
| Invite | yes | yes | no |
| Kick a leader | no | no | no |
| Kick an officer | yes | no | no |
| Kick a member | yes | yes | no |
| Promote a member (to officer) | yes | no | no |
| Promote an officer (to leader) | yes | no | no |
| Promote a leader | no | no | no |
| Demote an officer (to member) | yes | no | no |
| Demote a leader or a member | no | no | no |
| Leave | yes | yes | yes |

Notes:

- Promoting an officer is a **leadership transfer**: the officer becomes a leader and you stay a leader, so the guild has two leaders (the server only promotes the target). Leaders cannot act on each other. The Promote button of an officer row says "Make <name> a leader."
- The only leader cannot leave while other members remain ("the last leader cannot leave without transferring leadership"). Transfer leadership first. Leave asks for confirmation.
- Invite, Kick, Promote and Demote on yourself are refused ("cannot target yourself"), so the panel never offers them on your row.
- The guild holds at most 8 members and starts with 7, so the second invite fails with "guild is full". The fake adds an invited user at once, as a member.
- The matrix lives in `GuildPermissions.Permitted`. It mirrors the server (ADR-37, `backend/nakama/guild/roles.go`), which stays authoritative: the UI only hides buttons, and the server checks every request again.

### Matchmaking

The widget sits in the dock under the tabs. Pick a mode (**Dungeon 2-4** or **Arena 2v2**) and press **Queue**.

| Status | What you see |
|---|---|
| Idle | "Not in queue", Queue enabled. |
| Queuing | "Contacting matchmaker...". Cancel is available; if pressed now it is sent as soon as the ticket arrives. |
| Searching | "Searching for a match...", an elapsed clock and "times out at mm:ss". Queue is replaced by Cancel. |
| Cancelling | "Cancelling...". Everything is disabled until the server answers. |
| Matched | "Match found. Match id: ...". Press **OK**. |
| TimedOut | "Timed out after mm:ss. No match found." and a toast. Press **Queue again**. |
| Error | The server's refusal, in the status line and as a toast. |

The sample-only **outcome** dropdown picks what the fake server does with the next ticket: match after 8 s, time out
after 12 s, never match (timeout 30 s), or refuse as a non-leader party member ("only the party leader can queue").
Cancel a ticket that matched or timed out first and the cancel is refused ("ticket is no longer queued").

## How it is put together

| File | Role |
|---|---|
| `SocialFriendsGuildsSampleBootstrap.cs` | The MonoBehaviour you add to a GameObject. Creates the panel, the document and the scope. |
| `SocialFriendsGuildsSampleScope.cs` | `LifetimeScope`: `RegisterUIToolkit`, `RegisterScreenFlow`, the three features, `RegisterScreen`. Also the entry point that opens the hub, and the toast host. |
| `SocialPanels.cs` | `SocialIdentity`, `ISocialToasts` and `ISocialConfirm`: how a ViewModel reaches the player without touching a view. |
| `SocialHubScreen.cs` | `SocialHubViewModel` (selected tab, theme toggle, the three panel ViewModels) and `SocialHubView`, which hosts the three panel views and binds each to its ViewModel. |
| `Friends/` | `FriendsModel.cs` (`IFriendsSource`), `FakeFriendsSource.cs`, `FriendsPanelViewModel.cs`, `FriendsPanel.cs` (`FriendsPanelView`), `FriendsFeature.cs`, UXML and USS. |
| `Guild/` | `GuildModel.cs` (`IGuildSource`), `GuildPermissions.cs`, `FakeGuildSource.cs`, `GuildPanelViewModel.cs`, `GuildPanel.cs` (`GuildPanelView`), `GuildFeature.cs`, UXML and USS. |
| `Matchmaking/` | `MatchmakingModel.cs` (`IMatchmakingSource`), `FakeMatchmakingSource.cs`, `MatchmakingViewModel.cs`, `MatchmakingWidget.cs` (`MatchmakingView`), `MatchmakingFeature.cs`, UXML and USS. |
| `SocialFriendsGuildsThemeSwitcher.cs` | Swaps the light and dark mode sheets through `ICuvaraThemeService`. |
| `SocialFriendsGuildsAssets.cs` | The `Resources` keys, and the `IVisualTreeAssetLoader` that reads them. |
| `Resources/SocialFriendsGuilds/` | `SocialHub.uxml`/`.uss`, `SocialFriendsGuildsRoot.uxml`, `SocialFriendsGuildsTheme.tss`, `SocialFriendsGuildsLight.uss`, `SocialFriendsGuildsDark.uss`. |

Each feature registers its source and its scoped panel ViewModel (`FriendsFeature`, `GuildFeature`, `MatchmakingFeature`).
The hub ViewModel takes the three panel ViewModels, so removing a feature means removing its ViewModel from the hub's
constructor and its view from `SocialHubView`.

### Theming

`SocialFriendsGuildsLight.uss` and `SocialFriendsGuildsDark.uss` each set the package `--cuvara-*` roles and the
sample's `--cuvara-social-*` tokens on `:root` of the document. The panel sheets only read them and set none. Add a
third mode by adding a third sheet with the same tokens.

## Replacing the fakes with a real backend

Each panel ViewModel depends on one interface. Replace the fake in its feature's `Register` method:

| Panel | Interface | Fake | Line to change |
|---|---|---|---|
| Friends | `IFriendsSource` | `FakeFriendsSource` | `FriendsFeature`: `builder.RegisterEntryPoint<FakeFriendsSource>()` |
| Guild | `IGuildSource` (+ `IGuildSampleControls`) | `FakeGuildSource` | `GuildFeature`: `builder.Register<FakeGuildSource>(...)` |
| Matchmaking | `IMatchmakingSource` (+ `IMatchmakingSampleControls`) | `FakeMatchmakingSource` | `MatchmakingFeature`: `builder.RegisterEntryPoint<FakeMatchmakingSource>()` |

With Netcode, these three interfaces map onto the client social API in `Runtime/Social` (Nakama-backed
implementations live in `Runtime/SocialNakama`, behind the Nakama SDK define) described by ADR-37. Write a small
adapter class per interface that calls that API and converts its results. See
[SOCIAL-FRIENDS-GUILDS-SAMPLE.md](../../Documentation~/SOCIAL-FRIENDS-GUILDS-SAMPLE.md) for the contract of each
interface and a registration example.

The sample-only parts go away with the fakes: drop the **Play as** and **Rejoin** row from `GuildPanel.uxml`, and the
outcome dropdown from `MatchmakingWidget.uxml`. Keep `GuildPermissions` and keep the server authoritative.

## Tests

The sample ships 26 PlayMode tests in `Tests/`, in their own assembly,
`Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests`. They import with the sample and need no extra setup.

They boot the real hub through `SocialFriendsGuildsSampleBootstrap`, so the hub ViewModel and view (`SocialHubViewModel`,
`SocialHubView`), the panel ViewModels (`FriendsPanelViewModel`, `GuildPanelViewModel`, `MatchmakingViewModel`) and
their views run for real. Each test replaces a fake source with an adapter over a fake social service shaped like
Netcode's client API (friends, guild, matchmaking) and drives the views through their elements; values that cross a
data binding are read after a few frames. They reference no other package.
Run them from **Window > General > Test Runner > PlayMode**. The list of cases, the boot host, the fakes and the
adapter limits are in [SOCIAL-FRIENDS-GUILDS-SAMPLE.md](../../Documentation~/SOCIAL-FRIENDS-GUILDS-SAMPLE.md#sample-tests).

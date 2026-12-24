# Social Friends and Guilds sample

`Samples~/SocialFriendsGuilds` is a social hub with three independent panels: friends, guild and a matchmaking queue
widget. It is built on the package's MVVM pattern (see [MVVM.md](MVVM.md)) and runs against in-sample fakes. It has no
dependency on Netcode, Nakama or Shared.GameLogic. This page explains how it is built and how a game replaces each
fake with a real backend. For import and run steps, see the sample's own `README.md`. For a chat panel in the same
style, see [SOCIAL-CHAT-SAMPLE.md](SOCIAL-CHAT-SAMPLE.md).

## Architecture

```
SocialFriendsGuildsSampleBootstrap (MonoBehaviour)
  creates PanelSettings + UIDocument + RootUIDocument + SocialFriendsGuildsSampleScope
SocialFriendsGuildsSampleScope (LifetimeScope)
  RegisterUIToolkit, RegisterScreenFlow, SocialFriendsGuildsThemeSwitcher, ISocialToasts, ISocialConfirm,
  FriendsFeature / GuildFeature / MatchmakingFeature, RegisterScreen<SocialHubViewModel, SocialHubView>
SocialHubViewModel : BaseScreenViewModel
  ├── FriendsPanelViewModel ──► IFriendsSource     ◄── FakeFriendsSource
  ├── GuildPanelViewModel   ──► IGuildSource       ◄── FakeGuildSource   (GuildPermissions gates the commands)
  └── MatchmakingViewModel  ──► IMatchmakingSource ◄── FakeMatchmakingSource
SocialHubView : BaseBindableView<SocialHubViewModel>      (bound by the navigator)
  ├── FriendsPanelView     : BaseBindableView<FriendsPanelViewModel>   (bound by hand)
  ├── GuildPanelView       : BaseBindableView<GuildPanelViewModel>     (bound by hand)
  └── MatchmakingView      : BaseBindableView<MatchmakingViewModel>    (bound by hand)
        └──► UXML/USS in Resources/SocialFriendsGuilds/
```

| Type | File | Role |
|---|---|---|
| `SocialIdentity`, `ISocialToasts`, `ISocialConfirm` | `SocialPanels.cs` | How a ViewModel reaches the player (toast, yes/no question) without touching a view. |
| `SocialHubViewModel`, `SocialHubView` | `SocialHubScreen.cs` | The hub: selected tab, theme toggle and the three panel ViewModels; the view builds the tab strip and hosts the three panel views. |
| `IFriendsSource`, `FriendEntry`, `FriendState`, `FriendsResult` | `Friends/FriendsModel.cs` | The only contract the friends ViewModel knows. |
| `FakeFriendsSource` | `Friends/FakeFriendsSource.cs` | In-memory friend graph with latency, presence flips and incoming invites. |
| `FriendsPanelViewModel` | `Friends/FriendsPanelViewModel.cs` | Entries, the add field, one-request-at-a-time busy state, Invite / Accept / Remove / Block / Unblock commands. |
| `FriendsPanelView` | `Friends/FriendsPanel.cs` | Sections of rows with per-state buttons. |
| `IGuildSource`, `IGuildSampleControls`, `GuildSnapshot`, `GuildMember`, `GuildResult`, `GuildErrors` | `Guild/GuildModel.cs` | The only contract the guild ViewModel knows. |
| `GuildRole`, `GuildAction`, `GuildPermissions` | `Guild/GuildPermissions.cs` | The permission matrix as a pure function. |
| `FakeGuildSource` | `Guild/FakeGuildSource.cs` | In-memory guild that applies the same matrix and error strings as the server. |
| `GuildPanelViewModel`, `GuildMemberViewModel` | `Guild/GuildPanelViewModel.cs` | Guild state, invite and leave commands; one row ViewModel per member whose Promote / Demote / Kick commands take `CanExecute` from `GuildPermissions`. |
| `GuildPanelView` | `Guild/GuildPanel.cs` | Member rows with role-gated buttons, invite row, leave. |
| `IMatchmakingSource`, `IMatchmakingSampleControls`, `MatchmakingState`, `MatchmakingStatus`, `MatchmakingMode`, `MatchmakingResult` | `Matchmaking/MatchmakingModel.cs` | The only contract the widget knows. |
| `FakeMatchmakingSource` | `Matchmaking/FakeMatchmakingSource.cs` | A ticket that matches, times out or is refused on a timer. |
| `MatchmakingViewModel` | `Matchmaking/MatchmakingViewModel.cs` | Status text and style, timer, Queue / Cancel commands, the cancel race. |
| `MatchmakingView` | `Matchmaking/MatchmakingWidget.cs` | The dock bar. |
| `FriendsFeature`, `GuildFeature`, `MatchmakingFeature` | `*/…Feature.cs` | One `Register(IContainerBuilder)` per feature: the source and the scoped panel ViewModel. |
| `SocialFriendsGuildsThemeSwitcher` | `SocialFriendsGuildsThemeSwitcher.cs` | Light and dark switching through `ICuvaraThemeService`. |
| `SocialFriendsGuildsAssets`, `SocialFriendsGuildsResourcesLoader` | `SocialFriendsGuildsAssets.cs` | `Resources` keys and the `IVisualTreeAssetLoader` that reads them. |

## The ViewModel and view layering

- The hub is the only screen. `SocialHubViewModel` is registered with `RegisterScreen<SocialHubViewModel, SocialHubView>`
  and opened with `PushAsync<SocialHubViewModel>()`. It exposes the three panel ViewModels as get-only properties,
  `SelectedTab` and `ThemeButtonText` as bindable properties, and the `SelectTab` and `ToggleTheme` commands.
- A panel ViewModel is a plain class registered `Lifetime.Scoped`, so each open of the hub gets fresh ones. It never
  sees a view: values reach the screen through `[CreateProperty]` properties, actions leave through `UICommand`s.
  The hub calls `Start(subscriptions, cancellationToken)` on each from `OnInitializeAsync`; the source subscription
  ends with the screen's `ScreenSubscriptions`, and the token tells a ViewModel that the screen has closed.
- A panel view is a `BaseBindableView<TPanelViewModel>` created from its own UXML (read from `Resources`). The hub
  view puts each panel's root in a host element and binds it by hand in `OnBind` (`panelView.Bind(vm.Friends)`),
  and unbinds it in `OnUnbind`. The navigator binds the hub view only.
- `ISocialToasts.Show(text)` and `ISocialConfirm.ConfirmAsync(...)` are how a ViewModel talks to the player outside
  its own panel. The scope backs them with one lazy `ToastService` and the package `ConfirmDialog` in the overlay.
- Rows whose buttons differ by state (friends, guild members) are built by hand when the ViewModel replaces its
  `Entries` or `Members` list. Their buttons bind to commands through a `ViewBindings` that the view replaces on
  every rebuild and releases on unbind.

## The three sources and their fakes

Every source call is asynchronous (`UniTask`) and answers with a result struct. A refused request is a failed result
with a message for the player, never an exception. The ViewModels show a failure as a toast.

### `IFriendsSource`

```csharp
event Action Changed;
UniTask<FriendsResult> AddAsync(string userId);
UniTask<FriendsResult> AcceptAsync(string userId);
UniTask<FriendsResult> RemoveAsync(string userId);   // remove a friend, decline an invite, cancel a sent invite
UniTask<FriendsResult> BlockAsync(string userId);
UniTask<FriendsResult> UnblockAsync(string userId);
UniTask<IReadOnlyList<FriendEntry>> ListAsync();
```

A `FriendEntry` is one edge as the local user sees it: `InviteSent`, `InviteReceived`, `Friend` or `Blocked`, plus
`Online` for a friend. `userId` is what the player typed or the row carries (an id or a display name); the source
resolves it. Inviting a user who already invited you makes the two invites a friendship. `Changed` is raised after
every success and when the world moves on its own, and the ViewModel then re-lists. It runs one request at a time
(`IsIdle` is false and every command is disabled meanwhile) and discards a slow older list.

`FakeFriendsSource` is an `ITickable`: a 250 ms latency on every call, a presence flip every 5 to 10 seconds and a new
incoming invite every 20 to 30 seconds. It refuses invites to yourself, twice, to a user you blocked and to `Nox`,
who blocked you.

### `IGuildSource`

```csharp
event Action Changed;
UniTask<GuildSnapshot> GetAsync();
UniTask<GuildResult> InviteAsync(string userId);
UniTask<GuildResult> KickAsync(string userId);
UniTask<GuildResult> PromoteAsync(string userId);
UniTask<GuildResult> DemoteAsync(string userId);
UniTask<GuildResult> LeaveAsync();
```

A `GuildSnapshot` carries `InGuild`, `Name`, `MemberLimit`, `LocalUserId`, `LocalRole` and the member list. The
ViewModel builds one row ViewModel per member; each row's Promote, Demote and Kick commands take `CanExecute` from `GuildPermissions`, and the view shows a button only while its command can execute. `GuildErrors` holds the strings the
server returns (`permission denied`, `cannot target yourself`, the last-leader message, `guild is full`); the fake
returns exactly those.

`IGuildSampleControls` (`PlayAs`, `Reset`) belongs to the fake only. It drives the **Play as** row and **Rejoin**.

`FakeGuildSource` holds one guild of seven members with a limit of eight. Its check order is: in a guild, target
found, self target, permission matrix, then state rules (already a member, guild full, last leader).

## The permission matrix

`GuildPermissions.Permitted(action, actor, target)` is a pure function of the actor's role and the target's role. It
mirrors the authoritative server matrix of ADR-37 (`backend/nakama/guild/roles.go`). The numeric values of
`GuildRole` are the Nakama group member states: `Leader` = 0 (superadmin), `Officer` = 1 (admin), `Member` = 2.

| Action | Actor | target Leader | target Officer | target Member |
|---|---|---|---|---|
| Invite | Leader | yes | yes | yes |
| Invite | Officer | yes | yes | yes |
| Invite | Member | no | no | no |
| Kick | Leader | no | yes | yes |
| Kick | Officer | no | no | yes |
| Kick | Member | no | no | no |
| Promote | Leader | no | yes (to leader) | yes (to officer) |
| Promote | Officer | no | no | no |
| Promote | Member | no | no | no |
| Demote | Leader | no | yes (to member) | no |
| Demote | Officer | no | no | no |
| Demote | Member | no | no | no |
| Leave | any | yes | yes | yes |

- **Invite** has no member target yet, so the target role is ignored: the panel asks with `GuildRole.Member`.
- **Promote** on an officer is a leadership transfer. The server only promotes the target (Nakama
  `GroupUsersPromote`), so the caller stays a leader and the guild has two leaders. Leaders cannot act on each other,
  and the old leader may leave afterwards.
- **Leave** is permitted for every role. The one refusal is state, not role: the only leader cannot leave while other
  members remain.
- **Self target** is outside the function because it cannot see identity. The panel never offers a button on your own
  row, and the fake and the server refuse it ("cannot target yourself").

The UI uses the matrix only to hide buttons. The server stays authoritative and checks every request again, and its
error comes back as a failed `GuildResult` and a toast. Do not treat a visible button as permission.

### `IMatchmakingSource`

```csharp
MatchmakingState State { get; }
event Action<MatchmakingState> StateChanged;
UniTask<MatchmakingResult> Queue(MatchmakingMode mode);
UniTask<MatchmakingResult> Cancel(string ticketId);
void Dismiss();
```

`StateChanged` is raised on every status change and once per whole second of search time while searching, so the
ViewModel's timer needs no clock of its own. `Dismiss` leaves `Matched`, `TimedOut` or `Error` for `Idle`.
`IMatchmakingSampleControls` (`ScenarioLabels`, `ScenarioIndex`) belongs to the fake only.

## Matchmaking states

| Status | Meaning | Next |
|---|---|---|
| `Idle` | No ticket. | `Queue` moves to `Queuing`. |
| `Queuing` | A queue request is in flight; there is no ticket yet. | `Searching` on success, `Error` on refusal. |
| `Searching` | A ticket is held. The elapsed time counts up to `TimeoutSeconds`. | `Matched`, `TimedOut` or `Cancelling`. |
| `Matched` | The server found a match; `MatchId` is set. | `Dismiss` returns to `Idle`. |
| `TimedOut` | The server dropped the ticket at its timeout (the `matchmaker_timeout` notification). | `Queue` again, or `Dismiss`. |
| `Cancelling` | A cancel request is in flight. | `Idle` when it succeeds. |
| `Error` | A queue request was refused; `Error` is set (for example "only the party leader can queue"). | `Queue` again, or `Dismiss`. |

**Timeout.** `FakeMatchmakingSource` drops a ticket when its elapsed time reaches `TimeoutSeconds`: 12 s in the
time-out scenario and 30 s otherwise. The ViewModel shows "Timed out after mm:ss. No match found.", raises one toast and
turns the primary button into **Queue again**.

**Cancel races.** Cancel pressed while `Queuing` has no ticket to send yet, so the ViewModel remembers it and sends the
cancel the moment the ticket arrives. A cancel for a ticket that matched or timed out first is refused with "ticket
is no longer queued", and the server's answer stands.

**One feedback per status.** The ViewModel toasts once when it enters `Error` or `TimedOut`, not on every one-second
tick.

The matchmaking ViewModel is scoped to the hub screen: `Start` subscribes and renders whatever the source holds at
that moment, and the subscription ends when the screen closes.

## Theming

The sample ships two mode sheets, `SocialFriendsGuildsLight.uss` and `SocialFriendsGuildsDark.uss`. Each sets the
package `--cuvara-*` roles and the sample's `--cuvara-social-*` tokens on `:root` of the document. The panel sheets
only read them and set none. Setting a token inside a panel sheet would shadow the mode sheet there.

| Token | Use |
|---|---|
| `--cuvara-social-backdrop`, `-panel-bg`, `-border` | Hub background, main surface, outlines. |
| `--cuvara-social-text`, `-muted` | Primary and secondary text. |
| `--cuvara-social-accent`, `-on-accent` | Selected tab and primary actions, and the text on them. |
| `--cuvara-social-input-bg`, `-row-bg`, `-row-alt-bg` | Inputs and list rows. |
| `--cuvara-social-badge-bg`, `-badge-text` | Notification badge. |
| `--cuvara-social-info`, `-warn`, `-error`, `-danger` | Feedback colours and destructive actions. |
| `--cuvara-social-role-leader`, `-officer`, `-member` | Guild role badges. |
| `--cuvara-social-online`, `-offline` | Presence dot. |

`SocialFriendsGuildsThemeSwitcher` loads both sheets from `Resources`, registers them with `ICuvaraThemeService`
(`RegisterModeSheets`) and switches with `SetModeSheet`. The entry point applies light mode at start, and the header
button toggles it. See [THEMING.md](THEMING.md) for the token contract.

## Replacing the fakes with real backends

Each panel ViewModel depends only on its interface, so the change is in the feature's `Register` method.

1. Write a class that implements the interface over your backend.
2. In the feature's `Register`, replace the fake registration with yours:

   ```csharp
   // FriendsFeature.Register
   builder.Register<MyFriendsSource>(Lifetime.Singleton).As<IFriendsSource>();
   builder.Register<FriendsPanelViewModel>(Lifetime.Scoped);
   ```

   The fakes for friends and matchmaking use `RegisterEntryPoint` so VContainer ticks them. A real source that needs
   a tick can do the same; one that does not should use `Register`.
3. Keep the contract: return a failed result for a refused request instead of throwing, and raise `Changed` (or
   `StateChanged`) on the main thread after every change.
4. For the guild, register an `IGuildSampleControls` no-op, or remove the **Play as** and **Rejoin** buttons from
   `GuildPanel.uxml` and the code that binds them (`GuildPanelView`, `GuildPanelViewModel`). Do the same for the outcome dropdown of `MatchmakingWidget.uxml`
   and `IMatchmakingSampleControls`.

With Netcode, the three interfaces map onto the client social API in `Runtime/Social`, which ADR-37 describes. Its
Nakama-backed implementations live in `Runtime/SocialNakama` behind the Nakama SDK define. Write one adapter per
interface that calls that API and converts its results to `FriendsResult`, `GuildResult` and `MatchmakingState`.
Map the guild role to the Nakama group member state (0 superadmin, 1 admin, 2 member) and the server's error text to
`GuildResult.Error`. Map the matchmaker ticket and the `matchmaker_timeout` notification to the `Searching`,
`Matched` and `TimedOut` states. A party member who is not the leader is refused by the server; surface that as
`Error`.

The sources here answer after a fixed delay. A network source answers when the server does. The
ViewModels already guard this: friends runs one request at a time and discards a stale list, guild ignores a refresh that
a newer one overtook, and matchmaking handles a cancel that races a match.

Delete the fake sources and the sample-only controls when you no longer need them. Keep `GuildPermissions` as the UI
hint and keep the server as the authority.

## Sample tests

`Samples~/SocialFriendsGuilds/Tests/` holds the sample's PlayMode tests. They import with the sample, so they need
no change in the importing project.

| | |
|---|---|
| Assembly | `Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests` (asmdef in `Samples~/SocialFriendsGuilds/Tests/`, `UNITY_INCLUDE_TESTS`, references the sample assembly) |
| Mode | PlayMode |
| Cases | 26: 2 for the hub, 9 for friends, 7 for the guild and 8 for matchmaking (listed below) |
| Fake backends | Three fake social services shaped like the client social API of Netcode (`IFriendsService`, `IGuildService`, `IMatchmakingService`), each behind an adapter that implements the sample's own source interface. The tests do not reference Netcode or `com.gdk`: the shape is copied, the types are not. |

### Boot host

`SocialHubTestHost` boots the real sample: it creates a GameObject with `SocialFriendsGuildsSampleBootstrap`, so the
real scope, the hub (`SocialHubViewModel` and `SocialHubView`), the three panel ViewModels (`FriendsPanelViewModel`,
`GuildPanelViewModel`, `MatchmakingViewModel`), their views (`FriendsPanelView`, `GuildPanelView`,
`MatchmakingView`) and the UXML run. The tests drive the views through their elements and read the result in the
elements, in the fake service and in a recording `ISocialToasts`. Each test passes installers to the host. The host hands them to
`LifetimeScope.Enqueue`, so they register after the scope's own `Configure` and the last registration of a type
wins. A test overrides the source it drives and `ISocialToasts` (a recording stub) this way. No sample file changes.

| Source | Override |
|---|---|
| `IFriendsSource` | `FakeFriendsServiceSource` over `FakeFriendsService` |
| `IGuildSource` with `IGuildSampleControls` | `FakeGuildServiceSource` over `FakeGuildService` |
| `IMatchmakingSource` with `IMatchmakingSampleControls` | `FakeMatchmakingServiceSource` over `FakeMatchmakingService` |

The host waits until the hub has bound (tab buttons exist, one is active and the dock has its host), finds elements
by name, and presses a button with a `NavigationSubmitEvent`, which needs no layout. `Dispose` destroys the
GameObject. Each fixture tears the host down in `[UnityTearDown]`.

The views bind to their ViewModels with UI Toolkit runtime data binding, and the panel applies bindings in its update
loop, not inside the call that changed the ViewModel. The host therefore has a `Settle` step (three frames).
`WaitUntilReady` settles once at the end, and `TypeInto` (set a text field, then settle) and `Press` (click, then
settle) settle after the input. A text field edit reaches the ViewModel only after a settle, and a bound text, a
bound `enabledSelf` (`IsIdle`, `ControlsEnabled`) or a cleared field shows only after one too. Class toggles
(`ClassToggle`), the rebuilt friend and member rows and a command button's `enabledSelf` (`b.Command`) follow the
ViewModel at once.

### The fakes

- **Friends**: `FakeFriendsService` seeds edges (invite sent, invite received, friend, blocked), raises an incoming
  invite or a removal as the server does, flips presence, and fails the next mutating call with an error code. Like
  the real service, adding a user who already invited you makes the two invites a friendship, and a call raises no
  event for its own change. The adapter maps a failure to `FriendsResult.Fail`, and raises `Changed` after a
  successful call and for the service's friend-changed and presence events.
- **Guild**: `FakeGuildService` seeds a guild with the local role and other members, and fails the next call. The
  refused code is `Refused`. The adapter maps `Refused` to `GuildErrors.PermissionDenied`, `NotFound` to
  `GuildErrors.NotAMember` and `InvalidArgument` to `GuildErrors.UserIdRequired`; any other code keeps the
  exception message. The adapter implements `IGuildSampleControls` for the **Play as** row.
- **Matchmaking**: `FakeMatchmakingService` queues and cancels a ticket and raises match found, ticket timeout and
  server cancel by test code. The adapter keeps its own `MatchmakingState` and maps the service onto the sample's
  statuses. It implements `IMatchmakingSampleControls` as a no-op.

All three fakes complete inline, so a click has its result in the ViewModel when it returns. What the screen shows of
that result through a data binding needs a settle; see the boot host above.

### Cases

**Hub** (`SocialHubScreenTests`, runs on the sample's own fakes):

- `Hub_opens_with_tabs_in_order_first_active_and_dock_attached`
- `Clicking_second_tab_hides_first_host_and_marks_second_active`

**Friends** (`FriendsPanelTests`):

- `Add_by_user_id_lists_the_user_as_a_sent_invite`
- `Accepting_an_incoming_invite_turns_the_row_into_a_friend`
- `Removing_a_friend_removes_the_row`
- `Presence_change_from_the_service_updates_the_online_state_of_the_row`
- `Refused_add_shows_the_error_and_leaves_the_list_unchanged`
- `Add_of_an_unknown_user_shows_the_not_found_message`
- `Add_with_an_empty_field_toasts_without_calling_the_service`
- `Both_sides_inviting_each_other_makes_a_friend`
- `Remote_removal_drops_the_row_without_a_click`

**Guild** (`GuildPanelTests`, actions are compared with `GuildPermissions`, not restated):

- `Member_list_shows_every_member_with_its_role`
- `Leader_actions_follow_the_permission_matrix`
- `Leader_kick_removes_the_member_from_the_list`
- `Leader_promote_turns_a_member_into_an_officer`
- `Member_has_no_gated_actions_and_no_invite_row`
- `Officer_cannot_act_on_the_leader_or_another_officer`
- `Refused_kick_shows_the_error_and_keeps_the_list`

**Matchmaking** (`MatchmakingWidgetTests`):

- `Widget_starts_idle_with_queue_enabled_and_cancel_hidden`
- `Start_queues_a_ticket_for_the_default_mode_and_shows_searching`
- `Start_sends_the_mode_picked_in_the_dropdown`
- `Cancel_returns_to_idle_and_the_service_sees_the_cancel`
- `Match_found_shows_the_found_state_and_ok_returns_to_idle`
- `Server_cancel_returns_to_a_queueable_state_and_shows_its_reason`
- `Ticket_timeout_returns_to_a_queueable_state_with_a_timed_out_message`
- `Refused_queue_shows_the_error_and_stays_idle`

### Limits of the adapters

- The guild action buttons (`btn-kick`, `btn-promote`, `btn-demote`) are created in code, so the tests find them
  with `Query<Button>(name)` inside a member row.
- The sample's `Idle` status carries no text, and `TimedOut` carries no reason. A server cancel therefore maps to the
  `Error` status: the status line shows the reason and the toast reads `Cannot queue: Match cancelled by the
  server: ...`. A ticket timeout shows no reason; the service's reason (for example `expired`) is not displayed.
- A real matchmaking service has no search clock, so the adapter is not ticked, the elapsed time stays 0 and
  `TimeoutSeconds` is only a display value.
- The adapters read task results directly because the fakes complete inline. A real adapter awaits the service.

### Run them

In a project that imported the sample (Package Manager, **Social Friends and Guilds**, Import), open
**Window > General > Test Runner > PlayMode** and run `Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests`. The project
needs `com.unity.test-framework`. In batch mode:

```bash
Unity -batchmode -projectPath <project> -runTests -testPlatform PlayMode \
      -assemblyNames Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests -testResults results.xml
```

**CI** runs them in the `Compile and test samples` job with no CI change. The job discovers every `*.asmdef` under
`<declared sample>/Tests/` and fails if the assembly is missing from the results or executes zero tests. See
[CI.md](CI.md#sample-tests-in-the-samples-job).

namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests.Guild
{
    using System;
    using System.Linq;
    using System.Threading.Tasks;
    using Cysharp.Threading.Tasks;

    /// <summary>
    /// An <see cref="IGuildSource"/> over a guild service: the piece a game writes to put its own guild
    /// backend behind the sample's panel. Here the service is the fake, so a test replaces
    /// <see cref="FakeGuildSource"/> without touching the panel.
    /// </summary>
    /// <remarks>
    /// <para>The service reports a failure as an exception with an error code. The sample's source reports it as
    /// a <see cref="GuildResult"/> with the server's error string, which the panel shows as a toast:</para>
    /// <list type="bullet">
    /// <item><description>Refused: <see cref="GuildErrors.PermissionDenied"/>.</description></item>
    /// <item><description>NotFound: <see cref="GuildErrors.NotAMember"/>.</description></item>
    /// <item><description>InvalidArgument: <see cref="GuildErrors.UserIdRequired"/>.</description></item>
    /// <item><description>Any other code: the exception message.</description></item>
    /// </list>
    /// <para>The guild methods of the sample's source are <c>UniTask</c> and the service is <c>Task</c>. The fake
    /// completes inline, so the adapter reads the task result directly. A real adapter would await it.</para>
    /// <para>It also implements <see cref="IGuildSampleControls"/>, which the panel needs for its "Play as" row:
    /// <see cref="PlayAs"/> gives the local user another role in place and <see cref="Reset"/> seeds the default
    /// roster of the last role again.</para>
    /// </remarks>
    public sealed class FakeGuildServiceSource : IGuildSource, IGuildSampleControls, IDisposable
    {
        private readonly FakeGuildService service;
        private          FakeGuildRole    playAs;

        public FakeGuildServiceSource(FakeGuildService service)
        {
            this.service = service ?? throw new ArgumentNullException(nameof(service));
            this.playAs  = service.LocalRole;

            this.service.MyGuildChanged += this.OnServiceChanged;
        }

        public event Action Changed;

        public void Dispose()
        {
            this.service.MyGuildChanged -= this.OnServiceChanged;
        }

        public UniTask<GuildSnapshot> GetAsync()
        {
            var details = this.service.GetMyGuildAsync().GetAwaiter().GetResult();

            if (details == null)
                return UniTask.FromResult(new GuildSnapshot(false, string.Empty, FakeGuildService.MaxMembers, FakeGuildService.LocalUserId, GuildRole.Member, Array.Empty<GuildMember>()));

            var members = details.Members
                .Select(m => new GuildMember(m.UserId, m.Username, ToRole(m.Role)))
                .ToArray();

            var local = details.Members.First(m => m.UserId == FakeGuildService.LocalUserId);

            return UniTask.FromResult(new GuildSnapshot(true, details.Guild.DisplayName, details.Guild.MaxMembers, FakeGuildService.LocalUserId, ToRole(local.Role), members));
        }

        public UniTask<GuildResult> InviteAsync(string userId) => Run(this.service.InviteAsync(userId));

        public UniTask<GuildResult> KickAsync(string userId) => Run(this.service.KickAsync(userId));

        public UniTask<GuildResult> PromoteAsync(string userId) => Run(this.service.PromoteAsync(userId));

        public UniTask<GuildResult> DemoteAsync(string userId) => Run(this.service.DemoteAsync(userId));

        public UniTask<GuildResult> LeaveAsync() => Run(this.service.LeaveAsync());

        public void PlayAs(GuildRole role)
        {
            this.playAs = ToFakeRole(role);
            this.service.SetLocalRole(this.playAs);
        }

        public void Reset()
        {
            this.service.Seed(this.playAs);
            this.Changed?.Invoke();
        }

        // Inline: the fake completes the task before returning it.
        private static UniTask<GuildResult> Run(Task call)
        {
            try
            {
                call.GetAwaiter().GetResult();
            }
            catch (FakeGuildException error)
            {
                return UniTask.FromResult(GuildResult.Fail(MapFailure(error)));
            }

            return UniTask.FromResult(GuildResult.Ok());
        }

        private static string MapFailure(FakeGuildException error)
        {
            switch (error.Code)
            {
                case FakeGuildErrorCode.Refused:         return GuildErrors.PermissionDenied;
                case FakeGuildErrorCode.NotFound:        return GuildErrors.NotAMember;
                case FakeGuildErrorCode.InvalidArgument: return GuildErrors.UserIdRequired;
                default:                                 return error.Message;
            }
        }

        private static GuildRole ToRole(FakeGuildRole role)
        {
            switch (role)
            {
                case FakeGuildRole.Leader:  return GuildRole.Leader;
                case FakeGuildRole.Officer: return GuildRole.Officer;
                default:                    return GuildRole.Member;
            }
        }

        private static FakeGuildRole ToFakeRole(GuildRole role)
        {
            switch (role)
            {
                case GuildRole.Leader:  return FakeGuildRole.Leader;
                case GuildRole.Officer: return FakeGuildRole.Officer;
                default:                return FakeGuildRole.Member;
            }
        }

        private void OnServiceChanged(FakeGuild guild) => this.Changed?.Invoke();
    }
}

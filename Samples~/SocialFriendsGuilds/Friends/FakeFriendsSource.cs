namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Cysharp.Threading.Tasks;
    using global::VContainer.Unity;
    using UnityEngine;

    /// <summary>
    /// An in-memory <see cref="IFriendsSource"/>: a small user directory, one edge per user, a short simulated
    /// latency, and a timer that flips presence and delivers incoming invites. No network, no backend.
    /// </summary>
    /// <remarks>
    /// <para>It is an <see cref="ITickable"/> so VContainer's player loop drives the timer. Replace the
    /// registration in <see cref="FriendsFeature"/> with a source over your own backend and the panel does not change.</para>
    ///
    /// <para>Refused on purpose, so the error path is easy to see: inviting yourself, inviting twice, inviting a
    /// user you blocked, inviting a user who blocked you (try <c>Nox</c>), and any request for an unknown user.</para>
    /// </remarks>
    public sealed class FakeFriendsSource : IFriendsSource, ITickable
    {
        /// <summary>The simulated round trip of every request, in milliseconds.</summary>
        public const int LatencyMilliseconds = 250;

        private static readonly (string Id, string Name)[] Directory =
        {
            ("u-mira", "Mira"),
            ("u-tobin", "Tobin"),
            ("u-rue", "Rue"),
            ("u-kestrel", "Kestrel"),
            ("u-ash", "Ash"),
            ("u-grim", "Grim"),
            ("u-vale", "Vale"),
            ("u-brindle", "Brindle"),
            ("u-nox", "Nox"),
        };

        /// <summary>Users who blocked the local user. The local user can neither see nor invite them.</summary>
        private static readonly HashSet<string> BlockedByThem = new() { "u-nox" };

        private readonly Dictionary<string, string> names  = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Edge>   edges  = new(StringComparer.OrdinalIgnoreCase);
        private readonly System.Random              random = new(11);

        private double nextPresenceFlip;
        private double nextIncomingInvite;

        public FakeFriendsSource()
        {
            foreach (var (id, name) in Directory) this.names[id] = name;

            this.edges["u-mira"]    = new Edge(FriendState.Friend, true);
            this.edges["u-tobin"]   = new Edge(FriendState.Friend, false);
            this.edges["u-rue"]     = new Edge(FriendState.Friend, true);
            this.edges["u-kestrel"] = new Edge(FriendState.InviteReceived, false);
            this.edges["u-ash"]     = new Edge(FriendState.InviteSent, false);
            this.edges["u-grim"]    = new Edge(FriendState.Blocked, false);

            this.nextPresenceFlip   = Now + 6.0;
            this.nextIncomingInvite = Now + 15.0;
        }

        public event Action Changed;

        private static double Now => Time.realtimeSinceStartupAsDouble;

        public async UniTask<FriendsResult> AddAsync(string userId)
        {
            await Latency();

            if (!this.TryResolve(userId, "You cannot invite yourself.", out var id, out var failure)) return failure;

            var name = this.NameOf(id);

            if (BlockedByThem.Contains(id)) return FriendsResult.Fail($"{name} cannot be invited: that user blocked you.");

            if (this.edges.TryGetValue(id, out var edge))
            {
                switch (edge.State)
                {
                    case FriendState.Friend:
                        return FriendsResult.Fail($"{name} is already your friend.");
                    case FriendState.InviteSent:
                        return FriendsResult.Fail($"You already invited {name}.");
                    case FriendState.Blocked:
                        return FriendsResult.Fail($"You blocked {name}. Unblock first to send an invite.");
                    case FriendState.InviteReceived:
                        // Both sides invited each other: the invites meet and become a friendship.
                        this.edges[id] = new Edge(FriendState.Friend, this.random.Next(2) == 0);
                        this.Changed?.Invoke();
                        return FriendsResult.Ok();
                }
            }

            this.edges[id] = new Edge(FriendState.InviteSent, false);
            this.Changed?.Invoke();
            return FriendsResult.Ok();
        }

        public async UniTask<FriendsResult> AcceptAsync(string userId)
        {
            await Latency();

            if (!this.TryResolve(userId, "You cannot do that to yourself.", out var id, out var failure)) return failure;
            if (!this.edges.TryGetValue(id, out var edge) || edge.State != FriendState.InviteReceived)
                return FriendsResult.Fail($"{this.NameOf(id)} has no pending invite for you.");

            this.edges[id] = new Edge(FriendState.Friend, this.random.Next(2) == 0);
            this.Changed?.Invoke();
            return FriendsResult.Ok();
        }

        public async UniTask<FriendsResult> RemoveAsync(string userId)
        {
            await Latency();

            if (!this.TryResolve(userId, "You cannot do that to yourself.", out var id, out var failure)) return failure;
            if (!this.edges.TryGetValue(id, out var edge)) return FriendsResult.Fail($"{this.NameOf(id)} is not in your list.");
            if (edge.State == FriendState.Blocked) return FriendsResult.Fail($"{this.NameOf(id)} is blocked. Unblock instead.");

            this.edges.Remove(id);
            this.Changed?.Invoke();
            return FriendsResult.Ok();
        }

        public async UniTask<FriendsResult> BlockAsync(string userId)
        {
            await Latency();

            if (!this.TryResolve(userId, "You cannot block yourself.", out var id, out var failure)) return failure;
            if (this.edges.TryGetValue(id, out var edge) && edge.State == FriendState.Blocked)
                return FriendsResult.Fail($"{this.NameOf(id)} is already blocked.");

            // Blocking replaces whatever edge existed: a friendship or a pending invite ends.
            this.edges[id] = new Edge(FriendState.Blocked, false);
            this.Changed?.Invoke();
            return FriendsResult.Ok();
        }

        public async UniTask<FriendsResult> UnblockAsync(string userId)
        {
            await Latency();

            if (!this.TryResolve(userId, "You cannot do that to yourself.", out var id, out var failure)) return failure;
            if (!this.edges.TryGetValue(id, out var edge) || edge.State != FriendState.Blocked)
                return FriendsResult.Fail($"{this.NameOf(id)} is not blocked.");

            this.edges.Remove(id);
            this.Changed?.Invoke();
            return FriendsResult.Ok();
        }

        public async UniTask<IReadOnlyList<FriendEntry>> ListAsync()
        {
            await Latency();

            return this.edges
                .Select(pair => new FriendEntry(pair.Key, this.names[pair.Key], pair.Value.State, pair.Value.Online))
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public void Tick()
        {
            var now = Now;

            if (now >= this.nextPresenceFlip)
            {
                this.nextPresenceFlip = now + 5.0 + this.random.NextDouble() * 5.0;
                this.FlipPresence();
            }

            if (now >= this.nextIncomingInvite)
            {
                this.nextIncomingInvite = now + 20.0 + this.random.NextDouble() * 10.0;
                this.ReceiveInvite();
            }
        }

        private static UniTask Latency() => UniTask.Delay(LatencyMilliseconds, ignoreTimeScale: true);

        private void FlipPresence()
        {
            var friends = this.edges.Where(pair => pair.Value.State == FriendState.Friend).Select(pair => pair.Key).ToList();
            if (friends.Count == 0) return;

            var id = friends[this.random.Next(friends.Count)];
            this.edges[id] = new Edge(FriendState.Friend, !this.edges[id].Online);
            this.Changed?.Invoke();
        }

        private void ReceiveInvite()
        {
            // Only users with no edge at all, and none who blocked the local user, can send a new invite.
            var candidates = this.names.Keys.Where(id => !this.edges.ContainsKey(id) && !BlockedByThem.Contains(id)).ToList();
            if (candidates.Count == 0) return;

            this.edges[candidates[this.random.Next(candidates.Count)]] = new Edge(FriendState.InviteReceived, false);
            this.Changed?.Invoke();
        }

        private string NameOf(string id) => this.names[id];

        /// <summary>Finds a user by id or display name. The local user never resolves: a self-target fails with <paramref name="selfMessage"/>.</summary>
        private bool TryResolve(string text, string selfMessage, out string id, out FriendsResult failure)
        {
            id      = null;
            failure = default;

            var key = (text ?? string.Empty).Trim();
            if (key.Length == 0)
            {
                failure = FriendsResult.Fail("Enter a user name or id.");
                return false;
            }

            if (string.Equals(key, SocialIdentity.LocalUserId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, SocialIdentity.LocalName, StringComparison.OrdinalIgnoreCase))
            {
                failure = FriendsResult.Fail(selfMessage);
                return false;
            }

            foreach (var pair in this.names)
            {
                if (!string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(pair.Value, key, StringComparison.OrdinalIgnoreCase)) continue;

                id = pair.Key;
                return true;
            }

            failure = FriendsResult.Fail($"No user named '{key}'.");
            return false;
        }

        private readonly struct Edge
        {
            public readonly FriendState State;
            public readonly bool        Online;

            public Edge(FriendState state, bool online)
            {
                this.State  = state;
                this.Online = online;
            }
        }
    }
}

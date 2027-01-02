// <copyright file="BotPlayer.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using System.Threading;
using MUnique.OpenMU.GameLogic.Offline;

/// <summary>
/// A connection-less bot player. It reuses the whole offline-player intelligence (combat, buffs,
/// healing, pickup) and adds a <see cref="BotNavigator"/> which makes it roam to level-appropriate
/// hunting grounds instead of standing on a fixed spawn position.
/// </summary>
public sealed class BotPlayer : OfflinePlayer
{
    /// <summary>
    /// After this many AI ticks failing in a row, the bot is considered broken and gets restarted.
    /// The engine's attribute system is not thread-safe, and a lost race can corrupt a character's
    /// attribute graph for good: every following tick throws, the bot stops playing and floods the log
    /// with the same exception until the server restarts. A fresh login rebuilds the graph and heals it,
    /// which is exactly what a player would do. The threshold is high enough that a single failing tick
    /// (a transient race, a monster which just died) is simply skipped, like before.
    /// </summary>
    private const int ConsecutiveFailuresUntilRestart = 20;

    private BotNavigator? _navigator;

    private int _consecutiveTickFailures;

    /// <summary>Whether a hit shock doesn't cut the current swing short, see <see cref="BotAttackTiming.KeepsMotionWhenHit"/>.</summary>
    private volatile bool _keepsSwingWhenHit;

    /// <summary>
    /// Initializes a new instance of the <see cref="BotPlayer"/> class.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    public BotPlayer(IGameContext gameContext)
        : base(gameContext)
    {
        // File the bot's log entries under its own runtime category
        // (MUnique.OpenMU.GameLogic.Bots.BotPlayer), so a single Serilog MinimumLevel.Override can
        // silence or surface bot logging without touching real players, who keep the base Player category.
        this.Logger = new RuntimeCategoryLogger<Player>(gameContext.LoggerFactory, this);
    }

    /// <inheritdoc />
    public override bool RespawnAndContinue => true;

    /// <summary>
    /// Gets or sets a value indicating whether this bot evolved into its master class and still needs
    /// the "relog" which mounts the master attributes (see <see cref="BotManager.RestartBotAsync"/>).
    /// Set from the bot's own tick, where the evolution runs; acted upon by the maintenance pass, which
    /// is the only place allowed to restart a bot (a restart from within the bot's own timer callback
    /// would tear down the very loop it runs in).
    /// </summary>
    public bool AwaitsMasterRestart { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this bot's AI keeps failing and it has to be restarted
    /// (see <see cref="ConsecutiveFailuresUntilRestart"/>). Acted upon by the maintenance pass, which is
    /// the only place allowed to restart a bot.
    /// </summary>
    public bool AwaitsFaultRestart { get; set; }

    /// <summary>
    /// Gets a value indicating whether the bot is still in the motion of its last strike or cast, or in a hit shock.
    /// A game client starts neither an attack nor a cast nor a walk before that ends.
    /// </summary>
    internal bool IsSwinging => Environment.TickCount64 < this.BotAttackEnd;

    /// <inheritdoc />
    /// <remarks>
    /// A bot opens its store only on a market shift (see <see cref="BotMarketShift"/>): a store which was
    /// open when it logged out must stay closed after the next login, wherever the bot enters the game.
    /// </remarks>
    protected override bool IsPlayerStoreOpeningAfterEnterSupported => false;

    /// <inheritdoc />
    public override async ValueTask StopAsync()
    {
        await this.StopNavigatorAsync().ConfigureAwait(false);
        await base.StopAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Starts the motion of a strike or a cast. It takes as long as in the client of a player with the same stats,
    /// equipment and buffs.
    /// </summary>
    /// <param name="skill">The skill, or <c>null</c> for a strike without a skill.</param>
    internal void BeginSwing(Skill? skill)
    {
        this._keepsSwingWhenHit = BotAttackTiming.KeepsMotionWhenHit(this, skill);
        this.BotAttackEnd = Environment.TickCount64 + (long)Math.Ceiling(BotAttackTiming.Resolve(this, skill).TotalMilliseconds);
    }

    /// <summary>
    /// Shocks the bot like a hit shocks a player: the client replaces the current motion by the one of the shock and
    /// takes no attack until it ends. The damage of the interrupted strike was already dealt when it started.
    /// </summary>
    internal void Shock()
    {
        if (this._keepsSwingWhenHit && this.IsSwinging)
        {
            return;
        }

        this._keepsSwingWhenHit = false;
        this.BotAttackEnd = Environment.TickCount64 + (long)BotAttackTiming.HitShockDuration.TotalMilliseconds;
    }

    /// <inheritdoc />
    internal override void OnAiTickSucceeded()
    {
        if (this._consecutiveTickFailures > 0)
        {
            Interlocked.Exchange(ref this._consecutiveTickFailures, 0);
        }
    }

    /// <inheritdoc />
    internal override void OnAiTickFailed()
    {
        if (Interlocked.Increment(ref this._consecutiveTickFailures) == ConsecutiveFailuresUntilRestart)
        {
            // Deliberately '==', not '>=': this arms the restart exactly once, at the tick that crosses
            // the threshold, so the log gets one line and the flag is raised once. Further failures keep
            // incrementing the counter (which stays above the threshold) but don't re-fire; the
            // maintenance pass consumes AwaitsFaultRestart and the restart resets the counter to 0.
            this.Logger.LogWarning(
                "Bot '{Name}' failed {Count} AI ticks in a row and gets restarted to heal it.",
                this.Name,
                ConsecutiveFailuresUntilRestart);
            this.AwaitsFaultRestart = true;
        }
    }

    /// <inheritdoc />
    protected override void StartIntelligence()
    {
        base.StartIntelligence();
        this._navigator = new BotNavigator(this);
        this._navigator.Start();
    }

    /// <inheritdoc />
    /// <remarks>
    /// A bot on a market shift settles it before the base class saves it on the way out (see
    /// <see cref="BotMerchandise.EndShiftOnLogoutAsync"/>).
    /// </remarks>
    protected override async ValueTask InternalDisconnectAsync()
    {
        await this.StopNavigatorAsync().ConfigureAwait(false);
        try
        {
            // The MU Helper tick keeps running until the base class stops it; it holds the same lock.
            await this.RunPersistenceExclusiveAsync(() => BotMerchandise.EndShiftOnLogoutAsync(this)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Bot '{Name}' couldn't end its market shift on logout.", this.Name);
        }

        await base.InternalDisconnectAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async ValueTask DisposeAsyncCore()
    {
        await this.StopNavigatorAsync().ConfigureAwait(false);
        await base.DisposeAsyncCore().ConfigureAwait(false);
    }

    private async ValueTask StopNavigatorAsync()
    {
        if (this._navigator is { } navigator)
        {
            this._navigator = null;
            await navigator.DisposeAsync().ConfigureAwait(false);
        }
    }
}

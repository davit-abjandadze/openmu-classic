// <copyright file="OlympiadReturn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.Threading;

/// <summary>
/// Remembers a single match's departure point until the client confirms the return warp.
/// </summary>
/// <param name="map">The original map instance.</param>
/// <param name="gate">The exact tile and direction at departure.</param>
internal sealed class OlympiadReturn(GameMap map, ExitGate gate)
{
    private TimeSpan? _helperTime;
    private volatile bool _finished;
    private int _warpStarted;

    /// <summary>Records the position immediately before entering the arena.</summary>
    /// <param name="player">The matched character.</param>
    internal static async ValueTask CaptureAsync(Player player)
    {
        if (player.CurrentMap is not { } origin)
        {
            return;
        }

        var point = player.Position;
        var trip = new OlympiadReturn(origin, new ExitGate
        {
            Map = origin.Definition,
            X1 = point.X,
            X2 = point.X,
            Y1 = point.Y,
            Y2 = point.Y,
            Direction = player.Rotation,
        });
        player.OlympiadReturn = trip;
        trip._helperTime = await player.MuHelper.PauseAsync().ConfigureAwait(false);
        if (player.Party is { } party)
        {
            // Nobody has company in the arena. The slot stays reserved until the player is back.
            await party.StepOutAsync(player).ConfigureAwait(false);
        }
    }

    /// <summary>Defers the warp if the final hit is still being processed or the client is loading.</summary>
    /// <param name="player">The returning character.</param>
    internal async ValueTask ReturnAsync(Player player)
    {
        this._finished = true;
        if (!player.IsAlive || player.CurrentMap is null || Interlocked.Exchange(ref this._warpStarted, 1) != 0)
        {
            return;
        }

        if (!map.Definition.IsActive || map.IsTornDown || !map.Terrain.WalkMap[gate.X1, gate.Y1])
        {
            await EndAsync(player).ConfigureAwait(false);
            await player.WarpToSafezoneAsync().ConfigureAwait(false);
            return;
        }

        await player.WarpToAsync(gate).ConfigureAwait(false);
    }

    /// <summary>Completes a deferred return or resumes farming after the destination loads.</summary>
    /// <param name="player">The character that entered the map.</param>
    internal async ValueTask OnArrivalAsync(Player player)
    {
        if (!this._finished)
        {
            return;
        }

        if (Volatile.Read(ref this._warpStarted) == 0)
        {
            await this.ReturnAsync(player).ConfigureAwait(false);
            return;
        }

        await EndAsync(player).ConfigureAwait(false);
        if (this._helperTime is { } elapsed && player.CurrentMap == map && player.IsAlive
            && player.Position.X == gate.X1 && player.Position.Y == gate.Y1 && !player.IsAtSafezone())
        {
            await player.MuHelper.ResumeAsync(elapsed).ConfigureAwait(false);
        }
    }

    /// <summary>Forgets the trip and puts the player back into its party, if that still keeps the slot.</summary>
    private static async ValueTask EndAsync(Player player)
    {
        player.OlympiadReturn = null;
        await player.GameContext.PartyManager.OnMemberReconnectedAsync(player).ConfigureAwait(false);
    }
}

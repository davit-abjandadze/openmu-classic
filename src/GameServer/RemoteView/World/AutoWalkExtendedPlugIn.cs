// <copyright file="AutoWalkExtendedPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView.World;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The extended implementation of the <see cref="IAutoWalkPlugIn"/> which sends the
/// <see cref="AutoWalkExtended"/> packet to the open source client.
/// </summary>
[PlugIn]
[Display(Name = "Auto walk (extended)", Description = "Lets the open source client walk its own character to a place, e.g. back to its hunting ground.")]
[Guid("E082A065-C182-4016-8EF4-B8756C0CEF4E")]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
public class AutoWalkExtendedPlugIn : IAutoWalkPlugIn
{
    private readonly RemotePlayer _player;

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoWalkExtendedPlugIn"/> class.
    /// </summary>
    /// <param name="player">The player.</param>
    public AutoWalkExtendedPlugIn(RemotePlayer player) => this._player = player;

    /// <inheritdoc/>
    public ValueTask WalkToAsync(ushort mapNumber, Point target)
        => this._player.Connection.SendAutoWalkExtendedAsync((byte)mapNumber, target.X, target.Y);
}

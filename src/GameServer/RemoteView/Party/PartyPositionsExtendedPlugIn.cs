// <copyright file="PartyPositionsExtendedPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView.Party;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Views.Party;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The extended implementation of the <see cref="IPartyPositionsViewPlugIn"/> which sends the
/// <see cref="PartyMemberPositionsExtended"/> packet to the open source client.
/// </summary>
[PlugIn]
[Display(Name = "Party positions (extended)", Description = "Sends the positions of the party members to the open source client, which shows them on its map.")]
[Guid("7B0E4D92-3C68-4F1A-9D57-A2E6C81B5F34")]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
public class PartyPositionsExtendedPlugIn : IPartyPositionsViewPlugIn
{
    private readonly RemotePlayer _player;

    /// <summary>
    /// Initializes a new instance of the <see cref="PartyPositionsExtendedPlugIn"/> class.
    /// </summary>
    /// <param name="player">The player.</param>
    public PartyPositionsExtendedPlugIn(RemotePlayer player) => this._player = player;

    /// <inheritdoc/>
    public async ValueTask UpdatePartyPositionsAsync(IReadOnlyList<PartyMemberPosition> positions)
    {
        var connection = this._player.Connection;
        if (connection is null)
        {
            return;
        }

        var count = Math.Min(positions.Count, byte.MaxValue);
        int Write()
        {
            var size = PartyMemberPositionsExtendedRef.GetRequiredSize(count);
            var span = connection.Output.GetSpan(size)[..size];
            var packet = new PartyMemberPositionsExtendedRef(span)
            {
                Count = (byte)count,
            };

            for (var i = 0; i < count; i++)
            {
                var block = packet[i];
                block.Name = positions[i].Member.Name;
                block.MapNumber = (byte)positions[i].MapNumber;
                block.PositionX = positions[i].Position.X;
                block.PositionY = positions[i].Position.Y;
            }

            return size;
        }

        await connection.SendAsync(Write).ConfigureAwait(false);
    }
}

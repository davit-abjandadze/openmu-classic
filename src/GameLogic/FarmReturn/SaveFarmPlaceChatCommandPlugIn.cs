// <copyright file="SaveFarmPlaceChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.Arguments;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command plugin which saves the place where the character stands, to come back there: <c>/addspot name</c>.
/// </summary>
/// <remarks>
/// The other commands for the places, and everything about the way back, belong to the <see cref="FarmReturnPlugIn"/>.
/// </remarks>
[Guid("D86FD9D7-EA3E-429B-BB9B-21B7FC282E8B")]
[PlugIn]
[Display(Name = nameof(PlugInResources.SaveFarmPlaceChatCommandPlugIn_Name), Description = nameof(PlugInResources.SaveFarmPlaceChatCommandPlugIn_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command, typeof(Arguments), CharacterStatus.Normal)]
public sealed class SaveFarmPlaceChatCommandPlugIn : IChatCommandPlugIn
{
    private const string Command = "/addspot";

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        if (FarmReturnPlugIn.Get(player.GameContext) is { } farmReturn)
        {
            // The name may consist of several words.
            await farmReturn.SavePlaceAsync(player, command.Length > Command.Length ? command[Command.Length..] : null).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The arguments, for the help.
    /// </summary>
    public sealed class Arguments : ArgumentsBase
    {
        /// <summary>
        /// Gets or sets the name of the place.
        /// </summary>
        [Argument("name", false)]
        public string? Name { get; set; }
    }
}

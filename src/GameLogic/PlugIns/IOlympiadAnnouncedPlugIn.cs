// <copyright file="IOlympiadAnnouncedPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A plugin interface which is called when the registration of the Olympiad was announced to the players.
/// </summary>
[Guid("02EB2340-483A-40B5-9EEC-C506608BF9A1")]
[PlugInPoint("Olympiad announced", "Plugins which will be executed when the registration of the Olympiad was announced to the players.")]
public interface IOlympiadAnnouncedPlugIn
{
    /// <summary>
    /// Is called when the registration opens soon, opened, or is still open.
    /// It's only called on the game server which hosts the Olympiad.
    /// </summary>
    /// <param name="gameContext">The game context which hosts the Olympiad.</param>
    /// <param name="opensAtUtc">The time, in UTC, when the registration opens or opened.</param>
    /// <param name="closesAtUtc">The time, in UTC, when the registration closes.</param>
    /// <param name="isReminder">If set to <c>true</c>, the opening was already announced and the registration is still open.</param>
    ValueTask OlympiadAnnouncedAsync(IGameContext gameContext, DateTime opensAtUtc, DateTime closesAtUtc, bool isReminder);
}

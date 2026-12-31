// <copyright file="OfflineSessionEndReason.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// The reason why a character stopped hunting without its game client.
/// </summary>
public enum OfflineSessionEndReason
{
    /// <summary>
    /// The time for it is used up.
    /// </summary>
    TimeOver,

    /// <summary>
    /// The character has no zen left to pay for it.
    /// </summary>
    OutOfZen,
}

// <copyright file="SpeedLimitTarget.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// The speed which a <see cref="SpeedLimitEntry"/> limits.
/// </summary>
public enum SpeedLimitTarget
{
    /// <summary>
    /// The <see cref="Stats.AttackSpeed"/>.
    /// </summary>
    AttackSpeed,

    /// <summary>
    /// The <see cref="Stats.MagicSpeed"/>.
    /// </summary>
    MagicSpeed,
}

// <copyright file="SpeedParts.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// The parts of an unlimited attack or magic speed.
/// </summary>
/// <param name="Total">The unlimited speed, including <paramref name="Any"/>.</param>
/// <param name="Any">The <see cref="Stats.AttackSpeedAny"/>, including the speed of the weapon, the gloves, the item options and the magic effects.</param>
/// <param name="Weapon">The speed of the weapons (<see cref="Stats.AttackSpeedByWeapon"/>).</param>
/// <param name="Gloves">The speed of the gloves.</param>
/// <param name="Effects">The speed of the magic effects, like the Ale.</param>
public readonly record struct SpeedParts(float Total, float Any, float Weapon, float Gloves, float Effects);

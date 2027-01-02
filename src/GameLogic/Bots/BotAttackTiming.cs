// <copyright file="BotAttackTiming.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>Models the client's swing lock for server-controlled characters.</summary>
internal static class BotAttackTiming
{
    private const short RagefulBlowSkillNumber = 42;
    private const short SwellLifeSkillNumber = 48;

    private static readonly SpeedHackDetectConfiguration DefaultLimits = new();

    /// <summary>Gets how long a hit shock holds a character: the 7 keys of PLAYER_SHOCK at a playback speed of 0.40.</summary>
    internal static TimeSpan HitShockDuration { get; } = TimeSpan.FromMilliseconds(700);

    /// <summary>Uses the same effective attributes as the client stats packet, including gear and buffs.</summary>
    /// <param name="player">The attacking character.</param>
    /// <param name="skill">The current skill, or null for a basic strike.</param>
    /// <returns>The longer of the server limit and the client motion.</returns>
    internal static TimeSpan Resolve(Player player, Skill? skill)
    {
        var limits = player.GameContext.FeaturePlugIns.GetPlugIn<SpeedHackDetectPlugIn>()?.Configuration ?? DefaultLimits;
        var minimum = AttackSpeedModel.Resolve(limits, player, skill).IntervalMs;
        var attributes = player.Attributes;
        var unarmed = player.Inventory?.GetItem(InventoryConstants.LeftHandSlot) is null
            && player.Inventory?.GetItem(InventoryConstants.RightHandSlot)?.Definition?.Group is not (<= 5);
        var animation = Duration(
            skill?.GetBaseSkill().Number ?? 0,
            skill?.DamageType is DamageType.Wizardry or DamageType.Curse,
            HasRangedWeapon(player),
            unarmed,
            (int)(attributes?[Stats.AttackSpeed] ?? 0),
            (int)(attributes?[Stats.MagicSpeed] ?? 0));
        return TimeSpan.FromMilliseconds(Math.Max(minimum, animation.TotalMilliseconds));
    }

    /// <summary>
    /// Determines whether the client finishes the motion although a hit shocks the character: a shot of a bow or
    /// crossbow, Rageful Blow and Swell Life. A shock cuts every other motion short.
    /// </summary>
    /// <param name="player">The attacking character.</param>
    /// <param name="skill">The current skill, or null for a basic strike.</param>
    /// <returns><c>true</c>, if the motion goes on.</returns>
    internal static bool KeepsMotionWhenHit(Player player, Skill? skill)
    {
        return skill?.GetBaseSkill().Number is RagefulBlowSkillNumber or SwellLifeSkillNumber
            || ((skill is null || BotProgression.IsAttackSkill(skill)) && HasRangedWeapon(player));
    }

    /// <summary>
    /// MuMain SetAttackSpeed and player.bmd action lengths at 25 reference frames per second.
    /// Unmapped skills use the ordinary cast or weapon motion of their damage family.
    /// </summary>
    /// <param name="skill">Base skill number, or zero for a normal attack.</param>
    /// <param name="magic">Whether this is a spell.</param>
    /// <param name="ranged">Whether the character has a bow or crossbow.</param>
    /// <param name="unarmed">Whether the character fights without a weapon.</param>
    /// <param name="attackSpeed">Current physical attack speed.</param>
    /// <param name="magicSpeed">Current casting speed.</param>
    /// <returns>Time until the client can begin another attack.</returns>
    internal static TimeSpan Duration(int skill, bool magic, bool ranged, bool unarmed, int attackSpeed, int magicSpeed)
    {
        const double frameMs = 1000.0 / 25;
        var physical = Math.Max(0, attackSpeed) * 0.004;
        var spell = Math.Max(0, magicSpeed) * 0.002;

        // Fire Slash accelerates after the first three keys of the wheel motion.
        if (skill == 55)
        {
            return TimeSpan.FromMilliseconds(Math.Ceiling(frameMs * ((3 / (0.24 + physical)) + (10 / (0.54 + physical)))));
        }

        var (keys, playback) = skill switch
        {
            10 => (18, 0.50 + spell), // Hellfire
            12 => (13, 0.40 + spell), // Aqua Beam
            14 => (13, 0.60 + spell), // Inferno
            16 => (6, 0.29 + spell), // Soul Barrier
            19 => (8, 0.30 + physical), // Falling Slash
            20 or 22 => (7, 0.30 + physical), // Lunge, Cyclone
            21 => (7, 0.27 + physical), // Uppercut
            23 => (7, 0.24 + physical), // Slash
            26 or 27 or 28 => (6, 0.25 + (2 * spell)), // Heal, Greater Defense, Greater Damage
            41 => (13, 0.24 + physical), // Twisting Slash
            42 => (11, 0.38), // Rageful Blow
            43 => (7, 0.25 + physical), // Death Stab
            47 => (9, 0.30 + physical), // Impale
            48 => (11, 0.34), // Swell Life
            49 => (7, 0.30 + physical), // Fire Breath
            64 => (7, 0.30 + spell), // Increase Critical Damage
            65 => (7, 0.40 + spell), // Electric Spike
            77 => (13, 0.32), // Infinity Arrow
            234 => (7, 0.33), // Recovery
            236 => (14, 0.69 + spell), // Flame Strike, a weapon skill with the speed of a spell
            237 => (13, 0.55 + (2 * spell)), // Gigantic Storm
            _ when magic => (6, 0.29 + spell),
            _ when ranged => (7, 0.30 + physical),
            0 when unarmed => (7, 0.60 + physical),
            _ => (7, 0.25 + physical),
        };

        return TimeSpan.FromMilliseconds(Math.Ceiling(keys * frameMs / playback));
    }

    private static bool HasRangedWeapon(Player player)
        => player.Attributes is { } attributes
           && (attributes[Stats.IsBowEquipped] > 0 || attributes[Stats.IsCrossBowEquipped] > 0);
}

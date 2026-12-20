// <copyright file="SpeedLimitElement.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Attributes;

using MUnique.OpenMU.AttributeSystem;

/// <summary>
/// An element which limits the attack or magic speed by a <see cref="SpeedLimitEntry"/>.
/// It's added to the speed attribute and adds the difference between the limited and the unlimited speed.
/// </summary>
/// <remarks>
/// Its value isn't cached: the speed attribute caches its value and asks again after any of its other elements changed.
/// The speed of the weapon, the gloves, the item options and the magic effects are part of <see cref="Stats.AttackSpeedAny"/>,
/// which is an element of the speed attribute, so it only needs to tell about a changed reset count by itself.
/// </remarks>
public sealed class SpeedLimitElement : IElement
{
    private readonly ComposableAttribute _speed;
    private readonly AttributeSystem _attributes;
    private readonly SpeedLimitConfiguration _configuration;
    private readonly SpeedLimitEntry _entry;
    private readonly Func<float> _gloveSpeed;
    private readonly Func<float> _effectSpeed;

    /// <summary>
    /// Initializes a new instance of the <see cref="SpeedLimitElement"/> class and adds it to the speed attribute.
    /// </summary>
    /// <param name="attributes">The attributes of the character.</param>
    /// <param name="configuration">The configuration.</param>
    /// <param name="entry">The limit of the class.</param>
    /// <param name="gloveSpeed">Gets the speed of the gloves.</param>
    /// <param name="effectSpeed">Gets the speed of the magic effects.</param>
    public SpeedLimitElement(AttributeSystem attributes, SpeedLimitConfiguration configuration, SpeedLimitEntry entry, Func<float> gloveSpeed, Func<float> effectSpeed)
    {
        var target = entry.Speed == SpeedLimitTarget.MagicSpeed ? Stats.MagicSpeed : Stats.AttackSpeed;
        this._speed = attributes.GetComposableAttribute(target)
            ?? throw new ArgumentException($"The attribute {target} is not composable.", nameof(attributes));
        this._attributes = attributes;
        this._configuration = configuration;
        this._entry = entry;
        this._gloveSpeed = gloveSpeed;
        this._effectSpeed = effectSpeed;
        attributes.GetOrCreateAttribute(Stats.Resets).ValueChanged += this.OnResetsChanged;
        this._speed.AddElement(this);
    }

    /// <inheritdoc />
    public event EventHandler? ValueChanged;

    /// <inheritdoc />
    public float Value
    {
        get
        {
            var total = this.GetUnlimitedSpeed();
            var parts = new SpeedParts(
                total,
                this._attributes[Stats.AttackSpeedAny],
                this._attributes[Stats.AttackSpeedByWeapon],
                this._gloveSpeed(),
                this._effectSpeed());
            return this._configuration.Calculate(this._entry, parts, this._attributes[Stats.Resets]) - total;
        }
    }

    /// <inheritdoc />
    public AggregateType AggregateType => AggregateType.AddFinal;

    /// <summary>
    /// Gets the speed of the other elements, without the limit of the attribute definition, like <see cref="ComposableAttribute"/> aggregates it.
    /// </summary>
    private float GetUnlimitedSpeed()
    {
        var raw = 0f;
        var multiplier = 1f;
        var final = 0f;
        var maximum = (float?)null;
        var onlyMultiplicate = true;
        foreach (var element in this._speed.Elements)
        {
            if (ReferenceEquals(element, this))
            {
                continue;
            }

            switch (element.AggregateType)
            {
                case AggregateType.AddRaw:
                    raw += element.Value;
                    onlyMultiplicate = false;
                    break;
                case AggregateType.Multiplicate:
                    multiplier *= element.Value;
                    break;
                case AggregateType.AddFinal:
                    final += element.Value;
                    onlyMultiplicate = false;
                    break;
                case AggregateType.Maximum:
                    maximum = Math.Max(maximum ?? float.MinValue, element.Value);
                    onlyMultiplicate = false;
                    break;
            }
        }

        raw += maximum ?? 0;
        if (onlyMultiplicate)
        {
            raw = 1;
        }

        return (raw * multiplier) + final;
    }

    private void OnResetsChanged(object? sender, EventArgs e)
    {
        this.ValueChanged?.Invoke(this, EventArgs.Empty);
    }
}

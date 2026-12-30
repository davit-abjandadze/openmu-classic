// <copyright file="SpeedLimitTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// Tests the speed limits per class of the <see cref="SpeedLimitPlugIn"/>.
/// </summary>
[TestFixture]
public class SpeedLimitTest
{
    private static readonly SpeedLimitEntry Knight = new()
    {
        CharacterClass = 4,
        Speed = SpeedLimitTarget.AttackSpeed,
        Maximum = 240,
        FullAgilitySpeed = 159,
        AgilitySpeedMaximum = 170,
        AgilitySpeedFactor = 0.021956f,
    };

    private static readonly SpeedLimitEntry Wizard = new()
    {
        CharacterClass = 0,
        Speed = SpeedLimitTarget.MagicSpeed,
        Maximum = 252,
        FullAgilitySpeed = 169,
        AgilitySpeedMaximum = 177.75f,
        AgilitySpeedFactor = 0.004537f,
        OptionFactor = 1.5f,
        EffectFactor = 1.3f,
    };

    private readonly SpeedLimitConfiguration _configuration = new()
    {
        PreviousLimit = 200,
        OpeningStartResets = 10,
        OpeningEndResets = 15,
        Entries = { Knight, Wizard },
    };

    /// <summary>
    /// Tests how far the limits of the classes are open: not up to 10 resets, linearly up to 15 resets, fully afterwards.
    /// </summary>
    /// <param name="resets">The reset count.</param>
    /// <returns>The opening.</returns>
    [TestCase(0, ExpectedResult = 0f)]
    [TestCase(10, ExpectedResult = 0f)]
    [TestCase(12, ExpectedResult = 0.4f)]
    [TestCase(15, ExpectedResult = 1f)]
    [TestCase(55, ExpectedResult = 1f)]
    public float LimitsOpenWithTheResets(int resets)
    {
        return this._configuration.GetOpening(resets);
    }

    /// <summary>
    /// Tests the limited speed of a Knight with an agility speed of 660 (55 resets), a weapon of 35, gloves of 7 and two speed options.
    /// The agility speed stops at 170, so the items add their full speed.
    /// </summary>
    [Test]
    public void AgilitySpeedStopsAndItemsAddSpeed()
    {
        var speed = new SpeedParts(Total: 660 + 56, Any: 56, Weapon: 35, Gloves: 7, Effects: 0);

        Assert.That(this._configuration.Calculate(Knight, speed, 55), Is.EqualTo(170 + 56).Within(0.01f));
    }

    /// <summary>
    /// Tests that up to the opening start, the previous limit applies only to the speed by agility: the weapon, the gloves,
    /// the options and the magic effects come on top of it.
    /// </summary>
    [Test]
    public void PreviousLimitAppliesBeforeTheOpening()
    {
        var withoutAle = new SpeedParts(Total: 716, Any: 56, Weapon: 35, Gloves: 7, Effects: 0);
        var withAle = new SpeedParts(Total: 726, Any: 66, Weapon: 35, Gloves: 7, Effects: 10);

        Assert.Multiple(() =>
        {
            Assert.That(this._configuration.Calculate(Knight, withoutAle, 5), Is.EqualTo(200f + 56));
            Assert.That(this._configuration.Calculate(Knight, withAle, 5), Is.EqualTo(200f + 66));
            Assert.That(this._configuration.Calculate(Wizard, withAle, 5), Is.EqualTo(200f + 56 + 13), "the effect factor applies to the magic speed");
        });
    }

    /// <summary>
    /// Tests that every item adds its speed to a character whose agility alone reaches the limit, like a wizard with 2000 agility,
    /// a Legendary Staff (25) and an excellent pendant (7).
    /// </summary>
    /// <param name="weapon">The speed of the weapon.</param>
    /// <param name="options">The speed of the item options.</param>
    /// <returns>The limited speed.</returns>
    [TestCase(0, 0, ExpectedResult = 200f)]
    [TestCase(25, 0, ExpectedResult = 225f)]
    [TestCase(0, 7, ExpectedResult = 207f)]
    [TestCase(25, 7, ExpectedResult = 232f)]
    public float ItemsAddSpeedAboveTheAgilityLimit(int weapon, int options)
    {
        var any = weapon + options;

        return this._configuration.Calculate(Wizard, new SpeedParts(Total: 200 + any, Any: any, Weapon: weapon, Gloves: 0, Effects: 0), 0);
    }

    /// <summary>
    /// Tests that the speed moves linearly from the previous limit to the limit of the class between the opening resets.
    /// </summary>
    [Test]
    public void SpeedMovesLinearlyDuringTheOpening()
    {
        var speed = new SpeedParts(Total: 716, Any: 56, Weapon: 35, Gloves: 7, Effects: 0);

        Assert.That(this._configuration.Calculate(Knight, speed, 12), Is.EqualTo(256 - (0.4f * 30)).Within(0.01f));
    }

    /// <summary>
    /// Tests that the speed of a build with little agility stays as it is.
    /// </summary>
    [Test]
    public void LowAgilitySpeedStaysAsItIs()
    {
        var speed = new SpeedParts(Total: 100 + 42, Any: 42, Weapon: 35, Gloves: 7, Effects: 0);

        Assert.That(this._configuration.Calculate(Knight, speed, 55), Is.EqualTo(142f));
    }

    /// <summary>
    /// Tests that the option and the effect factors apply to the magic speed of the wizard, and that the weapon and the gloves count fully.
    /// </summary>
    [Test]
    public void OptionAndEffectFactorsApply()
    {
        var speed = new SpeedParts(Total: 2098 + 49, Any: 49, Weapon: 25, Gloves: 7, Effects: 10);

        Assert.That(this._configuration.Calculate(Wizard, speed, 55), Is.EqualTo(177.75f + 25 + 7 + (7 * 1.5f) + (10 * 1.3f)).Within(0.01f));
    }

    /// <summary>
    /// Tests that the speed doesn't exceed the maximum of the class.
    /// </summary>
    [Test]
    public void SpeedStopsAtTheMaximumOfTheClass()
    {
        var speed = new SpeedParts(Total: 2098 + 69, Any: 69, Weapon: 30, Gloves: 10, Effects: 10);

        Assert.That(this._configuration.Calculate(Wizard, speed, 55), Is.EqualTo(252f));
    }

    /// <summary>
    /// Tests that the reset bonus grows linearly between its resets and raises the speed and the maximum of the class by the same amount.
    /// </summary>
    /// <param name="resets">The reset count.</param>
    /// <param name="expectedBonus">The expected bonus.</param>
    [TestCase(15, 0f)]
    [TestCase(35, 13f)]
    [TestCase(55, 26f)]
    [TestCase(60, 26f)]
    public void ResetBonusRaisesSpeedAndMaximum(int resets, float expectedBonus)
    {
        var knight = new SpeedLimitEntry
        {
            Maximum = 240,
            FullAgilitySpeed = 159,
            AgilitySpeedMaximum = 170,
            AgilitySpeedFactor = 0.021956f,
            ResetBonus = 26,
        };
        var configuration = new SpeedLimitConfiguration
        {
            PreviousLimit = 200,
            OpeningStartResets = 10,
            OpeningEndResets = 15,
            ResetBonusStartResets = 15,
            ResetBonusEndResets = 55,
        };
        var speed = new SpeedParts(Total: 716, Any: 56, Weapon: 35, Gloves: 7, Effects: 0);
        var fastSpeed = new SpeedParts(Total: 716 + 30, Any: 56 + 30, Weapon: 35, Gloves: 7, Effects: 30);

        Assert.Multiple(() =>
        {
            Assert.That(configuration.Calculate(knight, speed, resets), Is.EqualTo(226 + expectedBonus).Within(0.01f));
            Assert.That(configuration.Calculate(knight, fastSpeed, resets), Is.EqualTo(240 + expectedBonus).Within(0.01f), "maximum");
        });
    }

    /// <summary>
    /// Tests the element on the attributes: it follows the agility, the items, the magic effects and the reset count.
    /// </summary>
    [Test]
    public void ElementFollowsTheAttributes()
    {
        // The limit of the attribute definition is raised like the classic data does it.
        var attackSpeed = new AttributeDefinition(Stats.AttackSpeed.Id, "Attack Speed", string.Empty) { MaximumValue = 252 };
        var attributes = new AttributeSystem(
            [new StatAttribute(Stats.BaseAgility, 9900), new StatAttribute(Stats.Resets, 55)],
            [],
            [
                new AttributeRelationship(attackSpeed, 1f / 15, Stats.BaseAgility),
                new AttributeRelationship(attackSpeed, 1, Stats.AttackSpeedAny),
                new AttributeRelationship(Stats.AttackSpeedAny, 1, Stats.AttackSpeedByWeapon),
            ]);
        attributes.AddElement(new SimpleElement(35, AggregateType.AddRaw), Stats.AttackSpeedByWeapon);
        attributes.AddElement(new SimpleElement(7, AggregateType.AddRaw), Stats.AttackSpeedAny); // gloves
        attributes.AddElement(new SimpleElement(14, AggregateType.AddRaw), Stats.AttackSpeedAny); // two options
        var effectSpeed = 0f;
        _ = new SpeedLimitElement(attributes, this._configuration, Knight, () => 7, () => effectSpeed);

        Assert.That(attributes[Stats.AttackSpeed], Is.EqualTo(170 + 56).Within(0.01f), "55 resets");

        attributes[Stats.Resets] = 5;
        Assert.That(attributes[Stats.AttackSpeed], Is.EqualTo(252f), "5 resets: 200 + 56, up to the maximum of the attribute definition");

        var ale = new SimpleElement(10, AggregateType.AddRaw);
        effectSpeed = 10;
        attributes.AddElement(ale, Stats.AttackSpeedAny);
        Assert.That(attributes[Stats.AttackSpeed], Is.EqualTo(252f), "5 resets with the Ale");

        attributes.RemoveElement(ale, Stats.AttackSpeedAny);
        effectSpeed = 0;
        attributes[Stats.BaseAgility] = 1500;
        Assert.That(attributes[Stats.AttackSpeed], Is.EqualTo(100 + 56).Within(0.01f), "less agility");
    }
}

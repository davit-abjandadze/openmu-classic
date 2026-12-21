// <copyright file="PvpClassBalancePlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PvP;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests the interpolation of the damage factors of the <see cref="PvpClassBalancePlugIn"/>.
/// </summary>
[TestFixture]
public class PvpClassBalancePlugInTest
{
    private PvpClassBalancePlugIn _plugIn = null!;

    /// <summary>
    /// Sets up a plugin with two points for the wizards and one for the knights, given in the wrong order.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        var configuration = new PvpClassBalanceConfiguration();
        configuration.Points.Add(new PvpClassBalancePoint { CharacterClass = 0, Stage = 400, PhysicalDamageFactor = 1, WizardryDamageFactor = 2 });
        configuration.Points.Add(new PvpClassBalancePoint { CharacterClass = 0, Stage = 100, PhysicalDamageFactor = 1, WizardryDamageFactor = 3 });
        configuration.Points.Add(new PvpClassBalancePoint { CharacterClass = 4, Stage = 100, PhysicalDamageFactor = 0.9f, WizardryDamageFactor = 1 });
        this._plugIn = new PvpClassBalancePlugIn { Configuration = configuration };
    }

    /// <summary>
    /// Tests that the factor is interpolated between two points, and that the outer points apply beyond them.
    /// </summary>
    /// <param name="stage">The stage.</param>
    /// <param name="expected">The expected wizardry factor.</param>
    [TestCase(50, 3f)]
    [TestCase(100, 3f)]
    [TestCase(250, 2.5f)]
    [TestCase(400, 2f)]
    [TestCase(5000, 2f)]
    public void WizardryFactorIsInterpolated(float stage, float expected)
    {
        Assert.That(this._plugIn.GetDamageFactor(0, stage, false), Is.EqualTo(expected).Within(0.0001f));
    }

    /// <summary>
    /// Tests that the repeated hit factors are returned for a listed skill only, and that an empty list counts as none.
    /// </summary>
    [Test]
    public void RepeatedHitFactorsOnlyForListedSkills()
    {
        var configuration = new PvpClassBalanceConfiguration();
        configuration.RepeatedHits.Add(new PvpRepeatedHitFactors { SkillNumber = 235, Factors = [1f, 0.3f, 0.1f] });
        configuration.RepeatedHits.Add(new PvpRepeatedHitFactors { SkillNumber = 24 });
        var plugIn = new PvpClassBalancePlugIn { Configuration = configuration };

        Assert.Multiple(() =>
        {
            Assert.That(plugIn.GetRepeatedHitFactors(235), Is.EqualTo(new[] { 1f, 0.3f, 0.1f }));
            Assert.That(plugIn.GetRepeatedHitFactors(24), Is.Null, "empty list");
            Assert.That(plugIn.GetRepeatedHitFactors(51), Is.Null, "unlisted");
            Assert.That(this._plugIn.GetRepeatedHitFactors(235), Is.Null, "no repeated hits configured");
        });
    }

    /// <summary>
    /// Tests that repeated hit factors of a class line take precedence over the ones for all classes,
    /// and that a class line without an entry gets the ones for all classes or none.
    /// </summary>
    [Test]
    public void RepeatedHitFactorsOfClassLineTakePrecedence()
    {
        var configuration = new PvpClassBalanceConfiguration();
        configuration.RepeatedHits.Add(new PvpRepeatedHitFactors { SkillNumber = 9, CharacterClass = 0, Factors = [1f, 0.5f] });
        configuration.RepeatedHits.Add(new PvpRepeatedHitFactors { SkillNumber = 8, Factors = [1f, 0.7f] });
        configuration.RepeatedHits.Add(new PvpRepeatedHitFactors { SkillNumber = 8, CharacterClass = 2, Factors = [1f, 0.2f] });
        var plugIn = new PvpClassBalancePlugIn { Configuration = configuration };

        Assert.Multiple(() =>
        {
            Assert.That(plugIn.GetRepeatedHitFactors(9, 0), Is.EqualTo(new[] { 1f, 0.5f }), "Dark Wizard");
            Assert.That(plugIn.GetRepeatedHitFactors(9, 1), Is.EqualTo(new[] { 1f, 0.5f }), "Soul Master is in the same line");
            Assert.That(plugIn.GetRepeatedHitFactors(9, 12), Is.Null, "Magic Gladiator");
            Assert.That(plugIn.GetRepeatedHitFactors(9), Is.Null, "no class");
            Assert.That(plugIn.GetRepeatedHitFactors(8, 0), Is.EqualTo(new[] { 1f, 0.2f }), "the entry of class 2 counts for its line");
            Assert.That(plugIn.GetRepeatedHitFactors(8, 12), Is.EqualTo(new[] { 1f, 0.7f }), "all classes");
        });
    }

    /// <summary>
    /// Tests that the physical factor of a point is used for physical damage.
    /// </summary>
    [Test]
    public void PhysicalFactorIsUsedForPhysicalDamage()
    {
        Assert.That(this._plugIn.GetDamageFactor(4, 300, true), Is.EqualTo(0.9f));
        Assert.That(this._plugIn.GetDamageFactor(4, 300, false), Is.EqualTo(1f));
    }

    /// <summary>
    /// Tests that a class line without points keeps its damage.
    /// </summary>
    [Test]
    public void ClassWithoutPointsKeepsDamage()
    {
        Assert.That(this._plugIn.GetDamageFactor(8, 300, true), Is.EqualTo(1f));
    }

    /// <summary>
    /// Checks that a directed matchup scales the interpolated class factor only for the configured opponent.
    /// </summary>
    [Test]
    public void MatchupUsesIndependentStagesAndDamageTypes()
    {
        var configuration = this._plugIn.Configuration!;
        configuration.Matchups.Add(new PvpMatchupPoint { CharacterClass = 0, DefenderClass = 4, Stage = 300, PhysicalDamageFactor = 1.4f, WizardryDamageFactor = 0.8f });
        configuration.Matchups.Add(new PvpMatchupPoint { CharacterClass = 0, DefenderClass = 4, Stage = 200 });
        this._plugIn.Configuration = configuration;

        Assert.That(this._plugIn.GetDamageFactor(0, 250, true, 4), Is.EqualTo(1.2f).Within(0.0001f));
        Assert.That(this._plugIn.GetDamageFactor(0, 250, false, 4), Is.EqualTo(2.25f).Within(0.0001f));
        Assert.That(this._plugIn.GetDamageFactor(0, 400, false, 4), Is.EqualTo(1.6f).Within(0.0001f));
        Assert.That(this._plugIn.GetDamageFactor(0, 100, false, 4), Is.EqualTo(3f));
        Assert.That(this._plugIn.GetDamageFactor(0, 250, false, 8), Is.EqualTo(2.5f));
        Assert.That(this._plugIn.GetDamageFactor(0, 250, false), Is.EqualTo(2.5f));
        Assert.That(this._plugIn.GetDamageFactor(4, 250, true, 0), Is.EqualTo(0.9f));

        configuration.Matchups.Clear();
        this._plugIn.Configuration = configuration;
        Assert.That(this._plugIn.GetDamageFactor(0, 250, false, 4), Is.EqualTo(2.5f));
    }

    /// <summary>
    /// Tests the attacker's gear at hit time: a complete set gets the whole equipment factor,
    /// each missing, non-excellent or swapped piece takes away its share, and the defender's gear doesn't matter.
    /// </summary>
    [Test]
    public void EquipmentFactorCountsEachPieceOfTheAttackersSet()
    {
        var configuration = this._plugIn.Configuration!;
        configuration.EquipmentProfiles.Add(new PvpEquipmentProfile { CharacterClass = 0, ArmorNumber = 18, ItemLevel = 10, WeaponGroup = 5, WeaponNumber = 9 });
        configuration.EquipmentProfiles.Add(new PvpEquipmentProfile { CharacterClass = 4, ArmorNumber = 17, ItemLevel = 10, WeaponGroup = 0, WeaponNumber = 17 });
        configuration.Matchups.Add(new PvpMatchupPoint { CharacterClass = 0, DefenderClass = 4, Stage = 250, WizardryDamageFactor = 1.2f });
        configuration.EquipmentMatchups.Add(new PvpMatchupPoint { CharacterClass = 0, DefenderClass = 4, Stage = 200, WizardryDamageFactor = 0.7f });
        configuration.EquipmentMatchups.Add(new PvpMatchupPoint { CharacterClass = 0, DefenderClass = 4, Stage = 300, WizardryDamageFactor = 0.9f });
        this._plugIn.Configuration = configuration;
        var attacker = CreateInventory(18, 5, 9);
        var defender = CreateInventory(17, 0, 17);
        float Factor(IInventoryStorage? opponent) => this._plugIn.GetDamageFactor(0, 250, false, 4, attacker, opponent);

        // 2.5 (class) * 1.2 (matchup) * 0.8 (equipment), or 3 * (5 * 0.8 + 1) / 6 = 2.5 with one of six pieces missing.
        Assert.That(Factor(defender), Is.EqualTo(2.4f).Within(0.0001f));
        Assert.That(this._plugIn.GetDamageFactor(0, 250, true, 4, attacker, defender), Is.EqualTo(1f));
        Assert.That(this._plugIn.GetDamageFactor(4, 250, true, 0, defender, attacker), Is.EqualTo(0.9f));
        defender.GetItem(InventoryConstants.GlovesSlot)!.Level = 11;
        Assert.That(Factor(defender), Is.EqualTo(2.4f).Within(0.0001f));
        Assert.That(Factor(new Mock<IInventoryStorage>().Object), Is.EqualTo(2.4f).Within(0.0001f));
        Assert.That(Factor(null), Is.EqualTo(2.4f).Within(0.0001f));

        var weapon = attacker.GetItem(InventoryConstants.LeftHandSlot)!;
        weapon.Definition!.Number = 8;
        Assert.That(Factor(defender), Is.EqualTo(2.5f).Within(0.0001f));
        weapon.Definition.Number = 9;
        Assert.That(Factor(defender), Is.EqualTo(2.4f).Within(0.0001f));
        attacker.GetItem(InventoryConstants.HelmSlot)!.ItemOptions.Clear();
        Assert.That(Factor(defender), Is.EqualTo(2.5f).Within(0.0001f));
        Assert.That(this._plugIn.GetDamageFactor(0, 250, false, 4, new Mock<IInventoryStorage>().Object, defender), Is.EqualTo(3f).Within(0.0001f));
    }

    /// <summary>
    /// Verifies that each piece counts with the factor of its own level, so that upgrading a piece only moves the
    /// factor by its share, and that a level without a profile counts as 1.
    /// </summary>
    [Test]
    public void EachPieceUsesTheFactorOfItsLevel()
    {
        var configuration = this._plugIn.Configuration!;
        foreach (var level in new byte[] { 9, 10, 11 })
        {
            configuration.EquipmentProfiles.Add(new PvpEquipmentProfile { CharacterClass = 0, ArmorNumber = 18, ItemLevel = level, WeaponGroup = 5, WeaponNumber = 9 });
            configuration.EquipmentProfiles.Add(new PvpEquipmentProfile { CharacterClass = 4, ArmorNumber = 17, ItemLevel = level, WeaponGroup = 0, WeaponNumber = 17 });
            configuration.EquipmentMatchups.Add(new PvpMatchupPoint { CharacterClass = 0, DefenderClass = 4, Stage = 250, ItemLevel = level, PhysicalDamageFactor = level / 20f });
        }

        this._plugIn.Configuration = configuration;
        foreach (var source in new byte[] { 9, 10, 11 })
        {
            var attacker = CreateInventory(18, 5, 9, source);
            foreach (var target in new byte[] { 9, 10, 11 })
            {
                var defender = CreateInventory(17, 0, 17, target);
                Assert.That(this._plugIn.GetDamageFactor(0, 250, true, 4, attacker, defender), Is.EqualTo(source / 20f).Within(0.0001f));
            }
        }

        var mixed = CreateInventory(18, 5, 9, 10);
        var opponent = CreateInventory(17, 0, 17, 11);
        mixed.GetItem(InventoryConstants.GlovesSlot)!.Level = 11;
        Assert.That(this._plugIn.GetDamageFactor(0, 250, true, 4, mixed, opponent), Is.EqualTo(((5 * 0.5f) + 0.55f) / 6).Within(0.0001f));
        mixed.GetItem(InventoryConstants.GlovesSlot)!.Level = 12;
        Assert.That(this._plugIn.GetDamageFactor(0, 250, true, 4, mixed, opponent), Is.EqualTo(((5 * 0.5f) + 1) / 6).Within(0.0001f));
    }

    /// <summary>
    /// Verifies that two equipment groups of the same level keep their own factors,
    /// also when the two players wear sets of different groups.
    /// </summary>
    [Test]
    public void EachAttackerKeepsTheFactorsOfItsOwnGroup()
    {
        var configuration = this._plugIn.Configuration!;
        configuration.EquipmentProfiles.Add(new PvpEquipmentProfile { CharacterClass = 0, ArmorNumber = 18, ItemLevel = 10, WeaponGroup = 5, WeaponNumber = 9 });
        configuration.EquipmentProfiles.Add(new PvpEquipmentProfile { CharacterClass = 4, ArmorNumber = 17, ItemLevel = 10, WeaponGroup = 0, WeaponNumber = 17 });
        configuration.EquipmentProfiles.Add(new PvpEquipmentProfile { CharacterClass = 0, ArmorNumber = 3, ItemLevel = 10, EquipmentGroup = 1, WeaponGroup = 5, WeaponNumber = 11 });
        configuration.EquipmentProfiles.Add(new PvpEquipmentProfile { CharacterClass = 4, ArmorNumber = 1, ItemLevel = 10, EquipmentGroup = 1, WeaponGroup = 0, WeaponNumber = 20 });
        configuration.EquipmentMatchups.Add(new PvpMatchupPoint { CharacterClass = 0, DefenderClass = 4, Stage = 250, ItemLevel = 10, PhysicalDamageFactor = 0.6f });
        configuration.EquipmentMatchups.Add(new PvpMatchupPoint { CharacterClass = 0, DefenderClass = 4, Stage = 250, ItemLevel = 10, EquipmentGroup = 1, PhysicalDamageFactor = 0.8f });
        this._plugIn.Configuration = configuration;

        var kundunWizard = CreateInventory(18, 5, 9);
        var kundunKnight = CreateInventory(17, 0, 17);
        var exchangeWizard = CreateInventory(3, 5, 11);
        var exchangeKnight = CreateInventory(1, 0, 20);
        Assert.That(this._plugIn.GetDamageFactor(0, 250, true, 4, kundunWizard, kundunKnight), Is.EqualTo(0.6f).Within(0.0001f));
        Assert.That(this._plugIn.GetDamageFactor(0, 250, true, 4, exchangeWizard, exchangeKnight), Is.EqualTo(0.8f).Within(0.0001f));
        Assert.That(this._plugIn.GetDamageFactor(0, 250, true, 4, kundunWizard, exchangeKnight), Is.EqualTo(0.6f).Within(0.0001f));
        Assert.That(this._plugIn.GetDamageFactor(0, 250, true, 4, exchangeWizard, kundunKnight), Is.EqualTo(0.8f).Within(0.0001f));
    }

    /// <summary>
    /// Checks that different builds of one class line can be adjusted without changing the duels of one build,
    /// whichever set each player wears.
    /// </summary>
    [Test]
    public void SameClassEquipmentAdjustmentRequiresDifferentWeaponGroups()
    {
        var configuration = this._plugIn.Configuration!;
        configuration.EquipmentProfiles.Add(new PvpEquipmentProfile { CharacterClass = 4, ArmorNumber = 1, ItemLevel = 9, WeaponNumber = 21 });
        configuration.EquipmentProfiles.Add(new PvpEquipmentProfile { CharacterClass = 4, ArmorNumber = 1, ItemLevel = 9, WeaponGroup = 5, WeaponNumber = 11 });
        configuration.EquipmentProfiles.Add(new PvpEquipmentProfile { CharacterClass = 4, ArmorNumber = 2, ItemLevel = 9, WeaponNumber = 20, RequiresDualWield = true });
        configuration.EquipmentMatchups.Add(new PvpMatchupPoint { CharacterClass = 4, DefenderClass = 4, Stage = 250, ItemLevel = 9, PhysicalDamageFactor = 1.1f });
        this._plugIn.Configuration = configuration;
        var sword = CreateInventory(1, 0, 21, 9);
        var otherSword = CreateInventory(1, 0, 21, 9);
        var dual = CreateInventory(2, 0, 20, 9, true);
        var staff = CreateInventory(1, 5, 11, 9);
        var unknownStaff = CreateInventory(1, 5, 12, 9);
        Assert.That(this._plugIn.GetDamageFactor(4, 250, true, 4, sword, otherSword), Is.EqualTo(0.9f));
        Assert.That(this._plugIn.GetDamageFactor(4, 250, true, 4, sword, dual), Is.EqualTo(0.9f));
        Assert.That(this._plugIn.GetDamageFactor(4, 250, true, 4, sword, unknownStaff), Is.EqualTo(0.9f));
        Assert.That(this._plugIn.GetDamageFactor(4, 250, true, 4, sword, null), Is.EqualTo(0.9f));
        Assert.That(this._plugIn.GetDamageFactor(4, 250, true, 4, sword, staff), Is.EqualTo(0.99f).Within(0.0001f));
        Assert.That(this._plugIn.GetDamageFactor(4, 250, false, 4, sword, staff), Is.EqualTo(1f).Within(0.0001f));
    }

    /// <summary>
    /// Checks that each hand of a dual-wield set is a slot of its own.
    /// </summary>
    [Test]
    public void DualWieldCountsBothWeapons()
    {
        var configuration = this._plugIn.Configuration!;
        configuration.EquipmentProfiles.Add(new PvpEquipmentProfile { CharacterClass = 4, ArmorNumber = 1, ItemLevel = 9, WeaponNumber = 20, RequiresDualWield = true });
        configuration.EquipmentMatchups.Add(new PvpMatchupPoint { CharacterClass = 4, DefenderClass = 0, Stage = 250, ItemLevel = 9, PhysicalDamageFactor = 0.3f });
        this._plugIn.Configuration = configuration;

        // 0.9 (class) * the equipment factor of seven slots: five armor pieces and two weapons.
        Assert.That(this._plugIn.GetDamageFactor(4, 250, true, 0, CreateInventory(1, 0, 20, 9, true), null), Is.EqualTo(0.9f * 0.3f).Within(0.0001f));
        Assert.That(this._plugIn.GetDamageFactor(4, 250, true, 0, CreateInventory(1, 0, 20, 9), null), Is.EqualTo(0.9f * ((6 * 0.3f) + 1) / 7).Within(0.0001f));
    }

    private static IInventoryStorage CreateInventory(short set, byte weaponGroup, short weaponNumber, byte level = 10, bool dualWield = false)
    {
        var inventory = new Mock<IInventoryStorage>();
        void Equip(byte slot, byte group, short number)
        {
            var item = new BasicModel.Item { Level = level, Definition = new BasicModel.ItemDefinition { Group = group, Number = number } };
            item.ItemOptions.Add(new BasicModel.ItemOptionLink { ItemOption = new BasicModel.IncreasableItemOption { OptionType = ItemOptionTypes.Excellent } });
            inventory.Setup(storage => storage.GetItem(slot)).Returns(item);
        }

        Equip(InventoryConstants.LeftHandSlot, weaponGroup, weaponNumber);
        if (dualWield)
        {
            Equip(InventoryConstants.RightHandSlot, weaponGroup, weaponNumber);
        }

        Equip(InventoryConstants.HelmSlot, 7, set);
        Equip(InventoryConstants.ArmorSlot, 8, set);
        Equip(InventoryConstants.PantsSlot, 9, set);
        Equip(InventoryConstants.GlovesSlot, 10, set);
        Equip(InventoryConstants.BootsSlot, 11, set);
        return inventory.Object;
    }
}
